using Relight.Core.Games;

namespace Relight.Core.Tests;

public class ParsingTests
{
    [Fact]
    public void Ini_reads_values_without_regard_to_case_and_first_one_wins()
    {
        var ini = IniDocument.Parse("; comment\n[Graphics Options]\r\nWidth=1280\r\nwidth=800\r\nSoft Shadows = 1\r\n[Other]\nWidth=1\n");

        Assert.Equal("1280", ini.Get("graphics options", "WIDTH"));
        Assert.Equal("1", ini.Get("Graphics Options", "Soft Shadows"));
        Assert.Null(ini.Get("Graphics Options", "Height"));
        Assert.Null(ini.Get("Missing", "Width"));
    }

    [Fact]
    public void Ini_ignores_lines_before_any_section_and_lines_without_equals()
    {
        var ini = IniDocument.Parse("Width=5\n[A]\njunk\n=x\nKey=\n");

        Assert.Null(ini.Get("A", "Width"));
        Assert.Equal(string.Empty, ini.Get("A", "Key"));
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
