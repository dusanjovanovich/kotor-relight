using System.IO.Abstractions;
using System.Security.Cryptography;
using Relight.Core.Changes;
using Relight.Core.Ports;

namespace Relight.Core.Games;

/// <summary>
/// Reads the state of the game install. It only reads: no file, setting or registry value is changed.
/// </summary>
public sealed class GameInspector(
    IFileSystem files,
    IRegistryStore registry,
    IProcessInspector processes,
    IGameProfileProvider profiles,
    GameLocator locator,
    StateReader relight,
    IDisplayModes display,
    IProcessToken token)
{
    private const string LayersKey = GameFiles.LayersKey;

    /// <summary>Takes the snapshot.</summary>
    public GameState Inspect(string? gameDirOption)
    {
        var profile = profiles.Profile;
        var location = locator.Locate(gameDirOption);
        if (!location.Found || location.Path is null)
        {
            return new GameState(
                profile.Name,
                location,
                new ExeInfo(ExeKind.Missing, 0, null, null, "Not found", false),
                false,
                [],
                false,
                [],
                null,
                false,
                registry.IsSimulated,
                new BinkInfo(BinkKind.Missing, null, 0, []),
                new RelightInfo(RelightStatus.NotInstalled, "Not installed.", [], new LoaderRun(false, false, false, null, false, []), null),
                new DisplayInfo(display.Current, display.Modes))
            { Elevated = token.Elevation == TokenElevation.Full }; // not Default: UAC off has no other profile (M5e audit M5)
        }

        var folder = location.Path;
        var exePath = files.Path.Combine(folder, profile.ExeName);
        var components = DetectComponents(folder, profile);
        var iniPath = files.Path.Combine(folder, profile.IniName);
        var iniExists = files.File.Exists(iniPath);
        // The one reader of the settings file, the same that writes it (H-C15). A file it would not edit (UTF-16)
        // shows no values.
        var iniBytes = iniExists ? files.File.ReadAllBytes(iniPath) : null;
        var ini = iniBytes is not null && IniEditor.IsPlainText(iniBytes) ? IniEditor.Parse(iniBytes) : null;
        var bink = relight.ReadBink(folder);
        var info = relight.Read(folder, bink);
        var flags = registry.ReadValue(LayersKey, exePath);

        return new GameState(
            profile.Name,
            location,
            ReadExe(exePath, profile),
            info.Status == RelightStatus.Installed,
            [.. components.Where(c => c.Kind != SignatureKind.Relight)],
            iniExists,
            [.. profile.IniKeys.Select(k => new IniSetting(k.Section, k.Key, ini?.Get(k.Section, k.Key)))],
            flags.Text,
            processes.IsRunning(profile.ProcessName),
            registry.IsSimulated,
            bink,
            info,
            new DisplayInfo(display.Current, display.Modes))
        {
            Elevated = token.Elevation == TokenElevation.Full, // not Default: UAC off has no other profile (M5e audit M5)
            CompatibilityFlagsOfOtherKind = flags.IsOtherKind,
        };
    }

    /// <summary>Reads the game's exe in a folder and its fingerprint afresh: `run` looks again just before it starts the game.</summary>
    public ExeInfo ReadExe(string gameFolder) => ReadExe(files.Path.Combine(gameFolder, profiles.Profile.ExeName), profiles.Profile);

    private ExeInfo ReadExe(string exePath, GameProfile profile)
    {
        if (!files.File.Exists(exePath))
        {
            return new ExeInfo(ExeKind.Missing, 0, null, null, "Not found", false);
        }

        var bytes = files.File.ReadAllBytes(exePath);
        long size = bytes.Length;
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var imports = PeImage.Imports(bytes, "kernel32.dll");
        List<string> startCalls = [.. GameFiles.StartCalls.Where(imports.Contains)];

        var build = profile.Builds.FirstOrDefault(b =>
            b.Size == size && string.Equals(b.Sha256, hash, StringComparison.OrdinalIgnoreCase));
        return build is null
            ? new ExeInfo(ExeKind.Unknown, size, hash, null, "Unknown or modified exe", false, startCalls)
            : new ExeInfo(ExeKind.Known, size, hash, build.Id, build.Label, build.Supported, startCalls);
    }

    private List<DetectedComponent> DetectComponents(string folder, GameProfile profile) =>
        [.. profile.Signatures
            .Where(s => s.Files.All(f => files.File.Exists(files.Path.Combine(folder, f.Replace('/', files.Path.DirectorySeparatorChar)))))
            .Select(s => new DetectedComponent(s.Id, s.Name, s.Kind, s.Note))];
}
