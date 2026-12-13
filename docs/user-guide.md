# User guide

From download to uninstall, with the exact commands and what each screen means.

Status, 2026-12-13: this guide describes version 1.0.0-rc.1 **as built**. The tool is checked by
unit tests on a simulated PC; it has not yet been run on a real PC, and the part that runs
inside the game has never been executed. The screens quoted here are the tool's real output
from those tests. What the game then looks like is what the design intends, not something seen.

## 1. Before you start

You need Windows 11 (64-bit) and *Star Wars: Knights of the Old Republic* installed from Steam.
Start the game once from Steam before using Relight, so that its settings file exists, then
close it. You do not need administrator rights, .NET or an internet connection.

What Relight will and will not do is on one page: [safety.md](safety.md). The short version:
it never edits the game's exe, never uses the network, shows a plan and asks before every
change, and records every change so it can be undone.

## 2. Download and check

Download `relight-<version>-win-x64.zip` and `SHA256SUMS.txt` from
https://github.com/OWNER/kotor-relight/releases (nothing is published there yet).
In PowerShell, in the folder with the download:

```
Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
```

Compare the number with the line for that zip in `SHA256SUMS.txt`. If they differ, do not use
the file. For a published release, `gh attestation verify relight-<version>-win-x64.zip -R OWNER/kotor-relight`
also shows that the zip was built by the project's release workflow.

## 3. Unzip and open a terminal

Unzip anywhere you like. The folder holds `relight.exe`, this project's licence and notices, a
`licenses` folder and `SOURCE.txt` (which source the exe was built from). Nothing is installed
by unzipping.

Relight is a command-line tool. In File Explorer, right-click an empty place in the folder and
choose "Open in Terminal". Commands are typed as `.\relight <command>`. If you double-click
`relight.exe` instead, it shows the start screen, explains this, and waits for Enter.

Windows may show "Windows protected your PC" the first time, because the exe is not
code-signed ([ADR 0015](adr/0015-signing.md)). If you checked the download: "More info", then
"Run anyway". Where Smart App Control is switched on, Windows may block the exe with no such
button; Relight then cannot be used on that PC and offers no workaround.

## 4. Look first: `relight doctor`

```
.\relight doctor
```

It changes nothing. It runs thirteen checks and prints one line each:

| Mark | Means |
|---|---|
| `[ok]` | Fine |
| `[warn]` | Not a refusal, but worth knowing; advice follows |
| `[FAIL]` | Relight would refuse to change the game in this state; advice follows |

