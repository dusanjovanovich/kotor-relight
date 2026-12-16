using System.IO.Abstractions;
using Microsoft.Extensions.Logging;
using Relight.Infrastructure;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>Relight's own daily log, written into a real temporary folder of this machine's disk.</summary>
public sealed class FileLogTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private readonly string temp = Path.Combine(Path.GetTempPath(), "relight-log-" + Guid.NewGuid().ToString("N"));

    public FileLogTests() => Directory.CreateDirectory(temp);

    private string Data => Path.Combine(temp, "data");

    public void Dispose() => Directory.Delete(temp, recursive: true);

    [Fact]
    public void Information_and_above_is_written_with_its_exception_and_debug_is_not()
    {
        var log = Log();

        Assert.Null(log.BeginScope("a scope"));
        Write(log, LogLevel.Debug, "not this");
        Assert.False(Directory.Exists(Path.Combine(Data, "logs"))); // nothing written, not even the folder

        Write(log, LogLevel.Warning, "journal.json skipped", new InvalidDataException("not JSON"));
        Write(log, LogLevel.Information, "done");

        Assert.Equal(
            "2026-12-13T12:00:00.000Z Warning     journal.json skipped | InvalidDataException: not JSON\n2026-12-13T12:00:00.000Z Information done\n",
            File.ReadAllText(Path.Combine(Data, "logs", "relight-20261213.log")));
    }

    [Fact]
    public void A_log_that_cannot_be_written_never_breaks_the_command()
    {
        // A file where the data folder should be: the logs folder cannot be made under it.
        File.WriteAllText(Data, "a file, not a folder");
        var log = Log();

        Write(log, LogLevel.Error, "something went wrong");

        Assert.Equal("a file, not a folder", File.ReadAllText(Data));
        Assert.Equal([Data], Directory.GetFileSystemEntries(temp));   // and no log written somewhere else instead
    }

    private static void Write(FileLog log, LogLevel level, string text, Exception? exception = null) =>
        log.Log(level, default, text, exception, (state, _) => state);

    private FileLog Log() => new(new FileSystem(), new FakeEnvironment(Data), new FixedClock(Now));
}
