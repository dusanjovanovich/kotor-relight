# Internals

The detail behind [ARCHITECTURE.md](../ARCHITECTURE.md), one section per area. Keep each section
true to the code; when they disagree, the code is right and this page is the bug.

State on 2026-12-13 (version 1.0.0-rc.1): the .NET side is checked by unit tests on a simulated
PC; the native side is built, inspected and unit-tested in its portable parts, and has never
been run.

## Solution layout

| Project | Holds | May reference |
|---|---|---|
| `src/Relight.Core` | Game profile, readers, locator, inspector, doctor checks, the planners and the change engine, the report builder, ports | packages only |
| `src/Relight.Infrastructure` | Environment, log file, embedded payload, lock file, simulations for non-Windows | Core |
| `src/Relight.Infrastructure.Windows` | Registry, process and screen-mode adapters | Core |
| `src/Relight.Cli` | Composition root, commands, drawing, JSON | all of the above |
| `tests/Relight.TestKit` | `FakeGame`, `FakeExe`, fake ports | Core |
| `tests/Relight.Core.Tests`, `Relight.Cli.Tests` | In-process tests | what they test + TestKit |
| `tests/Relight.E2E` | Runs the built program as a process | TestKit |
| `tests/Relight.Screens` | Draws the real UI against a fake PC for screenshots | Cli, TestKit |
| `native/` | 32-bit C: the loader, a stand-in game for testing it, unit tests; `LOADER.lock` | - |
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

