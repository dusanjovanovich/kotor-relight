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

        Assert.Equal(new CrashRecord(When, false, "ntdll.dll", expected), record);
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
