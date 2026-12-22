# Testing

This page says how Relight is tested, and keeps the record of what was tested where: on the development Mac,
in CI on GitHub's machines, and on a real PC with the real game. Each level below runs in one of the gates
(`check` before each commit, `verify` before a pull request is marked ready).

## Levels

| Level | Project | What it proves | Runs in |
|---|---|---|---|
| Unit | `tests/Relight.Core.Tests` | Parsers, locator, inspector, each doctor check, the layering rules; the change engine (`ChangeTests`), also on a real folder (`RealDiskTests`); the ini editor and the DLL reader (`FileFormatTests`); a way out of every state (`WaysOutTests`); undo on 150 random PCs, each taken out by restore and again by a plain uninstall, and on 150 more whose install is cut off at a random step (`UndoPropertyTests`); the shared reading of `relight.cfg` (`ContractTests`) | `check` |
| Command line | `tests/Relight.Cli.Tests` | Real argument parsing and real drawing, in-process, against a fake PC; output pinned by snapshots | `check` |
| First-test script | `eng/first-test-test.ps1` | The parts of `eng/first-test.ps1` that run anywhere, through its `-Stage None` hook: the stage names (none waits for a start of the copy), the work-folder refusals and marker, which differences after install are install's own, the stage results Finish counts, the Fault Tolerant Heap flag. The stages themselves need Windows and the game | `check` |
| Eng scripts | `eng/scripts-check.ps1` (gate step `eng scripts`) | Every script in `eng/` parses, and every scenario of `eng/loader-run.ps1` has the shape the `Scenario` function takes: that suite runs on Windows only, so nothing else reads its list on the development Mac (an apostrophe in a scenario's name twice joined two scenarios into one, unseen). The step also proves the check fails on such a list. The same step runs the gate helpers' tests (`eng/lib-test.ps1`), the pinned tools' lookup (`eng/tools-test.ps1`), the guides' converter and that the built guides are current (`eng/guides-test.ps1`, `eng/guides.ps1 -Check`) and the docs check's own test (`eng/docs-check-test.ps1`) | `check`, `verify` |
| Signing script | `eng/sign-test.ps1` | `eng/sign.ps1` reads `RELIGHT_SIGN_COMMAND` as a JSON array and starts it as a program with an argument array: the file path arrives as the last argument, and quotes or `$(...)` in an argument are never run as PowerShell; a value that is not such an array is refused. About 3 s, no network | `check` |
| Pre-push guard | `eng/pre-push-test.ps1` | `eng/hooks/pre-push`, in temporary repositories: a push to `main`, a secret gitleaks finds in what is pushed, a path on the internal list, an author, committer or tagger address that is not a GitHub noreply one, a tag other than `vX.Y.Z` or `vX.Y.Z-rc.N`, or any tag pushed from an automated coding tool's shell (`CLAUDECODE` set) is refused and leaves the remote as it was; a clean push, a release tag and a release-candidate tag from a normal terminal pass. About 50 s on the Mac; needs git (`SKIPPED` without it) | `check` |
| End to end | `tests/Relight.E2E` | The built program as a process: exit codes, JSON, stderr, and that nothing on disk changes (`EndToEndTests`, which also asserts what `--version` prints and the first lines of the help); whole lifecycles as real processes on a real disk, through `tests/Relight.E2E.Host` (`LifecycleTests`: install, change options, Steam's file check, repair, take everything out; a real Ctrl+C during the saves copy; a real process killed at eighteen moments of install, uninstall and restore, each finished by a second run; a read-only ini; a path with spaces, accents and length; an unusable data folder; two processes at once); and since 1.0.0 the flows a player goes through, on a made-up PC (`SimulatedPc`: a game folder, graphics cards, a screen, an earlier release's files): a first install with Intel, Intel Arc, AMD or two cards; widescreen and the HUD options; an update over what rc.8 and rc.9 left; repair after Steam's file check; uninstall, purge and restore leaving every file byte for byte as before; `run`, `report` and the crash guard's reset; an update over what 1.1.0-rc.1 left (its interface settings in `relight.cfg` and a log of loader 11 whose session ended without `exit`: `status` sane, then install takes the settings out, resets the crash guard, which holds that session against the next start, and puts in loader 12); an update over what 1.1.0 left (`status`, `verify` and `doctor` in order, the update brings only loader 13, and uninstall, purge and restore after it leave the PC byte for byte as before); and refusals (two Steam libraries, an unreadable record, unknown settings, a cut-off log, folders that cannot be written). 128 tests (82 test methods, some with several cases; three run on Windows only) | `verify` |
| Native unit | `native/tests/host_tests.c` via `eng/native.ps1` | The loader's portable parts on the build machine and in CI's Linux job `native-host` (since 2026-12-19): SHA-256 against the standard's vectors and the pinned file, the config parser against the shared contract files, the ini size reader, the exact stub bytes and jump targets, the widescreen bytes for each size, import-table reading on damaged input in exact-size heap copies, the crash guard's rule (also with the log read in short pieces, and an older loader's `applying ui` still read), old `ui=`, `uifonts=` and `uirows=` lines changing nothing, a fix kind other than width and height building nothing, the interface handler (the HUD pinning on made-up HUD panels at 1920x1080, 3840x2160 and 1600x900, its three-column rule against sixteen controls of the game's own 1600x1200 layout, and every one of its refusals) and the save-fix handler against made-up memory whose unreadable parts are poisoned for the address checker, the cdecl call thunk, no shared page with the graphics fix, the image-size reader, and the workaround for Intel's driver in a simulated end-to-end run (a made-up graphics fix image with its `GetProcAddress` import among decoys, the real slot search and write, a fake fix that calls through the slot as the real one does, a fake `wglGetProcAddress` with two drawing contexts, and a fake driver that ignores the length and reads to the first zero byte, as Intel's does: without the workaround every compile fails, with it none) | `verify` |
| Native fuzzing | `native/fuzz/*.c` via `eng/fuzz.ps1` | libFuzzer on the Mac and in CI's `native-host` job, 25 s per target, every address or undefined-behaviour report fatal: `rl_cfg_parse` always gives a result on the allowed list, `rl_ini_size` and `rl_find_import` never read outside their exact-size input, the crash guard reads a log cut anywhere (short reads, long lines) as it reads it whole and as a plain reference reader does, and, since loader 10, the three handlers the game's thread calls: the HUD hooks over pretend memory with an unreadable window that moves, one wrapped call of the workaround for Intel's driver (the byte after the text is never read), and the save fix's handler over a pretend heap. Seven targets (`cfg`, `ini`, `imports`, `guard`, `ui`, `glwrap`, `savefix`). Seeded from `tests/contract/cfg`; findings in `artifacts/fuzz/<target>/`. On the Mac it needs Homebrew's LLVM (`SKIPPED` without it); in CI's `native-host` job Ubuntu's clang 18 (`RELIGHT_FUZZ_CLANG`), where a skip is a failure (`RELIGHT_REQUIRE_FUZZ=1`). It runs as 64-bit host code (arm64 on the Mac, x86-64 in CI), so it says nothing about the 32-bit build beyond the C itself | `verify-full`, CI |
| Native inspection | `eng/native.ps1` | The loader is 32-bit, exports exactly the 85 forwards of `tests/contract/binkw32-exports.txt` (same ordinals) plus its marker, the stand-in video library exports the same set, imports nineteen `kernel32.dll` functions and nothing else, carries the pin and its version information (the number is the loader's version, 14), has no floating-point instruction, links to the same bytes twice, and is the one recorded in `native/LOADER.lock`; the test build without the workaround for Intel's driver is built apart, and the shipped loader does not contain its words | `verify` |
| Loader run | `eng/loader-run.ps1` | The loader inside a stand-in game: 64 scenarios with loader 14 (five new: a code page whose protection cannot be put back, a write that fails and is rolled back, a log whose very first line fails, a copy of the died log that cannot be made or fails part-way), 59 with loader 13 (five new for 1.2.0: the log of a start that died kept, cut at a MiB, left alone by the switched-off start and by an unreadable log; the time lines), 54 with loader 12. It runs only on Windows: in CI on GitHub's Windows machine (41 passed on 2026-12-15; all 50 of loader 11 on 2026-12-16; all 54 of loader 12 on 2026-12-17, run 50048396346; all 59 of loader 13 on 2026-12-18, run 50369265580; all 64 of loader 14 on 2026-12-22, run 50943150765; the stand-in game only); on the development Mac it prints `skip` in the gate output | `verify` |

Put a test at the lowest level that can prove the thing. A new feature adds at most one end-to-end test.

The last row, the loader run, needs Windows. It runs in CI on every ready pull request that changes code, and
by hand on a Windows machine. It first ran on GitHub's Windows machine in CI on 2026-12-15 (runs 49560710607
and 49611853690), all 41 scenarios passing. That was the stand-in game, not the real game.

