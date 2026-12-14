using System.Globalization;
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

    /// <summary>
    /// One old compatibility mode Relight took out of the exe's compatibility flags (M5e A2). Key is the word; Before
    /// is the whole value before it was taken out, After the value Relight left (empty when nothing was left, and
    /// then the value is removed). Written only in format 2 records.
    /// </summary>
    RegistryTokenRemoved,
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
/// <param name="IniBackupSha256">
/// Fingerprint of the backup of the game's settings file, written with the backup. `restore` puts back only a
/// backup with this fingerprint. Null in a record without one (written before 1.0.0-rc.3, or no backup).
/// </param>
public sealed record Journal(
    int Schema,
    string Tool,
    string GamePath,
    string ExeSha256,
    JournalPhase Phase,
    string OriginalBinkSha256,
    string? SavesBackup,
    IReadOnlyList<string> Preexisting,
    IReadOnlyList<JournalOp> Ops,
    string? IniBackupSha256 = null)
{
    /// <summary>The newest format this tool reads and writes. Format 2 adds <see cref="OpKind.RegistryTokenRemoved"/>.</summary>
    public const int CurrentSchema = 2;

    /// <summary>
    /// The format a record with these changes is written in: 2 only when it names a removed compatibility mode, so a
    /// record without one stays readable by a Relight that knows only format 1 (and one with it is called "newer" there).
    /// </summary>
    public static int SchemaFor(IEnumerable<JournalOp> ops) => ops.Any(o => o.Kind == OpKind.RegistryTokenRemoved) ? CurrentSchema : 1;
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(Journal))]
internal sealed partial class JournalJsonContext : JsonSerializerContext;

/// <summary>
/// Reads and writes journals and backups. They live in Relight's own data folder, one sub-folder per
/// game folder, where Steam's "Verify integrity of game files" cannot touch them.
/// </summary>
public sealed class JournalStore(IFileSystem files, IEnvironment environment, IGameProfileProvider profiles)
{
    /// <summary>Relight's folder for one game folder.</summary>
    public string FolderFor(string gamePath)
    {
        var normal = files.Path.GetFullPath(gamePath).TrimEnd('/', '\\').ToUpperInvariant();
        var id = GameFiles.Fingerprint(Encoding.UTF8.GetBytes(normal))[..16];
        return files.Path.Combine(environment.DataFolder, "games", id);
    }

    /// <summary>The folder that holds a game's backups: the file backups and the copies of the saves (<see cref="SavesCopies"/>).</summary>
    public string BackupsFolder(string gamePath) => files.Path.Combine(FolderFor(gamePath), "backups");

    /// <summary>The folder of the tool's own daily logs and crash files.</summary>
    public string LogsFolder => files.Path.Combine(environment.DataFolder, "logs");

    /// <summary>
    /// The folders in Relight's data that its commands write and delete in for one game, every one from the data folder
    /// down: the data folder, games, the game's folder, its backups and the logs. Each must be a real folder, not a
    /// junction or link (M5e A3, audit M1; final M5e F4, safety L2).
    /// </summary>
    public IEnumerable<string> DeletedIn(string gamePath) =>
        [environment.DataFolder, files.Path.Combine(environment.DataFolder, "games"), FolderFor(gamePath), BackupsFolder(gamePath), LogsFolder];

    /// <summary>Where a backup for a game lives.</summary>
    public string BackupPath(string gamePath, string name) => files.Path.Combine(BackupsFolder(gamePath), name);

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
        var text = files.File.ReadAllText(path);
        try
        {
            journal = JsonSerializer.Deserialize(text, JournalJsonContext.Default.Journal)
                ?? throw new InvalidDataException("The journal is empty.");
        }
        catch (JsonException e)
        {
            // A record written by a newer Relight may hold things this one cannot parse. Say that,
            // not "damaged": the advice is different.
            if (SchemaOf(text) is { } schema && schema > Journal.CurrentSchema)
            {
                throw Newer(schema);
            }

            throw new InvalidDataException("The journal cannot be read: " + e.Message, e);
        }

