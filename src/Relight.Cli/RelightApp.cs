using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Relight.Cli.Output;
using Relight.Cli.Terminal;
using Relight.Core;
using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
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
        var configuration = new InvocationConfiguration { Output = host.Out, Error = host.Error };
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
        services.AddSingleton<GameLocator>();
        services.AddSingleton<JournalStore>();
        services.AddSingleton<StateReader>();
        services.AddSingleton<GameInspector>();
        services.AddSingleton<InstallPlanner>();
        services.AddSingleton<ChangeEngine>();
        services.AddSingleton<Verifier>();

        // Doctor checks run in this order. Add new ones here (see the add-check skill).
        services.AddSingleton<IDoctorCheck, PlatformCheck>();
        services.AddSingleton<IDoctorCheck, GameFoundCheck>();
        services.AddSingleton<IDoctorCheck, ExeBuildCheck>();
        services.AddSingleton<IDoctorCheck, GameNotRunningCheck>();
        services.AddSingleton<IDoctorCheck, ConflictsCheck>();
        services.AddSingleton<IDoctorCheck, VideoLibraryCheck>();
        services.AddSingleton<IDoctorCheck, CompatibilityModeCheck>();
        services.AddSingleton<IDoctorCheck, SettingsFileCheck>();
        services.AddSingleton<IDoctorCheck, GamePathCheck>();
        services.AddSingleton<IDoctorCheck, ScreenCheck>();
        services.AddSingleton<IDoctorCheck, RelightInstallCheck>();
        services.AddSingleton<IDoctorCheck, LastRunCheck>();
        services.AddSingleton<DoctorRunner>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    internal static RootCommand BuildCommands(AppHost host, IServiceProvider services)
    {
        var gameDir = new Option<string?>("--game-dir") { Description = "Use this game folder instead of looking in Steam.", Recursive = true, HelpName = "folder" };
        var json = new Option<bool>("--json") { Description = "Print the result as JSON (for scripts).", Recursive = true };
        var noColor = new Option<bool>("--no-color") { Description = "Plain text, no colour.", Recursive = true };
        var dryRun = new Option<bool>("--dry-run") { Description = "Show what would be done, then stop without changing anything.", Recursive = true };
        var yes = new Option<bool>("--yes", "-y") { Description = "Do it without asking (needed when there is no terminal).", Recursive = true };
        var noInput = new Option<bool>("--no-input") { Description = "Never ask a question; refuse instead.", Recursive = true };
        var verbosity = new Option<Verbosity>("--verbosity") { Description = "How much to print: quiet, normal or detailed.", Recursive = true, DefaultValueFactory = _ => Verbosity.Normal };
        var log = services.GetRequiredService<ILogger>();
        var inspector = services.GetRequiredService<GameInspector>();
        var journals = services.GetRequiredService<JournalStore>();
        var engine = services.GetRequiredService<ChangeEngine>();
        ChangeSwitches Switches(ParseResult parsed) => new(parsed.GetValue(json), parsed.GetValue(noColor), parsed.GetValue(dryRun), parsed.GetValue(yes), parsed.GetValue(noInput), parsed.GetValue(verbosity));

        var withoutGraphics = new Option<bool>("--without-graphics-fix") { Description = "Install with the graphics fix switched off." };
        var withoutCrashFixes = new Option<bool>("--without-crash-fixes") { Description = "Install with the crash fixes switched off." };
        var resolution = new Option<string?>("--resolution") { Description = "Widescreen: 'native' (the screen's size now), a size such as 1920x1200, or 'off'. Not given: keep what is set up.", HelpName = "size" };
        var uiScale = new Option<string?>("--ui-scale") { Description = "Menus and text: 'auto' enlarges them by a whole number for the screen size (needs --resolution), 'off' keeps the original size. Not given: keep what is set up.", HelpName = "auto|off" };
        var install = new Command("install", "Install Relight into the game: shows the plan, asks, then makes the changes. Also repairs and updates.") { withoutGraphics, withoutCrashFixes, resolution, uiScale };
        install.SetAction(parsed =>
        {
            var wanted = parsed.GetValue(resolution);
            var size = ScreenSize.Parse(wanted);
            var choice = wanted is null ? ResolutionChoice.Keep
                : string.Equals(wanted, "off", StringComparison.OrdinalIgnoreCase) ? ResolutionChoice.Off
                : string.Equals(wanted, "native", StringComparison.OrdinalIgnoreCase) ? ResolutionChoice.Native
                : ResolutionChoice.Exact;
            if (choice == ResolutionChoice.Exact && size is null)
            {
                host.Error.WriteLine($"--resolution: '{wanted}' is not 'native', 'off' or a size such as 1920x1200.");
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

            var options = new InstallOptions(!parsed.GetValue(withoutGraphics), !parsed.GetValue(withoutCrashFixes), choice, size, interfaceChoice.Value);
            InstallPlan? plan = null;
            Proposal Propose()
            {
                var state = inspector.Inspect(parsed.GetValue(gameDir));
                plan = services.GetRequiredService<InstallPlanner>().Plan(state, options, host.Version);
                return new Proposal(
                    "Install",
                    state.Location.Path,
                    state.Location.Path is null ? null : journals.FolderFor(state.Location.Path),
                    plan.Steps,
                    plan.Notes,
                    plan.Refusals,
                    plan.NothingToDo ? "Relight is already installed and up to date. Nothing to do." : null,
                    "The game's exe is not touched. 'relight uninstall' undoes every step.",
                    "Relight is installed. Start the game from Steam, then run 'relight verify'.",
                    Signature(plan.Journal));
            }

            var code = ChangeFlow.Run(host, "install", Switches(parsed), Propose, () => engine.Install(plan!), host.Environment.DataFolder);
            log.LogInformation("install: exit={Code}", code);
            return code;
        });

        Command Removal(string name, string description, bool restore)
        {
            var command = new Command(name, description);
            command.SetAction(parsed =>
            {
                Journal? journal = null;
                Proposal Propose()
                {
                    var state = inspector.Inspect(parsed.GetValue(gameDir));
                    var refusals = new List<string>();
                    var notes = new List<string>();
                    journal = null;
                    if (!state.Location.Found)
                    {
                        refusals.Add(state.Location.Detail + " Point at the game with --game-dir.");
                    }
                    else
                    {
                        try
                        {
                            journal = journals.Read(state.Location.Path!);
                        }
                        catch (InvalidDataException)
                        {
                            refusals.Add($"Relight's record of this install cannot be read. Move {journals.FolderFor(state.Location.Path!)} away and run this again: the files can still be removed without it.");
                        }

                        if (journal is null && refusals.Count == 0)
                        {
                            journal = engine.ForOrphan(state, host.Version);
                            if (journal is not null)
                            {
                                notes.Add("No record of this install was found. The files will be removed; settings changed at install cannot be put back from here.");
                            }
                        }
                    }

                    if (journal is not null && state.GameRunning)
                    {
                        refusals.Add("The game is running. Close it first.");
                    }

                    if (journal is { Schema: > Journal.CurrentSchema })
                    {
                        refusals.Add("This game was set up by a newer Relight. Use that version to remove it.");
                    }

                    // A setting that already had Relight's value before install is not Relight's to undo: leave it out.
                    var steps = journal is null ? [] : journal.Ops.Reverse()
                        .Where(op => op.Kind == OpKind.File || (op.Kind == OpKind.IniKey && op.Before != op.After) || (op.Kind == OpKind.RegistryToken && !StateReader.HasToken(op.Before, op.Key!)))
                        .Select(op => new PlanStep(ChangeEngine.DescribeUndo(op), false)).ToList();
                    var orphan = notes.Count > 0;
                    if (journal is not null)
                    {
                        steps.Add(new PlanStep("Remove the log and settings files that were written while the game ran", false));
                        if (restore)
                        {
                            steps.Add(new PlanStep($"Put {host.Profiles.Profile.IniName} back exactly as it was before install (settings changed since are lost)", false));
                        }

                        if (journal.SavesBackup is not null)
                        {
                            notes.Add($"Your saves in the game folder are not touched. The copy made before install stays at {journal.SavesBackup}");
                        }
                    }

                    return new Proposal(
                        restore ? "Restore" : "Uninstall",
                        state.Location.Path,
                        state.Location.Path is null ? null : journals.FolderFor(state.Location.Path),
                        steps,
                        notes,
                        refusals,
                        journal is null && refusals.Count == 0 ? "Relight is not installed in this game. Nothing to do." : null,
                        restore ? "Afterwards the game folder is as it was before Relight." : "Settings you changed yourself since install are left as they are.",
                        orphan ? "Relight's files are removed." : "Relight is removed. The game is as it was before.",
                        Signature(journal));
                }

                var code = ChangeFlow.Run(host, name, Switches(parsed), Propose, () => engine.Remove(journal!, restore), host.Environment.DataFolder);
                log.LogInformation("{Command}: exit={Code}", name, code);
                return code;
            });
            return command;
        }

        var uninstall = Removal("uninstall", "Remove Relight from the game and put back what it changed.", restore: false);
        var restoreCommand = Removal("restore", "Like uninstall, and also puts the game's settings file back exactly as it was before install.", restore: true);

        var verify = new Command("verify", "Check an install: files, backups, settings, and what happened the last time the game started. Changes nothing.");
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

        var status = new Command("status", "Show the game, its exe, other mods and current settings. Changes nothing.");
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

        var doctor = new Command("doctor", "Run health checks on the game and this PC, and say what to fix. Changes nothing.");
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

        var about = new Command("about", "Credits, licences and what this tool is.");
        about.SetAction(parsed =>
        {
            AboutView.Render(Screen.For(host.Out, host, parsed.GetValue(noColor)), host.Version);
            return (int)ExitCode.Ok;
        });

        var root = new RootCommand("Relight - Knights of the Old Republic (Steam) on modern Windows PCs.")
        {
            gameDir,
            json,
            noColor,
            dryRun,
            yes,
            noInput,
            verbosity,
            status,
            doctor,
            install,
            verify,
            uninstall,
            restoreCommand,
            about,
        };
        root.SetAction(parsed =>
        {
            HomeView.Render(Screen.For(host.Out, host, parsed.GetValue(noColor)), host.Version);
            return (int)ExitCode.Ok;
        });
        return root;
    }

    /// <summary>A short text that changes whenever the planned changes do.</summary>
    private static string Signature(Journal? journal) =>
        journal is null ? string.Empty : string.Join('|', journal.Ops.Select(o => $"{o.Kind}:{o.Target}:{o.Key}:{o.Before}:{o.After}"));
}
