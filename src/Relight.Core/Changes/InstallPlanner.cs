using System.IO.Abstractions;
using System.Text;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.Core.Changes;

/// <summary>Which parts to switch on.</summary>
/// <param name="GraphicsFix">Synchro's graphics fix.</param>
/// <param name="CrashFixes">The four crash guards.</param>
public sealed record InstallOptions(bool GraphicsFix = true, bool CrashFixes = true);

/// <summary>One line of a plan, as shown to the user.</summary>
/// <param name="Text">What will be done.</param>
/// <param name="AlreadyDone">True when the PC is already in that state.</param>
public sealed record PlanStep(string Text, bool AlreadyDone);

/// <summary>
/// Everything an install would do, worked out before anything is touched. If there are refusals
/// there is no journal and nothing can be applied.
/// </summary>
/// <param name="Journal">The record the engine will write and follow; null when refused.</param>
/// <param name="Steps">The plan in words.</param>
/// <param name="Refusals">Why Relight will not install here.</param>
/// <param name="Notes">Things worth knowing that do not stop the install.</param>
/// <param name="Content">The bytes of the small files generated for this install, by target.</param>
/// <param name="Fresh">True when there is no earlier install to build on (backups will be made).</param>
public sealed record InstallPlan(
    Journal? Journal,
    IReadOnlyList<PlanStep> Steps,
    IReadOnlyList<string> Refusals,
    IReadOnlyList<string> Notes,
    IReadOnlyDictionary<string, byte[]> Content,
    bool Fresh)
{
    /// <summary>True when the game is already exactly as an install would leave it.</summary>
    public bool NothingToDo => Journal is { Phase: JournalPhase.Installed } && !Fresh && Steps.All(s => s.AlreadyDone);
}

/// <summary>Builds the plan for `relight install`. It only reads.</summary>
public sealed class InstallPlanner(IFileSystem files, IRegistryStore registry, IPayloadStore payload, JournalStore journals, StateReader reader, IGameProfileProvider profiles)
{
    private const string GraphicsSection = "Graphics Options";
    private static readonly (string Key, string Value)[] Settings = [("V-Sync", "1"), ("RefreshRate", "60")];

