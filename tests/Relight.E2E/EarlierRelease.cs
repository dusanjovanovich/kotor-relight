using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// A game folder as an earlier release candidate left it, for the tests of an update: the host installs as that
/// release (its version in the record, its own loader file in the game folder), and what that release wrote
/// differently from today's tool is then written as it wrote it.
/// </summary>
internal static class EarlierRelease
{
    /// <summary>The host as 1.0.0-rc.8: its version and its loader (log format <see cref="LoaderLog.Rc8"/>).</summary>
    public static Dictionary<string, string> Rc8 => As("1.0.0-rc.8", LoaderLog.Rc8);

    /// <summary>The host as 1.0.0-rc.9: its version and its loader (log format <see cref="LoaderLog.Rc9"/>).</summary>
    public static Dictionary<string, string> Rc9 => As("1.0.0-rc.9", LoaderLog.Rc9);

    private static Dictionary<string, string> As(string version, int loader) =>
        new() { ["RELIGHT_E2E_VERSION"] = version, ["RELIGHT_E2E_LOADER"] = loader.ToString(CultureInfo.InvariantCulture) };

    /// <summary>
    /// 1.0.0-rc.8 installed with '--resolution SIZE --ui-scale auto': relight.cfg has the size and, where a whole
    /// number fits it (2 at the 1920-wide sizes, 4 at 3840x2160), the interface scaler's ui, uifonts and uirows lines;
    /// no hud line (that came with rc.9). The record holds that file's fingerprint, as rc.8's own install wrote it.
    /// Returns the settings file's text.
    /// </summary>
    public static async Task<string> LeftByRc8(SimulatedPc pc, string size, params string[] more)
    {
        var install = await pc.Run(["install", "--yes", "--resolution", size, .. more], Rc8);
        Assert.True(install.Exit == 0, $"The install as rc.8 failed with {install.Exit}: {install.Out}{install.Error}");

        var written = pc.Cfg();
        var width = int.Parse(size.Split('x')[0], CultureInfo.InvariantCulture);
        var scale = width switch { 3840 => 4, 1920 => 2, _ => 0 };
        var hud = written.IndexOf("hud=", StringComparison.Ordinal);
        Assert.True(hud > 0, "Today's install writes a hud line with widescreen; rc.8 wrote none there.");
        var rest = written[(written.IndexOf('\n', hud) + 1)..];
        var asRc8 = written[..hud] + (scale == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"ui={scale}\r\nuifonts=1\r\nuirows=1\r\n")) + rest;
        var bytes = Encoding.ASCII.GetBytes(asRc8);
        await File.WriteAllBytesAsync(pc.InGame("relight/relight.cfg"), bytes, TestContext.Current.CancellationToken);

        var record = Path.Combine(pc.GameData(), "journal.json");
        var journal = JsonNode.Parse(await File.ReadAllTextAsync(record, TestContext.Current.CancellationToken))!;
        var op = journal["ops"]!.AsArray().Single(o => o!["target"]!.GetValue<string>() == "relight/relight.cfg")!;
        op["after"] = Convert.ToHexString(SHA256.HashData(bytes));
        await File.WriteAllTextAsync(record, journal.ToJsonString(), TestContext.Current.CancellationToken);
        return asRc8;
    }

    /// <summary>
    /// 1.0.0-rc.9 installed with '--resolution SIZE': the size and hud=1 in relight.cfg, as today's tool writes them;
    /// only the loader file and the version in the record are that release's. Returns the settings file's text.
    /// </summary>
    public static async Task<string> LeftByRc9(SimulatedPc pc, string size, params string[] more)
    {
        var install = await pc.Run(["install", "--yes", "--resolution", size, .. more], Rc9);
        Assert.True(install.Exit == 0, $"The install as rc.9 failed with {install.Exit}: {install.Out}{install.Error}");
        return pc.Cfg();
    }
}
