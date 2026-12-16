using System.Buffers.Binary;
using System.Text;

namespace Relight.TestKit;

/// <summary>
/// Builds small synthetic 32-bit DLL files with a real export table: a stand-in for the game's
/// video library, for Relight's loader, or for another mod's proxy. No real code is inside.
/// </summary>
public static class FakeDll
{
    /// <summary>The Bink functions the stand-in video library exports, and the stand-in loader forwards, under the same numbers.</summary>
    public static readonly IReadOnlyList<string> BinkExports = ["_BinkClose@4", "_BinkCopyToBuffer@28", "_BinkOpen@8", "_BinkWait@4"];

    /// <summary>The game's own video library.</summary>
    public static byte[] Original(int seed = 1) => Build(BinkExports, null, seed);

    /// <summary>Relight's loader: forwards every Bink call and carries the marker export.</summary>
    public static byte[] RelightLoader(int seed = 1) => Build([.. BinkExports, "RelightLoader"], "relight_bink", seed);

    /// <summary>Another mod's proxy: forwards, but has no marker.</summary>
    public static byte[] ForeignProxy() => Build(BinkExports, "binkw32Hooked", 7);

    /// <summary>
    /// Builds a DLL. With forwardTo, every export starting with "_Bink" points at that other DLL. With nameless, one
    /// more export, under the next number and without a name, forwards to that text ("other.Function"); with
    /// namelessAddress instead, that export holds this address (code, or 0 for a gap in the numbers).
    /// </summary>
    public static byte[] Build(IReadOnlyList<string> exports, string? forwardTo, int seed = 1, bool machine64 = false, string? nameless = null, int? namelessAddress = null)
    {
        const int rva = 0x1000;
        const int raw = 0x200;
        var slots = exports.Count + (nameless is null && namelessAddress is null ? 0 : 1);
        var blob = new List<byte>(new byte[40 + (slots * 4) + (exports.Count * 6)]);
        int Append(string text)
        {
            var at = blob.Count;
            blob.AddRange(Encoding.ASCII.GetBytes(text));
            blob.Add(0);
            return rva + at;
        }

        var dllName = Append("fake.dll");
        var names = exports.Select(Append).ToList();
        var targets = exports.Select((e, i) => forwardTo is not null && e.StartsWith("_Bink", StringComparison.Ordinal) ? Append($"{forwardTo}.{e}") : 0x2000 + (i * 16)).ToList();
        if (nameless is not null)
        {
            targets.Add(Append(nameless));
        }
        else if (namelessAddress is { } address)
        {
            targets.Add(address);
        }

        var data = blob.ToArray();
        var span = data.AsSpan();
        var functions = 40;
        var namePointers = functions + (slots * 4);
        var ordinals = namePointers + (exports.Count * 4);
        BinaryPrimitives.WriteInt32LittleEndian(span[12..], dllName);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(span[20..], slots);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], exports.Count);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], rva + functions);
        BinaryPrimitives.WriteInt32LittleEndian(span[32..], rva + namePointers);
        BinaryPrimitives.WriteInt32LittleEndian(span[36..], rva + ordinals);
        for (var i = 0; i < slots; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[(functions + (i * 4))..], targets[i]);
        }

        for (var i = 0; i < exports.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[(namePointers + (i * 4))..], names[i]);
            BinaryPrimitives.WriteUInt16LittleEndian(span[(ordinals + (i * 2))..], (ushort)i);
        }

        var file = new byte[raw + data.Length + 16];
        var f = file.AsSpan();
        file[0] = (byte)'M';
        file[1] = (byte)'Z';
        BinaryPrimitives.WriteInt32LittleEndian(f[0x3C..], 0x80);
        "PE\0\0"u8.CopyTo(f[0x80..]);
        var coff = 0x84;
        BinaryPrimitives.WriteUInt16LittleEndian(f[coff..], machine64 ? (ushort)0x8664 : (ushort)0x014C);
        BinaryPrimitives.WriteUInt16LittleEndian(f[(coff + 2)..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(f[(coff + 16)..], 0xE0);
        BinaryPrimitives.WriteUInt16LittleEndian(f[(coff + 18)..], 0x2102); // executable, 32-bit, DLL
        var optional = coff + 20;
        BinaryPrimitives.WriteUInt16LittleEndian(f[optional..], machine64 ? (ushort)0x020B : (ushort)0x010B);
        BinaryPrimitives.WriteInt32LittleEndian(f[(optional + 0x5C)..], 16);
        BinaryPrimitives.WriteInt32LittleEndian(f[(optional + 0x60)..], rva);
        BinaryPrimitives.WriteInt32LittleEndian(f[(optional + 0x64)..], data.Length);
        var section = optional + 0xE0;
        ".rdata"u8.CopyTo(f[section..]);
        BinaryPrimitives.WriteInt32LittleEndian(f[(section + 8)..], data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(f[(section + 12)..], rva);
        BinaryPrimitives.WriteInt32LittleEndian(f[(section + 16)..], data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(f[(section + 20)..], raw);
        data.CopyTo(f[raw..]);
        BinaryPrimitives.WriteInt32LittleEndian(f[(raw + data.Length)..], seed); // makes each variant's fingerprint its own
        return file;
    }
}
