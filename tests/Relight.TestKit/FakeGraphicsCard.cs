using System.Globalization;
using Relight.Core.Games;

namespace Relight.TestKit;

/// <summary>
/// A graphics adapter of a pretend PC, as Windows lists it in the machine-wide registry: its name (DriverDesc), who
/// made its driver (ProviderName) and the 32-bit OpenGL driver the game would load (OpenGLDriverNameWoW).
/// </summary>
public sealed record FakeGraphicsCard(string Name, string Provider, string OpenGlDriver)
{
    /// <summary>Intel graphics built into an older processor: Intel, but not Arc (the Xe driver, not Xe2).</summary>
    public static FakeGraphicsCard IntelUhd { get; } = new("Intel(R) UHD Graphics 770", "Intel Corporation", @"C:\Windows\System32\DriverStore\FileRepository\iigd_dch.inf_amd64_1\ig9icd32.dll");

    /// <summary>The Intel Arc graphics of the one real PC Relight has run on (the Xe2 driver).</summary>
    public static FakeGraphicsCard IntelArc { get; } = new("Intel(R) Arc(TM) 140V GPU (16GB)", "Intel Corporation", @"C:\Windows\System32\DriverStore\FileRepository\iigd_dch.inf_amd64_2\igxe2lpgicd32.dll");

    /// <summary>A separate AMD card.</summary>
    public static FakeGraphicsCard AmdRadeon { get; } = new("AMD Radeon RX 7800 XT", "Advanced Micro Devices, Inc.", @"C:\Windows\System32\DriverStore\FileRepository\u0398861.inf_amd64_3\B398790\atiglpxx.dll");

    /// <summary>
    /// The machine-wide registry values for a PC with these adapters, as "key|value name" to text: each adapter's
    /// settings key, and the list of the video devices Windows started this boot that points at them
    /// (<see cref="GraphicsAdapters.DeviceMapKey"/>), which is what the tool reads first.
    /// </summary>
    public static Dictionary<string, string> MachineRegistry(params FakeGraphicsCard[] cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < cards.Length; i++)
        {
            var key = string.Create(CultureInfo.InvariantCulture, $@"SYSTEM\CurrentControlSet\Control\Video\{{0000000{i}-E2E0-4000-8000-000000000000}}\0000");
            values[GraphicsAdapters.DeviceMapKey + @"|\Device\Video" + i.ToString(CultureInfo.InvariantCulture)] = @"\Registry\Machine\" + key;
            values[key + "|DriverDesc"] = cards[i].Name;
            values[key + "|ProviderName"] = cards[i].Provider;
            values[key + "|OpenGLDriverNameWoW"] = cards[i].OpenGlDriver;
        }

        return values;
    }
}
