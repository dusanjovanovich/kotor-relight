using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.TestKit;

/// <summary>An in-memory per-user registry.</summary>
public sealed class FakeRegistry : IRegistryStore
{
    private readonly Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

    public bool IsSimulated { get; set; }

    public string? ReadString(string keyPath, string valueName) =>
        values.TryGetValue(keyPath + "|" + valueName, out var value) ? value : null;

    public void Set(string keyPath, string valueName, string value) => values[keyPath + "|" + valueName] = value;
}

/// <summary>A process list that says what the test tells it to.</summary>
public sealed class FakeProcesses : IProcessInspector
{
    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsRunning(string processName) => Running.Contains(processName);
}

/// <summary>An environment with only the variables the test sets.</summary>
public sealed class FakeEnvironment(string dataFolder) : IEnvironment
{
    public Dictionary<string, string> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsWindows { get; set; } = true;

    public string DataFolder { get; } = dataFolder;

    public string? GetVariable(string name) => Variables.TryGetValue(name, out var value) ? value : null;
}

/// <summary>A profile that can be given the fingerprints of synthetic exes.</summary>
public sealed class FakeProfiles(GameProfile profile) : IGameProfileProvider
{
    public GameProfile Profile { get; } = profile;
}
