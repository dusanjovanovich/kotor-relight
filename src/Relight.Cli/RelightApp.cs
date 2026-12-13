using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Relight.Cli.Output;
using Relight.Cli.Terminal;
using Relight.Core;
using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Reports;
using Relight.Infrastructure;

namespace Relight.Cli;

/// <summary>
/// The whole tool behind one method: build the services, build the command tree, run one command.
/// </summary>
public static class RelightApp
{
    /// <summary>Runs one command line and returns the process exit code.</summary>
    public static async Task<int> RunAsync(string[] args, AppHost host, CancellationToken cancellation = default)
    {
        await using var services = BuildServices(host);
        var root = BuildCommands(host, services);
        // Errors are reported here, in one place and in words, not by the library's stack trace.
        var configuration = new InvocationConfiguration { Output = host.Out, Error = host.Error, EnableDefaultExceptionHandler = false };
        try
        {
            var parsed = root.Parse(args);
            if (parsed.Errors.Count > 0)
            {
                foreach (var error in parsed.Errors)
                {
                    await host.Error.WriteLineAsync(error.Message);
                }

                await host.Error.WriteLineAsync("Run 'relight --help' to see the commands.");
                return (int)ExitCode.Usage;
            }

            return await parsed.InvokeAsync(configuration, cancellation);
        }
        catch (OperationCanceledException)
        {
            return (int)ExitCode.Cancelled;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Something on this PC stopped us: a file in use, a folder we may not read or write.
            var message = $"Relight could not go on: {e.Message}";
            const string Advice = "Nothing more was changed. Close the game and anything else using its folder, check that you may read and write there, then run the command again. 'relight doctor' looks for the usual causes.";
            Fail(args, host, ExitCode.Failure, "blocked", message, Advice);
            return (int)ExitCode.Failure;
        }
#pragma warning disable CA1031 // The last line of defence: whatever it is, the user gets a sentence and a file, never a stack trace.
        catch (Exception e)
#pragma warning restore CA1031
        {
            var file = CrashFile.Write(host, args, e);
            var message = "Relight failed in a way it did not expect. This is a fault in Relight, not something you did.";
            var advice = file is null
                ? "The details could not be saved. Please report what you were doing."
                : $"The details are in {file}. Please attach that file to a bug report ('relight report' collects the rest).";
            Fail(args, host, ExitCode.Internal, "internal", message, advice);
            if (host.OwnWindow)
            {
                await host.Error.WriteAsync("Press Enter to close this window.");
                await host.In.ReadLineAsync(CancellationToken.None);
            }

            return (int)ExitCode.Internal;
        }
    }

    /// <summary>Says what went wrong: as text on stderr, and in --json mode also as an object on stdout.</summary>
    private static void Fail(string[] args, AppHost host, ExitCode code, string kind, string message, string advice)
    {
        if (args.Contains("--json"))
        {
            JsonOutput.WriteError(host.Out, host.Version, new ErrorInfo(kind, (int)code, message, advice));
        }

        host.Error.WriteLine(message);
        host.Error.WriteLine(advice);
    }

