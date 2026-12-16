using System.Text;
using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

public class FileFormatTests
{
    private static readonly Encoding Latin1 = Encoding.Latin1;

    [Fact]
    public void Ini_edit_changes_one_value_and_keeps_every_other_byte()
    {
        // Windows line endings, a comment, odd spacing, a byte that is not valid UTF-8 (0xE9), no final newline.
        var file = Latin1.GetBytes("; made by the game\r\n[Graphics Options]\r\nV-Sync=0\r\n  Width = 1280\r\nName=Café\r\n\r\n[Sound Options]\r\nEAX=0");
        var ini = IniEditor.Parse(file);

        Assert.True(ini.Set("graphics options", "v-sync", "1"));

        var expected = Latin1.GetBytes("; made by the game\r\n[Graphics Options]\r\nV-Sync=1\r\n  Width = 1280\r\nName=Café\r\n\r\n[Sound Options]\r\nEAX=0");
        Assert.Equal(expected, ini.ToBytes());
    }

    [Fact]
    public void Ini_untouched_round_trips_exactly()
    {
        foreach (var text in new[] { "[A]\r\nx=1\r\n", "[A]\nx=1\n", "[A]\nx=1", "", "\r\n\r\n", "no section\r\n=odd\r\n[B]\r\n" })
        {
            Assert.Equal(Latin1.GetBytes(text), IniEditor.Parse(Latin1.GetBytes(text)).ToBytes());
        }
    }

    [Fact]
    public void Ini_adds_a_missing_key_inside_its_section_and_a_missing_section_at_the_end()
    {
        var ini = IniEditor.Parse(Latin1.GetBytes("[Graphics Options]\nWidth=800\n\n[Sound Options]\nEAX=0\n"));

        ini.Set("Graphics Options", "RefreshRate", "60");
        ini.Set("Relight", "Test", "1");

        Assert.Equal("[Graphics Options]\nWidth=800\nRefreshRate=60\n\n[Sound Options]\nEAX=0\n\n[Relight]\nTest=1\n", Latin1.GetString(ini.ToBytes()));
        Assert.Equal("60", ini.Get("Graphics Options", "RefreshRate"));
    }

    [Fact]
    public void Ini_remove_and_no_change_are_reported()
    {
        var ini = IniEditor.Parse(Latin1.GetBytes("[A]\r\nx=1\r\ny=2\r\n"));

        Assert.False(ini.Set("A", "x", "1"));
        Assert.True(ini.Remove("A", "y"));
        Assert.False(ini.Remove("A", "y"));
        Assert.Null(ini.Get("A", "y"));
        Assert.Null(ini.Get("B", "x"));
        Assert.Equal("[A]\r\nx=1\r\n", Latin1.GetString(ini.ToBytes()));
    }

    [Fact]
    public void Ini_only_looks_in_the_first_section_of_a_name_and_ignores_comments()
    {
        var ini = IniEditor.Parse(Latin1.GetBytes("[A]\n;x=9\nx=1\n[B]\nx=2\n[A]\nx=3\n"));

        Assert.Equal("1", ini.Get("A", "x"));
        ini.Set("A", "x", "5");
        Assert.Equal("[A]\n;x=9\nx=5\n[B]\nx=2\n[A]\nx=3\n", Latin1.GetString(ini.ToBytes()));
    }

    [Fact]
    public void Pe_reader_tells_the_three_kinds_of_library_apart()
    {
        var original = PeImage.Read(FakeDll.Original());
        Assert.True(original is { Valid: true, Is32Bit: true, IsDll: true, Forwards: false });
        Assert.Equal(FakeDll.BinkExports, original.Exports);

        var ours = PeImage.Read(FakeDll.RelightLoader());
        Assert.True(ours.Forwards);
        Assert.Contains(GameFiles.MarkerExport, ours.Exports);

        Assert.True(PeImage.Read(FakeDll.ForeignProxy()).Forwards);
        Assert.False(PeImage.Read(FakeDll.Build(["x"], null, machine64: true)).Is32Bit);
    }

    [Fact]
    public void A_library_that_forwards_only_an_export_without_a_name_is_still_a_proxy()
    {
        // The game's names and numbers, as code, plus one more export by number only that points at another DLL
        // (M8/T-NITS): the names alone look like the game's own file.
        var bytes = FakeDll.Build(FakeDll.BinkExports, null, nameless: "binkw32_real.#5");
        var pe = PeImage.Read(bytes);

        Assert.True(pe is { Valid: true, Forwards: true });
        Assert.Equal(FakeDll.BinkExports, pe.Exports);
        Assert.Equal([1, 2, 3, 4], pe.Ordinals);
        Assert.False(PeImage.Read(FakeDll.Build(FakeDll.BinkExports, null, nameless: null)).Forwards);

        var game = FakeGame.Create();
        game.Files.File.WriteAllBytes(game.InGame(GameFiles.Proxy), bytes);
        Assert.Equal(BinkKind.ForeignProxy, game.Rig().Reader.ReadBink(game.GameFolder).Kind);
    }

