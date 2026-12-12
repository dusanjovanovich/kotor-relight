using Relight.TestKit;

namespace Relight.Cli.Tests;

/// <summary>
/// Compares text with a file in snapshots/. On a difference the new text is written next to it as
/// *.received.txt and the test fails. To accept new output after reviewing it, run the tests with
/// RELIGHT_ACCEPT_SNAPSHOTS=1 (see docs/testing.md).
/// </summary>
public static class Snapshot
{
    public const string AcceptVariable = "RELIGHT_ACCEPT_SNAPSHOTS";

    public static void Match(string name, string actual)
    {
        var folder = Path.Combine(RepoPaths.Root, "tests", "Relight.Cli.Tests", "snapshots");
        var expectedPath = Path.Combine(folder, name + ".txt");
        var receivedPath = Path.Combine(folder, name + ".received.txt");
        actual = actual.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n') + "\n";

        var expected = File.Exists(expectedPath) ? File.ReadAllText(expectedPath).Replace("\r\n", "\n", StringComparison.Ordinal) : null;
        if (expected == actual)
        {
            File.Delete(receivedPath);
            return;
        }

        if (Environment.GetEnvironmentVariable(AcceptVariable) == "1")
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(expectedPath, actual);
            File.Delete(receivedPath);
            return;
        }

        Directory.CreateDirectory(folder);
        File.WriteAllText(receivedPath, actual);
        Assert.Fail($"Output differs from snapshots/{name}.txt. The new output is in {name}.received.txt. Compare the two; if the change is intended, accept it with {AcceptVariable}=1.");
    }
}
