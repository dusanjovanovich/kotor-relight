# User guide

From download to uninstall: every command, every option, and what to do when something goes wrong.

This guide describes version 1.3.0, the latest release. It has run on one real PC, a laptop with Intel Arc graphics
and Windows 11, and not yet on AMD or NVIDIA graphics ([what ran where](testing.md#what-was-tested-where)).
What 1.3.0 does not do, and what has not been tried, is in [the known limits](known-issues.md#known-limits-of-130).
The screens shown here are the tool's real output on a simulated PC.

For one path from the download to a checked install, use the guide for your graphics card:
[Intel](guides/intel.md), [AMD](guides/amd.md), [NVIDIA](guides/nvidia.md). This page is the reference.

**Contents:** [1. Before you start](#1-before-you-start) · [2. Download and check](#2-download-and-check) ·
[3. Unzip and open a terminal](#3-unzip-and-open-a-terminal) · [4. Look first](#4-look-first-relight-doctor) ·
[5. Install](#5-install) · [6. Play](#6-play-and-see-what-happened) · [7. The options](#7-the-options) ·
[8. relight.cfg](#8-changing-a-switch-by-hand-relightrelightcfg) · [9. Troubleshooting](#9-troubleshooting-by-symptom) ·
[10. Sending a report](#10-sending-a-report) · [11. Uninstall](#11-uninstall-and-remove-everything)

## 1. Before you start

You need Windows 10 or 11 (64-bit) and *Star Wars: Knights of the Old Republic* installed from Steam. Relight was
made and tried on Windows 11. Start the game once from Steam, so that its settings file exists, then close it. You
don't need administrator rights, .NET or an internet connection.

Run Relight from a normal terminal. Started with "Run as administrator" while User Account Control is on, it
refuses to change anything, because an elevated run keeps its record in another profile, where a later uninstall
cannot find it. With User Account Control off, or as the built-in Administrator account, nothing is refused
([more](known-issues.md#run-as-administrator-refused)).

What Relight will and will not do is on one page: [safety.md](safety.md). Problems the game has with or without
Relight are in [known-issues.md](known-issues.md), and other mods in [compatibility.md](compatibility.md).

## 2. Download and check

Download `relight-<version>-win-x64.zip` and `SHA256SUMS.txt` from
https://github.com/dusanjovanovich/kotor-relight/releases . In PowerShell, in the download folder:

```
Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
```

The number must equal the zip's line in `SHA256SUMS.txt`. If it differs, don't use the file. From 1.1.0 on, a
release also has a build attestation ([README](../README.md#verify-a-download)).

## 3. Unzip and open a terminal

Unzip anywhere outside the Steam folder; nothing is installed by unzipping. The folder holds `relight.exe`, the
licence and notices with a `licenses` folder, `SOURCE.txt` (the source commit), a `guides` folder with the three
guides as offline pages, and `first-test.ps1`, a script for a first trial on a copy of the game
([testing.md](testing.md#first-run-on-a-real-pc)).

Relight is a command-line tool. In File Explorer, right-click an empty place in the folder and choose "Open in
Terminal", then type commands as `.\relight <command>`. `.\relight` alone shows the start screen. Double-clicking
`relight.exe` shows the start screen too, explains this, and waits for Enter.

![The relight start screen](screens/home.png)

Windows may show "Windows protected your PC" the first time, because the exe is not code-signed
([ADR 0015](adr/0015-signing.md)). If you checked the download, choose "More info", then "Run anyway". Where Smart
App Control is on, Windows may block the exe with no such button; Relight then cannot be used on that PC and offers
no workaround.

## 4. Look first: `relight doctor`

```
.\relight doctor
.\relight doctor --game-dir "D:\Games\swkotor"     when the game is not found
```

It changes nothing. It runs nineteen checks and prints one line for each:

| Mark | Means |
|---|---|
| `[ok]` | Fine |
| `[warn]` | Not a refusal, but worth knowing; advice follows |
| `[FAIL]` | Relight would refuse to change the game in this state; advice follows |

"Everything looks good." at the end means you can go on. The checks are: Windows; not run as administrator; this
copy of Relight (is the download whole); the game folder; the game exe (is it exactly Steam's build); the game is
closed; other mods; other mods' files (plugins, OpenGL wrappers, leftovers of an on-disk widescreen patch); Flawless
Widescreen running; the video library; Windows compatibility mode; Windows' Fault Tolerant Heap; the settings file;
the folder location; Windows' VirtualStore; the screen; the graphics card; Relight's own state; and the last game
start.

Two of them need a word:

- **Graphics card.** With the graphics fix on and Intel Arc graphics, it adds a note until a start has shown
  Relight's workaround for Intel's driver in place and the game still running after half a minute
  ([why](known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).
- **Fault Tolerant Heap.** Windows switches it on by itself after the game has crashed a few times. The game runs
  with it, but the save fix's observe run cannot be judged while it is on. How to clear it:
  [known issues](known-issues.md#windows-fault-tolerant-heap-outlives-an-uninstall).

`.\relight status` shows the same facts as a summary.

![relight doctor: every check passes](screens/doctor.png)

## 5. Install

```
.\relight install --dry-run     shows the plan and stops
.\relight install               shows the plan, asks "Proceed? [y/N]", then does it
```

| Part of the screen | What it tells you |
|---|---|
| `INSTALL` | The game folder, and Relight's data folder for this game |
| `PLAN` | Every step, numbered. "(already so)" marks a step that needs no change |
| `GOOD TO KNOW` | Notes, for example that the interface keeps its original size at 3840x2160 |
| `Proceed? [y/N]` | Only `y` or `yes` goes on. Anything else cancels and changes nothing |
| `DONE` | What was done, step by step |
| last line | "Relight is installed. Start the game from Steam, then run 'relight verify'." |

`REFUSED` instead of a plan means nothing was changed. Each reason comes with what to do: an exe that is not
Steam's own, the game running, another mod that loads through the same file, a `swkotor.ini` saved as UTF-16 by an
editor, and so on.

![relight install: the plan, then what was done](screens/install.png)

A plain install, in order:

- copies the game's `binkw32.dll`, `swkotor.ini` and your saves to Relight's data folder (it checks the drive has
  room first, and shows progress for a large saves folder);
- adds a `relight` folder with the graphics fix, a settings file and licence texts;
- keeps the game's own video library as `relight_bink.dll`;
- sets V-Sync and a refresh rate your screen offers;
- takes an old compatibility mode off the game's exe if one is set for you (`WINXPSP3` and other older Windows
  versions, `640X480`, `256COLOR`, `16BITCOLOR`), because these break Relight's in-memory changes and can give black
  screens. Each word is its own recorded step, put back by `uninstall` and `restore`. A mode set for all users is
  only warned about;
- adds one per-user compatibility flag for high DPI, unless you already chose a high-DPI setting of your own (that
  is left alone);
- last, replaces `binkw32.dll` with Relight's loader.

The complete list is in [chapter 9](how-it-works/09-what-relight-changes-on-your-pc.md). Ctrl+C during the copy of
the saves stops the install before anything in the game folder is touched (exit code 130) and removes the half-made
copy.

Run `install` again at any time. It repairs what is missing (a `relight_bink.dll` an antivirus program removed,
for example, from the backup), updates Relight's files, and keeps every part as it is set up unless you name it.

### Choosing the parts

Every part follows one rule: **named = set it; not named = keep what is set up.** A first install switches the
graphics fix and the crash guards on, pins the HUD when you choose widescreen, and leaves everything else off. The
graphics fix is on by default on Intel Arc too, with Relight's workaround for Intel's OpenGL driver
([why](known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).

```
.\relight install --graphics-fix off      Synchro's graphics fix off
.\relight install --graphics-fix on       on
.\relight install --graphics-fix auto     on, on every graphics card (what a first install does)
.\relight install --crash-fixes off       the four crash guards off (on switches them back)
```

`--without-graphics-fix` and `--without-crash-fixes` mean the same as `off`. An install made by an earlier test
build keeps `k1dc=0` if it has it, and says that `--graphics-fix auto` now switches the fix on.

Nothing of Relight has been tried on AMD graphics yet. What to try first there:
[known issues](known-issues.md#amd-switching-off-frame-buffer).

### Widescreen (optional)

```
.\relight install --resolution 1920x1200    a size by name
.\relight install --resolution native       the size the main screen runs at now
.\relight install --resolution off          back to the size the game had
```

Only 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 and 3840x2160 are accepted, and only if the
screen offers them. Naming the size is the safer choice: a laptop panel may run at a size that is not one of the
seven (2880x1800, for example), and then `native` is refused. The refusal names the sizes this screen does offer.

Menus and text keep their original size: small, and tiny at 3840x2160. **On a 4K screen, play at 1920x1080**, which
the screen shows at exactly twice the size ([more](known-issues.md#the-interface-is-small-at-3840x2160)).

While widescreen is on, don't change the screen size in the game's own options. Use `relight install --resolution`.

**Switching screens.** If you move between a laptop panel and a monitor, set the size for the screen you play on.
`run` takes the same `--resolution`, so one command does it and starts the game: `.\relight run --resolution 1920x1080`
on the monitor, `.\relight run --resolution 1920x1200` on the laptop panel ([section 6](#6-play-and-see-what-happened)).

### The HUD at widescreen

```
.\relight install --hud pinned      the HUD along the screen's edges (the default with widescreen)
.\relight install --hud original    the HUD as the game lays it out
```

At widescreen sizes the game loads its 800x600 HUD layout, so the whole HUD sits in the top-left corner. Relight
pins it to the screen's edges at its original size: the minimap top-left, the menu buttons top-right, the portraits
bottom-left, the action bar bottom-right, and the combat queue in the middle of the bottom row. Parts that reach
across the whole layout, such as the combat message, are made as wide as the screen. Seen on the tested PC at
1920x1080, 1920x1200 and 2560x1440.

- `--hud original` writes `hud=0`, so a later plain `install` keeps that choice. `--resolution off` forgets it, and
  widescreen switched on again pins the HUD.
- `--hud pinned` without widescreen is refused.
- If a start dies right after the HUD was pinned, the crash guard switches only the pinning off until the next
  `relight install`.

### Interface scaling: not in Relight

Relight does not enlarge the game's menus or text. An experiment with it in the test build 1.1.0-rc.1 failed in the
real game (2026-12-16): the menus kept their size and clicks landed beside the buttons. 1.1.0 removed it
([ADR 0020](adr/0020-interface-scaling-removed.md)), and `--ui-scale` is now an unknown option (exit code 2).

If you tried a test build with interface scaling (1.1.0-rc.1 or 1.0.0-rc.8), its `ui=`, `uifonts=` and `uirows=`
lines are still in `relight.cfg`. `.\relight status` notes them, and a plain `.\relight install` takes them out,
puts in this version's loader (which ignores them anyway), pins the HUD again if it is set up, and resets the crash
guard if it had switched the interface and the HUD pinning off. Run `.\relight report` first if you want to keep the
log.

### The save fix (optional, experimental: it can damage saves)

The game forgets a little memory every time it saves, and Steam's version can use at most 2 GB, so long sessions
with many saves can end in a crash while saving ([known issues](known-issues.md#saving)).

| Command | What it does |
|---|---|
| `.\relight install --save-fix observe` | Changes nothing about saving. The loader watches what the game does with that memory and writes counts to its log |
| `.\relight install --save-fix on` | Gives that memory back. **If the fix is wrong for this game, it can damage the save being written, including an older save that is being overwritten** |
| `.\relight install --save-fix off` | Off (the default) |

So far the fix has run on one PC only.

The order is fixed on purpose:

1. Install without it first. `--save-fix on` is refused on a first install.
2. `--save-fix observe`, then play and save at least twice in one session, a minute or more apart, then quit
   normally.
3. `.\relight verify`. "Last game start" says, for example, "save fix observing: 24 save buffer(s) looked at over 2
   saves; no free was seen (none handed out again, none changed)". That is evidence, not proof: Windows may reuse
   freed memory much later. Run `.\relight report` and send it. If any buffers were handed out again or changed, or
   verify says one save is not enough or nothing could be judged, do **not** switch the fix on.
4. Only after that log has been read: `--save-fix on`. It is refused, with what is missing, unless the last start
   shows an observe run over two saves or more, ended by quitting normally, with buffers looked at and none handed out
   again or changed, and Windows' Fault Tolerant Heap is off for the game. The plan shows the warning in full and
   first copies your saves to Relight's data folder as `saves-<date>-<time>-before-save-fix`. Later saves, and copies
   in Steam Cloud, are not protected.

Every switch from off or observe to `on` makes a fresh copy. A `savefix=1` written into `relight.cfg` by hand gets no
warning and no copy; `--save-fix on` after that is not refused, and copies the saves unless a copy from before the
save fix is there.

`relight status` shows "Save fix: off", "observing (changes nothing)" or "ON (experimental; it can damage saves if it
is wrong for this game)". With the fix on, verify warns when the game did not end normally, and when the fix stopped
itself for a session because the game did not behave as expected. Why the fix exists, and how it was judged:
[ADR 0016](adr/0016-fixes-from-kmrp-research.md).

## 6. Play, and see what happened

Start the game from Steam as always. Afterwards:

```
.\relight verify
```

"The install is whole." is the good ending. "Last game start" says what the loader reported: graphics fix loaded,
crash guards applied, and what the fix itself logged. With the graphics fix on it also says "Intel driver workaround
in: N program(s) handed over terminated", or why the workaround is not in (on Intel Arc that line matters). With
widescreen it says "HUD pinned to 1920x1080 (N element(s) moved)", or why the HUD was not pinned.

Or let Relight start the game and check afterwards:

```
.\relight run                           starts the game, waits until you close it, then shows what verify shows
.\relight run --no-wait                 starts the game and returns at once
.\relight run --resolution 1920x1080    first switches the widescreen size, then starts the game
```

![relight run: the game was started, closed, and every check passed](screens/run.png)

- **`--resolution`** takes the same sizes, `native` and `off` as `install`. If that size is set up already, `run`
  says so and starts the game. Otherwise it shows install's plan for that size (anything a repair would do, such as a
  crash-guard reset, is in it too), asks or takes `--yes`, makes the change, then starts the game. A refusal starts
  nothing and gives `install`'s reason and exit code. Without `--resolution`, `run` changes nothing.
- **How it starts the game:** through Steam (`steam://rungameid/32370`) for Steam's own install, or `swkotor.exe`
  directly for a copy named with `--game-dir`. It waits up to three minutes for the game to appear, then until the
  game has been gone for ten seconds (Steam may end the first process and start the game again). Ctrl+C stops the
  waiting, never the game.
- **Refusals:** exit code 3 when Relight is not installed or not in order, when the game is already running, and on
  anything but Windows. If Windows cannot start the game, exit code 1.
- **A failed start:** a game that ended within 15 seconds did not get past its opening. `run` says "The game ended
  after N s (exit code ...): a failed start." when there is a sign of failure (a crash record, an exit code other than
  0, or a log the crash guard counts), otherwise "an early end, within 15 s of its start." It shows Windows' crash
  record when there is one, asks you to run `relight report`, and exits with 1. Exit code 0 with no crash record and
  no `gate reached` in the loader's log is Steam's stub handing a direct start on to Steam: `run` goes on waiting.
  After a longer game, `run` exits with verify's exit code.
- **As administrator,** `run --resolution` is refused like `install`. A plain `run` goes ahead but warns that a game
  it starts directly runs as administrator too.

### What Windows recorded

On Windows, `verify` also reads what Windows wrote down in the last seven days: a crash of `swkotor.exe` (event
1000), a hang that Windows closed (event 1002), or a refusal to load Relight's loader or the graphics fix
(code-integrity events 3033 and 3077). "Windows crash record" names the file the crash happened in:

| File named | Whose |
|---|---|
| `binkw32.dll` | Relight's loader |
| `relight_bink.dll` | the game's own video library |
| `*.asi` | the graphics fix (Synchro's file) |
| `swkotor.exe` | the game's own code |
| `ig*`, `nvogl*`, `atio*`, `atig*` | the graphics driver |
| `ntdll.dll`, `kernelbase.dll`, `kernel32.dll` | Windows; the fault only surfaced there |
| `unknown` | a module Windows could not name, often code made at run time; the address is given |

- **A crash** is a `[warn]` with advice. Code `c0000374` means Windows found its memory bookkeeping damaged: with the
  save fix on, verify says to switch it off now, unless the crash came "before the current install". A crash from
  before the last start that ended well (`healthy` in a newer loader log, or an orderly close at least ten seconds
  after the start, once the game's own code ran) is an `[ok]` with a note ("N older crash records from before the
  last good start"), except heap damage with the save fix on.
- **A hang** is a `[warn]`: "Windows recorded the game as not responding at 15:25 and it was closed, 24 s after its
  start". The window froze; see [A black screen](#a-black-screen).
- **A refused loader or graphics fix** is a `[FAIL]` ([Windows blocks the loader](#windows-blocks-the-loader)) until a
  later start shows it loaded.

The game's runtime closes the game in an orderly way after a crash, so the loader's log can end in `exit` for a start
that crashed; "Last game start" then says "The last start crashed" when Windows recorded it. Relight only reads
Windows' records.

## 7. The options

| Option | Where | What it does |
|---|---|---|
| `--game-dir <folder>` | every command | Use this game folder instead of looking in Steam. A stray `"` around it (Windows PowerShell 5.1 leaves one after `"D:\Games\swkotor\"`) is ignored |
| `--no-color` | every command | Plain text, no colour |
| `--json` | status, doctor, verify, about, install, uninstall, restore, run | The result as JSON for scripts ([json.md](json.md)). A changing command (and `run --resolution` with another size) then needs `--yes` |
| `--dry-run` | install, uninstall, restore | Show the plan, change nothing |
| `--yes`, `-y` | install, uninstall, restore, run | Do not ask (for `run`: before changing the size) |
| `--no-input` | install, uninstall, restore, run | Never ask; refuse instead |
| `--verbosity quiet\|normal\|detailed` | install, uninstall, restore | `detailed` adds an "Exactly" block: every recorded change with its fingerprints. The short forms `q`, `n`, `d`, `m` and `diag` and the names `minimal` and `diagnostic` are understood too |
| `-q`, `--quiet` / `-v`, `--verbose` | install, uninstall, restore | The same as `--verbosity quiet` / `detailed` |
| `--graphics-fix auto\|on\|off`, `--crash-fixes on\|off` | install | Switch a part on or off; not given = keep what is set up |
| `--without-graphics-fix`, `--without-crash-fixes` | install | The same as `off` |
| `--resolution`, `--hud pinned\|original`, `--save-fix` | install (`--resolution` also run) | See [section 5](#5-install) |
| `--purge`, `--delete-saves-backup` | uninstall, restore | See [section 11](#11-uninstall-and-remove-everything) |
| `--forget-record` | uninstall, restore | When Relight's record cannot be read ([below](#relights-record-cannot-be-read)) |
| `--no-wait` | run | Start the game and return at once |
| `--output <file>`, `-o` | report | Where to write the zip |
| `--licenses` | about | Print the licence texts of what Relight installs |
| `--version` | `relight` alone | Print Relight's version and stop |
| `--help`, `-h`, `-?` | every command | What the command does and its options |

An option used where it does not apply is an error (exit code 2). The words an option takes (`on`, `off`, `auto`,
`observe`, `native`, `quiet`, ...) are understood in any case.

| Exit code | Means |
|---|---|
| 0 | Done, nothing to do, or a dry run |
| 1 | A check failed; a change failed and was undone; or something on the PC stopped the command (a file in use, a folder it may not write) |
| 2 | The command line was not understood |
| 3 | Refused; nothing changed |
| 4 | Incomplete: something could not be put back; the output lists it |
| 70 | A fault in Relight itself; a crash file was written ([below](#relight-itself-failed-exit-code-70)) |
| 130 | Cancelled |

## 8. Changing a switch by hand: `relight\relight.cfg`

The loader's settings are a small text file in the game folder, `relight\relight.cfg`. You may edit it with
Notepad.

| Line | Set to 0 (or removed), it switches off |
|---|---|
| `enabled=1` | everything: the game runs as if Relight were not there |
| `k1dc=1` | the graphics fix |
| `memfix=1` | the crash guards |
| `hud=1` | the HUD pinning (the HUD as the game lays it out) |
| `savefix=2` (observe) or `1` (on) | the save fix |

Relight judges the file by what the loader will make of it:

- A change the loader honours is fine. `status` and `verify` show the install as installed, with a note "edited by
  hand" and what is in effect.
- A line the loader would ignore, or does not know, makes the install "damaged", and `verify` names it.
  `relight install` writes a clean file.
- A plain `relight install` keeps what you set by hand for `k1dc`, `memfix`, `hud` and `savefix` (name the part to
  change it), and switches `enabled` back on.
- `ui=`, `uifonts=` and `uirows=` lines come from a test build. The loader ignores them, they don't make the install
  "damaged", and `relight install` takes them out.
- `relight uninstall` removes the file, whatever it holds.

Don't edit `width=` and `height=` by hand: use `--resolution`, which also sets the game's own settings. A switch is
on only when it is exactly `1`, and the last line for a key wins.

## 9. Troubleshooting, by symptom

Two commands come first each time; both change nothing: `.\relight verify` and `.\relight doctor`. After any crash
or freeze, run `.\relight report` **before you start the game again**: the next start writes over the logs that show
what happened.

### The game does not start

- **Windows names a missing `binkw32.dll` or `relight_bink.dll`.** A file was removed, often by an antivirus program
  ([below](#an-antivirus-program-removed-binkw32dll-or-another-file)). `.\relight install` repairs it, and
  `.\relight uninstall` goes back.
- **It starts and closes at once.** Start it again: when a start dies in its first half minute with Relight's
  changes in, the next start applies nothing. Then run `.\relight verify`. If the game runs without Relight's changes
  but not with them, switch parts off one at a time (`--hud original`, then `--resolution off`, then
  `--graphics-fix off`), and send a report.
- **It does not start even with `enabled=0`.** Then Relight's changes are not the cause. Run `.\relight uninstall`,
  try again, and check the game with Steam's "Verify integrity of game files".

### Windows blocks the loader

With Smart App Control (or a similar rule) on, Windows may refuse to load Relight's `binkw32.dll`, or the graphics
fix it loads, because neither is code-signed and Windows does not know them yet. The game then does not start, or
starts without Relight, and `.\relight verify` shows "Windows crash record" as `[FAIL]`: "Windows refused to load
binkw32.dll into the game" (or `k1-modern-driver-compatibility.asi`).

Relight cannot work on that PC while the rule is on, offers no way around it, and never asks you to switch
protection off. `.\relight uninstall` puts the game back as it was. Please report it in an issue with "false
positive" in its title, and name your Windows edition.

### Saving crashed, or a save is damaged

1. Start the game again and load the newest save that still works.
2. `.\relight verify`. If the save fix is on and verify reports a crash with code `c0000374`, or says the game did
   not end normally, switch the fix off at once: `.\relight install --save-fix off`.
3. `.\relight report`, and send it.
4. Relight's copies of your saves are in its data folder (`.\relight status` shows where): `saves-<date>-<time>`
   from the first install, and `saves-<date>-<time>-before-save-fix` from when the save fix was switched on. To use
   one, copy a save folder from there back into the game's `saves` folder yourself. Relight never writes into your
   saves.

Without the save fix, a crash while saving is the game's own known problem: in long sessions, quit and restart the
game now and then.

### A black screen

The movies' sound plays but the picture stays black, or the window freezes. While it is black: Alt-Tab out and back
once; if it stays black, press Win+Ctrl+Shift+B (Windows restarts the graphics driver; the screen blinks). If it is
still black, close the game (Alt+F4, or Task Manager), run `.\relight report`, then:

1. `.\relight verify` and `.\relight doctor`. In the "Screen" check, the saved size and refresh rate must be
   something the connected screen offers.
2. `.\relight install --resolution off`, start again.
3. `.\relight install --graphics-fix off`, start again. If the picture is back, the graphics fix is involved.
4. `.\relight report` and send it, whatever the result. Say whether the picture came back with Alt-Tab or
   Win+Ctrl+Shift+B.

Since 1.2.0 the crash guard keeps the log of a start that died as `relight\relight.died.log`; the graphics fix's
log is still written over by the next start. What is known about black screens:
[known issues](known-issues.md#movies-are-black-with-widescreen).

### The game runs in a small 4:3 picture instead of widescreen

Given a size or refresh rate the screen does not offer, the game silently falls back to a small size. Two causes
are known:

- The screen changed since install (laptop panel against monitor). `doctor` warns under "Screen". Run
  `.\relight install --resolution <size>` on the screen in use.
- `verify` says `wide not applied: too late, the game had already started`. The loader did not get in before the
  game's own code, so it left the size alone on purpose. Nothing is broken. Please send a report: on the tested PC
  the loader was in time on every start.

A stale copy of the game's settings in Windows' VirtualStore can do the same; `doctor` warns about it
([what to do](known-issues.md#a-stale-copy-in-windows-virtualstore-wins)).

### The HUD looks wrong at widescreen

If a part of the HUD is out of place, cut in two, overlaps another, or jumps back after loading a save or entering
a new area, take a screenshot of the whole screen and run `.\relight report`; the loader's log has a `hud` line for
each part it moved or stretched. `.\relight install --hud original` puts the HUD back as the game lays it out. A mod
that replaces the HUD's layout files has not been tried with the pinning.

If `verify` says the pinning is switched off because the game did not survive a start with it, run
`.\relight report` first. Then `.\relight install` tries the pinning again, and `--hud original` keeps it off.

### An antivirus program removed `binkw32.dll` (or another file)

The loader is the unsigned `binkw32.dll` Relight puts into the game folder, and a scanner that judges a file by its
shape may call it a trojan. The game cannot start without it, and `.\relight status` says the install is damaged.
Restore or allow the file in the antivirus program (your decision) and run `.\relight install`, or run
`.\relight uninstall`, which returns the game's own file, also when the file was emptied or cut short rather than
removed. The full account, and what to tell us: [known issues](known-issues.md#antivirus-programs-and-smart-app-control).

### Steam's "Verify integrity of game files" put the original file back

Steam then replaces Relight's loader with the game's own `binkw32.dll`: Relight is switched off and the game runs
unmodified. `status`, `doctor` and `verify` say that the game's own video library is back ("Steam's file check does
this"). Run `.\relight install` to put the loader back, or `.\relight uninstall` to remove the rest.

### A game update brought a new `binkw32.dll`, or another mod replaced it

- **A new version of the game's own file:** `install` refuses and says to uninstall first. `.\relight uninstall`
  leaves the new file as it is, removes the rest and finishes. Then install again.
- **Another mod's loader:** `uninstall` leaves that file alone, removes what it can and ends "incomplete" (exit code
  4). Remove that mod, or use Steam's "Verify integrity of game files", then run uninstall again.

After any uninstall, `binkw32.dll` is the game's own file or another mod's untouched file. It is never missing, and
never Relight's loader without the game's file beside it.

### Relight's record cannot be read

`status` says "Relight's record of this install cannot be read", or that a newer Relight made it. `install` and
plain `uninstall` then refuse, and say to run:

```
.\relight uninstall --forget-record
```

It removes Relight's files by recognising them, and sets the record aside in the data folder as
`journal.set-aside-<date>-<time>.json` instead of deleting it. Settings changed at install (V-Sync, refresh rate,
size) cannot be put back that way, so set them in the game's options. The copy of your saves is kept.
`restore --forget-record` is refused, because without the record the settings file cannot be restored. Afterwards
`.\relight install` works again.

### The game is in two Steam libraries

`install`, `uninstall`, `restore` and `run` refuse and ask which copy you mean. Add `--game-dir "<folder>"`.

### The compatibility settings are "another kind of registry value"

Windows keeps the boxes of `swkotor.exe`'s Properties > Compatibility tab as one line of text in the registry. If
that value is something else (a list or a number, written by another tool or by hand), Relight cannot tell what it
says: `doctor` and `verify` warn, `install` refuses and changes nothing, and `uninstall` leaves the value as it is.
To clear it, open the Registry Editor, go to
`HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers` and delete the value named
after `swkotor.exe`'s full path (no administrator needed). Set again what you want on the Compatibility tab, and run
`.\relight doctor`. This is checked by unit tests on a simulated PC and has not yet run on a real PC.

### You moved the game folder

Relight's record is kept per game folder path, so after a move `.\relight install` refuses and says to uninstall
first. `.\relight uninstall` removes the files but cannot put back the settings changed at install (V-Sync, refresh
rate, size); set those in the game's options, then install again. Better: uninstall before moving and install after.
The record of the old path stays in `%LOCALAPPDATA%\Relight\games` until you delete it by hand.

### `relight verify` says the last start did not finish

That is the crash guard. Before the loader changes anything it writes `applying` to `relight\relight.log`, after
half a minute `healthy`, and on a normal close `exit`. A log with `applying` and neither of the others, while the
game is not running, means that start died early.

| What happened | What verify says | What the loader does next | What you do |
|---|---|---|---|
| One start did not finish | `[warn]` | The next start applies nothing; the one after tries again | Usually nothing. Ending the game from Task Manager or Steam's Stop button in its first half minute also counts |
| The second in a row | `[FAIL]` | Stays off until `relight install` is run | `.\relight report` first (it keeps the log), then `.\relight install` to try again; `--hud original`, `--resolution off` or `uninstall` if it keeps happening |

If the start died while a movie was playing (the start-up movies play in that first half minute), it may be the
game's own [fullscreen bug](known-issues.md#the-movie-fullscreen-bug), not Relight.

"The loader stopped: relight\relight.cfg cannot be read" means another program held that file when the game started
(an editor, a backup or antivirus program), or Windows refused access to it, and nothing was applied on that start.
Close that program and start again; if it keeps happening, `.\relight install` writes the file again.

The guard does not notice a crash after the first half minute (while saving, for example); verify's Windows crash
record covers that. One exception: a game that ends within five seconds of the HUD's first change, at any time, has
only the HUD pinning off at the next start, until `relight install`.

The logs survive a repair and an uninstall: `install` keeps the old log as `relight\relight.previous.log` and the
one before as `relight.previous2.log` (at a third reset the oldest goes to Relight's data folder); `uninstall` and
`restore` move the game's logs to `%LOCALAPPDATA%\Relight\games\<id>\kept-logs\<time>\` (the newest three sets),
and `--purge` removes them. `relight report` includes all of them.

### The game's own driver switches in `swkotor.ini`

These are the game's own workarounds for graphics drivers, older than Relight and unrelated to it. Players use them
when the game crashes while loading an area, or draws wrongly, with no mod at all. They go under `[Graphics Options]`
in `swkotor.ini`:

| Line | What it does | Source |
|---|---|---|
| `Disable Vertex Buffer Objects=1` | The game stops using a newer OpenGL way of sending models to the driver | [VOGONS](https://www.vogons.org/viewtopic.php?p=769103) (could not be re-checked); [GOG forum](https://www.gog.com/forum/star_wars_knights_of_the_old_republic_series/crash_on_loading), 30 January 2015, which says only "try disabling Vertex Buffer in swkotor.ini" |
| `Frame Buffer=0` | Frame buffer effects off (also Options > Graphics in the game) | the KOTOR FAQ, as a fix for lag ([kotor.neocities.org/faq/k1](https://kotor.neocities.org/faq/k1)) |

Relight never writes these lines, and keeps a line you added by hand through install and uninstall. `restore` puts
the whole file back as it was before install, so a line added after install goes with it. If one of them helps,
please say so in a report.

### Relight itself failed (exit code 70)

"Relight failed in a way it did not expect. This is a fault in Relight, not something you did." The details are in
a crash file, `%LOCALAPPDATA%\Relight\logs\crash-<date>-<time>.txt`, with your user name and PC name taken out; the
message names it. Please attach it to a bug report. Relight's own logs and crash files older than 30 days are
deleted when the tool next runs.

## 10. Sending a report

```
.\relight report
.\relight report --output D:\somewhere\report.zip
```

It writes one zip, `relight-report-<date>-<time>.zip`, to your Desktop if it finds it (also when OneDrive holds it),
and otherwise to the current folder. It prints where, and lists what is inside:

| In the zip | What it is |
|---|---|
| `about.txt` | Relight's version (and the source commit) and what is bundled in it |
| `status.json`, `doctor.json`, `verify.json` | What those three commands show |
| `game/relight.log`, `game/relight.cfg` | The loader's log of the last game start, and its settings |
| `game/relight.previous.log`, `game/relight.previous2.log` | The loader's logs kept at the last two resets of the crash guard, if there are any |
| `game/relight.died.log` | The loader's log of a start that died, kept by the start after it (loader 13 and later) |
| `game/swkotor.ini-sections.txt` | The `[Graphics Options]` and `[Game Options]` sections of the game's settings file, whole |
| `game/K1DriverCompat.log` | The graphics fix's log of the last start that loaded the fix (the end of it, past a million characters). After a start the crash guard skipped, that is the start before it |
| `relight/journal.json` | Relight's record of what it changed |
| `kept-logs/<time>/<file>` | The game's logs that `uninstall`, `restore` or a reset of the crash guard kept in Relight's data folder, the newest three sets |
| `windows-record.txt` | What Windows recorded about crashes and hangs of the game in the last seven days (on Windows only) |
| `windows/AppCrash_swkotor.exe_<...>.wer.txt`, `windows/AppHang_...` | Windows' own reports of the newest five crashes and hangs of the game (from `ReportArchive` and `ReportQueue` under `%ProgramData%` and `%LocalAppData%\Microsoft\Windows\WER`), where a normal user may read them |
| `relight/relight-<date>.log` | Relight's own logs, the last five days |
| `relight/crash-<date>-<time>.txt` | Relight's crash files (after an exit code 70), the newest three |

Your user name, home folder and PC name are replaced by `<user>`, `<home>` and `<pc>`, and the organisation in a work
OneDrive folder ("OneDrive - Contoso") by `<org>`. Nothing is sent anywhere: open the zip, look, and attach it
yourself to an issue ([SUPPORT.md](../SUPPORT.md)). Screenshots help too, as do your graphics chip and driver
version and what you did, step by step. Never attach game files.

![relight report: what went into the zip](screens/report.png)

## 11. Uninstall, and remove everything

```
.\relight uninstall     puts back what install changed
.\relight restore       the same, and swkotor.ini back exactly as it was before Relight changed it
```

Both show a plan and ask first. `uninstall` leaves alone the settings you changed yourself since install. `restore`
returns the whole settings file, so changes made since are lost; it also undoes the two settings the graphics fix
switches on by itself. A read-only flag you set on `swkotor.ini` stays set. `restore` refuses when the backup of
`swkotor.ini` is not the one Relight made (changed since, or made by a test build before 1.0.0-rc.3); `uninstall`
then still takes Relight's settings out one by one.

Afterwards, `%LOCALAPPDATA%\Relight` still holds Relight's logs, the copies of your saves and the game's logs of its
last starts (the newest three sets). The output says where. To leave nothing behind:

```
.\relight restore --purge --delete-saves-backup
```

`--purge` removes Relight's record and logs for this game, kept game logs included. `--delete-saves-backup`, only
with `--purge`, also deletes the copies of your saves; without it they are kept and the plan says where. Your saves
in the game folder are never touched. The last line then ends with "Nothing of Relight is left for this game." Delete the
folder with `relight.exe` yourself, and that is all there is.

![relight uninstall --purge: everything put back and removed](screens/uninstall-purge.png)

If the tool cannot run at all, the manual way is in [testing.md](testing.md#backing-out-completely).
