# Testing

How Relight is tested, and the record of what ran where: on the development Mac, in CI on GitHub's machines,
and on a real PC with the real game. Each level runs in one of the gates (`check` before each commit, `verify`
before a pull request is marked ready, `verify-full` before a release).

## Levels

| Level | Project | What it proves | Runs in |
|---|---|---|---|
| Unit | `tests/Relight.Core.Tests` | Parsers, locator, inspector, each doctor check, the layering rules; the change engine (`ChangeTests`), also on a real folder (`RealDiskTests`); the ini editor and the DLL reader (`FileFormatTests`); a way out of every state (`WaysOutTests`); undo on random PCs (`UndoPropertyTests`, below); the shared reading of `relight.cfg` (`ContractTests`) | `check` |
| Command line | `tests/Relight.Cli.Tests` | Real argument parsing and real drawing, in-process, against a fake PC; output pinned by snapshots | `check` |
| First-test script | `eng/first-test-test.ps1` | The parts of `eng/first-test.ps1` that run anywhere, through its `-Stage None` hook: the stage names, the work-folder refusals and marker, which differences after install are install's own, the stage results Finish counts, the Fault Tolerant Heap flag. The stages themselves need Windows and the game | `check` |
| Eng scripts | `eng/scripts-check.ps1` (step `eng scripts`) | Every script in `eng/` parses, and every scenario of `eng/loader-run.ps1` has the shape `Scenario` takes (that suite runs only on Windows, and an apostrophe in a name once joined two scenarios unseen); the step proves it fails on such a list. It also runs `eng/lib-test.ps1`, `eng/tools-test.ps1`, `eng/guides-test.ps1` with `eng/guides.ps1 -Check`, and `eng/docs-check-test.ps1` | `check`, `verify` |
| Signing script | `eng/sign-test.ps1` | `eng/sign.ps1` reads `RELIGHT_SIGN_COMMAND` as a JSON array and starts it as a program with an argument array: the file path is the last argument, and quotes or `$(...)` are never run as PowerShell; anything else is refused. About 3 s, no network | `check` |
| Pre-push guard | `eng/pre-push-test.ps1` | `eng/hooks/pre-push` in temporary repositories: a push to `main`, a secret (one written in a merge too), a path on the internal list, an address that is not a GitHub noreply one, a tag other than `vX.Y.Z` or `vX.Y.Z-rc.N`, or any tag from an automated coding tool's shell (`CLAUDECODE` set) is refused and leaves the remote as it was; a clean push and release or candidate tags from a normal terminal pass; no file of the working tree is run. Also `eng/install-hooks.ps1`: a changed guard or download is not installed. About 30 s; `SKIPPED` without git | `check` |
| End to end | `tests/Relight.E2E` | The built program as a process: exit codes, JSON, stderr, `--version` and the help, and nothing on disk changed (`EndToEndTests`). Whole lifecycles as real processes on a real disk through `tests/Relight.E2E.Host` (`LifecycleTests`): install, options, Steam's file check, repair, removal; a real Ctrl+C during the saves copy; a process killed at eighteen moments of install, uninstall and restore, each finished by a second run; a read-only ini; a path with spaces, accents and length; an unusable data folder; two processes at once. A player's flows on a made-up PC (`SimulatedPc`): first installs with Intel, Intel Arc, AMD or two cards; widescreen and the HUD; repair; uninstall, purge and restore leaving every file byte for byte as before; `run`, `report` and the crash guard's reset; updates over what 1.0.0-rc.8, rc.9 and 1.1.0-rc.1 left, and over 1.1.0 and 1.2.0 (`status`, `verify` and `doctor` in order, the update brings only this build's loader, loader 14, and removal afterwards leaves the PC byte for byte as before); refusals (two Steam libraries, an unreadable record, unknown settings, a cut-off log, folders that cannot be written). 129 tests (82 methods; three run on Windows only) | `verify` |
| Native unit | `native/tests/host_tests.c` via `eng/native.ps1` | The loader's portable parts, on the build machine and in CI's Linux job `native-host`: SHA-256 against the standard's vectors and the pinned file, the config parser against the shared contract files, the ini size reader, the exact stub bytes and jump targets, the widescreen bytes per size, import-table reading on damaged input in exact-size heap copies, the image-size reader, the crash guard's rule (also with the log read in short pieces, and an older loader's `applying ui` still read), old `ui=`, `uifonts=` and `uirows=` lines changing nothing, a fix kind other than width and height building nothing, the HUD handler (made-up panels at 1920x1080, 3840x2160 and 1600x900, the three-column rule against sixteen controls of the game's 1600x1200 layout, every refusal), the save-fix handler against made-up memory with poisoned unreadable parts, the cdecl call thunk, no shared page with the graphics fix, and the workaround for Intel's driver end to end against a fake driver that reads to the first zero byte as Intel's does (without the workaround every compile fails, with it none) | `verify` |
| Native fuzzing | `native/fuzz/*.c` via `eng/fuzz.ps1` | libFuzzer, 25 s per target, every address or undefined-behaviour report fatal. Seven targets (`cfg`, `ini`, `imports`, `guard`, `ui`, `glwrap`, `savefix`): `rl_cfg_parse` always gives a result on the allowed list, `rl_ini_size` and `rl_find_import` never read outside their exact-size input, the crash guard reads a log cut anywhere (short reads, long lines) as it reads it whole and as a plain reference reader does, and the three handlers the game's thread calls: the HUD hooks over pretend memory with a moving unreadable window, one wrapped call of the workaround for Intel's driver (the byte after the text is never read), and the save fix's handler over a pretend heap. Seeded from `tests/contract/cfg`; findings in `artifacts/fuzz/<target>/`. Needs Homebrew's LLVM on the Mac (`SKIPPED` without it) and Ubuntu's clang 18 in CI, where a skip fails (`RELIGHT_REQUIRE_FUZZ=1`). It runs as 64-bit host code, so it says nothing about the 32-bit build beyond the C itself | `verify-full`, CI |
| Native inspection | `eng/native.ps1` | The loader is 32-bit, exports exactly the 85 forwards of `tests/contract/binkw32-exports.txt` (same ordinals) plus its marker, as does the stand-in video library; imports nineteen `kernel32.dll` functions and nothing else; carries the pin and its version (14); has no floating-point instruction; links to the same bytes twice; and is the one in `native/LOADER.lock`. The test build without the workaround for Intel's driver is built apart, and the shipped loader does not contain its words | `verify` |
| Loader run | `eng/loader-run.ps1` | The loader inside a stand-in game, 64 scenarios ([below](#the-stand-in-game)). Windows only: it runs in CI on GitHub's Windows machine and prints `skip` on the Mac. Each loader's runs are in [What was tested where](#what-was-tested-where) | `verify` |

Put a test at the lowest level that can prove the thing. A new feature adds at most one end-to-end test.

With `RELIGHT_REQUIRE_NATIVE=1`, as CI sets in its Windows and `native-host` jobs, a skipped native build or
loader run fails instead of skipping, and so do the four .NET tests that read the built loader or the stand-in
video library (`tests/Relight.Core.Tests/NativeBuild.cs`).

Running the stand-in game on the Mac under Wine was tried and dropped: Homebrew's Wine packages fail Apple's
Gatekeeper check. Native code runs on Windows only.

## The fake PC

`FakeGame.Create(options)` (in `tests/Relight.TestKit`) builds, in memory, a Steam folder with its library
list and app manifest, the game folder with a settings file and saves, a registry, a process list and an
environment. Options add trouble: another mod, a running game, a compatibility mode, an unknown exe, a second
Steam library, no Steam at all. `FakeCrashLog` stands in for Windows' crash record, `FakeLauncher` for starting
the game.

`FakeExe.Build` makes the stand-in for `swkotor.exe`: the real file's size, a valid 32-bit PE header with the
documented layout (five sections ending in `.bind` for Steam, four for the unwrapped build), and the documented
original bytes at the places patches look at. It contains no byte of the real game. `FakeGame` teaches a test
profile its fingerprint; the shipped program cannot be taught, so in `EndToEndTests` the fake exe is, correctly,
"Unknown".

`FakeDll` builds small 32-bit DLLs with a real export table (the game's video library, Relight's loader,
another mod's proxy). `FakePayloadStore` is the bundled payload with real fingerprints. `game.Rig()` wires
Core's services to the fake PC the way `RelightApp` wires them to the real one. `game.Snapshot()` is every
file's fingerprint and read-only flag, every folder and the registry, for "nothing changed" and "byte-identical
after undo". `game.SteamVerify()` does what Steam's file check does.

`tests/Relight.E2E.Host` runs the real command line with a test profile, so `LifecycleTests` can install and
remove as real processes; it is never shipped. Three test-only variables put the test kit's
`FaultyFileSystem` around its real disk:

| Variable | Effect |
|---|---|
| `RELIGHT_E2E_TRACE` | Lists every write |
| `RELIGHT_E2E_FAIL_AT=N` | Kills the process with `Environment.FailFast` just before write N |
| `RELIGHT_E2E_HOLD_AT` | Stops at a chosen write until Ctrl+C arrives or a release file appears, so the Ctrl+C and "two at once" tests race at that point, not against the clock |

## Testing changes

Every promise about install and undo is a test:

| Promise | How it is tested |
|---|---|
| Undo is exact | Install, uninstall, compare `Snapshot()` with the one taken before (`ChangeTests`) |
| Undo is exact on any PC | `UndoPropertyTests`: 150 random PCs (ini contents, casing, line ends, BOM, read-only flag, an existing compatibility value, saves or none) with 1 to 3 installs of random options, each taken out once by `restore` and once by a plain uninstall; 150 more with an install cut off at a random step; then purge. Fixed seeds; a failure prints its seed and the difference |
| A crash at any moment is recoverable | The engine calls `Checkpoint` after each step. For each checkpoint the test starts fresh, throws there, builds new services (nothing in memory survives a crash) and undoes or finishes |
| The game can always start | After each simulated crash, `binkw32.dll` is the game's own, or it is the loader and `relight_bink.dll` is the game's own |
| A fault at any write is recoverable | `FaultInjectionTests`: `FaultyFileSystem` and `FaultyRegistry` count every change in a clean run of install, update, uninstall, restore and purge, then make change N fail for every N (a `SimulatedCrash`, or an IOException that stays on that path), with Windows' read-only rules. After each: the game can start, the backups exist while a record does, Relight's files never outlive its record, a held file never ends Done, running the command again ends as a clean run does, and uninstall leaves the PC byte-identical. Cases that fail on a known bug name the finding (`RELIGHT_RUN_KNOWN_FAILING=1` runs them) |
| Every state has a way out | `WaysOutTests.From_every_state_some_command_makes_progress`, plus one test per dead end found (a newer game file, another mod's file, an emptied file, a lost kept original, an unreadable or newer record, two libraries) |
| The exe is never written | Bytes and last-write time before and after |
| Nothing happens without a yes | `BehaviourTests`: eight ways of not saying yes, each leaving the snapshot equal |

`RealDiskTests` and `LifecycleTests` repeat the core of this on a real temporary folder, because the in-memory
disk is forgiving about flushing, renaming over a file, read-only flags and signals.

## The contract between the loader and the tool

The loader (C) and the tool (C#) both read `relight\relight.cfg`. The 40 cases in `tests/contract/cfg` are read
by both test suites (`ContractTests` and `host_tests.c`), each listing the folder, and each case says what is in
effect once the loader has read it. They include old interface lines both readers ignore, a BOM, Unix line
ends, leading zeros, keys that only start like a real key, the last value winning, a line without `=`, files
longer than 512 and 4096 bytes, a setting cut at byte 4096, and trailing spaces. Both sides also generate the
same 10,000 made-up files and must read them to the SHA-256 in `random-digest.txt`. See
[tests/contract/README.md](../tests/contract/README.md).

## The stand-in game

`native/testgame/fakegame.c` builds `fakegame.exe`, which looks like the Steam build to the loader (loaded at
`0x00400000`, five sections, one called `.bind`, image size `0x4C3000`). It starts as the Steam build does: its
entry point in `.bind` plays Steam's wrapper (calling Windows functions the start gate watches), then
"unwraps" the game, and only then runs the game's own code, whose first act is the call the gate holds. The
places the crash guards patch are empty at start and get the original bytes 300 ms later, each inside a tiny
callable function. After the loader has had time to work, the exe calls those functions and checks what they
do.

It also has a real-shaped size check at `0x005F0C60` for widescreen, a pretend panel that is not a HUD
(`inventory`, left alone), a pretend HUD panel with a control in the middle and one that reaches across, a
pretend "write one resource" function for the save fix, and a pretend `free()` at `0x006FB7B2` with sixty
callers. In the save-fix modes it runs the save fix's wrapper with the carry and direction flags set and the
last error changed by the pretend `free()`; both must come back as the game had them.

Beside it sit a stand-in video library, a stand-in graphics fix and a stand-in OpenGL library (`fakegl`). The
stand-in fix leaves a file behind when loaded and, like the real one, looks up `wglGetProcAddress` and then
`glProgramStringARB` through its `GetProcAddress` import, and hands over fragment programs with a length, no
zero byte and junk after. The stand-in OpenGL library has two drawing contexts and checks that each program
arrives with a zero byte after its end.

```
 eng/native.ps1  ──►  native/build/selftest/
                        fakegame.exe          the stand-in game
                        binkw32.dll           the loader (pinned to the stand-in fix)
                        relight_bink.dll      stand-in video library
                        relight\*.asi, .cfg   stand-in fix, settings

 eng/loader-run.ps1 runs it in 64 scenarios (loader 14), among them:
   everything on                 -> fix loaded, the workaround for Intel's driver in, four guards in
   the fix compiling programs    -> contexts A, B, A: each program arrives with its zero byte
   the fix taking its fallback   -> glProgramStringARB looked up through GetProcAddress: the same
   the test build without the workaround, a driver that ignores the length
                                 -> the stand-in driver reports the errors (the test can fail)
   enabled=0 / no config         -> game untouched
   fix file changed / missing    -> not loaded, guards still in
   memfix=0                      -> fix loaded, code untouched
   the log breaks after line one -> "applying" written, then nothing loaded or changed (test loaders only)
   the log fails at line one     -> nothing loaded or changed (test loaders only)
   code pages refused back       -> the page left writable and said in the log, the guards work (test loaders only)
   a write fails at a guard      -> the guards before it put back, the game untouched (test loaders only)
   headers not the Steam build's -> stopped, the reason said, nothing applied (four reasons)
   one site one byte off         -> none of the four guards go in
   guards, Steam still unwrapping -> pages writable and not executable while a last pass rewrites
                                    them: the guards go in only at the gate
   widescreen on                 -> gate reached, size check changed, guards in
   widescreen on, game "late"    -> gate missed, guards in, size check untouched, said plainly
   a size not on the list        -> ignored
   last start died / two died    -> nothing applied / stays off
   its log kept / not kept       -> relight.died.log: the log byte for byte, or why not (read-only, a locked range)
   last start ended well         -> count cleared
   exit 3 s after applying       -> past the gate a start that died; before it (Steam relaunch)
                                    or 20 s after -> a close
   HUD pinning on                -> a pretend HUD panel (mipc28x6): its right and bottom controls moved,
                                    the middle one by half, the one that reaches across stretched,
                                    the others kept; "applying hud" and a "hud pinned" line in the log
   a relight.cfg of 1.1.0-rc.1   -> its ui=2, uifonts=1, uirows=1 ignored, the HUD pinned at 2560x1440
   a loader 11 log, died with the scaler in
                                 -> ui=off: "hud skipped:", the HUD stays off, the rest goes in
   save fix observing            -> evidence logged, counts kept, nothing freed
   save fix on                   -> each buffer freed once, what is not a buffer left alone
   save fix not asked / savefix=7 -> the site untouched
   save site one byte off / free() with 49 callers -> the save fix stays out
   applying before the graphics fix, a cfg with a BOM, a cfg held open by an editor,
   a read-only log                -> as the loader's rules say
   a cfg held shut (no sharing)  -> stopped: cannot be read (error 32), nothing applied
```

`eng/loader-run.ps1` runs on Windows only, in CI on GitHub's Windows machine; never on the development Mac.

**The self-test kit (a developer tool).** The same folder can be packed as a kit and run on a Windows PC
without the game. It is not part of a release: antivirus scanners flag its stand-in game more than any other
file (16 of 69 engines on VirusTotal, 2026-12-15, because it imitates the layout of the Steam game's exe), and a
player does not need it ([security.md](security.md#what-antivirus-scanners-say-about-relight)). The gates still
build and check it on every run.

- Build it: `pwsh eng/pack.ps1 -SelfTest`. Besides the release files it writes
  `artifacts/selftest/relight-selftest-<version>-win-x86.zip`. Nothing in `artifacts/selftest` is published.
- Run it: copy the zip to a Windows PC, unzip it anywhere outside the game folder, and double-click
  `run-all.cmd`. Five tests, one PASS or FAIL line each (test 3, `run-selftest-hud.cmd`, is the HUD pinning;
  test 5, `run-selftest-gl.cmd`, the workaround for Intel's driver). It touches nothing outside its own folder.
  An antivirus program on that PC may flag the stand-in files.
- The five tests are a small part of what the 64 scenarios cover. Every run of the kit on the real PC passed
  ([What was tested where](#what-was-tested-where)).

## Snapshots

`tests/Relight.Cli.Tests/snapshots/*.txt` hold what each command prints. When output changes, the test fails
and writes `name.received.txt` next to the snapshot.

1. Compare the two files line by line.
2. If the change is intended: `RELIGHT_ACCEPT_SNAPSHOTS=1 dotnet test --project tests/Relight.Cli.Tests`
3. Commit the updated `.txt` with the code change.

`check` and `verify` fail before any test runs when `RELIGHT_ACCEPT_SNAPSHOTS` is set, because with it every
snapshot test passes by overwriting. `*.received.txt` files are git-ignored and fail `check` if left behind.
Snapshots are the same on every OS: the fake disk's root is shown as `{PC}`, slashes are forward, trailing
spaces are trimmed.

## Screenshots

`docs/screens/*.tape` are scripts for [VHS](https://github.com/charmbracelet/vhs): each types a command into a
terminal and saves a PNG. `pwsh eng/screens.ps1` renders them all. The command they run is
`tests/Relight.Screens`, the shipped drawing code pointed at a fake PC, so screenshots show a healthy game
without needing one. Look at each PNG before committing. Screenshots are for people; regressions are caught by
the text snapshots.

Each window is sized to its text with `Set Columns` and `Set Rows`. The tool draws at 100 columns and its
longest lines (paths in the data folder) need about 116, so the command screens are 117 columns wide; the start
screen is 96 columns with a larger font. Rows are the lines the screen uses plus one blank line under the last
prompt, so a change in what the tool prints can need a new `Rows` value: a screenshot must start at its command
line. The window sits in a 24-pixel margin of `#161b22`, the grey of GitHub's dark theme (VHS cannot make a
margin transparent). `eng/screens.ps1` fails a PNG that carries a text, EXIF or time chunk.

## Coverage

`verify` measures line coverage of the shipped assemblies' hand-written code and fails below 88%. Code the
source generators write (regular expressions, JSON, calls into Windows) is left out. Raise the floor as it
becomes true; lower it only with a reason in the commit message.

## Proving a gate

A new gate, check or guard rule is not trusted until it has been seen to fail. Each piece of work lists the
deliberate failures to try, for example a `Console.WriteLine` in Core, a changed snapshot, an edit to a lock
file, a jump distance off by one, an extra import, the loader swapped in before the original is kept, the
confirmation rule dropped, one wrong original byte at the save site, or a planted user name for the leak gate.

## What cannot be tested here

The development Mac cannot run anything that needs Windows. CI's Windows job covers part of it: it runs the
loader inside a process (`eng/loader-run.ps1`, in the stand-in game) and the Windows-only tests of the tool's
adapters (`RealLinkTests`, `RealJunctionTests`, `RealConsoleEscapesTests`, `RealRegistryValueTests`, `WindowsAdapterTests`,
`WindowsConsoleTests`).

What needs the real game, Steam, a real graphics driver, Windows' event logs or Microsoft Defender is checked
only on a real PC, by [the walk below](#first-run-on-a-real-pc): the loader in the real game, the refusal of an
elevated run, the compatibility-mode step, `relight run` starting the game, the reading of Windows' crash record,
and the stages of `first-test.ps1`. One real PC has run each release so far
([What was tested where](#what-was-tested-where)).

## What was tested where

**Now (2026-12-22).** The latest release, 1.3.0, ships loader 14. It ran in CI's stand-in game (all 64 scenarios) and,
as the candidate 1.3.0-rc.1, in the real game on the one test PC on 2026-12-22 ([the PC check of loader
14](#the-pc-check-of-loader-14)). The only walk in full was of 1.1.0-rc.1 (loader 11) on 2026-12-16.

The real PC is always the same one: the maintainer's laptop with Intel Arc graphics (`doctor` names it "Intel(R)
Arc(TM) 140V GPU (8GB)", Intel driver 32.0.101.8991), Windows 11, the Steam game, a 1920x1200 panel, a 4K
monitor (the desktop at 3840x2160 60 Hz) and a 16:9 monitor. Results on it are by the maintainer's account and
the report zips of the day. CI is GitHub's Windows and Linux machines, with the stand-in game, never the real
one.

Newest first:

| Date | Where | What ran | What it shows |
|---|---|---|---|
| 2026-12-22 | Real PC | `relight --version` from the zip of the 1.3.0 release (the draft, before it was published) | It starts and names 1.3.0 |
| 2026-12-22 | Development Mac | The published `relight-1.3.0-win-x64.zip`, downloaded without signing in: `SHA256SUMS.txt`, the build attestation | The zip that was scanned, built from the tagged commit |
| 2026-12-22 | Real PC | [The PC check of loader 14](#the-pc-check-of-loader-14), with 1.3.0-rc.1 | Every step as written; no black start |
| 2026-12-22 | CI, Windows | `eng/loader-run.ps1` with loader 14: all 64 scenarios (run 50943150765, and again in the release runs of 1.3.0-rc.1, 51042014529, and 1.3.0, 51065207564). Before the fix, loader 13 failed the five new ones as planned (run 50912275709) | Loader 14 in the stand-in game |
| 2026-12-22 | Development Mac | `pwsh eng/verify.ps1`: unit and command-line tests, 129 end-to-end tests on a simulated PC (three Windows-only, skipped), the loader's host tests with the address and undefined-behaviour checkers, the contract cases (both readers to the same digest), the cross-built loader 14 equal to `native/LOADER.lock` | Checked by unit tests on a simulated PC |
| 2026-12-18 | Real PC | The released `relight-1.2.0-win-x64.zip`, as downloaded from GitHub | It checked out |
| 2026-12-18 | Real PC | [The PC check of loader 13](#the-pc-check-of-loader-13), with 1.2.0-rc.1 | Every step as written; no black start |
| 2026-12-18 | CI, Windows | `eng/loader-run.ps1` with loader 13: all 59 scenarios (run 50369265580) | Loader 13 in the stand-in game |
| 2026-12-17 | Real PC | [The PC check of loader 12](#the-pc-check-of-loader-12), with 1.1.0-rc.2 | Every section passed; one black first start |
| 2026-12-17 | CI, Windows (first runs once the repository was public) | `eng/loader-run.ps1` with loader 12: 48 scenarios on `main` (run 50046920980) and all 54 of the change (run 50048396346); the Windows-only tests; Microsoft's compiler | Loader 12 in the stand-in game, every refusal scenario included. The loader 12 changes of 2026-12-16 reached CI only here: the Actions minutes ran out on 2026-12-16 and the repository became public on 2026-12-17 |
| 2026-12-16 | Real PC | The walk in full of 1.1.0-rc.1 (loader 11): see the next table | Everything but interface scaling as written |
| 2026-12-16 | CI, Windows | `eng/loader-run.ps1` with loader 11: all 50 scenarios (runs 49845606506 and 49852551613); Microsoft's compiler | Loader 11 in the stand-in game |
| 2026-12-16 | CI, Windows | The six scenarios added that day (run 49799360848): a previous log another program holds (error 32) or has partly locked (error 33); a graphics-fix file over 64 MiB and one of exactly 64 MiB; a late game without widescreen (gate reached) and one later than the wait limit (gate missed). `msvc-compiles` read the version resource of the loader Microsoft's compiler built as `version.rc` says, and refused the stand-in library's, which has none | All passed |
| 2026-12-15 | Real PC | 1.0.0-rc.10, then 1.0.0-rc.11 (the code of 1.0.0, loader 10): `uninstall` and `status` on the Steam install, then install and play at 2560x1440 and 1920x1200 | The three-column HUD rule: the combat queue whole in the middle, the target arrows at the screen's edges. After uninstall, `status` named the video library as the game's own (recognition by export table, first time on a real PC). Saving and loading; `verify` and `doctor` green; `report` made |
| 2026-12-15 | CI, Windows | `eng/loader-run.ps1`: 41 scenarios (runs 49560710607 and 49611853690), among them two refusals play cannot trigger (a log that cannot be created, a missed start gate with widescreen on); the CI and release workflows, the release run of v1.0.0; Microsoft's compiler (`msvc-compiles`) | All passed; the stand-in game |
| 2026-12-14 | Real PC | 1.0.0-rc.9: the self-test kit, widescreen at 2560x1440, the HUD pinning (its first rule, two halves) | Five PASS. The gate reached at 2560x1440. HUD pinned at 1920x1080, 1920x1200 and 2560x1440, 67 elements moved, through loads, combat and dialogue; one flaw, the combat queue's icon alone at the right edge |
| 2026-12-14 | Real PC | 1.0.0-rc.8: stage A (steps 11 to 18), stage B at 1920x1080, 1920x1200 and 3840x2160, the saving routine (points 1 to 9) | No crash; the fix's lighting back; 67 programs per drawing context handed over terminated; `verify` and `doctor` green; the start gate reached and widescreen in place; saving and loading, also an old save from Steam Cloud; high graphics settings (8x anti-aliasing among them) fine. The saving routine again with 1.0.0-rc.9 |
| 2026-12-13 | Real PC | 1.0.0-rc.5: stage 1 on a copy, then the Steam install | Stage 1: install, verify and a byte-exact restore on the copy; `first-test.ps1` Prepare, Check and Finish ok. Every start with Relight's changes crashed and widescreen failed (fixed in 1.0.0-rc.7); the crash guard counted a real crash and kept everything out of the next start |
| 2026-12-13 | Real PC | The first PC test, of a candidate before 1.0.0-rc.5 | Install refused the Steam game's own `binkw32.dll`: the loader forwarded 59 of its 85 functions (fixed in 1.0.0-rc.5) |
| **Not yet** | | AMD, NVIDIA, older Intel graphics, Windows 10, other mods | [Not yet verified](#not-yet-verified) |

**The walk of 1.1.0-rc.1 (2026-12-16).** Its record is the report zips and the PowerShell transcript of that
day, and the maintainer's word for the steps they do not show.

| Part of the walk | Result |
|---|---|
| Stage 0, the self-test kit | All six tests of that candidate PASS, 282 checks (the sixth, the interface scaler's, is gone with loader 12) |
| Stage 1, the first test on a copy | Prepare, Check and Finish ok |
| Stage A and B | `doctor`; install at 2560x1440 and 1920x1200; all seven sizes offered and fine on the laptop's 16:10 screen and on a 16:9 monitor; `run`, `verify`, `report`; a direct start of `swkotor.exe` without Steam |
| Stage C, the HUD | Pinned, 67 elements moved, 3 stretched |
| The save fix | Observe over three saves, then on for three sessions ([results below](#questions-only-this-test-can-answer)) |
| Taking it out | `relight uninstall` on the Steam install put the game's own `binkw32.dll` back, removed every file and setting it had added and the logs the game wrote, and kept the seven saves copies |
| Interface scaling (removed since) | Observe held; `on` failed ([below](#questions-only-this-test-can-answer)) |
| By the maintainer's account only (no separate result in that day's report zips) | Step 12a (the refusal of an elevated run), steps 20 and 21 (`enabled=0`, Steam's file check), the memory check of the saving routine, steps 27, 29 and 30 (Alt-Tab, two screens, movies), steps 31 to 34 (the crash guard by hand), steps 44 and 45 (`--hud original`, 1920x1080 on a 4K screen; the transcript shows `--hud original` refused together with that candidate's interface scaling) |

### The PC check of loader 14

On 2026-12-22 the maintainer walked a shortened check with the candidate 1.3.0-rc.1 (the draft pre-release of the tag
`v1.3.0-rc.1`, scanned clean on VirusTotal): the self-test kit; an update over the installed 1.2.0 without
uninstalling it; widescreen and the HUD with a fight, saving and loading; the save fix observing; `verify` and
`report`; the crash guard (a start ended from Task Manager, then one without the changes) and `relight.died.log`;
uninstall; a fresh install and its first start; Steam's "Verify integrity of game files", after which `status` said the
game's own video library was back and `install` repaired it; `doctor` in an administrator terminal, which refused.
Every step went as written, by the maintainer's account. Windows' Administrator protection was on: the elevated terminal was
recognised and refused all the same.

Left out, because nothing in them changed since 1.2.0: the legacy console, `first-test.ps1` under Windows PowerShell
5.1 and the guides' crash-dump steps. Loader 14's one change, a page Windows refuses to put back, cannot be caused in
the real game; it is seen in CI's stand-in game only.

### The PC check of loader 13

On 2026-12-18 the maintainer walked a shortened check with the candidate 1.2.0-rc.1 (the draft pre-release of
the tag `v1.2.0-rc.1`, scanned clean on VirusTotal): an update over the installed 1.1.0, a fresh install,
widescreen and the HUD with a save, the save fix observing, the crash guard and `relight.died.log`, the legacy
console, `doctor` in an administrator terminal, `first-test.ps1` under Windows PowerShell 5.1, the guides'
crash-dump steps, the self-test kit, `report`, and uninstall.

Every step went as written, by the maintainer's account; few reports were kept. The one `relight report` we read
(20:12 UTC) shows loader 13's timed lines (`applying t=`, `k1dc t=`, `gate t=`, `alive t=` about every 5 s,
`exit t=`), a session that reached `healthy` with the HUD pinned at 1920x1200, that session's logs moved into
`kept-logs\` by the uninstall, and Windows' record of the hang of 2026-12-17 read as "not responding ... 24.6 s"
after its start. It also showed `verify` still warning about that hang after later starts closed normally before
`healthy`; 1.2.0 counts an orderly close after ten seconds as a good start too. Whether Administrator protection
was on is not on record.

### The PC check of loader 12

On 2026-12-17, after the first green public CI run, the maintainer walked a 30-minute shortened check with the
candidate 1.1.0-rc.2 (loader 12, the loader 1.1.0 ships, SHA-256 `03140DFA...6541F58`). Every section passed, by
the maintainer's account:

- the self-test kit: five PASS;
- a fresh install, after 1.1.0-rc.1 had been uninstalled with its own exe;
- widescreen and the HUD pinned at two sizes, with a fight and saving and loading. `verify` showed (photos):
  "Graphics fix loaded; Intel driver workaround in: 134 program(s) handed over ...; widescreen 2560x1440 in
  place; HUD pinned to 2560x1440 (67 element(s) ...)", the graphics fix reported "hooks installed=28/28", and
  "The install is whole";
- the save fix observing;
- the crash guard: a start ended from Task Manager, then a start without Steam ran without the changes;
- plain output in the legacy console;
- `doctor` in an administrator terminal refused with "Not run as administrator";
- `report`, and `uninstall`.

Not walked: the guides' optional crash-dump steps (only `doctor` ran elevated) and `first-test.ps1` under Windows
PowerShell 5.1. Whether Administrator protection was on was not noted.

One problem, once: the very first start after the fresh install played movies and music but the screen stayed
black, and the game was ended. The crash guard counted it as a start that died and ran the next start without
Relight's changes, as designed. After `uninstall` and a new `install` every start was normal at the same
settings. The loader's log of that start was lost (uninstall removes it, and the next start had written over
it). Windows' own records, read on 2026-12-18, show an "Application Hang" for `swkotor.exe` 25 seconds after it
started: the window stopped answering while the sound went on. The cause is not proven. Both the game's own
black screen around the switch of screen mode for movies, which Relight does not touch, and the graphics fix
stalling while it takes over how pictures are shown fit
([known issues](known-issues.md#movies-are-black-with-widescreen)).

## Not yet verified

Verified so far:

- On the build machine, by the gates: the unit tests, 129 end-to-end tests, seven fuzz targets and the
  contract cases.
- In CI's stand-in game: all 64 scenarios of loader 14.
- In the real game, on one PC: what [What was tested where](#what-was-tested-where) lists.

Left this list since it began, each by the run named in that table: the loader's refusal paths play cannot
trigger (the 41 scenarios of 2026-12-15, the six of 2026-12-16); the version resource as Windows reads it
(2026-12-16); loader 12 in the real game, the legacy console's plain output and the refusal of an elevated
`doctor` (2026-12-17); `first-test.ps1` under Windows PowerShell 5.1 and the guides' crash-dump steps
(2026-12-18); a log whose very first line fails, and the putting back after a failed write, now stand-in
scenarios (2026-12-22, run 50943150765); the refusal of an elevated `doctor` with Windows' Administrator protection on
(2026-12-22, the PC check of loader 14).

Still open:

| What | Why not yet | How it will be verified |
|---|---|---|
| Four rare paths on Windows that no test reaches: a patch across a page boundary; the "Steam still unwrapping" refusals; the failure branches of switching the HUD pinning on (`apply_interface`); a negative number in `log_signed` | Neither a stand-in scenario nor the host tests can set them up | Not planned; a public limit. Each is small and reviewed by hand |
| In `first-test.ps1`: a Steam folder reached through a junction, on a real PC | `first-test-test.ps1` covers it with a real junction in CI (2026-12-17); nobody has set a PC up for it | A junction by hand on a PC |
| AMD and NVIDIA graphics; older Intel graphics (not Arc); Windows 10; other mods next to Relight | The project has one test PC | Players' reports through the guides ([Intel](guides/intel.md), [AMD](guides/amd.md), [NVIDIA](guides/nvidia.md)); an AMD test from the public release |
| The save fix on other PCs and game builds | It ran on one PC (1.1.0-rc.1, 2026-12-16): observe over three saves, then on for three sessions, nothing refused. It can damage saves if it is wrong for a game build, so it stays experimental and off by default | Players who send an observe log ([below](#the-save-fix-observe-first)) |

## First run on a real PC

Players who want to try Relight and tell the project how it went follow the guide for their graphics card
([Intel](guides/intel.md), [AMD](guides/amd.md), [NVIDIA](guides/nvidia.md)). AMD and NVIDIA have not been tried
by the project, so such a report is how they get tested. The walk below is the project's own, longer check list
for a new version. Where it stands: [What was tested where](#what-was-tested-where).

You need Windows 10 or 11, the Steam version of the game, best a PC with Intel or AMD graphics (the graphics
fix is for them), and for some steps a second screen. `<version>` is the version in the zip's name. Do it in
order: each stage adds one layer, so the first line missing from a log names the layer that failed. Expect
surprises, and treat every one as a finding.

**The rule for the whole walk:** when a step does not show what the table says, stop. Run `.\relight report`,
take a screenshot, and go to [Backing out completely](#backing-out-completely). Do not go on to the next stage.

### Preparation

| # | Do | What you should see |
|---|---|---|
| 1 | On the PC: Windows 11, the game installed from Steam with no other mods, started once and closed | The game's main menu appeared once, so `swkotor.ini` exists |
| 2 | Copy to the PC: `relight-<version>-win-x64.zip` and `SHA256SUMS.txt`. A developer who wants stage 0 also copies the self-test kit, built with `pwsh eng/pack.ps1 -SelfTest` ([above](#the-stand-in-game)) | Two files in one folder (three with the kit) |
| 3 | In that folder, right-click an empty place > "Open in Terminal": `Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256` | The number equals the zip's line in `SHA256SUMS.txt` (case does not matter). The kit is not a release file and has no line there |
| 4 | Unzip the tool zip into a folder of its own, outside the game folder (and the kit, if you have it, into another) | A folder with `relight.exe`, `first-test.ps1` and the folder `guides` (and a folder with `run-all.cmd`) |

**What Windows may show from here on.** The files are new and unsigned. SmartScreen may say "Windows protected
your PC": choose "More info", then "Run anyway", and note that it happened. If Smart App Control blocks a file
outright, or an antivirus program removes one, stop: that is a finding. Note the product, the file and the exact
words. Never switch protection off and never add an exclusion for this test. What scanners are known to say:
[security.md](security.md#what-antivirus-scanners-say-about-relight).

### Stage 0 (optional, for developers): the self-test, before anything touches the game

A player skips this stage: the kit is not part of a release. A developer testing a new loader builds it
(`pwsh eng/pack.ps1 -SelfTest`) and runs it first.

| # | Do | What you should see |
|---|---|---|
| 5 | In the self-test folder, double-click `run-all.cmd` | Five lines ending in `PASS`: crash guards and graphics fix; widescreen and the start gate; the HUD pinning; save fix; the workaround for Intel's driver |
| 6 | Open the result files (`result-1-basic.txt`, `result-2-widescreen.txt`, `result-3-hud.txt`, `result-4-savefix.txt`, `result-5-gl.txt`) | Each has `fakegame: PASS` and `fakegame exit code: 0`. The logs start with the loader's version (`relight-loader 10` in 1.0.0, `12` in 1.1.0, `13` in 1.2.0, `14` in 1.3.0) and have `applying t=`, `k1dc loaded`, `k1dc nul guard in` and `memfix applied 4/4`; the second also `gate reached`, `wide applied 1920x1200`, `gate released held=N ms`; the third also `hud hooks in` and `hud applied`, and after `done`: `applying hud`, three `hud control` lines (the middle one moved by half), one `hud stretch` line and `hud pinned mipc28x6 800x600 to 1920x1200: moved=3 kept=1 stretched=1`; the fourth also `savefix applied mode=on` and `savefix freed=3 saves=1 hits=5 refused=2 disarmed=0`; the fifth also a line `k1dc nul guard handed=N calls=N terminated=N ...` with `terminated` above 0 and `nomem=0` |

Any `FAIL`, or an error window from Windows: stop here, keep the result files and send them. The game has not
been touched. A new loader runs here first, so this is the most likely failure of the walk, and the cheapest.

### Stage 1: install and restore on a copy of the game, without starting it

`first-test.ps1` (beside `relight.exe`) copies the Steam game folder to `C:\RelightTest\swkotor`, keeps
Relight's data in `C:\RelightTest\relight-data`, and runs every `relight` command with `--game-dir` on that copy.
The Steam install is only read. It proves that install changes exactly what it says (and keeps the game's own
`binkw32.dll` byte for byte), that `verify` and `report` work, and that `restore` leaves the copy byte for byte
as it was.

- The copy is never started: Steam's copy protection runs the game only from the folder Steam installed it in,
  and a copy ends in "Application load error 5:0000065434"
  ([known issues](known-issues.md#steams-application-load-error-50000065434)). The first game start with
  Relight is stage A, on the Steam install.
- It needs about as much free space as the game (it checks first), no administrator rights and no network.
- Another place on a local drive (not a network path): add `-Work D:\Somewhere` to each of the three calls
  (steps 7, 9 and 10). The work folder must be new, empty, or one an earlier run made (it holds
  `relight-first-test.marker`). The script empties it, so it refuses a drive, your home folder, a folder that
  holds the game or your home folder, and any other folder with files in it. Emptying never follows a link: a
  junction or symbolic link inside is removed as a link, and a work folder that is itself a link is refused.
- The game not found: add `-SteamGame "<game folder>"` to step 7.
- Each stage writes its result (`result-Prepare.txt`, `result-Check.txt`) into the work folder; `Finish` counts
  them, so a stage that failed or was skipped cannot end in `RESULT: PASS`.
- `before.json` records whether Windows' Fault Tolerant Heap is on for the game's exe or the copy's (HKCU and
  HKLM): under it, a save-fix observe run proves nothing.

| # | Do | What you should see |
|---|---|---|
| 7 | In a terminal in the folder with `relight.exe`: `powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Prepare`, and type `yes` when asked | First `PowerShell language mode: FullLanguage` (in `ConstrainedLanguage` mode, set by an application control policy, it says so with a `FAIL` line and stops before anything is touched: then do the steps by hand); the game folder, the copy and the data folder are named; "Copying (a few minutes)...", "Taking fingerprints..."; `ok    no Fault Tolerant Heap on the game's exe` (a `NOTE` line instead: write it down); then `relight doctor`, `install --yes` and `verify`, each followed by `ok    exit code ...` (`install` and `verify` with 0); no `FAIL` line; it ends with "Do NOT start the copy" and "Go on with -Stage Check" |
| 8 | Do not start `C:\RelightTest\swkotor\swkotor.exe` | Nothing to see. Started anyway, Steam shows "Application load error 5:0000065434": expected, not a fault of Relight. Windows may load Relight's loader before Steam refuses, so step 9 may then show a `NOTE` naming files a game start writes (the loader's log): write it down; it is not a failure |
| 9 | `powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Check` | "Comparing the copy..."; `ok    the copy differs from how it started only by what install puts in:` and the list (`changed: binkw32.dll`, `new: relight_bink.dll`, `new: relight\k1-modern-driver-compatibility.asi`, `new: relight\LICENSES.txt`, `new: relight\relight.cfg`, and perhaps `changed: swkotor.ini`); `ok    relight_bink.dll is the game's own binkw32.dll, byte for byte`; `ok    binkw32.dll in the copy is Relight's loader`; `ok    no file a game start writes in the copy`; `relight verify` with exit code 0; a report zip written to `C:\RelightTest` (keep it) |
| 10 | `powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Finish` | `relight restore --purge --delete-saves-backup --yes` with exit code 0; "every file of the copy is exactly as it was" (the copy was never started, so any difference is a FAIL); the compatibility setting as it was; Relight's data folder gone; `ok    the earlier stages (Prepare, Check) passed their checks`; `RESULT: PASS` |

Optional, after a pass: steps 7 to 10 again with `-Resolution <size>` (your screen's size, for example
1920x1080) added to step 7, to check a widescreen install on the copy too (files and settings only). Then
delete `C:\RelightTest` (keep the report zips).

### Stage A: the graphics fix and the crash guards

From here on Relight works on the Steam install itself, and step 17 is the first start with Relight's loader.
The safety net is Relight's undo: `.\relight uninstall` (or [Backing out completely](#backing-out-completely))
puts the game's own files back, as stage 1 proved on the copy. Open a terminal in the folder with `relight.exe`
(as in step 3).

| # | Do | What you should see |
|---|---|---|
| 11 | `.\relight --version`, then `.\relight about` | The version in the zip's name. `about` names the source commit. Under "INSIDE THIS COPY", the loader's sha256 equals the `sha256=` line of `native/LOADER.lock` in the source at the release's tag. No developer-build warning |
| 12 | `.\relight doctor` | No `[FAIL]` lines; "This copy of Relight" says "Whole"; "Not run as administrator" is `[ok]` |
| 12a | Open a second terminal with "Run as administrator" in the same folder: `.\relight doctor`, then `.\relight install --dry-run`; close that terminal | `doctor`: "Not run as administrator" is `[FAIL]` with advice; `install` is refused with exit code 3 and the advice to use a normal terminal; nothing changed. Note whether Windows' Administrator protection is on (Windows Security > Account protection) |
| 13 | `.\relight status --json > status-before.json` and keep the file | It contains `"kind": "Original"` under `bink`, and `bink.sha256` (needed again in step 51) |
| 14 | `.\relight install --dry-run` | A nine-step plan (one more step for each old compatibility mode set on `swkotor.exe` for your account, such as `WINXPSP3` or `640X480`, which install takes off; note them); nothing changed (`.\relight verify` says not installed) |
| 15 | `.\relight install`, answer `y` | Ends with "Relight is installed."; `echo $LASTEXITCODE` prints 0 |
| 16 | Wait ten seconds, `.\relight verify` | "The install is whole." Windows Security > Protection history shows nothing new |
| 17 | `.\relight run`. When the game is up, load a save, look around, quit the game | "Asked Steam to start the game.", then "Waiting for the game to appear...". The game starts. Walls and characters are lit; grass on Dantooine has no streaks; a movie plays. After you quit: "The game has been closed (it ran ...)." and the verify screen. If `run` says the game did not appear, start the game from Steam yourself, note it, and use `.\relight verify` afterwards |
| 18 | `.\relight verify` | "Last game start": graphics fix loaded, crash guards applied, `hooks installed=28/28`, accepted by the game, "Intel driver workaround in: N program(s) handed over terminated" with N above 0. "Windows crash record": no crash recorded (or older records only, named as from before the last good start) |
| 19 | [The saving routine](#the-saving-routine) at the game's own size | Every check of the routine as written there |
| 20 | In the game folder, `relight\relight.cfg`: change `enabled=1` to `enabled=0`, start the game, quit | Looks as it did before Relight. `.\relight status` notes it is switched off in its settings file. `.\relight verify`: "The loader stopped: switched off in relight.cfg" (`[warn]`, nothing broken). Then `.\relight install`: its notes say it switches Relight on again |
| 21 | Steam > the game > Properties > Installed Files > "Verify integrity of game files", then `.\relight status` | It says the game's own video library is back (reverted by Steam). `.\relight install` puts the loader back; `.\relight verify` is whole again |

If step 17 fails (no start, a crash, a wrong picture): first `.\relight report` (the next start writes over the
loader's log), and note whether a movie was playing when it died. The start-up movies play in the crash guard's
first half minute, and the game's own "fullscreen bug" crashes there without any mod
([known issues](known-issues.md#the-movie-fullscreen-bug) says how to tell, by turning the movies off once).
Then start the game once more, run `.\relight verify` (it says what the crash guard did and what Windows
recorded), then `.\relight report` again.

### Stage B: widescreen

Only after stage A has passed.

| # | Do | What you should see |
|---|---|---|
| 22 | `.\relight status --json` | `exe.startCalls` lists at least one function (keep the list); `display.modes` lists your screen's modes |
| 23 | On the built-in screen (or the only one): `.\relight install --resolution <size> --dry-run` with the screen's width and height (for example 1920x1080), then without `--dry-run`. Name the size; do not use `native`: a laptop panel may run at a size that is not one of the seven (2880x1800, for example), and `native` would then be refused | The plan sets that Width and Height and a RefreshRate your screen offers; exit code 0 |
| 24 | Start the game from Steam, load a save | It runs at that size. Menus are small and centred; the mouse lands where it points; the 3D view fills the screen. The HUD runs along the screen's edges: minimap top-left, menu buttons top-right, party portraits bottom-left, action bar bottom-right, and in a fight the combat queue in the middle of the bottom row. Take a photo or screenshot of the whole screen |
| 25 | `.\relight verify` | "Last game start": `widescreen <size> in place` and "HUD pinned to <size> (N element(s) moved, K stretched)". In `relight\relight.log`: `gate reached`, `wide applied <size>`, `gate released held=N ms` (note N), `hud hooks in`, `hud applied`; then, from the moment the save has loaded, `applying hud`, the `hud control` and `hud stretch` lines and `hud pinned mipc28x6 800x600 to <size>: moved=N kept=M stretched=K` |
| 26 | [The saving routine](#the-saving-routine) at that size, with the memory check | Every check of the routine; note the two memory numbers |
| 27 | In the game, in full screen: Alt-Tab to the desktop and back, twice | Note how long the game takes to come back, and any freeze or black picture. A slow return is the game's own (it reloads everything; [known-issues.md](known-issues.md)) |
| 28 | If there is a second screen, connect it. On it: `.\relight install --resolution <size>` for each of 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 and 3840x2160 that it offers (a refused size names the ones it does offer). At each: steps 24 and 25, and at 3840x2160 the saving routine with the memory check | Same as 24 and 25 at each size, with a photo of the whole screen each time. At 1600x900 the log names the 1600x1200 layout (`mipc216x12`). At 3840x2160 the interface is tiny (expected); note any small squares or blocks in the menus' background textures, with a screenshot. After switching screens without reinstalling, `.\relight doctor` warns that the saved size is not offered |
| 29 | With both screens on, play a few minutes on one of them | Note whether the mouse can leave the game onto the other screen (expected: it can; [known-issues.md](known-issues.md)) and whether the picture goes black |
| 30 | In the game: anti-aliasing on; watch a movie (it switches the screen to 640x480 and back, as the original game does) | Note anything odd: a black rectangle, a wrong size after the movie, a movie that does not show. Do not change the size in the game's options: that is a documented limit, not part of this test |
| 31 | Quit within 30 seconds of starting, then start again | Normal start: quitting cleanly is not a strike |
| 32 | End the game from Task Manager within 30 seconds of starting; `.\relight verify` | `[warn]` "The last start did not finish"; it says the next start runs once without Relight's changes |
| 33 | Start the game, wait for the main menu, quit normally. Start it again and end it from Task Manager within 30 seconds; `.\relight verify` | The first of these starts runs without Relight's changes (its log says `stopped: the last start did not finish`). After the second: `[FAIL]` "That is the second time in a row" |
| 34 | `.\relight report`, then `.\relight install` | The plan has the step "Reset the crash guard"; afterwards `relight\relight.previous.log` holds the old log, and `.\relight verify` says the game has not been started since install |
| 35 | Close Steam, start `swkotor.exe` from the game folder | Steam starts the game; widescreen still applies (or verify says "too late") |
| 36 | `.\relight verify` | "The install is whole." |

If step 25 says `gate missed` or "too late", widescreen did not apply on that start and the game ran small.
Nothing is broken. Send the report: the answer decides the next step.

### The saving routine

Done at each size the walk names (steps 19, 26, 28). It looks for the save problem described in
[known-issues.md](known-issues.md), first without the save fix.

1. Look up the quick-save key in the game's own keyboard settings first; do not assume which key it is.
2. Save by hand into a **new** slot. Name it with the size, for example `1200 manual`.
3. Save by hand again, **over** that same slot.
4. Quick-save with the key from point 1.
5. Make an autosave: walk through an area transition (a door or exit that loads another area).
6. Quit the game to Windows. Start it again.
7. Load each of the four saves in turn: the overwritten manual save, the quick-save, the autosave (and any older
   save you care about).
8. In the save list, each save's picture shows the scene where it was saved: not black, not garbled, not
   another save's picture.
9. In the game folder, `saves`: each save's folder holds `SAVEGAME.sav`, `savenfo.res` and `Screen.tga`.
10. **The memory check** (where the walk asks for it): Task Manager > Details, find `swkotor.exe` and note its
    memory. Make 20 saves (quick-saves are fine). Note the memory again. Write down both numbers and the size.

A save that does not load, a missing `SAVEGAME.sav`, or a crash while saving: stop, run `.\relight verify` (it
reads what Windows recorded), then `.\relight report`.

### The save fix: observe first

Only after stages A and B, with widescreen on. The save fix is experimental and can damage saves if it is wrong
for this game ([ADR 0016](adr/0016-fixes-from-kmrp-research.md)). This stage only **watches**; it changes
nothing about saving.

| # | Do | What you should see |
|---|---|---|
| 37 | `.\relight install --save-fix observe` (the widescreen size is kept when not named) | The plan says "save fix observing", and under "Good to know" that it changes nothing about saving. `.\relight status`: "Save fix: observing (changes nothing)" |
| 38 | One session: play, make about 20 saves of all four kinds from the saving routine, at least two of them a minute or more apart, then quit normally | Saving behaves as before |
| 39 | `.\relight verify` | "Last game start" has "save fix observing: N save buffer(s) looked at over M saves, ..." (M at least 2). In `relight\relight.log`: `savefix code after the site 0x005DDE32:` with lines of hex, `savefix function 0x006FB7B2 callers=N`, `savefix other function 0x006FA390 ...`, `savefix applied mode=observe`, and `savefix observed saves= hits= distinct= repeats= changed= refused=` lines, the last one just before `exit` |
| 40 | `.\relight report`, and send it | The zip holds that log. This is the log that shows whether the game frees the save buffer itself |
| 41 | `.\relight install --save-fix off` | "Save fix: off" |

**`--save-fix on` comes only after the developer has read that log and said so.** It is not part of this walk.
When it comes: the plan shows the warning in full, a copy of the saves is made first
(`saves-<date>-<time>-before-save-fix`), then the saving routine with the memory check again; verify should say
"save fix ON: N buffer(s) given back". Any crash while saving, or a verify warning about the save fix:
`.\relight install --save-fix off` at once, and send a report.

### Stage C: the HUD

Only after stage B has passed. Photos of the whole screen are the evidence here; take one at each step. The
thing to look at is the combat queue, which must sit whole in the middle (the three-column rule of 1.0.0).

| # | Do | What you should see |
|---|---|---|
| 42 | At widescreen (stage B's size): load a save, then walk into another area and back; save, quit, start, load that save | The HUD stays along the screen's edges through every load and area change. Note any part that jumps back to the top-left or overlaps another, and when |
| 43 | Open and close a few full-screen menus (inventory, map), start a fight and a conversation | Menus small and centred, as without Relight; the HUD back along the edges after each. In the fight: the combat queue in the middle of the bottom row, in one piece, with the icon of the current action inside its largest circle; the combat message across the screen's width, and the box the target arrows move in as wide as the screen |
| 44 | `.\relight install --hud original`, start the game, load a save, then `.\relight verify` | The HUD in the top-left corner, as the game lays it out (the comparison photo). The log says `hud off in relight.cfg`. Then `.\relight install --hud pinned` |
| 45 | On a 4K screen: `.\relight install --resolution 1920x1080`, start the game | The screen shows 1920x1080 enlarged: the interface at the size it has on a 1080p screen, the HUD along the edges. Note whether the picture is sharp or soft (integer scaling in the graphics driver's settings makes it sharp, if offered) |

If the game crashes with the HUD pinned: `.\relight report` first, then `.\relight install --hud original` and
start again; send the report.

### Sending the results

| # | Do | What you should see |
|---|---|---|
| 46 | `.\relight report` | A list of what is in the zip, and "Written to ...": `relight-report-<date>-<time>.zip`, on the Desktop if there is one, otherwise in the current folder |
| 47 | Open the zip and look through it | User name, home folder and PC name read `<user>`, `<home>`, `<pc>` |
| 48 | Collect what to send | The report zips (this one, the one from step 40, and those from stage 1); `status-before.json` from step 13; the `result-*.txt` files from the self-test, if you ran it; the memory numbers from the saving routine; every screenshot; a note of each step that did not match, with its number; anything Windows or an antivirus program said |

Make the report while Relight is still installed, and after the last game start you want looked at: the zip
holds the loader's log of the last start (and the one before the crash guard was last reset). On a problem in
the middle of the walk, do steps 46 to 48 at once, before backing out.

**After any crash, make the report before the game is started again:** the next start replaces the loader's
log, and with it the lines that show how far the crashed start got. Note whether a movie was playing (step 17's
note). If the game closed itself with a message box (for example "R6025" or "abnormal program termination"),
take a screenshot of it: after its first ten seconds the loader counts such a close as a normal exit, not as a
crash ([safety.md](safety.md), rule 9).

### Taking it out again

| # | Do | What you should see |
|---|---|---|
| 49 | `.\relight install --resolution off --save-fix off`, start the game | Back to the 4:3 size it had, menus at their original size |
| 50 | `.\relight uninstall`, answer `y` | "Relight is removed. The game is as it was before." It names where the copy of the saves and the logs stay |
| 51 | `.\relight status --json` | `bink.sha256` equals the value in `status-before.json` (step 13); `"kind": "Original"`; in the game folder, `relight_bink.dll` and the `relight` folder are gone |
| 52 | Start the game from Steam | It runs as it did before Relight |

### Backing out completely

At any point, whatever state the install is in:

```
.\relight restore --purge --delete-saves-backup
```

It shows its plan and asks. It puts the game's own `binkw32.dll` back first, removes Relight's files, removes the
compatibility flag, returns `swkotor.ini` byte for byte to what it was before install, then removes Relight's
record and logs and the copies of the saves. The last line reads "Nothing of Relight is left for this game."
Your saves in the game folder are never touched. Leave out `--delete-saves-backup` to keep the copies of the
saves; the output then says where they are. The folder with `relight.exe` is yours to delete.

If it refuses because Relight's record cannot be read, use `.\relight uninstall --forget-record --purge`
instead (see the user guide). Whatever path it takes, afterwards `binkw32.dll` is the game's own file, or
another mod's file left untouched; it is never missing and never Relight's loader without the game's file
beside it.

**If the tool itself fails or cannot run**, do the same by hand. `<game>` is the game folder (in Steam: the game
> Manage > Browse local files).

| # | By hand | Why |
|---|---|---|
| a | Delete `<game>\binkw32.dll` and rename `<game>\relight_bink.dll` to `binkw32.dll` (it is the game's own file). With no `relight_bink.dll` there: Steam > the game > Properties > Installed Files > "Verify integrity of game files" | The game's own video library is back; nothing of Relight loads any more |
| b | Delete the folder `<game>\relight` (and `<game>\relight_bink.dll`, if Steam's check put `binkw32.dll` back while it was there) | Relight's files: the kept original, the graphics fix, `relight.cfg`, `LICENSES.txt`, `relight.log` and its earlier copies (`relight.previous.log`, `relight.previous2.log`, `relight.died.log`) |
| c | Delete, if they were not there before Relight: `<game>\logs\K1DriverCompat.log`, `<game>\K1DriverCompat.ini`, `<game>\K1DriverCompat.toml`, `<game>\K1DriverCompat Troubleshooting.toml`; and any file in `<game>` whose name ends in `.relight-new` | Written by the graphics fix while the game ran; a half-written file of an interrupted install |
| d | Settings: copy `%LOCALAPPDATA%\Relight\games\<id>\backups\swkotor.ini` over `<game>\swkotor.ini`. Or set the screen size in the game's own options | Install changed `V-Sync`, `RefreshRate` and, with widescreen, `Width` and `Height` under `[Graphics Options]` |
| e | Registry Editor: `HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`. Find the value named after the full path of `swkotor.exe`. Remove the word `HIGHDPIAWARE` from it; if nothing but `~` is left, delete the value. If install took an old compatibility mode off (the plan said so), you may set it again in the exe's Properties > Compatibility, though the game runs better without it | The one per-user compatibility flag install added |
| f | Look into `%LOCALAPPDATA%\Relight` (the copies of your saves are under `games\<id>\backups\saves-<date>-<time>` and, if the save fix was ever switched on, `saves-<date>-<time>-before-save-fix`; keep them if you want them), then delete the folder | Relight's record, backups, logs and crash files |

After a to f nothing of Relight is on the PC. Step a alone is enough to play: the rest are leftovers that do
nothing. That Steam's file check restores `binkw32.dll` was seen on the test PC on 2026-12-22; that it leaves the other
files is taken from other projects' notes.

### The save-leak diagnostic (not shipped)

`native/diag` holds a separate build of the loader that writes about 10 KB of the running game's code around
the save routine to `relight\diag-saveleak.txt`. It shipped as a third zip up to 1.0.0-rc.9; since 1.0.0 the
normal loader's observe mode logs the most important part of the same evidence. `eng/native.ps1` still compiles
it so it does not rot ([its README](../native/diag/README.md)). Build it from source only if the observe log is
not enough.

### Questions only this test can answer

| Question | Where the answer is | Yes looks like | No looks like |
|---|---|---|---|
| Does the start gate work on the real game? | Step 22: `exe.startCalls` in `status --json`. Steps 24 and 25: `relight\relight.log` | `exe.startCalls` is not empty; the log has `gate reached`, then `wide applied <size>`, then `gate released held=N ms`; verify says `widescreen <size> in place` | `exe.startCalls` is empty; or the log has `gate missed` and `wide not applied: ...`; verify says "too late" |
| Does the game free the save buffer itself? | Steps 38 to 40: `relight\relight.log` | `savefix observed` lines with `saves=` 2 or more and `repeats=0 changed=0`; `callers=` large for `0x006FB7B2`; nothing in the 160 bytes after the site that uses the buffer again (read by the developer) | `repeats=` or `changed=` above 0; verify says "do NOT switch the save fix on" |
| Does the HUD pinning work on the real game? | Steps 24, 25, 28 and 42 to 44: photos, `relight\relight.log` | `hud pinned mipc28x6 800x600 to <size>: moved=N kept=M stretched=K` with N above 0; `hud control` and `hud stretch` lines; on the photos the HUD along the edges, also after a load and an area change | `hud not pinned: ...` (the reason); or the line is there but a part sits elsewhere on the photo, or jumps back after a load: the `hud control` lines and the photo together say which |
| Does the workaround for Intel's driver hold on Intel Arc? (on by default there since 1.0.0-rc.9) | `relight\relight.log`, `logs\K1DriverCompat.log`, `.\relight verify` | `k1dc nul guard in`; a counts line with `terminated=` above 0, `nomem=0`, `missing=0` and `declined=0`; the game reaches its menu and plays with the lighting back; verify says "Intel driver workaround in: ..." | `k1dc nul guard not in: ...`; or the game still closes 3-4 s in (another fault in the driver): `.\relight report`, then `--graphics-fix off` |
| Does the save fix's group go in on the real game? | Step 39: `relight\relight.log` | `savefix applied mode=observe` | `savefix not applied: ...` |

Answered so far, on the one Intel Arc PC:

- **The start gate works on the real game** (1.0.0-rc.8, 2026-12-14; 2560x1440 with rc.9). The real game imports
  three of the gate's four functions by name (`GetVersionExA`, `GetStartupInfoA`, `GetCommandLineA`); it does
  not import `GetVersion`, which is kept for other builds.
- **The workaround for Intel's driver holds** on one Intel Arc PC with one driver version (1.0.0-rc.8).
- **The HUD pinning works on the real game** (1.0.0-rc.9 with the first rule; the three-column rule seen with
  1.0.0-rc.10 at 2560x1440 and 1920x1200, the combat queue whole in the middle).
- **The save fix, observe** (1.1.0-rc.1, 2026-12-16): `savefix observed saves=3 hits=13 distinct=13 repeats=0
  changed=0 refused=0`. The game handed none of the 13 save buffers out again and changed none: no sign that it
  frees the buffer itself, on this PC and this game build. Not proof (Windows may leave freed memory as it was).
- **The save fix, on** (1.1.0-rc.1): three sessions, each with `savefix freed=N saves=M hits=N refused=0
  disarmed=0` (13 freed over three saves, 8 over two, 4 over one; 25 in all), saving and loading as usual,
  every session ending with `exit`. It stays experimental and off by default: one PC, one game build, a few
  saves.
- **Interface scaling: observe held, `on` failed, removed in 1.1.0** (loader 12;
  [ADR 0020](adr/0020-interface-scaling-removed.md)). Observe wrote down 38 panels at 2560x1440 and 37 at
  1920x1200; the census knew each but `computercamera`, which the game sizes to the screen, and `fade`, left
  alone on purpose. The first panel, `tooltip6x4`, reports `screen=0x0`, and with `on` the scaler stopped there.
  Clicks then landed beside the buttons until `--ui-scale off`. Likely cause, not confirmed: the numbers the
  loader changed at start (groups `ui` and `uirows`) stay changed after a stop, so a stop was not the way back
  ADR 0019 said.

Still open: whether the save fix is safe on other PCs and game builds.

Checked without the PC, on the development machine, against the real game's code as the PC's crash dumps hold
it (unpacked; the dumps stay outside this repository):

- All 33 places loader 11 could patch hold exactly the bytes Relight expects. Loader 12 patches 8 of them with
  the same expected bytes: the crash guards' 4, widescreen's 1, the HUD pinning's 2 hooks and the save fix's 1.
- Relight's import reader finds the start gate's functions in the real game image (three of the four) and the
  `GetProcAddress` slot of the graphics fix.
- The game's video library exports exactly the 85 functions of `tests/contract/binkw32-exports.txt`.
