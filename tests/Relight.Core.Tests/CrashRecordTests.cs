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

        Assert.Equal(new CrashRecord(When, CrashKind.Crash, "ntdll.dll", expected) { Offset = "0x000a1b2c" }, record);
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
        var lifetime = new GameLifetime(TimeSpan.FromSeconds(0.5), code, crashed ? new CrashRecord(When, CrashKind.Crash, "unknown", "c0000005") : null);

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

    [Theory]
    [InlineData("binkw32.dll", "0x00001a2b", "binkw32.dll (Relight's loader) at 0x00001a2b")]
    [InlineData("relight_bink.dll", "0x1", "relight_bink.dll (the game's own video library) at 0x1")]
    [InlineData("K1-Modern-Driver-Compatibility.asi", "", "K1-Modern-Driver-Compatibility.asi (the graphics fix (Synchro's file))")]
    [InlineData("SWKOTOR.EXE", "0x0012ab34", "SWKOTOR.EXE (the game's own code) at 0x0012ab34")]
    [InlineData("igxe2lpgicd32.dll", "0x000e10ed", "igxe2lpgicd32.dll (the graphics driver) at 0x000e10ed")]
    [InlineData("nvoglv32.dll", "", "nvoglv32.dll (the graphics driver)")]
    [InlineData("atioglxx.dll", "", "atioglxx.dll (the graphics driver)")]
    [InlineData("atig6pxx.dll", "", "atig6pxx.dll (the graphics driver)")]
    [InlineData("ntdll.dll", "0x000a1b2c", "ntdll.dll (Windows itself (the fault only surfaced there)) at 0x000a1b2c")]
    [InlineData("KERNELBASE.dll", "", "KERNELBASE.dll (Windows itself (the fault only surfaced there))")]
    [InlineData("kernel32.dll", "", "kernel32.dll (Windows itself (the fault only surfaced there))")]
    [InlineData("d3d9.dll", "0x10", "d3d9.dll (a file that is neither Relight's nor the game's) at 0x10")]
    [InlineData("unknown", "0x10020d52", "a module Windows could not name (often code loaded or made at run time) at 0x10020d52")]
    [InlineData("unknown", "", "a module Windows could not name (often code loaded or made at run time)")]
    public void A_crash_is_placed_in_words_by_whose_file_it_was_in(string module, string offset, string expected)
    {
        // T9: every one of the eight answers, whole.
        Assert.Equal(expected, Verifier.Place(new CrashRecord(When, CrashKind.Crash, module, "c0000005") { Offset = offset }, "swkotor.exe"));
        Assert.Equal(expected + ", code c0000005", GameLifetime.Describe(new CrashRecord(When, CrashKind.Crash, module, "c0000005") { Offset = offset }, "swkotor.exe"));
    }

    [Theory]
    [InlineData(0.94, "0.9 s")]
    [InlineData(3.5, "3.5 s")]
    [InlineData(9.96, "9.9 s")]       // never "10.0 s": a time is cut, not rounded up past a limit it is under
    [InlineData(10, "10 s")]
    [InlineData(14.96, "14 s")]       // under the 15 s of an early end, and shown so
    [InlineData(15, "15 s")]
    [InlineData(59.6, "59 s")]
    [InlineData(60, "1 min")]
    [InlineData(1500, "25 min")]
    [InlineData(3599.9, "59 min")]
    [InlineData(3600, "1 h 0 min")]
    [InlineData(7500, "2 h 5 min")]
    public void A_lifetime_is_worded_without_ever_rounding_it_up(double seconds, string expected)
    {
        Assert.Equal(expected, new GameLifetime(TimeSpan.FromSeconds(seconds), 0, null).LivedText);
    }

    [Fact]
    public void An_exit_code_is_written_as_people_look_it_up_and_a_lifetime_needs_sensible_times()
    {
        Assert.Null(new GameLifetime(TimeSpan.FromSeconds(1), null, null).ExitCodeText);
        Assert.Equal("0", new GameLifetime(TimeSpan.FromSeconds(1), 0, null).ExitCodeText);
        Assert.Equal("3", new GameLifetime(TimeSpan.FromSeconds(1), 3, null).ExitCodeText);
        Assert.Equal("2147483647", new GameLifetime(TimeSpan.FromSeconds(1), 0x7FFF_FFFF, null).ExitCodeText);
        Assert.Equal("0x80000000", new GameLifetime(TimeSpan.FromSeconds(1), 0x8000_0000, null).ExitCodeText);
        Assert.Equal("0xC0000005", new GameLifetime(TimeSpan.FromSeconds(1), 0xC000_0005, null).ExitCodeText);

        var crashes = new FakeCrashLog();
        crashes.Records.Add(new CrashRecord(When.AddSeconds(2), CrashKind.Crash, "unknown", "c0000005") { ProcessId = 7 });
        Assert.Null(GameLifetime.Of(null, crashes, "swkotor.exe"));
        Assert.Null(GameLifetime.Of(new FakeWatchedProcess(7, When), crashes, "swkotor.exe"));                                                            // still running
        Assert.Null(GameLifetime.Of(new FakeWatchedProcess(7, When) { Ended = new ProcessEnd(When.AddSeconds(-1), 0) }, crashes, "swkotor.exe"));         // ended before it began
        var early = GameLifetime.Of(new FakeWatchedProcess(7, When) { Ended = new ProcessEnd(When.AddSeconds(3), 0) }, crashes, "swkotor.exe")!;
        Assert.Equal((TimeSpan.FromSeconds(3), "unknown", When), (early.Lived, early.Crash?.Module, early.Started));
        Assert.Null(GameLifetime.Of(new FakeWatchedProcess(7, When) { Ended = new ProcessEnd(When.AddSeconds(20), 0) }, crashes, "swkotor.exe")!.Crash);  // not early: no record is looked for
        crashes.Available = false;
        Assert.Null(GameLifetime.Of(new FakeWatchedProcess(7, When) { Ended = new ProcessEnd(When.AddSeconds(3), 0) }, crashes, "swkotor.exe")!.Crash);   // no crash record to read
    }

    [Fact]
    public void A_crash_is_matched_to_a_start_by_process_number_by_start_or_by_time()
    {
        var started = When;
        var ended = When.AddSeconds(3);
        var bare = new CrashRecord(When.AddSeconds(4), CrashKind.Crash, "unknown", "c0000005");

        Assert.True(bare.IsOf(null, started, ended));                                          // by time: after the start, soon after the end
        Assert.False(bare.IsOf(null, started.AddMinutes(10), ended.AddMinutes(10)));          // before that start
        Assert.False((bare with { When = ended.AddMinutes(3) }).IsOf(null, started, ended));  // long after its end
        Assert.False((bare with { ProcessId = 7 }).IsOf(8, started, ended));                  // another process
        Assert.True((bare with { ProcessId = 7 }).IsOf(7, started, ended));
        Assert.True((bare with { ProcessStarted = started.AddSeconds(1) }).IsOf(null, started, ended));
        Assert.False((bare with { ProcessId = 7, ProcessStarted = started.AddHours(-1) }).IsOf(7, started, ended)); // the number used again
        Assert.False((bare with { Kind = CrashKind.Blocked }).IsOf(null, started, ended));
    }

    [Fact]
    public void Text_from_the_event_log_is_reduced_to_printable_characters_of_a_bounded_length()
    {
        // F2: an event's strings are whatever was written into the log. An escape sequence in a module name reached
        // the terminal byte for byte (the cursor moved, the title set), in verify, doctor, run and the report.
        const string Esc = "\u001b";
        object?[] values = ["swkotor.exe", "1", "2", Esc + "]0;TITLE\a" + Esc + "[2Aevil.dll", "4", "5", Esc + "[31mC0000005\r\n", "0x10" + Esc + "[0m\t", "0x10", "0x1"];

        var record = WindowsEventMapping.ApplicationError(values, When, "swkotor.exe")!;

        Assert.Equal("?]0;TITLE??[2Aevil.dll", record.Module);
        Assert.Equal("?[31mc0000005", record.Code);
        Assert.Equal("0x10?[0m", record.Offset);
        Assert.All(new[] { record.Module, record.Code, record.Offset }, text => Assert.All(text, c => Assert.InRange(c, ' ', '~')));

        // Cut at 64 characters, with a mark; a high or wide character is no printable ASCII either.
        object?[] longer = ["swkotor.exe", "1", "2", new string('m', 300) + ".dll", "4", "5", new string('c', 300), new string('o', 300)];
        var cut = WindowsEventMapping.ApplicationError(longer, When, "swkotor.exe")!;
        Assert.Equal(new string('m', 64) + "...", cut.Module);
        Assert.Equal(new string('c', 64) + "...", cut.Code);
        Assert.Equal(new string('o', 64) + "...", cut.Offset);
        Assert.Equal("caf?.dll", WindowsEventMapping.ApplicationError(["swkotor.exe", "1", "2", "caf\u00e9.dll", "4", "5", "c0000005", "0x1"], When, "swkotor.exe")!.Module);
        Assert.Equal("?", WindowsEventMapping.ApplicationError(["swkotor.exe", "1", "2", "   ", "4", "5", "c0000005", "0x1"], When, "swkotor.exe")!.Module);

        // What verify makes of it holds no control character either.
        Assert.Equal("?]0;TITLE??[2Aevil.dll (a file that is neither Relight's nor the game's) at 0x10?[0m", Verifier.Place(record, "swkotor.exe"));
    }

    [Fact]
    public void A_code_given_as_a_number_is_written_as_windows_prints_it()
    {
        object?[] values = ["swkotor.exe", "1", "2", "ntdll.dll", "4", "5", 0xC0000374u, "7"];

        Assert.Equal("c0000374", WindowsEventMapping.ApplicationError(values, When, "swkotor.exe")!.Code);
    }

    [Fact]
    public void A_code_given_as_a_signed_number_or_as_anything_else_is_written_as_windows_prints_it_or_unknown()
    {
        // The event log may hand the code over as an Int32 (0xC0000374 is negative there), or not as a number or text at all.
        object?[] signed = ["swkotor.exe", "1", "2", "ntdll.dll", "4", "5", unchecked((int)0xC0000374), "7"];
        object?[] other = ["swkotor.exe", "1", "2", "ntdll.dll", "4", "5", 3.5, "7"];
        object?[] none = ["swkotor.exe", "1", "2", "ntdll.dll", "4", "5", null, "7"];

        Assert.Equal("c0000374", WindowsEventMapping.ApplicationError(signed, When, "swkotor.exe")!.Code);
        Assert.Equal("?", WindowsEventMapping.ApplicationError(other, When, "swkotor.exe")!.Code);
        Assert.Equal("?", WindowsEventMapping.ApplicationError(none, When, "swkotor.exe")!.Code);
    }

    public static TheoryData<object?, int?> ProcessNumbers => new()
    {
        { 6700u, 6700 },
        { 6700, 6700 },
        { 6700UL, 6700 },
        { 6700L, 6700 },
        { "0x1A2C", 0x1a2c },
        { " 6700 ", 6700 },
        { -1, null },               // a negative Int32 or Int64 is no process number
        { -1L, null },
        { 0u, null },               // Windows never gives a process number 0 to a program
        { (ulong)int.MaxValue + 1, null },
        { "0xZZ", null },
        { "-6700", null },
        { 6700.0, null },
        { null, null },
    };

    [Theory]
    [MemberData(nameof(ProcessNumbers))]
    public void A_process_number_is_read_from_any_integer_type_or_from_hex_or_decimal_text(object? value, int? expected)
    {
        object?[] values = ["swkotor.exe", "1", "2", "ntdll.dll", "4", "5", "c0000005", "0x1", value];

        Assert.Equal(expected, WindowsEventMapping.ApplicationError(values, When, "swkotor.exe")!.ProcessId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_creation_time_given_as_a_64_bit_integer_is_the_process_start(bool asLong)
    {
        var created = new DateTimeOffset(2026, 12, 13, 11, 59, 58, TimeSpan.Zero);
        object? time = asLong ? created.ToFileTime() : (ulong)created.ToFileTime();
        object?[] values = ["swkotor.exe", "1", "2", "ntdll.dll", "4", "5", "c0000005", "0x1", 6700, time];

        Assert.Equal(created, WindowsEventMapping.ApplicationError(values, When, "swkotor.exe")!.ProcessStarted);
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

        Assert.Equal(module is null ? null : new CrashRecord(When, CrashKind.Blocked, module, string.Empty), record);
    }

    [Fact]
    public void Verify_and_report_ask_windows_about_the_games_exe_and_the_video_library_over_seven_days()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Crashes.Records.Add(new CrashRecord(DateTimeOffset.UtcNow.AddHours(-1), CrashKind.Crash, "ntdll.dll", "c0000374"));
        var verifier = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, TimeProvider.System);

        var report = verifier.Verify(rig.Inspector.Inspect(null));

        Assert.Contains(report.Checks, c => c.Id == "windows-record" && c.Detail.Contains("ntdll.dll", StringComparison.Ordinal));
        var asked = Assert.Single(game.Crashes.Asked);
        Assert.Equal(("swkotor.exe", "binkw32.dll"), (asked.Exe, asked.Loader));
        Assert.InRange(DateTimeOffset.UtcNow - asked.Since, TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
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
