# Testing

## Levels

| Level | Project | What it proves | Runs in |
|---|---|---|---|
| Unit | `tests/Relight.Core.Tests` | Parsers, locator, inspector, each doctor check, the layering rules; the change engine (`ChangeTests`), also on a real folder (`RealDiskTests`); the ini editor and the DLL reader (`FileFormatTests`) | `check` |
| Command line | `tests/Relight.Cli.Tests` | Real argument parsing and real drawing, in-process, against a fake PC; output pinned by snapshots | `check` |
| End to end | `tests/Relight.E2E` | The built program as a process: exit codes, JSON, stderr, and that nothing on disk changes | `verify` |
| Native unit | `native/tests/host_tests.c` via `eng/native.ps1` | The loader's portable parts on the build machine: SHA-256 against the standard's vectors and the pinned file, the config parser (switches and numbers), the exact stub bytes and jump targets, the widescreen bytes for each size, import-table reading on damaged input, the crash guard's rule, the interface handlers against made-up memory, no shared page with the graphics fix | `verify` |
| Native inspection | `eng/native.ps1` | The loader is 32-bit, exports exactly the 59 forwards plus its marker, imports nineteen `kernel32.dll` functions and nothing else, carries the pin, has no floating-point instruction, links to the same bytes twice, and is the one recorded in `native/LOADER.lock` | `verify` |
| Loader run | `eng/loader-run.ps1` | The loader inside a stand-in game: nineteen scenarios. It runs only on Windows; on the development Mac it prints `skip` in the gate output | `verify` |

Put a test at the lowest level that can prove the thing. A new feature adds at most one
end-to-end test.

As of 2026-12-13 the last row has never run anywhere: its first run will be on Windows, in CI
or on the owner's PC. Running it on the Mac under Wine was tried in M2 and dropped (Homebrew's
Wine packages fail Apple's Gatekeeper check, and the owner chose to test native code on
Windows only). With `RELIGHT_REQUIRE_NATIVE=1` set, as CI does on Windows, a skipped native
build or loader run is a failure instead of a skip.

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

 eng/loader-run.ps1 runs it in nineteen scenarios, among them:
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
   interface scaler on           -> panels and fonts enlarged, notes in the log
   died with the scaler in       -> only the scaler stays off
