using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Relight.Cli.Output;
using Relight.Cli.Terminal;
using Relight.Core;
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
        services.AddSingleton<GameLocator>();
        services.AddSingleton<GameInspector>();

        // Doctor checks run in this order. Add new ones here (see the add-check skill).
        services.AddSingleton<IDoctorCheck, PlatformCheck>();
        services.AddSingleton<IDoctorCheck, GameFoundCheck>();
        services.AddSingleton<IDoctorCheck, ExeBuildCheck>();
        services.AddSingleton<IDoctorCheck, GameNotRunningCheck>();
        services.AddSingleton<IDoctorCheck, ConflictsCheck>();
        services.AddSingleton<IDoctorCheck, CompatibilityModeCheck>();
        services.AddSingleton<IDoctorCheck, SettingsFileCheck>();
        services.AddSingleton<IDoctorCheck, GamePathCheck>();
        services.AddSingleton<DoctorRunner>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    internal static RootCommand BuildCommands(AppHost host, IServiceProvider services)
    {
        var gameDir = new Option<string?>("--game-dir") { Description = "Use this game folder instead of looking in Steam.", Recursive = true, HelpName = "folder" };
        var json = new Option<bool>("--json") { Description = "Print the result as JSON (for scripts).", Recursive = true };
        var noColor = new Option<bool>("--no-color") { Description = "Plain text, no colour.", Recursive = true };
        var log = services.GetRequiredService<ILogger>();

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
            status,
            doctor,
            about,
        };
        root.SetAction(parsed =>
        {
            HomeView.Render(Screen.For(host.Out, host, parsed.GetValue(noColor)), host.Version);
            return (int)ExitCode.Ok;
        });
        return root;
    }
}