    /// <summary>Works out what installing would do to this game.</summary>
    public InstallPlan Plan(GameState state, InstallOptions options, string toolVersion)
    {
        var refusals = new List<string>();
        var notes = new List<string>();
        if (!state.Location.Found || state.Location.Path is null)
        {
            return Refused([state.Location.Detail + " Install the game from Steam, or point at it with --game-dir."]);
        }

        var game = state.Location.Path;
        if (state.Location.Ambiguous)
        {
            refusals.Add("The game is in more than one Steam library. Say which one with --game-dir <folder>.");
        }

        if (state.Exe is not { Kind: ExeKind.Known, Supported: true })
        {
            refusals.Add($"The exe is not Steam's own ({state.Exe.Label}). Relight only changes a game it can identify. Steam's \"Verify integrity of game files\" restores the original.");
        }

        if (state.GameRunning)
        {
            refusals.Add("The game is running. Close it first.");
        }

        foreach (var conflict in state.Components.Where(c => c.Kind == SignatureKind.Conflict))
        {
            refusals.Add($"Another mod is installed: {conflict.Name}. {conflict.Note}");
        }

        if (!payload.Complete)
        {
            refusals.Add("This build of Relight does not contain the loader (a developer build). Use a release zip.");
        }

        Journal? existing = null;
        try
        {
            existing = journals.Read(game);
        }
        catch (InvalidDataException)
        {
            refusals.Add("Relight's record of an earlier install cannot be read. Run 'relight uninstall' first.");
        }

        if (existing is { Schema: > Journal.CurrentSchema })
        {
            refusals.Add("This game was set up by a newer Relight. Use that version, or uninstall with it first.");
        }

        var original = OriginalBink(state, game, existing, refusals);
        if (refusals.Count > 0 || original is null)
        {
            return Refused(refusals);
        }

        var config = Encoding.ASCII.GetBytes(GameFiles.ConfigText(options.GraphicsFix, options.CrashFixes));
        var licences = Encoding.UTF8.GetBytes(payload.Licences);
        var content = new Dictionary<string, byte[]> { [GameFiles.Config] = config, [GameFiles.Licences] = licences };
        var loader = payload.Items.Single(i => i.Id == "loader");
        var fix = payload.Items.Single(i => i.Id == "k1dc");

        var ops = new List<JournalOp>();
        var text = new List<string>();
        void AddFile(string target, string after, string words)
        {
            var before = existing?.Ops.FirstOrDefault(o => o.Kind == OpKind.File && o.Target == target);
            var current = reader.Fingerprint(reader.InGame(game, target));
            if (before is null && current is not null && current != after)
            {
                refusals.Add($"{target} already exists in the game folder and is not Relight's. Move it away first.");
            }

            // A file an earlier install wrote differently is still ours: remember that fingerprint.
            var prior = before is null ? null : before.After != after ? before.After : before.Prior;
            ops.Add(new JournalOp(OpKind.File, target, before?.Before, after, Prior: prior));
            text.Add(words);
        }

        AddFile(GameFiles.Fix, fix.Sha256, $"Add {GameFiles.Fix.Replace('/', '\\')}  ({fix.Name} {fix.Version}, unmodified)");
        AddFile(GameFiles.Config, GameFiles.Fingerprint(config), $"Add {GameFiles.Config.Replace('/', '\\')}  (graphics fix {OnOff(options.GraphicsFix)}, crash fixes {OnOff(options.CrashFixes)})");
        AddFile(GameFiles.Licences, GameFiles.Fingerprint(licences), $"Add {GameFiles.Licences.Replace('/', '\\')}");
        AddFile(GameFiles.Original, original, $"Keep the game's own video library as {GameFiles.Original}");
        AddSettings(state, game, existing, ops, text, notes);
        AddCompatibilityFlag(state, game, existing, ops, text, notes);
        var earlierProxy = existing?.Ops.FirstOrDefault(o => o.Kind == OpKind.File && o.Target == GameFiles.Proxy);
        ops.Add(new JournalOp(OpKind.File, GameFiles.Proxy, original, loader.Sha256, Prior: earlierProxy is null ? null : earlierProxy.After != loader.Sha256 ? earlierProxy.After : earlierProxy.Prior));
        text.Add($"Replace {GameFiles.Proxy} with Relight's loader (last, in one step)");
        if (refusals.Count > 0)
        {
            return Refused(refusals);
        }

        var preexisting = existing?.Preexisting ?? [.. GameFiles.RuntimeFiles.Concat(["logs"]).Where(f => Exists(reader.InGame(game, f)))];
        var journal = new Journal(Journal.CurrentSchema, toolVersion, game, state.Exe.Sha256!, existing?.Phase ?? JournalPhase.Installing, original, existing?.SavesBackup, preexisting, ops);
        var steps = new List<PlanStep>();
        if (existing is null)
        {
            steps.Add(new PlanStep($"Back up {GameFiles.Proxy}, {profiles.Profile.IniName} and your saves to Relight's data folder", false));
        }

        steps.AddRange(ops.Select((op, i) => new PlanStep(text[i], reader.StateOf(journal, op) == OpState.After || text[i].StartsWith("Keep the record", StringComparison.Ordinal))));
        return new InstallPlan(journal, steps, [], notes, content, existing is null);
    }

    private static string OnOff(bool on) => on ? "on" : "off";

    private static InstallPlan Refused(IReadOnlyList<string> refusals) => new(null, [], refusals, [], new Dictionary<string, byte[]>(), false);

    private bool Exists(string path) => files.File.Exists(path) || files.Directory.Exists(path);

