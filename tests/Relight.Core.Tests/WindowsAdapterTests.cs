using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Relight.Core.Doctor;
using Relight.Core.Ports;
using Relight.Infrastructure;
using Relight.Infrastructure.Windows;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// The real Windows adapters against Windows itself (M5e/confirm, M6/WIN): what the fakes in the other tests pretend.
/// Windows only, like <see cref="RealLinkTests"/>: skipped elsewhere. Written on the Mac on 2026-12-16;
/// first run in CI's Windows lane (eng/verify.ps1) on 2026-12-17.
/// </summary>
public sealed class WindowsAdapterTests : IDisposable
{
    // Next to the test's own files, not under %TEMP%: CI's TEMP is spelled with a short name (C:\Users\RUNNER~1), and
    // the process list compares an exe's full path as Windows names it.
    private readonly string temp = Path.Combine(AppContext.BaseDirectory, "relight-adapters-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (!Directory.Exists(temp))
        {
            return;
        }

        // A program that has just ended may keep its exe for a moment.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(temp, recursive: true);
                return;
            }
            catch (Exception e) when (attempt < 20 && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void The_process_list_finds_a_program_named_FlawlessWidescreen_by_the_name_doctor_asks_for()
    {
        // Proves (M5e/confirm, the name): Windows lists FlawlessWidescreen.exe under the name the doctor check and run
        // ask for, without ".exe" (a name with it never matches); and WindowsProcessInspector.Watch's P/Invoke calls
        // (OpenProcess, QueryFullProcessImageNameW, GetProcessTimes, WaitForSingleObject, GetExitCodeProcess,
        // CloseHandle) see the start and the end of a real process. A copy of cmd.exe stands in: it waits on its input.
        // First run in CI's Windows lane on 2026-12-17.
        OnWindows();
        var exe = Path.Combine(temp, FlawlessWidescreenCheck.ProcessName + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), exe);
        var processes = new WindowsProcessInspector();
        Assert.False(processes.IsRunning(FlawlessWidescreenCheck.ProcessName), "a FlawlessWidescreen process was already running on this machine");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "/d", "/q", "/k" })
        {
            start.ArgumentList.Add(argument);
        }

        using var program = Process.Start(start)!;
        try
        {
            Assert.True(processes.IsRunning(FlawlessWidescreenCheck.ProcessName));
            Assert.False(processes.IsRunning(FlawlessWidescreenCheck.ProcessName + ".exe")); // the name Windows does not use
            Assert.True(processes.IsRunningFrom(FlawlessWidescreenCheck.ProcessName, exe));
            Assert.False(processes.IsRunningFrom(FlawlessWidescreenCheck.ProcessName, Path.Combine(temp, "elsewhere", "FlawlessWidescreen.exe")));
            var check = new FlawlessWidescreenCheck(processes).Run(FakeGame.Create().Rig().Inspector.Inspect(null));
            Assert.Equal(CheckStatus.Warn, check.Status);

            using var watched = processes.Watch(FlawlessWidescreenCheck.ProcessName, exe);
            Assert.NotNull(watched);
            Assert.Equal(program.Id, watched.Id);
            Assert.Null(watched.Ending());
            Assert.Null(processes.Watch(FlawlessWidescreenCheck.ProcessName, Path.Combine(temp, "elsewhere", "FlawlessWidescreen.exe")));

            program.Kill();
            program.WaitForExit();

            // The kept handle still tells the end and the exit code (TerminateProcess's, from Kill) after the process is gone.
            var end = watched.Ending();
            Assert.NotNull(end);
            Assert.True(end.When >= watched.Started, $"ended {end.When:O} before it started {watched.Started:O}");
            Assert.Equal(unchecked((uint)program.ExitCode), end.ExitCode);

            // Windows can still list a process for a moment after it ended, while handles to it are open (this test
            // holds two). Seen once in CI on 2026-12-17; the list is read again until the entry is gone.
            Assert.True(
                SpinWait.SpinUntil(() => !processes.IsRunning(FlawlessWidescreenCheck.ProcessName), TimeSpan.FromSeconds(10)),
                "the process list still showed FlawlessWidescreen ten seconds after it ended");
        }
        finally
        {
            if (!program.HasExited)
            {
                program.Kill();
                program.WaitForExit();
            }
        }
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void A_machine_wide_list_value_is_read_as_its_entries_one_per_line()
    {
        // Proves (M6/WIN, the REG_MULTI_SZ branch): ReadMachineString gives a list value (REG_MULTI_SZ, as some graphics
        // drivers write OpenGLDriverNameWoW) as its entries joined by "\n", the form GraphicsCardTests feeds the graphics
        // check; a plain string as it is; any other kind as null. HKLM is only read, never written: these values are
        // Windows' own and on every installation. First run in CI's Windows lane on 2026-12-17.
        OnWindows();
        var registry = new WindowsRegistryStore();
        const string Groups = @"SYSTEM\CurrentControlSet\Control\ServiceGroupOrder";
        const string Version = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        using (var key = Registry.LocalMachine.OpenSubKey(Groups)!)
        {
            Assert.Equal(RegistryValueKind.MultiString, key.GetValueKind("List"));
            var entries = (string[])key.GetValue("List")!;
            Assert.True(entries.Length > 1, "ServiceGroupOrder's List has fewer than two entries");

            Assert.Equal(string.Join('\n', entries), registry.ReadMachineString(Groups, "List"));
        }

        using (var key = Registry.LocalMachine.OpenSubKey(Version)!)
        {
            Assert.Equal(RegistryValueKind.String, key.GetValueKind("ProductName"));
            Assert.Equal((string)key.GetValue("ProductName")!, registry.ReadMachineString(Version, "ProductName"));
            Assert.Equal(RegistryValueKind.DWord, key.GetValueKind("CurrentMajorVersionNumber"));
            Assert.Null(registry.ReadMachineString(Version, "CurrentMajorVersionNumber"));
        }

        Assert.Null(registry.ReadMachineString(Version, "no such value " + Guid.NewGuid().ToString("N")));
        Assert.Null(registry.ReadMachineString(Version + @"\no such key " + Guid.NewGuid().ToString("N"), "x"));
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void The_per_user_value_is_written_as_a_plain_string_and_a_value_of_another_kind_there_reads_as_one()
    {
        // Proves (M6/WIN, the registry adapter in HKCU): WriteString writes REG_SZ, the kind Windows' own compatibility
        // flags value (AppCompatFlags\Layers) has, and ReadString and ReadValue read it back; DeleteValue removes it and
        // a second delete is no fault. A list (REG_MULTI_SZ), a number (REG_DWORD) or a string with variables
        // (REG_EXPAND_SZ) under HKCU is not plain text: ReadValue reports it as another kind, present but not understood,
        // so the install planner refuses and undo leaves it alone (CompatibilityFlagsKindTests, docs/safety.md rule 1);
        // ReadString gives null, no exception and no joined list. Under a key of the test's own, deleted at the end. First
        // run in CI's Windows lane on 2026-12-17.
        OnWindows();
        var keyPath = @"Software\Relight-tests-" + Guid.NewGuid().ToString("N");
        var registry = new WindowsRegistryStore();
        try
        {
            registry.WriteString(keyPath, @"C:\Games\swkotor\swkotor.exe", "~ HIGHDPIAWARE");
            using (var key = Registry.CurrentUser.OpenSubKey(keyPath)!)
            {
                Assert.Equal(RegistryValueKind.String, key.GetValueKind(@"C:\Games\swkotor\swkotor.exe"));
            }

            Assert.Equal("~ HIGHDPIAWARE", registry.ReadString(keyPath, @"C:\Games\swkotor\swkotor.exe"));
            Assert.Equal(RegistryValue.Of("~ HIGHDPIAWARE"), registry.ReadValue(keyPath, @"C:\Games\swkotor\swkotor.exe"));

            using (var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true)!)
            {
                key.SetValue("list", new[] { "~", "HIGHDPIAWARE" }, RegistryValueKind.MultiString);
                key.SetValue("number", 1, RegistryValueKind.DWord);
                key.SetValue("expand", "~ %RELIGHT_NO_SUCH_VARIABLE%", RegistryValueKind.ExpandString);
            }

            foreach (var name in new[] { "list", "number", "expand" })
            {
                var value = registry.ReadValue(keyPath, name);
                Assert.Equal(RegistryValue.OtherKind, value);
                Assert.True(value.IsOtherKind, name + " did not read as another kind");
            }

            Assert.Null(registry.ReadString(keyPath, "list"));
            Assert.Null(registry.ReadString(keyPath, "number"));

            registry.DeleteValue(keyPath, @"C:\Games\swkotor\swkotor.exe");
            Assert.Null(registry.ReadString(keyPath, @"C:\Games\swkotor\swkotor.exe"));
            Assert.Equal(RegistryValue.Absent, registry.ReadValue(keyPath, @"C:\Games\swkotor\swkotor.exe"));
            registry.DeleteValue(keyPath, @"C:\Games\swkotor\swkotor.exe");
            registry.DeleteValue(keyPath + @"\no such key", "x");
            Assert.Null(registry.ReadString(keyPath + @"\no such key", "x"));
            Assert.Equal(RegistryValue.Absent, registry.ReadValue(keyPath + @"\no such key", "x"));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
        }

        Assert.Null(Registry.CurrentUser.OpenSubKey(keyPath));
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void A_real_delete_pending_lock_file_is_another_Relight_and_is_taken_once_it_has_gone()
    {
        // Proves (M5e/confirm, "another Relight"): the state RealDiskTests imitates, made by Windows. The previous run's
        // lock file (opened with DeleteOnClose, as FileInstanceLock opens it) is closed while a scanner still holds it
        // open, so Windows keeps it "delete pending": it is still there, and opening it is "access denied". The real
        // lock waits and then reports it held (null, "another Relight"), not a permission problem; once the scanner
        // lets go, the lock is taken. First run in CI's Windows lane on 2026-12-17.
        OnWindows();
        var path = Path.Combine(temp, "lock");
        var previous = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose);
        var scanner = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            previous.Dispose();
            var opened = Record.Exception(() => new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None).Dispose());
            Assert.True(opened is UnauthorizedAccessException, $"Windows did not keep the closed lock file delete pending while a second handle held it (opening it gave {opened?.GetType().Name ?? "no error"}): the state this test needs was not made.");

            Assert.Null(new FileInstanceLock().TryAcquire(temp));

            var pauses = 0;
            var locks = new FileInstanceLock(
                file => new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose),
                _ =>
                {
                    pauses++;
                    scanner.Dispose(); // the scanner is done: Windows deletes the file
                });
            using var held = locks.TryAcquire(temp);
            Assert.NotNull(held);
            Assert.True(pauses >= 1, "the lock was taken without meeting the delete-pending file");
        }
        finally
        {
            previous.Dispose();
            scanner.Dispose();
        }
    }

    /// <summary>Skips off Windows; on Windows, makes the test's own temporary folder.</summary>
    private void OnWindows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "These are Windows' own adapters; the fakes in the other tests cover the rest.");
        Directory.CreateDirectory(temp);
    }
}
