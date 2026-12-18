using System.Globalization;
using System.IO.Abstractions;
using System.Text;
using System.Text.RegularExpressions;
using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.Core.Reports;

/// <summary>One text file inside a report.</summary>
/// <param name="Name">Its name inside the zip.</param>
/// <param name="Text">Its contents, with personal names already replaced.</param>
/// <param name="What">One line saying what it is, shown to the user before the zip is written.</param>
public sealed record ReportEntry(string Name, string Text, string What);

/// <summary>
/// Takes the user's name, home folder and PC name out of text before it goes into a report.
/// A report is something people attach to a public bug tracker.
/// </summary>
public sealed partial class Redactor
{
    private readonly List<(string Find, string Put)> swaps = [];

    /// <summary>What stands in for a text whose names could not be taken out in time: the text is left out (M5e audit L5).</summary>
    public const string TimedOut = "[left out: Relight could not take the names out of this text in time]";

    /// <summary>How long one search for a name may take. Tests shorten it.</summary>
    internal TimeSpan MatchTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Builds the list of things to replace from the environment.</summary>
    public Redactor(IEnvironment environment)
    {
        foreach (var name in new[] { "USERPROFILE", "HOME" })
        {
            if (environment.GetVariable(name) is { Length: > 3 } home)
            {
                Add(home.TrimEnd('/', '\\'), "<home>");
                Add(home.TrimEnd('/', '\\').Replace("\\", "\\\\", StringComparison.Ordinal), "<home>"); // as written inside JSON
            }
        }

        foreach (var name in new[] { "USERNAME", "USER" })
        {
            if (environment.GetVariable(name) is { Length: >= 3 } user)
            {
                Add(user, "<user>");
            }
        }

        if (environment.GetVariable("COMPUTERNAME") is { Length: >= 3 } pc)
        {
            Add(pc, "<pc>");
        }
    }

    /// <summary>The text with every personal name replaced.</summary>
    public string Clean(string text)
    {
        try
        {
            return Replace(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return TimedOut; // never the text with a name still in it, and the report or crash file is still written
        }
    }

    private string Replace(string text)
    {
        // Longest first, so the home folder goes as a whole before the bare name is looked for.
        // Whole words only: a name must not be cut out of the middle of another word ("User" out
        // of "Users", "Tru" out of "true", "C:\Users\Al" out of "C:\Users\Alice").
        foreach (var (find, put) in swaps.OrderByDescending(s => s.Find.Length))
        {
            text = Regex.Replace(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(find) + @"(?![\p{L}\p{N}])", put.Replace("$", "$$", StringComparison.Ordinal), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);
        }

        // Folders of any other account that happens to be named (a second user, a redirected Documents).
        // This also covers a user name too short to look for anywhere else (H-C12).
        text = UsersFolder().Replace(text, "$1<user>");

        // A work OneDrive is named after the organisation: "OneDrive - Contoso Ltd".
        text = OneDriveFolder().Replace(text, "$1<org>");
        return text;
    }

    private void Add(string find, string put)
    {
        // JSON written with the default encoder spells ' & + < > ` and every letter outside ASCII as
        // \uXXXX and a backslash as two: a name must also be found in that spelling (H-C28).
        var json = System.Text.Json.JsonEncodedText.Encode(find).ToString();
        if (json != find)
        {
            AddOne(json, put);
        }

        AddOne(find, put);
    }

    private void AddOne(string find, string put)
    {
        // The three words JSON itself is made of are never treated as a name.
        if (find is { Length: > 0 } && !Reserved.Contains(find, StringComparer.OrdinalIgnoreCase) && !swaps.Any(s => string.Equals(s.Find, find, StringComparison.OrdinalIgnoreCase)))
        {
            swaps.Add((find, put));
        }
    }

    private static readonly string[] Reserved = ["true", "false", "null"];

    /// <summary>The time limit of the two generated patterns, as <see cref="MatchTimeout"/>'s default: past it the text is left out.</summary>
    private const int PatternTimeoutMs = 5000;

    // A name may hold JSON's \uXXXX escapes; a path separator inside JSON (two backslashes) still ends it.
    // A run of separators is tried from its first one only (the look-behind): tried from every one, a long run cost
    // time by the square of its length (F6).
    [GeneratedRegex(@"(?<![\\/])([\\/]+(?:Users|home)[\\/]+)(?!<user>)(?:\\u[0-9A-Fa-f]{4}|[^\\/""<>|\r\n])+", RegexOptions.IgnoreCase, PatternTimeoutMs)]
    private static partial Regex UsersFolder();

    [GeneratedRegex(@"(OneDrive - )(?!<org>)(?:\\u[0-9A-Fa-f]{4}|[^\\/""<>|\r\n])+", RegexOptions.IgnoreCase, PatternTimeoutMs)]
    private static partial Regex OneDriveFolder();
}

/// <summary>
/// Collects what someone needs to understand a problem: the loader's log, the graphics fix's log,
/// Relight's own record and logs. Only reads. Nothing is sent anywhere: the result is a file the
/// user can look into and then attach to a bug report themselves.
/// </summary>
public sealed class ReportBuilder(IFileSystem files, IEnvironment environment, IPayloadStore payload, JournalStore journals, StateReader reader, TimeProvider clock, ICrashLog crashes, IGameProfileProvider profiles)
{
    private const int MaxChars = 1_000_000;

