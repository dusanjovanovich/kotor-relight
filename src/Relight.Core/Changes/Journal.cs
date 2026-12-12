using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Relight.Core.Ports;

namespace Relight.Core.Changes;

/// <summary>Where an install or removal stands.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<JournalPhase>))]
public enum JournalPhase
{
    /// <summary>An install started and did not report finishing.</summary>
    Installing,

    /// <summary>Installed.</summary>
    Installed,

    /// <summary>A removal started and did not report finishing.</summary>
    Removing,
}

/// <summary>The kinds of thing Relight changes.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<OpKind>))]
public enum OpKind
{
    /// <summary>A file in the game folder. Before and After are SHA-256 fingerprints; null means "no such file".</summary>
    File,

    /// <summary>One key in the game's ini file. Before and After are values; null means "no such key".</summary>
    IniKey,

    /// <summary>One word in the exe's compatibility flags. Before is the whole value as it was; null means "no value".</summary>
    RegistryToken,
}

/// <summary>One change: what, where, what was there before and what is there after.</summary>
/// <param name="Kind">What kind of thing.</param>
/// <param name="Target">File path relative to the game folder (with /), ini file name, or registry value name.</param>
/// <param name="Before">State before Relight.</param>
/// <param name="After">State Relight sets.</param>
/// <param name="Section">Ini section, for <see cref="OpKind.IniKey"/>.</param>
/// <param name="Key">Ini key or registry token.</param>
/// <param name="Prior">
/// For a file or setting an earlier install wrote differently (an update, or a changed option such
/// as the screen size): that earlier fingerprint or value. Something in this state is still
/// Relight's, so undo may put the original back.
/// </param>
public sealed record JournalOp(OpKind Kind, string Target, string? Before, string? After, string? Section = null, string? Key = null, string? Prior = null);

/// <summary>
/// The record of one install: every change with its before and after. It is written in full before
/// the first change is made, so an interrupted run can always be read, and undone, afterwards.
/// </summary>
/// <param name="Schema">Format version. A tool refuses a journal newer than it understands.</param>
/// <param name="Tool">The Relight version that wrote it.</param>
/// <param name="GamePath">The game folder.</param>
/// <param name="ExeSha256">The exe's fingerprint at install time.</param>
/// <param name="Phase">Where the install stands.</param>
/// <param name="OriginalBinkSha256">Fingerprint of the game's own binkw32.dll.</param>
/// <param name="SavesBackup">Where the saves were copied before the first install, if they were.</param>
/// <param name="Preexisting">Run-time files and folders that existed before install and must survive uninstall.</param>
/// <param name="Ops">The changes, in the order they are made.</param>
public sealed record Journal(
    int Schema,
    string Tool,
    string GamePath,
    string ExeSha256,
    JournalPhase Phase,
    string OriginalBinkSha256,
    string? SavesBackup,
    IReadOnlyList<string> Preexisting,
    IReadOnlyList<JournalOp> Ops)
{
    /// <summary>The newest format this tool reads and writes.</summary>
    public const int CurrentSchema = 1;
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(Journal))]
internal sealed partial class JournalJsonContext : JsonSerializerContext;

/// <summary>
/// Reads and writes journals and backups. They live in Relight's own data folder, one sub-folder per
/// game folder, where Steam's "Verify integrity of game files" cannot touch them.
/// </summary>
public sealed class JournalStore(IFileSystem files, IEnvironment environment)
{
    /// <summary>Relight's folder for one game folder.</summary>
    public string FolderFor(string gamePath)
    {
        var normal = files.Path.GetFullPath(gamePath).TrimEnd('/', '\\').ToUpperInvariant();
        var id = GameFiles.Fingerprint(Encoding.UTF8.GetBytes(normal))[..16];
        return files.Path.Combine(environment.DataFolder, "games", id);
    }

    /// <summary>Where a backup for a game lives.</summary>
    public string BackupPath(string gamePath, string name) => files.Path.Combine(FolderFor(gamePath), "backups", name);

    /// <summary>The journal for a game folder, or null if there is none.</summary>
    /// <exception cref="InvalidDataException">The journal exists but cannot be read.</exception>
    public Journal? Read(string gamePath)
    {
        var path = PathFor(gamePath);
        if (!files.File.Exists(path))
        {
            return null;
        }

        Journal journal;
        try
        {
            journal = JsonSerializer.Deserialize(files.File.ReadAllText(path), JournalJsonContext.Default.Journal)
                ?? throw new InvalidDataException("The journal is empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The journal cannot be read: " + e.Message, e);
        }

        Validate(journal, gamePath);
        return journal;
    }

    /// <summary>
    /// A journal is a file on disk and could be damaged or edited. It is only believed if it is
    /// about this game folder and names nothing but Relight's own files there.
    /// </summary>
    private void Validate(Journal journal, string gamePath)
    {
        static string Trim(string p) => p.TrimEnd('/', '\\');
        var game = Trim(files.Path.GetFullPath(gamePath));
        if (journal.GamePath is null || journal.Ops is null || journal.Preexisting is null
            || !string.Equals(Trim(files.Path.GetFullPath(journal.GamePath)), game, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The journal is not about this game folder.");
        }

        foreach (var op in journal.Ops)
        {
            var ok = op.Kind switch
            {
                OpKind.File => GameFiles.Installed.Contains(op.Target),
                OpKind.IniKey => op.Target.Length > 0 && op.Target.IndexOfAny(['/', '\\', ':']) < 0 && op.Target != ".." && op.Section is not null && op.Key is not null,
                OpKind.RegistryToken => op.Key is not null && string.Equals(Trim(files.Path.GetDirectoryName(op.Target) ?? string.Empty), game, StringComparison.OrdinalIgnoreCase),
                _ => false,
            };
            if (!ok)
            {
                throw new InvalidDataException($"The journal names something that is not Relight's: {op.Target}.");
            }
        }
    }

    /// <summary>Writes the journal (to a temporary file first, then swapped in).</summary>
    public void Write(Journal journal)
    {
        var json = JsonSerializer.Serialize(journal, JournalJsonContext.Default.Journal);
        AtomicFile.Write(files, PathFor(journal.GamePath), Encoding.UTF8.GetBytes(json));
    }

    /// <summary>Removes the journal.</summary>
    public void Delete(string gamePath)
    {
        var path = PathFor(gamePath);
        if (files.File.Exists(path))
        {
            files.File.Delete(path);
        }
    }

    private string PathFor(string gamePath) => files.Path.Combine(FolderFor(gamePath), "journal.json");
}
