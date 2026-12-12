namespace Relight.Core.About;

/// <summary>Someone whose work Relight builds on.</summary>
public sealed record Credit(string Who, string Work, string Licence, string Use, string Link);

/// <summary>The credits, kept in code so the tool can always show them.</summary>
public static class Credits
{
    /// <summary>Everyone Relight builds on. Kept in step with CREDITS.md by a test.</summary>
    public static IReadOnlyList<Credit> All { get; } =
    [
        new("RaymanGT (RayesDiyab)", "KMRP - KOTOR Modern Restoration Patch", "GPL-3.0", "Relight is derived from it: engine changes, hook tables, layout engine.", "github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch"),
        new("Lane Dibello and contributors", "KotOR Patch Manager", "MIT", "The in-memory patch loader and its crash fixes.", "github.com/LaneDibello/Kotor-Patch-Manager"),
        new("VexFlint", "KotOR1 Engine Fixes", "see project", "Original research behind several crash fixes.", "deadlystream.com/files/file/3023-kotor1-engine-fixes"),
        new("Synchro", "K1 Modern Driver Compatibility", "MPL-2.0", "The graphics fix for modern Intel and AMD drivers, bundled unmodified.", "codeberg.org/Synchro/kotor-modern-driver-compatibility"),
        new("ndix UR", "KotOR High Resolution Menus", "GPL-3.0", "The menu layout rules that widescreen menus derive from.", "deadlystream.com/files/file/1159-kotor-high-resolution-menus"),
        new("D3M0", "High FPS Fixes", "MIT", "Optional fix for screens faster than 60 Hz.", "github.com/LaneDibello/Kotor-Patch-Manager"),
    ];
}
