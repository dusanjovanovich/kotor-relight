namespace Relight.Core.Ports;

/// <summary>
/// What the Windows console adapter decides about escape codes (M5c/X5), apart from the three calls that reach the
/// console (which run on Windows only, in Relight.Infrastructure.Windows), so that it can be tested anywhere. Escape
/// codes are on when the console's output mode has escape-code processing (ENABLE_VIRTUAL_TERMINAL_PROCESSING); when it
/// is off, that one switch is added and nothing else, and the mode found is put back on <see cref="Restore"/>.
/// </summary>
/// <param name="output">Standard output's handle: 0 or -1 when there is none.</param>
/// <param name="getMode">The console's mode on that handle; null when it is no console (a file, a pipe) or cannot be read.</param>
/// <param name="setMode">Sets the mode; false when the console refuses it (the legacy console does not know the switch).</param>
public sealed class ConsoleEscapesSwitch(Func<nint> output, Func<nint, uint?> getMode, Func<nint, uint, bool> setMode) : IConsoleEscapes
{
    /// <summary>ENABLE_VIRTUAL_TERMINAL_PROCESSING: the console reads escape codes instead of showing them.</summary>
    public const uint VirtualTerminalProcessing = 0x0004;

    private bool? answer;
    private nint changed;
    private uint original;

    /// <inheritdoc />
    public bool Enable()
    {
        answer ??= TryEnable();
        return answer.Value;
    }

    /// <inheritdoc />
    public void Restore()
    {
        if (changed != 0)
        {
            _ = setMode(changed, original); // a console that went away has nothing to put back
        }

        changed = 0;
        answer = null;
    }

    private bool TryEnable()
    {
        var handle = output();
        if (handle == 0 || handle == -1 || getMode(handle) is not { } mode)
        {
            return false;
        }

        if ((mode & VirtualTerminalProcessing) != 0)
        {
            return true;
        }

        if (!setMode(handle, mode | VirtualTerminalProcessing))
        {
            return false;
        }

        changed = handle;
        original = mode;
        return true;
    }
}
