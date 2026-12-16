namespace Relight.Core.Ports;

/// <summary>
/// Whether the console Relight writes to understands escape codes (colour, bold). On Windows a console has that off
/// until a program switches it on, and the legacy console ("Use legacy console" in its properties) cannot switch it on
/// at all. Escape codes written to a console with it off show as text, so Relight then writes plain (M5c/X5). The console's mode is shared with the shell that started Relight, so what
/// is switched on for this run is put back at its end, as the code page is (H-C36).
/// </summary>
public interface IConsoleEscapes
{
    /// <summary>
    /// True when escape codes written to standard output are understood: already on, or switched on now for this run
    /// (only that one switch is added to the console's mode). False when there is no console, the output goes to a
    /// file or a pipe, or the console refuses. The first answer holds until <see cref="Restore"/>. Never throws.
    /// </summary>
    bool Enable();

    /// <summary>Puts the console's mode back as it was before <see cref="Enable"/> changed it; nothing when it changed nothing. Never throws.</summary>
    void Restore();
}
