using System.Runtime.Versioning;
using Microsoft.Win32;
using Relight.Core.Ports;
using Relight.Infrastructure.Windows;

namespace Relight.Core.Tests;

/// <summary>
/// docs/safety.md rule 1 with the real registry adapter: a per-user value of another kind than plain text (REG_SZ)
/// reads as "there, of another kind", never as absent. Windows only, like <see cref="RealLinkTests"/>: skipped
/// elsewhere. Written on the Mac on 2026-12-16; first run in CI's Windows lane on 2026-12-17.
/// </summary>
public sealed class RealRegistryValueTests
{
    [Fact]
    [SupportedOSPlatform("windows")]
    public void Only_a_plain_string_reads_as_text_and_every_other_kind_as_present_but_not_understood()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The registry is Windows' own; CompatibilityFlagsKindTests cover the rest with a fake.");
        var keyPath = @"Software\Relight-tests-" + Guid.NewGuid().ToString("N");
        var registry = new WindowsRegistryStore();
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true))
            {
                key.SetValue("text", "~ HIGHDPIAWARE", RegistryValueKind.String);
                key.SetValue("empty", string.Empty, RegistryValueKind.String);
                key.SetValue("list", new[] { "~", "WINXPSP3" }, RegistryValueKind.MultiString);
                key.SetValue("number", 1, RegistryValueKind.DWord);
                key.SetValue("expand", "%WINDIR% WINXPSP3", RegistryValueKind.ExpandString);
                key.SetValue("binary", new byte[] { 1, 2 }, RegistryValueKind.Binary);
            }

            Assert.Equal(RegistryValue.Of("~ HIGHDPIAWARE"), registry.ReadValue(keyPath, "text"));
            Assert.Equal(RegistryValue.Of(string.Empty), registry.ReadValue(keyPath, "empty"));
            foreach (var name in new[] { "list", "number", "expand", "binary" })
            {
                Assert.True(registry.ReadValue(keyPath, name).IsOtherKind, name);
            }

            Assert.Equal(RegistryValue.Absent, registry.ReadValue(keyPath, "missing"));
            Assert.Equal(RegistryValue.Absent, registry.ReadValue(keyPath + @"\no such key", "x"));
            Assert.Null(registry.ReadString(keyPath, "list")); // ReadString is unchanged: another kind reads as null there
            // ...but REG_EXPAND_SZ as its expanded text, as FakeRegistry.SetExpandString does (M11-N2).
            Assert.Equal(Environment.ExpandEnvironmentVariables("%WINDIR% WINXPSP3"), registry.ReadString(keyPath, "expand"));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Windows_refusing_a_key_comes_out_as_unauthorized_access_naming_the_key()
    {
        // M11-N1: a SecurityException from OpenSubKey went past the CLI's "blocked" handling to exit 70 and a crash file.
        // The translation itself needs no registry, so it runs on every system.
        var refused = Assert.Throws<UnauthorizedAccessException>(() => RegistryRefusal.Translated<int>(@"Software\Locked", "read", () => throw new System.Security.SecurityException("Requested registry access is not allowed.")));

        Assert.Equal(@"Windows did not let Relight read the registry key HKEY_CURRENT_USER\Software\Locked (Requested registry access is not allowed.). Check that the key is not locked for your user (regedit, Permissions), then run the command again.", refused.Message);
        Assert.IsType<System.Security.SecurityException>(refused.InnerException);
        Assert.Throws<IOException>(() => RegistryRefusal.Translated<int>("k", "read", () => throw new IOException("other"))); // anything else as it was
        Assert.Equal(7, RegistryRefusal.Translated("k", "read", () => 7));
    }
}
