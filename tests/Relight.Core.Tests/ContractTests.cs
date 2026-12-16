using Relight.Core.Changes;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// The agreement between the loader (C) and the tool (C#) on how relight.cfg is read, kept as
/// files in tests/contract and read by the tests of both sides (tests/contract/README.md).
/// </summary>
public class ContractTests
{
    public static TheoryData<string> ConfigCases()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "tests", "contract", "cfg"), "*.cfg").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileNameWithoutExtension(file));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ConfigCases))]
    public void The_tool_reads_a_settings_file_as_the_contract_says(string name)
    {
        var folder = Path.Combine(RepoPaths.Root, "tests", "contract", "cfg");
        var text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(folder, name + ".cfg")));
        var expected = File.ReadAllText(Path.Combine(folder, name + ".expect")).Trim();

        Assert.Equal(expected, LoaderConfig.Parse(text).Effective());
    }

    [Fact]
    public void There_are_contract_cases_and_each_has_its_expectation()
    {
        var folder = Path.Combine(RepoPaths.Root, "tests", "contract", "cfg");
        var cases = Directory.EnumerateFiles(folder, "*.cfg").ToList();

        Assert.True(cases.Count >= 40, $"{cases.Count} cases");   // the count when the interface cases came (loader 11, M10): none may get lost
        Assert.All(cases, c => Assert.True(File.Exists(Path.ChangeExtension(c, ".expect")), c));
    }

    public static TheoryData<string> GuardCases()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "tests", "contract", "guard"), "*.log").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileNameWithoutExtension(file));
        }

        return data;
    }

    /// <summary>
    /// The crash guard's verdict on a loader log (tests/contract/guard): the tool's one rule for a start that died
    /// (<see cref="Relight.Core.Games.LoaderRun.DiedAfterApplying"/>), and so install's guard reset, says what
    /// test_guard_contract in native/tests/host_tests.c checks rl_guard_died says.
    /// </summary>
    [Theory]
    [MemberData(nameof(GuardCases))]
    public void Every_guard_case_is_read_as_the_loader_reads_it(string name)
    {
        var folder = Path.Combine(RepoPaths.Root, "tests", "contract", "guard");
        var expected = File.ReadAllText(Path.Combine(folder, name + ".expect")).Trim();
        var died = expected.Split(' ').Single(w => w.StartsWith("died=", StringComparison.Ordinal)) == "died=1";
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllBytes(game.InGame("relight/relight.log"), File.ReadAllBytes(Path.Combine(folder, name + ".log")));
        var state = rig.Inspector.Inspect(null);

        var run = state.Relight.LastRun;
        Assert.Equal(died, run.DiedAfterApplying());
        // Install resets the guard whenever this log would make the next start hold something back: a start that
        // died, or (loader 9) a game that ended within five seconds of the HUD's first change.
        var skip = expected.Split(' ').Single(w => w.StartsWith("skip=", StringComparison.Ordinal)) == "skip=1";
        var off = expected.Split(' ').Single(w => w.StartsWith("ui_off=", StringComparison.Ordinal)) == "ui_off=1";
        Assert.Equal(died || off || skip, rig.Planner.Plan(state, new InstallOptions(), "t").ClearGuard);

        // The whole verdict (rl_guard_decide), the first line's counts among it: the last "strikes=N" and any "ui=off"
        // before the first line feed, wherever they stand (M6/TL-FIRSTLINE; cases 41 to 45).
        var next = run.NextStart();
        Assert.Equal(expected, $"died={(run.DiedAfterApplying() ? 1 : 0)} strikes={next.Strikes} ui_off={(next.InterfaceOff ? 1 : 0)} skip={(next.Skip ? 1 : 0)}");

        // The interface step (rl_guard_decide): a start that died after "applying hud" or "applying ui" switches that
        // step off, where the log's first line did not say so already. The tool reads the same lines the same way.
        if (run.Interface is not { SwitchedOff: true })
        {
            var switchedOff = off;
            // ... and so does a start that ended within five seconds of the HUD's first change (loader 9), died or not.
            // ... and (loader 11) a session with the scaler or observe in that ended without its "exit", "healthy" or not.
            Assert.Equal(switchedOff, (run.DiedAfterApplying() && (run.AppliedHud() || run.Lines.Contains("applying ui"))) || run.HudEndedEarly() || run.InterfaceSessionUnended());
            // The flag is shared: the HUD pinning goes off with the interface.
            Assert.Equal(switchedOff && (run.AppliedHud() || run.Lines.Contains("applying ui")), run.HudOffByGuard(gameRunning: false));
        }
    }

    [Fact]
    public void There_are_guard_cases_and_each_has_its_expectation()
    {
        var cases = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "tests", "contract", "guard"), "*.log").ToList();

        Assert.True(cases.Count >= 52, $"{cases.Count} cases");   // the count when the interface-session cases came (loader 11, M10): none may get lost
        Assert.All(cases, c => Assert.True(File.Exists(Path.ChangeExtension(c, ".expect")), c));
    }

    /// <summary>
    /// Ten thousand made-up settings files, generated pick for pick as test_cfg_digest in
    /// native/tests/host_tests.c generates them (tests/contract/README.md, "The random files"):
    /// what this side reads must hash to the digest the C side checks too.
    /// </summary>
    [Fact]
    public void Ten_thousand_made_up_files_are_read_as_the_loader_reads_them()
    {
        var folder = Path.Combine(RepoPaths.Root, "tests", "contract", "cfg");
        var generator = new MadeUpConfigs(0x52454C4947485431UL);
        var lines = new List<string>();
        int past = 0, marked = 0;
        var counts = new int[10];
        for (var i = 0; i < 10000; i++)
        {
            var bytes = generator.Next();
            past += bytes.Length > LoaderConfig.MaxBytes ? 1 : 0;
            marked += bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 1 : 0;
            var read = LoaderConfig.Parse(System.Text.Encoding.Latin1.GetString(bytes));
            lines.Add(read.Effective());
            counts[0] += read.Enabled ? 1 : 0;
            counts[1] += read.GraphicsFix ? 1 : 0;
            counts[2] += read.CrashFixes ? 1 : 0;
            counts[3] += read.Wide is null ? 0 : 1;
            counts[4] += read.InterfaceScale != 0 ? 1 : 0;
            counts[5] += read.Fonts ? 1 : 0;
            counts[6] += read.Rows ? 1 : 0;
            counts[7] += read.SaveFix == 1 ? 1 : 0;
            counts[8] += read.SaveFix == 2 ? 1 : 0;
            counts[9] += read.Hud ? 1 : 0;
        }

        var artifacts = Path.Combine(RepoPaths.Root, "artifacts", "contract");
        Directory.CreateDirectory(artifacts);
        File.WriteAllText(Path.Combine(artifacts, "random-cs.txt"), string.Concat(lines.Select(l => l + "\n")));
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(string.Join('\n', lines))));
        var expected = File.ReadAllText(Path.Combine(folder, "random-digest.txt")).Trim();

        // Enough files of every kind, or agreeing on them proves little (the same floors as the C side).
        Assert.True(past >= 500 && marked >= 500, $"past 4096: {past}, with a mark: {marked}");
        Assert.True(counts[0] >= 1000 && counts[1] >= 1000 && counts[2] >= 1000 && counts[7] >= 500 && counts[8] >= 500 && counts[9] >= 1000, string.Join(' ', counts));
        Assert.True(counts[3] >= 200 && counts[4] >= 50 && counts[5] >= 20 && counts[6] >= 20, string.Join(' ', counts));
        if (digest != expected)
        {
            var theirs = Path.Combine(artifacts, "random-c.txt");
            var first = File.Exists(theirs) ? File.ReadLines(theirs).Zip(lines).Select((pair, index) => (pair, index)).FirstOrDefault(x => x.pair.First != x.pair.Second) : default;
            Assert.Fail($"The made-up files read to {digest}; random-digest.txt says {expected}." + (first.pair.First is null ? string.Empty : $" First file read differently: number {first.index}: C {first.pair.First}, C# {first.pair.Second}"));
        }
    }

    /// <summary>The generator of test_cfg_digest (host_tests.c), pick for pick: SplitMix64, then "% n".</summary>
    private sealed class MadeUpConfigs(ulong seed)
    {
        private static readonly string[] Keys = ["enabled", "k1dc", "memfix", "width", "height", "ui", "uifonts", "uirows", "savefix", "hud"];
        private static readonly string[] Near = ["Enabled", "enabledx", "xenabled", " enabled", "k1dc ", "ui2", "widt", "heightt", "savefix\t", "uiFonts", "MEMFIX", ""];
        private static readonly string[] Values = ["0", "1", "2", "4", "00001", "01", "1920", "1080", "1200", "3840", "2160", "99999", "123456", "1 ", "-1", "", "3", "2560", "1440", "1600"];
        private static readonly string[] BeforeEquals = [" ", "\t"];
        private static readonly string[] Trailing = [" ", "\t", "\r"];
        private static readonly string[][] Good = [["1", "1", "1"], ["1", "1", "1"], ["1", "1", "1"], ["2560", "2560", "3840"], ["1440", "1440", "2160"], ["1", "2", "3"], ["1", "1", "1"], ["1", "1", "1"], ["1", "2", "2"], ["1", "1", "0"]];
        private static readonly string[] Junk = ["=", "#", ";", "x", "1", "", "", "\u00EF\u00BB\u00BF", " ", "\t", "\r", "enabled"];
        private ulong state = seed;
        private readonly List<byte> output = [];

        private ulong SplitMix64()
        {
            var z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        private int Pick(int n) => (int)(SplitMix64() % (ulong)n);

        private void Emit(string text) => output.AddRange(System.Text.Encoding.Latin1.GetBytes(text));

        public byte[] Next()
        {
            output.Clear();
            if (Pick(10) == 0)
            {
                Emit("\u00EF\u00BB\u00BF");
            }

            var big = Pick(4) == 0;
            var lines = 1 + Pick(big ? 400 : 16);
            for (var i = 0; i < lines; i++)
            {
                var kind = Pick(10);
                if (kind < 6)
                {
                    var key = 10;   // 10: no key of ours
                    if (Pick(4) == 0)
                    {
                        Emit(Near[Pick(12)]);
                    }
                    else
                    {
                        key = Pick(10);
                        Emit(Keys[key]);
                    }

                    if (Pick(8) == 0)
                    {
                        Emit(BeforeEquals[Pick(2)]);
                    }

                    if (Pick(16) != 0)
                    {
                        Emit("=");
                    }

                    var how = Pick(4);
                    if (how == 0)
                    {
                        var n = Pick(7);
                        for (var j = 0; j < n; j++)
                        {
                            output.Add((byte)('0' + Pick(10)));
                        }
                    }
                    else if (how == 1 || key == 10)
                    {
                        Emit(Values[Pick(20)]);
                    }
                    else
                    {
                        Emit(Good[key][Pick(3)]);
                    }

                    if (Pick(8) == 0)
                    {
                        Emit(Trailing[Pick(3)]);
                    }
                }
                else if (kind < 8)
                {
                    var n = Pick(12);
                    for (var j = 0; j < n; j++)
                    {
                        var token = Pick(12);
                        if (token == 5)
                        {
                            output.Add(0);
                        }
                        else if (token == 6)
                        {
                            output.Add((byte)(0x80 + Pick(128)));
                        }
                        else
                        {
                            Emit(Junk[token]);
                        }
                    }
                }
                else if (kind == 8)
                {
                    Emit("; ");
                    Emit(new string('x', Pick(300)));
                }
                else if (Pick(3) == 0)
                {
                    // A whole interface block as install writes it (loader 11): a factor needs its size and hud=1.
                    Emit(Pick(2) == 0 ? "width=2560\r\nheight=1440\r\nhud=1\r\nui=2\r\nuifonts=1\r\nuirows=1" : "width=3840\r\nheight=2160\r\nhud=1\r\nui=3\r\nuifonts=1\r\nuirows=1");
                }

                var end = Pick(8);
                Emit(end < 4 ? "\r\n" : end < 6 ? "\n" : end == 6 ? "\r\r\n" : string.Empty);
            }

            return [.. output];
        }
    }

    [Fact]
    public void What_the_installer_writes_is_read_back_as_what_it_meant()
    {
        foreach (var (graphics, crash) in new[] { (true, true), (false, true), (true, false) })
        {
            foreach (var size in ScreenSize.Allowed.Cast<ScreenSize?>().Prepend(null))
            {
                foreach (var hud in new[] { false, true })
                {
                    var read = LoaderConfig.Parse(GameFiles.ConfigText(graphics, crash, size, hud: hud));

                    Assert.True(read.Sound);
                    Assert.True(read.Enabled);
                    Assert.Equal((graphics, crash, size), (read.GraphicsFix, read.CrashFixes, read.Wide));
                    Assert.Equal(size is not null && hud, read.Hud);  // no hud line without widescreen
                    Assert.Equal(0, read.InterfaceScale);
                }

                // The scaler's settings are read as the contract says: the size's own factor, with the HUD pinned
                // (loader 11, ADR 0019).
                var scaled = LoaderConfig.Parse(GameFiles.ConfigText(graphics, crash, size, ui: size?.InterfaceScale ?? 0, hud: true));
                Assert.Equal(size?.InterfaceScale ?? 0, scaled.InterfaceScale);
                Assert.Equal(size?.InterfaceScale > 0, scaled.Fonts && scaled.Rows);
                Assert.True(scaled.Sound);
                Assert.Empty(scaled.Ignored);

                // Observing goes with every widescreen size, and is written only with one.
                var observed = LoaderConfig.Parse(GameFiles.ConfigText(graphics, crash, size, ui: 1, hud: true));
                Assert.Equal(size is null ? 0 : 1, observed.InterfaceScale);
                Assert.True(observed.Sound);
            }
        }
    }
}
