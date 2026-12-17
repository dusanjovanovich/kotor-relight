using System.Text.RegularExpressions;
using Relight.TestKit;

namespace Relight.Cli.Tests;

/// <summary>
/// The composition root, read as text: Program.cs is the one place the real machine is wired in, and no test runs it.
/// An optional port that it leaves out is quietly replaced by a simulation (RelightApp.BuildServices), so the real
/// program would behave as on the Mac. That happened: the folder identity of H-C36 (junction) was built and not passed
/// until M11.
/// </summary>
public class WiringTests
{
    [Fact]
    public void The_real_program_passes_every_port_of_the_app_host_by_name()
    {
        var program = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "Relight.Cli", "Program.cs"));
        var construction = program[program.IndexOf("new AppHost(", StringComparison.Ordinal)..];
        construction = construction[..construction.IndexOf(");", StringComparison.Ordinal)];

        var ports = typeof(AppHost).GetConstructors().Single().GetParameters()
            .Where(p => p.HasDefaultValue && p.ParameterType.IsInterface && p.ParameterType.Namespace == "Relight.Core.Ports")
            .Select(p => p.Name!)
            .ToList();

        Assert.NotEmpty(ports); // a positional port cannot be left out: the build would fail
        // The whole name, at the start of an argument, given something: "OtherToken: x" or "Token: null" does not count.
        Assert.All(ports, name => Assert.Matches(new Regex($@"(^|[\s,(]){Regex.Escape(name)}:\s*(?!null\b)[^\s,)]", RegexOptions.Multiline), construction));
    }
}
