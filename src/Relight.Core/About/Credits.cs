namespace Relight.Core.About;

/// <summary>Someone whose work Relight builds on.</summary>
public sealed record Credit(string Who, string Work, string Licence, string Use, string Link);

/// <summary>The credits, kept in code so the tool can always show them.</summary>
public static class Credits
{
    /// <summary>Everyone Relight builds on. Kept in step with CREDITS.md by a test.</summary>
    public static IReadOnlyList<Credit> All { get; } =
    [
        new("RaymanGT (RayesDiyab)", "KMRP - KOTOR Modern Restoration Patch", "GPL-3.0", "The research Relight rests on: which places in the game to change, and why. Relight's own code follows its published notes. Its notes also documented the line-breaker fix and the save-buffer leak that Relight's own fixes for them follow.", "github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch"),
        new("Lane Dibello and contributors", "KotOR Patch Manager", "MIT", "The patch format and proxy idea the loader follows, the home of the crash guards, and the first fix for the memory the game loses when it saves.", "github.com/LaneDibello/Kotor-Patch-Manager"),
        new("VexFlint", "Texture Bucket Memory Safety and Grass Buffer Double Free", "MIT", "The four crash guards the loader applies, byte for byte.", "github.com/LaneDibello/Kotor-Patch-Manager"),
        new("Synchro", "K1 Modern Driver Compatibility", "MPL-2.0", "The graphics fix for modern Intel and AMD drivers, bundled unmodified (2.0.1).", "codeberg.org/Synchro/kotor-modern-driver-compatibility"),
        new("ndix UR", "KotOR High Resolution Menus", "GPL-3.0", "The first working account of how the game lays out its menus at other sizes.", "deadlystream.com/files/file/1159-kotor-high-resolution-menus"),
    ];
}
