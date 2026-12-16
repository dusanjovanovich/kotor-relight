using System.IO.Abstractions;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.Core.Doctor;

/// <summary>
/// Files of other mods that Relight never refuses but that are worth knowing about (M5e A4): ASI plugins where
/// Ultimate ASI Loader looks for them (H-K5), OpenGL wrappers in the game folder, interface files in Override, and the
/// leftovers of a widescreen patch made on disk (the hi-res patcher, "Route C"). Warnings only. This check reads the game folder itself
/// (a few names and patterns, no file contents), like <see cref="VirtualStoreCheck"/>.
/// </summary>
public sealed class OtherFilesCheck(IFileSystem files) : IDoctorCheck
{
    private const int Listed = 5;

    private static readonly string[] AsiFolders = ["scripts", "plugins", "update"];

    private static readonly string[] Wrappers = ["opengl32.dll", "atioglxx.dll"];

    private static readonly string[] PatcherFiles = ["hires_patcher.exe", "swkotorc.undom1"];

    public string Id => "other-files";

    public string Title => "Other mods' files";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        var game = state.Location.Path!;
        var found = new List<string>();
        var advice = new List<string>();
        var unlisted = new List<string>();

        // Synchro's fix in the game folder itself is the other-mods check's conflict; anywhere else it is one plugin of many.
        var asi = Names(game, "*.asi", unlisted).Where(n => !n.Equals("k1-modern-driver-compatibility.asi", StringComparison.OrdinalIgnoreCase))
            .Concat(AsiFolders.SelectMany(sub => Names(files.Path.Combine(game, sub), "*.asi", unlisted).Select(n => sub + "\\" + n)))
            .ToList();
        if (asi.Count > 0)
        {
            found.Add("ASI plugins: " + List(asi));
            advice.Add("An ASI loader loads these into the game, and they may overlap with Relight's fixes; a second copy of the graphics fix (k1-modern-driver-compatibility.asi) must not run. Move away the ones you do not use.");
        }

        var wrappers = Wrappers.Where(n => files.File.Exists(files.Path.Combine(game, n))).ToList();
        if (wrappers.Count > 0)
        {
            found.Add("OpenGL wrappers: " + List(wrappers));
            advice.Add("A replaced opengl32.dll (ReShade and other OpenGL hooks) or atioglxx.dll (an old fix for ATI cards) sits under every picture the game draws, as the graphics fix does. If graphics look wrong or the game crashes, move it away first.");
        }

        // Interface files come from menu mods and widescreen mods alike, not only from an on-disk patch (final M5e F7).
        var menus = Names(files.Path.Combine(game, "Override"), "*.gui", unlisted).Count;
        if (menus > 0)
        {
            found.Add((menus == 1 ? "1 interface file" : $"{menus} interface files") + " in Override (from a menu or widescreen mod)");
            advice.Add("Interface files (.gui) in Override replace the game's menu layouts. Ones made for one fixed size can look wrong with Relight's widescreen; if menus look wrong, move them away, keeping a copy.");
        }

        var leftovers = Names(game, "swkotor.bak*", unlisted).Concat(PatcherFiles.Where(n => files.File.Exists(files.Path.Combine(game, n)))).ToList();
        if (leftovers.Count > 0)
        {
            found.Add("leftovers of a widescreen patch made on disk: " + List(leftovers));
            advice.Add("These come from patching the exe on disk for widescreen (the hi-res patcher) and do nothing now; they can be moved away.");
        }

        if (unlisted.Count > 0)
        {
            // A folder that cannot be listed is not one without such files (differential review M10).
            found.Add("folders that could not be listed: " + List([.. unlisted.Distinct(StringComparer.OrdinalIgnoreCase).Select(f => f == game ? "the game folder" : files.Path.GetFileName(f))]));
            advice.Add("Relight could not see what is in them; check that your user account may open them.");
        }

        return found.Count == 0
            ? new CheckResult(Id, Title, CheckStatus.Pass, "No other plugins, OpenGL wrappers or patch leftovers.")
            : new CheckResult(Id, Title, CheckStatus.Warn, "Found " + string.Join("; ", found) + ". Relight installs anyway.", string.Join(" ", advice));
    }

    private static string List(List<string> names) => names.Count <= Listed ? string.Join(", ", names) : string.Join(", ", names.Take(Listed)) + $" and {names.Count - Listed} more";

    private List<string> Names(string folder, string pattern, List<string> unlisted)
    {
        try
        {
            return files.Directory.Exists(folder) ? [.. files.Directory.EnumerateFiles(folder, pattern).Select(f => files.Path.GetFileName(f)).Order(StringComparer.OrdinalIgnoreCase)] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            unlisted.Add(folder);
            return [];
        }
    }
}

/// <summary>
/// Is Flawless Widescreen running? It changes the game's memory from its own program while the game runs and does
/// what Relight's widescreen does; the KOTOR FAQ links it to memory overflows and damaged saves (H-K3). A warning:
/// it is seen only while it runs.
/// </summary>
public sealed class FlawlessWidescreenCheck(IProcessInspector processes) : IDoctorCheck
{
    /// <summary>Its process name, without ".exe".</summary>
    public const string ProcessName = "FlawlessWidescreen";

    /// <summary>What run says before it starts the game while Flawless Widescreen runs.</summary>
    public const string Warning = "Flawless Widescreen is running. It changes the game's memory from outside while the game runs, does what Relight's widescreen does, and is known for memory overflows and damaged saves with this game. Close it before playing with Relight.";

    public string Id => "flawless-widescreen";

    public string Title => "Flawless Widescreen";

    public bool NeedsGame => false;

    public CheckResult Run(GameState state) => processes.IsRunning(ProcessName)
        ? new CheckResult(Id, Title, CheckStatus.Warn, "Flawless Widescreen is running now. It changes the game's memory from outside while the game runs and does what Relight's widescreen does; the KOTOR FAQ links it to memory overflows and damaged saves.", "Close Flawless Widescreen (and keep it from starting with Windows) before playing with Relight. Do not combine the two.")
        : new CheckResult(Id, Title, CheckStatus.Pass, "Flawless Widescreen is not running.");
}
