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

        Assert.True(cases.Count >= 15);
        Assert.All(cases, c => Assert.True(File.Exists(Path.ChangeExtension(c, ".expect")), c));
    }

    [Fact]
    public void What_the_installer_writes_is_read_back_as_what_it_meant()
    {
        foreach (var (graphics, crash) in new[] { (true, true), (false, true), (true, false) })
        {
            foreach (var size in ScreenSize.Allowed.Cast<ScreenSize?>().Prepend(null))
            {
                foreach (var scaled in new[] { false, true })
                {
                    var read = LoaderConfig.Parse(GameFiles.ConfigText(graphics, crash, size, scaled));

                    Assert.True(read.Sound);
                    Assert.True(read.Enabled);
                    Assert.Equal((graphics, crash, size), (read.GraphicsFix, read.CrashFixes, read.Wide));
                    Assert.Equal(size is not null && scaled ? size.InterfaceScale : 0, read.InterfaceScale);
                }
            }
        }
    }
}