    private const int MaxBytes = 4 * MaxChars;

    /// <summary>The entries of a report for this game.</summary>
    /// <param name="state">The game as inspected.</param>
    /// <param name="toolVersion">This tool's version.</param>
    /// <param name="outputs">Output of status, doctor and verify as JSON, by file name.</param>
    public IReadOnlyList<ReportEntry> Build(GameState state, string toolVersion, IReadOnlyList<ReportEntry> outputs)
    {
        var redactor = new Redactor(environment);
        var entries = new List<ReportEntry>();
        var about = new StringBuilder();
        about.AppendLine(CultureInfo.InvariantCulture, $"Relight {toolVersion}");
        about.AppendLine(CultureInfo.InvariantCulture, $"Report written {clock.GetUtcNow():yyyy-MM-dd HH:mm} UTC");
        about.AppendLine(payload.Complete ? "Build: complete" : "Build: DEVELOPER BUILD (no loader inside; cannot install)");
        foreach (var item in payload.Items)
        {
            about.AppendLine(CultureInfo.InvariantCulture, $"Bundled: {item.Name} {item.Version}  sha256 {item.Sha256}  {item.Size} bytes");
        }

        about.AppendLine();
        about.AppendLine("Names of the user, the home folder and the PC were replaced by <user>, <home> and <pc>; the organisation in a work OneDrive folder by <org>.");
        about.AppendLine("Look through the files before you attach this zip anywhere public.");
        entries.Add(new ReportEntry("about.txt", about.ToString(), "Relight's version and what is bundled in it"));
        entries.AddRange(outputs.Select(o => o with { Text = redactor.Clean(o.Text) }));

        if (state.Location.Path is { } game)
        {
            Add(entries, redactor, "game/relight.log", reader.InGame(game, GameFiles.LoaderLog), "the loader's log of the last game start");
            Add(entries, redactor, "game/relight.previous.log", reader.InGame(game, GameFiles.PreviousLog), "the loader's log of the start before the crash guard was last reset");
            Add(entries, redactor, "game/relight.previous2.log", reader.InGame(game, GameFiles.PreviousLog2), "the loader's log kept at the reset of the crash guard before that");
            Add(entries, redactor, "game/relight.died.log", reader.InGame(game, GameFiles.DiedLog), "the loader's log of a start that died, kept by the start after it");
            Add(entries, redactor, "game/relight.cfg", reader.InGame(game, GameFiles.Config), "the loader's settings");
            AddSettings(entries, redactor, files.Path.Combine(game, profiles.Profile.IniName));
            // Written only by a start that loaded the fix: after a start the crash guard skipped, it is the start's before (M13, finding 7).
            Add(entries, redactor, "game/K1DriverCompat.log", reader.InGame(game, GameFiles.FixLog), "the graphics fix's log of the last start that loaded the fix (after a start the crash guard skipped: an earlier one)");
            var folder = journals.FolderFor(game);
            Add(entries, redactor, "relight/journal.json", files.Path.Combine(folder, "journal.json"), "Relight's record of what it changed");
            AddKeptLogs(entries, redactor, game);
        }

        if (crashes.Available)
        {
            var records = crashes.Recent(profiles.Profile.ExeName, GameFiles.Proxy, clock.GetUtcNow().AddDays(-7));
            var text = new StringBuilder();
            text.AppendLine("What Windows recorded about the game in the last seven days (Application log events 1000, crashes, and 1002, hangs; code-integrity events 3033/3077):");
            foreach (var record in records)
            {
                // A crash with where in the module, which process and when that started (IMP-06): what told two
                // different crashes apart in M5f. The record's texts are cleaned where they are read (WindowsEventMapping).
                var process = record.ProcessId is { } id ? string.Create(CultureInfo.InvariantCulture, $", process {id}") : string.Empty;
                var started = record.ProcessStarted is { } start ? string.Create(CultureInfo.InvariantCulture, $", started {start.UtcDateTime:HH:mm:ss} UTC ({(record.When - start).TotalSeconds:0.0} s before the record)") : string.Empty;
                var what = record.Kind switch
                {
                    CrashKind.Blocked => "Windows refused to load " + record.Module,
                    CrashKind.Hang => "not responding: Windows closed the game (a hang)" + (record.Code.Length > 0 ? ", hang type " + record.Code : string.Empty) + process + started,
                    _ => "crash in " + Verifier.Place(record, profiles.Profile.ExeName) + ", code " + record.Code + process + started,
                };
                text.AppendLine(CultureInfo.InvariantCulture, $"{record.When.UtcDateTime:yyyy-MM-dd HH:mm} UTC  {what}");
            }

            if (records.Count == 0)
            {
                text.AppendLine("nothing");
            }

            entries.Add(new ReportEntry("windows-record.txt", redactor.Clean(text.ToString()), "what Windows itself recorded about crashes and hangs of the game"));
        }

        AddWindowsReports(entries, redactor);

        var logs = files.Path.Combine(environment.DataFolder, "logs");
        if (files.Directory.Exists(logs))
        {
            foreach (var log in files.Directory.EnumerateFiles(logs, "relight-*.log").Order(StringComparer.Ordinal).TakeLast(5))
            {
                Add(entries, redactor, "relight/" + files.Path.GetFileName(log), log, "Relight's own log of the commands run that day");
            }

            // The stack trace of an exit 70 lives only here; the first test's last stage purges it (H-C34).
            foreach (var crash in files.Directory.EnumerateFiles(logs, "crash-*.txt").Order(StringComparer.Ordinal).TakeLast(3))
            {
                Add(entries, redactor, "relight/" + files.Path.GetFileName(crash), crash, "a crash file: what Relight knew when it failed unexpectedly (exit code 70)");
            }
        }

        return entries;
    }

