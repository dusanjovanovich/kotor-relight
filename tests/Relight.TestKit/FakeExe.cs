using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Relight.TestKit;

/// <summary>Which exe to imitate.</summary>
public enum FakeExeLayout
{
    /// <summary>Steam's wrapped exe: five sections ending in .bind, code unreadable on disk.</summary>
    Steam,

    /// <summary>The unwrapped 1.03 layout (GOG / CD): four sections, code readable.</summary>
    Clean,
}

/// <summary>
/// Builds a synthetic stand-in for swkotor.exe. It has the right size, a valid PE header with the
/// documented layout, and the documented original bytes at the places patches look at. It contains
/// no byte of the real game, so it can live in tests; its fingerprint is added to a test profile.
/// </summary>
public static class FakeExe
{
    public const int SteamSize = 4_395_008;
    public const int CleanSize = 4_042_752;

    /// <summary>File offset of the PE header, chosen so the characteristics word sits at 0x926 as in the real file.</summary>
    public const int PeOffset = 0x910;

    /// <summary>File offset of the resolution check in the clean layout (virtual address 0x005F0C64).</summary>
    public const int ValidatorOffset = 0x1F0C64;

    /// <summary>File offset of the HUD-file selector in the clean layout.</summary>
    public const int HudSelectorOffset = 0x28C4E2;

    private static readonly byte[] Validator = [0x3D, 0x20, 0x03, 0x00, 0x00, 0x75, 0x12, 0x81, 0x7C, 0x24, 0x08, 0x58, 0x02, 0x00, 0x00];

    private static readonly byte[] HudSelector =
    [
        0x3D, 0x00, 0x04, 0x00, 0x00, 0xB3, 0x29, 0x88, 0x9C, 0x24, 0xD4, 0x01, 0x00, 0x00, 0x74, 0x71,
        0x3D, 0x00, 0x05, 0x00, 0x00, 0x74, 0x30, 0x3D, 0x40, 0x06, 0x00, 0x00,
    ];

    /// <summary>Builds the bytes. The same layout and seed always give the same bytes.</summary>
    public static byte[] Build(FakeExeLayout layout, int seed = 1)
    {
        var steam = layout == FakeExeLayout.Steam;
        var bytes = new byte[steam ? SteamSize : CleanSize];
        string[] sections = steam ? [".text", ".rdata", ".data", ".rsrc", ".bind"] : [".text", ".rdata", ".data", ".rsrc"];

        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x3C), PeOffset);
        "PE\0\0"u8.CopyTo(bytes.AsSpan(PeOffset));
        var coff = PeOffset + 4;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(coff), 0x014C); // 32-bit x86
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(coff + 2), (ushort)sections.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(coff + 16), 0xE0); // optional header size
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(coff + 18), 0x010F); // not large-address-aware
        var optional = coff + 20;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(optional), 0x010B); // PE32
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(optional + 28), 0x0040_0000); // image base
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(optional + 56), steam ? 0x004C_3000u : 0x0046_D000u); // size of image
        var table = optional + 0xE0;
        for (var i = 0; i < sections.Length; i++)
        {
            Encoding.ASCII.GetBytes(sections[i]).CopyTo(bytes.AsSpan(table + (i * 40)));
        }

        if (steam)
        {
            // The import table stays readable on disk. A small one: three of the Windows calls
            // the loader's start gate watches, in a ".rdata" that maps one-to-one onto the file.
            const int rdata = 0x34_0000;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(optional + 0x5C), 16);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(optional + 0x68), rdata);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(optional + 0x6C), 40);
            var header = table + 40;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(header + 8), 0x1000);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(header + 12), rdata);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(header + 16), 0x1000);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(header + 20), rdata);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(rdata), rdata + 0x100);       // names list
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(rdata + 12), rdata + 0x200);  // dll name
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(rdata + 16), rdata + 0x300);  // pointer list
            "KERNEL32.dll"u8.CopyTo(bytes.AsSpan(rdata + 0x200));
            string[] imports = ["GetVersionExA", "GetStartupInfoA", "GetCommandLineA", "HeapCreate"];
            for (var i = 0; i < imports.Length; i++)
            {
                var entry = rdata + 0x400 + (i * 0x20);
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(rdata + 0x100 + (i * 4)), entry);
                Encoding.ASCII.GetBytes(imports[i]).CopyTo(bytes.AsSpan(entry + 2));
            }

            // On disk Steam's code is encrypted: fill the code area with reproducible noise.
            var state = (uint)seed | 0x9E37_0000u;
            for (var i = 0x1000; i < 0x1000 + 0x33_0000; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                bytes[i] = (byte)state;
            }
        }
        else
        {
            Validator.CopyTo(bytes.AsSpan(ValidatorOffset));
            HudSelector.CopyTo(bytes.AsSpan(HudSelectorOffset));
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x2000), seed);
        }

        return bytes;
    }

    /// <summary>The SHA-256 fingerprint as upper-case hex.</summary>
    public static string Fingerprint(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
