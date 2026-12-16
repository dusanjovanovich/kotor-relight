using System.Text.Json;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// Widescreen with the HUD (1.0.0-rc.9), as processes on a PC with a 2560x1440 screen: the size and hud=1 in
/// relight\relight.cfg, '--hud original' kept by a plain install, '--resolution off' taking all of it out again, and
/// pinning without widescreen turned away (exit 3), and '--ui-scale on' (experimental, ADR 0019) going in and out.
/// </summary>
public sealed class WidescreenHudTests : IDisposable
{
    private const string NoWidescreen = "enabled=1\r\nk1dc=1\r\nmemfix=1\r\n";
    private const string Pinned = "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\n";
    private const string Original = "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=0\r\n";
    private const string PinnedNote = "The game's HUD is pinned to the screen's edges at its original size. '--hud original' keeps the game's own layout (top-left corner).";
    private const string OriginalNote = "The game's HUD keeps its own layout: at 2560x1440 it sits in the top-left corner. '--hud pinned' pins it to the screen's edges.";

    private readonly SimulatedPc pc = new("relight-wide");

    public void Dispose() => pc.Dispose();

    private void Arrange()
    {
        pc.Arrange();
        pc.Screen("2560x1440@60", "1920x1080@60", "3840x2160@60");
    }

    private string Ini() => File.ReadAllText(pc.InGame("swkotor.ini"));

    private static string At2560(string ini) => ini.Replace("Width=1280", "Width=2560", StringComparison.Ordinal).Replace("Height=960", "Height=1440", StringComparison.Ordinal);

