using Relight.Core.Ports;

namespace Relight.Core.Games;

/// <summary>Loads the built-in profile. There is deliberately no way to change it at run time.</summary>
public sealed class EmbeddedGameProfileProvider : IGameProfileProvider
{
    private readonly Lazy<GameProfile> profile = new(Load);

    /// <inheritdoc />
    public GameProfile Profile => profile.Value;

    private static GameProfile Load()
    {
        var assembly = typeof(EmbeddedGameProfileProvider).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("kotor1-steam.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return GameProfile.Parse(reader.ReadToEnd());
    }
}