`GameState` also carries the main screen (`DisplayInfo`: how it is driven now and every mode it
offers, from the `IDisplayModes` port), the widescreen size an install was set up for
(`RelightInfo.Wide`, read from the journal) and, for the exe, which of the start gate's four
Windows functions it imports (`ExeInfo.StartCalls`, read from the file with `PeImage.Imports`).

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
| `RemovalPlanner` | What `uninstall` and `restore` will do: the undo steps, the notes about the saves copy and the logs, and with `--purge` the data to remove. Only reads |
| `ChangeEngine` | `Install`, `Remove` (undo, newest first), `ForOrphan` (a journal for files found without one), `Purge` (Relight's record, logs and, if asked, the saves copy for one game; refuses while that game is still installed), `TidyDataFolder` (after the last game's data is gone: the tool's own logs and the empty data folder). `Checkpoint` is the hook tests crash from |
| `Verifier`, `LastRun` | What `relight verify` checks |
| `IniEditor` | Changes one value and keeps every other byte: handled as bytes, line endings kept |

The steps of an install, in order: the graphics fix, the settings file, the licences, the game's
own video library under its kept name, the ini keys (`V-Sync`, `RefreshRate`, and with widescreen
`Width` and `Height`), one registry word, and last the loader over `binkw32.dll`. Undo runs them
backwards, so the game's file comes back first.

**Widescreen.** `InstallOptions.Resolution` is `Keep` (not said: keep what an earlier install set
up), `Off`, `Native` or `Exact`. `InstallPlanner.Widescreen` decides the size and refuses a new
request that is not on `ScreenSize.Allowed`, that the screen does not offer at 32-bit, or when
the ini cannot be written. `RefreshRate` picks a rate the screen offers at the size the game will
ask for. When widescreen is switched off, the earlier install's `Width`/`Height` steps are
"retired": `ChangeEngine.Install` undoes them first, while the earlier journal still describes
them, and only then writes the new journal. A step whose value an earlier install wrote
differently carries that value as `Prior`, for files and for settings, so a crash between two
versions leaves nothing unowned. If the loader's crash guard has a strike, the plan gains a step
and install removes the loader's log.

**Removal.** `uninstall` and `restore` take `--purge` and, only with it,
`--delete-saves-backup`. Without `--purge` the copy of the saves and Relight's logs stay in the
data folder, and the plan's notes say where. With `--purge` alone only the saves copy stays. After a
purge that was confirmed and carried out, `TidyDataFolder` deletes the tool's daily logs
(`relight-*.log`, nothing else) and then each of its folders that is empty, unless another game
still has a record. The command's own log line is then not written, so nothing is created after
the tidy-up.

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

Thirteen checks, shown in the order of `RelightApp.BuildServices`: `platform`, `this-copy`,
`game-found`, `exe-build`, `game-closed`, `other-mods`, `video-library`, `compat-mode`,
`settings-file`, `game-path`, `screen`, `relight`, `last-run`.

| Id | Fails when | Warns when |
|---|---|---|
| `platform` | - | not on Windows (simulation) |
| `this-copy` | this is a developer build without the loader, or a bundled file does not match its fingerprint | - |
| `game-found` | the game was not found | - |
| `exe-build` | exe unknown or missing | a known build that is not Steam's |
| `game-closed` | - | the game is running |
| `other-mods` | a conflicting mod is present | a loader is present |
| `compat-mode` | - | an old-Windows compatibility mode is set on the exe |
| `settings-file` | - | `swkotor.ini` does not exist yet |
| `game-path` | - | very long path, non-ASCII path, or inside OneDrive/Documents |
| `video-library` | `binkw32.dll` is missing, another mod's proxy, or not a 32-bit library | - |
| `relight` | the install is damaged | reverted by Steam, interrupted, or orphaned |
| `last-run` | the crash guard has switched Relight off (two bad starts in a row) | the loader stopped, widescreen came too late, or a part reported a problem (skipped until the game has been started) |
| `screen` | - | the game's saved size, or its refresh rate, is not a mode of the screen now connected; a widescreen size without Relight's widescreen; no 640x480 for movies (skipped where the screen cannot be read) |

`other-mods` also fails on a second copy of the graphics fix in the game folder.

## Reports

`relight report [--output <file>]` reads and writes one zip; it changes nothing else.
`ReportBuilder` (Core) collects the entries, `ReportWriter` (Cli) writes the zip and prints the
list.

| Entry in the zip | From |
|---|---|
| `about.txt` | The version, whether this is a developer build, each bundled file with its SHA-256 |
| `status.json`, `doctor.json`, `verify.json` | The same JSON as `--json` prints |
| `game/relight.log`, `game/relight.cfg`, `game/K1DriverCompat.log` | The game folder |
| `relight/journal.json` | The data folder for this game |
| `relight/relight-YYYYMMDD.log` | The tool's own logs, the last five |

`Redactor` replaces the user name, the home folder and the PC name (from the environment) by
`<user>`, `<home>` and `<pc>`, and any other folder under `Users` or `home` by `<user>`, in
every entry. A file over a million characters keeps its end. A file that cannot be read becomes
`<name>.unreadable.txt` with the reason. Without `--output` the zip goes to the Desktop folder
of the user profile if it exists, otherwise to the current folder, as
`relight-report-<date>-<time>.zip`; an existing file is never overwritten (exit code 3).

## The command line

`RelightApp.RunAsync(args, host)` is the whole program. `AppHost` carries everything from outside:
the two text writers, the file system, registry, process list, environment, profile, clock,
version and whether stdout is a terminal. `Program.cs` builds the real one; tests build fakes.

| Command | Its own options |
|---|---|
| `relight` | none: the start screen. Started by a double-click (its own console window), it adds how to open a terminal and waits for Enter |
| `status`, `doctor`, `verify` | `--json` |
| `install` | `--resolution native\|WxH\|off`, `--ui-scale auto\|off` (experimental; needs widescreen), `--without-graphics-fix`, `--without-crash-fixes`, and the options of a changing command |
| `uninstall`, `restore` | `--purge`, `--delete-saves-backup` (only with `--purge`), and the options of a changing command |
| `report` | `--output <file>`, `-o` |
| `about` | `--licenses`, `--json` |

Options are accepted only where they mean something. `--game-dir` and `--no-color` are
recursive, so they work on every command, before or after its name. `--json` is on `status`,
`doctor`, `verify`, `about` and the three changing commands. The options of a changing command
(`install`, `uninstall`, `restore`) are `--json`, `--dry-run`, `--yes`/`-y`, `--no-input` and
`--verbosity quiet|normal|detailed`; `detailed` adds an "Exactly" block with every recorded
change and its fingerprints. Anywhere else these options are a parse error. Parse errors go to
stderr with exit code 2. Exit codes come from one enum, `Relight.Core.ExitCode`, and
`relight --help` lists them:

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
(`Output/JsonOutput.cs`), which keeps the door open for ahead-of-time compilation. Every field,
and the rule for changing the format, is in [json.md](json.md).

## Logging

`FileLog` appends one line per event to `%LOCALAPPDATA%\Relight\logs\relight-YYYYMMDD.log`
(`RELIGHT_HOME` moves the folder). A log that cannot be written never fails a command.

## The payload

`IPayloadStore` is what the tool carries inside itself. `EmbeddedPayloadStore` reads it from
embedded resources: the pinned graphics fix and its manifest (always), the licence texts, and the
loader (when `eng/native.ps1` has put it in `artifacts/payload/`). Every read is checked against
the item's fingerprint. A build without the loader says `Complete == false`: it is a developer
build, `about` and `doctor` (`this-copy`) say so, and `install` refuses. `relight about` lists
each bundled file with its SHA-256, so a user can compare the loader with `native/LOADER.lock`.

## Native

`native/loader/` is Relight's `binkw32.dll` ([ADR 0009](adr/0009-own-loader.md),
[ADR 0013](adr/0013-start-gate.md)):

