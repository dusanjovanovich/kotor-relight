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
            path = files.Path.GetFullPath(output);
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

        try
        {
            using (var stream = files.File.Create(path))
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
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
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
