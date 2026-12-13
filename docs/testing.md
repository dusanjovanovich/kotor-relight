# Testing

## Levels

| Level | Project | What it proves | Runs in |
|---|---|---|---|
| Unit | `tests/Relight.Core.Tests` | Parsers, locator, inspector, each doctor check, the layering rules; the change engine (`ChangeTests`), also on a real folder (`RealDiskTests`); the ini editor and the DLL reader (`FileFormatTests`) | `check` |
| Command line | `tests/Relight.Cli.Tests` | Real argument parsing and real drawing, in-process, against a fake PC; output pinned by snapshots | `check` |
| End to end | `tests/Relight.E2E` | The built program as a process: exit codes, JSON, stderr, and that nothing on disk changes | `verify` |
| Native unit | `native/tests/host_tests.c` via `eng/native.ps1` | The loader's portable parts on the build machine: SHA-256 against the standard's vectors and the pinned file, the config parser (switches and numbers), the exact stub bytes and jump targets, the widescreen bytes for each size, import-table reading on damaged input, the crash guard's rule, no shared page with the graphics fix | `verify` |
| Native inspection | `eng/native.ps1` | The loader is 32-bit, exports exactly the 59 forwards plus its marker, imports eighteen `kernel32.dll` functions and nothing else, carries the pin, and links to the same bytes twice | `verify` |
| Loader run | `eng/wine-test.ps1` | The loader inside a stand-in game: eighteen scenarios. Needs Windows or Wine; otherwise it prints `skip` in the gate output | `verify` |

Put a test at the lowest level that can prove the thing. A new feature adds at most one
end-to-end test.

## The fake PC

`FakeGame.Create(options)` (in `tests/Relight.TestKit`) builds, in memory: a Steam folder with its
library list and app manifest, the game folder with a settings file and saves, a registry, a
process list and an environment. Options add trouble: another mod, a running game, a
compatibility mode, an unknown exe, a second Steam library, no Steam at all.

`FakeExe.Build` makes the stand-in for `swkotor.exe`: the real file's size, a valid 32-bit PE
header with the documented layout (five sections ending in `.bind` for Steam, four for the
unwrapped build), and the documented original bytes at the places patches will look at. It
contains no byte of the real game. `FakeGame` teaches a test profile its fingerprint; the shipped
program cannot be taught, so in end-to-end tests the fake exe is, correctly, "Unknown".

`FakeDll` builds small 32-bit DLLs with a real export table: the game's video library, Relight's
loader, another mod's proxy. `FakePayloadStore` is the bundled payload with real fingerprints.
`game.Rig()` wires Core's services to the fake PC the way `RelightApp` wires them to the real
one; `game.Snapshot()` is every file's fingerprint plus the registry, for "nothing changed" and
"byte-identical after undo"; `game.SteamVerify()` does what Steam's file check does.

## Testing changes

Every promise about install and undo is a test in `ChangeTests`:

| Promise | How it is tested |
|---|---|
| Undo is exact | Install, uninstall, compare `Snapshot()` with the one taken before |
| A crash at any moment is recoverable | The engine calls `Checkpoint` after each step. The test counts the checkpoints, then, for each one, starts fresh, throws there, builds new services (nothing in memory survives a crash) and undoes or finishes |
| The game can always start | After each simulated crash: `binkw32.dll` is the game's own, or it is the loader and `relight_bink.dll` is the game's own |
| The exe is never written | Bytes and last-write time before and after |
| Nothing happens without a yes | `BehaviourTests`: eight ways of not saying yes, each leaving the snapshot equal |

`RealDiskTests` repeats the core of this on a real temporary folder, because the in-memory disk is
forgiving about flushing, renaming over a file and read-only flags.

## The stand-in game

`native/testgame/fakegame.c` builds `fakegame.exe`: to the loader it looks like the Steam build
(loaded at `0x00400000`, five sections, one called `.bind`, image size `0x4C3000`). At start the
places the crash guards patch are empty ("still wrapped"); 300 ms later they get the original
bytes, each inside a tiny callable function ("unwrapped"). After the loader has had time to work,
the exe calls those functions and checks what they do. Next to it sit a stand-in video library
and a stand-in graphics fix that only leaves a file behind when it is loaded.

```
 eng/native.ps1  ──►  native/build/selftest/
                        fakegame.exe          the stand-in game
                        binkw32.dll           the loader (pinned to the stand-in fix)
                        relight_bink.dll      stand-in video library
                        relight\*.asi, .cfg   stand-in fix, settings

 eng/wine-test.ps1 runs it seven ways:
   everything on                 -> fix loaded, four guards in
   enabled=0 / no config         -> game untouched
   fix file changed / missing    -> not loaded, guards still in
   memfix=0                      -> fix loaded, code untouched
   one site one byte off         -> none of the four guards go in
   widescreen on                 -> gate reached, size check changed, guards in
   widescreen on, game "late"    -> gate missed, guards in, size check untouched, said plainly
   a size not on the list        -> ignored
   last start died / two died    -> nothing applied / stays off
   last start ended well         -> count cleared
```

