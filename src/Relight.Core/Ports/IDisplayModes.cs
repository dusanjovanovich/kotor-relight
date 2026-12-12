namespace Relight.Core.Ports;

/// <summary>One way the screen can be driven.</summary>
/// <param name="Width">Pixels across.</param>
/// <param name="Height">Pixels down.</param>
/// <param name="BitsPerPixel">Colour depth. The game only uses 32.</param>
/// <param name="RefreshRate">Pictures per second.</param>
public sealed record DisplayMode(int Width, int Height, int BitsPerPixel, int RefreshRate);

/// <summary>
/// What the main screen can do. The game does not check: asked for a size, depth and refresh rate
/// that the screen does not offer together, it quietly falls back to a small 4:3 size. So Relight
/// checks before it writes those settings.
/// </summary>
public interface IDisplayModes
{
    /// <summary>How the main screen is driven now, or null when that cannot be read (not on Windows).</summary>
    DisplayMode? Current { get; }

    /// <summary>Every mode the main screen offers. Empty when that cannot be read.</summary>
    IReadOnlyList<DisplayMode> Modes { get; }
}
