using Relight.Core.Ports;

namespace Relight.Core.Games;

/// <summary>One graphics adapter as Windows lists it under the display class key.</summary>
/// <param name="Name">What Windows calls it (DriverDesc), e.g. "Intel(R) Arc(TM) 140V GPU (16GB)".</param>
/// <param name="Provider">Who made the driver (ProviderName), e.g. "Intel Corporation"; null if not given.</param>
/// <param name="OpenGlDriver">The 32-bit OpenGL driver the game loads (OpenGLDriverNameWoW); null if not given.</param>
public sealed record GraphicsAdapter(string Name, string? Provider, string? OpenGlDriver)
{
    /// <summary>
    /// Intel Arc graphics, or another adapter on Intel's Xe2 OpenGL driver. With its 32-bit OpenGL driver the graphics
    /// fix's shader programs crash the game about four seconds after start (M5f: full crash dumps of the owner's
    /// Arc 140V, driver 32.0.101.8991: inside glProgramStringARB, at a different program each start). No other
    /// GPU is affected; the full graphics fix stays the default everywhere else.
    /// </summary>
    public bool IsIntelArc =>
        (Contains(Provider, "Intel") || Contains(Name, "Intel"))
        && (Contains(Name, "Arc") || Contains(OpenGlDriver, "igxe2"));

    /// <summary>An AMD or NVIDIA adapter: a separate graphics card the game usually runs on when it is there.</summary>
    public bool IsAmdOrNvidia =>
        Contains(Provider, "Advanced Micro Devices") || Contains(Provider, "AMD") || Contains(Provider, "NVIDIA")
        || Contains(Name, "Radeon") || Contains(Name, "NVIDIA") || Contains(Name, "GeForce");

    private static bool Contains(string? text, string word) => text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;
}

/// <summary>
/// The graphics adapters of this PC, read from the machine-wide registry (read only). First the adapters Windows
/// started this boot (HARDWARE\DEVICEMAP\VIDEO points at each one's settings key): the display class key also keeps
/// the entries of cards that were removed, and a stale GeForce entry must not keep the graphics fix on for a new
/// Intel Arc (M5f review). Only when that list cannot be read, the display class key: Windows numbers the adapters
/// 0000, 0001, ... there; a removed adapter can leave a gap, so a few numbers past the last one are still tried.
/// </summary>
public static class GraphicsAdapters
{
    /// <summary>The display adapter class key (GUID_DEVCLASS_DISPLAY).</summary>
    public const string ClassKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    /// <summary>The list of the video devices Windows started this boot.</summary>
    public const string DeviceMapKey = @"HARDWARE\DEVICEMAP\VIDEO";

    private const int Slots = 16;

    private const string MachinePrefix = @"\Registry\Machine\";

    /// <summary>Every adapter with a name, each once; empty when nothing can be read (not on Windows, not allowed).</summary>
    public static IReadOnlyList<GraphicsAdapter> Read(IRegistryStore registry)
    {
        var active = new List<GraphicsAdapter>();
        for (var i = 0; i < Slots; i++)
        {
            // "\Registry\Machine\System\CurrentControlSet\Control\Video\{guid}\0000"; one adapter can have several.
            var target = registry.ReadMachineString(DeviceMapKey, @"\Device\Video" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (target is not null && target.StartsWith(MachinePrefix, StringComparison.OrdinalIgnoreCase))
            {
                Add(active, registry, target[MachinePrefix.Length..]);
            }
        }

        if (active.Count > 0)
        {
            return active;
        }

        var listed = new List<GraphicsAdapter>();
        for (var i = 0; i < Slots; i++)
        {
            Add(listed, registry, ClassKey + @"\" + i.ToString("D4", System.Globalization.CultureInfo.InvariantCulture));
        }

        return listed;
    }

    private static void Add(List<GraphicsAdapter> found, IRegistryStore registry, string key)
    {
        if (registry.ReadMachineString(key, "DriverDesc") is { Length: > 0 } name
            && !found.Exists(a => a.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            found.Add(new GraphicsAdapter(name.Trim(), registry.ReadMachineString(key, "ProviderName"), registry.ReadMachineString(key, "OpenGLDriverNameWoW")));
        }
    }

    /// <summary>The first Intel Arc adapter (<see cref="GraphicsAdapter.IsIntelArc"/>), or null.</summary>
    public static GraphicsAdapter? IntelArc(IRegistryStore registry) => Read(registry).FirstOrDefault(a => a.IsIntelArc);

    /// <summary>
    /// The Intel Arc adapter, and the AMD or NVIDIA card beside it if there is one (a PC whose Intel processor has Arc
    /// graphics built in, with a separate Radeon or GeForce the screen is on): what install's notes and doctor speak of.
    /// Since 1.0.0-rc.9 it no longer switches the graphics fix off ('--graphics-fix auto' is on everywhere).
    /// </summary>
    public static (GraphicsAdapter? Arc, GraphicsAdapter? Other) ArcAndOther(IRegistryStore registry)
    {
        var all = Read(registry);
        return (all.FirstOrDefault(a => a.IsIntelArc), all.FirstOrDefault(a => a.IsAmdOrNvidia));
    }
}
