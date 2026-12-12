# Internals

The detail behind [ARCHITECTURE.md](../ARCHITECTURE.md), one section per area. Keep each section
true to the code; when they disagree, the code is right and this page is the bug.

## Solution layout

| Project | Holds | May reference |
|---|---|---|
| `src/Relight.Core` | Game profile, readers, locator, inspector, doctor checks, the change engine, ports | packages only |
| `src/Relight.Infrastructure` | Environment, log file, embedded payload, lock file, simulations for non-Windows | Core |
| `src/Relight.Infrastructure.Windows` | Registry and process adapters | Core |
| `src/Relight.Cli` | Composition root, commands, drawing, JSON | all of the above |
| `tests/Relight.TestKit` | `FakeGame`, `FakeExe`, fake ports | Core |
| `tests/Relight.Core.Tests`, `Relight.Cli.Tests` | In-process tests | what they test + TestKit |
| `tests/Relight.E2E` | Runs the built program as a process | TestKit |
| `tests/Relight.Screens` | Draws the real UI against a fake PC for screenshots | Cli, TestKit |
| `native/` | 32-bit C: the loader, a stand-in game for testing it, unit tests | - |
| `third_party/` | Pinned files that ship or are copied from; never edited | - |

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
running, whether the registry is simulated, what `binkw32.dll` is (`BinkInfo`) and Relight's own
state (`RelightInfo`). It is immutable. Everything else works from it.

`PeImage.Read` tells the kinds of `binkw32.dll` apart from its export table: the game's own (its
own code), Relight's loader (it exports `RelightLoader`), another mod's proxy (exports that only
point at another DLL), or not a 32-bit library at all. The reader checks every offset and never
throws on bad input (a test feeds it every truncation and a wrong byte at every position).

## Changing things

Everything is in `src/Relight.Core/Changes/` ([ADR 0010](adr/0010-journal.md)).

```
 relight install
   │
   ├─ GameInspector ──► GameState
   ├─ InstallPlanner ──► InstallPlan: refusals, or a Journal (every step with before/after),
   │                     the steps in words, notes, the small generated files
   ├─ ChangeFlow (Cli) shows it ──► --dry-run stops ──► asks (or --yes) ──► takes the lock
   │                     ──► plans again; stops if anything moved
   └─ ChangeEngine.Install: backups ──► journal "installing" ──► each step ──► journal "installed"
                         a failed step ──► ChangeEngine.Remove ──► "rolled back"
```

| Class | Job |
|---|---|
| `GameFiles` | The names of everything Relight puts in the game folder, in one place |
| `Journal`, `JournalStore` | The record and where it lives: `<data>\games\<id>\journal.json`, backups beside it. `<id>` is 16 hex digits of the SHA-256 of the game path |
| `AtomicFile` | Write to `<name>.relight-new`, flush, read back, rename over; check again after; retry three times if another program holds the file |
| `StateReader` | Compares a journal with the disk: each step is `Before`, `After` or `Other`. Works out `RelightStatus`. Reads the loader's and the fix's logs |
| `InstallPlanner` | Refusals first, then the steps. Keeps the original "before" values when building on an existing journal |
| `ChangeEngine` | `Install`, `Remove` (undo, newest first), `ForOrphan` (a journal for files found without one). `Checkpoint` is the hook tests crash from |
| `Verifier`, `LastRun` | What `relight verify` checks |
| `IniEditor` | Changes one value and keeps every other byte: handled as bytes, line endings kept |

The steps of an install, in order: the graphics fix, the settings file, the licences, the game's
own video library under its kept name, two ini keys, one registry word, and last the loader over
`binkw32.dll`. Undo runs them backwards, so the game's file comes back first.

Relight's states:

| State | Means | `install` does | `uninstall` does |
|---|---|---|---|
| NotInstalled | no trace | installs | nothing |
| Installed | every file as recorded | nothing | removes |
| RevertedBySteam | `binkw32.dll` is the game's own again | puts the loader back | removes the rest |
| Interrupted | a journal that says installing or removing | finishes | undoes |
| Damaged | a recorded file is missing or changed, or the journal is unreadable or newer | repairs what is ours | removes what is still ours, lists the rest |
| Orphaned | files without a journal | refuses | removes the recognisable files |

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
| `video-library` | `binkw32.dll` is missing, another mod's proxy, or not a 32-bit library | - |
| `relight` | the install is damaged | reverted by Steam, interrupted, or orphaned |
| `last-run` | - | the loader stopped, or a part reported a problem (skipped until the game has been started) |

`other-mods` now fails on a second copy of the graphics fix in the game folder.

## The command line

`RelightApp.RunAsync(args, host)` is the whole program. `AppHost` carries everything from outside:
the two text writers, the file system, registry, process list, environment, profile, clock,
version and whether stdout is a terminal. `Program.cs` builds the real one; tests build fakes.

Global options are recursive (`--game-dir`, `--json`, `--no-color`, `--dry-run`, `--yes`,
`--no-input`, `--verbosity`), so they work before or after the command name. Parse errors go to
stderr with exit code 2. Exit codes come from one enum, `Relight.Core.ExitCode`:

| Code | Means |
|---|---|
| 0 | done, nothing to do, or a dry run |
| 1 | a failed health check or verify; or an install that failed and was fully rolled back |
| 2 | the command line was not understood |
| 3 | refused: unknown or unsafe state, or not confirmed |
| 4 | something could not be put back; the output lists it and the journal is kept |
| 130 | Ctrl+C, or the question was answered with no |

`install`, `uninstall` and `restore` all run through `ChangeFlow.Run`. The plan goes to stdout,
the question to stderr. `AppHost` also carries stdin, whether it is a terminal, the payload store
and the lock.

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

## The payload

`IPayloadStore` is what the tool carries inside itself. `EmbeddedPayloadStore` reads it from
embedded resources: the pinned graphics fix and its manifest (always), the licence texts, and the
loader (when `eng/native.ps1` has put it in `artifacts/payload/`). Every read is checked against
the item's fingerprint. A build without the loader says `Complete == false` and `install` refuses.

## Native

`native/loader/` is Relight's `binkw32.dll` ([ADR 0009](adr/0009-own-loader.md)):

| File | Holds |
|---|---|
| `proxy.def` | The 59 forwards to `relight_bink.dll`, and the marker export |
| `loader.c` | The only file that talks to Windows: the thread, the image check, the config, loading the pinned fix, applying the guards, the log |
| `sha256.c`, `cfg.c`, `memfix.c` | Portable: fingerprinting, `relight.cfg`, the four guards and the stub builder |
| `k1dc_pin.h` | The fingerprint of the one file the loader may load |
| `win.h`, `kernel32.def`, `crt.c` | Hand-written declarations and the two functions a compiler may call behind your back, so no SDK and no C runtime are needed |

The log it writes, `relight\relight.log`, is what `StateReader` parses: `relight-loader 1`, then
`k1dc loaded` or `k1dc refused: ...` or `k1dc off ...`, then `memfix applied 4/4 waited=N ms` or
`memfix not applied: ...` or `memfix off ...`, or a single `stopped: ...`, then `done`.

`eng/native.ps1` runs the unit tests, cross-builds with clang and lld-link, inspects the result
and copies it to `artifacts/payload/`. `native/CMakeLists.txt` builds the same sources with
Microsoft's compiler in CI. As of 2026-12-12 the loader has been built, unit-tested and inspected,
and has not been run.