| File | Holds |
|---|---|
| `proxy.def` | The 59 forwards to `relight_bink.dll`, and the marker export |
| `loader.c`, `loader.h` | `DllEntry` and the thread: the order of everything (config, crash guard, image check, loading the pinned fix, the wait, the groups); what the loader's files share |
| `log.c` | The log file and the paths |
| `gate.c` | The start gate: the borrowed import slots and their wrappers |
| `apply.c` | Checking a group's original bytes and writing it, all or none |
| `interface.c` | Switching the interface scaler on, and writing the notes from the ring to the log |
| `diag.c` | The extra step of the diagnostic build; not in the shipped loader |
| `patches.c` | The patch groups as data: `memfix` (four stub sites), `wide` (one in-place site with two values), `ui`, `uifonts`, `uirows`, `uinames` (the interface), and the builder that turns a group into bytes, including the call-site wrapper |
| `ui.c`, `ui.h` | What the game calls: the panel, font and layout-name functions, and the ring their notes go to |
| `cfg.c` | `relight.cfg`: switches and numbers; the list of sizes the loader accepts |
| `imports.c` | Finds an import slot by name in a program mapped in memory |
| `guard.c` | The crash guard's rule, from the previous log |
| `sha256.c` | Fingerprinting |
| `k1dc_pin.h` | The fingerprint of the one file the loader may load |
| `win.h`, `kernel32.def`, `crt.c` | Hand-written declarations and the two functions a compiler may call behind your back, so no SDK and no C runtime are needed |

The first six talk to Windows. The others (`sha256.c`, `cfg.c`, `patches.c`, `imports.c`,
`guard.c`, `ui.c`) are portable C with unit tests in `native/tests/host_tests.c`. The built
loader is about 32 KB and imports exactly nineteen `kernel32.dll` functions.

The log, `relight\relight.log` (version 3), is what `StateReader` parses. In order:

```
relight-loader 3 strikes=N ui=on|off
stopped: <why>                          (then nothing else but "done")
k1dc loaded | k1dc refused: ... | k1dc off in relight.cfg
gate reached | gate missed              (only when widescreen is on)
applying
memfix applied 4/4 waited=N ms | memfix not applied: ... | memfix off in relight.cfg
wide applied WxH | wide not applied: ... | wide off
ui off | ui skipped: ... | ui not applied: ... | applying ui, then:
  ui applied s=2|4
  uifonts applied | uifonts off         uirows context 0x...: <12 bytes>  (x16)
  uirows applied 16/16 | uirows off     uinames applied
gate released held=N ms                 (only after "gate reached")
done
layout 0xPANEL <name>                   (every few seconds, as the game loads panels)
panel 0xPANEL l,t,w,h controls=N scaled | left: <why>
font <name> scaled
healthy                                 (30 s after start, if the game is still running)
exit                                    (when the game closes normally)
```

**Call sites.** A site of kind `RL_CALL` is replaced by a jump to a wrapper built at run time:
`pushfd, pushad, cld, push esp, mov eax,<our function>, call eax, add esp,4, popad, popfd`,
then the site's original bytes, then a jump back. Our function gets one pointer, `struct
rl_frame`: the saved registers, with the game's stack right behind. It may read; it changes
nothing there.

`native/diag/` documents a separate build of the same source with one extra step
(`-DRELIGHT_DIAG`), for the save-leak question. `eng/native.ps1` builds it apart and checks the
shipped loader does not contain it.

`eng/native.ps1` runs the unit tests, cross-builds with clang and lld-link, inspects the result,
compares its SHA-256 with `native/LOADER.lock` and copies it to `artifacts/payload/` (which it
empties first, so an older loader is never picked up). The lock names the LLVM version, 23.1.7.
The same fingerprint from another LLVM version is not expected: such a build is reported as a
developer build, and fails where `RELIGHT_REQUIRE_NATIVE=1` is set. A different fingerprint
from the locked version fails until `pwsh eng/native.ps1 -UpdateLock` records it on purpose.
`eng/loader-run.ps1` runs the loader in the stand-in game, on Windows only.
`native/CMakeLists.txt` lets Microsoft's compiler build the same sources in CI as a second
opinion. As of 2026-12-13 the loader has been built, unit-tested and inspected, and has not
been run; neither the CI jobs nor `eng/loader-run.ps1` have run anywhere.
