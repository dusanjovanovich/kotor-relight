using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

public class ParsingTests
{
    [Fact]
    public void Lines_of_relight_cfg_the_loader_does_not_know_are_shown_without_control_characters()
    {
        // M5e audit L3: these lines reach the terminal; an escape sequence in the file must not.
        var read = Relight.Core.Changes.LoaderConfig.Parse("enabled=1\n\u001b]0;owned\u0007=1\nbell\u0007line\n");

        Assert.Equal(2, read.Unknown.Count);
        Assert.All(read.Unknown, u => Assert.True(u.All(c => c is >= ' ' and <= '~'), u));
        Assert.Contains("?]0;owned?=1", read.Unknown);
        Assert.Contains("bell?line", read.Unknown);
    }

    [Fact]
    public void Ini_reads_values_without_regard_to_case_and_first_one_wins()
    {
        var ini = IniEditor.Parse(System.Text.Encoding.Latin1.GetBytes("; comment\n[Graphics Options]\r\nWidth=1280\r\nwidth=800\r\nSoft Shadows = 1\r\n[Other]\nWidth=1\n"));

        Assert.Equal("1280", ini.Get("graphics options", "WIDTH"));
        Assert.Equal("1", ini.Get("Graphics Options", "Soft Shadows"));
        Assert.Null(ini.Get("Graphics Options", "Height"));
        Assert.Null(ini.Get("Missing", "Width"));
    }

    [Fact]
    public void Ini_ignores_lines_before_any_section_and_lines_without_equals()
    {
        var ini = IniEditor.Parse(System.Text.Encoding.Latin1.GetBytes("Width=5\n[A]\njunk\n=x\nKey=\n"));

        Assert.Null(ini.Get("A", "Width"));
        Assert.Equal(string.Empty, ini.Get("A", "Key"));
    }

    [Theory]
    [InlineData("[Graphics Options]\r\nWidth=1280\r\nHeight=960\r\n", "1280", "960")]
    [InlineData("[graphics options]\nwidth = 1920 \nHEIGHT=1200", "1920", "1200")]
    [InlineData("; a comment\n[Graphics Options]\nWidth=1280\nWidth=800\n", "1280", null)]
    [InlineData("[Graphics Options]\n;Width=640\n#Height=480\nWidth=1024\n", "1024", null)]
    [InlineData("Width=5\n[Graphics Options]\njunk\n=x\nHeight=\n", null, "")]
    [InlineData("[Graphics Options] ; saved by hand\r\nWidth=1280\r\n", "1280", null)]
    [InlineData("[Graphics Options]\nWidth=1280\n[Sound Options]\nEAX=0\n[Graphics Options]\nHeight=960\n", "1280", null)]
    [InlineData("\u00EF\u00BB\u00BF[Graphics Options]\r\nWidth=1280\r\n", "1280", null)]
    public void Status_reads_the_settings_file_the_way_install_and_uninstall_do(string ini, string? width, string? height)
    {
        // H-C15: one reader of swkotor.ini, the one that writes it: the first section of a name, the first key
        // in it, a comment after a section name allowed. The last two cases are where the old second reader
        // differed (it needed ']' last on the line and merged sections of the same name).
        var game = FakeGame.Create();
        game.Files.File.WriteAllBytes(game.InGame("swkotor.ini"), System.Text.Encoding.Latin1.GetBytes(ini));
        var state = game.Rig().Inspector.Inspect(null);
        var bytes = game.Files.File.ReadAllBytes(game.InGame("swkotor.ini"));

        Assert.Equal(width, state.Settings.Single(s => s.Key == "Width").Value);
        Assert.Equal(height, state.Settings.Single(s => s.Key == "Height").Value);
        Assert.Equal(IniEditor.Parse(bytes).Get("Graphics Options", "Width"), state.Settings.Single(s => s.Key == "Width").Value);
    }

    [Fact]
    public void Vdf_finds_values_at_any_depth_and_unescapes_backslashes()
    {
        const string Text = "\"libraryfolders\"\n{\n \"0\"\n {\n  \"path\"  \"C:\\\\Program Files (x86)\\\\Steam\"\n  \"apps\" { \"32370\" \"1\" }\n }\n \"1\" { \"path\" \"D:\\\\Games\" }\n}\n";

        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\Games"], VdfReader.FindValues(Text, "path"));
        Assert.Equal(["1"], VdfReader.FindValues(Text, "32370"));
    }

    [Fact]
    public void Vdf_does_not_mistake_a_value_for_a_key()
    {
        // "path" appears as a value of "name"; it must not be read as a key.
        Assert.Empty(VdfReader.FindValues("\"a\" { \"name\" \"path\" \"other\" \"x\" }", "path"));
    }

    [Fact]
    public void Vdf_skips_comments_and_survives_truncated_text()
    {
        Assert.Equal("x", VdfReader.FindValues("// \"k\" \"no\"\n\"k\" \"x\"\n\"k\" \"unterminated", "k")[0]);
        Assert.Empty(VdfReader.FindValues(string.Empty, "k"));
    }

    [Fact]
    public void The_built_in_profile_is_complete()
    {
        var profile = new EmbeddedGameProfileProvider().Profile;

        Assert.Equal(32370, profile.SteamAppId);
        Assert.Equal("swkotor.exe", profile.ExeName);
        Assert.Single(profile.Builds, b => b.Supported);
        Assert.All(profile.Builds, b =>
        {
            Assert.Equal(64, b.Sha256.Length);
            Assert.True(b.Sha256.All(Uri.IsHexDigit));
            Assert.True(b.Size > 4_000_000);
        });
        Assert.Equal(profile.Builds.Count, profile.Builds.Select(b => b.Sha256).Distinct().Count());
        Assert.Contains(profile.Signatures, s => s.Kind == SignatureKind.Conflict);
        Assert.All(profile.Signatures, s => Assert.NotEmpty(s.Files));
    }
}