```

The stand-in also starts the way the Steam build does: its entry point is in `.bind` and plays
Steam's wrapper (it calls Windows functions the gate watches, which must pass through), then
"unwraps" the game, and only then runs the game's own code, whose first act is the call the gate
holds. It has a real-shaped size check at `0x005F0C60` to test widescreen against, and a pretend
panel and fonts for the interface scaler.

As of 2026-12-13 this has **not been run**, on any machine. The same folder is packed as
`relight-selftest-<version>-win-x86.zip` so it can be run on a Windows PC by double-clicking
`run-all.cmd` (three tests, one PASS or FAIL line each). It touches nothing outside its own folder.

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

`verify` measures line coverage of the shipped assemblies and fails below 80%. Raise the floor as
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
Microsoft Defender. As of 2026-12-13 that includes every line of the loader running inside a
process, and the tool itself on Windows. Those are tested by the owner on Windows.

## First run on a real PC

This is the owner's walk for version 1.0.0-rc.1, on the laptop with the Intel Arc 140V. It is
one list; do it in order. Each stage adds one layer, so the first line that is missing from a
log names the layer that failed.

Nothing below has been done before. The tool has only run against a simulated PC on macOS, and
the loader has never run at all. Expect surprises, and treat every one as a finding.

**The rule for the whole walk:** when a step does not show what the table says, stop. Run
`.\relight report`, take a screenshot, and go to [Backing out completely](#backing-out-completely).
Do not go on to the next stage.

### Preparation

| # | Do | What you should see |
|---|---|---|
| 1 | On the PC: Windows 11, the game installed from Steam with no other mods, started once and closed | The game's main menu appeared once, so `swkotor.ini` exists |
| 2 | Copy to the PC: `relight-1.0.0-rc.1-win-x64.zip`, `relight-selftest-1.0.0-rc.1-win-x86.zip`, `SHA256SUMS.txt` (and, if wanted, the diagnostic zip) | Four files in one folder |
| 3 | In that folder, right-click an empty place > "Open in Terminal". For each zip: `Get-FileHash .\<name>.zip -Algorithm SHA256` | Each number equals its line in `SHA256SUMS.txt` (capital or small letters make no difference) |
| 4 | Unzip the two zips into two folders of their own, anywhere outside the game folder | A folder with `relight.exe`; a folder with `run-all.cmd` |

**What Windows may show, from here on.** The files are new and unsigned. SmartScreen may say
"Windows protected your PC": choose "More info", then "Run anyway", and note that it happened.
If Smart App Control blocks a file outright, or an antivirus program removes one, stop: that is
a finding. Note the product, the file and the exact words. Never switch protection off and
never add an exclusion for this test.

### Stage 0: the self-test, before anything touches the game

| # | Do | What you should see |
|---|---|---|
| 5 | In the self-test folder, double-click `run-all.cmd` | Three lines ending in `PASS`: crash guards and graphics fix; widescreen and the start gate; interface scaler |
| 6 | Open `result-1-basic.txt`, `result-2-widescreen.txt`, `result-3-interface.txt` | Each has `fakegame: PASS` and `fakegame exit code: 0`. The logs have `k1dc loaded` and `memfix applied 4/4`; the second also `gate reached`, `wide applied 1920x1200`, `gate released held=N ms`; the third also `applying ui`, `ui applied s=2`, `uifonts applied`, `uirows applied 16/16` |

Any `FAIL`, or an error window from Windows: stop here. Keep the three result files and send
them; the game has not been touched. This is the first time the loader runs anywhere, so a
failure here is the most likely one of the whole walk, and the cheapest.

### Stage A: the graphics fix and the crash guards

Open a terminal in the folder with `relight.exe` (as in step 3). Commands are typed as `.\relight ...`.

| # | Do | What you should see |
|---|---|---|
| 7 | `.\relight --version`, then `.\relight about` | `1.0.0-rc.1`. Under "INSIDE THIS COPY", the loader's sha256 equals the `sha256=` line of `native/LOADER.lock` in the source. No developer-build warning |
| 8 | `.\relight doctor` | No `[FAIL]` lines; "This copy of Relight" says "Whole" |
| 9 | `.\relight status --json > status-before.json` and keep the file | It contains `"kind": "Original"` under `bink`, and `bink.sha256` (needed again in step 38) |
| 10 | `.\relight install --dry-run` | A nine-step plan; nothing changed (`.\relight verify` says not installed) |
| 11 | `.\relight install`, answer `y` | Ends with "Relight is installed."; `echo $LASTEXITCODE` prints 0 |
| 12 | Wait ten seconds, `.\relight verify` | "The install is whole." Windows Security > Protection history shows nothing new |
| 13 | Start the game from Steam, load a save, look around, quit | It starts. Walls and characters are lit; grass on Dantooine has no streaks; a movie plays; saving and loading work |
| 14 | `.\relight verify` | "Last game start": graphics fix loaded, crash guards applied, `hooks installed=28/28`, accepted by the game |
| 15 | In the game folder, `relight\relight.cfg`: change `enabled=1` to `enabled=0`, start the game | Looks as it did before Relight; `.\relight verify` says the loader stopped ("switched off in relight.cfg"). Change it back |
| 16 | Steam > the game > Properties > Installed Files > "Verify integrity of game files", then `.\relight status` | It says the game's own video library is back (reverted by Steam). `.\relight install` puts the loader back; `.\relight verify` is whole again |

If step 13 fails (no start, a crash, a wrong picture): start the game once more, then
`.\relight verify` (it says what the crash guard did), then `.\relight report`.

### Stage B: widescreen

Only after stage A has passed.

| # | Do | What you should see |
|---|---|---|
| 17 | `.\relight status --json` | `exe.startCalls` lists at least one function (keep the list); `display.modes` lists your screen's modes |
| 18 | On the laptop screen: `.\relight install --resolution native --dry-run`, then without `--dry-run` | The plan sets Width=1920, Height=1200 and a RefreshRate your screen offers; exit code 0 |
| 19 | Start the game from Steam | It runs at 1920x1200. Menus and HUD are small and centred; the mouse lands where it points; the 3D view fills the screen |
| 20 | `.\relight verify` | "Last game start": `widescreen 1920x1200 in place`. In `relight\relight.log`: `gate reached`, `wide applied 1920x1200`, `gate released held=N ms` (note N) |
| 21 | On the monitor: `.\relight install --resolution native` at 1920x1080 and at 3840x2160 | Same as 19 and 20 at each size. After switching screens without reinstalling, `.\relight doctor` warns that the saved size is not offered |
| 22 | In the game: anti-aliasing on; watch a movie (it switches the screen to 640x480 and back, as the original game does) | Note anything odd: a black rectangle, a wrong size after the movie, a movie that does not show. Do not change the size in the game's options: that is a documented limit, not part of this test |
| 23 | Quit within 30 seconds of starting, then start again | Normal start: quitting cleanly is not a strike |
| 24 | End the game from Task Manager within 30 seconds, twice in a row; then `.\relight verify` | After the first: the next start runs without Relight (verify explains). After the second: "switched off until 'relight install' is run". `.\relight install` clears it |
| 25 | Close Steam, start `swkotor.exe` from the game folder | Steam starts the game; widescreen still applies (or verify says "too late") |
| 26 | `.\relight verify` | "The install is whole." |

If step 20 says `gate missed` or "too late": widescreen did not apply on that start and the
game ran small. Nothing is broken. Send the report; that is open question 4, and the answer
decides the next step.

### Stage C: the interface scaler (experimental)

Only after stage B has passed. This is the least certain part: it was built without anyone
seeing the game, and it is expected to look unfinished.

| # | Do | What you should see |
|---|---|---|
| 27 | `.\relight install --resolution native --ui-scale auto` | The plan says "interface x2" (x4 on the 4K monitor) and, under "Good to know", that it is EXPERIMENTAL and what is not covered |
| 28 | Start the game. Expect the main menu to look wrong (large text, original-size boxes). Load a save | The game starts and a save loads |
| 29 | Open inventory, character sheet, journal, map, options, equipment; click buttons, scroll lists | These full-screen menus are twice the size, centred, readable; clicks land on what they point at |
| 30 | Play a few minutes: a conversation, a fight, a level-up if one is due; save, quit, start, load | Note every screen that looks wrong or misbehaves; take a screenshot of each |
| 31 | `.\relight verify` | "interface x2 with text: N menu(s) enlarged, M panel(s) left at original size" |
| 32 | To see the menus without the enlarged text: set `uifonts=0` in `relight\relight.cfg`, start the game, look, set it back to 1 | Larger menus with text at its original size |

If the game crashes with the scaler on: start it again. `.\relight verify` then says the scaler
was switched off by the crash guard; the rest of Relight keeps working. `.\relight install --ui-scale off`
removes it for good; `.\relight install` alone switches it back on for another try.

### Sending the results

| # | Do | What you should see |
|---|---|---|
| 33 | `.\relight report` | A list of what is in the zip, and "Written to ...": `relight-report-<date>-<time>.zip`, on the Desktop if there is one, otherwise in the current folder |
| 34 | Open the zip and look through it | User name, home folder and PC name read `<user>`, `<home>`, `<pc>` |
| 35 | Collect what to send | The report zip; `status-before.json` from step 9; the three `result-*.txt` files from the self-test; every screenshot; a note of each step that did not match, with its number; anything Windows or an antivirus program said |

Make the report while Relight is still installed, and after the last game start you want
looked at: the zip holds the loader's log of the last start only. On a problem in the middle of
the walk, do steps 33 to 35 at once, before backing out.

### Taking it out again

| # | Do | What you should see |
|---|---|---|
| 36 | `.\relight install --ui-scale off --resolution off`, start the game | Back to the 4:3 size it had, menus at their original size |
| 37 | `.\relight uninstall`, answer `y` | "Relight is removed. The game is as it was before." It names where the copy of the saves and the logs stay |
| 38 | `.\relight status --json` | `bink.sha256` equals the value in `status-before.json` (step 9); `"kind": "Original"`; in the game folder, `relight_bink.dll` and the `relight` folder are gone |
| 39 | Start the game from Steam | It runs as it did before Relight |

### Backing out completely

At any point, whatever state the install is in:

```
.\relight restore --purge --delete-saves-backup
```

It shows its plan and asks. It puts the game's own `binkw32.dll` back first, removes Relight's
files, removes the compatibility flag, returns `swkotor.ini` byte for byte to what it was before
install, then removes Relight's record and logs and the copy of the saves made before install.
The last line reads "Nothing of Relight is left for this game." What it leaves: nothing. Your
saves in the game folder are never touched. Leave out `--delete-saves-backup` to keep the copy of
the saves; the output then says where it is. The folder with `relight.exe` is yours to delete.

**If the tool itself fails or cannot run**, the same by hand. `<game>` is the game folder
(in Steam: the game > Manage > Browse local files).

| # | By hand | Why |
|---|---|---|
| a | Steam > the game > Properties > Installed Files > "Verify integrity of game files". Or, without Steam: delete `<game>\binkw32.dll` and rename `<game>\relight_bink.dll` to `binkw32.dll` (it is the game's own file) | The game's own video library is back; nothing of Relight loads any more |
| b | Delete `<game>\relight_bink.dll` (if still there) and the folder `<game>\relight` | Relight's files: the kept original, the graphics fix, `relight.cfg`, `LICENSES.txt`, `relight.log` |
| c | Delete, if they were not there before Relight: `<game>\logs\K1DriverCompat.log`, `<game>\K1DriverCompat.ini`, `<game>\K1DriverCompat.toml`, `<game>\K1DriverCompat Troubleshooting.toml`; and any file in `<game>` whose name ends in `.relight-new` | Written by the graphics fix while the game ran; a half-written file of an interrupted install |
| d | Settings: copy `%LOCALAPPDATA%\Relight\games\<id>\backups\swkotor.ini` over `<game>\swkotor.ini`. Or set the screen size in the game's own options | Install changed `V-Sync`, `RefreshRate` and, with widescreen, `Width` and `Height` under `[Graphics Options]` |
| e | Registry Editor: `HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`. Find the value named after the full path of `swkotor.exe`. Remove the word `HIGHDPIAWARE` from it; if nothing but `~` is left, delete the value | The one per-user compatibility flag install added |
| f | Look into `%LOCALAPPDATA%\Relight` (the copy of your saves is under `games\<id>\backups\saves-<date>-<time>`; keep it if you want it), then delete the folder | Relight's record, backups and logs |

After a to f nothing of Relight is on the PC. Step a alone is enough to play: the rest are
leftovers that do nothing. That Steam's file check restores `binkw32.dll` and leaves the other
files is taken from other projects' notes; it has not been observed by us.

### The save-leak diagnostic (optional)

`relight-diag-saveleak-<version>-win-x86.zip` holds a separate build of the loader and a README.
It is not part of Relight as installed, and the save-leak fix is not in version 1. It writes
about 10 KB of the running game's code, as text, to `relight\diag-saveleak.txt`, so the question
"is that fix safe?" can be answered from evidence if it is ever taken up again
([open question 12](open-questions.md)). Send the file with an issue, or next to the zip from
`relight report`.

### Questions only this test can answer

| Question | Where the answer is | Yes looks like | No looks like |
|---|---|---|---|
| [4](open-questions.md): does the start gate work on the real game? | Step 17: `exe.startCalls` in `status --json`. Steps 19 and 20: `relight\relight.log` | `exe.startCalls` is not empty; the log has `gate reached`, then `wide applied 1920x1200`, then `gate released held=N ms`; verify says `widescreen 1920x1200 in place` | `exe.startCalls` is empty; or the log has `gate missed` and `wide not applied: ...`; verify says "too late" |
| [19](open-questions.md): are the documented offsets of the interface right? | Steps 28 to 31: `relight\relight.log` | `ui applied s=2`; then for each full-screen menu a line `panel 0x... l,t,w,h controls=N scaled`, and `font <name> scaled` lines | `ui not applied: ...`; or `panel ... left: a control is not as documented`, `left: memory not readable or writable`, or `the set-rectangle function is not as documented; scaler stopped` |

A panel line `left: not 640x480` is not a "no": it is a panel the scaler leaves alone on
purpose. Those lines, with the `layout 0x... <name>` lines before them, are the list of what
the scaler does not cover yet.
