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
    /// <summary>The loader's own format number (the first line of its log: "relight-loader 4").</summary>
    public const string LoaderFormat = "4";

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
    /// <inheritdoc />
    public IDisposable? TryAcquire(string folder)
    {
        // A folder that cannot be made, or a file that may not be written, is not "another Relight":
        // those errors go up as they are, so the user is told what is really wrong.
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "lock");
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException) when (File.Exists(path))
        {
            return null; // the file is there and held open: another Relight is at work
        }
    }
}
