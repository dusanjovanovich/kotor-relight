using System.Text.Json;
using System.Text.Json.Serialization;

namespace Relight.Core.Games;

/// <summary>
/// Everything Relight knows about one game, as data: its files, its known exe builds, the settings it
/// reads and the other mods it must recognise. A new build or mod signature is a data change.
/// </summary>
public sealed record GameProfile(
    string Id,
    string Name,
    int SteamAppId,
    string ExeName,
    string ProcessName,
    string IniName,
    IReadOnlyList<ExeBuild> Builds,
    IReadOnlyList<ModSignature> Signatures,
    IReadOnlyList<IniKey> IniKeys)
{
    /// <summary>Reads a profile from JSON text.</summary>
    public static GameProfile Parse(string json)
    {
        var profile = JsonSerializer.Deserialize(json, ProfileJsonContext.Default.GameProfile)
            ?? throw new InvalidDataException("The game profile is empty.");
        return profile;
    }
}

/// <summary>One known build of the game's exe, recognised by its SHA-256 fingerprint.</summary>
public sealed record ExeBuild(string Id, string Label, string Sha256, long Size, bool Supported);

/// <summary>How another mod (or Relight itself) is recognised: all of these files exist in the game folder.</summary>
public sealed record ModSignature(string Id, string Name, SignatureKind Kind, IReadOnlyList<string> Files, string Note);

/// <summary>What finding a signature means.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignatureKind>))]
public enum SignatureKind
{
    /// <summary>Harmless to Relight; shown for information.</summary>
    Info,

    /// <summary>Loads other code into the game; worth knowing about.</summary>
    Loader,

    /// <summary>Changes the same things Relight does; Relight will refuse to install next to it.</summary>
    Conflict,

    /// <summary>Relight's own files.</summary>
    Relight,
}

/// <summary>A setting in the game's ini file that Relight reads.</summary>
public sealed record IniKey(string Section, string Key);

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(GameProfile))]
internal sealed partial class ProfileJsonContext : JsonSerializerContext;
