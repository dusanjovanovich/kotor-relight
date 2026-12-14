using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Relight.Core.Ports;

namespace Relight.Infrastructure;

/// <summary>
/// The payload carried inside the tool as embedded resources. The graphics fix is checked against
/// the fingerprint in its manifest (third_party/k1dc/MANIFEST.json, also embedded); the loader is
/// built from this repository's own source, so its fingerprint is simply what was built.
/// </summary>
public sealed class EmbeddedPayloadStore : IPayloadStore
{
    /// <summary>The loader's own format number (the first line of its log: "relight-loader 6").</summary>
    public const string LoaderFormat = "10";

    private readonly Assembly assembly = typeof(EmbeddedPayloadStore).Assembly;
    private readonly List<PayloadItem> items = [];

    /// <summary>Reads the manifest and lists what is bundled.</summary>
    public EmbeddedPayloadStore()
    {
        using var manifest = JsonDocument.Parse(Resource("payload/k1dc.json") ?? throw new InvalidDataException("The payload manifest is missing."));
        var root = manifest.RootElement;
        items.Add(new PayloadItem(
            "k1dc",
            root.GetProperty("name").GetString()!,
            root.GetProperty("sha256").GetString()!.ToUpperInvariant(),
            root.GetProperty("size").GetInt64(),
            root.GetProperty("version").GetString()!,
            root.GetProperty("licence").GetString()!,
            root.GetProperty("source").GetString()!));

        var loader = Resource("payload/loader.dll");
        if (loader is not null)
        {
            items.Add(new PayloadItem("loader", "Relight loader", Convert.ToHexString(SHA256.HashData(loader)), loader.Length, LoaderFormat, "GPL-3.0-only", "built from native/loader in Relight's source"));
        }
    }

    /// <inheritdoc />
    public bool Complete => items.Count == 2;

    /// <inheritdoc />
    public IReadOnlyList<PayloadItem> Items => items;

    /// <inheritdoc />
    public string Licences
    {
        get
        {
            var text = new StringBuilder();
            text.AppendLine("Relight - licences for the files in this folder and for binkw32.dll in the game folder");
            text.AppendLine("=====================================================================================");
            text.AppendLine();
            text.AppendLine("binkw32.dll (in the game folder) is Relight's loader. Copyright (C) 2026 Relight contributors.");
            text.AppendLine("It is free software under the GNU General Public License, version 3. There is NO WARRANTY.");
            text.AppendLine("The licence text is the file LICENSE that came with relight.exe. The source code is named in SOURCE.txt there.");
            text.AppendLine("The four crash guards it applies are by VexFlint, from KotOR Patch Manager (MIT licence, below).");
            text.AppendLine();
            text.AppendLine("k1-modern-driver-compatibility.asi is K1 Modern Driver Compatibility by Synchro, shipped unmodified.");
            text.AppendLine("It is under the Mozilla Public License 2.0 (below). Its source code:");
            text.AppendLine(items[0].Origin);
            text.AppendLine();
            text.AppendLine("relight_bink.dll (in the game folder) is the game's own binkw32.dll, renamed. It belongs to the game.");
            text.AppendLine();
            foreach (var (title, name) in new[] { ("KotOR Patch Manager - MIT License", "payload/kpm.licence"), ("K1 Modern Driver Compatibility - Mozilla Public License 2.0", "payload/k1dc.licence"), ("K1 Modern Driver Compatibility - third-party notices", "payload/k1dc.notices") })
            {
                text.AppendLine(new string('-', 80));
                text.AppendLine(title);
                text.AppendLine(new string('-', 80));
                text.AppendLine(Encoding.UTF8.GetString(Resource(name) ?? []).ReplaceLineEndings("\r\n"));
            }

            return text.ToString().ReplaceLineEndings("\r\n");
        }
    }

    /// <inheritdoc />
    public byte[] Read(string id)
    {
        var item = items.FirstOrDefault(i => i.Id == id) ?? throw new InvalidDataException($"This build does not contain '{id}'.");
        var bytes = Resource(id == "loader" ? "payload/loader.dll" : "payload/k1dc.asi")!;
        return bytes.Length == item.Size && Convert.ToHexString(SHA256.HashData(bytes)) == item.Sha256
            ? bytes
            : throw new InvalidDataException($"The bundled file '{id}' does not match its fingerprint. This copy of Relight is damaged.");
    }

    private byte[]? Resource(string name)
    {
        using var stream = assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}

/// <summary>A lock file in Relight's data folder, held open for as long as a change runs.</summary>
public sealed class FileInstanceLock : IInstanceLock
{
    private const int PendingTries = 6;

    private readonly Func<string, FileStream> open;
    private readonly Action<TimeSpan> pause;

    /// <summary>The real lock file.</summary>
    public FileInstanceLock()
        : this(path => new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose), Thread.Sleep)
    {
    }

    /// <summary>For tests: how the file is opened, and how a pause between tries is made.</summary>
    public FileInstanceLock(Func<string, FileStream> open, Action<TimeSpan> pause)
    {
        this.open = open;
        this.pause = pause;
    }

    /// <inheritdoc />
    public IDisposable? TryAcquire(string folder)
    {
        // A folder that cannot be made, or a file that may not be written, is not "another Relight":
        // those errors go up as they are, so the user is told what is really wrong.
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "lock");
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return open(path);
            }
            catch (IOException) when (File.Exists(path))
            {
                return null; // the file is there and held open: another Relight is at work
            }
            catch (UnauthorizedAccessException) when (File.Exists(path))
            {
                // On Windows the previous run's lock file stays "delete pending" while a scanner still has it
                // open, and opening such a file is "access denied". It goes away in a moment; if it does not,
                // it is still another Relight's file, not a permission problem (H-C36).
                if (attempt == PendingTries)
                {
                    return null;
                }

                pause(TimeSpan.FromMilliseconds(200));
            }
        }
    }
}
