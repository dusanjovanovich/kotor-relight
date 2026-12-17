using Relight.Core.Ports;

namespace Relight.Core.Tests;

/// <summary>
/// M5c/X5: the Windows console adapter's decisions about escape codes, against a pretend console. The calls that reach
/// a real console run on Windows only (<see cref="RealConsoleEscapesTests"/>, first run in CI on 2026-12-17).
/// </summary>
public class ConsoleEscapesSwitchTests
{
    private const uint Processed = 0x0001; // ENABLE_PROCESSED_OUTPUT
    private const uint Wrap = 0x0002;      // ENABLE_WRAP_AT_EOL_OUTPUT
    private const uint Escapes = ConsoleEscapesSwitch.VirtualTerminalProcessing;

    /// <summary>A console with a mode on handle 7, or on every handle with <paramref name="everyHandle"/>.</summary>
    private sealed class PretendConsole(uint? mode, bool refuses = false, bool everyHandle = false)
    {
        public uint? Mode { get; private set; } = mode;

        public List<uint> Sets { get; } = [];

        public ConsoleEscapesSwitch Switch(nint handle = 7) => new(() => handle, h => everyHandle || h == 7 ? Mode : null, (h, m) =>
        {
            Sets.Add(m);
            if (refuses || (!everyHandle && h != 7))
            {
                return false;
            }

            Mode = m;
            return true;
        });
    }

    [Fact]
    public void Escape_codes_that_are_off_are_switched_on_alone_and_the_mode_found_is_put_back()
    {
        var console = new PretendConsole(Processed | Wrap);
        var escapes = console.Switch();

        Assert.True(escapes.Enable());
        Assert.Equal(Processed | Wrap | Escapes, console.Mode); // one switch added, nothing else (no DISABLE_NEWLINE_AUTO_RETURN)
        Assert.True(escapes.Enable());
        Assert.Single(console.Sets); // the first answer holds

        escapes.Restore();
        Assert.Equal(Processed | Wrap, console.Mode);
        escapes.Restore(); // twice: nothing more to put back
        Assert.Equal(2, console.Sets.Count);
    }

    [Fact]
    public void Escape_codes_already_on_are_left_as_they_are_and_nothing_is_put_back()
    {
        var console = new PretendConsole(Processed | Escapes);
        var escapes = console.Switch();

        Assert.True(escapes.Enable());
        escapes.Restore();

        Assert.Empty(console.Sets);
        Assert.Equal(Processed | Escapes, console.Mode);
    }

    [Fact]
    public void A_console_that_refuses_the_switch_gets_plain_output_and_nothing_is_put_back()
    {
        var console = new PretendConsole(Processed, refuses: true); // the legacy console
        var escapes = console.Switch();

        Assert.False(escapes.Enable());
        escapes.Restore();

        Assert.Equal([Processed | Escapes], console.Sets);
        Assert.Equal(Processed, console.Mode);
    }

    [Theory]
    [InlineData(0, true)]    // no standard output: never asked, even of a console that would answer for any handle
    [InlineData(-1, true)]   // INVALID_HANDLE_VALUE: the same
    [InlineData(9, false)]   // a file or a pipe: it has no console mode
    public void Output_that_is_no_console_gets_plain_output_and_is_never_set(int handle, bool answersAnyHandle)
    {
        var console = new PretendConsole(Processed, everyHandle: answersAnyHandle);
        var escapes = console.Switch(handle);

        Assert.False(escapes.Enable());
        escapes.Restore();

        Assert.Empty(console.Sets);
    }

    [Fact]
    public void After_a_restore_the_next_run_asks_again()
    {
        var console = new PretendConsole(Processed);
        var escapes = console.Switch();
        Assert.True(escapes.Enable());
        escapes.Restore();

        Assert.True(escapes.Enable());
        Assert.Equal(Processed | Escapes, console.Mode);
        escapes.Restore();
        Assert.Equal(Processed, console.Mode);
    }
}
