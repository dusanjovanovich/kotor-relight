using System.Reflection;
using Relight.Core.About;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// The layering rules from ARCHITECTURE.md, checked on the compiled assemblies.
/// A failure here means a project started depending on something it must not.
/// </summary>
public class ArchitectureTests
{
    private static readonly Assembly Core = typeof(ExitCode).Assembly;
    private static readonly Assembly Infrastructure = typeof(Infrastructure.SystemEnvironment).Assembly;
    private static readonly Assembly Windows = typeof(Infrastructure.Windows.WindowsRegistryStore).Assembly;
    private static readonly Assembly Cli = typeof(Cli.RelightApp).Assembly;

    private static string[] References(Assembly assembly) => [.. assembly.GetReferencedAssemblies().Select(a => a.Name!)];

    [Fact]
    public void Core_depends_on_no_other_relight_project_and_no_console_library()
    {
        var references = References(Core);

        Assert.DoesNotContain(references, r => r.StartsWith("Relight.", StringComparison.Ordinal) || r == "relight");
        Assert.DoesNotContain("Spectre.Console", references);
        Assert.DoesNotContain("System.CommandLine", references);
        Assert.DoesNotContain("System.Console", references);
        Assert.DoesNotContain("Microsoft.Win32.Registry", references);
    }

    [Fact]
    public void Adapters_depend_on_core_only()
    {
        foreach (var assembly in new[] { Infrastructure, Windows })
        {
            var relight = References(assembly).Where(r => r.StartsWith("Relight.", StringComparison.Ordinal) || r == "relight");
            Assert.Equal(["Relight.Core"], relight);
            Assert.DoesNotContain("Spectre.Console", References(assembly));
        }
    }

    [Fact]
    public void Only_the_cli_draws_on_the_console()
    {
        Assert.Contains("Spectre.Console", References(Cli));
        Assert.Contains("System.CommandLine", References(Cli));
    }

    [Fact]
    public void No_shipped_assembly_references_networking()
    {
        string[] banned = ["System.Net.Http", "System.Net.Sockets", "System.Net.Requests", "System.Net.WebClient", "System.Net.NameResolution", "System.Net.Ping"];

        foreach (var assembly in new[] { Core, Infrastructure, Windows, Cli })
        {
            Assert.Empty(References(assembly).Intersect(banned));
        }
    }

    [Fact]
    public void The_banned_api_lists_are_named_so_the_analyzer_reads_them()
    {
        // The analyzer only picks up files called BannedSymbols*.txt. With any other name the
        // bans are silently off (this happened once; see docs/history.md, M1).
        var files = Directory.GetFiles(Path.Combine(RepoPaths.Root, "eng", "banned"));
        var props = File.ReadAllText(Path.Combine(RepoPaths.Root, "Directory.Build.props"));

        Assert.NotEmpty(files);
        Assert.All(files, file =>
        {
            Assert.StartsWith("BannedSymbols.", Path.GetFileName(file), StringComparison.Ordinal);
            Assert.Contains("eng/banned/" + Path.GetFileName(file), props, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Everyone_credited_in_the_tool_is_credited_in_the_repository()
    {
        var file = File.ReadAllText(Path.Combine(RepoPaths.Root, "CREDITS.md"));

        Assert.All(Credits.All, credit =>
        {
            Assert.Contains(credit.Who, file, StringComparison.Ordinal);
            Assert.Contains(credit.Licence, file, StringComparison.Ordinal);
        });
    }
}