    [Theory]
    [InlineData(0x3000)]    // code
    [InlineData(0)]         // a gap in the numbers, as linkers leave them
    public void An_export_without_a_name_that_is_not_a_forward_changes_nothing(int address)
    {
        var bytes = FakeDll.Build(FakeDll.BinkExports, null, namelessAddress: address);

        Assert.True(PeImage.Read(bytes) is { Valid: true, Forwards: false });
        var game = FakeGame.Create();
        game.Files.File.WriteAllBytes(game.InGame(GameFiles.Proxy), bytes);
        Assert.Equal(BinkKind.Original, game.Rig().Reader.ReadBink(game.GameFolder).Kind);
    }

    [Fact]
    public void An_export_table_that_claims_more_functions_than_the_file_holds_is_not_read()
    {
        var bytes = FakeDll.Build(FakeDll.BinkExports, null, nameless: "x.y");
        var directory = 0x200;      // the export directory is the first thing in the one section
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(directory + 20), 4000);

        Assert.False(PeImage.Read(bytes).Valid);
    }

    [Fact]
    public void Pe_reader_never_throws_on_damaged_input()
    {
        var good = FakeDll.RelightLoader();
        Assert.False(PeImage.Read([]).Valid);
        Assert.False(PeImage.Read("MZ"u8).Valid);
        Assert.False(PeImage.Read(new byte[4096]).Valid);

        // Every truncation, and a 0xFF written over every position of the headers and export table.
        for (var length = 0; length < good.Length; length += 7)
        {
            _ = PeImage.Read(good.AsSpan(0, length));
        }

        for (var i = 0; i < good.Length; i++)
        {
            var bad = (byte[])good.Clone();
            bad[i] = 0xFF;
            _ = PeImage.Read(bad);
            bad[i] = 0x00;
            _ = PeImage.Read(bad);
        }
    }

    [Fact]
    public void Pe_reader_reads_the_real_loader_when_it_has_been_built()
    {
        var path = NativeBuild.Require(NativeBuild.Loader, "The loader is not built (eng/native.ps1 builds it; eng/verify.ps1 runs that first).");

        var pe = PeImage.Read(File.ReadAllBytes(path));

        Assert.True(pe is { Valid: true, Is32Bit: true, IsDll: true, Forwards: true });
        Assert.Contains(GameFiles.MarkerExport, pe.Exports);
        Assert.Equal(86, pe.Exports.Count);
        Assert.Contains("_BinkCopyToBuffer@28", pe.Exports);
    }

    [Fact]
    public void The_real_loader_forwards_every_export_of_the_games_library_with_the_same_ordinal()
    {
        // The first PC test (2026-12-13) found the game's binkw32.dll exporting 28 functions the
        // loader did not pass on, and install refused. tests/contract/binkw32-exports.txt is that
        // library's own export table; the loader must mirror it, ordinal for ordinal.
        var path = NativeBuild.Require(NativeBuild.Loader, "The loader is not built (eng/native.ps1 builds it; eng/verify.ps1 runs that first).");

        var contract = PeExportTable.GameBinkContract();
        var exports = PeExportTable.Read(File.ReadAllBytes(path));

        Assert.Equal(85, contract.Count);
        var expected = contract.Select(e => $"{e.Ordinal} {e.Name} -> relight_bink.{e.Name}").ToList();
        var actual = exports.Where(e => e.Name != GameFiles.MarkerExport).Select(e => $"{e.Ordinal} {e.Name} -> {e.ForwardedTo}").ToList();
        Assert.Equal(expected, actual);
        var marker = Assert.Single(exports, e => e.Name == GameFiles.MarkerExport);
        Assert.Null(marker.ForwardedTo);
        Assert.DoesNotContain(contract, e => e.Ordinal == marker.Ordinal);
    }

    [Fact]
    public void The_stand_in_video_library_exports_what_the_games_library_exports()
    {
        // The stand-in once exported a single name, so no run of the stand-in game could notice a missing forward.
        var path = NativeBuild.Require(NativeBuild.StandInVideoLibrary, "The stand-in video library is not built (eng/native.ps1 builds it).");

        var exports = PeExportTable.Read(File.ReadAllBytes(path));

        Assert.Equal(PeExportTable.GameBinkContract().Select(e => $"{e.Ordinal} {e.Name}"), exports.Select(e => $"{e.Ordinal} {e.Name}"));
        Assert.All(exports, e => Assert.Null(e.ForwardedTo));

        // The same file through the reader that judges a library: built by a real linker, it is no proxy (M8/T-NITS
        // reads every export, also one without a name).
        Assert.True(PeImage.Read(File.ReadAllBytes(path)) is { Valid: true, Is32Bit: true, IsDll: true, Forwards: false });
    }

    [Fact]
    public void The_pin_compiled_into_the_loader_is_the_manifest_fingerprint_of_the_bundled_file()
    {
        var folder = Path.Combine(RepoPaths.Root, "third_party", "k1dc");
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "MANIFEST.json")));
        var sha = manifest.RootElement.GetProperty("sha256").GetString()!;
        var file = File.ReadAllBytes(Path.Combine(folder, manifest.RootElement.GetProperty("file").GetString()!));
        var pin = string.Concat(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(RepoPaths.Root, "native", "loader", "k1dc_pin.h")), "0x([0-9A-F]{2})").Select(m => m.Groups[1].Value));

        Assert.Equal(sha, GameFiles.Fingerprint(file));
        Assert.Equal(sha, pin);
        Assert.Equal(manifest.RootElement.GetProperty("size").GetInt64(), file.Length);
        Assert.False(manifest.RootElement.GetProperty("modified").GetBoolean());
    }

    [Fact]
    public void The_bundled_payload_is_readable_checked_and_carries_its_licences()
    {
        var store = new Relight.Infrastructure.EmbeddedPayloadStore();

        var fix = store.Items.Single(i => i.Id == "k1dc");
        Assert.Equal("2.0.1", fix.Version);
        Assert.Equal("MPL-2.0", fix.Licence);
        Assert.Equal(fix.Sha256, GameFiles.Fingerprint(store.Read("k1dc")));
        Assert.Contains("Mozilla Public License", store.Licences, StringComparison.Ordinal);
        Assert.Contains("MIT License", store.Licences, StringComparison.Ordinal);
        Assert.Contains("codeberg.org/Synchro", store.Licences, StringComparison.Ordinal);
        Assert.DoesNotContain(store.Licences.Replace("\r\n", string.Empty, StringComparison.Ordinal), c => c == '\n' || c == '\r');

        // The loader is there only when eng/native.ps1 has built it. Either way the store says so truthfully.
        Assert.Equal(store.Complete, store.Items.Any(i => i.Id == "loader"));
        if (store.Complete)
        {
            var loader = PeImage.Read(store.Read("loader"));
            Assert.Contains(GameFiles.MarkerExport, loader.Exports);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => store.Read("loader"));
        }
    }

    [Fact]
    public void Ini_keeps_mixed_line_endings_a_byte_order_mark_and_a_comment_after_a_section_name()
    {
        var text = "\u00EF\u00BB\u00BF[Graphics Options] ; made by hand\r\nV-Sync=0\nWidth=800\r\n\n[Other]\nx=1";
        var ini = IniEditor.Parse(Latin1.GetBytes(text));
        Assert.Equal(Latin1.GetBytes(text), ini.ToBytes());

        Assert.Equal("0", ini.Get("Graphics Options", "V-Sync"));
        ini.Set("Graphics Options", "V-Sync", "1");
        ini.Set("Other", "y", "2");

        // A key added after a last line without a line end: the file still has no final line end (H-C38).
        Assert.Equal(text.Replace("V-Sync=0", "V-Sync=1", StringComparison.Ordinal) + "\r\ny=2", Latin1.GetString(ini.ToBytes()));
        ini.Set("Graphics Options", "V-Sync", "0");
        ini.Remove("Other", "y");
        Assert.Equal(text, Latin1.GetString(ini.ToBytes())); // byte for byte as before
    }

    [Theory]
    [InlineData("RefreshRate = 85", "RefreshRate = 60")]
    [InlineData("Width=1280  ", "Width=60  ")]
    [InlineData("Width=\t1280 ", "Width=\t60 ")]
    [InlineData("Width=   ", "Width=   60")]
    public void Ini_sets_a_value_without_touching_the_spaces_around_it(string line, string set)
    {
        // H-C38: setting a value and setting the old one back gives the line back byte for byte.
        var ini = IniEditor.Parse(Latin1.GetBytes("[Graphics Options]\r\n" + line + "\r\n"));
        var old = ini.Get("Graphics Options", line.Split('=')[0].Trim());

        ini.Set("Graphics Options", line.Split('=')[0].Trim(), "60");
        Assert.Equal("[Graphics Options]\r\n" + set + "\r\n", Latin1.GetString(ini.ToBytes()));
        ini.Set("Graphics Options", line.Split('=')[0].Trim(), old!);
        Assert.Equal("[Graphics Options]\r\n" + line + "\r\n", Latin1.GetString(ini.ToBytes()));
    }

    [Fact]
    public void The_native_unit_test_checks_against_the_same_28_sites_as_the_manifest()
    {
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "third_party", "k1dc", "MANIFEST.json")));
        var wanted = manifest.RootElement.GetProperty("sites").EnumerateArray().Select(s => $"{s[0].GetString()}:{s[1].GetInt32()}").ToList();
        var source = File.ReadAllText(Path.Combine(RepoPaths.Root, "native", "tests", "host_tests.c"));
        var got = System.Text.RegularExpressions.Regex.Matches(source, @"\{ (0x[0-9A-F]{8}), (\d+) \}").Select(m => $"{m.Groups[1].Value}:{m.Groups[2].Value}").ToList();

        Assert.Equal(28, wanted.Count);
        Assert.Equal(wanted, got);
    }
}
