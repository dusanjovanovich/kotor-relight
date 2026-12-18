using System.Diagnostics.Eventing.Reader;
using System.Runtime.Versioning;
using Relight.Core.Ports;

namespace Relight.Infrastructure.Windows;

/// <summary>
/// Reads Windows' event logs for crashes of the game ("Application Error", event 1000), for the game not
/// responding and being closed ("Application Hang", event 1002), and for
/// files Windows refused to load (code integrity, events 3033 and 3077). An ordinary user may
/// read the Application log; the code-integrity log may be closed to them, and then that half is
/// simply empty. Nothing is ever written, cleared or changed.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsCrashLog : ICrashLog
{
    private const int Most = 5;

    /// <inheritdoc />
    public bool Available => true;

    /// <inheritdoc />
    public IReadOnlyList<CrashRecord> Recent(string exeName, string loaderName, DateTimeOffset since)
    {
        var found = new List<CrashRecord>();
        var milliseconds = (long)Math.Max(0, (DateTimeOffset.UtcNow - since).TotalMilliseconds);
        var recent = FormattableString.Invariant($"TimeCreated[timediff(@SystemTime) <= {milliseconds}]");

        // Event 1000 of "Application Error"; the mapping is WindowsEventMapping's, tested on any system.
        Read("Application", $"*[System[Provider[@Name='Application Error'] and (EventID=1000) and {recent}]]", record =>
        {
            if (WindowsEventMapping.ApplicationError([.. record.Properties.Select(p => p.Value)], When(record), exeName) is { } crash)
            {
                found.Add(crash);
            }
        });

        // Event 1002 of "Application Hang": the game stopped answering Windows and was closed (M13, finding 5). 1001's
        // AppHangB1 repeats it, and System's display events say nothing of this game: neither is read.
        Read("Application", $"*[System[Provider[@Name='Application Hang'] and (EventID=1002) and {recent}]]", record =>
        {
            if (WindowsEventMapping.ApplicationHang([.. record.Properties.Select(p => p.Value)], When(record), exeName) is { } hang)
            {
                found.Add(hang);
            }
        });

        // Code integrity: "... attempted to load <file> that did not meet the ... signing level requirements."
        Read("Microsoft-Windows-CodeIntegrity/Operational", $"*[System[(EventID=3033 or EventID=3077) and {recent}]]", record =>
        {
            var text = string.Join(' ', record.Properties.Select(p => p.Value?.ToString() ?? string.Empty));
            if (WindowsEventMapping.CodeIntegrity(text, When(record), exeName, loaderName) is { } refused)
            {
                found.Add(refused);
            }
        });

        return WindowsEventMapping.Newest(found, Most);
    }

    private static DateTimeOffset When(EventRecord record) =>
        record.TimeCreated is { } time ? new DateTimeOffset(time.ToUniversalTime(), TimeSpan.Zero) : DateTimeOffset.MinValue;

    private static void Read(string log, string query, Action<EventRecord> each)
    {
        try
        {
            using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, query) { ReverseDirection = true });
            for (var i = 0; i < 200; i++)
            {
                using var record = reader.ReadEvent();
                if (record is null)
                {
                    break;
                }

                each(record);
            }
        }
#pragma warning disable CA1031 // A log that is missing, closed to this user or unreadable is "nothing to report", whatever the exception.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }
}