The stand-in also starts the way the Steam build does: its entry point is in `.bind` and plays
Steam's wrapper (it calls Windows functions the gate watches, which must pass through), then
"unwraps" the game, and only then runs the game's own code, whose first act is the call the gate
holds. It has a real-shaped size check at `0x005F0C60` to test widescreen against.

As of 2026-12-12 this has **not been run**. The owner chose to test native code on the Windows
PC only. The same folder is packed as
`relight-selftest-<version>-win-x86.zip` so it can be run on a Windows PC by double-clicking
`run-selftest.cmd`. It touches nothing outside its own folder.

## Snapshots

`tests/Relight.Cli.Tests/snapshots/*.txt` hold what each command prints. When output changes, the
test fails and writes `name.received.txt` next to the snapshot.

1. Compare the two files line by line.
2. If the change is intended: `RELIGHT_ACCEPT_SNAPSHOTS=1 dotnet test --project tests/Relight.Cli.Tests`
3. Commit the updated `.txt` with the code change.

`*.received.txt` files are git-ignored and fail `check` if left behind. Snapshots are made the
same on every OS: the fake disk's root is shown as `{PC}`, slashes are forward, trailing spaces
are trimmed.

## Screenshots

`docs/screens/*.tape` are scripts for [VHS](https://github.com/charmbracelet/vhs). Each types a
command into a terminal and saves a PNG. `pwsh eng/screens.ps1` renders them all. The command they
run is `tests/Relight.Screens`: the shipped drawing code pointed at a fake PC, so screenshots show
a healthy game without needing one. Look at each PNG before committing. Screenshots are for
people; regressions are caught by the text snapshots, not by comparing pixels.

## Coverage

`verify` measures line coverage of the shipped assemblies and fails below 70%. Raise the floor as
it becomes true; lower it only with a reason in the commit message.

## Proving a gate

A new gate is not trusted until it has been seen to fail. Each milestone plan lists the deliberate
failures to try (for M1: a `Console.WriteLine` in Core, Core referencing Infrastructure, a changed
snapshot, an unformatted file, an edit to a lock file; for M2: a jump distance off by one, a
renamed forward, an extra import, a changed manifest digit, the loader swapped in before the
original is kept, the ini written as UTF-8, the confirmation rule dropped; for M3: the stub
builder no longer checking the size list, the crash guard never staying off, the loader's size
list differing from the installer's, the refresh rate always 60; for M4: the wrapper replaying
the original bytes before the flags are restored, a control of another panel accepted, the
credits fonts scaled).

## What cannot be tested here

Anything that needs the real game, a real Windows registry, a real graphics driver, Steam, or
Microsoft Defender. As of 2026-12-12 that includes every line of the loader running inside a
process. Those are tested by the owner on Windows.

## First run on a real PC

Back-out, at any point: Steam > the game > Properties > Installed Files > "Verify integrity of
game files", then delete `relight_bink.dll` and the `relight` folder from the game folder.

**Step 0, optional but recommended: the self-test, without the game.** Unzip
`relight-selftest-<version>-win-x86.zip` anywhere, double-click `run-selftest.cmd`. A pass ends
with `fakegame: PASS`, exit code 0, and a log saying `k1dc loaded` and `memfix applied 4/4`. If an
antivirus program objects, note which one and what it says.

| # | Do | What proves it worked |
|---|---|---|
| 1 | `relight doctor` | No `[FAIL]` lines |
| 2 | `relight status --json` and keep the output | It contains `bink.sha256` (send it back so it can be pinned) and `"kind": "Original"` |
| 3 | `relight install --dry-run` | A nine-step plan; nothing changed (`relight verify` says not installed) |
| 4 | `relight install`, answer `y` | Ends with "Relight is installed."; `echo %ERRORLEVEL%` is 0 |
| 5 | Wait ten seconds, `relight verify` | "The install is whole." Windows Security > Protection history shows nothing new |
| 6 | Start the game from Steam, load a save, look around, quit | It starts. Walls and characters are lit; grass on Dantooine has no streaks; a movie plays; saving and loading work |
| 7 | `relight verify` | "Last game start": graphics fix loaded, crash guards applied, `hooks installed=28/28`, accepted by the game |
| 8 | In the game folder, `relight\relight.cfg`: change `enabled=1` to `enabled=0`, start the game | Looks as it did before Relight; `relight verify` says the loader stopped. Change it back |
| 9 | Steam "Verify integrity of game files", then `relight status` | "the game's own video library is back"; `relight install` repairs it |
| 10 | `relight uninstall`, then `relight status --json` | "Relight is removed."; `bink.sha256` equals the value from step 2; the `relight` folder is gone |

If something goes wrong, the three things to send back are the output of `relight doctor --json`,
`relight\relight.log` and `logs\K1DriverCompat.log` from the game folder.

### Widescreen (M3), after the steps above have passed

Do the M2 steps first: M3 builds on them. Then, with Relight installed:

| # | Do | What proves it worked |
|---|---|---|
| 11 | From the M3 self-test zip: `run-selftest.cmd`, then `run-selftest-wide.cmd` | Both end with `fakegame: PASS`. The second log has `gate reached`, `wide applied 1920x1200`, `gate released held=N ms` |
| 12 | `relight status --json` | `exe.startCalls` lists at least one function (send the list back); `display.modes` lists your screen's modes |
| 13 | On the laptop screen: `relight install --resolution native --dry-run`, then without `--dry-run` | The plan sets Width=1920, Height=1200 and a RefreshRate your screen offers; exit code 0 |
| 14 | Start the game from Steam | It runs at 1920x1200. Menus and HUD are small and centred; the mouse lands where it points; the 3D view fills the screen |
| 15 | `relight verify` | "Last game start": `widescreen 1920x1200 in place`. In `relight\relight.log`: `gate reached`, `wide applied 1920x1200`, `gate released held=N ms` (send N back) |
| 16 | On the monitor: `relight install --resolution native` at 1920x1080 and at 3840x2160 | Same as 14 and 15 at each size. After switching screens without reinstalling, `relight doctor` warns that the saved size is not offered |
| 17 | In the game: anti-aliasing on; change resolution in Options and back; watch a movie (it switches the screen to 640x480 and back, as the original game does) | Note anything odd: a black rectangle, a wrong size after switching, a movie that does not show |
| 18 | Quit within 30 seconds of starting, then start again | Normal start: quitting cleanly is not a strike |
| 19 | End the game from Task Manager within 30 seconds, twice in a row; then `relight verify` | After the first: the next start runs without Relight (verify explains). After the second: "switched off until relight install". `relight install` clears it |
| 20 | Close Steam, start `swkotor.exe` from the game folder | Steam starts the game; widescreen still applies (or verify says "too late") |
| 21 | `relight install --resolution off`, start the game | Back to the 4:3 size it had; `relight uninstall` afterwards leaves everything as it was before Relight |

If step 15 says `gate missed` or "too late": widescreen did not apply on that start and the game
ran small. Send the log; that is open question 4, and the answer decides the next step.

### The interface (M4, first wave), after widescreen works

| # | Do | What proves it worked |
|---|---|---|
| 22 | From the self-test zip: `run-selftest-ui.cmd` | `fakegame: PASS`; the log has `gate reached`, `applying ui`, `ui applied s=2`, `uifonts applied`, `uirows applied 16/16` |
| 23 | `relight install --resolution native --ui-scale auto` | The plan says "interface x2" (x4 on the 4K monitor) and lists what the first version does not cover |
| 24 | Start the game. Expect the main menu to look wrong (large text, original-size boxes). Load a save | The game starts and a save loads |
| 25 | Open inventory, character sheet, journal, map, options, equipment; click buttons, scroll lists | These full-screen menus are twice the size, centred, readable; clicks land on what they point at |
| 26 | Play a few minutes: a conversation, a fight, a level-up if one is due; save, quit, start, load | Note every screen that looks wrong or misbehaves; a screenshot of each is the best report |
| 27 | `relight verify`, then send back `relight\relight.log`, `relight status --json` and the screenshots | "interface x2 with text: N menu(s) enlarged, M panel(s) left". The log's `layout` and `panel` lines are the specification for the second wave |

If the game crashes with the scaler on: start it again. `relight verify` then says the scaler was
switched off by the crash guard; the rest of Relight keeps working. `relight install --ui-scale off`
removes it for good; `relight install` alone switches it back on for another try.

To test the menus without the enlarged text, set `uifonts=0` in `relight\relight.cfg` (and back to 1).

### The save-leak diagnostic (optional)

`relight-diag-saveleak-<version>-win-x86.zip` holds a separate build of the loader and a README.
It is not part of Relight as installed. It writes about 10 KB of the running game's code, as
text, to `relight\diag-saveleak.txt`, so the question "is that fix safe?" can be answered from
evidence ([open question 12](open-questions.md)).
