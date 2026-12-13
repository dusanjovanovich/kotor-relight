using System.Globalization;
using System.IO.Compression;
using System.Text;
using Relight.Cli.Terminal;
using Relight.Core;
using Relight.Core.Reports;
using Spectre.Console;

namespace Relight.Cli;

/// <summary>Writes a report zip and tells the user exactly what is in it.</summary>
internal static class ReportWriter
{
    public static int Write(AppHost host, Screen screen, IReadOnlyList<ReportEntry> entries, string? output)
    {
        var files = host.Files;
        var now = host.Clock.GetUtcNow();
        var name = string.Create(CultureInfo.InvariantCulture, $"relight-report-{now:yyyyMMdd-HHmmss}.zip");
        string path;
        if (output is not null)
        {
            if (string.IsNullOrWhiteSpace(output))
            {
                host.Error.WriteLine("--output needs the name of a file or a folder for the zip, for example --output report.zip.");
                return (int)ExitCode.Usage;
            }

            try
            {
                path = files.Path.GetFullPath(output);
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                host.Error.WriteLine($"--output: '{output}' is not a path Windows accepts ({e.Message}).");
                return (int)ExitCode.Usage;
            }

            if (files.Directory.Exists(path))
            {
                path = files.Path.Combine(path, name);
            }
        }
        else
        {
            var home = host.Environment.GetVariable("USERPROFILE") ?? host.Environment.GetVariable("HOME");
            // The Desktop may have been moved into OneDrive; if neither is there, this folder will do.
            string[] desktops = home is null ? [] : [files.Path.Combine(home, "Desktop"), files.Path.Combine(home, "OneDrive", "Desktop")];
            path = files.Path.Combine(desktops.FirstOrDefault(files.Directory.Exists) ?? files.Directory.GetCurrentDirectory(), name);
        }

        if (files.File.Exists(path))
        {
            host.Error.WriteLine($"There is already a file at {path}. Give another name with --output.");
            return (int)ExitCode.Refused;
        }

        // Written to a new file of its own beside the target, then moved: a zip cut off half way
        // never sits under the name, and a file that appears at that name meanwhile is never replaced (H-C10).
        var temporary = path + "." + Guid.NewGuid().ToString("N")[..8] + ".partial";
        try
        {
            using (var stream = files.FileStream.New(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var entry in entries)
                {
                    var item = zip.CreateEntry(entry.Name, CompressionLevel.Optimal);
                    item.LastWriteTime = now;
                    using var writer = new StreamWriter(item.Open(), new UTF8Encoding(false));
                    writer.Write(entry.Text);
                }
            }

            files.File.Move(temporary, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                if (files.File.Exists(temporary))
                {
                    files.File.Delete(temporary);
                }
            }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException)
            {
                host.Error.WriteLine($"A part-written file is left at {temporary}; delete it.");
            }

            host.Error.WriteLine($"The report could not be written to {path}: {e.Message}");
            return (int)ExitCode.Failure;
        }

        screen.Heading("Report");
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(3)).AddColumn();
        foreach (var entry in entries)
        {
            grid.AddRow(screen.Strong(Markup.Escape(entry.Name)), Markup.Escape(entry.What));
        }

        screen.Console.Write(grid);
        screen.Line();
        screen.Line("Written to " + Markup.Escape(path));
        screen.Line(screen.Muted("Names of the user, the home folder and the PC were replaced. Nothing was sent anywhere."));
        screen.Line(screen.Muted("Open the zip and look before you attach it to a bug report."));
        return (int)ExitCode.Ok;
    }
}
