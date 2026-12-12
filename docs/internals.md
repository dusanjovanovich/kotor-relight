# Internals

The detail behind [ARCHITECTURE.md](../ARCHITECTURE.md), one section per area. Keep each section
true to the code; when they disagree, the code is right and this page is the bug.

## Solution layout

| Project | Holds | May reference |
|---|---|---|
| `src/Relight.Core` | Game profile, readers, locator, inspector, doctor checks, ports | packages only |
| `src/Relight.Infrastructure` | Environment, log file, simulations for non-Windows | Core |
| `src/Relight.Infrastructure.Windows` | Registry and process adapters | Core |
| `src/Relight.Cli` | Composition root, commands, drawing, JSON | all of the above |
| `tests/Relight.TestKit` | `FakeGame`, `FakeExe`, fake ports | Core |
| `tests/Relight.Core.Tests`, `Relight.Cli.Tests` | In-process tests | what they test + TestKit |
| `tests/Relight.E2E` | Runs the built program as a process | TestKit |
| `tests/Relight.Screens` | Draws the real UI against a fake PC for screenshots | Cli, TestKit |
| `native/` | 32-bit C code; in M1 a toolchain proof | - |

Shared build settings are in `Directory.Build.props`: nullable, warnings as errors,
`AnalysisLevel=latest-all`, central package versions with lock files, version from git tags.
Analyzer rules that are switched off are listed in `.editorconfig`, each with its reason.

## The game profile

`src/Relight.Core/Profiles/kotor1-steam.json` is embedded in Core and read once. It lists:

- **builds**: each known exe with its SHA-256, size and whether Relight supports it. Only Steam's
  build is supported; the others are recognised so the tool can say what it found.
- **signatures**: other mods (and Relight itself), each recognised when all of its files exist in
  the game folder. A kind says what it means: `conflict`, `loader`, `info`, `relight`.
- **iniKeys**: the settings `status` shows.

The profile cannot be changed at run time. Tests swap in a profile through
`IGameProfileProvider`; the shipped program always uses the embedded one.

## Finding the game

`GameLocator` tries, in order:

1. `--game-dir`: must contain `swkotor.exe`.
2. Steam roots: the variable `RELIGHT_STEAM_ROOT` (development), the registry value
   `HKCU\Software\Valve\Steam\SteamPath`, then `%ProgramFiles(x86)%\Steam`.
3. For each root, the libraries listed in `steamapps/libraryfolders.vdf`.
4. In each library, `steamapps/appmanifest_32370.acf` gives the folder name (`installdir`).

The folder name comes from a file, so it is checked: a name containing a path separator, a drive
colon or `..` is ignored. `VdfReader` is a small tokenizer for Valve's text format; it only needs
"all values of key X".

## The snapshot

`GameInspector.Inspect` returns a `GameState`: location, exe (kind, size, fingerprint, build),
detected components, ini settings, the compatibility-flags registry value, whether the game is
running, and whether the registry is simulated. It is immutable. Everything else works from it.

## Doctor checks

Each check is a small class implementing `IDoctorCheck` and registered in
`RelightApp.BuildServices` (the order there is the order shown). A check declares whether it needs
the game; if it does and the game was not found, the runner reports it as skipped. A warning or
failure always carries advice (a test enforces it).

| Id | Fails when | Warns when |
|---|---|---|
| `platform` | - | not on Windows (simulation) |
| `game-found` | the game was not found | - |
| `exe-build` | exe unknown or missing | a known build that is not Steam's |
| `game-closed` | - | the game is running |
| `other-mods` | a conflicting mod is present | a loader is present |
| `compat-mode` | - | an old-Windows compatibility mode is set on the exe |
| `settings-file` | - | `swkotor.ini` does not exist yet |
| `game-path` | - | very long path, non-ASCII path, or inside OneDrive/Documents |

## The command line

`RelightApp.RunAsync(args, host)` is the whole program. `AppHost` carries everything from outside:
the two text writers, the file system, registry, process list, environment, profile, clock,
version and whether stdout is a terminal. `Program.cs` builds the real one; tests build fakes.

Global options are recursive (`--game-dir`, `--json`, `--no-color`), so they work before or after
the command name. Parse errors go to stderr with exit code 2. Exit codes come from one enum,
`Relight.Core.ExitCode`: 0 ok, 1 failure, 2 usage, 3 refused, 130 cancelled.

## Drawing

Only `src/Relight.Cli/Terminal/` references Spectre.Console.

- `Theme.cs`: the six colours and the two symbol sets (rich and plain). Nowhere else names a colour.
- `Screen.cs`: decides once per command whether output is rich. Rich needs a real terminal and no
  `--no-color`, no `NO_COLOR`, and `TERM` not `dumb`. Plain output is ASCII only (a test checks).
- `Views.cs`: one static class per screen. `Banner` fades the block letters from blue to gold.

When stdout is not a terminal the width is fixed at 100 columns so piped output is stable.

## JSON

`--json` wraps the result in `{ schemaVersion, relightVersion, command, result }`. Property names
are camelCase and enums are strings. Serialisation uses source generation
(`Output/JsonOutput.cs`), which keeps the door open for ahead-of-time compilation.

## Logging

`FileLog` appends one line per event to `%LOCALAPPDATA%\Relight\logs\relight-YYYYMMDD.log`
(`RELIGHT_HOME` moves the folder). A log that cannot be written never fails a command.

## Native

`native/proof/` holds a tiny proxy DLL (one own export, one export forwarded to another DLL) and a
tiny exe that imports it. `eng/native.ps1` builds them for 32-bit Windows with clang and lld-link,
using no Windows SDK and no C runtime, then checks machine type, exports, the forwarder and the
import list with `llvm-readobj`. `native/CMakeLists.txt` builds the same sources with Microsoft's
compiler in CI. Nothing here is shipped or run yet.
