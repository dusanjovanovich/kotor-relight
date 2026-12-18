using System.IO.Compression;
using System.Text.Json;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// `relight report` as a process: one zip with the documented entries, and in none of them the user's name, the home
/// folder or the PC's name, although every path on this pretend PC runs through the user's home folder and the logs
/// name the user and the PC. The same check as the in-process report test (no entry holds the name; the name is
/// replaced, not cut out), here on what a real process read from the environment and wrote to a real disk.
/// </summary>
public sealed class ReportTests : IDisposable
{
    private readonly SimulatedPc pc = new("relight-report");

    public void Dispose() => pc.Dispose();

    /// <summary>A PC whose game and whose Relight data are inside the home folder of this user.</summary>
    private string ArrangeFor(string user, string machine)
    {
        var home = Path.Combine("Users", user);
        pc.Arrange(under: Path.Combine(home, "pc"));
        var profile = Path.Combine(pc.Temp, home);
        pc.Environment["HOME"] = profile;
        pc.Environment["USERPROFILE"] = profile;
        pc.Environment["USER"] = user;
        pc.Environment["USERNAME"] = user;
        pc.Environment["COMPUTERNAME"] = machine;
        return profile;
    }

    /// <summary>Every entry of the zip with its text, in the zip's order.</summary>
    private static async Task<OrderedDictionary<string, string>> Entries(string zip)
    {
        var entries = new OrderedDictionary<string, string>(StringComparer.Ordinal);
        await using var archive = await ZipFile.OpenReadAsync(zip, TestContext.Current.CancellationToken);
        foreach (var entry in archive.Entries)
        {
            await using var stream = await entry.OpenAsync(TestContext.Current.CancellationToken);
            using var reader = new StreamReader(stream);
            entries.Add(entry.FullName, await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
        }

        return entries;
    }

    /// <summary>The existing redaction check, for every entry: no name of the user, the home folder or the PC, in any spelling a file uses.</summary>
    private static void AssertNoNames(OrderedDictionary<string, string> entries, string user, string profile, string machine)
    {
        var jsonUser = JsonEncodedText.Encode(user).ToString();
        foreach (var (name, text) in entries)
        {
            Assert.False(text.Contains(user, StringComparison.OrdinalIgnoreCase), $"{name} holds the user's name.");
            Assert.False(text.Contains(jsonUser, StringComparison.OrdinalIgnoreCase), $"{name} holds the user's name as JSON spells it.");
            Assert.False(text.Contains(profile, StringComparison.OrdinalIgnoreCase), $"{name} holds the home folder.");
            Assert.False(text.Contains(profile.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase), $"{name} holds the home folder as JSON spells it.");
            Assert.False(text.Contains(machine, StringComparison.OrdinalIgnoreCase), $"{name} holds the PC's name.");
            foreach (var part in user.Split(' ', '\''))
            {
                Assert.False(part.Length > 3 && (text.Contains(part, StringComparison.Ordinal) || text.Contains(JsonEncodedText.Encode(part).ToString(), StringComparison.Ordinal)), $"{name} holds a part of the user's name ({part}).");
            }

            if (name.EndsWith(".json", StringComparison.Ordinal))
            {
                using var parsed = JsonDocument.Parse(text); // replacing the names leaves the JSON whole
            }
        }
    }

    /// <summary>On Windows, the record of what Windows itself logged starts with the product's heading; elsewhere there is none.</summary>
    private static void AssertWindowsRecord(OrderedDictionary<string, string> entries)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.StartsWith("What Windows recorded about the game in the last seven days (Application log events 1000, crashes, and 1002, hangs; code-integrity events 3033/3077):", entries["windows-record.txt"], StringComparison.Ordinal);
        }
        else
        {
            Assert.False(entries.ContainsKey("windows-record.txt"));
        }
    }

    [Theory]
    [InlineData("Jane Doe", "JANES-PC")]
    [InlineData("Zo\u00EB O'Neil", "ZOES-LAPTOP")] // a letter outside ASCII and an apostrophe: JSON spells both as \uXXXX
    public async Task Report_writes_one_zip_and_no_entry_holds_the_users_name_the_home_folder_or_the_pcs_name(string user, string machine)
    {
        var profile = ArrangeFor(user, machine);
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "1920x1200")).Exit);
        // Two starts that died, with the crash guard's reset in between, so that the kept logs are in the report too.
        var named = $"note: written for {user} on {machine}, home {profile}\r\n";
        pc.Played(LoaderLog.SwitchedOff(LoaderLog.Current) + named);
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        pc.Played(LoaderLog.SwitchedOff(LoaderLog.Current) + named);
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        var log = LoaderLog.Played(LoaderLog.Current, new(1920, 1200));
        pc.Played(log + named);
        pc.Write("logs/K1DriverCompat.log", LoaderLog.FixLog + $"config {Path.Combine(profile, "pc", "K1DriverCompat.toml")}\n");
        pc.Write("relight/relight.died.log", LoaderLog.Died(LoaderLog.Current) + named); // kept by loader 13 from a start that died
        var before = pc.Tree();
        var zip = Path.Combine(pc.Temp, "out", "report.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);

        var report = await pc.Run("report", "--output", zip);

        Assert.Equal(0, report.Exit);
        Assert.Contains("Names of the user, the home folder and the PC were replaced. Nothing was sent anywhere.", report.Out, StringComparison.Ordinal);
        Assert.Equal(before, pc.Tree()); // a report changes nothing on the PC
        var entries = await Entries(zip);
        Assert.Equal(
            ["about.txt", "status.json", "doctor.json", "verify.json", "game/relight.log", "game/relight.previous.log", "game/relight.previous2.log", "game/relight.died.log", "game/relight.cfg", "game/swkotor.ini-sections.txt", "game/K1DriverCompat.log", "relight/journal.json"],
            entries.Keys.Where(n => !n.StartsWith("relight/relight-", StringComparison.Ordinal)));
        Assert.Contains(entries.Keys, n => n.StartsWith("relight/relight-", StringComparison.Ordinal) && n.EndsWith(".log", StringComparison.Ordinal)); // the tool's own log of today
        AssertNoNames(entries, user, profile, machine);

        // Replaced, not cut out: the log is the log, with the three stand-ins where the names were.
        Assert.Equal(log + "note: written for <user> on <pc>, home <home>\r\n", entries["game/relight.log"]);
        Assert.EndsWith("note: written for <user> on <pc>, home <home>\r\n", entries["game/relight.previous.log"], StringComparison.Ordinal);
        Assert.Equal(LoaderLog.Died(LoaderLog.Current) + "note: written for <user> on <pc>, home <home>\r\n", entries["game/relight.died.log"]);
        Assert.EndsWith("config <home>/pc/K1DriverCompat.toml\n".Replace('/', Path.DirectorySeparatorChar), entries["game/K1DriverCompat.log"], StringComparison.Ordinal);
        Assert.Equal(pc.Cfg(), entries["game/relight.cfg"]);
        using (var status = JsonDocument.Parse(entries["status.json"]))
        {
            Assert.Equal(Path.Combine("<home>", "pc", "Steam", "steamapps", "common", "swkotor"), status.RootElement.GetProperty("result").GetProperty("location").GetProperty("path").GetString());
            Assert.Equal("Installed", status.RootElement.GetProperty("result").GetProperty("relight").GetProperty("status").GetString());
        }

        using (var journal = JsonDocument.Parse(entries["relight/journal.json"]))
        {
            Assert.StartsWith("<home>", journal.RootElement.GetProperty("gamePath").GetString(), StringComparison.Ordinal);
        }

        Assert.Contains("Relight 9.9.9-e2e", entries["about.txt"], StringComparison.Ordinal);
        Assert.Contains("Build: complete", entries["about.txt"], StringComparison.Ordinal);

        // A zip that is there is never written over.
        var bytes = await File.ReadAllBytesAsync(zip, TestContext.Current.CancellationToken);
        var again = await pc.Run("report", "--output", zip);
        Assert.Equal(3, again.Exit);
        Assert.Contains("There is already a file at", again.Error, StringComparison.Ordinal);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(zip, TestContext.Current.CancellationToken));
        Assert.Equal([zip], Directory.GetFiles(Path.GetDirectoryName(zip)!)); // and no part-written file beside it
    }

    [Fact]
    public async Task Report_without_output_goes_to_the_desktop_and_has_no_json_form()
    {
        var profile = ArrangeFor("Jane Doe", "JANES-PC");
        Directory.CreateDirectory(Path.Combine(profile, "Desktop"));

        var report = await pc.Run("report");

        Assert.Equal(0, report.Exit);
        var zip = Assert.Single(Directory.GetFiles(Path.Combine(profile, "Desktop")));
        Assert.Matches("^relight-report-[0-9]{8}-[0-9]{6}\\.zip$", Path.GetFileName(zip));
        var entries = await Entries(zip);
        Assert.Equal(["about.txt", "status.json", "doctor.json", "verify.json", "game/swkotor.ini-sections.txt"], entries.Keys); // nothing installed, no data folder: no logs
        AssertNoNames(entries, "Jane Doe", profile, "JANES-PC");
        Assert.False(Directory.Exists(pc.Home)); // a report creates no data folder

        var json = await pc.Run("report", "--json");
        Assert.Equal(2, json.Exit);
        Assert.Empty(json.Out);
    }

    [Fact]
    public async Task The_real_program_writes_a_report_about_a_game_it_does_not_know_and_about_no_game_at_all()
    {
        var profile = ArrangeFor("Jane Doe", "JANES-PC");
        var before = pc.Tree();
        var zip = Path.Combine(pc.Temp, "real.zip");

        // The real program on Windows reads the real Windows crash log, so its report also holds what Windows recorded
        // (docs/user-guide.md: "on Windows only"), after the game's entries; the simulated host has no crash log.
        string[] host = OperatingSystem.IsWindows() ? ["windows-record.txt"] : [];
        var report = await pc.Relight("report", "--output", zip, "--game-dir", pc.Game);

        Assert.Equal(0, report.Exit);
        var entries = await Entries(zip);
        Assert.Equal(["about.txt", "status.json", "doctor.json", "verify.json", "game/swkotor.ini-sections.txt", .. host], entries.Keys);
        AssertNoNames(entries, "Jane Doe", profile, "JANES-PC"); // windows-record.txt too: it is redacted like the rest
        AssertWindowsRecord(entries);
        using (var status = JsonDocument.Parse(entries["status.json"]))
        {
            Assert.Equal("Unknown", status.RootElement.GetProperty("result").GetProperty("exe").GetProperty("kind").GetString());
            Assert.Equal(Path.Combine("<home>", "pc", "Steam", "steamapps", "common", "swkotor"), status.RootElement.GetProperty("result").GetProperty("location").GetProperty("path").GetString());
        }

        Assert.Equal("[Graphics Options]\nFullScreen=1\nWidth=1280\nHeight=960\nRefreshRate=60\nV-Sync=1\nGrass=0\nSoft Shadows=0\nFrame Buffer=0\nAnti Aliasing=0\n", entries["game/swkotor.ini-sections.txt"].ReplaceLineEndings("\n"));
        Assert.Equal(before, pc.Tree());

        // No game at all: the report still says what was looked for.
        var empty = Path.Combine(profile, "Games", "empty");
        Directory.CreateDirectory(empty);
        var none = Path.Combine(pc.Temp, "none.zip");
        Assert.Equal(0, (await pc.Relight("report", "--output", none, "--game-dir", empty)).Exit);
        entries = await Entries(none);
        Assert.Equal(["about.txt", "status.json", "doctor.json", "verify.json", .. host], entries.Keys);
        AssertNoNames(entries, "Jane Doe", profile, "JANES-PC");
        AssertWindowsRecord(entries);
        using var missing = JsonDocument.Parse(entries["status.json"]);
        Assert.False(missing.RootElement.GetProperty("result").GetProperty("location").GetProperty("found").GetBoolean());
        Assert.Equal($"No swkotor.exe in {Path.Combine("<home>", "Games", "empty")}.", missing.RootElement.GetProperty("result").GetProperty("location").GetProperty("detail").GetString());
    }
}