    /// <summary>Finds the fingerprint of the game's own video library, or adds the reason it cannot be trusted.</summary>
    private string? OriginalBink(GameState state, string game, Journal? existing, List<string> refusals)
    {
        var kept = reader.Fingerprint(reader.InGame(game, GameFiles.Original));
        switch (state.Bink.Kind)
        {
            case BinkKind.Original:
                if (existing is not null && existing.OriginalBinkSha256 != state.Bink.Sha256)
                {
                    refusals.Add($"{GameFiles.Proxy} is not the file recorded at install time (the game may have been updated). Run 'relight uninstall', then install again.");
                    return null;
                }

                if (payload.Complete)
                {
                    var forwards = PeImage.Read(payload.Read("loader")).Exports;
                    var unknown = state.Bink.Exports.Where(e => !forwards.Contains(e)).ToList();
                    if (unknown.Count > 0)
                    {
                        refusals.Add($"The game's {GameFiles.Proxy} has functions Relight's loader does not pass on ({string.Join(", ", unknown.Take(3))}). Relight will not replace a library it does not fully cover.");
                        return null;
                    }
                }

                return state.Bink.Sha256;
            case BinkKind.RelightProxy or BinkKind.Missing when existing is not null && kept == existing.OriginalBinkSha256:
                return existing.OriginalBinkSha256;
            case BinkKind.RelightProxy:
                refusals.Add("Relight's loader is in the game folder but its record or the kept original is missing. Run 'relight uninstall' first.");
                return null;
            case BinkKind.Missing:
                refusals.Add($"{GameFiles.Proxy} is missing from the game folder. Steam's \"Verify integrity of game files\" restores it.");
                return null;
            case BinkKind.ForeignProxy:
                refusals.Add($"{GameFiles.Proxy} has been replaced by another mod's loader. Remove that mod first (or use Steam's \"Verify integrity of game files\").");
                return null;
            default:
                refusals.Add($"{GameFiles.Proxy} is not a 32-bit Windows library. Steam's \"Verify integrity of game files\" restores it.");
                return null;
        }
    }

    private void AddSettings(GameState state, string game, Journal? existing, List<JournalOp> ops, List<string> text, List<string> notes)
    {
        var name = profiles.Profile.IniName;
        var path = reader.InGame(game, name);
        var blocked = !state.IniExists ? $"{name} does not exist yet, so V-Sync and the refresh rate are left alone. Start the game once, then run install again."
            : files.File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly) ? $"{name} is read-only, so V-Sync and the refresh rate are left alone."
            : null;
        if (blocked is not null)
        {
            notes.Add(blocked);

            // What an earlier install changed stays on record, so uninstall can still put it back.
            foreach (var earlier in existing?.Ops.Where(o => o.Kind == OpKind.IniKey) ?? [])
            {
                ops.Add(earlier);
                text.Add($"Keep the record of {earlier.Key} in {name}");
            }

            return;
        }

        var ini = IniEditor.Parse(files.File.ReadAllBytes(path));
        foreach (var (key, value) in Settings)
        {
            var earlier = existing?.Ops.FirstOrDefault(o => o.Kind == OpKind.IniKey && o.Key == key);
            var before = earlier is not null ? earlier.Before : ini.Get(GraphicsSection, key);
            ops.Add(new JournalOp(OpKind.IniKey, name, before, value, GraphicsSection, key));
            var now = ini.Get(GraphicsSection, key);
            text.Add(now == value ? $"Set {key}={value} in {name}" : $"Set {key}={value} in {name}  (now {now ?? "not set"})");
        }
    }

    private void AddCompatibilityFlag(GameState state, string game, Journal? existing, List<JournalOp> ops, List<string> text, List<string> notes)
    {
        if (registry.IsSimulated)
        {
            notes.Add("Not on Windows: the high-DPI compatibility flag is skipped.");
            return;
        }

        var name = reader.InGame(game, profiles.Profile.ExeName);
        var earlier = existing?.Ops.FirstOrDefault(o => o.Kind == OpKind.RegistryToken);
        var current = state.CompatibilityFlags;
        var before = earlier is not null ? earlier.Before : current;
        var after = StateReader.HasToken(current, GameFiles.DpiToken) ? current! : string.IsNullOrWhiteSpace(current) ? "~ " + GameFiles.DpiToken : current.TrimEnd() + " " + GameFiles.DpiToken;
        ops.Add(new JournalOp(OpKind.RegistryToken, name, before, after, null, GameFiles.DpiToken));
        text.Add($"Add the per-user compatibility flag {GameFiles.DpiToken} for {profiles.Profile.ExeName}");
    }
}