The self-test kit runs the same stand-in programs in five tests. (1.1.0-rc.1 had a sixth, the interface
scaler, removed with loader 12.) It passed on the real PC with 1.0.0-rc.9 (five PASS), 1.1.0-rc.1 (six
PASS), 1.1.0-rc.2, loader 12 (five PASS, 2026-12-17) and 1.2.0-rc.1, loader 13 (2026-12-18). The kit is a developer tool and not part of a release
([below](#the-stand-in-game)).

Running the stand-in game on the Mac under Wine was tried early on and dropped: Homebrew's Wine packages fail
Apple's Gatekeeper check, and native code is tested on Windows only.

With `RELIGHT_REQUIRE_NATIVE=1` set, as CI does in its Windows and `native-host` jobs, a skipped native build or loader run is a failure
instead of a skip. So are the four .NET tests that read the built loader or the stand-in video library
(`tests/Relight.Core.Tests/NativeBuild.cs`).

## The fake PC

`FakeGame.Create(options)` (in `tests/Relight.TestKit`) builds, in memory: a Steam folder with its
library list and app manifest, the game folder with a settings file and saves, a registry, a
process list and an environment. Options add trouble: another mod, a running game, a
compatibility mode, an unknown exe, a second Steam library, no Steam at all. `FakeCrashLog`
stands in for Windows' crash record, `FakeLauncher` for starting the game.

`FakeExe.Build` makes the stand-in for `swkotor.exe`: the real file's size, a valid 32-bit PE
header with the documented layout (five sections ending in `.bind` for Steam, four for the
unwrapped build), and the documented original bytes at the places patches will look at. It
contains no byte of the real game. `FakeGame` teaches a test profile its fingerprint; the shipped
program cannot be taught, so in `EndToEndTests` the fake exe is, correctly, "Unknown".
`tests/Relight.E2E.Host` is a small separate program that runs the real command line with a test
profile, so that `LifecycleTests` can install and remove as real processes; it is never shipped.
Three test-only variables put the test kit's `FaultyFileSystem` around its real disk:
`RELIGHT_E2E_TRACE` lists every write, `RELIGHT_E2E_FAIL_AT=N` kills the process with
`Environment.FailFast` just before write N (eighteen kill points across install, uninstall and restore, each finished by a second run), and
`RELIGHT_E2E_HOLD_AT` stops it at a chosen write until Ctrl+C arrives or a release file appears
(the Ctrl+C and "two at once" tests signal or race at that point instead of against the clock).

`FakeDll` builds small 32-bit DLLs with a real export table: the game's video library, Relight's
loader, another mod's proxy. `FakePayloadStore` is the bundled payload with real fingerprints.
`game.Rig()` wires Core's services to the fake PC the way `RelightApp` wires them to the real
one; `game.Snapshot()` is every file's fingerprint and read-only flag, every folder, plus the registry, for "nothing changed" and
"byte-identical after undo"; `game.SteamVerify()` does what Steam's file check does.

## Testing changes

Every promise about install and undo is a test:

| Promise | How it is tested |
|---|---|
| Undo is exact | Install, uninstall, compare `Snapshot()` with the one taken before (`ChangeTests`) |
| Undo is exact on any PC | `UndoPropertyTests`: 150 random starting PCs (ini contents, casing, line ends, BOM, read-only flag, an existing compatibility value, saves or none) with 1 to 3 installs of random options, taken out once by `restore` and once by a plain uninstall (key by key), and 150 with an install cut off at a random step (the cut and every outcome checked); then purge. Fixed seeds; a failure prints its seed and the difference |
| A crash at any moment is recoverable | The engine calls `Checkpoint` after each step. The test counts the checkpoints, then, for each one, starts fresh, throws there, builds new services (nothing in memory survives a crash) and undoes or finishes |
| The game can always start | After each simulated crash: `binkw32.dll` is the game's own, or it is the loader and `relight_bink.dll` is the game's own |
| A fault at any write is recoverable | `FaultInjectionTests`: the test kit's `FaultyFileSystem` and `FaultyRegistry` count every change to the disk and the registry (file create, write, move, copy, delete, attributes; folder create, delete, move) in a clean run of install, update, uninstall, restore and purge, then make operation N fail for every N: a `SimulatedCrash`, or an IOException that stays on that path. Windows' read-only rules apply. After each: the game can start, the backups exist while a record does, Relight's files never outlive its record, a held file never ends Done, running the command again ends as a clean run does, and uninstall then leaves the PC byte-identical. Cases that fail because of a known bug are listed in the test with the finding's id (`RELIGHT_RUN_KNOWN_FAILING=1` runs them too) |
| Every state has a way out | `WaysOutTests.From_every_state_some_command_makes_progress`, plus one test per dead end that was found (a newer game file, another mod's file, an emptied file, a lost kept original, an unreadable or newer record, two libraries) |
| The exe is never written | Bytes and last-write time before and after |
| Nothing happens without a yes | `BehaviourTests`: eight ways of not saying yes, each leaving the snapshot equal |

`RealDiskTests` and `LifecycleTests` repeat the core of this on a real temporary folder, because
the in-memory disk is forgiving about flushing, renaming over a file, read-only flags and signals.

## The contract between the loader and the tool

The loader (C) and the tool (C#) both read `relight\relight.cfg`. The files in
`tests/contract/cfg` (40 cases, among them old interface lines that both readers ignore: a BOM, Unix line ends, leading zeros, keys that only start like a real key,
the last value of a key winning, a line without `=`, a file longer than 512 and one longer than
4096 bytes, a BOM with a setting cut at byte 4096, trailing spaces, and so on) are
read by the tests of both sides, each listing the folder: `ContractTests` and `host_tests.c`. Each
case says what is in effect once the loader has read it. Both sides also generate the same 10,000
made-up files and must read them to the SHA-256 in `random-digest.txt`. See [tests/contract/README.md](../tests/contract/README.md).

## The stand-in game

`native/testgame/fakegame.c` builds `fakegame.exe`: to the loader it looks like the Steam build
(loaded at `0x00400000`, five sections, one called `.bind`, image size `0x4C3000`). At start the
places the crash guards patch are empty ("still wrapped"); 300 ms later they get the original
bytes, each inside a tiny callable function ("unwrapped"). After the loader has had time to work,
the exe calls those functions and checks what they do. Next to it sit a stand-in video library,
a stand-in graphics fix and a stand-in OpenGL library (`fakegl`). The stand-in fix leaves a file behind
when it is loaded and, like the real one, looks up `wglGetProcAddress` and then `glProgramStringARB`
through its `GetProcAddress` import and hands over fragment programs with a length and no zero byte,
followed by junk. The stand-in OpenGL library has two drawing contexts and checks that each program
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

In the save-fix modes the stand-in also runs the code Relight put in: the save fix's wrapper with the carry and
direction flags set and the last error changed by the pretend `free()`; both must come back as the game had them.

The stand-in also starts the way the Steam build does: its entry point is in `.bind` and plays
Steam's wrapper (it calls Windows functions the gate watches, which must pass through), then
"unwraps" the game, and only then runs the game's own code, whose first act is the call the gate
holds. It has a real-shaped size check at `0x005F0C60` to test widescreen against, a pretend
panel that is not a HUD (`inventory`, left alone), a pretend HUD panel for the HUD
pinning (with a control in the middle and one that reaches across), a pretend "write one
resource" function for the save fix and a pretend `free()` at `0x006FB7B2` with sixty callers.

`eng/loader-run.ps1` runs on Windows only: in CI on GitHub's Windows machine (first on 2026-12-15, 41 of 41
passing; all 50, with loader 11, on 2026-12-16, runs 49845606506 and 49852551613; all 54 of loader 12 on 2026-12-17,
run 50048396346; all 59 of loader 13 on 2026-12-18, run 50369265580; all 64 of loader 14 on 2026-12-22, run
50943150765), never on the development Mac.

**The self-test kit (a developer tool).** The same folder can be packed as a kit and run on a Windows PC
without the game. It is not part of a release since 1.0.0: antivirus scanners flag its stand-in game more than
any other file (16 of 69 engines on VirusTotal, 2026-12-15, because it imitates the layout of the Steam game's
exe), and a player does not need it ([security.md](security.md#what-antivirus-scanners-say-about-relight)). The
gates still build and check it on every run.

- Build it: `pwsh eng/pack.ps1 -SelfTest`. Besides the release files it writes
  `artifacts/selftest/relight-selftest-<version>-win-x86.zip`. Nothing in `artifacts/selftest` is published.
- Run it: copy the zip to a Windows PC, unzip it anywhere outside the game folder, and double-click
  `run-all.cmd`. Five tests, one PASS or FAIL line each: test 3, `run-selftest-hud.cmd`, is the HUD pinning
  (since 1.0.0-rc.9); test 5, `run-selftest-gl.cmd`, is the workaround for Intel's driver (new in 1.0.0-rc.8).
  (1.1.0-rc.1 had a sixth, the interface scaler, removed with loader 12.) It touches nothing outside its own folder. An antivirus program on that
  PC may flag the stand-in files.
- What it has shown: on the one real PC, five PASS with 1.0.0-rc.9, all six with 1.1.0-rc.1 (2026-12-16, 282
  checks), five PASS with loader 12 in 1.1.0-rc.2 (2026-12-17, [the PC check of loader 12](#the-pc-check-of-loader-12)),
  and again with loader 13 in 1.2.0-rc.1 (2026-12-18, [the PC check of loader 13](#the-pc-check-of-loader-13)).
  The five tests are a small part of what the 64 scenarios cover.

## Snapshots

`tests/Relight.Cli.Tests/snapshots/*.txt` hold what each command prints. When output changes, the
test fails and writes `name.received.txt` next to the snapshot.

1. Compare the two files line by line.
2. If the change is intended: `RELIGHT_ACCEPT_SNAPSHOTS=1 dotnet test --project tests/Relight.Cli.Tests`
3. Commit the updated `.txt` with the code change.

`check` and `verify` fail at once, before any test runs, when `RELIGHT_ACCEPT_SNAPSHOTS` is set:
with it every snapshot test passes by overwriting what was accepted.
`*.received.txt` files are git-ignored and fail `check` if left behind. Snapshots are made the
same on every OS: the fake disk's root is shown as `{PC}`, slashes are forward, trailing spaces
are trimmed.

## Screenshots

`docs/screens/*.tape` are scripts for [VHS](https://github.com/charmbracelet/vhs). Each types a
command into a terminal and saves a PNG. `pwsh eng/screens.ps1` renders them all. The command they
run is `tests/Relight.Screens`: the shipped drawing code pointed at a fake PC, so screenshots show
a healthy game without needing one. Look at each PNG before committing. Screenshots are for
people; regressions are caught by the text snapshots, not by comparing pixels.

Each window is sized to its text with `Set Columns` and `Set Rows`: the tool draws at 100 columns and its longest
lines (paths in the data folder) need about 116, so the command screens are 117 columns wide; the start screen is
80 columns with a larger font. Rows are the lines the screen uses plus one blank line under the last prompt, so a
change in what the tool prints can need a new `Rows` value: a screenshot must start at its command line. The window
sits in a 24-pixel margin of `#161b22`, the grey GitHub's dark theme uses for its own boxes; VHS cannot make a
margin transparent. `eng/screens.ps1` fails a PNG that carries a text, EXIF or time chunk.

## Coverage

`verify` measures line coverage of the shipped assemblies' hand-written code and fails below 88%. Code the
source generators write (regular expressions, JSON, calls into Windows) is left out: until 2026-12-16 it was
counted and made up most of the measured lines, and the floor was 80%. Raise the floor as it becomes true;
lower it only with a reason in the commit message.

## Proving a gate

A new gate is not trusted until it has been seen to fail. Each piece of work lists the deliberate
failures to try, and each was seen to fail. Examples: a `Console.WriteLine` in Core, Core
referencing Infrastructure, a changed snapshot, an unformatted file, an edit to a lock file; a
jump distance off by one, a renamed forward, an extra import, a changed manifest digit, the
loader swapped in before the original is kept, the ini written as UTF-8, the confirmation rule
dropped; the stub builder no longer checking the size list, the crash guard never staying off,
the loader's size list differing from the installer's, the refresh rate always 60; the wrapper
replaying the original bytes before the flags are restored, a control of another panel accepted;
the top-level error handler removed, the C parser matching keys by
their beginning, the save fix never switching itself off, one wrong original byte at the save
site, the save fix's stack check dropped; a planted user name for the leak gate.

## What cannot be tested here

Anything that needs the real game, a real Windows registry, a real graphics driver, Steam,
Windows' event logs, or Microsoft Defender. That includes the loader running inside a process,
the tool itself on Windows, the refusal of an elevated run, the compatibility-mode step,
`relight run` starting the game, the reading of Windows' crash record, and `first-test.ps1`.
Those are tested by hand on Windows ([the walk below](#first-run-on-a-real-pc)).

## What was tested where

Loader 14 is on `main`, not released (M15): built, checked by the host tests on the build machine and by the 64
stand-in scenarios in CI (all passed on 2026-12-22, run 50943150765); not yet run on a real PC.

The loader of 1.2.0 is loader 13. It ran in CI's stand-in game on 2026-12-18 (all 59 scenarios), and the same day
in the real game on the one test PC, as the candidate 1.2.0-rc.1 ([the PC check of loader 13](#the-pc-check-of-loader-13));
the released 1.2.0 zip then ran on the same PC. The code of 1.1.0 is loader 12 and the tool without interface
scaling, both made on 2026-12-16. It ran in CI's stand-in game on 2026-12-17, and the same day in the real game on
the one test PC, as the candidate 1.1.0-rc.2 ([the PC check of loader 12](#the-pc-check-of-loader-12)). The longer
walk of the real PC before it was of 1.1.0-rc.1 (loader 11), which still had the scaler.

| Where | What ran | When | What it shows |
|---|---|---|---|
| A real PC (the maintainer's laptop with Intel Arc graphics, Windows 11, the Steam game) | The walk of 1.1.0-rc.1 (loader 11): the self-test kit (six PASS, 282 checks), the first test on a copy, `doctor`, install at 2560x1440 and 1920x1200, every size on two screens, `run`, `verify`, `report`, the HUD pinned (67 controls moved, 3 stretched), the save fix observe then on, a direct start, `uninstall`; interface scaling `on` failed ([below](#questions-only-this-test-can-answer)) | 2026-12-16 | Everything but the scaler behaved as written, with loader 11, on one PC |
| CI, GitHub's Windows and Linux machines | The Windows gate with `eng/loader-run.ps1` (all 50 scenarios of loader 11, runs 49845606506 and 49852551613), Microsoft's compiler (`msvc-compiles`), the release run of v1.0.0 | Last green on 2026-12-16 | The stand-in game, not the real one. The changes of 2026-12-16 that made loader 12 did not run in CI until the next row: the Actions minutes ran out on 2026-12-16, and the repository became public (free standard runners) on 2026-12-17 ([releasing](releasing.md#before-the-repository-was-public-2026-12-15-to-2026-12-17)) |
| CI, GitHub's Windows machine, once the repository was public | `eng/loader-run.ps1` with loader 12: 48 scenarios on `main` (run 50046920980) and all 54 of this change (run 50048396346); the Windows-only tests (`RealLinkTests`, `RealConsoleEscapesTests`, `RealRegistryValueTests`, `WindowsAdapterTests`, `WindowsConsoleTests`); Microsoft's compiler | 2026-12-17 | Loader 12 in the stand-in game, every refusal scenario included (the log breaking after `applying`); not the real game |
| The development Mac only | `pwsh eng/verify.ps1`: the unit and command-line tests, 129 end-to-end tests on a simulated PC (three of them Windows-only, skipped there), the loader's host tests with the address and undefined-behaviour checkers, the contract cases (both readers to the same digest), the cross-built loader 14 equal to `native/LOADER.lock` | 2026-12-22 | Checked by unit tests on a simulated PC; the loader's portable parts on the build machine |
| The same real PC (`doctor` names its graphics "Intel(R) Arc(TM) 140V GPU (8GB)"; the desktop at 3840x2160 60 Hz) | [The PC check of loader 12](#the-pc-check-of-loader-12) with 1.1.0-rc.2 (loader 12, the loader 1.1.0 ships): the self-test kit (five PASS), a fresh install, widescreen and the HUD at two sizes with a fight and save and load, the save fix observing, the crash guard, plain output in the legacy console, `doctor` in an administrator terminal, `report`, `uninstall` | 2026-12-17 | Loader 12 behaved as written, on one PC. One start after the fresh install stayed black ([known issues](known-issues.md#movies-are-black-with-widescreen)) |
| The same real PC | [The PC check of loader 13](#the-pc-check-of-loader-13) with 1.2.0-rc.1 (loader 13, the loader 1.2.0 ships): an update over 1.1.0 without uninstalling, a fresh install, widescreen and the HUD with a save, the save fix observing, the crash guard, the legacy console, `doctor` as administrator, `first-test.ps1` under Windows PowerShell 5.1, the guides' crash-dump steps, the self-test kit, `report`, uninstall keeping the logs | 2026-12-18 | Every step as written, by the maintainer's account; one `relight report` read by us (loader 13's timed lines, the kept logs, Windows' hang record of 2026-12-17). No black start |
| CI, GitHub's Windows machine | `eng/loader-run.ps1` with loader 13: all 59 scenarios (run 50369265580) | 2026-12-18 | Passed |
| CI, GitHub's Windows machine | `eng/loader-run.ps1` with loader 14: all 64 scenarios (run 50943150765); before the fix, loader 13 failed the five new ones as planned (run 50912275709) | 2026-12-22 | Passed; loader 14 in the stand-in game only, not the real one |
| **Not yet** | whether Windows' Administrator protection changes what `doctor` sees; AMD, NVIDIA, Windows 10, other mods | | [Not yet verified](#not-yet-verified) |

### The PC check of loader 13

On 2026-12-18 the maintainer walked a shortened check on the same PC with the candidate 1.2.0-rc.1 (the draft
pre-release of the tag `v1.2.0-rc.1`, its zip scanned clean on VirusTotal with `relight.exe` and loader 13):
an update over the installed 1.1.0, a fresh install, widescreen and the HUD with a save, the save fix observing,
the crash guard and `relight.died.log`, the legacy console, `doctor` in an administrator terminal, `first-test.ps1`
under Windows PowerShell 5.1, the guides' crash-dump steps, the self-test kit, `report`, and uninstall. Every step
went as written, by the maintainer's account; few reports were kept. The one `relight report` read by us (20:12 UTC)
shows loader 13's timed lines (`applying t=`, `k1dc t=`, `gate t=`, `alive t=` about every 5 s, `exit t=`), a
session that reached `healthy` with the HUD pinned at 1920x1200, that session's logs moved into `kept-logs\` by
the uninstall, and Windows' record of the hang of 2026-12-17 read as "not responding ... 24.6 s" after its start.
It also showed that `verify` kept warning about that hang after later starts closed normally before `healthy`;
1.2.0 counts an orderly close after ten seconds as a good start too.
After the release was published (2026-12-18), the maintainer ran the released `relight-1.2.0-win-x64.zip`, as
downloaded from GitHub, on the same PC; it checked out, by the maintainer's account.

### The PC check of loader 12

About 30 minutes on the test PC, with the zip `pwsh eng/pack.ps1` builds (and the kit from `-SelfTest`), after
the first green public CI run (2026-12-17). Each step is a shortened step of [the walk below](#first-run-on-a-real-pc):

| # | Do | What you should see |
|---|---|---|
| 1 | `.\relight install` over the 1.1.0-rc.1 install, if it is still there | `status` first notes the interface settings of an earlier version; the plan takes them out of `relight.cfg`; afterwards no `ui=`, `uifonts=` or `uirows=` line, and `about` names loader 12 |
| 2 | Otherwise a fresh `.\relight install --resolution <size>` | "Relight is installed." |
| 3 | Widescreen and the HUD at two sizes (for example 2560x1440 and 1920x1200): load a save, a fight, save and load | The log starts `relight-loader 12`; `hud pinned ...`; the combat queue whole in the middle; no `ui` line in the log |
| 4 | The save fix observe (steps 37 to 39) | `savefix observed ...` lines, saving as before |
| 5 | End the game from Task Manager within 30 seconds, then start it directly (`swkotor.exe`, without Steam) | The direct start runs without Relight's changes (`stopped: the last start did not finish`); `verify` says so |
| 6 | The self-test kit, `run-all.cmd` | Five PASS |
| 7 | Colours in the old console: in the console window's properties tick "Use legacy console", open a new one, `.\relight doctor` | Plain text without escape codes such as `←[32m` (colours only where the console can show them) |
| 8 | The guides' crash-dump steps, in an elevated terminal, and `.\relight doctor` there | The steps as the guide says; `doctor` says "Not run as administrator" `[FAIL]` with advice. Note whether Windows' Administrator protection is on (still an open question) |
| 9 | `.\relight uninstall` | "Relight is removed. The game is as it was before." |

**Done on 2026-12-17.** The maintainer walked it on the same test PC as before (a laptop with Intel Arc graphics,
`doctor` names it "Intel(R) Arc(TM) 140V GPU (8GB)", Windows 11, the Steam game, the desktop at 3840x2160 60 Hz),
with the candidate 1.1.0-rc.2: loader 12, the loader 1.1.0 ships (SHA-256 `03140DFA...6541F58`). Every section
passed, as reported by the maintainer:

- the self-test kit: five PASS;
- a fresh install (step 2), after 1.1.0-rc.1 had been uninstalled with its own exe;
- widescreen and the HUD pinned at two sizes, with a fight and saving and loading. `verify` showed (photos):
  "Graphics fix loaded; Intel driver workaround in: 134 program(s) handed over ...; widescreen 2560x1440 in place;
  HUD pinned to 2560x1440 (67 element(s) ...)", the graphics fix reported "hooks installed=28/28", and "The install
  is whole";
- the save fix observing;
- the crash guard: a start ended from Task Manager, then a start without Steam ran without the changes;
- plain output in the legacy console;
- `doctor` in an administrator terminal refused with "Not run as administrator";
- `report`, and `uninstall`.

One problem, once: on the very first start after the fresh install the movies and music played but the screen
stayed black, and the game was ended. The crash guard counted that start as one that died and ran the next start
without Relight's changes, as designed. After `uninstall` and a new `install` (which reset the guard) every start
was normal at the same settings. The loader's log of that start was not kept (uninstall removes it, and the next
start had written over it). On 2026-12-18 the PC's own records of that start were read: Windows recorded an
"Application Hang" for `swkotor.exe` 25 seconds after it started ("stopped interacting with Windows and was
closed"). So the game's window stopped answering while its sound went on. The cause is still not proven: the
game's own black screen around the switch of screen mode for movies, which Relight's changes do not touch, and the
graphics fix stalling while it takes over how pictures are shown both fit
([known issues](known-issues.md#movies-are-black-with-widescreen)).

Not walked in this check: the guides' optional crash-dump steps (step 8 ran only `doctor`), and `first-test.ps1`
under Windows PowerShell 5.1. Whether Administrator protection was on was not noted.

## Not yet verified

What is verified so far:

- On the build machine, by the gates: the unit tests, 128 end-to-end tests, seven fuzz targets and the contract
  cases.
- In the real game, on one PC (a laptop with Intel Arc graphics, Windows 11, the Steam game): what
  [the walk below](#first-run-on-a-real-pc) marks "Done", with the candidate named there, and
  [the PC check of loader 12](#the-pc-check-of-loader-12) (2026-12-17) and
  [the PC check of loader 13](#the-pc-check-of-loader-13) (2026-12-18).

Four groups of items have left this list since it began.

On 2026-12-15 the 41 stand-in scenarios of `eng/loader-run.ps1` ran on GitHub's Windows machine in CI (runs
49560710607 and 49611853690), all 41 passing. Among them are two of the loader's refusal paths that play cannot
trigger: a log that cannot be created (a read-only log file), and a missed start gate with widescreen on. The CI
and release workflows ran, and Microsoft's compiler built the loader (`msvc-compiles`). All of that was the
stand-in game on GitHub's machine, not the real game.

On 2026-12-16 the six stand-in scenarios added that day ran in CI (run 49799360848), all passing:

- a previous log another program holds (error 32) or has partly locked (error 33);
- a graphics-fix file over 64 MiB, and one of exactly 64 MiB;
- a late game without widescreen (the gate still reached), and one later than the wait limit (the gate missed).

In the same run the `msvc-compiles` job read the version resource of the loader Microsoft's compiler built, as
Windows reads it, and found it as `version.rc` says. The stand-in library's, which has none, was refused as it
should be.

On 2026-12-17 loader 12 ran in the real game for the first time, in
[the PC check of loader 12](#the-pc-check-of-loader-12), and the legacy console's plain output and the refusal
of `doctor` in an administrator terminal were seen there. That is one PC; the rows below that name other PCs stay
open.

On 2026-12-18 [the PC check of loader 13](#the-pc-check-of-loader-13) ran `first-test.ps1` under Windows
PowerShell 5.1 (the guides' `powershell` command) and the guides' crash-dump steps on the same PC, as written, by
the maintainer's account. Whether Windows' Administrator protection was on is still not on record.

Still open:

| What | Why not yet | How it will be verified |
|---|---|---|
| Four rare paths on Windows that no test reaches: a patch across a page boundary; the "Steam still unwrapping" refusals; the failure branches of switching the HUD pinning on (`apply_interface`); a negative number in `log_signed` | Neither a stand-in scenario nor the host tests can set them up | Not planned; a public limit. Each is small and reviewed by hand |
| In `first-test.ps1`: a Steam folder reached through a junction, on a real PC | `first-test-test.ps1` covers it with a real junction in CI (2026-12-17); nobody has set a PC up for it | A junction by hand on a PC |
| Whether Windows' Administrator protection changes what `doctor` sees | `relight doctor` in an administrator terminal was seen on 2026-12-17 and 2026-12-18: it refused with "Not run as administrator". Whether Administrator protection was on was not noted either time | A run of `doctor` as administrator on a PC with Administrator protection known to be on |
| AMD and NVIDIA graphics; older Intel graphics (not Arc); Windows 10; other mods next to Relight | The project has one test PC | Players' reports through the guides ([Intel](guides/intel.md), [AMD](guides/amd.md), [NVIDIA](guides/nvidia.md)); an AMD test from the public release |
| The save fix on other PCs and game builds | It ran on one PC (1.1.0-rc.1, 2026-12-16): observe over three saves, then on for three sessions, nothing refused. It can damage saves if it is wrong for a game build, so it stays experimental and off by default | Players who send an observe log ([below](#the-save-fix-observe-first)) |

## First run on a real PC

Players who want to try Relight on their own PC, and tell the project how it went, follow the guide for their
graphics card ([Intel](guides/intel.md), [AMD](guides/amd.md), [NVIDIA](guides/nvidia.md)): AMD and NVIDIA
have not been tried by the project yet, so such a report is how they get tested. The walk below is the
project's own, longer check list.

This is the walk for a first test of a new version on a real PC: Windows 10 or 11, the Steam
version of the game, best on a PC with Intel or AMD graphics (the fix the graphics part brings is
for them), and for some steps a second screen. `<version>` below is the version in the zip's
name. It is one list; do it in order. Each stage adds one layer, so the first line that is
missing from a log names the layer that failed. Expect surprises, and treat every one as a
finding.

**Where the walk stands for 1.2.0.** It has been walked on one PC only: a laptop with Intel Arc graphics
(Intel driver 32.0.101.8991), Windows 11, with a 1920x1200 panel, a 4K monitor and a 16:9 monitor. On 2026-12-16
the maintainer walked the candidate 1.1.0-rc.1 (loader 11) through every feature and every size, and reported
all of it fine except interface scaling `on` (below), which loader 12 removes. Loader 12 itself had the shorter
[PC check of loader 12](#the-pc-check-of-loader-12) on 2026-12-17, with 1.1.0-rc.2, and loader 13 the
[PC check of loader 13](#the-pc-check-of-loader-13) on 2026-12-18, with 1.2.0-rc.1 (the last two rows).

In the table, "Done" names the candidate a step was seen with. "Open" means nobody has done it, or no result is
on record.

| Part of the walk | State | With |
|---|---|---|
| Stage 0, the self-test (steps 5 and 6; optional, for developers) | Done: five PASS; then all six of 1.1.0-rc.1, 282 checks, none failed; then loader 12's five, five PASS; then loader 13's, as written | 1.0.0-rc.9 (2026-12-14); 1.1.0-rc.1 (2026-12-16); 1.1.0-rc.2 (2026-12-17); 1.2.0-rc.1 (2026-12-18) |
| Stage 1, install and restore on a copy (steps 7 to 10) | Done: install, verify and a byte-exact restore on the copy; `first-test.ps1` Prepare, Check and Finish all ok | 1.0.0-rc.5 (2026-12-13); 1.1.0-rc.1 (2026-12-16) |
| Stage A, steps 11 to 18: install, the first start, the graphics fix, the crash guards, the workaround for Intel's driver | Done: no crash, the fix's lighting, 67 programs for each drawing context handed over terminated; `verify` and `doctor` fully green | 1.0.0-rc.8 and rc.9 (2026-12-14) |
| Stage A, step 12a (the refusal of an elevated run), steps 20 and 21 (`enabled=0`; Steam's file check) | Done: the maintainer reported every feature as tested with 1.1.0-rc.1 (2026-12-16); no separate result for this step is in that day's report zips | 1.1.0-rc.1 |
| Stage B, steps 22 to 25 at 1920x1080, 1920x1200 and 3840x2160 | Done: the start gate reached, widescreen in place | 1.0.0-rc.8 |
| Stage B at 2560x1440 | Done | 1.0.0-rc.9 |
| Stage B at 1600x900, 1680x1050 and 2560x1600 (and again at the other four) | Done: all seven sizes offered and fine on the laptop's 16:10 screen and on a 16:9 monitor (the maintainer's report) | 1.1.0-rc.1 (2026-12-16) |
| The saving routine, points 1 to 9 | Done: saving and loading worked, also with an old save from Steam Cloud | 1.0.0-rc.8 and rc.9 |
| The saving routine's memory check (point 10); steps 27, 29 and 30 (Alt-Tab, two screens, movies) | Done: the maintainer reported every feature as tested with 1.1.0-rc.1 (2026-12-16); no separate result for this step is in that day's report zips. High graphics settings (8x anti-aliasing among them) worked with 1.0.0-rc.8 | 1.1.0-rc.1 |
| Steps 31 to 34, the crash guard by hand | Done: the maintainer reported every feature as tested with 1.1.0-rc.1 (2026-12-16); no separate result for this step is in that day's report zips. In the test of 1.0.0-rc.5 the guard counted a real crash and kept everything out of the next start | 1.1.0-rc.1 |
| Step 35, a direct start of `swkotor.exe` without Steam | Done: it works (the maintainer's report) | 1.1.0-rc.1 (2026-12-16) |
| The save fix, steps 37 to 41 (observe) | Done on one PC: observe over three saves, no buffer handed out again or changed; then on, three sessions, 25 buffers freed in all, none refused | 1.1.0-rc.1 (2026-12-16) |
| Stage C, the HUD, steps 42 and 43 | Done with the first rule (two halves): pinned at 1920x1080, 1920x1200 and 2560x1440, combat and dialogue fine, one flaw (the combat queue's icon alone at the right edge). The three-column rule of 1.0.0: seen on the same PC at 2560x1440 and 1920x1200, the combat queue whole in the middle | 1.0.0-rc.9; 1.0.0-rc.10 |
| Stage C, steps 44 and 45 (`--hud original`; 1920x1080 on a 4K screen) | Done: the maintainer reported every feature as tested with 1.1.0-rc.1 (2026-12-16); no separate result for this step is in that day's report zips (the transcript shows `--hud original` refused together with the interface scaling of that candidate) | 1.1.0-rc.1 |
| Stage D of 1.1.0-rc.1 (interface scaling; removed since, so the stage is gone) | Observe done at 2560x1440 and 1920x1200 (the census held, but for `computercamera`). The scaler failed: it stopped at the first panel, and clicks then landed beside the buttons ([below](#questions-only-this-test-can-answer)) | 1.1.0-rc.1 (2026-12-16) |
| Sending the results (steps 46 to 48) | Done: the report zips and notes of the tests are what these docs cite | 1.0.0-rc.8, rc.9 |
| Taking it out again (steps 49 to 52) on the Steam install | Done: `relight uninstall` on the Steam install put the game's own `binkw32.dll` back, removed every file and setting it had added and the logs the game wrote, and kept the seven saves copies. Also with 1.0.0-rc.11 (next row) | 1.1.0-rc.1 (2026-12-16) |
| A short check of the code of 1.0.0 (loader version 10), not the whole walk: `relight uninstall` and `relight status` on the Steam install, then install and play at 2560x1440 and 1920x1200 | Done: after uninstall, `status` named the video library as the game's own (the recognition by export table, names and ordinals: the first time on a real PC); a fight with the combat queue whole in the middle and the target arrows at the screen's edges; saving and loading; `verify` and `doctor` green; `report` made | 1.0.0-rc.11 (2026-12-15) |
| [The PC check of loader 12](#the-pc-check-of-loader-12), not the whole walk: a fresh install, widescreen and the HUD at two sizes, the save fix observing, the crash guard, the legacy console, `doctor` elevated, `report`, `uninstall` | Done: every section passed (the maintainer's report). The first start after the fresh install stayed black and was counted by the crash guard; every start after a new install was normal ([known issues](known-issues.md#movies-are-black-with-widescreen)) | 1.1.0-rc.2 (2026-12-17) |
| [The PC check of loader 13](#the-pc-check-of-loader-13), not the whole walk: an update over 1.1.0, a fresh install, widescreen and the HUD with a save, the save fix observing, the crash guard and `relight.died.log`, the legacy console, `doctor` elevated, `first-test.ps1` under Windows PowerShell 5.1, the guides' crash-dump steps, the self-test kit, `report`, uninstall | Done: every step as written (the maintainer's report); one `relight report` read by us. No black start. Afterwards the released 1.2.0 zip, as downloaded from GitHub, ran on the same PC | 1.2.0-rc.1 (2026-12-18); 1.2.0 |

Not walked at all: any PC with AMD or NVIDIA graphics, older Intel graphics, and Windows 10.

The newest candidate on the PC is 1.2.0-rc.1 (2026-12-18, loader version 13, the loader 1.2.0 ships), in the
shorter PC check of loader 13; the released 1.2.0 zip ran there after it. Before it, 1.1.0-rc.2 (2026-12-17, loader
version 12) had the PC check of loader 12. The last walk in full was of 1.1.0-rc.1 (2026-12-16, loader version 11). The
report zips and the PowerShell transcript of that day are its record, and the maintainer's word for the steps
they do not show. Before it, 1.0.0-rc.11 (2026-12-15), the code of 1.0.0 (loader version 10), had a short check
too.

**The rule for the whole walk:** when a step does not show what the table says, stop. Run
`.\relight report`, take a screenshot, and go to [Backing out completely](#backing-out-completely).
Do not go on to the next stage.

### Preparation

| # | Do | What you should see |
|---|---|---|
| 1 | On the PC: Windows 11, the game installed from Steam with no other mods, started once and closed | The game's main menu appeared once, so `swkotor.ini` exists |
| 2 | Copy to the PC: `relight-<version>-win-x64.zip` and `SHA256SUMS.txt`. A developer who wants stage 0 also copies the self-test kit, built with `pwsh eng/pack.ps1 -SelfTest` ([above](#the-stand-in-game)) | Two files in one folder (three with the kit) |
| 3 | In that folder, right-click an empty place > "Open in Terminal": `Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256` | The number equals the zip's line in `SHA256SUMS.txt` (capital or small letters make no difference). The kit is not a release file and has no line there |
| 4 | Unzip the tool zip into a folder of its own, anywhere outside the game folder (and the kit, if you have it, into another) | A folder with `relight.exe`, `first-test.ps1` and the folder `guides` (and a folder with `run-all.cmd`) |

**What Windows may show, from here on.** The files are new and unsigned. SmartScreen may say
"Windows protected your PC": choose "More info", then "Run anyway", and note that it happened.
If Smart App Control blocks a file outright, or an antivirus program removes one, stop: that is
a finding. Note the product, the file and the exact words. Never switch protection off and
never add an exclusion for this test. What scanners are known to say about the loader:
[security.md](security.md#what-antivirus-scanners-say-about-relight).

### Stage 0 (optional, for developers): the self-test, before anything touches the game

A player skips this stage: the self-test kit is not part of a release. A developer who tests a new loader
builds the kit (`pwsh eng/pack.ps1 -SelfTest`) and runs it first.

| # | Do | What you should see |
|---|---|---|
| 5 | In the self-test folder, double-click `run-all.cmd` | Five lines ending in `PASS`: crash guards and graphics fix; widescreen and the start gate; the HUD pinning; save fix; the workaround for Intel's driver |
| 6 | Open the result files (`result-1-basic.txt`, `result-2-widescreen.txt`, `result-3-hud.txt`, `result-4-savefix.txt`, `result-5-gl.txt`) | Each has `fakegame: PASS` and `fakegame exit code: 0`. The logs start with the loader's version (`relight-loader 10` in 1.0.0, `12` in 1.1.0, `13` in 1.2.0) and have `applying t=`, `k1dc loaded`, `k1dc nul guard in` and `memfix applied 4/4`; the second also `gate reached`, `wide applied 1920x1200`, `gate released held=N ms`; the third also `hud hooks in` and `hud applied`, and after `done`: `applying hud`, three `hud control` lines (the middle one moved by half), one `hud stretch` line and `hud pinned mipc28x6 800x600 to 1920x1200: moved=3 kept=1 stretched=1`; the fourth also `savefix applied mode=on` and `savefix freed=3 saves=1 hits=5 refused=2 disarmed=0`; the fifth also a line `k1dc nul guard handed=N calls=N terminated=N ...` with `terminated` above 0 and `nomem=0` |

Any `FAIL`, or an error window from Windows: stop here. Keep the result files and send
them; the game has not been touched. This is where a new loader runs first, in a stand-in game,
so a failure here is the most likely one of the whole walk, and the cheapest.

### Stage 1: install and restore on a copy of the game, without starting it

`first-test.ps1` (in the folder with `relight.exe`) copies the Steam game folder to
`C:\RelightTest\swkotor`, keeps Relight's data in `C:\RelightTest\relight-data`, and runs every
`relight` command with `--game-dir` on that copy. The Steam install is only read. It proves that
install changes exactly what it says (and keeps the game's own `binkw32.dll` byte for byte), that
`verify` and `report` work, and that `restore` leaves the copy byte for byte as it was. The copy
is never started: Steam's copy protection runs the game only from the folder Steam installed it
in, and starting a copy ends in "Application load error 5:0000065434"
([known issues](known-issues.md#steams-application-load-error-50000065434)). The first game start
with Relight is stage A, on the Steam install. It needs about as much free space as the game
(it checks first), no administrator rights and no network. Another place on a local drive (not a
network path): add `-Work D:\Somewhere` to each of the three calls (steps 7, 9 and 10). The work folder must be new,
empty, or one an earlier run of the script made (it leaves `relight-first-test.marker` in it): the
script empties it, so it refuses a drive, your home folder, a folder that holds the game or your
home folder, and any other folder with files in it. Emptying it never follows a link: a junction or
symbolic link inside is removed as a link, and a work folder that is itself a link is refused. The game not found: add `-SteamGame "<game folder>"` to step 7.
Each stage writes its result (`result-Prepare.txt`, `result-Check.txt`) into the work folder;
`Finish` counts them, so a stage that failed or was skipped cannot end in `RESULT: PASS`.
`before.json` also records whether Windows' Fault Tolerant Heap is on for the game's exe or the
copy's (HKCU and HKLM): under it, a save-fix observe run proves nothing.

| # | Do | What you should see |
|---|---|---|
| 7 | In a terminal in the folder with `relight.exe`: `powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Prepare`, and type `yes` when asked | First `PowerShell language mode: FullLanguage` (in `ConstrainedLanguage` mode, set by an application control policy, it says so with a `FAIL` line and stops before anything is touched: then do the steps by hand); the game folder, the copy and the data folder are named; "Copying (a few minutes)...", "Taking fingerprints..."; `ok    no Fault Tolerant Heap on the game's exe` (a `NOTE` line instead: write it down); then `relight doctor`, `install --yes` and `verify`, each followed by `ok    exit code ...` (`install` and `verify` with 0); no `FAIL` line; it ends with "Do NOT start the copy" and "Go on with -Stage Check" |
| 8 | Do not start `C:\RelightTest\swkotor\swkotor.exe` | Nothing to see. Started anyway, Steam shows "Application load error 5:0000065434": expected, not a fault of Relight. Windows may load Relight's loader before Steam refuses, so step 9 may then show a `NOTE` naming files a game start writes (the loader's log): write it down; it is not a failure |
| 9 | `powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Check` | "Comparing the copy..."; `ok    the copy differs from how it started only by what install puts in:` and the list (`changed: binkw32.dll`, `new: relight_bink.dll`, `new: relight\k1-modern-driver-compatibility.asi`, `new: relight\LICENSES.txt`, `new: relight\relight.cfg`, and perhaps `changed: swkotor.ini`); `ok    relight_bink.dll is the game's own binkw32.dll, byte for byte`; `ok    binkw32.dll in the copy is Relight's loader`; `ok    no file a game start writes in the copy`; `relight verify` with exit code 0; a report zip written to `C:\RelightTest` (keep it) |
| 10 | `powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Finish` | `relight restore --purge --delete-saves-backup --yes` with exit code 0; "every file of the copy is exactly as it was" (the copy was never started, so any difference is a FAIL); the compatibility setting as it was; Relight's data folder gone; `ok    the earlier stages (Prepare, Check) passed their checks`; `RESULT: PASS` |

Optional, after a pass: steps 7 to 10 again with `-Resolution <size>` (your screen's size, for example 1920x1080) added to step 7, to check a
widescreen install on the copy too (files and settings only; the copy is still not started). Then
delete `C:\RelightTest` (keep the report zips).

### Stage A: the graphics fix and the crash guards

From here on Relight works on the Steam install itself, and step 17 is the first time the game
starts with Relight's loader. Relight's undo is the safety net: `.\relight uninstall` (or
[Backing out completely](#backing-out-completely)) puts the game's own files back, as stage 1
proved on the copy. Open a terminal in the folder with `relight.exe` (as in step 3). Commands are
typed as `.\relight ...`.

| # | Do | What you should see |
|---|---|---|
| 11 | `.\relight --version`, then `.\relight about` | The version in the zip's name. `about` names the source commit. Under "INSIDE THIS COPY", the loader's sha256 equals the `sha256=` line of `native/LOADER.lock` in the source. No developer-build warning |
| 12 | `.\relight doctor` | No `[FAIL]` lines; "This copy of Relight" says "Whole"; "Not run as administrator" is `[ok]` |
| 12a | Open a second terminal with "Run as administrator" in the same folder: `.\relight doctor`, then `.\relight install --dry-run`; close that terminal | `doctor`: "Not run as administrator" is `[FAIL]` with advice; `install` is refused with exit code 3 and the advice to use a normal terminal; nothing changed. Note whether Windows' Administrator protection is on (Windows Security > Account protection) |
| 13 | `.\relight status --json > status-before.json` and keep the file | It contains `"kind": "Original"` under `bink`, and `bink.sha256` (needed again in step 51) |
| 14 | `.\relight install --dry-run` | A nine-step plan (one more step for each old compatibility mode set on `swkotor.exe` for your account, such as `WINXPSP3` or `640X480`, which install takes off; note them); nothing changed (`.\relight verify` says not installed) |
| 15 | `.\relight install`, answer `y` | Ends with "Relight is installed."; `echo $LASTEXITCODE` prints 0 |
| 16 | Wait ten seconds, `.\relight verify` | "The install is whole." Windows Security > Protection history shows nothing new |
| 17 | `.\relight run`. When the game is up, load a save, look around, quit the game | "Asked Steam to start the game.", then "Waiting for the game to appear...". The game starts. Walls and characters are lit; grass on Dantooine has no streaks; a movie plays. After you quit: "The game has been closed." and the verify screen. If `run` says the game did not appear, start the game from Steam yourself, note it, and use `.\relight verify` afterwards |
| 18 | `.\relight verify` | "Last game start": graphics fix loaded, crash guards applied, `hooks installed=28/28`, accepted by the game, "Intel driver workaround in: N program(s) handed over terminated" with N above 0. "Windows crash record": no crash recorded (or older records only, named as from before the last good start) |
| 19 | [The saving routine](#the-saving-routine) at the game's own size | Every check of the routine as written there |
| 20 | In the game folder, `relight\relight.cfg`: change `enabled=1` to `enabled=0`, start the game, quit | Looks as it did before Relight. `.\relight status` shows a note: switched off in its settings file. `.\relight verify`: "The loader stopped: switched off in relight.cfg" (`[warn]`, nothing broken). Then `.\relight install`: its notes say it switches Relight on again |
| 21 | Steam > the game > Properties > Installed Files > "Verify integrity of game files", then `.\relight status` | It says the game's own video library is back (reverted by Steam). `.\relight install` puts the loader back; `.\relight verify` is whole again |

If step 17 fails (no start, a crash, a wrong picture): first `.\relight report` (the next start
writes over the loader's log of the one that failed), and note whether a movie was playing when
it died: the start-up movies play in the crash guard's first half minute, and the game's own
"fullscreen bug" crashes there without any mod ([known issues](known-issues.md#the-movie-fullscreen-bug)
says how to tell, by turning the movies off once). Then start the game once more, then
`.\relight verify` (it says what the crash guard did, and what Windows recorded), then
`.\relight report` again.

### Stage B: widescreen

Only after stage A has passed.

| # | Do | What you should see |
|---|---|---|
| 22 | `.\relight status --json` | `exe.startCalls` lists at least one function (keep the list); `display.modes` lists your screen's modes |
| 23 | On the built-in screen (or the only one): `.\relight install --resolution <size> --dry-run` with the screen's width and height (for example 1920x1080), then without `--dry-run`. Name the size; do not use `native`: a laptop panel may run at a size that is not one of the seven (2880x1800, for example), and `native` would then be refused | The plan sets that Width and Height and a RefreshRate your screen offers; exit code 0 |
| 24 | Start the game from Steam, load a save | It runs at that size. Menus are small and centred; the mouse lands where it points; the 3D view fills the screen. The HUD runs along the screen's edges: minimap top-left, menu buttons top-right, party portraits bottom-left, action bar bottom-right, and in a fight the combat queue in the middle of the bottom row. Take a photo or screenshot of the whole screen |
| 25 | `.\relight verify` | "Last game start": `widescreen <size> in place` and "HUD pinned to <size> (N element(s) moved)". In `relight\relight.log`: `gate reached`, `wide applied <size>`, `gate released held=N ms` (note N), `hud hooks in`, `hud applied`; then, from the moment the save has loaded, `applying hud`, the `hud control` and `hud stretch` lines and `hud pinned mipc28x6 800x600 to <size>: moved=N kept=M stretched=K` |
| 26 | [The saving routine](#the-saving-routine) at that size, with the memory check | Every check of the routine; note the two memory numbers |
| 27 | In the game, in full screen: Alt-Tab to the desktop and back, twice | Note how long the game takes to come back, and any freeze or black picture. A slow return is the game's own (it reloads everything; [known-issues.md](known-issues.md)) |
| 28 | If there is a second screen, connect it. On it: `.\relight install --resolution <size>` for each of 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 and 3840x2160 that it offers (a refused size names the ones it does offer). At each: steps 24 and 25, and at 3840x2160 the saving routine with the memory check | Same as 24 and 25 at each size, with a photo of the whole screen each time. At 1600x900 the log names the 1600x1200 layout (`mipc216x12`). At 3840x2160 the interface is tiny (expected); look at the menus' background textures: note any small squares or blocks in them, with a screenshot. After switching screens without reinstalling, `.\relight doctor` warns that the saved size is not offered |
| 29 | With both screens on, play a few minutes on one of them | Note whether the mouse can leave the game onto the other screen (expected: it can; [known-issues.md](known-issues.md)) and whether the picture goes black |
| 30 | In the game: anti-aliasing on; watch a movie (it switches the screen to 640x480 and back, as the original game does) | Note anything odd: a black rectangle, a wrong size after the movie, a movie that does not show. Do not change the size in the game's options: that is a documented limit, not part of this test |
| 31 | Quit within 30 seconds of starting, then start again | Normal start: quitting cleanly is not a strike |
| 32 | End the game from Task Manager within 30 seconds of starting; `.\relight verify` | `[warn]` "The last start did not finish"; it says the next start runs once without Relight's changes |
| 33 | Start the game, wait for the main menu, quit normally. Start it again and end it from Task Manager within 30 seconds; `.\relight verify` | The first of these starts runs without Relight's changes (its log says `stopped: the last start did not finish`). After the second: `[FAIL]` "That is the second time in a row" |
| 34 | `.\relight report`, then `.\relight install` | The plan has the step "Reset the crash guard"; afterwards `relight\relight.previous.log` holds the old log, and `.\relight verify` says the game has not been started since install |
| 35 | Close Steam, start `swkotor.exe` from the game folder | Steam starts the game; widescreen still applies (or verify says "too late") |
| 36 | `.\relight verify` | "The install is whole." |

If step 25 says `gate missed` or "too late": widescreen did not apply on that start and the
game ran small. Nothing is broken. Send the report: the answer decides the next step.

### The saving routine

Done at each size the walk names (steps 19, 26, 28). It looks for the save problem described in
[known-issues.md](known-issues.md), first without the save fix.

1. Look up the quick-save key in the game's own options (the keyboard settings) first; do not
   assume which key it is.
2. Save by hand into a **new** slot. Give it a name with the size, for example `1200 manual`.
3. Save by hand again, **over** that same slot.
4. Quick-save with the key from point 1.
5. Make an autosave: walk through an area transition (a door or exit that loads another area).
6. Quit the game to Windows. Start it again.
7. Load each of the four saves in turn: the overwritten manual save, the quick-save, the autosave
   (and any older save you care about).
8. In the save list, each save's picture shows the scene where it was saved: not black, not
   garbled, not another save's picture.
9. In the game folder, `saves`: each save's folder holds `SAVEGAME.sav`, `savenfo.res` and
   `Screen.tga`.
10. **The memory check** (where the walk asks for it): Task Manager > Details, find `swkotor.exe`
    and note its memory. Make 20 saves (quick-saves are fine). Note the memory again. Write down
    both numbers and the size.

A save that does not load, a missing `SAVEGAME.sav`, or a crash while saving: stop, and
`.\relight verify` (it reads what Windows recorded), then `.\relight report`.

### The save fix: observe first

Only after stages A and B, with widescreen on. The save fix is experimental and can damage saves
if it is wrong for this game ([ADR 0016](adr/0016-fixes-from-kmrp-research.md)). This stage only
**watches**; it changes nothing about saving.

| # | Do | What you should see |
|---|---|---|
| 37 | `.\relight install --save-fix observe` (keep the widescreen size: it is kept when not named) | The plan says "save fix observing", and under "Good to know" that it changes nothing about saving. `.\relight status`: "Save fix: observing (changes nothing)" |
| 38 | One session: play, make about 20 saves of all four kinds from the saving routine, at least two of them a minute or more apart, then quit normally | Saving behaves as before |
| 39 | `.\relight verify` | "Last game start" has "save fix observing: N save buffer(s) looked at over M saves, ..." (M at least 2). In `relight\relight.log`: `savefix code after the site 0x005DDE32:` with lines of hex, `savefix function 0x006FB7B2 callers=N`, `savefix other function 0x006FA390 ...`, `savefix applied mode=observe`, and `savefix observed saves= hits= distinct= repeats= changed= refused=` lines, the last one just before `exit` |
| 40 | `.\relight report`, and send it | The zip holds that log. This is the log that shows whether the game frees the save buffer itself |
| 41 | `.\relight install --save-fix off` | "Save fix: off" |

**`--save-fix on` comes only after the developer has read that log and said so.** It is not
part of this walk. When it comes: the plan shows the warning in full, a copy of the saves is made
first (`saves-<date>-<time>-before-save-fix`), then the saving routine with the memory check
again; verify should say "save fix ON: N buffer(s) given back". Any crash while saving, or a
verify warning about the save fix: `.\relight install --save-fix off` at once, and send a report.

### Stage C: the HUD

Only after stage B has passed. The HUD pinning was first seen in the game with 1.0.0-rc.9, under its first
rule (two halves). 1.0.0 has the three-column rule: what to look for is the combat queue, which the first rule
cut in two. Photos of the whole screen are the evidence here; take one at each step.

| # | Do | What you should see |
|---|---|---|
| 42 | At widescreen (stage B's size): load a save, then walk into another area and back; save, quit, start, load that save | The HUD stays along the screen's edges through every load and area change. Note any part that jumps back to the top-left or overlaps another, and when |
| 43 | Open and close a few full-screen menus (inventory, map), start a fight and a conversation | Menus small and centred, as without Relight; the HUD back along the edges after each. In the fight: the combat queue in the middle of the bottom row, in one piece, with the icon of the current action inside its largest circle (1.0.0-rc.9 left that circle empty and put the icon at the right edge); the combat message across the screen's width, and the box the target arrows move in as wide as the screen |
| 44 | `.\relight install --hud original`, start the game, load a save, then `.\relight verify` | The HUD in the top-left corner, as the game lays it out (the comparison photo). The log says `hud off in relight.cfg`. Then `.\relight install --hud pinned` |
| 45 | On a 4K screen: `.\relight install --resolution 1920x1080`, start the game | The screen shows 1920x1080 enlarged: the interface at the size it has on a 1080p screen, the HUD along the edges. Note whether the picture is sharp or soft (integer scaling in the graphics driver's settings makes it sharp, if offered) |

If the game crashes with the HUD pinned: `.\relight report` first, then `.\relight install --hud original`
and start again; send the report.

### Sending the results

| # | Do | What you should see |
|---|---|---|
| 46 | `.\relight report` | A list of what is in the zip, and "Written to ...": `relight-report-<date>-<time>.zip`, on the Desktop if there is one, otherwise in the current folder |
| 47 | Open the zip and look through it | User name, home folder and PC name read `<user>`, `<home>`, `<pc>` |
| 48 | Collect what to send | The report zips (this one, the one from step 40, and those from stage 1); `status-before.json` from step 13; the `result-*.txt` files from the self-test, if you ran it; the memory numbers from the saving routine; every screenshot; a note of each step that did not match, with its number; anything Windows or an antivirus program said |

Make the report while Relight is still installed, and after the last game start you want
looked at: the zip holds the loader's log of the last start (and the one before the crash guard
was last reset). On a problem in the middle of the walk, do steps 46 to 48 at once, before
backing out. **After any crash, make the report before the game is started again:** the next
start replaces the loader's log, and with it the lines that show how far the crashed start got.
Note whether a movie was playing when it died (see step 17's note). If the game closed itself with a message box (for example "R6025" or "abnormal program
termination"), take a screenshot of it and note it: after its first ten seconds the loader counts
such a close as a normal exit, not as a crash ([safety.md](safety.md), rule 9).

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

It shows its plan and asks. It puts the game's own `binkw32.dll` back first, removes Relight's
files, removes the compatibility flag, returns `swkotor.ini` byte for byte to what it was before
install, then removes Relight's record and logs and the copies of the saves. The last line reads
"Nothing of Relight is left for this game." What it leaves: nothing. Your saves in the game
folder are never touched. Leave out `--delete-saves-backup` to keep the copies of the saves; the
output then says where they are. The folder with `relight.exe` is yours to delete.

If it refuses because Relight's record cannot be read, use
`.\relight uninstall --forget-record --purge` instead (see the user guide). Whatever path it takes,
afterwards `binkw32.dll` is the game's own file, or another mod's file left untouched; it is never
missing and never Relight's loader without the game's file beside it.

**If the tool itself fails or cannot run**, the same by hand. `<game>` is the game folder
(in Steam: the game > Manage > Browse local files).

| # | By hand | Why |
|---|---|---|
| a | Steam > the game > Properties > Installed Files > "Verify integrity of game files". Or, without Steam: delete `<game>\binkw32.dll` and rename `<game>\relight_bink.dll` to `binkw32.dll` (it is the game's own file) | The game's own video library is back; nothing of Relight loads any more |
| b | Delete `<game>\relight_bink.dll` (if still there) and the folder `<game>\relight` | Relight's files: the kept original, the graphics fix, `relight.cfg`, `LICENSES.txt`, `relight.log`, `relight.previous.log` |
| c | Delete, if they were not there before Relight: `<game>\logs\K1DriverCompat.log`, `<game>\K1DriverCompat.ini`, `<game>\K1DriverCompat.toml`, `<game>\K1DriverCompat Troubleshooting.toml`; and any file in `<game>` whose name ends in `.relight-new` | Written by the graphics fix while the game ran; a half-written file of an interrupted install |
| d | Settings: copy `%LOCALAPPDATA%\Relight\games\<id>\backups\swkotor.ini` over `<game>\swkotor.ini`. Or set the screen size in the game's own options | Install changed `V-Sync`, `RefreshRate` and, with widescreen, `Width` and `Height` under `[Graphics Options]` |
| e | Registry Editor: `HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`. Find the value named after the full path of `swkotor.exe`. Remove the word `HIGHDPIAWARE` from it; if nothing but `~` is left, delete the value. If install took an old compatibility mode off (the plan said so), you may set it again in the exe's Properties > Compatibility, though the game runs better without it | The one per-user compatibility flag install added |
| f | Look into `%LOCALAPPDATA%\Relight` (the copies of your saves are under `games\<id>\backups\saves-<date>-<time>` and, if the save fix was ever switched on, `saves-<date>-<time>-before-save-fix`; keep them if you want them), then delete the folder | Relight's record, backups, logs and crash files |

After a to f nothing of Relight is on the PC. Step a alone is enough to play: the rest are
leftovers that do nothing. That Steam's file check restores `binkw32.dll` and leaves the other
files is taken from other projects' notes; it has not been observed by us.

### The save-leak diagnostic (not shipped)

Up to 1.0.0-rc.9 a third zip, `relight-diag-saveleak-<version>-win-x86.zip`, held a separate build of the
loader that writes about 10 KB of the running game's code around the save routine to
`relight\diag-saveleak.txt`. Since 1.0.0 it is not part of a release: the normal loader's observe mode (above)
logs the most important part of the same evidence itself. The source stays in `native/diag`
([its README](../native/diag/README.md)), and `eng/native.ps1` still compiles it, so it does not rot. It is
built from source only if the developer needs more than the observe log.

### Questions only this test can answer

| Question | Where the answer is | Yes looks like | No looks like |
|---|---|---|---|
| Does the start gate work on the real game? | Step 22: `exe.startCalls` in `status --json`. Steps 24 and 25: `relight\relight.log` | `exe.startCalls` is not empty; the log has `gate reached`, then `wide applied <size>`, then `gate released held=N ms`; verify says `widescreen <size> in place` | `exe.startCalls` is empty; or the log has `gate missed` and `wide not applied: ...`; verify says "too late" |
| Does the game free the save buffer itself? | Steps 38 to 40: `relight\relight.log` | `savefix observed` lines with `saves=` 2 or more and `repeats=0 changed=0`; `callers=` large for `0x006FB7B2`; nothing in the 160 bytes after the site that uses the buffer again (read by the developer) | `repeats=` or `changed=` above 0; verify says "do NOT switch the save fix on" |
| Does the HUD pinning work on the real game? | Steps 24, 25, 28 and 42 to 44: photos, `relight\relight.log` | `hud pinned mipc28x6 800x600 to <size>: moved=N kept=M stretched=K` with N above 0; `hud control` and `hud stretch` lines; on the photos the HUD along the edges, also after a load and an area change | `hud not pinned: ...` (the reason); or the line is there but a part sits elsewhere on the photo, or jumps back after a load: the `hud control` lines and the photo together say which |
| Does the workaround for Intel's driver hold on Intel Arc? (seen on the real PC with 1.0.0-rc.8, 2026-12-14; since 1.0.0-rc.9 the fix is on there by default) | `relight\relight.log`, `logs\K1DriverCompat.log`, `.\relight verify` | `k1dc nul guard in`; a counts line with `terminated=` above 0, `nomem=0`, `missing=0` and (loader 10) `declined=0`; the game reaches its menu and plays with the lighting back; verify says "Intel driver workaround in: ..." | `k1dc nul guard not in: ...`; or the game still closes 3-4 s in (another fault in the driver): `.\relight report`, then `--graphics-fix off` |
| Does the save fix's group go in on the real game? | Step 39: `relight\relight.log` | `savefix applied mode=observe` | `savefix not applied: ...` |

Answered by the PC tests (seen on the real PC, 2026-12-14):

- **The start gate works on the real game** (1.0.0-rc.8): `gate reached`, widescreen at 1920x1080, 1920x1200 and
  3840x2160; with 1.0.0-rc.9 also at 2560x1440. The real game imports three of the gate's four functions by name
  (`GetVersionExA`, `GetStartupInfoA`, `GetCommandLineA`); it does not import `GetVersion`, which is kept for
  other builds.
- **The workaround for Intel's driver holds** on one Intel Arc PC with one driver version (1.0.0-rc.8).
- **The HUD pinning works on the real game** (1.0.0-rc.9, the first rule): pinned at 1920x1080, 1920x1200 and
  2560x1440, 67 elements moved, through loads, combat and dialogue. It left the combat queue's icon alone at the
  right edge; the three-column rule answers that (seen with 1.0.0-rc.10 at 2560x1440 and 1920x1200: the combat
  queue whole, in the middle).

Answered by the walk of 1.1.0-rc.1 (seen on the same Intel Arc laptop, 2026-12-16; the report zips of that day):

- **The save fix, observe:** `savefix observed saves=3 hits=13 distinct=13 repeats=0 changed=0 refused=0`. The game
  handed none of the 13 save buffers out again and changed none, over three saves: no sign that it frees the
  buffer itself, on this PC and this game build. Not proof (Windows may leave freed memory as it was).
- **The save fix, on:** three sessions, each with `savefix freed=N saves=M hits=N refused=0 disarmed=0` (13 freed
  over three saves, 8 over two, 4 over one), saving and loading as usual, every session ending with `exit`. It
  stays experimental and off by default: one PC, one game build, a few saves.
- **Observe of the interface** (the scaler of that candidate, removed in loader 12): 38 panels written down at 2560x1440 and 37 at 1920x1200, over the main menu,
  options, load and save, a dialogue, a store, the computer, the menus in play and a fight. The census knew every
  panel and its rectangle, with two exceptions: `computercamera`, which the game sizes to the screen when it
  builds it (0,0,2560,1440; 0,0,1920,1200), and `fade` (1600x1200, left alone on purpose). No panel without a
  name, so no repeat call for an old panel; no note lost. The first panel the game builds, `tooltip6x4`, comes
  before the interface manager knows the screen: it reports `screen=0x0`; every later one reports the size.
- **Interface scaling, on: not usable in 1.1.0-rc.1, and removed in 1.1.0 (loader 12, 2026-12-16;
  [ADR 0020](adr/0020-interface-scaling-removed.md)).** At 2560x1440 the scaler stopped at the first panel: "the
  game is not at the configured size (panel tooltip6x4 ...)", the `screen=0x0` above. Stopping put the fonts back,
  so every panel looked as without scaling, but clicks landed beside the buttons: the maintainer could not click
  through the menu to load a game. `--ui-scale off` put it right. Likely cause, from the code and not yet
  confirmed: the numbers the loader changed in the game's code at start stay changed after a stop, the six by
  which the game centres a 640x480 block and maps the mouse into it (group `ui`) and the 16 row heights (group
  `uirows`). So a stop of the scaler was not a way back to the original as ADR 0019 said.
- **The self-test kit, all six tests of that candidate** (`run-all.cmd`; the sixth, the scaler's, is gone with
  loader 12): 282 checks, none failed.
- **The rest of the walk:** the first test on a copy, `doctor`, install at 2560x1440 and 1920x1200, `run`,
  `verify`, `report`, the HUD pinned (67 elements moved, 3 stretched), the refusals of that candidate's interface scaling (at
  1920x1200, at 1920x1080, with `--hud original`), and `uninstall` (the game as it was) behaved as written. The maintainer also tried
  every size on the laptop's 16:10 screen and on a 16:9 monitor: all offered, all fine.

Still open: whether the save fix is safe on other PCs and game builds (the observe question there).

Checked without the PC, on the development machine, against the real game's code as the PC's crash dumps hold
it (unpacked; the dumps stay outside this repository):

- All 33 places loader 11 could patch hold exactly the bytes Relight expects: the crash guards' 4, widescreen's 1,
  the 10 of the HUD pinning and the scaler's hooks and numbers, the scaler's 16 rows, the line-breaker guard's 1
  and the save fix's 1. Loader 12 patches 8 of them, with the same expected bytes: the crash guards' 4,
  widescreen's 1, the HUD pinning's 2 hooks and the save fix's 1.
- Relight's import reader finds the start gate's functions in the real game image (three of the four, as
  above) and the `GetProcAddress` slot of the graphics fix.
- The game's video library exports exactly the 85 functions of the contract file
  (`tests/contract/binkw32-exports.txt`).
