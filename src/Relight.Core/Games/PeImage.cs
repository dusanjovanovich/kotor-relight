using System.Buffers.Binary;
using System.Text;

namespace Relight.Core.Games;

/// <summary>What Relight needs to know about a Windows DLL to decide whether it may sit next to it.</summary>
/// <param name="Valid">The bytes are a readable PE file.</param>
/// <param name="Is32Bit">Built for 32-bit x86, like the game.</param>
/// <param name="IsDll">Marked as a DLL.</param>
/// <param name="Exports">The names it exports.</param>
/// <param name="Forwards">True when at least one export, named or by number only, points at another DLL: the mark of a proxy.</param>
public sealed record PeInfo(bool Valid, bool Is32Bit, bool IsDll, IReadOnlyList<string> Exports, bool Forwards)
{
    /// <summary>The number (ordinal) each name in <see cref="Exports"/> is exported under, in the same order.</summary>
    public IReadOnlyList<int> Ordinals { get; init; } = [];
}

/// <summary>
/// A small, defensive reader for the export table of a PE file. Every offset is range-checked: the
/// input is a file from someone's disk and may be anything.
/// </summary>
public static class PeImage
{
    private const int MaxExports = 4096;
    private static readonly PeInfo Invalid = new(false, false, false, [], false);

