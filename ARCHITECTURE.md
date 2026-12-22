# Architecture

The map, on one page. Detail lives in [docs/internals.md](docs/internals.md); the reasons behind
the big choices are in [docs/adr](docs/adr/README.md).

State: version 1.2.0. Everything on this page is built. The tool is checked by unit tests on a
simulated PC, and the native code by unit tests on made-up memory. Both have run on one real PC, a
laptop with Intel Arc graphics and Windows 11, and on no other. What was seen there is in
[docs/testing.md](docs/testing.md#first-run-on-a-real-pc).

After 1.2.0, `main` has loader 14 (not released): a refused put-back of a code page's protection leaves the page
writable instead of taking write away (M15). It is built, checked by host tests on the build machine and by the 64
stand-in scenarios in CI (passed 2026-12-22, run 50943150765); not yet run on a real PC.

The loader of 1.2.0 is version 13. It ran in CI's stand-in game on 2026-12-18 (all 59 scenarios), and the same
day in the real game on that one PC, as the candidate 1.2.0-rc.1
([the PC check of loader 13](docs/testing.md#the-pc-check-of-loader-13)). The loader of 1.1.0 (version 12, without
interface scaling) ran there on 2026-12-17 as the candidate 1.1.0-rc.2 (one start stayed black once, see
[known issues](docs/known-issues.md#movies-are-black-with-widescreen)). The loader of 1.0.0
(version 10) ran there with 1.0.0-rc.11 (2026-12-15), the candidate that became 1.0.0.

## What it is

Two things that ship together:

1. **`relight`**, a portable console tool (C#, .NET 10) that inspects the game install and
   installs, verifies and removes the mod.
2. **Native code** (C, 32-bit) that runs inside the game and applies the fixes in memory: one
   small loader, `native/loader`, built as `binkw32.dll` (about 50 KB). It forwards the game's
   video calls, loads the pinned graphics fix (with a workaround for Intel's OpenGL driver), and
   applies the crash guards, widescreen, the HUD pinning and the experimental save fix. It has no
   interface scaler: one was tried, failed in the real game, and is removed in loader 12
   ([ADR 0020](docs/adr/0020-interface-scaling-removed.md)).

The tool carries the loader and one pinned third-party file (Synchro's graphics fix) inside itself.

## Hard constraints

- The Steam exe is never changed on disk. All fixes are applied in memory.
- No network code, no administrator rights, nothing written outside the game folder, the user's
  own registry hive and Relight's data folder.
- Refuse on unknown state: an exe that is not a known build is never touched.
- Nothing changes before the plan was shown and confirmed; every change is journalled and undoable.
- At every instant the game can start: its video library is replaced last and put back first.
- Inside the game: all or nothing per group, one pinned file, every outcome in a log, no thread
  ever paused from outside, a size only from a short list.
- A size or refresh rate is written to the game's settings only if the screen offers it.
- Everything builds and tests on macOS; the game itself needs Windows.
- No game files, and no real game bytes, in the repository.

## The pieces

```
                         ┌────────────────────────────────────────────┐
  you type a command ──► │ Relight.Cli                                │
                         │  Program.cs      wires the real machine in │
                         │  RelightApp.cs   commands + services       │
                         │  Terminal/       all drawing (Spectre)     │
                         │  Output/         --json (docs/json.md)     │
                         │  ChangeFlow.cs   plan, show, ask, apply    │
                         │  ReportWriter.cs the report zip            │
                         └───────────────┬────────────────────────────┘
                                         │ calls
                                         ▼
                         ┌────────────────────────────────────────────┐
                         │ Relight.Core     no OS, no console         │
                         │  Games/    profile, locator, inspector     │
                         │  Changes/  journal, two planners, engine   │
                         │  Doctor/   health checks                   │
                         │  Reports/  what goes into a report zip     │
                         │  About/    credits                         │
                         │  Ports/    what Core needs from outside    │
                         └───────────────▲────────────────────────────┘
                                         │ implement the ports
              ┌──────────────────────────┴───────────────┐
              │ Relight.Infrastructure                   │ Relight.Infrastructure.Windows
              │  environment, log, payload, lock, sims   │  registry, process list, process token,
              │                                          │  screen modes, event logs (read only),
              │                                          │  game launcher, folder identity, console mode
              └──────────────────────────────────────────┘
```

Dependencies point inwards only: Cli -> Core <- Infrastructure. Core references no other Relight
project. `tests/Relight.Core.Tests/ArchitectureTests.cs` fails the build if that changes.

## How one command runs

```
relight doctor
   │
   ├─ GameLocator      --game-dir, or Steam: registry -> libraryfolders.vdf -> appmanifest_32370.acf
   ├─ GameInspector    hash the exe, match a known build, look for other mods, read swkotor.ini
   │                   and one registry value  ──►  GameState (an immutable snapshot)
   ├─ DoctorRunner     each IDoctorCheck looks at the snapshot  ──►  DoctorReport
   └─ DoctorView       draws it (or JsonOutput prints it)       ──►  exit code
```

Commands never read the disk themselves: they ask for a `GameState` and work from that.

## How a change runs

```
relight install
   │
   ├─ GameInspector    ──►  GameState (now including what binkw32.dll is and Relight's own state)
   ├─ InstallPlanner   refusals, or a Journal: every step with its before and after
   ├─ ChangeFlow       show the plan ──► ask ──► lock ──► plan again (stop if anything moved)
   └─ ChangeEngine     backups ──► journal on disk ──► steps (staged, flushed, read back, swapped)
                       the loader over binkw32.dll LAST   ──►  journal "installed"

relight uninstall | restore   the same path, with RemovalPlanner instead of InstallPlanner and
                              ChangeEngine.Remove (the video library back FIRST); with --purge,
                              ChangeEngine.Purge then removes Relight's record and logs

relight report                GameInspector ──► ReportBuilder (reads the logs, the record and
                              Windows' crash record, replaces user, home and PC names)
                              ──► ReportWriter (one zip; nothing is sent)

relight run                   GameInspector (refuse unless installed and whole)
                              ──► with --resolution and another size: InstallPlanner (the size
                                  alone) ──► ChangeFlow ──► ChangeEngine, as install
                              ──► IGameLauncher (steam://rungameid/32370, or the exe of a
                              --game-dir copy) ──► wait for the process to appear and to be
                              gone ten polls in a row ──► Verifier

any command, anything unexpected   RelightApp.RunAsync catches it once: one sentence, exit 70,
                                   CrashFile writes logs\crash-<time>.txt (names replaced)

then, each time the game starts:
   Windows loads binkw32.dll (ours) ──► video calls are forwarded to relight_bink.dll
        ├─ DllEntry: read relight.cfg (as Core's LoaderConfig does: tests/contract/cfg);
        │            on every start that changes anything, set the START GATE
        │            (a few of the game's Windows import slots point at our wrappers)
        └─ one thread: open the log (none: release the gate, apply nothing)
                       ──► crash guard ──► check the game ──► load the pinned fix
                           ──► point the fix's GetProcAddress slot at ours (its fragment
                               programs then reach the driver with a zero byte at the end)
                       ──► wait: the game's first own call is held at the gate
                           (or, when the gate is missed, until Steam has unwrapped the code)
                       ──► patch groups, each all or none: crash guards, widescreen,
                           with widescreen the HUD pinning, whose two hooks the game
                           then calls itself when it loads a panel; and (opt-in) the save fix, whose handler
                           the game calls each time it writes part of a save
                       ──► release the gate ──► relight\relight.log
                           (read back by status, doctor, verify)
```

## The loader's files

| File | Holds |
|---|---|
| `loader.c`, `loader.h` | The entry point and the one thread: the order of everything |
| `log.c` | `relight\relight.log` |
| `gate.c` | The start gate |
| `apply.c` | Checking and writing a patch group, all or none |
| `interface.c` | Switching the HUD pinning on; writing its notes to the log |
| `save.c` | Switching the save fix on; the evidence it logs once; the call into the game's `free`; flushing its counts |
| `k1dc.c` | The workaround for Intel's OpenGL driver, Windows side: writing the graphics fix's `GetProcAddress` slot after loading it; flushing the counts |
| `diag.c` | Only in the separate diagnostic build (compiled by the gates; not part of a release since 1.0.0) |
| `patches.c`, `ui.c`, `savefix.c`, `glwrap.c`, `cfg.c`, `guard.c`, `imports.c`, `sha256.c`, `crt.c` | The portable parts: the patch groups as data (the crash guards, widescreen, the HUD's two hooks and `savefix`), what the game calls, the save fix's decisions, the wrappers of the workaround for Intel's driver, the settings file and the ini size, the crash guard's rule, import lookup and image size, fingerprinting, two compiler helpers. Unit-tested on the build machine (`glwrap.c` also in a simulated end-to-end run against a fake driver) |

The loader that ships is the one recorded in `native/LOADER.lock` (its SHA-256 and the LLVM
version that produces it). A loader change needs `pwsh eng/native.ps1 -UpdateLock` and a reason
in the commit message.

## Where do I put...?

| Thing | Where | How |
|---|---|---|
| A new command | a builder in `src/Relight.Cli/Commands.cs`, added in `RelightApp.cs`, + a view in `Terminal/` | test first |
| A new health check | `src/Relight.Core/Doctor/Checks.cs`, registered in `RelightApp.BuildServices` | a warning or failure carries advice (a test checks) |
| A new exe build or mod signature | `src/Relight.Core/Profiles/kotor1-steam.json` | data only; add a test |
| A new engine patch | a site in a group in `native/loader/patches.c`, with a unit test of its bytes | all-or-nothing per group |
| Code the game should call | a call site in `patches.c` and a function in its own portable file (`ui.c`, `savefix.c`), with unit tests of every refusal against made-up memory | ADR 0014, ADR 0016 |
| A new key in `relight.cfg`, or a change to how it is read | `native/loader/cfg.c` and `src/Relight.Core/Changes/LoaderConfig.cs` together, with a case in `tests/contract/cfg` | both test suites read the case |
| Something that touches Windows | a port in `Core/Ports`, an adapter in `Infrastructure.Windows`, a fake in `tests/Relight.TestKit` | |
| Colours, symbols | `src/Relight.Cli/Terminal/Theme.cs` only | |
| A command that changes something | as above, through a planner in `Core/Changes` (`InstallPlanner`, `RemovalPlanner`), `ChangeFlow` and `ChangeEngine`; new steps are `JournalOp`s | never write any other way |
| Something a bug report should contain | `src/Relight.Core/Reports/ReportBuilder.cs` | everything goes through `Redactor` |
| Code that runs inside the game | `native/loader` (portable logic in its own file, with a unit test) | |
| A file we ship but did not write | `third_party/<name>/` with a manifest | ADR 0011 |
| A decision that is expensive to undo | `docs/adr/NNNN-title.md` | from `docs/adr/template.md` |

## Testing in one paragraph

Core and the command line are tested in-process against `FakeGame`, a pretend PC in memory with a
synthetic exe. `tests/Relight.E2E` runs the built program as a process against the same pretend PC
written to a temp folder, and whole install-to-purge lifecycles as real processes on a real disk
(through `tests/Relight.E2E.Host`). Output is pinned by text snapshots. Changes are tested by
crashing the engine at every step and demanding a byte-identical PC after undo, and by a seeded
test over 150 random PCs, each installed and taken out by restore and again by a plain uninstall, and 150 more
whose install is cut off at a random step. The tool and the loader read the same contract
files for `relight.cfg`.

The loader's logic is unit-tested on the build machine, and the built DLL is inspected; running it
needs Windows. It has run in the real game and in the self-test kit's stand-in game on one PC (the
kit is a developer tool, not part of a release). The larger stand-in suite, `eng/loader-run.ps1`,
runs in CI on GitHub's Windows machine, in the stand-in game only. It first ran there on
2026-12-15; all 50 scenarios of loader 11 passed on 2026-12-16, and all 54 of loader 12 on
2026-12-17, all 59 of loader 13 on 2026-12-18 (the run of pull request #23), and all 64 of loader 14 on 2026-12-22
(run 50943150765). Seven fuzz targets run in CI's `native-host` job and in `verify-full`. See [docs/testing.md](docs/testing.md).

## Keeping this document true

When a change alters what a box above says, update this file in the same commit. It is
re-read against the code before every release.
