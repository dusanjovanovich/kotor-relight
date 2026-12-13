using System.Diagnostics.Eventing.Reader;
using System.Runtime.Versioning;
using Relight.Core.Ports;

namespace Relight.Infrastructure.Windows;

/// <summary>
/// Reads Windows' event logs for crashes of the game ("Application Error", event 1000) and for
/// files Windows refused to load (code integrity, events 3033 and 3077). An ordinary user may
/// read the Application log; the code-integrity log may be closed to them, and then that half is
/// simply empty. Nothing is ever written, cleared or changed.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsCrashLog : ICrashLog
{
    private const int Most = 5;
    private const string GraphicsFix = "k1-modern-driver-compatibility.asi";

    /// <inheritdoc />
    public bool Available => true;

    /// <inheritdoc />
    public IReadOnlyList<CrashRecord> Recent(string exeName, string loaderName, DateTimeOffset since)
    {
        var found = new List<CrashRecord>();
        var milliseconds = (long)Math.Max(0, (DateTimeOffset.UtcNow - since).TotalMilliseconds);
        var recent = FormattableString.Invariant($"TimeCreated[timediff(@SystemTime) <= {milliseconds}]");

        // Event 1000 of "Application Error": the program, its version and stamp, the faulting
        // module, its version and stamp, the exception code, the offset.
        Read("Application", $"*[System[Provider[@Name='Application Error'] and (EventID=1000) and {recent}]]", record =>
        {
            var values = record.Properties;
            if (values.Count > 6 && string.Equals(values[0].Value as string, exeName, StringComparison.OrdinalIgnoreCase))
            {
                found.Add(new CrashRecord(When(record), false, values[3].Value as string ?? "?", (values[6].Value as string ?? "?").ToLowerInvariant()));
            }
        });

        // Code integrity: "... attempted to load <file> that did not meet the ... signing level requirements."
        Read("Microsoft-Windows-CodeIntegrity/Operational", $"*[System[(EventID=3033 or EventID=3077) and {recent}]]", record =>
        {
            var text = string.Join(' ', record.Properties.Select(p => p.Value?.ToString() ?? string.Empty));
            if (!text.Contains(System.IO.Path.GetFileNameWithoutExtension(exeName), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            // Relight's loader, or the unsigned graphics fix it loads.
            foreach (var file in new[] { loaderName, GraphicsFix })
            {
                if (text.Contains(file, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(new CrashRecord(When(record), true, file, string.Empty));
                    break;
                }
            }
        });

        return [.. found.OrderByDescending(r => r.When).Take(Most)];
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
