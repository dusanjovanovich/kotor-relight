using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Ports;
using Relight.Core.Reports;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// Windows' "Application Hang" record (event 1002) of the game, and what verify and report make of it (M13 design review,
/// findings 5, 6 and 7). On 2026-12-17 a black first start turned out to be a hang: Windows closed swkotor.exe 24 s after
/// its start, verify ran half a minute later after a start the crash guard skipped, and said nothing of it, because only
/// crashes were read. The times below are that day's, in UTC (the clock's zone is UTC here).
/// </summary>
public class HangRecordTests
{
    private static readonly DateTimeOffset Installed = new(2026, 12, 17, 14, 24, 31, TimeSpan.Zero);
    private static readonly DateTimeOffset GameStarted = new DateTimeOffset(2026, 12, 17, 14, 24, 59, 527, TimeSpan.Zero).AddTicks(7600);
    private static readonly DateTimeOffset HangLogged = new(2026, 12, 17, 14, 25, 24, TimeSpan.Zero);
    private static readonly DateTimeOffset VerifyRan = new(2026, 12, 17, 14, 25, 56, TimeSpan.Zero);

    /// <summary>The event's data as Windows' template gives it: the process number as a hex 32-bit and its start as a hex 64-bit FILETIME.</summary>
    private static object?[] OwnersEvent(string app = "swkotor.exe") =>
        [app, "1.0.3.0", 0x2380u, 0x1dd8e32659cf720ul, 437u, @"C:\Games\swkotor\swkotor.exe", "00000000-0000-0000-0000-000000000000", string.Empty, string.Empty, "Unknown"];

    private static CrashRecord Hang => WindowsEventMapping.ApplicationHang(OwnersEvent(), HangLogged, "swkotor.exe")!;

    [Fact]
    public void The_owners_application_hang_event_is_read_with_its_process_and_when_it_started()
    {
        var record = WindowsEventMapping.ApplicationHang(OwnersEvent(), HangLogged, "SWKOTOR.EXE");

        Assert.NotNull(record);
        Assert.Equal(CrashKind.Hang, record.Kind);
        Assert.True(record.Hang);
        Assert.False(record.Blocked);
        Assert.Equal(("swkotor.exe", "Unknown", 0x2380), (record.Module, record.Code, record.ProcessId));
        Assert.Equal(GameStarted, record.ProcessStarted);
        Assert.Equal(HangLogged, record.When);
        Assert.DoesNotContain(@"C:\Games", record.ToString(), StringComparison.Ordinal); // the exe's path is not kept
    }

    [Theory]
    [InlineData("2380", "01dd8e32659cf720")]
    [InlineData("0x2380", "0x1dd8e32659cf720")]
    public void The_same_event_with_its_numbers_as_hex_text_reads_the_same(string process, string start)
    {
        object?[] values = ["swkotor.exe", "1.0.3.0", process, start, "437", @"C:\Games\swkotor.exe", "id", string.Empty, string.Empty, "Unknown"];

        var record = WindowsEventMapping.ApplicationHang(values, HangLogged, "swkotor.exe")!;

        Assert.Equal((0x2380, GameStarted), (record.ProcessId, record.ProcessStarted));
    }

    [Fact]
    public void A_hang_of_another_program_a_short_event_or_nonsense_numbers_give_no_or_a_partial_record()
    {
        Assert.Null(WindowsEventMapping.ApplicationHang(OwnersEvent("notepad.exe"), HangLogged, "swkotor.exe"));
        Assert.Null(WindowsEventMapping.ApplicationHang(["swkotor.exe", "1.0.3.0", 0x2380u], HangLogged, "swkotor.exe"));
        var odd = WindowsEventMapping.ApplicationHang(["swkotor.exe", "1.0.3.0", "not hex", "ffffffffffffffff"], HangLogged, "swkotor.exe")!;
        Assert.Equal((null, null, string.Empty), (odd.ProcessId, odd.ProcessStarted, odd.Code));
    }

    [Fact]
    public void A_hang_is_never_taken_for_a_crash_of_a_start_so_runs_crash_field_stays_empty()
    {
        var crashes = new FakeCrashLog();
        crashes.Records.Add(Hang);

        Assert.False(Hang.IsOf(0x2380, GameStarted, HangLogged));
        var lived = GameLifetime.Of(new FakeWatchedProcess(0x2380, GameStarted) { Ended = new ProcessEnd(GameStarted.AddSeconds(12), 1) }, crashes, "swkotor.exe")!;
        Assert.Null(lived.Crash);
        Assert.Equal("swkotor.exe not responding (Windows closed it; a hang, not a crash)", GameLifetime.Describe(Hang, "swkotor.exe"));
    }