        if (journal.Schema > Journal.CurrentSchema)
        {
            throw Newer(journal.Schema);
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

        // An empty or malformed path would make GetFullPath throw ArgumentException, past every catch (H-C36).
        if (string.IsNullOrWhiteSpace(journal.GamePath) || journal.GamePath.Contains('\0', StringComparison.Ordinal) || !Enum.IsDefined(journal.Phase))
        {
            throw new InvalidDataException("The journal is not about this game folder.");
        }

        if (journal.Ops is null || journal.Preexisting is null || journal.Tool is null || journal.ExeSha256 is null || journal.OriginalBinkSha256 is null
            || !string.Equals(Trim(files.Path.GetFullPath(journal.GamePath)), game, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The journal is not about this game folder.");
        }

        if (journal.Preexisting.Any(p => p is null))
        {
            throw new InvalidDataException("The journal holds an empty entry.");
        }

        // Fingerprints are SHA-256 in hex: anything else is damage, not a file someone could have (H-C20).
        static bool Fingerprint(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        if (!Fingerprint(journal.OriginalBinkSha256) || (journal.IniBackupSha256 is not null && !Fingerprint(journal.IniBackupSha256)))
        {
            throw new InvalidDataException("A fingerprint in the journal is not a fingerprint.");
        }

        // A null change, or one without a target or the value Relight set, cannot be undone safely: the record
        // is damaged, and saying so leads to 'uninstall --forget-record' (finding H-C4).
        // Combined with the folder as given, not the trimmed one: "E:" + "swkotor.exe" is "E:swkotor.exe" (final M5e F2).
        var exe = files.Path.GetFullPath(files.Path.Combine(files.Path.GetFullPath(gamePath), profiles.Profile.ExeName));
        foreach (var op in journal.Ops)
        {
            if (op is null || op.Target is null || op.After is null)
            {
                throw new InvalidDataException("The journal holds an empty or incomplete entry.");
            }

            // An ini change may name only the game's own settings file, and a section or key the ini editor
            // reads back as written: nothing that ends a line, closes a section name or starts a value.
            static bool Plain(string? name) => !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(['\r', '\n', ']', '=']) < 0;
            static bool OneLine(string? value) => value is null || value.IndexOfAny(['\r', '\n']) < 0;
            // A registry change names the value of the game's own exe, exactly: nothing else in the folder (M5e A3).
            bool TheExe(string target) => target.IndexOf('\0', StringComparison.Ordinal) < 0 && string.Equals(files.Path.GetFullPath(target), exe, StringComparison.OrdinalIgnoreCase);
            var ok = op.Kind switch
            {
                OpKind.File => GameFiles.Installed.Contains(op.Target) && Fingerprint(op.After) && (op.Before is null || Fingerprint(op.Before)) && (op.Prior is null || Fingerprint(op.Prior)),
                OpKind.IniKey => string.Equals(op.Target, profiles.Profile.IniName, StringComparison.OrdinalIgnoreCase) && Plain(op.Section) && Plain(op.Key) && OneLine(op.Before) && OneLine(op.After) && OneLine(op.Prior),
                OpKind.RegistryTokenRemoved => op.Key is not null && GameFiles.IsCompatibilityMode(op.Key) && op.Before is not null && StateReader.HasToken(op.Before, op.Key) && !StateReader.HasToken(op.After, op.Key)
                    && OneLine(op.Before) && OneLine(op.After) && op.Prior is null && TheExe(op.Target),
                OpKind.RegistryToken => op.Key == GameFiles.DpiToken && OneLine(op.Before) && OneLine(op.After) && OneLine(op.Prior) && TheExe(op.Target),
                _ => false,
            };
            if (!ok)
            {
                throw new InvalidDataException($"The journal names something that is not Relight's: {op.Target}.");
            }
        }
    }

    /// <summary>True when a record could not be used because a newer Relight wrote it (not because it is damaged).</summary>
    public static bool IsNewer(InvalidDataException error) => error?.Data.Contains(NewerMark) == true;

    private const string NewerMark = "relight.newer-journal";

    private static InvalidDataException Newer(int schema)
    {
        var error = new InvalidDataException($"The record was written by a newer Relight (format {schema}; this one understands {Journal.CurrentSchema}).");
        error.Data[NewerMark] = schema;
        return error;
    }

    private static int? SchemaOf(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object && (document.RootElement.TryGetProperty("schema", out var schema) || document.RootElement.TryGetProperty("Schema", out schema)) && schema.TryGetInt32(out var number) ? number : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Sets an unreadable record aside (it stays in the same folder under another name) so that the
    /// files can be removed without it. Returns the new name, or null if there was no record.
    /// </summary>
    public string? SetAside(string gamePath, string stamp)
    {
        var path = PathFor(gamePath);
        if (!files.File.Exists(path))
        {
            return null;
        }

        // Never over an earlier record set aside (rule 4a: one is never deleted), not even one of the same second
        // or of the hour that repeats when the clocks go back: the next free name gets -2, -3, ... (M5e audit L4).
        var aside = files.Path.Combine(FolderFor(gamePath), $"journal.set-aside-{stamp}.json");
        for (var n = 2; files.File.Exists(aside); n++)
        {
            aside = files.Path.Combine(FolderFor(gamePath), string.Create(CultureInfo.InvariantCulture, $"journal.set-aside-{stamp}-{n}.json"));
        }

        files.File.Move(path, aside, overwrite: false);
        return aside;
    }

    /// <summary>Why a record could not be read back as it stands, or null when it could (final M5e reviews: safety M1).</summary>
    public string? Problem(Journal journal)
    {
        try
        {
            Validate(journal, journal.GamePath);
            return null;
        }
        catch (InvalidDataException e)
        {
            return e.Message;
        }
        catch (ArgumentException e)
        {
            return e.Message;
        }
    }

    /// <summary>Writes the journal (to a temporary file first, then swapped in). One it would not read back is never written.</summary>
    /// <exception cref="InvalidDataException">The record would not be believed when read back.</exception>
    public void Write(Journal journal)
    {
        Validate(journal, journal.GamePath);
        var json = JsonSerializer.Serialize(journal, JournalJsonContext.Default.Journal);
        AtomicFile.Write(files, PathFor(journal.GamePath), Encoding.UTF8.GetBytes(json));
    }

    /// <summary>Removes the journal.</summary>
    public void Delete(string gamePath)
    {
        // A read-only record (copied back from a backup, say) is deleted all the same (H-C9).
        AtomicFile.Delete(files, PathFor(gamePath));
    }

    private string PathFor(string gamePath) => files.Path.Combine(FolderFor(gamePath), "journal.json");
}
