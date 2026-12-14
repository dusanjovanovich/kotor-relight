using System.Text.Json;
using System.Text.Json.Serialization;
using Relight.Core.Doctor;
using Relight.Core.Games;

namespace Relight.Cli.Output;

/// <summary>The envelope every --json result is wrapped in, so scripts can check what they got.</summary>
internal sealed record JsonEnvelope<T>(int SchemaVersion, string RelightVersion, string Command, T Result);

/// <summary>What went wrong, for scripts: printed instead of a result when a command could not finish.</summary>
/// <param name="Kind">"blocked": something on the PC stopped it; "internal": a fault in Relight.</param>
/// <param name="ExitCode">The process exit code that goes with it.</param>
/// <param name="Message">One sentence.</param>
/// <param name="Advice">What to do next.</param>
internal sealed record ErrorInfo(string Kind, int ExitCode, string Message, string Advice);

/// <summary>The envelope of an error: the same first fields as a result, with "error" in place of "result".</summary>
internal sealed record JsonError(int SchemaVersion, string RelightVersion, ErrorInfo Error);

/// <summary>What `relight about --json` prints.</summary>
internal sealed record AboutInfo(string Version, bool DeveloperBuild, IReadOnlyList<Relight.Core.Ports.PayloadItem> Bundled, IReadOnlyList<Relight.Core.About.Credit> Credits)
{
    /// <summary>The source commit this exe was built from (its first twelve characters); empty when unknown.</summary>
    public string Commit { get; init; } = string.Empty;
}

/// <summary>What `relight run --json` prints.</summary>
/// <param name="Outcome">refused, not-started, start-failed, started, not-seen, stopped-waiting, ended-early or closed.</param>
/// <param name="Summary">One line for people.</param>
/// <param name="Resolution">With --resolution: what came of switching the size first (as install reports it); null without.</param>
/// <param name="Verify">After the game was closed: what verify found; null otherwise.</param>
internal sealed record RunReport(string Outcome, string Summary, ChangeReport? Resolution, DoctorReport? Verify)
{
    /// <summary>How long the game's process lived, in seconds (one decimal); null when Windows did not let Relight hold it.</summary>
    public double? Seconds { get; init; }

    /// <summary>Its exit code as Windows gave it ("0", "3", "0xC0000005"); null when unknown.</summary>
    public string? ExitCode { get; init; }

    /// <summary>For a start that ended early: Windows' crash record of it, in words; null when there is none.</summary>
    public string? Crash { get; init; }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(JsonEnvelope<GameState>))]
[JsonSerializable(typeof(JsonEnvelope<DoctorReport>))]
[JsonSerializable(typeof(JsonEnvelope<ChangeReport>))]
[JsonSerializable(typeof(JsonEnvelope<AboutInfo>))]
[JsonSerializable(typeof(JsonEnvelope<RunReport>))]
[JsonSerializable(typeof(JsonError))]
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

    public static void Write(TextWriter writer, string version, string command, RunReport run) =>
        writer.WriteLine(JsonSerializer.Serialize(new JsonEnvelope<RunReport>(SchemaVersion, version, command, run), OutputJsonContext.Default.JsonEnvelopeRunReport));

    public static void WriteError(TextWriter writer, string version, ErrorInfo error) =>
        writer.WriteLine(JsonSerializer.Serialize(new JsonError(SchemaVersion, version, error), OutputJsonContext.Default.JsonError));
}
