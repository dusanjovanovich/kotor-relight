using System.Text.Json;
using System.Text.Json.Serialization;
using Relight.Core.Doctor;
using Relight.Core.Games;

namespace Relight.Cli.Output;

/// <summary>The envelope every --json result is wrapped in, so scripts can check what they got.</summary>
internal sealed record JsonEnvelope<T>(int SchemaVersion, string RelightVersion, string Command, T Result);

/// <summary>What `relight about --json` prints.</summary>
internal sealed record AboutInfo(string Version, bool DeveloperBuild, IReadOnlyList<Relight.Core.Ports.PayloadItem> Bundled, IReadOnlyList<Relight.Core.About.Credit> Credits);

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(JsonEnvelope<GameState>))]
[JsonSerializable(typeof(JsonEnvelope<DoctorReport>))]
[JsonSerializable(typeof(JsonEnvelope<ChangeReport>))]
[JsonSerializable(typeof(JsonEnvelope<AboutInfo>))]
internal sealed partial class OutputJsonContext : JsonSerializerContext;

/// <summary>Writes results as JSON on stdout.</summary>
internal static class JsonOutput
{
    public const int SchemaVersion = 1;

    public static void Write(TextWriter writer, string version, string command, GameState state) =>
        writer.WriteLine(JsonSerializer.Serialize(new JsonEnvelope<GameState>(SchemaVersion, version, command, state), OutputJsonContext.Default.JsonEnvelopeGameState));

    public static void Write(TextWriter writer, string version, string command, DoctorReport report) =>
        writer.WriteLine(JsonSerializer.Serialize(new JsonEnvelope<DoctorReport>(SchemaVersion, version, command, report), OutputJsonContext.Default.JsonEnvelopeDoctorReport));

    public static void Write(TextWriter writer, string version, string command, ChangeReport report) =>
        writer.WriteLine(JsonSerializer.Serialize(new JsonEnvelope<ChangeReport>(SchemaVersion, version, command, report), OutputJsonContext.Default.JsonEnvelopeChangeReport));

    public static void Write(TextWriter writer, string version, string command, AboutInfo about) =>
        writer.WriteLine(JsonSerializer.Serialize(new JsonEnvelope<AboutInfo>(SchemaVersion, version, command, about), OutputJsonContext.Default.JsonEnvelopeAboutInfo));
}