    /// <summary>
    /// The game's logs that removals and the crash guard's resets kept in the data folder (M13 LOG-KEEP): of the newest
    /// <see cref="GameFiles.KeptLogSets"/> folders named as a set (ordered as the prune orders them), the files named as
    /// one of <see cref="GameFiles.KeptLogs"/>, newest set first, as kept-logs/&lt;set&gt;/&lt;name&gt;, through the redactor as
    /// every file is. A folder or file of another name is never taken, so no name of someone's own goes into the zip's
    /// entry names. A kept-logs folder, set or file that is a link is not followed.
    /// </summary>
    private void AddKeptLogs(List<ReportEntry> entries, Redactor redactor, string game)
    {
        var root = journals.KeptLogsFolder(game);
        try
        {
            if (!files.Directory.Exists(root) || AtomicFile.IsLink(files, root))
            {
                return;
            }

            var names = GameFiles.KeptLogs.Select(n => n[(n.LastIndexOf('/') + 1)..]).ToList();
            var sets = ChangeEngine.KeptSetsOldestFirst(files, files.Directory.EnumerateDirectories(root).Where(d => !AtomicFile.IsLink(files, d)));
            foreach (var set in Enumerable.Reverse(sets).Take(GameFiles.KeptLogSets))
            {
                var stamp = files.Path.GetFileName(set);
                foreach (var name in names)
                {
                    var log = files.Path.Combine(set, name);
                    if (files.File.Exists(log) && !AtomicFile.IsLink(files, log))
                    {
                        Add(entries, redactor, $"kept-logs/{stamp}/{name}", log, $"a game log kept in Relight's data folder by an uninstall or a reset of the crash guard ({stamp} UTC)");
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A folder closed to this user is left out without a word, as Windows' report folders are.
        }
    }

    /// <summary>The sections of the game's settings file that hold no personal data and say most about a start.</summary>
    private static readonly string[] SettingsSections = ["Graphics Options", "Game Options"];

    /// <summary>How much of one Windows error report is taken (characters); real ones are some tens of kilobytes.</summary>
    private const int MaxWerChars = 256 * 1024;

    /// <summary>
    /// The [Graphics Options] and [Game Options] sections of swkotor.ini, whole, with the file's own line ends (M5f:
    /// eight keys were too few to compare a start with another). Still through the redactor.
    /// </summary>
    private void AddSettings(List<ReportEntry> entries, Redactor redactor, string path)
    {
        var name = $"game/{profiles.Profile.IniName}-sections.txt";
        const string what = "the game's [Graphics Options] and [Game Options], whole";
        try
        {
            if (!files.File.Exists(path))
            {
                return;
            }

            using var stream = files.FileStream.New(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[(int)Math.Min(stream.Length, 256 * 1024)];
            var text = Encoding.Latin1.GetString(buffer, 0, stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false));
            var kept = new StringBuilder();
            var keep = false;
            foreach (var line in text.Split('\n'))
            {
                var bare = line.Trim();
                if (bare.StartsWith('[') && bare.EndsWith(']'))
                {
                    keep = SettingsSections.Contains(bare[1..^1].Trim(), StringComparer.OrdinalIgnoreCase);
                }

                if (keep && line.Length > 0)
                {
                    kept.Append(line).Append('\n');
                }
            }

            entries.Add(new ReportEntry(name, redactor.Clean(kept.Length > 0 ? kept.ToString() : "(neither section is in the file)\n"), what));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            entries.Add(new ReportEntry(name + ".unreadable.txt", redactor.Clean(e.Message), what + " (could not be read)"));
        }
    }

    /// <summary>
    /// Windows' own reports of the game's newest crashes (Report.wer in AppCrash_swkotor.exe_* folders): the modules
    /// loaded at the crash and where. Windows keeps them in ReportArchive once sent and in ReportQueue until then,
    /// per user under %LocalAppData% and for the machine under %ProgramData% (C# review 7). Up to five: the user's own
    /// first, newest first, then filled up from the machine-wide store, which other accounts of the PC may write to
    /// (F3: taken newest of all, five planted folders pushed the user's own reports out). A folder or file that is a
    /// junction or link is not followed, and a file is taken only if it is Windows' report of this game
    /// (<see cref="IsReportOfTheGame"/>). Each is cut to size and goes through the redactor. A place, folder or file
    /// closed to this user is left out without a word.
    /// </summary>
    private void AddWindowsReports(List<ReportEntry> entries, Redactor redactor)
    {
        const int Most = 5;
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in new[] { "LOCALAPPDATA", "ProgramData" })
        {
            if (environment.GetVariable(variable) is not { Length: > 0 } root)
            {
                continue;
            }

            var found = new List<(string Folder, DateTime When)>();
            foreach (var kind in new[] { "ReportArchive", "ReportQueue" })
            {
                try
                {
                    var place = files.Path.Combine(root, "Microsoft", "Windows", "WER", kind);
                    if (files.Directory.Exists(place) && !AtomicFile.IsLink(files, place))
                    {
                        // A hang's report (AppHang_) as well as a crash's (M13, finding 6): the same checks for both.
                        foreach (var prefix in new[] { "AppCrash_", "AppHang_" })
                        {
                            found.AddRange(files.Directory.EnumerateDirectories(place, prefix + profiles.Profile.ExeName + "_*").Select(f => (f, files.Directory.GetLastWriteTimeUtc(f))));
                        }
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                }
            }

            foreach (var (folder, _) in found.OrderByDescending(f => f.When))
            {
                var name = $"windows/{files.Path.GetFileName(folder)}.wer.txt";
                if (taken.Count == Most || taken.Contains(name))
                {
                    continue;
                }

                var text = ReadReport(folder);
                if (text is null)
                {
                    continue;
                }

                taken.Add(name);
                var hang = files.Path.GetFileName(folder).StartsWith("AppHang_", StringComparison.OrdinalIgnoreCase);
                entries.Add(new ReportEntry(name, text.Contains('\0', StringComparison.Ordinal) ? NotText : redactor.Clean(text), hang ? "Windows' own report of the game not responding: the modules loaded and what it was waiting on" : "Windows' own report of a crash of the game: the modules loaded and where"));
            }
        }
    }

    /// <summary>
    /// What stands in for a file whose text still holds U+0000 after decoding: it was not read as the text it is (an
    /// encoding not recognised), so a name in it would not be found as one piece. Left out rather than passed on (F4).
    /// </summary>
    private const string NotText = "[left out: this file holds zero characters, so it is not text Relight can take the names out of]";

    /// <summary>Report.wer of one of Windows' report folders, cut to size; null when it is behind a link, cannot be read, or is not a report of the game.</summary>
    private string? ReadReport(string folder)
    {
        try
        {
            var path = files.Path.Combine(folder, "Report.wer");
            if (AtomicFile.IsLink(files, folder) || AtomicFile.IsLink(files, path))
            {
                return null;
            }

            return ReadHead(path, MaxWerChars) is { } text && IsReportOfTheGame(text) ? text : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>
    /// True for the text of a Windows Error Reporting file about this game: its first line is "Version=1", and one of
    /// the lines that name the program (Sig[0].Value, NsAppName, AppName, AppPath) ends with the game's exe name.
    /// </summary>
    private bool IsReportOfTheGame(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim('\r', ' ', '\0', '\uFEFF')).ToList();
        var exe = profiles.Profile.ExeName;
        return lines.Count > 0 && lines[0] == "Version=1"
            && lines.Any(l => ProgramKeys.Any(key => l.StartsWith(key, StringComparison.OrdinalIgnoreCase)) && l.EndsWith(exe, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] ProgramKeys = ["Sig[0].Value=", "NsAppName=", "AppName=", "AppPath="];

    /// <summary>
    /// The start of a text file, at most this many characters; null when it cannot be read. UTF-16 or UTF-8 by its
    /// byte-order mark; without a mark, UTF-16 when it looks like it (<see cref="LooksLikeUtf16"/>: Report.wer is
    /// UTF-16, and read as UTF-8 it has a zero between all letters, in which no name is found), else UTF-8.
    /// </summary>
    private string? ReadHead(string path, int maxChars)
    {
        try
        {
            if (!files.File.Exists(path))
            {
                return null;
            }

            using var stream = files.FileStream.New(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[(int)Math.Min(stream.Length, 2L * maxChars + 4)];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            using var reader = new StreamReader(new MemoryStream(buffer, 0, read), LooksLikeUtf16(buffer.AsSpan(0, read)) ? Encoding.Unicode : Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = reader.ReadToEnd();
            return text.Length > maxChars || read < stream.Length
                ? text[..Math.Min(text.Length, maxChars)] + "\n[the end was cut: this file is long]\n"
                : text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// True for bytes without a byte-order mark that are UTF-16 (little-endian) text in Latin letters: of the first few
    /// hundred bytes, nearly every second one is zero and hardly any first one is.
    /// </summary>
    internal static bool LooksLikeUtf16(ReadOnlySpan<byte> bytes)
    {
        var looked = Math.Min(bytes.Length, 512) & ~1;
        if (looked < 8 || (bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF) || (bytes[0] == 0xEF && bytes[1] == 0xBB))
        {
            return false;
        }

        int even = 0, odd = 0;
        for (var i = 0; i < looked; i += 2)
        {
            even += bytes[i] == 0 ? 1 : 0;
            odd += bytes[i + 1] == 0 ? 1 : 0;
        }

        return odd * 10 >= looked / 2 * 9 && even * 10 <= looked / 2;
    }

    private void Add(List<ReportEntry> entries, Redactor redactor, string name, string path, string what)
    {
        try
        {
            if (!files.File.Exists(path))
            {
                return;
            }

            using var stream = files.FileStream.New(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var cut = false;
            if (stream.Length > MaxBytes)
            {
                // Only the end is read (a log of hundreds of megabytes must not fill the memory, H-C36), from the
                // start of a line: UTF-8 takes at most four bytes a character, so this holds the last MaxChars.
                stream.Seek(-MaxBytes, SeekOrigin.End);
                int b;
                while ((b = stream.ReadByte()) >= 0 && b != '\n')
                {
                }

                cut = true;
            }

            using var text = new StreamReader(stream, Encoding.UTF8);
            var content = text.ReadToEnd();
            if (content.Length > MaxChars)
            {
                content = content[^MaxChars..];
                content = content.IndexOf('\n', StringComparison.Ordinal) is var line and >= 0 ? content[(line + 1)..] : content; // from a line's start
                cut = true;
            }

            if (cut)
            {
                content = "[the beginning was cut: this file is long]\n" + content;
            }

            entries.Add(new ReportEntry(name, redactor.Clean(content), what));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            entries.Add(new ReportEntry(name + ".unreadable.txt", redactor.Clean(e.Message), what + " (could not be read)"));
        }
    }
}
