using System.Text.Json;
using System.Text.Json.Serialization;
using Relight.Core.Doctor;
using Relight.Core.Games;

namespace Relight.Cli.Output;

/// <summary>The envelope every --json result is wrapped in, so scripts can check what they got.</summary>
internal sealed record JsonEnvelope<T>(int SchemaVersion, string RelightVersion, string Command, T Result);

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(JsonEnvelope<GameState>))]
[JsonSerializable(typeof(JsonEnvelope<DoctorReport>))]
[JsonSerializable(typeof(JsonEnvelope<ChangeReport>))]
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
}