    [Fact]
    public async Task Install_at_2560x1440_writes_the_size_and_pins_the_hud()
    {
        Arrange();

        var install = await pc.Run("install", "--yes", "--json", "--resolution", "2560x1440");

        Assert.Equal(0, install.Exit);
        Assert.Equal("done", install.Result.GetProperty("outcome").GetString());
        Assert.Contains("+ Add relight\\relight.cfg  (graphics fix on, crash fixes on, widescreen 2560x1440, HUD pinned to the screen edges)", install.Plan());
        Assert.Contains("+ Set Width=2560 in swkotor.ini  (now 1280)", install.Plan());
        Assert.Contains("+ Set Height=1440 in swkotor.ini  (now 960)", install.Plan());
        Assert.Contains(PinnedNote, install.Texts("notes"));
        Assert.Contains("The game's menus keep their original pixel size: at 2560x1440 they are small and centred.", install.Texts("notes"));
        Assert.Equal(Pinned, pc.Cfg());
        Assert.Equal(At2560(FakeGame.Ini), Ini());

        var status = await pc.Run("status", "--json");
        var relight = status.Result.GetProperty("relight");
        Assert.Equal("Installed", relight.GetProperty("status").GetString());
        Assert.Equal("2560x1440", relight.GetProperty("wide").GetString());
        Assert.True(relight.GetProperty("hud").GetBoolean());
        Assert.Equal(0, relight.GetProperty("interfaceScale").GetInt32());
        Assert.Equal(["2560", "1440"], new[] { "Width", "Height" }.Select(k => status.Result.GetProperty("settings").EnumerateArray().Single(s => s.GetProperty("key").GetString() == k).GetProperty("value").GetString()));
        var text = await pc.Run("status");
        Assert.Contains("pinned to the screen edges", text.Out, StringComparison.Ordinal);

        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Pass", "As Relight set them."), verify.Row("settings"));
        var doctor = await pc.Run("doctor", "--json");
        Assert.Equal(0, doctor.Exit);
        Assert.Equal(("Pass", "2560x1440 is offered by this screen."), doctor.Row("screen"));

        // After a start with the loader this Relight installs, verify reports the HUD.
        pc.Played(LoaderLog.Played(LoaderLog.Current, new(2560, 1440)));
        verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal("Pass", verify.Row("last-run").Status);
        Assert.Contains("widescreen 2560x1440 in place; HUD pinned to 2560x1440 (67 element(s) moved, 3 stretched)", verify.Row("last-run").Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hud_original_writes_hud_0_and_a_later_plain_install_keeps_it()
    {
        Arrange();

        var install = await pc.Run("install", "--yes", "--json", "--resolution", "2560x1440", "--hud", "original");
        Assert.Equal(0, install.Exit);
        Assert.Contains("+ Add relight\\relight.cfg  (graphics fix on, crash fixes on, widescreen 2560x1440, HUD original layout)", install.Plan());
        Assert.Contains(OriginalNote, install.Texts("notes"));
        Assert.DoesNotContain(PinnedNote, install.Texts("notes"));
        Assert.Equal(Original, pc.Cfg());
        var installed = pc.Tree();

        var plain = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, plain.Exit);
        Assert.Equal("nothing-to-do", plain.Result.GetProperty("outcome").GetString());
        Assert.Contains(OriginalNote, plain.Texts("notes"));
        Assert.Equal(Original, pc.Cfg());
        Assert.Equal(installed, pc.Tree());

        var status = await pc.Run("status", "--json");
        Assert.False(status.Result.GetProperty("relight").GetProperty("hud").GetBoolean());
        Assert.Equal("2560x1440", status.Result.GetProperty("relight").GetProperty("wide").GetString());
        Assert.Contains("the game's own layout (top-left at widescreen)", (await pc.Run("status")).Out, StringComparison.Ordinal);

        // After a start, the loader says the pinning is off, and verify does not hold that against the install.
        pc.Played(LoaderLog.Played(LoaderLog.Current, new(2560, 1440), hud: false));
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal("Pass", verify.Row("last-run").Status);
        Assert.DoesNotContain("HUD", verify.Row("last-run").Detail, StringComparison.Ordinal);

        // Named, it is pinned again; another size keeps the choice made.
        Assert.Equal(0, (await pc.Run("install", "--yes", "--hud", "PINNED")).Exit);
        Assert.Equal(Pinned, pc.Cfg());
        Assert.Equal(0, (await pc.Run("install", "--yes", "--hud", "original", "--resolution", "1920x1080")).Exit);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1080\r\nhud=0\r\n", pc.Cfg());
    }

    [Fact]
    public async Task Resolution_off_takes_the_size_and_the_hud_out_and_puts_the_games_size_back()
    {
        Arrange();
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        var withoutWidescreen = pc.Tree();
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "2560x1440", "--hud", "original")).Exit);
        Assert.Equal(Original, pc.Cfg());

        var off = await pc.Run("install", "--yes", "--json", "--resolution", "off");

        Assert.Equal(0, off.Exit);
        Assert.Equal(["+ Put Width back to 1280 in swkotor.ini  (widescreen off)", "+ Put Height back to 960 in swkotor.ini  (widescreen off)"], off.Plan().Take(2));
        Assert.Contains("+ Add relight\\relight.cfg  (graphics fix on, crash fixes on, widescreen off)", off.Plan());
        Assert.Equal(NoWidescreen, pc.Cfg());
        Assert.Equal(FakeGame.Ini, Ini());
        Assert.Equal(withoutWidescreen, pc.Tree()); // as the install without widescreen left the PC, byte for byte
        var relight = (await pc.Run("status", "--json")).Result.GetProperty("relight");
        Assert.Equal(JsonValueKind.Null, relight.GetProperty("wide").ValueKind);
        Assert.False(relight.GetProperty("hud").GetBoolean());
        Assert.Equal(0, (await pc.Run("verify")).Exit);

        // Off forgets '--hud original': widescreen switched on again pins the HUD.
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "2560x1440")).Exit);
        Assert.Equal(Pinned, pc.Cfg());

        // And off again, when it is off already, is nothing to do.
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "off")).Exit);
        var again = await pc.Run("install", "--yes", "--json", "--resolution", "OFF");
        Assert.Equal("nothing-to-do", again.Result.GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Hud_pinned_without_widescreen_is_refused_with_exit_3_and_changes_nothing()
    {
        Arrange();
        var before = pc.Tree();

        // A first install.
        var first = await pc.Run("install", "--yes", "--json", "--hud", "pinned");
        Assert.Equal(3, first.Exit);
        Assert.Equal("refused", first.Result.GetProperty("outcome").GetString());
        Assert.Equal(["Pinning the HUD needs widescreen: add --resolution native (or a size)."], first.Texts("refusals"));
        Assert.Empty(first.Plan());
        Assert.Equal(before, pc.Tree());
        Assert.False(Directory.Exists(Path.Combine(pc.Home, "games")));

        // An install without widescreen, and one whose widescreen the same command switches off.
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        var installed = pc.Tree();
        var text = await pc.Run("install", "--yes", "--hud", "pinned");
        Assert.Equal(3, text.Exit);
        Assert.Contains("REFUSED", text.Out, StringComparison.Ordinal);
        Assert.Contains("Pinning the HUD needs widescreen", text.Out, StringComparison.Ordinal);
        Assert.Equal(3, (await pc.Run("install", "--yes", "--hud", "pinned", "--resolution", "off")).Exit);
        Assert.Equal(3, (await pc.Run("install", "--dry-run", "--hud", "pinned")).Exit);
        Assert.Equal(installed, pc.Tree());
        Assert.Equal(NoWidescreen, pc.Cfg());

        // The game's own layout needs nothing: without widescreen it is what there is.
        var original = await pc.Run("install", "--yes", "--json", "--hud", "original");
        Assert.Equal(0, original.Exit);
        Assert.Equal("nothing-to-do", original.Result.GetProperty("outcome").GetString());
        Assert.Equal(installed, pc.Tree());

        // With a size in the same command it is fine.
        Assert.Equal(0, (await pc.Run("install", "--yes", "--hud", "pinned", "--resolution", "2560x1440")).Exit);
        Assert.Equal(Pinned, pc.Cfg());
    }

    [Fact]
    public async Task Ui_scale_on_goes_in_after_a_first_install_and_off_takes_it_out_again()
    {
        // Interface scaling, experimental (ADR 0019): the feature's one test as processes.
        Arrange();
        var before = pc.Tree();

        // Refused on a first install (exit 3), and 1.0.0-rc.8's word is not understood (exit 2): nothing changes.
        var first = await pc.Run("install", "--yes", "--resolution", "2560x1440", "--ui-scale", "on");
        Assert.Equal(3, first.Exit);
        Assert.Contains("Interface scaling cannot be switched on with a first install.", first.Out, StringComparison.Ordinal);
        var auto = await pc.Run("install", "--ui-scale", "auto", "--yes");
        Assert.Equal(2, auto.Exit);
        Assert.Empty(auto.Out);
        Assert.Contains("--ui-scale: 'auto' is not 'on' or 'observe' or 'off'.", auto.Error, StringComparison.Ordinal);
        Assert.Equal(before, pc.Tree());

        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "2560x1440")).Exit);
        Assert.Equal(Pinned, pc.Cfg());
        var on = await pc.Run("install", "--ui-scale", "on", "--yes", "--json");
        Assert.Equal(0, on.Exit);
        Assert.Contains(on.Texts("notes"), n => n.StartsWith("INTERFACE SCALING DOES NOT WORK YET", StringComparison.Ordinal));
        Assert.Equal(Pinned + "ui=2\r\nuifonts=1\r\nuirows=1\r\n", pc.Cfg());

        // A start of loader 11 with the interface enlarged: verify reads it.
        pc.Played(LoaderLog.Start(LoaderLog.Current, new(2560, 1440)).Text().Replace("ui off\r\n", string.Empty, StringComparison.Ordinal)
            + "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\nuirows applied 16/16\r\nuiwrap applied\r\nuifonts applied\r\ndone\r\nhealthy\r\n"
            + "layout 0x0A002000 inventory\r\npanel 0x0A002000 inventory 0,0,640,480 controls=37 scaled\r\n\r\nexit t=95000\r\n");
        var status = await pc.Run("status", "--json");
        Assert.Equal(2, status.Result.GetProperty("relight").GetProperty("interfaceScale").GetInt32());
        Assert.Equal(2, status.Result.GetProperty("relight").GetProperty("lastRun").GetProperty("interface").GetProperty("scale").GetInt32());
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Contains("interface x2 with text: 1 panel(s) enlarged, 0 left at original size", verify.Row("last-run").Detail, StringComparison.Ordinal);

        Assert.Equal(0, (await pc.Run("install", "--ui-scale", "off", "--yes")).Exit);
        Assert.Equal(Pinned, pc.Cfg());

        // The real program reads the option the same way: exit 2 before it even looks at the game.
        var real = await pc.Relight("install", "--ui-scale", "auto", "--yes");
        Assert.Equal(2, real.Exit);
        Assert.Empty(real.Out);
    }

    [Fact]
    public async Task A_size_the_screen_does_not_offer_or_relight_does_not_set_is_refused_and_changes_nothing()
    {
        pc.Arrange(); // the test kit's laptop panel: 1920x1200, and nothing larger
        var before = pc.Tree();

        var notOffered = await pc.Run("install", "--yes", "--json", "--resolution", "2560x1440");
        Assert.Equal(3, notOffered.Exit);
        Assert.Equal(["This screen does not offer 2560x1440 at 32-bit colour. The game would fall back to a small 4:3 size."], notOffered.Texts("refusals"));

        var notOurs = await pc.Run("install", "--yes", "--json", "--resolution", "1280x720");
        Assert.Equal(3, notOurs.Exit);
        Assert.Equal(["1280x720 is not a size Relight sets. Version 1 sets 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600, 3840x2160 and nothing else. This screen offers 1920x1080 and 1920x1200: for example 'relight install --resolution 1920x1200'."], notOurs.Texts("refusals"));

        var notASize = await pc.Run("install", "--yes", "--json", "--resolution", "wide");
        Assert.Equal(2, notASize.Exit);
        Assert.Empty(notASize.Out);
        Assert.Equal("--resolution: 'wide' is not 'native', 'off' or a size such as 1920x1200.", notASize.Error.Trim());

        Assert.Equal(before, pc.Tree());
        Assert.False(Directory.Exists(Path.Combine(pc.Home, "games")));

        // 'native' is the size the screen runs at now.
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "native")).Exit);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", pc.Cfg());
    }
}