    private static (CheckResult LastRun, CheckResult Windows) Verify(string log, DateTimeOffset logWritten, bool fixLog, params CrashRecord[] records)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Files.File.SetLastWriteTimeUtc(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json"), Installed.UtcDateTime);
        game.Add("relight/relight.log", log);
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), logWritten.UtcDateTime);
        if (fixLog)
        {
            game.Add("logs/K1DriverCompat.log", LoaderLogBuilder.FixLog);
        }

        game.Crashes.Records.AddRange(records);
        var report = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, new FixedClock(VerifyRan, TimeZoneInfo.Utc)).Verify(rig.Inspector.Inspect(null));
        return (report.Checks.Single(c => c.Id == "last-run"), report.Checks.Single(c => c.Id == "windows-record"));
    }

    /// <summary>The start the crash guard skipped after the one that froze: started 14:25:30, closed 14:25:50.</summary>
    private static string Skipped => LoaderLog.Start(LoaderLog.Current, strikes: 1).SkippedByGuard().Exit(20000);

    private const string HangSentence = "Windows recorded the game as not responding at 14:25 and it was closed, 24 s after its start (a hang, not a crash: the game's window stopped answering).";

    [Fact]
    public void After_the_skipped_start_verify_names_the_hang_of_the_start_before_and_the_fix_log_still_there()
    {
        var (lastRun, windows) = Verify(Skipped, new DateTimeOffset(2026, 12, 17, 14, 25, 50, TimeSpan.Zero), fixLog: true, Hang);

        Assert.Equal(CheckStatus.Warn, lastRun.Status);
        Assert.StartsWith("The loader stopped: the last start did not finish", lastRun.Detail, StringComparison.Ordinal);
        Assert.Contains(" In the start before it, " + HangSentence, lastRun.Detail, StringComparison.Ordinal);
        Assert.EndsWith("The graphics fix's log in the game folder (logs\\K1DriverCompat.log) is still that of an earlier start, most likely the one that did not finish: the skipped start did not load the fix.", lastRun.Detail, StringComparison.Ordinal);
        Assert.StartsWith(Verifier.HangAdvice, lastRun.Advice, StringComparison.Ordinal);
        Assert.Contains("Alt+Tab", lastRun.Advice, StringComparison.Ordinal);
        Assert.Contains("Win+Ctrl+Shift+B", lastRun.Advice, StringComparison.Ordinal);

        Assert.Equal(CheckStatus.Warn, windows.Status);
        Assert.Equal("Windows recorded the game as not responding on 2026-12-17 at 14:25 and it was closed, 24 s after its start (a hang, not a crash: the game's window stopped answering).", windows.Detail);
        Assert.Equal(Verifier.HangAdvice, windows.Advice);
    }

    [Fact]
    public void After_a_skipped_start_without_a_hang_verify_still_says_to_run_report_before_the_fix_log_is_lost()
    {
        var (lastRun, _) = Verify(Skipped, new DateTimeOffset(2026, 12, 17, 14, 25, 50, TimeSpan.Zero), fixLog: true);

        Assert.DoesNotContain("not responding", lastRun.Detail, StringComparison.Ordinal);
        Assert.Contains("logs\\K1DriverCompat.log) is still that of an earlier start", lastRun.Detail, StringComparison.Ordinal);
        Assert.StartsWith("Run 'relight report' now, before the next start of the game: it keeps these logs, which the next start writes over.", lastRun.Advice, StringComparison.Ordinal);

        var (noFixLog, _) = Verify(Skipped, new DateTimeOffset(2026, 12, 17, 14, 25, 50, TimeSpan.Zero), fixLog: false);
        Assert.DoesNotContain("K1DriverCompat", noFixLog.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("relight report", noFixLog.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hang_from_before_the_install_or_after_the_skipped_start_began_is_not_that_starts()
    {
        var before = Hang with { When = Installed.AddMinutes(-10), ProcessStarted = Installed.AddMinutes(-11) };
        var later = Hang with { When = new DateTimeOffset(2026, 12, 17, 14, 25, 45, TimeSpan.Zero), ProcessStarted = new DateTimeOffset(2026, 12, 17, 14, 25, 30, TimeSpan.Zero) };

        foreach (var record in new[] { before, later })
        {
            var (lastRun, _) = Verify(Skipped, new DateTimeOffset(2026, 12, 17, 14, 25, 50, TimeSpan.Zero), fixLog: false, record);
            Assert.DoesNotContain("not responding", lastRun.Detail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_start_that_died_with_a_hang_recorded_after_its_last_line_says_so()
    {
        // The log of the start that froze itself, before any other start: its last line came at 14:25:02.
        var (lastRun, _) = Verify(LoaderLog.Died(LoaderLog.Current), new DateTimeOffset(2026, 12, 17, 14, 25, 2, TimeSpan.Zero), fixLog: true, Hang);

        Assert.StartsWith("The last start did not finish", lastRun.Detail, StringComparison.Ordinal);
        Assert.EndsWith(" " + HangSentence, lastRun.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("In the start before it", lastRun.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("K1DriverCompat", lastRun.Detail, StringComparison.Ordinal); // that log is this start's own
        Assert.StartsWith(Verifier.HangAdvice, lastRun.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hang_before_the_last_good_start_is_in_the_past()
    {
        // A good start an hour later: began 15:24:24, healthy, closed a minute later.
        string log = LoaderLog.Start(LoaderLog.Current).Healthy().Exit(60000);
        var (lastRun, windows) = Verify(log, HangLogged.AddHours(1).AddMinutes(1), fixLog: true, Hang);

        Assert.Equal(CheckStatus.Pass, windows.Status);
        Assert.Contains("1 older record(s) of crashes or hangs from before the last good start (the newest on 2026-12-17 14:25, the game not responding).", windows.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("not responding", lastRun.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refusal_still_in_force_stays_a_fail_when_a_hang_came_after_it()
    {
        // Safety review of M13, finding 1: Smart App Control refused the graphics fix, the game ran without it, froze and
        // was closed. The newest record is the hang, yet the refusal is what to act on.
        var refused = new CrashRecord(HangLogged.AddSeconds(-30), CrashKind.Blocked, "k1-modern-driver-compatibility.asi", string.Empty);

        var (_, windows) = Verify(Skipped, new DateTimeOffset(2026, 12, 17, 14, 25, 50, TimeSpan.Zero), fixLog: false, Hang, refused);

        Assert.Equal(CheckStatus.Fail, windows.Status);
        Assert.StartsWith("On 2026-12-17 14:24 Windows refused to load k1-modern-driver-compatibility.asi into the game", windows.Detail, StringComparison.Ordinal);
        Assert.Contains(" After it, " + HangSentence.Replace("at 14:25", "on 2026-12-17 at 14:25", StringComparison.Ordinal), windows.Detail, StringComparison.Ordinal);
        Assert.StartsWith("Relight cannot work on this PC while that rule is on.", windows.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_heap_crash_with_the_save_fix_on_after_a_refused_graphics_fix_keeps_the_save_fix_advice_first()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        // The save fix on, as a second install would leave it (it is refused 'on' at a first install): the cfg says so.
        var cfg = game.InGame("relight/relight.cfg");
        game.Files.File.WriteAllText(cfg, game.Files.File.ReadAllText(cfg) + "savefix=1\r\n");
        game.Files.File.SetLastWriteTimeUtc(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json"), Installed.UtcDateTime);
        game.Add("relight/relight.log", Skipped); // no "k1dc loaded" since the refusal: it is not over
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), new DateTime(2026, 12, 17, 14, 25, 50, DateTimeKind.Utc));
        game.Crashes.Records.Add(new CrashRecord(HangLogged.AddSeconds(-30), CrashKind.Blocked, "k1-modern-driver-compatibility.asi", string.Empty));
        game.Crashes.Records.Add(new CrashRecord(HangLogged, CrashKind.Crash, "ntdll.dll", "c0000374"));
        var windows = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, new FixedClock(VerifyRan, TimeZoneInfo.Utc)).Verify(rig.Inspector.Inspect(null)).Checks.Single(c => c.Id == "windows-record");

        Assert.Equal(CheckStatus.Fail, windows.Status);
        Assert.Contains("savefix=1", game.Files.File.ReadAllText(cfg), StringComparison.Ordinal);
        Assert.Contains("After it, on 2026-12-17 14:25, the game crashed in ntdll.dll", windows.Detail, StringComparison.Ordinal);
        Assert.StartsWith("The save fix is ON", windows.Advice, StringComparison.Ordinal);
        Assert.Contains("'relight install --save-fix off'", windows.Advice, StringComparison.Ordinal);
        Assert.Contains("Relight cannot work on this PC while that rule is on.", windows.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void Hangs_and_crashes_never_push_a_refusal_out_of_the_records_read()
    {
        var refused = new CrashRecord(HangLogged.AddDays(-1), CrashKind.Blocked, "binkw32.dll", string.Empty);
        var many = Enumerable.Range(0, 6).Select(i => Hang with { When = HangLogged.AddHours(-i) })
            .Concat(Enumerable.Range(0, 6).Select(i => new CrashRecord(HangLogged.AddHours(-i).AddMinutes(-1), CrashKind.Crash, "swkotor.exe", "c0000005")))
            .Append(refused);

        var newest = WindowsEventMapping.Newest(many, 5);

        Assert.Equal(11, newest.Count);
        Assert.Equal((5, 5), (newest.Count(r => r.Hang), newest.Count(r => r.Kind == CrashKind.Crash)));
        Assert.Same(refused, newest[^1]);
        Assert.Equal(newest.OrderByDescending(r => r.When), newest);
    }

    [Fact]
    public void An_older_hang_with_a_crash_after_it_or_before_the_kept_log_of_the_start_that_died_is_not_that_starts()
    {
        // Safety review of M13, finding 4: install, a hang, then a start that crashed, then the skipped start.
        var crash = new CrashRecord(new DateTimeOffset(2026, 12, 17, 14, 25, 28, TimeSpan.Zero), CrashKind.Crash, "swkotor.exe", "c0000005");
        var (afterCrash, _) = Verify(Skipped, new DateTimeOffset(2026, 12, 17, 14, 25, 50, TimeSpan.Zero), fixLog: false, Hang, crash);
        Assert.DoesNotContain("not responding", afterCrash.Detail, StringComparison.Ordinal);

        // Loader 13 keeps the died start's log: a hang recorded before its last line is of an earlier start.
        var (withDied, _) = VerifyWithDiedLog(new DateTimeOffset(2026, 12, 17, 14, 25, 2, TimeSpan.Zero));
        Assert.Contains("In the start before it, " + HangSentence, withDied.Detail, StringComparison.Ordinal);
        var (diedLater, _) = VerifyWithDiedLog(HangLogged.AddMinutes(1));
        Assert.DoesNotContain("not responding", diedLater.Detail, StringComparison.Ordinal);
    }

    private static (CheckResult LastRun, CheckResult Windows) VerifyWithDiedLog(DateTimeOffset diedWritten)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Files.File.SetLastWriteTimeUtc(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json"), Installed.UtcDateTime);
        game.Add("relight/relight.log", Skipped);
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), new DateTime(2026, 12, 17, 14, 25, 50, DateTimeKind.Utc));
        game.Add("relight/relight.died.log", LoaderLog.Died(LoaderLog.Current));
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.died.log"), diedWritten.UtcDateTime);
        game.Crashes.Records.Add(Hang);
        var report = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, new FixedClock(VerifyRan, TimeZoneInfo.Utc)).Verify(rig.Inspector.Inspect(null));
        return (report.Checks.Single(c => c.Id == "last-run"), report.Checks.Single(c => c.Id == "windows-record"));
    }

    [Fact]
    public void The_report_takes_only_set_named_folders_and_known_log_names_from_kept_logs_and_follows_no_link()
    {
        // Safety review of M13, findings 2 and 3: names under kept-logs become entry names, which the redactor never sees.
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var root = rig.Journals.KeptLogsFolder(game.GameFolder);
        void Kept(string set, string name) => game.Files.AddFile(game.Files.Path.Combine(root, set, name), new MockFileData(set + "/" + name));
        Kept("20261215-100000", "relight.log");       // the fourth newest: left out
        Kept("20261216-100000-2", "relight.log");
        Kept("20261216-100000-10", "relight.log");    // newer than "-2"
        Kept("20261217-100000", "relight.log");
        Kept("20261217-100000", "Jane Doe notes.txt"); // not a log name: left out
        Kept("Jane Doe", "relight.log");               // not a set name: left out
        Kept("20261218-100000", "relight.log");        // a link: left out
        Kept("20261217-100000", "K1DriverCompat.log"); // a link: left out
        var faults = new Faults();
        faults.Links.Add(game.Files.Path.Combine(root, "20261218-100000"));
        faults.Links.Add(game.Files.Path.Combine(root, "20261217-100000", "K1DriverCompat.log"));
        var faulty = new FaultyFileSystem(game.Files, faults);

        ReportBuilder Builder(IFileSystem files) => new(files, game.Environment, game.Payload, rig.Journals, rig.Reader, new FixedClock(VerifyRan), game.Crashes, game.Profiles);
        var kept = Builder(faulty).Build(rig.Inspector.Inspect(null), "9.9.9", []).Where(e => e.Name.StartsWith("kept-logs/", StringComparison.Ordinal)).Select(e => e.Name);

        Assert.Equal(["kept-logs/20261217-100000/relight.log", "kept-logs/20261216-100000-10/relight.log", "kept-logs/20261216-100000-2/relight.log"], kept);
        Assert.Empty(faults.ThroughLinks);

        // The kept-logs folder itself a link: nothing of it is read.
        var linkedRoot = new Faults();
        linkedRoot.Links.Add(root);
        Assert.DoesNotContain(Builder(new FaultyFileSystem(game.Files, linkedRoot)).Build(rig.Inspector.Inspect(null), "9.9.9", []), e => e.Name.StartsWith("kept-logs/", StringComparison.Ordinal));
        Assert.Empty(linkedRoot.ThroughLinks);
    }

    [Fact]
    public void The_report_lists_the_hang_its_windows_report_the_kept_logs_and_the_died_log_with_names_taken_out()
    {
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        var data = game.Files.Path.Combine(game.Root, "ProgramData");
        game.Environment.Variables["ProgramData"] = data;
        var wer = game.Files.Path.Combine(data, "Microsoft", "Windows", "WER", "ReportArchive", "AppHang_swkotor.exe_9c1a2b3c_cab_1");
        game.Files.AddFile(game.Files.Path.Combine(wer, "Report.wer"), new MockFileData("Version=1\r\nEventType=AppHangB1\r\nSig[0].Name=Application Name\r\nSig[0].Value=swkotor.exe\r\nLoadedModule[0]=C:\\Users\\Jane Doe\\Games\\swkotor.exe\r\n"));
        game.Crashes.Records.Add(Hang);
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Add("relight/relight.died.log", "relight-loader 13\r\nnote: C:\\Users\\Jane Doe\\x\r\n");
        var set = game.Files.Path.Combine(rig.Journals.KeptLogsFolder(game.GameFolder), "20261217-142620");
        game.Files.AddFile(game.Files.Path.Combine(set, "K1DriverCompat.log"), new MockFileData("config C:\\Users\\Jane Doe\\K1DriverCompat.toml\n"));
        game.Files.AddFile(game.Files.Path.Combine(set, "relight.log.relight-new"), new MockFileData("a copy cut short"));
        var builder = new ReportBuilder(game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, new FixedClock(VerifyRan), game.Crashes, game.Profiles);

        var entries = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []).ToDictionary(e => e.Name);

        Assert.Contains("2026-12-17 14:25 UTC  not responding: Windows closed the game (a hang), hang type Unknown, process 9088, started 14:24:59 UTC (24.5 s before the record)\n", entries["windows-record.txt"].Text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        var report = entries["windows/AppHang_swkotor.exe_9c1a2b3c_cab_1.wer.txt"];
        Assert.Contains("C:\\Users\\<user>\\Games", report.Text, StringComparison.Ordinal);
        Assert.Equal("Windows' own report of the game not responding: the modules loaded and what it was waiting on", report.What);
        Assert.Equal("config C:\\Users\\<user>\\K1DriverCompat.toml\n", entries["kept-logs/20261217-142620/K1DriverCompat.log"].Text);
        Assert.DoesNotContain(entries.Keys, k => k.EndsWith(".relight-new", StringComparison.Ordinal));
        Assert.Contains("<user>", entries["game/relight.died.log"].Text, StringComparison.Ordinal);
        Assert.DoesNotContain(entries.Values, e => e.Text.Contains("Jane Doe", StringComparison.Ordinal));
    }
}
