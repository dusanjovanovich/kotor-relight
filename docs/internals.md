# Internals

The detail behind [ARCHITECTURE.md](../ARCHITECTURE.md), one section per area. Keep each section
true to the code; when they disagree, the code is right and this page is the bug.

State: version 1.0.0, and the change for 1.1.0 (not released; loader version 11, with interface scaling back as
an experiment, [ADR 0019](adr/0019-interface-scaling-from-a-census.md)). The .NET side is checked by unit tests on a simulated PC; the native side is built,
inspected and unit-tested in its portable parts. Relight has run on one real PC (an Intel Arc laptop, Windows 11).
Version 1.0.0-rc.5 (2026-12-13) crashed there on every start with its changes applied; the crash dumps showed
two causes (the crash guards written while Steam was still unpacking the code; Intel's OpenGL driver crashing
inside the graphics fix), fixed in 1.0.0-rc.7 and worked around in 1.0.0-rc.8. With 1.0.0-rc.8 no start crashed,
and with 1.0.0-rc.9 the HUD pinning (log version 8) ran, and `verify` and `doctor` were fully green (seen on the
real PC, 2026-12-14; [known issues](known-issues.md#what-the-pc-tests-found)). With 1.0.0-rc.10 (log version 9)
the three-column HUD rule was seen there (2026-12-15).
With 1.0.0-rc.11, the code of 1.0.0 (log version 10), a fight, saving and loading were seen there at 2560x1440
and 1920x1200, and `verify` and `doctor` were green (2026-12-15).
So the Windows adapters behind
the checks of `verify` and `doctor` have run on that one PC; nothing more is claimed for them. With 1.1.0-rc.1
(log version 11) the save fix (observe, then on), observe of the interface and the self-test kit's six tests were
seen there; the interface scaler ran and failed: it stopped at the first panel and left the mouse mapped for
enlarged panels (2026-12-16; [testing](testing.md#questions-only-this-test-can-answer)). The stand-in suite
`eng/loader-run.ps1` (all 50 scenarios, with loader 11, on 2026-12-16) and the GitHub workflows have run in CI on
GitHub's machines since 2026-12-15 (the stand-in game, not the real one).

## Solution layout

| Project | Holds | May reference |
|---|---|---|
| `src/Relight.Core` | Game profile, readers, locator, inspector, doctor checks, the planners and the change engine, the report builder, ports | packages only |
| `src/Relight.Infrastructure` | Environment, log file, embedded payload, lock file, simulations for non-Windows | Core |
| `src/Relight.Infrastructure.Windows` | Registry, process list, process token (elevation), screen modes, the event logs (read only), starting the game | Core |
| `src/Relight.Cli` | Composition root, commands, drawing, JSON | all of the above |
| `tests/Relight.TestKit` | `FakeGame`, `FakeExe`, fake ports, `FaultyFileSystem` | Core |
| `tests/Relight.Core.Tests`, `Relight.Cli.Tests` | In-process tests | what they test + TestKit |
| `tests/Relight.E2E` | Runs the built program, and the E2E host, as processes | TestKit (both programs are built first, not referenced) |
| `tests/Relight.E2E.Host` | The real command line with a test profile, run as a process on a real disk; never shipped | Cli, TestKit |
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
   `HKCU\Software\Valve\Steam\SteamPath`; `%ProgramFiles(x86)%\Steam` only when the registry names no
   folder that exists (an old Steam folder left there must not make the game look installed twice).
3. For each root, the libraries listed in `steamapps/libraryfolders.vdf`.
4. In each library, `steamapps/appmanifest_32370.acf` gives the folder name (`installdir`).

A game folder found in two libraries is one game when both names lead to the same folder (a junction
left after Steam was moved, a link): the folders found are compared by their final paths, which the port
`IFolderIdentity` asks Windows for (`GetFinalPathNameByHandle` on a folder opened for its attributes only;
`WindowsFolderIdentity`). Where Windows cannot tell, the names are compared as text, as before, and two
names are two copies.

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

`PeImage.Read` reads a library's export table (names, numbers, forwards), and `StateReader.Describe` tells the
kinds of `binkw32.dll` apart from it: Relight's loader (it exports `RelightLoader`), another mod's proxy (exports
that only point at another DLL), the game's own (its own code, and exactly the names and numbers the bundled
loader forwards, which are those of `tests/contract/binkw32-exports.txt`), a library with its own code and another
table (`Other`: another mod's stub-style proxy, another version, a stray DLL; `status` and `doctor` say so and
`install` refuses it), or not a 32-bit library at all. A developer build without the loader has no table to compare
with and judges by shape alone. Removal still judges by shape (`BinkInfo.HasOwnCode`): a library a game update
brought is left as it is, whatever its table. The reader checks every offset and never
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
| `Journal`, `JournalStore` | The record and where it lives: `<data>\games\<id>\journal.json`, backups beside it. `<id>` is 16 hex digits of the SHA-256 of the game folder's final path (`IFolderIdentity`), so one folder has one record whatever name it is reached by. A folder an earlier Relight made under the name given (each name had its own before 1.1.0) is used through that name while it holds the record (copies of saves left there stay there; a new record always goes under the final path); two records for one folder are refused, and `--forget-record` sets both aside. A record is believed for another name of the same folder, its compatibility-flags step included, and is then used under the name it was read by. `WindowsFolderIdentity` answers only for drive-letter paths (no share, no device) |
| `AtomicFile` | Write to `<name>.relight-new`, flush, read back, rename over; check again after; retry three times if another program holds the file or access is denied |
| `LoaderConfig` | `relight.cfg` as the loader reads it (the C# twin of `native/loader/cfg.c`): BOM skipped, exact keys, last value wins, a switch is on only for `1`, sizes from the list, `hud` 0/1 (since 1.0.0-rc.9; acted on only with widescreen), `ui` as the loader of version 11 takes it (`1` observe at any widescreen size; `2` or `3` only as the size's own factor and with `hud=1`; anything else is held against the file), `uifonts`/`uirows` only with a factor, `savefix` 0/1/2, the first 4096 bytes. `Sound` = everything honoured; `Ignored`/`Unknown` name the rest (a line is shown with characters outside printable ASCII as `?`, cut at 40 characters). Both readers are driven by `tests/contract/cfg` |
| `StateReader` | Compares a journal with the disk: each step is `Before`, `After` or `Other`. Works out `RelightStatus`; judges `relight.cfg` by meaning (`LoaderConfig`), not by fingerprint. Reads the loader's and the fix's logs, including the loader's format number, the save fix's counts, (version 7 and later) the lines of the workaround for Intel's driver, with and without version 10's `declined=`, and (version 8 and later) the `hud` lines |
| `InstallPlanner` | Refusals first, then the steps. Refuses when the per-user compatibility flags are of another kind than plain text (`GameState.CompatibilityFlagsOfOtherKind`, read with `IRegistryStore.ReadValue`, which tells a value that is absent from one that is a list, a number, binary data or REG_EXPAND_SZ; `ReadString` reads a list, a number or binary data as null, as before). That value then counts as `Other` in `StateReader`, the engine never writes over it (a change between plan and apply stops the install) or deletes it at undo (it says so), and `doctor`'s `compat-mode`, `verify`'s settings check and `status` say what it is (docs/safety.md rules 1 and 5). Checked by unit tests on a simulated PC; the Windows adapter has not run yet (January CI). Keeps the original "before" values when building on an existing journal. Takes each old compatibility mode off the exe's per-user flags as its own `RegistryTokenRemoved` step (before the `HIGHDPIAWARE` step, which is worked out from the value without them); a record with such a step is written as format 2 (`Journal.SchemaFor`) |
| `RemovalPlanner` | What `uninstall` and `restore` will do: the undo steps, the notes about the saves copies and the logs, and with `--purge` the data to remove; with `--forget-record` a journal built from the recognised files and the record set aside. Refuses when the game is in two libraries. Only reads |
| `ChangeEngine` | `Install` (saves copied as `incomplete-saves-<stamp>` and renamed when complete, after a room check; `Cancellation` observed between files of that copy only, giving `Cancelled`; `CopySavesAs` for the copy before the save fix; a guard reset renames the loader's log to `relight.previous.log`), `Remove` (undo, newest first; never leaves Relight's loader without its original and calls it done), `ForOrphan` (a journal for files found without one), `Purge` (Relight's record, logs and, if asked, the saves copies for one game; refuses while that game is still installed), `TidyDataFolder` (after the last game's data is gone: the tool's own logs and the empty data folder). `Checkpoint` is the hook tests crash from |
| `Verifier`, `LastRun` | What `relight verify` checks, including the Windows crash record (`ICrashLog`) |
| `IniEditor` | The one reader and writer of `swkotor.ini` (status reads with it too): the first section of a name, the first key in it. Changes one value and keeps every other byte: handled as bytes, line endings and the spaces around a value kept, no final line end added |

The steps of an install, in order: the graphics fix, the settings file, the licences, the game's
own video library under its kept name, the ini keys (`V-Sync`, `RefreshRate`, and with widescreen
`Width` and `Height`), the registry words (each old compatibility mode taken off, then
`HIGHDPIAWARE` added), and last the loader over `binkw32.dll`. Undo runs them
backwards, so the game's file comes back first.

**Widescreen.** `InstallOptions.Resolution` is `Keep` (not said: keep what an earlier install set
up), `Off`, `Native` or `Exact`. `InstallPlanner.Widescreen` decides the size and refuses a new
request that is not on `ScreenSize.Allowed`, that the screen does not offer at 32-bit, or when
the ini cannot be written. `RefreshRate` picks a rate the screen offers at the size the game will
ask for. When widescreen is switched off, the earlier install's `Width`/`Height` steps are
"retired": `ChangeEngine.Install` undoes them first, while the earlier journal still describes
them, and only then writes the new journal. A step whose value an earlier install wrote
differently carries that value as `Prior`, for files and for settings, so a crash between two
versions leaves nothing unowned. One such value is kept, and it is the one on the PC when the plan is made
(`InstallPlanner.PriorOf`): when the record before already calls what is there Relight's, that is remembered,
whatever that record's newest value was. So changes that stop half-way, however many in a row, leave a record
that still owns what the PC holds. If the loader's crash guard has a strike, the plan gains a step
and install renames the loader's log to `relight.previous.log`.

**Parts.** `InstallOptions.GraphicsFix` and `CrashFixes` are `bool?`: null keeps what the
present `relight.cfg` says (on for a first install). `SaveFix` is `Keep`, `Off`, `Observe` or
`On`; `On` is refused on a first install, and adds the warning and, unless a copy from before the
save fix exists, `CopySavesAs = "before-save-fix"`. A UTF-16 ini is refused
(`IniEditor.IsPlainText`); a DPI override of the user's (`DPIUNAWARE`, `GDIDPISCALING`) is left
alone with a note; a missing kept original is repaired from the backup.

**Removal.** `uninstall` and `restore` take `--purge` and, only with it,
`--delete-saves-backup`. Without `--purge` the copy of the saves and Relight's logs stay in the
data folder, and the plan's notes say where. With `--purge` alone only the saves copy stays. After a
purge that was confirmed and carried out, `TidyDataFolder` deletes the tool's daily logs and crash
files (`relight-*.log` and `crash-*.txt`, nothing else) and then each of its folders that is empty,
unless another game still has a record; the data folder itself goes after the lock is let go
(with Relight's mark, when `RELIGHT_HOME` named it). The command's own log line is then not written, so nothing is created after
the tidy-up.

Relight's states:

| State | Means | `install` does | `uninstall` does |
|---|---|---|---|
| NotInstalled | no trace | installs | nothing |
| Installed | every file as recorded | nothing | removes |
| RevertedBySteam | `binkw32.dll` is the game's own again | puts the loader back | removes the rest |
| Interrupted | a journal that says installing or removing | finishes | undoes |
| Damaged | a recorded file is missing or changed, `relight.cfg` has a line the loader ignores or does not know, or the journal is unreadable or newer | repairs what is ours; refuses an unreadable or newer journal and names `uninstall --forget-record` | removes what is still ours, lists the rest; an unreadable or newer journal only with `--forget-record` |
| Orphaned | files without a journal | refuses | removes the recognisable files |

## Doctor checks

Each check is a small class implementing `IDoctorCheck` and registered in
`RelightApp.BuildServices` (the order there is the order shown). A check declares whether it needs
the game; if it does and the game was not found, the runner reports it as skipped. A warning or
failure always carries advice (a test enforces it).

Nineteen checks, shown in the order of `RelightApp.BuildServices`: `platform`, `not-elevated`, `this-copy`,
`game-found`, `exe-build`, `game-closed`, `other-mods`, `other-files`, `flawless-widescreen`, `video-library`, `compat-mode`,
`fault-tolerant-heap`, `settings-file`, `game-path`, `virtualstore`, `screen`, `graphics-card`, `relight`, `last-run`.

| Id | Fails when | Warns when |
|---|---|---|
| `platform` | - | not on Windows (simulation) |
| `not-elevated` | Relight runs elevated: a full administrator token (`TokenElevationTypeFull`: User Account Control on and "Run as administrator"); the changing commands then refuse (`IProcessToken`, read with `GetTokenInformation(TokenElevationType)` in `WindowsProcessToken`; a token that cannot be read counts as not elevated) | - |
| `this-copy` | this is a developer build without the loader, or a bundled file does not match its fingerprint | - |
| `game-found` | the game was not found | - |
| `exe-build` | exe unknown or missing | a known build that is not Steam's |
| `game-closed` | - | the game is running |
| `other-mods` | a conflicting mod is present | a loader is present |
| `other-files` | - | `.asi` plugins in the game folder (other than Synchro's, which `other-mods` fails) or in `scripts\`, `plugins\`, `update\`; `opengl32.dll` or `atioglxx.dll` in the game folder; interface files (`.gui`) in `Override`, counted and named as a menu or widescreen mod's; leftovers of an on-disk widescreen patch (`swkotor.bak*`, `hires_patcher.exe`, `swkotorc.undom1`). Reads the game folder through `IFileSystem` (names only); never a refusal |
| `flawless-widescreen` | - | a `FlawlessWidescreen` process is running now (`IProcessInspector`); `run` prints the same warning before it starts the game |
| `compat-mode` | - | the per-user value is of another kind than plain text (install then refuses), or an old compatibility mode is set on the exe: an older Windows (`WIN*`, `VISTA*`, `NT4*`), `640X480`, `256COLOR` or `16BITCOLOR` (`GameFiles.IsCompatibilityMode`), per user (install takes it off) or for all users (warned only) |
| `fault-tolerant-heap` | - | Windows' Fault Tolerant Heap is on for the exe (`FaultTolerantHeap` under AppCompatFlags\Layers, for this user or, read only, for all users); `--save-fix on` is then refused |
| `settings-file` | - | `swkotor.ini` does not exist yet |
| `game-path` | - | very long path, non-ASCII path, or inside OneDrive/Documents |
| `virtualstore` | - | Windows keeps a copy of `swkotor.ini`, `saves` or `relight` in `%LOCALAPPDATA%\VirtualStore\<game path without the drive>`, which the game reads instead (skipped where `LOCALAPPDATA` is not set: not Windows). It reads the disk through `IFileSystem`, not the snapshot |
| `video-library` | `binkw32.dll` is missing, another mod's proxy, not a 32-bit library, or (with Steam's exe) a library with its own code whose export table is not the game's | the same last case with an exe that is not Steam's build (that edition's library may differ) |
| `relight` | the install is damaged | reverted by Steam, interrupted, or orphaned |
| `last-run` | the crash guard has switched Relight off, or the last start died for the second time in a row | the loader stopped, widescreen came too late, or a part reported a problem (skipped until the game has been started) |
| `screen` | - | the game's saved size, or its refresh rate, is not a mode of the screen now connected; a widescreen size without Relight's widescreen; no 640x480 for movies (they may not show, and the game can crash when one starts; the advice names the driver's GPU scaling or a custom 640x480 resolution) (skipped where the screen cannot be read). With a record that cannot be read, or a newer Relight's, the advice names the way out of that first, since `install` refuses there |
| `graphics-card` | - | up to 1.0.0-rc.8: the graphics fix is on with Intel Arc graphics (an Intel adapter named Arc, or on the Xe2 OpenGL driver `igxe2*`), where Intel's current OpenGL driver crashed with it, until the last start's log (version 7 or later) shows the workaround for Intel's driver in, programs handed over terminated (none passed on unterminated or without a driver function), and the game still running after half a minute (`healthy`); then it passes. Since 1.0.0-rc.9 (the fix on by default on Arc, the workaround seen working on the real PC) the case before such a start is a note, not a warning. Adapters from the machine-wide display class key (`GraphicsAdapters`, read only); skipped when they cannot be read. `verify` shows the same row only when it warns |

`other-mods` also fails on a second copy of the graphics fix in the game folder.

## Reports

`relight report [--output <file>]` reads and writes one zip; it changes nothing else.
`ReportBuilder` (Core) collects the entries, `ReportWriter` (Cli) writes the zip and prints the
list.

| Entry in the zip | From |
|---|---|
| `about.txt` | The version, whether this is a developer build, each bundled file with its SHA-256 |
| `status.json`, `doctor.json`, `verify.json` | The same JSON as `--json` prints |
| `game/relight.log`, `game/relight.previous.log`, `game/relight.cfg`, `game/K1DriverCompat.log` | The game folder |
| `relight/journal.json` | The data folder for this game |
| `windows-record.txt` | `ICrashLog`, the last seven days (only where it is available: Windows) |
| `relight/relight-YYYYMMDD.log` | The tool's own logs, the last five |
| `relight/crash-YYYYMMDD-HHMMSS.txt` | The tool's crash files (exit code 70), the newest three |

`Redactor` replaces the user name, the home folder and the PC name (from the environment) by
`<user>`, `<home>` and `<pc>`, any other folder under `Users` or `home` by `<user>` (which also
covers a user name of one or two letters, looked for only there), and the organisation in a work
OneDrive folder (`OneDrive - <org>`), in every entry. A user name of one or two letters is looked for only inside `Users` or `home`
folders; a PC name of one or two letters is not looked for at all (it would match ordinary
words), and the home folder only when longer than three characters. If one search takes more
than five seconds, the whole text is replaced by `[left out: Relight could not take the names
out of this text in time]`; the report is still written. Each name is also looked for in the
spelling JSON gives it (`JsonEncodedText.Encode`: `'`, `&`, `+`, letters outside ASCII as
`\uXXXX`). A file over a million characters keeps its end, from the start of a line; of a file over 4 MB only the last 4 MB are read. The zip is written to a new
`<name>.<random>.partial` beside the target and then moved to its name, never over a file. A file that cannot be read becomes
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
| `install` | `--graphics-fix auto\|on\|off`, `--crash-fixes on\|off` (`--without-graphics-fix`, `--without-crash-fixes` as aliases), `--resolution native\|WxH\|off`, `--hud pinned\|original` (since 1.0.0-rc.9; with widescreen), `--ui-scale on\|observe\|off` (experimental, listed in `--help` again from 1.1.0; `InstallPlanner.Interface`), `--save-fix observe\|on\|off` (experimental), and the options of a changing command |
| `uninstall`, `restore` | `--purge`, `--delete-saves-backup` (only with `--purge`), `--forget-record`, and the options of a changing command |
| `run` | `--no-wait`, `--resolution` (install's option and parser, `ReadResolution`), `--json`, `--yes`, `--no-input`. With `--resolution` it plans the size alone and a plan with no options; the same journal signature means the size is set up already (one line). Otherwise the size change goes through `ChangeFlow` and `ChangeEngine.Install` as install's does (`InstallProposal` is shared), and only a `done` starts the game. The exe must be Steam's own build at the first look and again right before the start (`GameInspector.ReadExe`, exit 3 otherwise). Through `AppHost.Launcher` (`IGameLauncher`) and `AppHost.Delay`; waits up to 180 s for the game's exe path to appear, then until it has been gone for ten polls in a row; Ctrl+C (`AppHost.Cancel`) stops the waiting only. With `--json`, people's lines go to stderr and one `RunReport` to stdout |
| `report` | `--output <file>`, `-o` |
| `about` | `--licenses`, `--json` |

Options are accepted only where they mean something. `--game-dir` and `--no-color` are
recursive, so they work on every command, before or after its name. `--json` is on `status`,
`doctor`, `verify`, `about`, `run` and the three changing commands. An option that takes one of a
few words (`CommandKit.OneOf`: `--graphics-fix`, `--crash-fixes`, `--hud`, `--save-fix`,
`--verbosity`) takes them in any case; any other word is a parse error. The options of a changing command
(`install`, `uninstall`, `restore`) are `--json`, `--dry-run`, `--yes`/`-y`, `--no-input`,
`--verbosity quiet|normal|detailed` (also `q`, `n`, `d`, `m`, `diag`, `minimal`, `diagnostic`) and `-q`/`-v`;
`detailed` adds an "Exactly" block with every recorded
change and its fingerprints. Anywhere else these options are a parse error. Parse errors go to
stderr with exit code 2. Exit codes come from one enum, `Relight.Core.ExitCode`, and
`relight --help` lists them:

| Code | Means |
|---|---|
| 0 | done, nothing to do, or a dry run |
| 1 | a failed health check or verify; an install that failed and was fully rolled back; or something on the PC blocked the command (below) |
| 2 | the command line was not understood |
| 3 | refused: unknown or unsafe state, or not confirmed |
| 4 | something could not be put back; the output lists it and the journal is kept |
| 70 | a fault in Relight itself: caught once in `RelightApp.RunAsync`, `CrashFile` writes `logs\crash-<stamp>.txt` (redacted). `relight --help` lists it |
| 130 | Ctrl+C, or the question was answered with no |

An `IOException`, `UnauthorizedAccessException` or `InvalidDataException` that reaches
`RunAsync` is exit code 1 with one sentence and advice ("blocked"); anything else is 70
("internal"). In `--json` mode both also print a `JsonError` object on stdout.

`install`, `uninstall` and `restore` all run through `ChangeFlow.Run`. The plan goes to stdout,
the question to stderr. `AppHost` also carries stdin, whether it is a terminal, the payload store
and the lock.

## Drawing

Only `src/Relight.Cli/Terminal/` references Spectre.Console.

- `Theme.cs`: the colours and the two symbol sets (rich and plain). Nowhere else names a colour. One blue
  (`Accent`, #4fa8f5) carries headings, the product name and plan numbers; amber (`Warn`) means a warning and
  red (`Fail`) a failure, nothing else. `Emblem` is the start screen's seven-step blue ramp, `Dim` its prompt sign.
- `Screen.cs`: decides once per command whether output is rich. Rich needs a real terminal and no
  `--no-color`, no `NO_COLOR`, and `TERM` not `dumb`, and then a console that understands escape codes: the
  port `IConsoleEscapes` is asked last (M5c/X5). Its Windows adapter (`WindowsConsoleEscapes`) reads the console's
  output mode (`GetConsoleMode`) and, when escape-code processing is off, adds that one switch
  (`ENABLE_VIRTUAL_TERMINAL_PROCESSING`, `SetConsoleMode`) and nothing else; those decisions are in
  `Core/Ports/ConsoleEscapesSwitch.cs`, tested against a pretend console. No console, output to a file or a pipe,
  or a console that refuses (the legacy console) means plain output. `RelightApp.RunAsync` puts the mode found back
  at the end of every run, the crash path included: the console is the shell's too, as with the code page (H-C36).
  Spectre.Console's own detection is not used, as it also switches the console's line endings and puts neither
  back. `ForceColor` (tests, snapshots, screenshots) never asks. Checked by unit tests on a simulated PC; the
  Windows adapter has not run yet (January CI). Plain output is ASCII only (a test checks).
- `Views.cs`: one static class per screen. `HomeView` draws the start screen: on a rich terminal
  wide enough for the emblem and the tagline, the emblem coloured by character along the blue ramp,
  the letter-spaced name, the tagline, the version, `GET STARTED` with a thin rule and the first
  three commands; narrow or plain, the name, the tagline and the commands only, as plain text.
- The emblem: `eng/make-icon.py` holds the Star Forge as one brightness function and writes it as
  characters (`--ascii 44 21 --shape forge` -> `Terminal/emblem-forge.txt`, embedded); the program icon
  (`assets/relight.ico`) is drawn from the same function. A backup shape (an eclipse) was removed on
  2026-12-16. A test pins the file: 20-22 rows, 44-48 columns, ramp characters only, mirror symmetric,
  a hot core of a few `@`.

When stdout is not a terminal the width is fixed at 100 columns so piped output is stable.

## JSON

`--json` wraps the result in `{ schemaVersion, relightVersion, command, result }`. Property names
are camelCase and enums are strings. Serialisation uses source generation
(`Output/JsonOutput.cs`), which keeps the door open for ahead-of-time compilation. Every field,
and the rule for changing the format, is in [json.md](json.md). A command that cannot finish
prints `{ schemaVersion, relightVersion, error: { kind, exitCode, message, advice } }` instead.

## Logging

`FileLog` appends one line per event to `%LOCALAPPDATA%\Relight\logs\relight-YYYYMMDD.log`
(`RELIGHT_HOME` moves the folder: it must be missing, empty, marked by Relight with `relight-data-folder.txt`, or hold only an earlier Relight's layout, `SystemEnvironment.DataFolderFor`; only a changing command creates and marks it, through `IEnvironment.ClaimDataFolder` in `ChangeFlow`, and the log writes nothing while such a folder is not there). A log that cannot be written never fails a command. The first
write of a run deletes `relight-*.log` and `crash-*.txt` there that are older than 30 days.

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
| `proxy.def` | The 85 forwards to `relight_bink.dll` with the game library's own ordinals (`tests/contract/binkw32-exports.txt`), and the marker export (ordinal 86) |
| `loader.c`, `loader.h` | `DllEntry` and the thread: the order of everything (config, crash guard, image check, loading the pinned fix, the wait, the groups); what the loader's files share |
| `log.c` | The log file and the paths |
| `gate.c` | The start gate: the borrowed import slots and their wrappers |
| `apply.c` | Checking a group's original bytes and writing it, all or none |
| `interface.c` | Switching the interface on (loader 11): the HUD pinning (group `hud`), observe (`ui=1`, the same two hooks) or the scaler (`ui=2` or `3`: group `ui`, then `uirows`, the line-breaker guard `uiwrap` and, last, `uifonts`, each all or none; [ADR 0019](adr/0019-interface-scaling-from-a-census.md)); writing the notes from the ring to the log |
| `save.c` | The save fix's Windows side: the cdecl thunk to the game's `free`, readable memory, the evidence logged once, switching the group on, flushing the counts (every few seconds and at exit) |
| `diag.c` | The extra step of the diagnostic build; not in the shipped loader. The diagnostic build is not part of a release since 1.0.0; it is still compiled by the gates |
| `patches.c` | The patch groups as data: `memfix` (four stub sites), `wide` (one in-place site with two values), `ui`, `uifonts`, `uirows`, `uinames` (the interface scaler of loader 11; `uinames` is the layout-start hook every interface mode uses), `hud` (the layout-start and panel-loaded call sites, for the HUD pinning and observe), `uiwrap` (one stub site, with the scaler's fonts only), `savefix` (one call site), and the builder that turns a group into bytes, including the call-site wrapper and the cdecl thunk |
| `savefix.c`, `savefix.h` | The save fix's handler: observe (a ring of 64 pointers with their first bytes; counts of saves, hits, distinct, repeats, changed) and on (the checks, the free, disarming) |
| `ui.c`, `ui.h` | What the game calls: the panel, font and layout-name functions; the HUD pinning rule; the scaler (`scale_panel`: a panel on the census list x factor with its controls, all or none; anything else stops it for the session and sets the fonts back, `stop_scaling`); observe (`observe_panel`, reads only); the ring their notes go to |
| `ui_census.h` | The game's interface panels as a list (name, kind, rectangle), generated by `eng/gui-census.py` ([ADR 0019](adr/0019-interface-scaling-from-a-census.md)); included by `ui.c` |
| `cfg.c` | `relight.cfg`: switches and numbers, read as `LoaderConfig` reads them (contract files); the list of sizes the loader accepts; `rl_ini_size` for `swkotor.ini` |
| `imports.c` | Finds an import slot by name in a program mapped in memory; `rl_image_size` reads a mapped program's size from its headers, bounds-checked |
| `glwrap.c`, `glwrap.h` | The workaround for Intel's OpenGL driver: installing Relight's `GetProcAddress` in the graphics fix's import slot, and the wrappers for `wglGetProcAddress` and `glProgramStringARB` that hand each fragment program over as a copy with a zero byte added (same length). Portable: the slot, memory and Windows' last error come in through small functions the caller supplies |
| `k1dc.c` | The Windows side of that workaround: `wrap_graphics_fix` right after the fix is loaded (the slot written through `VirtualProtect`, the copy's memory from `VirtualAlloc`), `flush_glwrap` writing its counts to the log |
| `guard.c` | The crash guard's rule, from the previous log |
| `sha256.c` | Fingerprinting |
| `k1dc_pin.h` | The fingerprint of the one file the loader may load |
| `win.h`, `kernel32.def`, `crt.c` | Hand-written declarations and the two functions a compiler may call behind your back, so no SDK and no C runtime are needed |

`loader.c`, `log.c`, `gate.c`, `apply.c`, `interface.c`, `save.c`, `k1dc.c` and `diag.c` talk to Windows.
The others (`sha256.c`, `cfg.c`, `patches.c`, `imports.c`, `guard.c`, `ui.c`, `savefix.c`, `glwrap.c`) are
portable C with unit tests in `native/tests/host_tests.c`; `glwrap.c` also through a simulated end-to-end
run (a made-up graphics fix image, the real slot search and write, a fake `GetProcAddress` and
`wglGetProcAddress`, and a fake driver that ignores the length, as Intel's does). The built loader is about
55 KB and imports exactly nineteen `kernel32.dll` functions; the workaround adds none (it calls Windows'
`GetProcAddress` through the value it found in the fix's slot).

The log, `relight\relight.log` (version 11 in 1.1.0, not released; version 10 in 1.0.0; version 9 in 1.0.0-rc.10, version 8 in 1.0.0-rc.9, version 7 in 1.0.0-rc.8;
`Payload.LoaderFormat` gives the same number as the loader's version in `relight about`), is what `StateReader`
parses. If it cannot be created, the loader releases the gate and applies nothing. In order:

```
relight-loader 11 strikes=N ui=on|off   (ui=off: the crash guard keeps the interface off: the scaler, observe and
                                         the HUD pinning; up to version 10 the HUD pinning)
stopped: <why>                          (then nothing else but "done"; among the reasons:
                                         "this is not the Steam game Relight knows (<what>)", where version 10
                                         adds three <what>: "headers not readable", "odd optional header size",
                                         "odd code section";
                                         "relight\relight.cfg is missing", "... cannot be read (error N)",
                                         and since version 9 "the last start's log could not be read (error N);
                                         nothing is applied this time": a previous log that exists but cannot be
                                         opened or read is not taken for a good start; rare, since a log that
                                         cannot be read can usually not be replaced either, and then nothing
                                         is applied and nothing is logged)
applying t=N                            (before the graphics fix: from here on a crash is a strike; N = ms since load)
k1dc loaded | k1dc refused: ... | k1dc off in relight.cfg   (refused: path too long, file missing or unreadable,
                                         read error, fingerprint mismatch, Windows could not load it, and since
                                         version 9 "file too large": more than 64 MiB is never the fix)
  k1dc nul guard in | k1dc nul guard not in: <why>   (after "k1dc loaded" only; since version 7. <why> is one of
                                         "the fix's image cannot be read", "the fix does not import
                                         GetProcAddress by name", "its GetProcAddress slot is empty",
                                         "its GetProcAddress slot could not be written", and from 1.1 (M10) "its
                                         GetProcAddress slot is not aligned" (a slot not at a multiple of four);
                                         a test build logs "k1dc nul guard off (test build)".
                                         Version 10, after "k1dc nul guard in" and only if it happened:
                                         "k1dc nul guard: the protection of the fix's import page could not be
                                         put back": the workaround is in, that page stays writable)
gate reached | gate missed              (on every start that changes anything)
gate: the protection of N import slot(s) could not be put back
                                        (version 10, only if it happened: the gate worked, but Windows refused
                                         to give the game's import page its protection back; it stays writable)
memfix applied 4/4 waited=N ms | memfix not applied: ... (the bytes, or "Steam was still unwrapping") | memfix off in relight.cfg
savefix off | savefix not applied: ... | then, once:
  savefix code after the site 0x005DDE32: <160 bytes as hex>
  savefix function 0x006FB7B2: <32 bytes>      savefix function 0x006FB7B2 callers=N
  savefix other function 0x006FA390: <32 bytes> savefix other function 0x006FA390 callers=N
  savefix applied mode=observe|on
wide applied WxH | wide not applied: ... | wide off
ui off                                  (no ui= in effect: none in relight.cfg, or one the size does not take)
ui skipped: a start or session with the interface changed did not end normally; off until 'relight install --ui-scale on' or 'observe' is run
ui not applied: <reason>                (at start: "widescreen is not in", "swkotor.ini does not ask for WxH",
                                         "no memory", "the layout-name call did not go in", "the panel-loaded
                                         call did not go in")
                                        (Versions 8 to 10 wrote "ui retired: ignored" for a ui= line and never
                                         scaled; version 7 and older wrote "ui applied s=2|4" and "uinames
                                         applied". The tool still reads those logs)
hud off in relight.cfg                  (since version 8, with widescreen asked for and hud=0)
hud skipped: ...                        (the crash guard keeps the HUD pinning off until `relight install`)
hud not pinned: <reason>                (at start: "widescreen is not in", "swkotor.ini does not ask for WxH",
                                         "no memory", "the layout-name call did not go in",
                                         "the panel-loaded call did not go in" (new in version 9))
hud hooks in                            (the HUD pinning's two call sites are about to be written)
applying ui                             (version 11, ui=1, 2 or 3: observe's hooks or the scaler's group are about to
                                         go in; from here on a death, or a session without "exit", is the interface's)
hud applied                             (both are in; nothing of the HUD is changed yet)
ui observing                            (version 11, ui=1: observe is in; it changes nothing)
ui applied s=2|3                        (version 11: the scaler is in; then, each all or none:)
  uirows off | uirows context 0x...: <12 bytes> (one per site), uirows applied 16/16
  uifonts off | uifonts not applied: uirows is off | uifonts not applied: the row heights did not go in
            | uifonts not applied: the line-breaker fix did not go in | uiwrap applied, then uifonts applied
gate released held=N ms                 (only after "gate reached")
done

                                        from here on, as the game runs:
applying hud t=N                        (once per start, when a HUD is first changed; N = ms since load. Version 9.
                                         Written within a quarter of a second of that change, and at exit if it is
                                         still missing. Version 8: a bare "applying hud", written with the notes,
                                         up to five seconds late)
hud held                                (version 9: five seconds after that change, if the game is still running)
layout 0xPANEL <name>                   (the notes: every five seconds, as the game loads panels)
  hud control <l>,<t> -> <l>,<t>        (one per moved control, at most 64 in a run)
  hud stretch <l>,<t> -> <l>,<t> <W>x<H>   (version 9: one per stretched control with its new size, at most 8)
hud pinned <layout> <w>x<h> to <W>x<H>: moved=N kept=M stretched=K
                                        (one per HUD load, after its control lines; e.g. mipc28x6 800x600.
                                         Version 8 has no "stretched=")
hud not pinned: <reason>                (when a HUD loads: "the game is not at the configured size", "a control is
                                         not as documented", "implausible number of controls", "memory not readable
                                         or writable", "the HUD panel is not at 0,0 or has an implausible size",
                                         "the set-rectangle function is not as documented; HUD pinning stopped".
                                         From 1.1 (M10) a HUD is pinned whole or put back: "a control changed
                                         while the panel was being moved; every control was put back", and when
                                         something could not be put back "stopped part-way: some controls could
                                         not be put back and stay moved" or "...; HUD pinning stopped, some
                                         controls stay moved"; when it stopped at a control the reason ends with
                                         " (at control N of M)", both counted among the controls it found.
                                         Version 10 wrote "stopped after some controls were
                                         moved: the panel can no longer be written" for a HUD left half pinned;
                                         up to version 9 that case read "memory not readable or writable")
panel 0xPANEL <name> l,t,w,h controls=N scaled | left: <why>
                                        (the scaler, version 11, one per panel; "left: the census leaves it
                                         alone". Up to version 7 without the name)
font <name> scaled                      (the scaler: a font enlarged when the game read it)
ui stopped: <why> (panel <name> l,t,w,h controls=N); fonts set back: K
                                        (version 11, at most once a session: the scaler stopped and set K fonts
                                         back. <why>: "its layout is not on the census list", "its rectangle is
                                         not the census's", "a HUD layout the HUD pinning did not take", "the
                                         HUD could not be pinned", "the game is not at the configured size", "a
                                         control is not as documented", "implausible number of controls",
                                         "memory not readable or writable", or a set-rectangle reason as for
                                         the HUD with "scaler stopped")
ui seen <name> 0xPANEL l,t,w,h controls=N flags=0xHH census=<kind>
                                        (version 11, observe: each layout at most twice a session. <kind>: not
                                         listed, menu, popup, main menu, hud, tooltip or left alone, with
                                         " (rectangle differs)" when it is not the census's rectangle)
  ui seen control 0xCONTROL l,t,w,h screen=WxH   (the panel's first control, and the screen size the game's
                                         interface is laid out for)
savefix observed saves= hits= distinct= repeats= changed= refused=   (observe, when it changed)
savefix freed= saves= hits= refused= disarmed=0|1                    (on, when it changed)
k1dc nul guard handed=N calls=N terminated=N passed=N nomem=N missing=N declined=N
                                         (when it changed, and at exit; written by the loader's thread,
                                         never by the game's, under the save fix's log-size rule.
                                         "declined=" is new in version 10 and always last: lookups of
                                         wglGetProcAddress or glProgramStringARB that gave another address
                                         than the first one seen, which are not wrapped; versions 7 to 9
                                         end the line at "missing=N")
notes: limit reached, ... | savefix: log size limit reached, ...     (past 3000 notes or 512 KB of log:
                                         repeating lines stop. "hud pinned" stops only at the size limit;
                                         "applying hud", healthy, exit and the counts at exit never stop)
healthy                                 (30 s after start, if the game is still running)
hud: no HUD layout seen                 (since version 8, at healthy: the pinning went in, no HUD has loaded yet)
hud: a HUD layout was seen; the line that says what became of it was lost
                                        (version 10, at healthy, instead of the line above: a HUD loaded and was
                                         pinned or left, but its "hud pinned" / "hud not pinned:" line will not
                                         come: its note found the note ring full, or the log had no room.
                                         Version 9 wrote "no HUD layout seen" in the first case and nothing in
                                         the second)
exit t=N                                (when the game closes, normally or ended by its runtime after a crash;
                                         first "applying hud" if it is still missing, the notes, and the counts)
```

The HUD lines in the order a start writes them: `hud hooks in` and `hud applied` before `done`; then, when the
game first loads a HUD (in a game, after the main menu), `applying hud`, the `layout` line of that HUD, its
`hud control` and `hud stretch` lines, and `hud pinned`. Version 11 writes no `uinames applied` (version 7 and
older did), although every interface mode uses that call site (group `uinames`).

The crash guard reads the HUD lines in two ways (`guard.c`; [safety.md](safety.md#9-kill-switch-and-crash-guard)).
The older rule: a start that died before `healthy` with `applying hud` in its log counts against the HUD pinning
alone.
The rule new in version 9: `applying hud t=` with no `hud held` after it means the game ended within five seconds of the HUD's first change.
That holds whatever came before, also after `healthy`.
The next start then writes `ui=off` in its first line and `hud skipped: ...`, until `relight install` is run.
Nothing else is switched off and no strike is counted. In version 11 the same step covers the scaler and observe:
a start that died after `applying ui`, or a session with `applying ui` (and `applying t=`) that has no `exit`,
however long after `healthy`, keeps the interface and the HUD pinning off (`ui skipped: ...` and
`hud skipped: ...`), and `verify` says so in those words. A plain `relight install` resets the guard and leaves
the interface off (a note in the plan); `--ui-scale on` or `observe` puts it back (`InstallPlanner.Interface`).

`StateReader` reads a log of up to 2 MB whole; a longer one (an older loader, or something else
at that path) as its first and last megabyte, leaving out the line cut at each seam, so the
first line's `strikes=`, `exit` and the newest save-fix counts are always seen. `verify` reads
`stopped: ... cannot be read (error N)` as its own reason (error 32: another program holds the
file; 5: no access), says when the panel notes stopped at the size limit, and calls the save-fix
counts missing when the size limit was reached and the game did not exit normally. With a log of version 7
and the fix loaded, `verify`'s last-run row says "Intel driver workaround in: N program(s) handed over
terminated" (N from `terminated=`), or names the reason it is not in; a `declined=` count that is not 0 (version 10)
is a worry of its own, "N lookup(s) declined", and keeps doctor's graphics-card row from calling the workaround seen at work. With a log of version 8 or later and
widescreen, it says "HUD pinned to WxH (N element(s) moved)" from the `hud pinned` line, or gives the reason
from `hud not pinned:`. `status --json` and `verify --json` carry the same as `relight.lastRun.hud`, and the
setting as `relight.hud` ([json.md](json.md)). With the interface (version 11): "interface xN with text: P
panel(s) enlarged, L left at original size", or a warning that names the panel the scaler stopped at; observing:
"interface observed: N panel(s) written down ('relight report' collects them)"; a scaler or observe set up in
`relight.cfg` that a log of version 11 does not report is a warning. `status` shows an "Interface" row when the
interface is enlarged or observed, and the HUD row then says "enlarged xN with the interface, and pinned to the
screen edges". An install of 1.0.0-rc.8 left `ui` lines the loader does not take: `status` notes that
`relight.cfg` "has interface settings from an earlier version that the loader does not take", and a plain
`install` removes them with a note.

`relight.cfg` keys acted on, as of version 11: `enabled`, `k1dc`, `memfix`, `width`, `height`, `hud`, `savefix`,
`ui`, `uifonts`, `uirows`. `ui=0` is off; `ui=1` observes (any widescreen size; no HUD needed); `ui=2` or `3` is the
factor, taken only when it is the size's own (2 at 2560x1440 and 2560x1600, 3 at 3840x2160, none at other sizes)
and with `hud=1`; anything else is off. `uifonts` and `uirows` count only with a factor. Version 10 acted on the
first seven only ([ADR 0018](adr/0018-pin-the-hud-retire-interface-scaling.md)); the contract cases in
`tests/contract/cfg` hold both readers to the rules of version 11
([ADR 0019](adr/0019-interface-scaling-from-a-census.md)).

**Call sites.** A site of kind `RL_CALL` is replaced by a jump to a wrapper built at run time:
`pushfd, pushad, cld, push esp, mov eax,<our function>, call eax, add esp,4, popad, popfd`,
then the site's original bytes, then a jump back. Our function gets one pointer, `struct
rl_frame`: the saved registers, with the game's stack right behind. It may read; it changes
nothing there.

`native/diag/` documents a separate build of the same source with one extra step
(`-DRELIGHT_DIAG`), for the save-leak question; since loader version 4 observe mode logs the core
of the same evidence in the normal loader. `eng/native.ps1` builds it apart and checks the
shipped loader does not contain it. Since 1.0.0 that build is not part of a release: it is kept
and compiled, dormant.

`eng/native.ps1` runs the unit tests, cross-builds with clang and lld-link, inspects the result, compares its
SHA-256 with `native/LOADER.lock` and copies it to `artifacts/payload/` (which it empties first, so an older
loader is never picked up). The lock names the LLVM version, 23.1.7. The same fingerprint from another LLVM
version is not expected: such a build is reported as a developer build, and fails where
`RELIGHT_REQUIRE_NATIVE=1` is set. A different fingerprint from the locked version fails until
`pwsh eng/native.ps1 -UpdateLock` records it on purpose. `eng/loader-run.ps1` runs the loader in the stand-in
game, on Windows only. `native/CMakeLists.txt` lets Microsoft's compiler build the same sources in CI as a second
opinion: the loader, its diagnostic and test variants, and the stand-ins. `native.ps1` fails when a C file in
`native/loader` is missing from its own list or from `CMakeLists.txt`. The loader has run in the real game (up to version 11) and
in the self-test kit's stand-in game (up to version 11, with 1.1.0-rc.1) on one PC. In CI on GitHub's Windows machine (since 2026-12-15) the Microsoft build compiles every target and
`eng/loader-run.ps1` runs the loader in the stand-in game (all 50 scenarios, with loader 11, on 2026-12-16).

**The interface census.** `native/loader/ui_census.h` lists the game's interface panels, one row each: the
layout's name, its kind and its rectangle, with the control count in a comment. The interface scaler of
[ADR 0019](adr/0019-interface-scaling-from-a-census.md) touches a panel only when its name and rectangle
match a row. `eng/gui-census.py` (Python 3, standard library only) writes the file from the game's own files:

| Read | For |
|---|---|
| `chitin.key` | where each `.gui` is |
| `data/gui.bif` | the 84 panels the game ships |
| `patch.erf` | its copy of a panel wins over the BIF's (five replaced, two added: 86 rows) |
| `dialog.tlk` | which controls show text: a string reference with text, or text of their own |
| `Override` | listed only: a `.gui` there is a mod's; it is named on stderr and not used |

Kinds: `fade`, `ntscpat` and a panel none of whose controls names a font are left alone; then by name,
`mainmenu*` (800x600), the HUD layouts (`mipc*`, `mi8x6`, `maininterface`) and `tooltip*` (one label); then by
rectangle, full-screen 640x480 menus and popups inside the 640x480 frame; anything else is left alone. Six
panels have no text in the files but name a font (`dialog`, `barkbubble`, `areatransition`, `top`, `credits`,
`splashscreen`): their text is probably set at run time (inferred, not read from the game's code), so they get
their kind like the rest (enlarged fonts in a box of the original size are the rc.8 blank labels); `observe` is
what will show where the game puts them. Only names and numbers derived from the files are committed, never a
byte of them; the tool reads the game folder, refuses an output path inside it, and writes only the header
(and a report, if asked).

```
python3 -I eng/gui-census.py <game folder> --header native/loader/ui_census.h [--report <path.md>]
python3 -I eng/gui-census.py --self-test
```

The self-test needs no game files: it builds made-up KEY, BIF, ERF, `.gui` and TLK files in a temporary folder
and checks the readers, every kind, `patch.erf` winning, a panel at a negative position, every cut-short
prefix of each file and garbage refused with a message (never a traceback), and names longer than 16
characters refused. It is not part of a gate. Run the tool again, and review the header's diff, whenever the
game's interface files change; the header was generated on 2026-12-16 from the Steam game's files.