    /// <summary>Reads the headers and export names. Never throws on bad input.</summary>
    public static PeInfo Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < 0x40 || file[0] != 'M' || file[1] != 'Z')
        {
            return Invalid;
        }

        var pe = (int)U32(file, 0x3C);
        if (pe < 0 || pe > file.Length - 0x18 || U32(file, pe) != 0x0000_4550)
        {
            return Invalid;
        }

        var coff = pe + 4;
        var machine = U16(file, coff);
        int sectionCount = U16(file, coff + 2);
        int optionalSize = U16(file, coff + 16);
        var characteristics = U16(file, coff + 18);
        var optional = coff + 20;
        if (optional + optionalSize > file.Length || optionalSize < 0x60 + 8 || U16(file, optional) != 0x010B)
        {
            // Not a 32-bit (PE32) image: say so, but nothing more can be read safely here.
            return new PeInfo(true, false, (characteristics & 0x2000) != 0, [], false);
        }

        var sections = new List<(uint Rva, uint Size, uint Raw)>();
        var table = optional + optionalSize;
        for (var i = 0; i < sectionCount && table + ((i + 1) * 40) <= file.Length; i++)
        {
            var at = table + (i * 40);
            sections.Add((U32(file, at + 12), Math.Max(U32(file, at + 8), U32(file, at + 16)), U32(file, at + 20)));
        }

        var exportRva = U32(file, optional + 0x60);
        var exportSize = U32(file, optional + 0x64);
        var names = new List<string>();
        var numbers = new List<int>();
        var forwards = false;
        var directory = Offset(sections, exportRva, file.Length);
        if (exportRva != 0 && directory >= 0 && directory + 40 <= file.Length)
        {
            var ordinalBase = U32(file, directory + 16);
            var functionCount = U32(file, directory + 20);
            var nameCount = U32(file, directory + 24);
            var functions = Offset(sections, U32(file, directory + 28), file.Length);
            var namePointers = Offset(sections, U32(file, directory + 32), file.Length);
            var ordinals = Offset(sections, U32(file, directory + 36), file.Length);
            if (nameCount > MaxExports || functionCount > MaxExports || functions < 0 || namePointers < 0 || ordinals < 0)
            {
                return Invalid;
            }

            for (var i = 0; i < nameCount; i++)
            {
                if (namePointers + ((i + 1) * 4) > file.Length || ordinals + ((i + 1) * 2) > file.Length)
                {
                    return Invalid;
                }

                var name = Text(file, Offset(sections, U32(file, namePointers + (i * 4)), file.Length));
                int index = U16(file, ordinals + (i * 2));
                if (name is null || index >= functionCount || functions + ((index + 1) * 4) > file.Length)
                {
                    return Invalid;
                }

                names.Add(name);
                numbers.Add((int)Math.Min(ordinalBase + (uint)index, int.MaxValue));

            }

            // An export whose address lies inside the export table itself is a forward: it holds the text
            // "otherdll.Function" instead of code. Every function counts, also one exported by number only, without a
            // name (M8/T-NITS): a proxy could forward only those.
            if (functions + ((long)functionCount * 4) > file.Length)
            {
                return Invalid;
            }

            for (var i = 0; i < functionCount; i++)
            {
                var target = U32(file, functions + (i * 4));
                forwards |= target >= exportRva && target < exportRva + exportSize;
            }
        }

        return new PeInfo(true, machine == 0x014C, (characteristics & 0x2000) != 0, names, forwards) { Ordinals = numbers };
    }

    /// <summary>
    /// The names a program imports from one DLL, read from the file on disk. Imports by number are
    /// left out. Never throws; an unreadable file gives an empty list.
    /// </summary>
    public static IReadOnlyList<string> Imports(ReadOnlySpan<byte> file, string dll)
    {
        var names = new List<string>();
        if (file.Length < 0x40 || file[0] != 'M' || file[1] != 'Z')
        {
            return names;
        }

        var pe = (int)U32(file, 0x3C);
        if (pe < 0 || pe > file.Length - 0x18 || U32(file, pe) != 0x0000_4550)
        {
            return names;
        }

        var coff = pe + 4;
        int sectionCount = U16(file, coff + 2);
        int optionalSize = U16(file, coff + 16);
        var optional = coff + 20;
        if (optional + optionalSize > file.Length || optionalSize < 0x68 + 8 || U16(file, optional) != 0x010B)
        {
            return names;
        }

        var sections = new List<(uint Rva, uint Size, uint Raw)>();
        var table = optional + optionalSize;
        for (var i = 0; i < sectionCount && table + ((i + 1) * 40) <= file.Length; i++)
        {
            var at = table + (i * 40);
            sections.Add((U32(file, at + 12), Math.Max(U32(file, at + 8), U32(file, at + 16)), U32(file, at + 20)));
        }

        var directory = Offset(sections, U32(file, optional + 0x68), file.Length);
        for (var record = 0; directory >= 0 && record < 256; record++)
        {
            var at = directory + (record * 20);
            if (at + 20 > file.Length)
            {
                break;
            }

            var lookup = U32(file, at);
            var nameRva = U32(file, at + 12);
            if (nameRva == 0 && U32(file, at + 16) == 0)
            {
                break;
            }

            var dllName = Text(file, Offset(sections, nameRva, file.Length));
            var list = Offset(sections, lookup, file.Length);
            if (dllName is null || !string.Equals(dllName, dll, StringComparison.OrdinalIgnoreCase) || list < 0)
            {
                continue;
            }

            for (var i = 0; i < MaxExports && list + ((i + 1) * 4) <= file.Length; i++)
            {
                var entry = U32(file, list + (i * 4));
                if (entry == 0)
                {
                    break;
                }

                if ((entry & 0x8000_0000) == 0 && Text(file, Offset(sections, entry + 2, file.Length)) is { } name)
                {
                    names.Add(name);
                }
            }
        }

        return names;
    }

    private static int Offset(List<(uint Rva, uint Size, uint Raw)> sections, uint rva, int length)
    {
        foreach (var (start, size, raw) in sections)
        {
            if (rva >= start && rva < start + size)
            {
                var offset = (long)raw + (rva - start);
                return offset < length ? (int)offset : -1;
            }
        }

        return -1;
    }

    private static string? Text(ReadOnlySpan<byte> file, int offset)
    {
        if (offset < 0)
        {
            return null;
        }

        var end = offset;
        while (end < file.Length && file[end] != 0 && end - offset < 256)
        {
            end++;
        }

        return end < file.Length && file[end] == 0 ? Encoding.ASCII.GetString(file[offset..end]) : null;
    }

    private static uint U32(ReadOnlySpan<byte> file, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(offset, 4));

    private static ushort U16(ReadOnlySpan<byte> file, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(offset, 2));
}
