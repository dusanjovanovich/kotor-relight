using System.IO.Abstractions;
using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.Core.Doctor;

/// <summary>
/// Has Windows kept copies of the game's files in VirtualStore? When an old 32-bit program may not
/// write to its own folder, Windows quietly redirects the writes to
/// %LOCALAPPDATA%\VirtualStore\&lt;the folder without its drive&gt;, and from then on the program reads
/// those copies instead of the files in the game folder: settings and saves Relight never sees,
/// and a relight folder that is not the one installed (finding H-K2). This check only reads.
/// </summary>
public sealed class VirtualStoreCheck(IFileSystem files, IEnvironment environment, IGameProfileProvider profiles) : IDoctorCheck
{
    public string Id => "virtualstore";

    public string Title => "VirtualStore";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        var local = environment.GetVariable("LOCALAPPDATA");
        if (string.IsNullOrWhiteSpace(local) || state.Location.Path is not { } game)
        {
            return new CheckResult(Id, Title, CheckStatus.Skip, "Not on Windows.");
        }

        var root = files.Path.GetPathRoot(game) ?? string.Empty;
        var store = files.Path.Combine(local, "VirtualStore", game[root.Length..].TrimStart('/', '\\'));
        var found = new List<string>();
        if (files.File.Exists(files.Path.Combine(store, profiles.Profile.IniName)))
        {
            found.Add(profiles.Profile.IniName);
        }

        foreach (var folder in new[] { "saves", GameFiles.Config.Split('/')[0] })
        {
            if (files.Directory.Exists(files.Path.Combine(store, folder)))
            {
                found.Add(folder);
            }
        }

        return found.Count == 0
            ? new CheckResult(Id, Title, CheckStatus.Pass, "No copies of the game's files in Windows' VirtualStore.")
            : new CheckResult(Id, Title, CheckStatus.Warn,
                $"Windows keeps its own copies of {string.Join(", ", found)} in {store}. The game may read those instead of the ones in the game folder, so settings, saves or Relight's files there win over what Relight installed.",
                "Do not delete that folder blindly: your newest saves may be there. Copy what you want to keep from it into the game folder, then move the VirtualStore folder away and start the game. See the user guide, \"VirtualStore\".");
    }
}
