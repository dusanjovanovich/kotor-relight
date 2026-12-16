namespace Relight.Core.Ports;

/// <summary>
/// Which folder a path really is. One folder can have several names: a junction left behind when Steam was moved, a
/// symbolic link, a short 8.3 name. Told apart by their text, they made the same game appear twice and gave one game
/// folder two records in Relight's data (H-C36, junction).
/// </summary>
public interface IFolderIdentity
{
    /// <summary>
    /// The folder's final path, as Windows names it with every junction, link and short name followed; null when that
    /// cannot be told (no such folder, no access, not Windows). Never throws: "cannot tell" means "compare by the path
    /// as given", as before.
    /// </summary>
    string? FinalPath(string folder);
}