    internal static ServiceProvider BuildServices(AppHost host)
    {
        var services = new ServiceCollection();
        services.AddSingleton(host);
        services.AddSingleton(host.Files);
        services.AddSingleton(host.Registry);
        services.AddSingleton(host.Processes);
        services.AddSingleton(host.Environment);
        services.AddSingleton(host.Profiles);
        services.AddSingleton(host.Clock);
        services.AddSingleton<ILogger, FileLog>();
        services.AddSingleton(host.Payload);
        services.AddSingleton(host.Lock);
        services.AddSingleton(host.Display);
        services.AddSingleton(host.Crashes ?? new SimulatedCrashLog());
        services.AddSingleton<GameLocator>();
        services.AddSingleton<JournalStore>();
        services.AddSingleton<StateReader>();
        services.AddSingleton<GameInspector>();
        services.AddSingleton<InstallPlanner>();
        services.AddSingleton<RemovalPlanner>();
        services.AddSingleton<ReportBuilder>();
        services.AddSingleton<ChangeEngine>();
        services.AddSingleton<Verifier>();

        // Doctor checks run in this order. Add new ones here (see the add-check skill).
        services.AddSingleton<IDoctorCheck, PlatformCheck>();
        services.AddSingleton<IDoctorCheck, ThisCopyCheck>();
        services.AddSingleton<IDoctorCheck, GameFoundCheck>();
        services.AddSingleton<IDoctorCheck, ExeBuildCheck>();
        services.AddSingleton<IDoctorCheck, GameNotRunningCheck>();
        services.AddSingleton<IDoctorCheck, ConflictsCheck>();
        services.AddSingleton<IDoctorCheck, VideoLibraryCheck>();
        services.AddSingleton<IDoctorCheck, CompatibilityModeCheck>();
        services.AddSingleton<IDoctorCheck, FaultTolerantHeapCheck>();
        services.AddSingleton<IDoctorCheck, SettingsFileCheck>();
        services.AddSingleton<IDoctorCheck, GamePathCheck>();
        services.AddSingleton<IDoctorCheck, VirtualStoreCheck>();
        services.AddSingleton<IDoctorCheck, ScreenCheck>();
        services.AddSingleton<IDoctorCheck, RelightInstallCheck>();
        services.AddSingleton<IDoctorCheck, LastRunCheck>();
        services.AddSingleton<DoctorRunner>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    internal static RootCommand BuildCommands(AppHost host, IServiceProvider services)
    {
        // Options are offered only by the commands they mean something to; anywhere else they are an error.
        var gameDir = new Option<string?>("--game-dir") { Description = "Use this game folder instead of looking in Steam.", Recursive = true, HelpName = "folder" };
        var noColor = new Option<bool>("--no-color") { Description = "Plain text, no colour.", Recursive = true };
        var json = new Option<bool>("--json") { Description = "Print the result as JSON (for scripts; see docs/json.md)." };
        var dryRun = new Option<bool>("--dry-run") { Description = "Show what would be done, then stop without changing anything." };
        var yes = new Option<bool>("--yes", "-y") { Description = "Do it without asking (needed when there is no terminal)." };
        var noInput = new Option<bool>("--no-input") { Description = "Never ask a question; refuse instead." };
        var verbosity = new Option<string>("--verbosity") { Description = "How much to print: quiet, normal or detailed (every change with its fingerprints). The short forms q, n, d and the names minimal and diagnostic used by other tools are understood too.", HelpName = "quiet|normal|detailed", DefaultValueFactory = _ => "normal" };
        verbosity.AcceptOnlyFromAmong("quiet", "normal", "detailed", "q", "n", "d", "m", "minimal", "diag", "diagnostic");
        var quiet = new Option<bool>("--quiet", "-q") { Description = "The same as --verbosity quiet." };
        var verbose = new Option<bool>("--verbose", "-v") { Description = "The same as --verbosity detailed." };
        Verbosity Loudness(ParseResult parsed) => parsed.GetValue(quiet) ? Verbosity.Quiet
            : parsed.GetValue(verbose) ? Verbosity.Detailed
            : parsed.GetValue(verbosity) switch
            {
                "quiet" or "q" or "m" or "minimal" => Verbosity.Quiet,
                "detailed" or "d" or "diag" or "diagnostic" => Verbosity.Detailed,
                _ => Verbosity.Normal,
            };
        var log = services.GetRequiredService<ILogger>();
        var inspector = services.GetRequiredService<GameInspector>();
        var journals = services.GetRequiredService<JournalStore>();
        var engine = services.GetRequiredService<ChangeEngine>();
        ChangeSwitches Switches(ParseResult parsed) => new(parsed.GetValue(json), parsed.GetValue(noColor), parsed.GetValue(dryRun), parsed.GetValue(yes), parsed.GetValue(noInput), Loudness(parsed));
        Command Changing(Command command)
        {
            foreach (var option in new Option[] { json, dryRun, yes, noInput, verbosity, quiet, verbose })
            {
                command.Options.Add(option);
            }

            return command;
        }


        // Every part follows one rule: named = set it; not named = keep what is set up (on for a first install).
        var graphicsFix = new Option<string?>("--graphics-fix") { Description = "The graphics fix for current drivers: 'on' or 'off'. Not given: keep what is set up (on for a first install).", HelpName = "on|off" };
        graphicsFix.AcceptOnlyFromAmong("on", "off");
        var crashFixes = new Option<string?>("--crash-fixes") { Description = "The crash guards: 'on' or 'off'. Not given: keep what is set up (on for a first install).", HelpName = "on|off" };
        crashFixes.AcceptOnlyFromAmong("on", "off");
        var withoutGraphics = new Option<bool>("--without-graphics-fix") { Description = "The same as --graphics-fix off." };
        var withoutCrashFixes = new Option<bool>("--without-crash-fixes") { Description = "The same as --crash-fixes off." };
        var resolution = new Option<string?>("--resolution") { Description = "Widescreen: one of 1920x1080, 1920x1200, 3840x2160; 'native' (the screen's size now, if it is one of those); or 'off'. Not given: keep what is set up.", HelpName = "size" };
        var uiScale = new Option<string?>("--ui-scale") { Description = "EXPERIMENTAL. Menus and text: 'auto' enlarges the game's full-screen menus by a whole number for the screen size (needs --resolution); other screens will look mismatched. 'off' keeps the original size. Not given: keep what is set up.", HelpName = "auto|off" };
        var saveFix = new Option<string?>("--save-fix") { Description = "EXPERIMENTAL. The game forgets a buffer every time it saves, until memory runs out. 'observe' only watches what the game does there; 'on' frees the buffer, which can DAMAGE SAVES if it is wrong for this game ('on' is refused on a first install; a copy of your saves is made first); 'off'. Not given: keep what is set up.", HelpName = "observe|on|off" };
        saveFix.AcceptOnlyFromAmong("observe", "on", "off");
        var install = Changing(new Command("install", "Install Relight into the game: shows the plan, asks, then makes the changes. Also repairs and updates.") { graphicsFix, crashFixes, withoutGraphics, withoutCrashFixes, resolution, uiScale, saveFix });
        install.SetAction(parsed =>
        {
            if (ReadResolution(parsed.GetValue(resolution), host.Error) is not var (choice, size))
            {
                return (int)ExitCode.Usage;
            }

            var scaleWanted = parsed.GetValue(uiScale);
            var interfaceChoice = scaleWanted is null ? InterfaceChoice.Keep
                : string.Equals(scaleWanted, "auto", StringComparison.OrdinalIgnoreCase) ? InterfaceChoice.Auto
                : string.Equals(scaleWanted, "off", StringComparison.OrdinalIgnoreCase) ? InterfaceChoice.Off
                : (InterfaceChoice?)null;
            if (interfaceChoice is null)
            {
                host.Error.WriteLine($"--ui-scale: '{scaleWanted}' is not 'auto' or 'off'.");
                return (int)ExitCode.Usage;
            }

            static bool? Switch(string? named, bool without) => without ? false : named is null ? null : named == "on";
            if ((parsed.GetValue(withoutGraphics) && parsed.GetValue(graphicsFix) == "on") || (parsed.GetValue(withoutCrashFixes) && parsed.GetValue(crashFixes) == "on"))
            {
                host.Error.WriteLine("A part cannot be switched on and off in one command.");
                return (int)ExitCode.Usage;
            }

            var options = new InstallOptions(Switch(parsed.GetValue(graphicsFix), parsed.GetValue(withoutGraphics)), Switch(parsed.GetValue(crashFixes), parsed.GetValue(withoutCrashFixes)), choice, size, interfaceChoice.Value, parsed.GetValue(saveFix) switch { "observe" => SaveFixChoice.Observe, "on" => SaveFixChoice.On, "off" => SaveFixChoice.Off, _ => SaveFixChoice.Keep });
            InstallPlan? plan = null;
            Proposal Propose()
            {
                var state = inspector.Inspect(parsed.GetValue(gameDir));
                plan = services.GetRequiredService<InstallPlanner>().Plan(state, options, host.Version);
                return InstallProposal("Install", state, plan, journals, "Relight is installed. Start the game from Steam, then run 'relight verify'.");
            }

            var switches = Switches(parsed);
            engine.Cancellation = host.Cancel;
            engine.CopyProgress = switches.Json || switches.Verbosity == Verbosity.Quiet ? null : (copied, all) =>
            {
                // A line now and then, so a large saves folder does not look like a hang.
                if (all >= 200 && (copied == all || copied % 200 == 0))
                {
                    host.Error.WriteLine($"  copying your saves: {copied} of {all} files (Ctrl+C stops here safely)");
                }
            };
            var code = ChangeFlow.Run(host, "install", switches, Propose, () => engine.Install(plan!), host.Environment.DataFolder);
            log.LogInformation("install: exit={Code}", code);
            return code;
        });

        var purge = new Option<bool>("--purge") { Description = "Also remove Relight's own record and logs for this game, so nothing of Relight is left on the PC." };
        var deleteSaves = new Option<bool>("--delete-saves-backup") { Description = "With --purge: also delete the copy of your saves that was made before install." };
        var forgetRecord = new Option<bool>("--forget-record") { Description = "For when Relight's own record of the install cannot be read: remove Relight's files by recognising them, and set the record aside." };
        Command Removal(string name, string description, bool restore)
        {
            var command = Changing(new Command(name, description) { purge, deleteSaves, forgetRecord });
            command.SetAction(parsed =>
            {
                var options = new RemovalOptions(restore, parsed.GetValue(purge), parsed.GetValue(deleteSaves), parsed.GetValue(forgetRecord));
                if (options.DeleteSavesBackup && !options.Purge)
                {
                    host.Error.WriteLine("--delete-saves-backup only goes together with --purge.");
                    return (int)ExitCode.Usage;
                }

                RemovalPlan? plan = null;
                Proposal Propose()
                {
                    var state = inspector.Inspect(parsed.GetValue(gameDir));
                    plan = services.GetRequiredService<RemovalPlanner>().Plan(state, options, host.Version);
                    var left = plan.LeavesNothing ? " Nothing of Relight is left for this game." : options.Purge && plan.Kept.Count > 0 ? $" Only {string.Join(" and ", plan.Kept)} {(plan.Kept.Count == 1 ? "is" : "are")} kept." : string.Empty;
                    return new Proposal(
                        restore ? "Restore" : "Uninstall",
                        state.Location.Path,
                        state.Location.Path is null ? null : journals.FolderFor(state.Location.Path),
                        plan.Steps,
                        plan.Notes,
                        plan.Refusals,
                        plan.NothingToDo ? "Relight is not installed in this game. Nothing to do." : null,
                        restore ? "Afterwards the game folder is as it was before Relight." : "Settings you changed yourself since install are left as they are.",
                        plan.DataOnly ? "Relight's data for this game is removed." + left : plan.Orphan ? "Relight's files are removed." + left : "Relight is removed. The game is as it was before." + left,
                        Signature(plan.Journal) + Whole(plan.Steps) + $"|purge:{options.Purge}:{options.DeleteSavesBackup}|aside:{plan.RecordSetAside}",
                        Details(plan.Journal));
                }

                var purged = false;
                ChangeResult Apply()
                {
                    if (plan!.RecordSetAside)
                    {
                        journals.SetAside(plan.GamePath!, host.Clock.GetLocalNow().ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
                    }

                    var result = plan.Journal is null ? new ChangeResult(ChangeOutcome.Done, [], []) : engine.Remove(plan.Journal, restore);
                    if (result.Outcome != ChangeOutcome.Done || !options.Purge)
                    {
                        return result;
                    }

                    result = engine.Purge(plan.GamePath!, options.DeleteSavesBackup, result);
                    if (result.Outcome != ChangeOutcome.Done)
                    {
                        return result;
                    }

                    // Only after the plan was shown, confirmed and carried out (never on "nothing to do"), and
                    // still under the lock (H-C14). What cannot be removed makes the purge incomplete (H-C37).
                    var left = ChangeEngine.TidyDataFolder(host.Files, host.Environment.DataFolder, removeDataFolder: false);
                    purged = left.Count == 0;
                    return purged ? result : new ChangeResult(ChangeOutcome.Incomplete, result.Done, left);
                }

                // The lock's own file is in the data folder: the folder can only go once the lock is let go, and
                // what comes of that is part of the result that is reported (H-C40).
                ChangeResult AfterUnlock(ChangeResult result) =>
                    purged && ChangeEngine.RemoveEmptyDataFolder(host.Files, host.Environment.DataFolder) is { } stays
                        ? new ChangeResult(ChangeOutcome.Incomplete, result.Done, [.. result.Problems, stays])
                        : result;

                var code = ChangeFlow.Run(host, name, Switches(parsed), Propose, Apply, host.Environment.DataFolder, afterUnlock: AfterUnlock);

                if (options.Purge && !host.Files.Directory.Exists(host.Files.Path.Combine(host.Environment.DataFolder, "logs")))
                {
                    return code; // a purge was asked for and there is no log: do not start one
                }

                log.LogInformation("{Command}: exit={Code}", name, code);
                return code;
            });
            return command;
        }

        var uninstall = Removal("uninstall", "Remove Relight from the game and put back what it changed.", restore: false);
        var restoreCommand = Removal("restore", "Like uninstall, and also puts the game's settings file back exactly as it was before install.", restore: true);

        var verify = new Command("verify", "Check an install: files, backups, settings, and what happened the last time the game started. Changes nothing.") { json };
        verify.SetAction(parsed =>
        {
            var state = inspector.Inspect(parsed.GetValue(gameDir));
            var report = services.GetRequiredService<Verifier>().Verify(state);
            log.LogInformation("verify: healthy={Healthy}", report.Healthy);
            if (parsed.GetValue(json))
            {
                JsonOutput.Write(host.Out, host.Version, "verify", report);
            }
            else
            {
                DoctorView.Render(Screen.For(host.Out, host, parsed.GetValue(noColor)), report, "Verify", "The install is whole.", "{0} thing(s) worth a look; nothing is broken.", "{0} problem(s) found.");
            }

            return (int)(report.Healthy ? ExitCode.Ok : ExitCode.Failure);
        });

        var status = new Command("status", "Show the game, its exe, other mods and current settings. Changes nothing.") { json };
        status.SetAction(parsed =>
        {
            var state = services.GetRequiredService<GameInspector>().Inspect(parsed.GetValue(gameDir));
            log.LogInformation("status: found={Found} exe={Exe}", state.Location.Found, state.Exe.BuildId ?? state.Exe.Kind.ToString());
            if (parsed.GetValue(json))
            {
                JsonOutput.Write(host.Out, host.Version, "status", state);
            }
            else
            {
                StatusView.Render(Screen.For(host.Out, host, parsed.GetValue(noColor)), state);
            }

            return (int)ExitCode.Ok;
        });

        var doctor = new Command("doctor", "Run health checks on the game and this PC, and say what to fix. Changes nothing.") { json };
        doctor.SetAction(parsed =>
        {
            var state = services.GetRequiredService<GameInspector>().Inspect(parsed.GetValue(gameDir));
            var report = services.GetRequiredService<DoctorRunner>().Run(state);
            log.LogInformation("doctor: healthy={Healthy}", report.Healthy);
            if (parsed.GetValue(json))
            {
                JsonOutput.Write(host.Out, host.Version, "doctor", report);
            }
            else
            {
                DoctorView.Render(Screen.For(host.Out, host, parsed.GetValue(noColor)), report);
            }

            return (int)(report.Healthy ? ExitCode.Ok : ExitCode.Failure);
        });

        var noWait = new Option<bool>("--no-wait") { Description = "Start the game and return at once, without waiting for it to close." };
        var run = new Command("run", "Start the game, wait until it is closed, then show what Relight did in that session (what 'verify' shows). Ctrl+C stops the waiting, never the game.") { noWait, resolution, json, yes, noInput };
        run.SetAction(async (parsed, _) =>
        {
            // With --json the one JSON document is the only thing on stdout; what people read goes to stderr.
            var asJson = parsed.GetValue(json);
            var screen = Screen.For(asJson ? host.Error : host.Out, host, parsed.GetValue(noColor));
            ChangeReport? sized = null;
            int Ended(ExitCode code, string outcome, string summary, DoctorReport? verified = null)
            {
                if (asJson)
                {
                    JsonOutput.Write(host.Out, host.Version, "run", new RunReport(outcome, summary, sized, verified));
                }

                return (int)code;
            }

            var asked = parsed.GetValue(resolution) is { } wanted ? ReadResolution(wanted, host.Error) : null;
            if (parsed.GetValue(resolution) is not null && asked is null)
            {
                return (int)ExitCode.Usage;
            }

            var launcher = host.Launcher ?? new SimulatedGameLauncher();
            var delay = host.Delay ?? Task.Delay;
            var state = inspector.Inspect(parsed.GetValue(gameDir));
            var exe = host.Profiles.Profile.ExeName;
            var process = host.Profiles.Profile.ProcessName;
            string? refusal = !launcher.Available ? "The game can only be started on Windows."
                : !state.Location.Found ? state.Location.Detail + " Point at the game with --game-dir."
                : state.Location.Ambiguous ? "The game is in more than one Steam library. Say which one with --game-dir <folder>."
                : state.GameRunning ? "The game is already running."
                : state.Relight.Status == RelightStatus.NotInstalled ? "Relight is not installed in this game. Run 'relight install' first (or start the game from Steam as usual)."
                : state.Relight.Status != RelightStatus.Installed ? "Relight's install is not in order: " + state.Relight.Summary + " Run 'relight verify' to see what to do."
                : null;
            if (refusal is not null)
            {
                await host.Error.WriteLineAsync(refusal);
                return Ended(ExitCode.Refused, "refused", refusal);
            }

            // --resolution: the size alone, through install's own plan, question and lock; then the start.
            if (asked is var (choice, size))
            {
                var planner = services.GetRequiredService<InstallPlanner>();
                var options = new InstallOptions(Resolution: choice, Size: size);
                var wantedPlan = planner.Plan(state, options, host.Version);
                var keptPlan = planner.Plan(state, new InstallOptions(), host.Version);
                if (wantedPlan.Refusals.Count == 0 && keptPlan.Refusals.Count == 0 && Signature(wantedPlan.Journal) == Signature(keptPlan.Journal))
                {
                    var now = StateReader.WideOf(wantedPlan.Journal);
                    var same = now is null ? "Widescreen is already off: nothing to change." : $"Widescreen is already set up for {now}: nothing to change.";
                    screen.Line(same);
                    sized = new ChangeReport("nothing-to-do", same, [], [], [], [], []);
                }
                else
                {
                    InstallPlan? sizePlan = null;
                    Proposal Propose()
                    {
                        var now = inspector.Inspect(parsed.GetValue(gameDir));
                        sizePlan = planner.Plan(now, options, host.Version);
                        return InstallProposal("New widescreen size, then the game", now, sizePlan, journals, "The size is set. Now the game is started.");
                    }

                    engine.Cancellation = host.Cancel;
                    var switches = new ChangeSwitches(asJson, parsed.GetValue(noColor), DryRun: false, parsed.GetValue(yes), parsed.GetValue(noInput), Verbosity.Normal);
                    var changed = ChangeFlow.Run(host, "run", switches, Propose, () => engine.Install(sizePlan!), host.Environment.DataFolder, report => sized = report);
                    log.LogInformation("run: resolution exit={Code}", changed);
                    if (changed != (int)ExitCode.Ok)
                    {
                        screen.Line("The game was not started.");
                        return Ended((ExitCode)changed, "not-started", "The game was not started.");
                    }

                    screen.Line();
                    state = inspector.Inspect(parsed.GetValue(gameDir));
                }
            }

            // Through Steam when Steam knows this folder as the game's; directly for any other copy.
            var viaSteam = state.Location.Source == LocationSource.Steam;
            var exePath = host.Files.Path.Combine(state.Location.Path!, exe);
            try
            {
                launcher.Start(state.Location.Path!, exe, viaSteam ? host.Profiles.Profile.SteamAppId.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
            }
#pragma warning disable CA1031 // Whatever Windows answers, it is "could not start", not a fault in Relight.
            catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
            {
                var failed = $"Windows could not start the game: {e.Message} " + (viaSteam ? "Is Steam installed? Start the game from Steam instead, then run 'relight verify'." : "Start it yourself, then run 'relight verify'.");
                await host.Error.WriteLineAsync(failed);
                return Ended(ExitCode.Failure, "start-failed", failed);
            }

            log.LogInformation("run: started viaSteam={Steam}", viaSteam);
            screen.Line(viaSteam ? "Asked Steam to start the game." : "Started " + Spectre.Console.Markup.Escape(host.Files.Path.Combine(state.Location.Path!, exe)) + ".");
            if (parsed.GetValue(noWait))
            {
                screen.Line("Not waiting. Run 'relight verify' after you have closed the game.");
                return Ended(ExitCode.Ok, "started", "The game was started; not waiting for it.");
            }

            screen.Line("Waiting for the game to appear, then for you to close it. Ctrl+C stops the waiting, not the game.");
            try
            {
                // A cold Steam takes its time, and may first show a window of its own.
                var appeared = false;
                for (var waited = 0; waited < 180 && !appeared; waited++)
                {
                    appeared = host.Processes.IsRunningFrom(process, exePath);
                    if (!appeared)
                    {
                        await delay(TimeSpan.FromSeconds(1), host.Cancel);
                    }
                }

                if (!appeared)
                {
                    const string NotSeen = "The game did not appear within three minutes. If Steam showed a question, answer it and start the game there; then run 'relight verify'.";
                    await host.Error.WriteLineAsync(NotSeen);
                    return Ended(ExitCode.Failure, "not-seen", NotSeen);
                }

                // Closed means gone for ten looks in a row: Steam's wrapper may end the first process
                // and start the game again a few seconds later (H-C33).
                const int SteadyPolls = 10;
                for (var gone = 0; gone < SteadyPolls;)
                {
                    gone = host.Processes.IsRunningFrom(process, exePath) ? 0 : gone + 1;
                    if (gone < SteadyPolls)
                    {
                        await delay(TimeSpan.FromSeconds(1), host.Cancel);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                screen.Line("Stopped waiting. The game was left alone. Run 'relight verify' after you have closed it.");
                return Ended(ExitCode.Cancelled, "stopped-waiting", "Stopped waiting; the game was left alone.");
            }

            screen.Line("The game has been closed.");
            screen.Line();
            var after = inspector.Inspect(parsed.GetValue(gameDir));
            var report = services.GetRequiredService<Verifier>().Verify(after);
            if (!asJson)
            {
                DoctorView.Render(screen, report, "Verify", "The install is whole.", "{0} thing(s) worth a look; nothing is broken.", "{0} problem(s) found.");
            }

            log.LogInformation("run: verify healthy={Healthy}", report.Healthy);
            return Ended(report.Healthy ? ExitCode.Ok : ExitCode.Failure, "closed", "The game has been closed.", report);
        });

        var licenses = new Option<bool>("--licenses") { Description = "Print the licence texts of the files Relight installs." };
        var about = new Command("about", "Version, what is bundled, credits and licences.") { json, licenses };
        about.SetAction(parsed =>
        {
            var info = new AboutInfo(host.Version, !host.Payload.Complete, host.Payload.Items, Relight.Core.About.Credits.All) { Commit = host.Commit };
            if (parsed.GetValue(json))
            {
                JsonOutput.Write(host.Out, host.Version, "about", info);
            }
            else if (parsed.GetValue(licenses))
            {
                host.Out.WriteLine("Relight itself: GNU General Public License, version 3 (the file LICENSE next to relight.exe).");
                host.Out.WriteLine("The .NET runtime and the libraries inside relight.exe: the 'licenses' folder next to relight.exe.");
                host.Out.WriteLine();
                host.Out.WriteLine(host.Payload.Licences);
            }
            else
            {
                AboutView.Render(Screen.For(host.Out, host, parsed.GetValue(noColor)), info);
            }

            return (int)ExitCode.Ok;
        });

        var output = new Option<string?>("--output", "-o") { Description = "Where to write the zip. Not given: the Desktop, or this folder if there is no Desktop.", HelpName = "file" };
        var report = new Command("report", "Collect the logs and the state of the game into one zip for a bug report. Names of the user and the PC are replaced. Nothing is sent anywhere.") { output };
        report.SetAction(parsed =>
        {
            var state = inspector.Inspect(parsed.GetValue(gameDir));
            using var statusJson = new StringWriter();
            using var doctorJson = new StringWriter();
            using var verifyJson = new StringWriter();
            JsonOutput.Write(statusJson, host.Version, "status", state);
            JsonOutput.Write(doctorJson, host.Version, "doctor", services.GetRequiredService<DoctorRunner>().Run(state));
            JsonOutput.Write(verifyJson, host.Version, "verify", services.GetRequiredService<Verifier>().Verify(state));
            var entries = services.GetRequiredService<ReportBuilder>().Build(state, host.Commit.Length == 0 ? host.Version : $"{host.Version} (commit {host.Commit})",
            [
                new ReportEntry("status.json", statusJson.ToString(), "what 'relight status' shows"),
                new ReportEntry("doctor.json", doctorJson.ToString(), "what 'relight doctor' shows"),
                new ReportEntry("verify.json", verifyJson.ToString(), "what 'relight verify' shows"),
            ]);
            var screen = Screen.For(host.Out, host, parsed.GetValue(noColor));
            var code = ReportWriter.Write(host, screen, entries, parsed.GetValue(output));
            log.LogInformation("report: exit={Code}", code);
            return code;
        });

        var root = new RootCommand("Relight - Knights of the Old Republic (Steam) on modern Windows PCs.\n\nExit codes: 0 done; 1 a check failed or a change was undone; 2 the command line was not understood; 3 refused, nothing changed; 4 incomplete, see the output; 70 a fault in Relight itself (a crash file says more); 130 cancelled.")
        {
            gameDir,
            noColor,
            status,
            doctor,
            install,
            verify,
            uninstall,
            restoreCommand,
            run,
            report,
            about,
        };
        root.SetAction(parsed =>
        {
            HomeView.Render(Screen.For(host.Out, host, parsed.GetValue(noColor)), host.Version, host.Environment.IsWindows);
            if (host.OwnWindow)
            {
                // Started by a double-click: the window would close before anything could be read.
                host.Out.WriteLine();
                host.Out.WriteLine("Relight is a command-line tool. To use it, open a terminal in this folder:");
                host.Out.WriteLine("in File Explorer, right-click an empty place in the folder and choose 'Open in Terminal',");
                host.Out.WriteLine("then type:  .\\relight doctor");
                host.Out.WriteLine();
                host.Out.Write("Press Enter to close this window.");
                host.In.ReadLine();
            }

            return (int)ExitCode.Ok;
        });
        return root;
    }

    /// <summary>Reads --resolution as install and run both read it; null (with the reason written) when it is not understood.</summary>
    private static (ResolutionChoice Choice, ScreenSize? Size)? ReadResolution(string? wanted, TextWriter error)
    {
        var size = ScreenSize.Parse(wanted);
        var choice = wanted is null ? ResolutionChoice.Keep
            : string.Equals(wanted, "off", StringComparison.OrdinalIgnoreCase) ? ResolutionChoice.Off
            : string.Equals(wanted, "native", StringComparison.OrdinalIgnoreCase) ? ResolutionChoice.Native
            : ResolutionChoice.Exact;
        if (choice == ResolutionChoice.Exact && size is null)
        {
            error.WriteLine($"--resolution: '{wanted}' is not 'native', 'off' or a size such as 1920x1200.");
            return null;
        }

        return (choice, size);
    }

    /// <summary>An install plan as the change flow shows it: install's own, and run's when it changes the size first.</summary>
    private static Proposal InstallProposal(string title, GameState state, InstallPlan plan, JournalStore journals, string success) => new(
        title,
        state.Location.Path,
        state.Location.Path is null ? null : journals.FolderFor(state.Location.Path),
        plan.Steps,
        plan.Notes,
        plan.Refusals,
        plan.NothingToDo ? "Relight is already installed and up to date. Nothing to do." : null,
        "The game's exe is not touched. 'relight uninstall' undoes every step.",
        success,
        Signature(plan.Journal) + Whole(plan.Steps) + $"|fresh:{plan.Fresh}|guard:{plan.ClearGuard}|copy:{plan.CopySavesAs}|ini-backup:{plan.BackUpSettingsFile}|retired:{Signature(plan.Retired)}",
        Details(plan.Journal));

    /// <summary>A short text that changes whenever the planned changes do.</summary>
    private static string Signature(Journal? journal) => Signature(journal?.Ops);

    private static string Signature(IReadOnlyList<JournalOp>? ops) =>
        ops is null ? string.Empty : string.Join('|', ops.Select(o => $"{o.Kind}:{o.Target}:{o.Key}:{o.Before}:{o.After}"));

    /// <summary>
    /// Every step of the plan as shown, so the look after the yes stops when anything joined or left it: a
    /// backup, a crash-guard reset, a copy of the saves, a setting taken back (H-C32, docs/safety.md rule 3).
    /// </summary>
    private static string Whole(IReadOnlyList<PlanStep> steps) => "|steps:" + string.Join('|', steps.Select(s => (s.AlreadyDone ? "=" : "+") + s.Text));

    /// <summary>Every recorded change with its exact values, for --verbosity detailed.</summary>
    private static List<string> Details(Journal? journal)
    {
        static string Short(string? value) => value is null ? "(absent)" : value.Length == 64 && value.All(Uri.IsHexDigit) ? "sha256 " + value : value;
        return journal is null ? [] : [.. journal.Ops.Select(o => o.Kind switch
        {
            OpKind.File => $"file      {o.Target}: {Short(o.Before)} -> {Short(o.After)}",
            OpKind.IniKey => $"setting   {o.Target} [{o.Section}] {o.Key}: {Short(o.Before)} -> {Short(o.After)}",
            _ => $"registry  {o.Target}: flag {o.Key}",
        })];
    }
}
