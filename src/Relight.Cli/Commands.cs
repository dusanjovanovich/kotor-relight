using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Relight.Cli.Output;
using Relight.Cli.Terminal;
using Relight.Core;
using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.Core.Reports;
using Relight.Infrastructure;

namespace Relight.Cli;

/// <summary>One builder per command (each was a part of BuildCommands); the shared options live in <see cref="CommandKit"/>.</summary>
public static partial class RelightApp
{
    /// <summary>The install command: installs, repairs and updates.</summary>
    private static Command InstallCommand(CommandKit kit)
    {
        var host = kit.Host;
        var services = kit.Services;
        var gameDir = kit.GameDir;
        var resolution = kit.Resolution;
        var log = kit.Log;
        var inspector = kit.Inspector;
        var journals = kit.Journals;
        var engine = kit.Engine;
        ChangeSwitches Switches(ParseResult parsed) => kit.Switches(parsed);
        Command Changing(Command command) => kit.Changing(command);

        // Every part follows one rule: named = set it; not named = keep what is set up (on for a first install).
        var graphicsFix = new Option<string?>("--graphics-fix") { Description = "The graphics fix for current drivers: 'auto' (on, on every graphics card; on Intel Arc with Relight's workaround for its driver), 'on' or 'off'. Not given: keep what is set up ('auto' for a first install).", HelpName = "auto|on|off" };
        CommandKit.OneOf(graphicsFix, "auto", "on", "off");
        var crashFixes = new Option<string?>("--crash-fixes") { Description = "The crash guards: 'on' or 'off'. Not given: keep what is set up (on for a first install).", HelpName = "on|off" };
        CommandKit.OneOf(crashFixes, "on", "off");
        var withoutGraphics = new Option<bool>("--without-graphics-fix") { Description = "The same as --graphics-fix off." };
        var withoutCrashFixes = new Option<bool>("--without-crash-fixes") { Description = "The same as --crash-fixes off." };
        // Interface scaling is retired for 1.0 (ADR 0018): the option stays (dormant) but is not offered in --help;
        // 'auto' is refused with the advice below, 'off' is accepted and does what every install now does.
        var uiScale = new Option<string?>("--ui-scale") { Hidden = true, Description = "RETIRED in 1.0: 'auto' is refused (it enlarged the text but not every screen, so labels vanished); 'off' removes the settings an earlier version wrote, as every install now does. On a 4K screen, --resolution 1920x1080 gives the interface the size it has on a 1080p screen.", HelpName = "auto|off" };
        CommandKit.OneOf(uiScale, "auto", "off");
        var hud = new Option<string?>("--hud") { Description = "The game's HUD at widescreen: 'pinned' to the screen's edges at its original size, or 'original' (the game's own layout, in the top-left corner). Not given: keep what is set up ('pinned' with widescreen for a first install).", HelpName = "pinned|original" };
        CommandKit.OneOf(hud, "pinned", "original");
        var saveFix = new Option<string?>("--save-fix") { Description = "EXPERIMENTAL. The game forgets a buffer every time it saves, until memory runs out. 'observe' only watches what the game does there; 'on' frees the buffer, which can DAMAGE SAVES if it is wrong for this game ('on' is refused on a first install; a copy of your saves is made first); 'off'. Not given: keep what is set up.", HelpName = "observe|on|off" };
        CommandKit.OneOf(saveFix, "observe", "on", "off");
        var install = Changing(new Command("install", "Install Relight into the game: shows the plan, asks, then makes the changes. Also repairs and updates.") { graphicsFix, crashFixes, withoutGraphics, withoutCrashFixes, resolution, hud, uiScale, saveFix });
        install.SetAction(parsed =>
        {
            if (ReadResolution(parsed.GetValue(resolution), host.Error) is not var (choice, size))
            {
                return (int)ExitCode.Usage;
            }

            // The words were checked by the parser (CommandKit.OneOf), in any case.
            var interfaceChoice = CommandKit.Choice(parsed, uiScale) switch { "auto" => InterfaceChoice.Auto, "off" => InterfaceChoice.Off, _ => InterfaceChoice.Keep };
            if (interfaceChoice == InterfaceChoice.Auto && GameFiles.InterfaceScalingRetired)
            {
                host.Error.WriteLine(GameFiles.UiScaleRetired);
                return (int)ExitCode.Usage;
            }

            var hudChoice = CommandKit.Choice(parsed, hud) switch { "pinned" => HudChoice.Pinned, "original" => HudChoice.Original, _ => HudChoice.Keep };
            var graphicsWanted = CommandKit.Choice(parsed, graphicsFix);
            var crashWanted = CommandKit.Choice(parsed, crashFixes);
            static bool? Switch(string? named, bool without) => without ? false : named is null or "auto" ? null : named == "on";
            if ((parsed.GetValue(withoutGraphics) && graphicsWanted is "on" or "auto") || (parsed.GetValue(withoutCrashFixes) && crashWanted == "on"))
            {
                host.Error.WriteLine("A part cannot be switched on and off in one command.");
                return (int)ExitCode.Usage;
            }

            var options = new InstallOptions(Switch(graphicsWanted, parsed.GetValue(withoutGraphics)), Switch(crashWanted, parsed.GetValue(withoutCrashFixes)), choice, size, interfaceChoice, CommandKit.Choice(parsed, saveFix) switch { "observe" => SaveFixChoice.Observe, "on" => SaveFixChoice.On, "off" => SaveFixChoice.Off, _ => SaveFixChoice.Keep }, GraphicsFixAuto: graphicsWanted == "auto", Hud: hudChoice);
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
        return install;
    }

    /// <summary>The uninstall and restore commands: one builder, as they share their options and their flow.</summary>
    private static (Command Uninstall, Command Restore) RemovalCommands(CommandKit kit)
    {
        var host = kit.Host;
        var services = kit.Services;
        var gameDir = kit.GameDir;
        var log = kit.Log;
        var inspector = kit.Inspector;
        var journals = kit.Journals;
        var engine = kit.Engine;
        ChangeSwitches Switches(ParseResult parsed) => kit.Switches(parsed);
        Command Changing(Command command) => kit.Changing(command);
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
        return (uninstall, restoreCommand);
    }

    /// <summary>The verify command.</summary>
    private static Command VerifyCommand(CommandKit kit)
    {
        var host = kit.Host;
        var services = kit.Services;
        var gameDir = kit.GameDir;
        var noColor = kit.NoColor;
        var json = kit.Json;
        var log = kit.Log;
        var inspector = kit.Inspector;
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
        return verify;
    }

    /// <summary>The status command.</summary>
    private static Command StatusCommand(CommandKit kit)
    {
        var host = kit.Host;
        var services = kit.Services;
        var gameDir = kit.GameDir;
        var noColor = kit.NoColor;
        var json = kit.Json;
        var log = kit.Log;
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
        return status;
    }

    /// <summary>The doctor command.</summary>
    private static Command DoctorCommand(CommandKit kit)
    {
        var host = kit.Host;
        var services = kit.Services;
        var gameDir = kit.GameDir;
        var noColor = kit.NoColor;
        var json = kit.Json;
        var log = kit.Log;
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
        return doctor;
    }

    /// <summary>The run command: starts the game, waits, then shows what verify shows.</summary>
    private static Command RunCommand(CommandKit kit)
    {
        var host = kit.Host;
        var services = kit.Services;
        var gameDir = kit.GameDir;
        var noColor = kit.NoColor;
        var json = kit.Json;
        var yes = kit.Yes;
        var noInput = kit.NoInput;
        var resolution = kit.Resolution;
        var log = kit.Log;
        var inspector = kit.Inspector;
        var journals = kit.Journals;
        var engine = kit.Engine;
        var noWait = new Option<bool>("--no-wait") { Description = "Start the game and return at once, without waiting for it to close." };
        var run = new Command("run", "Start the game, wait until it is closed, then show what Relight did in that session (what 'verify' shows). Ctrl+C stops the waiting, never the game.") { noWait, resolution, json, yes, noInput };
        run.SetAction(async (parsed, _) =>
        {
            // With --json the one JSON document is the only thing on stdout; what people read goes to stderr.
            var asJson = parsed.GetValue(json);
            var screen = Screen.For(asJson ? host.Error : host.Out, host, parsed.GetValue(noColor));
            ChangeReport? sized = null;
            int Ended(ExitCode code, string outcome, string summary, DoctorReport? verified = null, GameLifetime? lived = null)
            {
                if (asJson)
                {
                    JsonOutput.Write(host.Out, host.Version, "run", new RunReport(outcome, summary, sized, verified)
                    {
                        Seconds = lived is null ? null : Math.Floor(lived.Lived.TotalSeconds * 10) / 10,    // cut, as LivedText: never past a limit it is under
                        ExitCode = lived?.ExitCodeText,
                        Crash = lived?.Crash is { } crash ? GameLifetime.Describe(crash, host.Profiles.Profile.ExeName) : null,
                    });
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
                : NotSteams(state.Exe) is { } exeProblem ? exeProblem
                : state.Relight.Status == RelightStatus.NotInstalled ? "Relight is not installed in this game. Run 'relight install' first (or start the game from Steam as usual)."
                : state.Relight.Status != RelightStatus.Installed ? "Relight's install is not in order: " + state.Relight.Summary + " Run 'relight verify' to see what to do."
                : null;
            if (refusal is not null)
            {
                await host.Error.WriteLineAsync(refusal);
                return Ended(ExitCode.Refused, "refused", refusal);
            }

            // --resolution: install's own plan for that size, question and lock; then the start. The shortcut only
            // when that plan has nothing to do: the record alone may say the size while the disk says another
            // (final differential review F3); ChangeFlow ends a plan that turns out to be a no-op with exit 0.
            if (asked is var (choice, size))
            {
                var planner = services.GetRequiredService<InstallPlanner>();
                var options = new InstallOptions(Resolution: choice, Size: size);
                var wantedPlan = planner.Plan(state, options, host.Version);
                if (wantedPlan.Refusals.Count == 0 && wantedPlan.NothingToDo)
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

            if (asked is null && state.Elevated)
            {
                await host.Error.WriteLineAsync(GameFiles.ElevatedRunWarning); // said, not refused: nothing is changed (M5e audit L6)
            }

            if (host.Processes.IsRunning(FlawlessWidescreenCheck.ProcessName))
            {
                await host.Error.WriteLineAsync(FlawlessWidescreenCheck.Warning); // H-K3: said, not refused
            }

            // Through Steam when Steam knows this folder as the game's; directly for any other copy.
            var viaSteam = state.Location.Source == LocationSource.Steam;
            var exePath = host.Files.Path.Combine(state.Location.Path!, exe);

            // The exe is fingerprinted once more right before the start: it may have been swapped since the first
            // look, while a question was on screen or the size was being changed (M5e A3).
            if (NotSteams(inspector.ReadExe(state.Location.Path!)) is { } swapped)
            {
                await host.Error.WriteLineAsync(swapped);
                return Ended(ExitCode.Refused, "refused", swapped);
            }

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

            // When the loader's log was last written: a log older than the process just watched is an earlier start's.
            DateTimeOffset? LogWritten()
            {
                var path = services.GetRequiredService<StateReader>().InGame(state.Location.Path!, GameFiles.LoaderLog);
                return host.Files.File.Exists(path) ? new DateTimeOffset(DateTime.SpecifyKind(host.Files.File.GetLastWriteTimeUtc(path), DateTimeKind.Utc)) : null;
            }

            screen.Line("Waiting for the game to appear, then for you to close it. Ctrl+C stops the waiting, not the game.");
            IWatchedProcess? watched = null;
            GameLifetime? lifetime;
            try
            {
                // A cold Steam takes its time, and may first show a window of its own. The three minutes are shared
                // with a wait after Steam's stub handed the start on (below).
                var waited = 0;
                for (; ; )
                {
                    var appeared = false;
                    for (; waited < 180 && !appeared; waited++)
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

                    // Held, so that its start, end and exit code can be read once it has gone (M5f).
                    watched = host.Processes.Watch(process, exePath);

                    // Closed means gone for ten looks in a row: Steam's wrapper may end the first process
                    // and start the game again a few seconds later (H-C33). The newest process is the one held.
                    const int SteadyPolls = 10;
                    for (var gone = 0; gone < SteadyPolls;)
                    {
                        var running = host.Processes.IsRunningFrom(process, exePath);
                        if (running && (watched is null || watched.Ending() is not null) && host.Processes.Watch(process, exePath) is { } newer)
                        {
                            if (watched is not null && newer.Id == watched.Id)
                            {
                                if (!ReferenceEquals(newer, watched))
                                {
                                    newer.Dispose();
                                }
                            }
                            else
                            {
                                watched?.Dispose();
                                watched = newer;
                            }
                        }

                        gone = running ? 0 : gone + 1;
                        if (gone < SteadyPolls)
                        {
                            await delay(TimeSpan.FromSeconds(1), host.Cancel);
                        }
                    }

                    lifetime = GameLifetime.Of(watched, services.GetRequiredService<ICrashLog>(), exe);
                    watched?.Dispose();
                    watched = null;

                    // Started directly with Steam closed, the exe is Steam's stub: it starts Steam and ends at once with
                    // code 0, before the game's own code ran (no "gate reached" in the loader's log), and a cold Steam
                    // may take longer than the ten looks to start the game again. That is no failed start: wait for the
                    // game, within the same three minutes (C# review 1).
                    if (lifetime is not null && lifetime.HandedOn(inspector.Inspect(parsed.GetValue(gameDir)).Relight.LastRun, LogWritten()) && waited < 180)
                    {
                        screen.Line($"The first process ended after {lifetime.LivedText} before the game's own code ran: Steam is starting the game. Waiting for it.");
                        log.LogInformation("run: handed on after {Seconds} s", lifetime.Lived.TotalSeconds);
                        continue;
                    }

                    break;
                }
            }
            catch (OperationCanceledException)
            {
                watched?.Dispose();
                screen.Line("Stopped waiting. The game was left alone. Run 'relight verify' after you have closed it.");
                return Ended(ExitCode.Cancelled, "stopped-waiting", "Stopped waiting; the game was left alone.");
            }

            // An early end (15 s of the process) is called a failed start only with a sign of failure; the crash guard's
            // own rule is another one (10 s from "applying" to "exit"): the two numbers are told apart in GameLifetime (L1).
            var after = inspector.Inspect(parsed.GetValue(gameDir));
            var logWritten = LogWritten();
            var early = lifetime is { Early: true };
            var crashed = early && lifetime!.Failed(after.Relight.LastRun, logWritten);
            var closed = lifetime is null ? "The game has been closed." : early
                ? $"The game ended after {lifetime.LivedText}{(lifetime.ExitCodeText is { } shown ? $" (exit code {shown})" : string.Empty)}: {(crashed ? "a failed start." : $"an early end, within {GameLifetime.EarlyEnd.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} s of its start.")}"
                : $"The game has been closed (it ran {lifetime.LivedText}).";
            screen.Line(Spectre.Console.Markup.Escape(closed));    // text from the PC (the exit code's form), never markup
            if (early)
            {
                // The game's C runtime turns a crash into an orderly close, so the log's "exit" alone proves little.
                // The module and the offset are Windows' event text: escaped, or a file name with square brackets
                // would be read as markup (F1: "odd[1].dll" threw, "x[red]y[/]" was obeyed).
                screen.Line(Spectre.Console.Markup.Escape(lifetime!.Crash is { } crash
                    ? $"Windows recorded a crash of this start: in {GameLifetime.Describe(crash, exe)}."
                    : "Windows has no crash record of it (yet, or none it lets Relight read)."));
                var ownLog = lifetime.OwnLog(logWritten);
                if (ownLog && after.Relight.LastRun.Stopped() is { } stopped)
                {
                    // L2: the crash guard skipped this start (or Relight is switched off): the game ran without Relight's changes.
                    screen.Line(Spectre.Console.Markup.Escape($"Relight had applied nothing on that start: the loader {stopped}.{(viaSteam ? string.Empty : " If Steam is starting the game now, run 'relight verify' after you have closed it.")}"));
                }
                else if (!crashed && ownLog && after.Relight.LastRun.ExitTime() is not null && after.Relight.LastRun.QuickExit() is null && after.Relight.LastRun.GateReached && !after.Relight.LastRun.HudEndedEarly())
                {
                    screen.Line($"Relight's crash guard does not count this start: its log ends in an ordinary close {(Relight.Core.Games.LoaderRun.QuickExitMs / 1000).ToString(System.Globalization.CultureInfo.InvariantCulture)} s or more after Relight began changing the game. The next start applies everything again.");
                }

                screen.Line("Run 'relight report' now and send the zip: it keeps the logs of this start, which the next start replaces.");
            }

            screen.Line();
            var report = services.GetRequiredService<Verifier>().Verify(after);
            if (!asJson)
            {
                DoctorView.Render(screen, report, "Verify", "The install is whole.", "{0} thing(s) worth a look; nothing is broken.", "{0} problem(s) found.");
            }

            log.LogInformation("run: verify healthy={Healthy} early={Early}", report.Healthy, early);
            return early
                ? Ended(ExitCode.Failure, "ended-early", closed, report, lifetime)
                : Ended(report.Healthy ? ExitCode.Ok : ExitCode.Failure, "closed", closed, report, lifetime);
        });
        return run;
    }

    /// <summary>Why run will not start this exe, or null when it is Steam's own build.</summary>
    private static string? NotSteams(ExeInfo exe) => exe is { Kind: ExeKind.Known, Supported: true }
        ? null
        : $"The game's exe is not Steam's own ({exe.Label}), so the game was not started. Relight only starts a game it can identify. Run 'relight doctor' to see what changed.";

    /// <summary>The about command.</summary>
    private static Command AboutCommand(CommandKit kit)
    {
        var host = kit.Host;
        var noColor = kit.NoColor;
        var json = kit.Json;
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
        return about;
    }

    /// <summary>The report command.</summary>
    private static Command ReportCommand(CommandKit kit)
    {
        var host = kit.Host;
        var services = kit.Services;
        var gameDir = kit.GameDir;
        var noColor = kit.NoColor;
        var log = kit.Log;
        var inspector = kit.Inspector;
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
        return report;
    }
}
