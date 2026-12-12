using System.Runtime.InteropServices;
using Relight.Core.Ports;

namespace Relight.Infrastructure.Windows;

/// <summary>
/// The main screen's modes, asked of Windows with EnumDisplaySettings. That call reports the real
/// modes of the display whatever scaling Windows applies to this program.
/// </summary>
public sealed partial class WindowsDisplayModes : IDisplayModes
{
    private const int CurrentSettings = -1;
    private const int MostModes = 4096;
    private readonly Lazy<IReadOnlyList<DisplayMode>> modes = new(ReadAll);

    /// <inheritdoc />
    public DisplayMode? Current => Read(CurrentSettings);

    /// <inheritdoc />
    public IReadOnlyList<DisplayMode> Modes => modes.Value;

    private static List<DisplayMode> ReadAll()
    {
        var all = new List<DisplayMode>();
        for (var i = 0; i < MostModes; i++)
        {
            if (Read(i) is not { } mode)
            {
                break;
            }

            if (!all.Contains(mode))
            {
                all.Add(mode);
            }
        }

        return all;
    }

    private static DisplayMode? Read(int index)
    {
        var mode = default(DevMode);
        mode.Size = (ushort)Marshal.SizeOf<DevMode>();
        return EnumDisplaySettingsW(null, index, ref mode)
            ? new DisplayMode((int)mode.PelsWidth, (int)mode.PelsHeight, (int)mode.BitsPerPel, (int)mode.DisplayFrequency)
            : null;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplaySettingsW(string? deviceName, int modeNumber, ref DevMode mode);

    /// <summary>Windows' DEVMODEW, display part. 220 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct DevMode
    {
        public fixed char DeviceName[32];
        public ushort SpecVersion;
        public ushort DriverVersion;
        public ushort Size;
        public ushort DriverExtra;
        public uint Fields;
        public int PositionX;
        public int PositionY;
        public uint DisplayOrientation;
        public uint DisplayFixedOutput;
        public short Color;
        public short Duplex;
        public short YResolution;
        public short TTOption;
        public short Collate;
        public fixed char FormName[32];
        public ushort LogPixels;
        public uint BitsPerPel;
        public uint PelsWidth;
        public uint PelsHeight;
        public uint DisplayFlags;
        public uint DisplayFrequency;
        public uint IcmMethod;
        public uint IcmIntent;
        public uint MediaType;
        public uint DitherType;
        public uint Reserved1;
        public uint Reserved2;
        public uint PanningWidth;
        public uint PanningHeight;
    }
}
