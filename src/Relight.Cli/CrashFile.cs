using System.Globalization;
using System.Text;
using Relight.Core.Reports;

namespace Relight.Cli;

/// <summary>
/// Writes what is known about an unexpected failure of Relight itself to a text file in its
/// logs folder, with the user's and the PC's names taken out. Never throws.
/// </summary>
internal static class CrashFile
{
    public static string? Write(AppHost host, string[] args, Exception error)
    {
        try
        {
            var redactor = new Redactor(host.Environment);
            var now = host.Clock.GetLocalNow();
            var folder = host.Files.Path.Combine(host.Environment.DataFolder, "logs");
            var text = new StringBuilder();
            text.AppendLine(CultureInfo.InvariantCulture, $"Relight {host.Version}{(host.Commit.Length == 0 ? string.Empty : " (commit " + host.Commit + ")")} failed unexpectedly on {now:yyyy-MM-dd HH:mm:ss}.");
            text.AppendLine(CultureInfo.InvariantCulture, $"Command: relight {string.Join(' ', args)}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Windows: {(host.Environment.IsWindows ? "yes" : "no (simulated)")}");
            text.AppendLine();
            text.AppendLine(error.ToString());
            if (Core.Changes.AtomicFile.IsLink(host.Files, folder))
            {
                return null; // a junction: the same rule as the daily log, nothing through it (final M5e F3, safety L3)
            }

            host.Files.Directory.CreateDirectory(folder);
            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(redactor.Clean(text.ToString()));

            // Created new, under a name not taken yet: an earlier crash in the same second is never overwritten (M5e A3).
            for (var n = 1; n <= 100; n++)
            {
                var path = host.Files.Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"crash-{now:yyyyMMdd-HHmmss}{(n == 1 ? string.Empty : "-" + n)}.txt"));
                try
                {
                    using var stream = host.Files.FileStream.New(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    stream.Write(bytes);
                    return path;
                }
                catch (IOException) when (host.Files.File.Exists(path))
                {
                    // taken: the next name
                }
            }

            return null;
        }
#pragma warning disable CA1031 // Reporting a failure must not fail.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }
}