"Everything looks good." at the end means you can go on. The checks: Windows, this copy of
Relight (is the download whole), the game folder, the game exe (is it exactly Steam's build),
the game is closed, other mods, the video library, Windows compatibility mode, the settings
file, the folder location, the screen, Relight's own state, and the last game start.

If the game is not found, point at it: `.\relight doctor --game-dir "D:\Games\swkotor"`.
`.\relight status` shows the same facts as a summary.

## 5. Install

```
.\relight install --dry-run     shows the plan and stops
.\relight install               shows the plan, asks "Proceed? [y/N]", then does it
```

The screen has these parts:

| Part | What it tells you |
|---|---|
| `INSTALL` | The game folder, and Relight's data folder for this game |
| `PLAN` | Every step, numbered. "(already so)" marks a step that needs no change |
| `GOOD TO KNOW` | Notes, for example what the interface scaler does not cover |
| `Proceed? [y/N]` | Only `y` or `yes` goes on. Anything else cancels and changes nothing |
| `DONE` | What was done, step by step |
| last line | "Relight is installed. Start the game from Steam, then run 'relight verify'." |

`REFUSED` instead of a plan means nothing was changed; each reason is listed with what to do
(an exe that is not Steam's own, the game running, another mod that loads through the same
file, and so on).

What a plain install does: copies the game's `binkw32.dll`, `swkotor.ini` and your saves to
Relight's data folder; adds a `relight` folder with the graphics fix, a settings file and
licence texts; keeps the game's own video library as `relight_bink.dll`; sets V-Sync and a
refresh rate your screen offers; adds one per-user compatibility flag; and last, replaces
`binkw32.dll` with Relight's loader. The complete list is
[chapter 9](how-it-works/09-what-relight-changes-on-your-pc.md).

Then start the game from Steam, look around, quit, and run:

```
.\relight verify
```

"The install is whole." is the good ending. The line "Last game start" says what the loader
reported: graphics fix loaded, crash guards applied, and what the fix itself logged.

### Widescreen (optional)

```
.\relight install --resolution native       the size the main screen runs at now
.\relight install --resolution 1920x1200    or a size by name
.\relight install --resolution off          back to the size the game had
```

Only 1920x1080, 1920x1200 and 3840x2160 are accepted, and only if the screen offers them.
Menus and HUD keep their original size: small and centred. If you move between a laptop panel
and a monitor, run the command again on the screen you play on.

### Interface scaler (optional, experimental)

```
.\relight install --resolution native --ui-scale auto
.\relight install --ui-scale off
```

It enlarges the game's full-screen menus and their text by two (1920x1080, 1920x1200) or four
(3840x2160). The main menu, the in-game HUD, popups, tooltips and dialogue are not enlarged
and will look mismatched: large text in small boxes. That is the known state, not a fault.

While widescreen or the scaler is on, do not change the screen size in the game's own options.
Use `relight install --resolution`.

## 6. The options

| Option | Where | What it does |
|---|---|---|
| `--game-dir <folder>` | every command | Use this game folder instead of looking in Steam |
| `--no-color` | every command | Plain text, no colour |
| `--json` | status, doctor, verify, about, install, uninstall, restore | The result as JSON for scripts ([json.md](json.md)). A changing command then needs `--yes` |
| `--dry-run` | install, uninstall, restore | Show the plan, change nothing |
| `--yes`, `-y` | install, uninstall, restore | Do not ask |
| `--no-input` | install, uninstall, restore | Never ask; refuse instead |
| `--verbosity quiet\|normal\|detailed` | install, uninstall, restore | `detailed` adds an "Exactly" block: every recorded change with its fingerprints |
| `--without-graphics-fix`, `--without-crash-fixes` | install | Install with that part switched off |
| `--resolution`, `--ui-scale` | install | See above |
| `--purge`, `--delete-saves-backup` | uninstall, restore | See "Remove everything" |
| `--output <file>`, `-o` | report | Where to write the zip |
| `--licenses` | about | Print the licence texts of what Relight installs |

An option used where it does not apply is an error (exit code 2).

| Exit code | Means |
|---|---|
| 0 | Done, nothing to do, or a dry run |
| 1 | A check failed; or a change failed and was undone |
| 2 | The command line was not understood |
| 3 | Refused; nothing changed |
| 4 | Incomplete: something could not be put back; the output lists it |
| 130 | Cancelled |

## 7. Troubleshooting, by symptom

Two commands come first each time; both change nothing: `.\relight verify` and `.\relight doctor`.

The switches named below are in `relight\relight.cfg` in the game folder, a small text file
(open it with Notepad; change `1` to `0`; start the game). `relight install` writes the file
afresh.

| Line in `relight.cfg` | Set to 0, it switches off |
|---|---|
| `enabled=1` | everything: the game runs as if Relight were not there |
| `k1dc=1` | the graphics fix |
| `memfix=1` | the crash guards |
| `ui=2` (or 4) | the interface scaler |
| `uifonts=1` | the enlarged text only |

Do not edit `width=` and `height=` by hand; use `--resolution`, which also sets the game's own settings.

### The game does not start

- **Windows names a missing `binkw32.dll` or `relight_bink.dll`.** A file was removed (see
  "Antivirus" below). `.\relight install` repairs; `.\relight uninstall` goes back.
- **It starts and closes at once.** Start it again. Relight's crash guard is designed for this:
  when a start dies in its first half minute with Relight's changes in, the next start applies
  nothing. Then run `.\relight verify`; it says what happened. If the game runs without
  Relight's changes but not with them, switch parts off one at a time (`--ui-scale off`, then
  `--resolution off`, then `k1dc=0`), and send a report.
- **It does not start even with `enabled=0`.** Then Relight's changes are not the cause of that
  start. `.\relight uninstall`, try again, and check the game itself with Steam's "Verify
  integrity of game files".

### A black screen

Nobody has seen this build on a real screen yet, so this is a procedure, not a known cure.
Close the game (Alt+F4, or Task Manager), then:

1. `.\relight verify` and `.\relight doctor`. Look at the "Screen" check: the saved size and
   refresh rate must be something the connected screen offers.
2. `.\relight install --resolution off`, start again.
3. Set `k1dc=0` in `relight.cfg`, start again. If the picture is back, the graphics fix is involved.
4. `.\relight report` and send it, whatever the result.

### The game runs in a small 4:3 picture instead of widescreen

The game does not check what it is told: given a size or refresh rate the screen does not offer,
it silently falls back to a small size. Two causes are known from the design:

- The screen changed since install (laptop panel against monitor). `doctor` warns under
  "Screen". Run `.\relight install --resolution native` on the screen in use.
