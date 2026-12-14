using System.IO.Abstractions.TestingHelpers;
using Relight.Core.Changes;
using Relight.Core.Ports;

using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// What Windows wrote down, turned into records (the event log itself is read on Windows only), the stand-in's
/// filters, and the room check before the saves are copied (M5e A4, raised in the reports without a row).
/// </summary>
public class CrashRecordTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("c0000374", "c0000374")]
    [InlineData("0xC0000374", "c0000374")]
    [InlineData("C0000005", "c0000005")]
    public void An_application_error_names_the_module_and_the_code_as_verify_compares_it(string code, string expected)
    {
        object?[] values = ["swkotor.exe", "1.0.3.0", "3e8f5a2b", "ntdll.dll", "10.0.26100.1", "abcdef12", code, "0x000a1b2c"];

        var record = WindowsEventMapping.ApplicationError(values, When, "SWKOTOR.EXE");

        Assert.Equal(new CrashRecord(When, false, "ntdll.dll", expected) { Offset = "0x000a1b2c" }, record);
    }

    [Fact]
    public void An_application_error_gives_the_process_number_its_start_and_the_offset()
    {
        // Event 1000's ninth and tenth values: the process number and its creation time (a FILETIME), both in hex.
        var created = new DateTimeOffset(2026, 12, 13, 11, 59, 58, TimeSpan.Zero);
        object?[] values = ["swkotor.exe", "1.0.3.0", "3e8f5a2b", "igxe2lpgicd32.dll", "32.0.101.8991", "abcdef12", "c0000005", "0x000e10ed", "0x1a2c", "0x" + created.ToFileTime().ToString("x16", System.Globalization.CultureInfo.InvariantCulture), "C:\\Games\\swkotor.exe"];

        var record = WindowsEventMapping.ApplicationError(values, When, "swkotor.exe")!;

        Assert.Equal(0x1a2c, record.ProcessId);
        Assert.Equal(created, record.ProcessStarted);
        Assert.Equal("0x000e10ed", record.Offset);
    }

    [Theory]
    [InlineData("0x24C85A5ED1C03FFF")] // 2650467743999999999: the end of year 9999, where FromFileTime began to throw
    [InlineData("0x7FFFFFFFFFFFFFFE")]
    public void A_creation_time_past_any_date_is_no_start_and_the_record_still_counts(string created)
    {
        // C# review 5: FromFileTime threw for these, and the reader's catch-all ended the whole scan.
        object?[] values = ["swkotor.exe", "1", "2", "ntdll.dll", "4", "5", "c0000005", "0x1", "0x10", created];

        var record = WindowsEventMapping.ApplicationError(values, When, "swkotor.exe");

        Assert.NotNull(record);
        Assert.Null(record.ProcessStarted);
        Assert.Equal(16, record.ProcessId);
    }

    [Theory]
    [InlineData(0u, false, false, true)]   // Steam's stub: code 0, the game's code never ran, no crash
    [InlineData(0u, true, false, false)]   // past the gate: the game's code ran, so a failed start
    [InlineData(0u, false, true, false)]   // Windows recorded a crash
    [InlineData(3u, false, false, false)]  // an error code
    public void An_early_end_is_handed_on_only_with_code_0_no_crash_and_no_gate_after_applying(uint code, bool gate, bool crashed, bool handedOn)
    {
        var lines = gate ? new[] { "relight-loader 6 strikes=0 ui=on", "applying t=40", "gate reached", "exit t=480" } : ["relight-loader 6 strikes=0 ui=on", "gate reached", "applying t=40", "exit t=480"];
        var log = new Relight.Core.Games.LoaderRun(true, false, false, null, false, lines);
        var lifetime = new GameLifetime(TimeSpan.FromSeconds(0.5), code, crashed ? new CrashRecord(When, false, "unknown", "c0000005") : null);

        Assert.Equal(handedOn, lifetime.HandedOn(log, When));
        Assert.False((lifetime with { Lived = TimeSpan.FromSeconds(20) }).HandedOn(log, When)); // not early: nothing to hand on
    }

    [Theory]
    // L2: a start the crash guard skipped has no "applying" and so no gate line; it is the game itself, not Steam's stub.
    [InlineData("stopped: the last start did not finish; nothing is applied this time", false)]
    [InlineData("stopped: two starts in a row did not finish; switched off until 'relight install' is run", false)]
    [InlineData("stopped: switched off in relight.cfg", false)]
    [InlineData("applying t=40", true)]
    public void A_start_on_which_the_loader_stopped_is_not_taken_for_steams_stub(string line, bool handedOn)
    {
        var log = new Relight.Core.Games.LoaderRun(true, false, false, null, false, ["relight-loader 9 strikes=1 ui=on", line, "done", "exit t=8000"]);
        var lifetime = new GameLifetime(TimeSpan.FromSeconds(8), 0, null) { Started = When };

        Assert.Equal(handedOn, lifetime.HandedOn(log, When.AddSeconds(8)));
        Assert.Equal(handedOn ? null : line, log.Stopped());
    }

    [Fact]
    public void A_log_older_than_the_process_says_nothing_about_it_and_the_start_counts_as_handed_on()
    {
        // The stub ended before the loader had created its log: what is on disk is an earlier start's, here a whole
        // session past the gate. Read as this start's it made a hand-on a failed start (M6).
        var earlier = new Relight.Core.Games.LoaderRun(true, true, true, null, false, ["relight-loader 9 strikes=0 ui=on", "applying t=40", "gate reached", "done", "healthy", "exit t=900000"]);
        var lifetime = new GameLifetime(TimeSpan.FromSeconds(0.5), 0, null) { Started = When };

        Assert.False(lifetime.OwnLog(When.AddHours(-2)));
        Assert.True(lifetime.HandedOn(earlier, When.AddHours(-2)));
        Assert.True(lifetime.OwnLog(When.AddSeconds(0.4)));
        Assert.True(lifetime.OwnLog(When.AddSeconds(-1)));                 // file times may be coarse
        Assert.False(lifetime.HandedOn(earlier, When.AddSeconds(0.4)));  // its own log, past the gate
        Assert.False(lifetime.OwnLog(null));                             // no log at all
        Assert.True(lifetime.HandedOn(new Relight.Core.Games.LoaderRun(false, false, false, null, false, []), null));
        Assert.True((lifetime with { Started = null }).OwnLog(When.AddHours(-2))); // the start not known: the log is taken as its own
    }

    [Fact]
    public void The_two_limits_are_the_tools_fifteen_seconds_and_the_crash_guards_ten()
    {
        // L1: 'run' calls a process that lived under 15 s an early end; the crash guard counts an "exit" under 10 s
        // after "applying" (RL_QUICK_EXIT_MS in native/loader/rl.h). Two rules, two numbers, on purpose.
        Assert.Equal(TimeSpan.FromSeconds(15), GameLifetime.EarlyEnd);
        Assert.Equal(10_000u, Relight.Core.Games.LoaderRun.QuickExitMs);
        Assert.Contains("#define RL_QUICK_EXIT_MS 10000u", File.ReadAllText(Path.Combine(RepoPaths.Root, "native", "loader", "rl.h")), StringComparison.Ordinal);
        Assert.True(new GameLifetime(GameLifetime.EarlyEnd - TimeSpan.FromMilliseconds(1), 0, null).Early);
        Assert.False(new GameLifetime(GameLifetime.EarlyEnd, 0, null).Early);
    }

    [Fact]
    public void A_crash_is_matched_to_a_start_by_process_number_by_start_or_by_time()
    {
        var started = When;
        var ended = When.AddSeconds(3);
        var bare = new CrashRecord(When.AddSeconds(4), false, "unknown", "c0000005");

        Assert.True(bare.IsOf(null, started, ended));                                          // by time: after the start, soon after the end
        Assert.False(bare.IsOf(null, started.AddMinutes(10), ended.AddMinutes(10)));          // before that start
        Assert.False((bare with { When = ended.AddMinutes(3) }).IsOf(null, started, ended));  // long after its end
        Assert.False((bare with { ProcessId = 7 }).IsOf(8, started, ended));                  // another process
        Assert.True((bare with { ProcessId = 7 }).IsOf(7, started, ended));
        Assert.True((bare with { ProcessStarted = started.AddSeconds(1) }).IsOf(null, started, ended));
        Assert.False((bare with { ProcessId = 7, ProcessStarted = started.AddHours(-1) }).IsOf(7, started, ended)); // the number used again
        Assert.False((bare with { Blocked = true }).IsOf(null, started, ended));
    }

    [Fact]
    public void A_code_given_as_a_number_is_written_as_windows_prints_it()
    {
        object?[] values = ["swkotor.exe", "1", "2", "ntdll.dll", "4", "5", 0xC0000374u, "7"];

        Assert.Equal("c0000374", WindowsEventMapping.ApplicationError(values, When, "swkotor.exe")!.Code);
    }

    [Fact]
    public void Another_programs_crash_or_a_short_record_is_nothing()
    {
        Assert.Null(WindowsEventMapping.ApplicationError(["notepad.exe", "1", "2", "ntdll.dll", "4", "5", "c0000005", "7"], When, "swkotor.exe"));
        Assert.Null(WindowsEventMapping.ApplicationError(["swkotor.exe", "1", "2"], When, "swkotor.exe"));
    }

    [Theory]
    [InlineData("Code Integrity determined that a process (\\Device\\HarddiskVolume3\\Games\\swkotor\\swkotor.exe) attempted to load \\Device\\HarddiskVolume3\\Games\\swkotor\\binkw32.dll that did not meet the Store signing level requirements.", "binkw32.dll")]
    [InlineData("... (swkotor.exe) attempted to load ...\\relight\\k1-modern-driver-compatibility.asi that did not meet ...", "k1-modern-driver-compatibility.asi")]
    [InlineData("... (notepad.exe) attempted to load ...\\binkw32.dll ...", null)]
    [InlineData("... (swkotor.exe) attempted to load ...\\something.dll ...", null)]
    public void A_refused_file_is_ours_only_when_the_game_tried_to_load_relights_loader_or_the_graphics_fix(string text, string? module)
    {
        var record = WindowsEventMapping.CodeIntegrity(text, When, "swkotor.exe", "binkw32.dll");

        Assert.Equal(module is null ? null : new CrashRecord(When, true, module, string.Empty), record);
    }

    [Fact]
    public void Verify_and_report_ask_windows_about_the_games_exe_and_the_video_library_over_seven_days()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Crashes.Records.Add(new CrashRecord(DateTimeOffset.UtcNow.AddHours(-1), false, "ntdll.dll", "c0000374"));
        var verifier = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, TimeProvider.System);

        var report = verifier.Verify(rig.Inspector.Inspect(null));

        Assert.Contains(report.Checks, c => c.Id == "windows-record" && c.Detail.Contains("ntdll.dll", StringComparison.Ordinal));
        var asked = Assert.Single(game.Crashes.Asked);
        Assert.Equal(("swkotor.exe", "binkw32.dll"), (asked.Exe, asked.Loader));
        Assert.InRange(DateTimeOffset.UtcNow - asked.Since, TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));

        // The stand-in answers only what the real log would: another exe's name gets nothing.
        Assert.Empty(game.Crashes.Recent("notepad.exe", "binkw32.dll", DateTimeOffset.MinValue));
    }

    [Fact]
    public void A_drive_without_room_for_the_saves_copy_stops_the_install_before_the_game_folder_is_touched()
    {
        var game = FakeGame.Create();
        var root = game.Files.Path.GetPathRoot(game.Environment.DataFolder)!;
        game.Files.AddDrive(root, new MockDriveData { TotalSize = 100L * 1024 * 1024 * 1024, AvailableFreeSpace = 10L * 1024 * 1024 });
        var before = game.Snapshot();
        var rig = game.Rig();

        var result = rig.Install();

        Assert.Equal(ChangeOutcome.RolledBack, result.Outcome);
        Assert.Contains(result.Problems, p => p.Contains("not enough room for a copy of your saves", StringComparison.Ordinal));
        Assert.Equal(before, game.Snapshot());
    }
}
