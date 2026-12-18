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
public static partial class RelightApp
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
        finally
        {
            // The console's mode is the shell's too: what was switched on for colour is put back (M5c/X5).
            host.Escapes?.Restore();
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
        services.AddSingleton(host.Token ?? new SimulatedProcessToken());
        services.AddSingleton(host.Folders ?? new SimulatedFolderIdentity());
        services.AddSingleton<GameLocator>();
        services.AddSingleton<JournalStore>();
        services.AddSingleton<StateReader>();
        services.AddSingleton<GameInspector>();
        services.AddSingleton<InstallPlanner>();
        services.AddSingleton<RemovalPlanner>();
        services.AddSingleton<ReportBuilder>();
        services.AddSingleton<ChangeEngine>();
        services.AddSingleton<Verifier>();

        // Doctor checks run in this order. Add new ones here (docs/internals.md says how).
        services.AddSingleton<IDoctorCheck, PlatformCheck>();
        services.AddSingleton<IDoctorCheck, ElevationCheck>();
        services.AddSingleton<IDoctorCheck, ThisCopyCheck>();
        services.AddSingleton<IDoctorCheck, GameFoundCheck>();
        services.AddSingleton<IDoctorCheck, ExeBuildCheck>();
        services.AddSingleton<IDoctorCheck, GameNotRunningCheck>();
        services.AddSingleton<IDoctorCheck, ConflictsCheck>();
        services.AddSingleton<IDoctorCheck, OtherFilesCheck>();
        services.AddSingleton<IDoctorCheck, FlawlessWidescreenCheck>();
        services.AddSingleton<IDoctorCheck, VideoLibraryCheck>();
        services.AddSingleton<IDoctorCheck, CompatibilityModeCheck>();
        services.AddSingleton<IDoctorCheck, FaultTolerantHeapCheck>();
        services.AddSingleton<IDoctorCheck, SettingsFileCheck>();
        services.AddSingleton<IDoctorCheck, GamePathCheck>();
        services.AddSingleton<IDoctorCheck, VirtualStoreCheck>();
        services.AddSingleton<IDoctorCheck, ScreenCheck>();
        services.AddSingleton<IDoctorCheck, GraphicsCardCheck>();
        services.AddSingleton<IDoctorCheck, RelightInstallCheck>();
        services.AddSingleton<IDoctorCheck, LastRunCheck>();
        services.AddSingleton<DoctorRunner>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    internal static RootCommand BuildCommands(AppHost host, IServiceProvider services)
    {
        var kit = new CommandKit(host, services);
        var gameDir = kit.GameDir;
        var noColor = kit.NoColor;
        var status = StatusCommand(kit);
        var doctor = DoctorCommand(kit);
        var install = InstallCommand(kit);
        var verify = VerifyCommand(kit);
        var (uninstall, restoreCommand) = RemovalCommands(kit);
        var run = RunCommand(kit);
        var report = ReportCommand(kit);
        var about = AboutCommand(kit);

        var root = new RootCommand("Relight - Knights of the Old Republic (Steam), reforged for modern Windows.\n\nExit codes: 0 done; 1 a check failed, a change was undone, or something on this PC blocked the command (a file in use, a folder it may not write); 2 the command line was not understood; 3 refused, nothing changed; 4 incomplete, see the output; 70 a fault in Relight itself (a crash file says more); 130 cancelled.")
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
        Signature(plan.Journal) + Whole(plan.Steps) + $"|fresh:{plan.Fresh}|guard:{plan.ClearGuard}|copy:{plan.CopySavesAs}|ini-backup:{plan.BackUpSettingsFile}|retired:{Signature(plan.Retired)}|registry-now:{string.Join('|', plan.RegistryNow ?? [])}",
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
            OpKind.RegistryTokenRemoved => $"registry  {o.Target}: mode {o.Key} taken off: {Short(o.Before)} -> {Short(o.After)}",
            _ => $"registry  {o.Target}: flag {o.Key}",
        })];
    }
}