- `verify` says `wide not applied: too late, the game had already started`. The loader did not
  get in before the game's own code; it then leaves the size alone on purpose. Nothing is
  broken. Please send a report: whether this happens on the real game is an open question.

### With the scaler on, menus look mismatched

Expected for now: only full-screen menus are enlarged. `.\relight install --ui-scale off`
switches it off. To keep the larger menus but the original text, set `uifonts=0`. Useful to
report: a menu that is cut off, overlaps, or where clicks miss.

### An antivirus program removed `binkw32.dll` (or another file)

The game cannot start without `binkw32.dll`. `.\relight status` then says the install is
damaged, and `.\relight install` puts the file back. If it is removed again, note the
product's name and the exact detection name, and report it (label "false-positive").
Relight never asks you to switch protection off or to add an exclusion; that decision is yours
alone. `.\relight uninstall` returns the game's own file.

### Steam's "Verify integrity of game files" put the original file back

Steam then replaces Relight's loader with the game's own `binkw32.dll`. Relight is switched
off and the game runs unmodified; `status`, `doctor` and `verify` say "reverted by Steam".
Run `.\relight install` again: it puts the loader back. Or `.\relight uninstall` to remove the rest.

### You moved the game folder

Relight's record is kept per game folder path, so after a move its files are found without a
record. `.\relight install` refuses and says to uninstall first. `.\relight uninstall` removes
the files, but cannot put back the settings changed at install (V-Sync, refresh rate, size);
set those in the game's options. Then `.\relight install` again. Better: uninstall before
moving, install after. The record of the old path stays in `%LOCALAPPDATA%\Relight\games`
until you delete it by hand.

### `relight verify` says the last start did not finish

That is the crash guard reporting. Before the loader changes anything it writes `applying` to
`relight\relight.log`; after half a minute `healthy`; on a normal close `exit`. A log with
`applying` and neither of the others means that start died early.

| What happened | What the loader does | What you do |
|---|---|---|
| One start did not finish | The next start applies nothing; the one after tries again | Usually nothing. Ending the game from Task Manager in its first half minute also counts |
| Two in a row | Stays off until `relight install` is run | `.\relight install` to try again; `--resolution off`, `--ui-scale off` or `uninstall` if it keeps happening |
| A start died with the scaler in | Only the scaler is switched off, at once; the rest keeps working | `.\relight install` switches it back on; `--ui-scale off` removes it |

Limits: a crash after the first half minute is not noticed by the guard.

## 8. Sending a report

```
.\relight report
.\relight report --output D:\somewhere\report.zip
```

It writes one zip, `relight-report-<date>-<time>.zip`, to your Desktop if it finds it (also when
OneDrive holds it), otherwise to the current folder. It prints where, and lists what is inside:

| In the zip | What it is |
|---|---|
| `about.txt` | Relight's version and what is bundled in it |
| `status.json`, `doctor.json`, `verify.json` | What those three commands show |
| `game/relight.log`, `game/relight.cfg` | The loader's log of the last game start, and its settings |
| `game/K1DriverCompat.log` | The graphics fix's log of the last game start |
| `relight/journal.json` | Relight's record of what it changed |
| `relight/relight-<date>.log` | Relight's own logs, the last five days |

Your user name, home folder and PC name are replaced by `<user>`, `<home>` and `<pc>`. Nothing
is sent anywhere: open the zip, look, and attach it yourself to an issue
([SUPPORT.md](../SUPPORT.md)). Also useful: screenshots, your graphics chip and driver version,
and what you did step by step. Never attach game files.

## 9. Uninstall, and remove everything

```
.\relight uninstall     puts back what install changed
.\relight restore       the same, and swkotor.ini back exactly as it was before install
```

Both show a plan and ask first. `uninstall` leaves settings you changed yourself since install
alone; `restore` returns the whole settings file, so changes made since are lost (it also
undoes the two settings the graphics fix switches on by itself). Afterwards the copy of your
saves made before install, and Relight's logs, are still in `%LOCALAPPDATA%\Relight`; the
output says where.

To leave nothing behind:

```
.\relight restore --purge --delete-saves-backup
```

`--purge` also removes Relight's record and logs for this game. `--delete-saves-backup` (only
together with `--purge`) also deletes the copy of your saves made before install. Your saves in
the game folder are never touched. The last line then reads "Nothing of Relight is left for this
game." Delete the folder with `relight.exe` yourself; that is all there is.

With `--purge` alone the copy of your saves is kept, and the plan says where. It is then the
only thing of Relight's left under `%LOCALAPPDATA%\Relight`.

If the tool cannot run at all, the manual way is in
[testing.md](testing.md#backing-out-completely).
