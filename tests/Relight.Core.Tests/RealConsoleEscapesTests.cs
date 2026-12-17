using System.Runtime.Versioning;
using Relight.Infrastructure.Windows;

namespace Relight.Core.Tests;

/// <summary>
/// The console's escape codes (M5c/X5) with the real Windows adapter. Windows only, like <see cref="RealLinkTests"/>:
/// skipped elsewhere. NOT RUN YET: written on the Mac on 2026-12-16; the first run is the Windows lane of the first public CI run.
/// A test run's output goes to a pipe, not to a console, which is the case proven here: no escape codes, nothing to put
/// back. A real console (escape codes switched on, then the mode put back) is not checked by any test yet.
/// </summary>
public sealed class RealConsoleEscapesTests
{
    [Fact]
    [SupportedOSPlatform("windows")]
    public void Output_that_goes_to_a_pipe_gets_no_escape_codes_and_nothing_is_put_back()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The console's mode is Windows' own; the CLI tests cover the rest with a fake.");
        Assert.SkipUnless(Console.IsOutputRedirected, "This run writes to a real console, not to a pipe; the first-run walk covers a console.");
        var escapes = new WindowsConsoleEscapes();

        Assert.False(escapes.Enable());
        Assert.False(escapes.Enable()); // the first answer holds

        escapes.Restore();
        escapes.Restore(); // nothing was changed: nothing to put back, and no fault
    }
}
