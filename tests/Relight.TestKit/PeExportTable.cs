using System.Buffers.Binary;
using System.Text;

namespace Relight.TestKit;

/// <summary>One export of a DLL: its ordinal, its name and, for a forward, the "dll.Name" it points at.</summary>
public sealed record PeExport(int Ordinal, string Name, string? ForwardedTo);

/// <summary>
/// Reads the whole export table of a DLL the build made (ordinals and forwards included), for
/// tests that compare it with tests/contract/binkw32-exports.txt. Only for files this repository
/// built: it throws on anything it does not understand instead of guarding every offset.
/// </summary>
public static class PeExportTable
{
    /// <summary>The game's own video library's exports, as recorded in tests/contract/binkw32-exports.txt.</summary>
    public static IReadOnlyList<(int Ordinal, string Name)> GameBinkContract() =>
        [.. File.ReadAllLines(Path.Combine(RepoPaths.Root, "tests", "contract", "binkw32-exports.txt"))
            .Where(line => line.Length > 0 && line[0] != '#')
            .Select(line => line.Split(' '))
            .Select(parts => (int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), parts[1]))];

    /// <summary>Every named export of a 32-bit DLL.</summary>
    public static IReadOnlyList<PeExport> Read(byte[] file)
    {
        var pe = (int)U32(file, 0x3C);
        var optional = pe + 24;
        int sectionCount = U16(file, pe + 6);
        int optionalSize = U16(file, pe + 20);
        var sections = Enumerable.Range(0, sectionCount)
            .Select(i => optional + optionalSize + (i * 40))
            .Select(at => (Rva: U32(file, at + 12), Size: Math.Max(U32(file, at + 8), U32(file, at + 16)), Raw: U32(file, at + 20)))
            .ToList();
        int Offset(uint rva)
        {
            var (start, _, raw) = sections.Single(s => rva >= s.Rva && rva < s.Rva + s.Size);
            return (int)(raw + (rva - start));
        }

        string Text(int at) => Encoding.ASCII.GetString(file, at, Array.IndexOf(file, (byte)0, at) - at);

        var exportRva = U32(file, optional + 0x60);
        var exportSize = U32(file, optional + 0x64);
        var directory = Offset(exportRva);
        var ordinalBase = (int)U32(file, directory + 16);
        var nameCount = (int)U32(file, directory + 24);
        var functions = Offset(U32(file, directory + 28));
        var names = Offset(U32(file, directory + 32));
        var ordinals = Offset(U32(file, directory + 36));
        var exports = new List<PeExport>();
        for (var i = 0; i < nameCount; i++)
        {
            int index = U16(file, ordinals + (i * 2));
            var target = U32(file, functions + (index * 4));
            var forward = target >= exportRva && target < exportRva + exportSize ? Text(Offset(target)) : null;
            exports.Add(new PeExport(ordinalBase + index, Text(Offset(U32(file, names + (i * 4)))), forward));
        }

        return exports;
    }

    private static uint U32(byte[] file, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(offset, 4));

    private static ushort U16(byte[] file, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(offset, 2));
}
