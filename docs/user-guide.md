# User guide

From download to uninstall, with the exact commands and what each screen means.

Status: this guide describes version 1.0.0, and the interface scaling experiment of 1.1.0 (not released;
[below](#the-interface-scaling-experiment-optional)). Relight has been tried on one real PC (a laptop with Intel Arc
graphics, Windows 11; candidates rc.8 to rc.11, December 2026). The last candidate, rc.11, is the code of 1.0.0.
It has not been tried on AMD or NVIDIA graphics yet. On that PC no start crashed, the graphics fix ran with its
lighting, widescreen worked at 1920x1080, 1920x1200, 2560x1440 and 3840x2160, the HUD was pinned to the
screen's edges, and saving and loading worked ([known issues](known-issues.md#what-the-pc-tests-found)). What
1.0.0 does not do, and what has not been tried, is in
[the known limits](known-issues.md#known-limits-of-100). The screens quoted and shown here are the tool's real
output against a simulated PC.

For one path from the download to a checked install on your graphics card, with troubleshooting and how to
report a bug, see the guides: [Intel](guides/intel.md), [AMD](guides/amd.md), [NVIDIA](guides/nvidia.md).
This page is the reference for every command.

## How to use, in six steps

The rest of this guide explains each step and every option.

**1. Unzip, and open a terminal there.** In File Explorer, right-click an empty place in the
folder and choose "Open in Terminal". `.\relight` shows the start screen.

![The relight start screen](screens/home.png)

**2. Look first.** `.\relight doctor` checks the game and this PC and changes nothing.

![relight doctor: every check passes](screens/doctor.png)

**3. Install.** `.\relight install` shows exactly what it will change, asks, and only then does
it. Add `--resolution 1920x1200` (or one of the other six sizes) for widescreen; on a 4K screen,
`--resolution 1920x1080` ([why](#widescreen-optional)).

![relight install: the plan, then what was done](screens/install.png)

**4. Play.** Start the game from Steam as always, or let Relight do it: `.\relight run` starts the
game, waits until you have closed it, and then shows what Relight did in that session.

![relight run: the game was started, closed, and every check passed](screens/run.png)

**5. If something is wrong, collect a report.** `.\relight report` writes one zip with the logs,
with your user name and PC name taken out. Nothing is sent anywhere.

![relight report: what went into the zip](screens/report.png)

**6. Undo.** `.\relight uninstall` puts everything back. With `--purge --delete-saves-backup`
nothing of Relight is left on the PC.

![relight uninstall --purge: everything put back and removed](screens/uninstall-purge.png)

## 1. Before you start

You need Windows 10 or 11 (64-bit; Relight was made and tried on Windows 11) and *Star Wars: Knights of the
Old Republic* installed from Steam.
Start the game once from Steam before using Relight, so that its settings file exists, then
close it. You do not need administrator rights, .NET or an internet connection. Run Relight
from a normal terminal, not one opened as administrator: an elevated run keeps its record in
another profile, where a later uninstall cannot find it, so Relight refuses to change anything
that way. ("Elevated" here means "Run as administrator" with User Account Control on; with it
switched off, or as the built-in Administrator account, nothing is refused.)

What Relight will and will not do is on one page: [safety.md](safety.md). The short version:
it never edits the game's exe, never uses the network, shows a plan and asks before every
change, and records every change so it can be undone. Problems the game has with or without
Relight are in [known-issues.md](known-issues.md); other mods in [compatibility.md](compatibility.md).

## 2. Download and check

A release has one zip, `relight-<version>-win-x64.zip` (the tool), the checksum file `SHA256SUMS.txt` and a
bill of materials, `relight-<version>.spdx.json`. Download the zip and `SHA256SUMS.txt` from
https://github.com/dusanjovanovich/kotor-relight/releases .
In PowerShell, in the folder with the download:

```
Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
```

Compare the number with the line for that zip in `SHA256SUMS.txt`. If they differ, do not use
the file. Version 1.0.0 has checksums only; later releases also have a build attestation
([README](../README.md#verify-a-download)).

## 3. Unzip and open a terminal

Unzip anywhere you like. The folder holds `relight.exe`, this project's licence and notices, a
`licenses` folder, `SOURCE.txt` (which source the exe was built from), a `guides` folder (the three guides as
pages that work offline) and `first-test.ps1` (a
script for a first trial on a copy of the game; [testing.md](testing.md#first-run-on-a-real-pc)).
Nothing is installed by unzipping.

Relight is a command-line tool. In File Explorer, right-click an empty place in the folder and
choose "Open in Terminal". Commands are typed as `.\relight <command>`. If you double-click
`relight.exe` instead, it shows the start screen, explains this, and waits for Enter.

Windows may show "Windows protected your PC" the first time, because the exe is not
code-signed ([ADR 0015](adr/0015-signing.md)). If you checked the download: "More info", then
"Run anyway". Where Smart App Control is switched on, Windows may block the exe with no such
button; Relight then cannot be used on that PC and offers no workaround. Some antivirus programs flag
Relight's loader: see [section 9](#an-antivirus-program-removed-binkw32dll-or-another-file).

## 4. Look first: `relight doctor`

```
.\relight doctor
```

It changes nothing. It runs nineteen checks and prints one line each:

| Mark | Means |
|---|---|
| `[ok]` | Fine |
| `[warn]` | Not a refusal, but worth knowing; advice follows |
| `[FAIL]` | Relight would refuse to change the game in this state; advice follows |

"Everything looks good." at the end means you can go on. The checks: Windows, not run as
administrator, this copy of Relight (is the download whole), the game folder, the game exe (is
it exactly Steam's build), the game is closed, other mods, other mods' files (plugins, OpenGL
wrappers, leftovers of an on-disk widescreen patch), Flawless Widescreen running, the video
library, Windows compatibility mode, Windows' Fault Tolerant Heap, the settings file, the folder
location, Windows' VirtualStore, the screen, the graphics card (Intel Arc and the graphics fix), Relight's own state, and the last game start.

"Graphics card" names the graphics adapters. With the graphics fix on and Intel Arc graphics it adds a
note until a start has shown Relight's workaround for Intel's driver in and the game still running after
half a minute; then it passes ([known issues](known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).

"Fault Tolerant Heap" warns when Windows has switched its Fault Tolerant Heap on for the game,
which it does by itself after the game has crashed a few times. The game runs with it, but it
quietly works around some memory faults, so the save fix's observe run cannot be judged while
it is on. To clear it, run `Rundll32.exe fthsvc.dll,FthSysprepSpecialize` from an elevated
command prompt (a terminal opened as administrator). Microsoft's caution: this clears Windows'
list for every program, so another program it was protecting may begin to crash again
([Microsoft Learn, "Fault Tolerant Heap"](https://learn.microsoft.com/en-us/previous-versions/windows/win32/win7appqual/fault-tolerant-heap),
written for Windows 7; not yet tried on Windows 11). If `doctor` still warns after that, open the
Registry Editor and remove the word `FaultTolerantHeap` from the value named after `swkotor.exe`'s
full path under `HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`
(no administrator needed) or the same key under `HKEY_LOCAL_MACHINE` (as administrator), keeping
the value's other words (Raymond Chen, The Old New Thing, 2012-01-25).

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
| `GOOD TO KNOW` | Notes, for example that the interface keeps its original size at 3840x2160 |
| `Proceed? [y/N]` | Only `y` or `yes` goes on. Anything else cancels and changes nothing |
| `DONE` | What was done, step by step |
| last line | "Relight is installed. Start the game from Steam, then run 'relight verify'." |

`REFUSED` instead of a plan means nothing was changed; each reason is listed with what to do
(an exe that is not Steam's own, the game running, another mod that loads through the same
file, a `swkotor.ini` saved as UTF-16 by an editor, and so on).

What a plain install does: copies the game's `binkw32.dll`, `swkotor.ini` and your saves to
Relight's data folder; adds a `relight` folder with the graphics fix, a settings file and
licence texts; keeps the game's own video library as `relight_bink.dll`; sets V-Sync and a
refresh rate your screen offers; adds one per-user compatibility flag (unless you already chose
a high-DPI setting of your own for the game: that is left alone); takes an old compatibility
mode off the game's exe if one is set for you (an older Windows such as `WINXPSP3`, or
`640X480`, `256COLOR`, `16BITCOLOR`: they break Relight's in-memory changes and can give black
screens; each word is its own step of the plan, recorded, and put back by `uninstall` and
`restore`; a mode set for all users is only warned about); and last, replaces `binkw32.dll`
with Relight's loader. The complete list is
[chapter 9](how-it-works/09-what-relight-changes-on-your-pc.md).

A large saves folder takes a moment to copy; the tool prints how far it has come. Ctrl+C during
that copy stops the install before anything in the game folder is touched (exit code 130), and
the half-made copy is removed. Before copying, it checks that the drive has room.

Run `install` again at any time: it repairs what is missing (for example a `relight_bink.dll`
an antivirus program removed, from the backup), updates Relight's files, and keeps every part as
it is set up unless you name it.

### Choosing the parts

Every part follows one rule: **named = set it; not named = keep what is set up** (for a first
install: graphics fix and crash guards on, the HUD pinned when you choose widescreen, everything else
off). Since 1.0.0-rc.9 the graphics fix is on by default on Intel Arc graphics too, with Relight's
workaround for Intel's OpenGL driver, which worked on the one Arc PC tried
([known issues](known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)). An install
made before keeps `k1dc=0` if it has it, and says that `--graphics-fix auto` now switches the fix on.

```
.\relight install --graphics-fix off      Synchro's graphics fix off (on switches it back)
.\relight install --graphics-fix on       on
.\relight install --graphics-fix auto     on, on every graphics card (what a first install does)
.\relight install --crash-fixes off       the four crash guards off
```

`--without-graphics-fix` and `--without-crash-fixes` still work and mean the same as `off`.

**On AMD graphics.** Nothing of Relight has been tried on AMD yet. On a PC with a Radeon card,
install for the screen's size, for example `.\relight install --resolution 2560x1440` (widescreen;
at that size the interface keeps its original size and the HUD is pinned to the screen's edges). The
graphics fix is on. If the game
crashes or looks broken, try `Frame Buffer=0` in `swkotor.ini` first
([section 9](#the-games-own-driver-switches-in-swkotorini)), then `--graphics-fix off`. K1DC's own
`look=ati` setting only changes how the lighting looks; it is not a fix. Never copy an old
`atioglxx.dll` into the game folder; `doctor` names one. More in
[known issues](known-issues.md#amd-switching-off-frame-buffer).

### Widescreen (optional)

```
.\relight install --resolution 1920x1200    a size by name
.\relight install --resolution native       the size the main screen runs at now
.\relight install --resolution off          back to the size the game had
```

Only 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 and 3840x2160 are accepted,
and only if the screen offers them. Naming the size is the safer choice: a laptop panel may run at
a size that is not one of the seven (2880x1800, for example), and then `native` is refused. The
refusal names the sizes this screen does offer. If you move between a laptop panel and a monitor, run
the command again on the screen you play on.

Menus and text keep their original size: small and centred, and tiny at 3840x2160 (seen on the real PC,
2026-12-14). **On a 4K screen, play at 1920x1080:** the screen shows it at exactly twice the size, so the
interface looks as it does on a 1080p screen. For a sharp picture, switch on integer scaling in the
graphics driver's settings (Intel's or AMD's), if it offers it. 2560x1440 is a middle way: more detail
in the scene, an interface a third smaller than at 1080p, and a slightly soft picture (1440 does not
divide 2160 evenly).

**Switching screens.** `run` takes the same `--resolution`, so one command sets the size for the
screen you are on and starts the game: `.\relight run --resolution 1920x1080` on the monitor,
`.\relight run --resolution 1920x1200` on the laptop panel. When that size is already set up it
says so in one line and starts the game; otherwise it shows install's whole plan for that size
(usually only the size changes, but a repair install would make, such as a crash-guard reset,
is in it too), asks, makes the change and then starts the game. Add `--yes` to skip the
question.

### The HUD at widescreen

```
.\relight install --hud pinned      the HUD along the screen's edges (the default with widescreen)
.\relight install --hud original    the HUD as the game lays it out
```

At widescreen sizes the game loads its 800x600 HUD layout, so without help the whole HUD sits in the
top-left corner (seen on the real PC, 2026-12-14). Relight pins it to the screen's
edges, at its original size: the minimap top-left, the menu buttons top-right, the portraits
bottom-left, the action bar bottom-right, and the combat queue in the middle of the bottom row. The few
parts that reach across the whole layout (the combat message, for example) are made as wide as the screen.
It is on whenever widescreen is, unless you choose
`--hud original` (Relight then writes `hud=0`, so a later plain `install` keeps that choice; switching
widescreen off with `--resolution off` forgets it, and widescreen switched on again pins the HUD). Pinning
needs widescreen: `--hud pinned` without it is refused. If a start dies right after the HUD was pinned,
the crash guard switches only the pinning off until the next `relight install`. Seen on the real PC
(2026-12-14, version 1.0.0-rc.9) at 1920x1080, 1920x1200 and 2560x1440; that version put the combat queue's
icon at the right edge, which the rule of 1.0.0 answers
([known issues](known-issues.md#the-hud-sits-in-the-top-left-corner-at-widescreen)).

While widescreen is on, do not change the screen size in the game's own options.
Use `relight install --resolution`.

### The interface scaling experiment (optional)

New in 1.1.0 (not released), **experimental.** It is off unless you ask for it. **Its first run in the real game
failed (1.1.0-rc.1, 2026-12-16): the menus kept their size and clicks landed beside the buttons. It is a work in
progress: do not use `on` with 1.1.0** (the tool still takes it, and says so in its plan); a fix is planned for a
later version; `observe` ran as described (seen on one PC, 2026-12-16). What happened: [known issues](known-issues.md#interface-scaling-is-experimental-110).

| Command | What it does |
|---|---|
| `.\relight install --ui-scale observe` | Changes nothing you can see. The loader writes one line to its log for each panel (menu, popup, HUD) the game builds, to check Relight's list of the game's panels. Needs widescreen; allowed on a first install |
| `.\relight install --ui-scale on` | Enlarges menus, popups, the main menu, the HUD and the text: x2 at 2560x1440 and 2560x1600, x3 at 3840x2160. The HUD is then pinned to the screen's edges at its enlarged size |
| `.\relight install --ui-scale off` | Original size (the default) |

`on` is refused, with the reason, when any of these is missing:

- widescreen at a size with a factor: 2560x1440, 2560x1600 or 3840x2160 (1920x1200 has none yet: the
  main menu enlarged x2 might be cut at the bottom, and `observe` on a real PC is to show it);
- the HUD pinned (`--hud pinned`, the default with widescreen);
- an earlier install: `on` is refused on a first install, so that the game has started once without it;
- no `.gui` files in the game's `Override` folder: such files are a mod's panels, which are not on Relight's list. A folder
  Relight cannot list counts as one that has them.

The order, as with the save fix: install, `--ui-scale observe`, play a little (the main menu, the inventory, a
dialogue, a fight), quit, `.\relight report`; then `--ui-scale on`. `.\relight verify` says "interface observed: N
panel(s) written down" or "interface x2 with text: P panel(s) enlarged, L left at original size". If a panel is
not on Relight's list, the enlarging stops for the rest of that game session and the text goes back to its own
size; `verify` then warns and names the panel. `relight status` shows an "Interface" row.

Not named in a later `install`, the choice is kept while the same factor still fits the size, the HUD stays
pinned and no mod has put interface layouts (`.gui` files) in `Override`; otherwise it is taken out, with a
note. If a session with the interface changed crashes at any moment, or is ended from Task Manager, the crash
guard switches the interface and the HUD pinning off; a plain `relight install` then leaves the interface off,
and `--ui-scale on` (or `observe`) tries it again. More in
[known issues](known-issues.md#interface-scaling-is-experimental-110).

An install of 1.0.0-rc.8 left interface lines in `relight.cfg` that the loader does not take: `status` notes
them, and a plain `install` removes them, with a note.

### The save fix (optional, experimental: it can damage saves)

The game forgets a little memory every time it saves, and Steam's version can use at most 2 GB.
In long sessions with many saves, more at 3840x2160, that can end in a crash while saving
([known-issues.md](known-issues.md)). The save fix has two modes:

| Command | What it does |
|---|---|
| `.\relight install --save-fix observe` | Changes nothing about saving. The loader watches what the game does with that memory and writes counts to its log |
| `.\relight install --save-fix on` | Gives that memory back. **If the fix is wrong for this game, it can damage the save being written, including an older save that is being overwritten** |
| `.\relight install --save-fix off` | Off (the default) |

The order is fixed on purpose:

1. Install without it first. `--save-fix on` is refused on a first install.
2. `--save-fix observe`, then play and save at least twice in one session, a minute or more
   apart (one save alone proves nothing), then quit normally.
3. `.\relight verify`. The "Last game start" line says, for example, "save fix observing: 24 save
   buffer(s) looked at over 2 saves; no free was seen (none handed out again, none changed)".
   That is not proof: Windows may leave freed memory as it was and reuse it much later, so a
   clean count is evidence for the developer to weigh, not a green light. (On the one PC it has
   run on, 2026-12-16: 13 buffers over three saves, none handed out again or changed; `on` then
   gave 25 back over three sessions with saving and loading as usual.) Then
   `.\relight report`, and send it. If verify says any were handed out again or changed, the
   game frees that memory itself: do **not** switch the fix on. If it says one save is not
   enough, or that nothing could be judged, do not switch it on either.
4. Only after that log has been read: `--save-fix on`. Relight refuses it, and says what is
   missing, unless the last start's log shows an observe run over two saves or more, ended by
   quitting the game normally, in which buffers were looked at and none was handed out again or
   changed, and Windows' Fault Tolerant Heap is off for the game (`doctor` checks that). (Only if
   you already wrote `savefix=1` into `relight.cfg` by hand is `on` not refused: it is on already;
   the plan then shows the warning and copies the saves unless a copy from before the save fix is
   there.) The plan then shows the warning in full, and before anything else Relight copies your
   saves as they are now to its data folder, as `saves-<date>-<time>-before-save-fix`. Only those
   saves are copied: saves made later, and copies in Steam Cloud, are not protected.

`relight status` shows the mode: "Save fix: off", "observing (changes nothing)" or "ON
(experimental; it can damage saves if it is wrong for this game)". With the fix on, verify warns
when the game did not end normally, and when the fix stopped itself (it does that for the rest of
a session when the game's function does not behave as expected). Every switch from off or
observe to on makes a fresh copy; when it is on already, the plan names the copy that protects
your saves and when it was made. A `savefix=1` written into
`relight.cfg` by hand gets no warning and no copy; status still shows it as ON. Switching it on
with `--save-fix on` later still makes the copy, unless one from before the save fix exists.

Why the fix exists, and how it was judged: [ADR 0016](adr/0016-fixes-from-kmrp-research.md).

## 6. Play, and see what happened

Start the game from Steam as always. Afterwards:

```
.\relight verify
```

"The install is whole." is the good ending. The line "Last game start" says what the loader
reported: graphics fix loaded, crash guards applied, and what the fix itself logged. With the
graphics fix on it also says "Intel driver workaround in: N program(s) handed over terminated"
(since 1.0.0-rc.8), or why the workaround is not in; on Intel Arc that line matters
([known issues](known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)). With
widescreen it says "HUD pinned to 1920x1080 (N element(s) moved)", or why the HUD was not pinned.

Or let Relight start the game and check afterwards:

```
.\relight run              starts the game, waits until you close it, then shows what verify shows
.\relight run --no-wait    starts the game and returns at once
.\relight run --resolution 1920x1080    first switches the widescreen size, then starts the game
```

With `--resolution` (the same sizes, `native` and `off` as `install`), `run` first compares the
size with what is set up. The same size: one line, then the game starts. Another size: the plan
of `install --resolution <size>` with nothing else in it, the question (or `--yes`), the change
under the same lock as `install`, then the game starts. A refusal (a size the screen does not
offer, the game running, the answer no) starts nothing and gives `install`'s reason and exit
code. Without `--resolution`, `run` is as before.

`run` asks Steam to start the game (`steam://rungameid/32370`) when the game is Steam's own
install, and starts `swkotor.exe` directly for a copy named with `--game-dir`. It waits up to
three minutes for the game to appear (a cold Steam is slow), then until you close it: the game
counts as closed once it has been gone for ten seconds, because Steam may end the first process
and start the game again a few seconds later. Ctrl+C
stops the waiting, never the game. It recognises the game by the path of its exe, so another copy
of the game that happens to run does not count. It refuses (exit code 3) when Relight is not
installed or not in order, when the game is already running, and on anything but Windows. If
Windows cannot start the game, it says so (exit code 1). While it waits, it holds the game's
process (reading only), so it can say afterwards how long the game ran and with which exit code.
A game that ended within 15 seconds did not get past its opening: `run` says "The game ended after
N s (exit code ...): a failed start.", shows Windows' crash record of that very process when there
is one, asks you to run `relight report` before the next start, and exits with 1. One early end
is not a failed start: exit code 0, no crash record, and the game's own code never ran (no `gate
reached` in the loader's log). That is Steam's stub handing a direct start on to Steam, which may
take a while to start the game; `run` says so and goes on waiting for the game, within the same
three minutes. After a game that ran longer, its exit code is verify's.

Run from an elevated terminal ("Run as administrator"), `run --resolution` is refused like
`install`; a plain `run` changes nothing and goes ahead, but warns that a game it starts directly
runs as administrator too. Start the game from Steam or from a normal terminal instead.

### What Windows recorded

`verify` also reads, on Windows, what Windows itself wrote down in the last seven days: a crash
of `swkotor.exe` (the Application log, event 1000), or Windows refusing to load Relight's loader
or the graphics fix it loads (code-integrity events 3033 and 3077). The line "Windows crash record" names the file the crash
happened in and whose it is:

| File named | Whose |
|---|---|
| `binkw32.dll` | Relight's loader |
| `relight_bink.dll` | the game's own video library |
| `*.asi` | the graphics fix (Synchro's file) |
| `swkotor.exe` | the game's own code |
| `ig*`, `nvogl*`, `atio*`, `atig*` | the graphics driver |
| `ntdll.dll`, `kernelbase.dll`, `kernel32.dll` | Windows; the fault only surfaced there |
| `unknown` | a module Windows could not name: often code loaded or made at run time; the address is given |

A crash is a `[warn]` with advice. Code `c0000374` means Windows found its memory bookkeeping
damaged; with the save fix on, verify says to switch it off now, unless the crash came before
the current install (the setting may have been different then; verify says "before the current
install"). A crash recorded before the last start that ended well (`healthy` in a newer loader log) is
past: since 1.0.0-rc.9 it is an `[ok]` with a short note ("N older crash records from before the last good
start"), not a warning. Windows refusing the loader or the graphics fix is a `[FAIL]` (see "Windows blocks the
loader" below) until it is over: for the loader, once the loader has started after it; for the
graphics fix, once a later start's log says the fix loaded. From then on it is named as over.
Relight only reads this record.

The game's own runtime closes the game in an orderly way after a crash, so the loader's log can
end in `exit` for a start that crashed. When Windows recorded a crash of the game between that
log's start and its `exit` (the loader writes the times since version 6), "Last game start" says
"The last start crashed" with what Windows recorded, whatever the log ends with.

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
| `--graphics-fix auto\|on\|off`, `--crash-fixes on\|off` | install | Switch a part on or off (`auto`: the graphics fix on, on every graphics card since 1.0.0-rc.9, Intel Arc included, with Relight's workaround for Intel's driver); not given = keep what is set up |
| `--without-graphics-fix`, `--without-crash-fixes` | install | The same as `off` |
| `--resolution`, `--hud pinned\|original`, `--save-fix` | install (`--resolution` also run) | See above |
| `--ui-scale on\|observe\|off` | install | EXPERIMENTAL (1.1.0, not released; `on` failed in its first run in the real game; `observe` ran as described). See [the experiment](#the-interface-scaling-experiment-optional); not given = keep what is set up (off for a first install) |
| `--purge`, `--delete-saves-backup` | uninstall, restore | See "Remove everything" |
| `--forget-record` | uninstall, restore | When Relight's record cannot be read; see troubleshooting |
| `--no-wait` | run | Start the game and return at once |
| `--output <file>`, `-o` | report | Where to write the zip |
| `--licenses` | about | Print the licence texts of what Relight installs |
| `--version` | `relight` alone | Print Relight's version and stop |
| `--help`, `-h`, `-?` | every command | What the command does and its options |

An option used where it does not apply is an error (exit code 2). The words an option takes
(`on`, `off`, `auto`, `observe`, `native`, `quiet`, ...) are understood in any case.

| Exit code | Means |
|---|---|
| 0 | Done, nothing to do, or a dry run |
| 1 | A check failed; a change failed and was undone; or something on the PC stopped the command (a file in use, a folder it may not write) |
| 2 | The command line was not understood |
| 3 | Refused; nothing changed |
| 4 | Incomplete: something could not be put back; the output lists it |
| 70 | A fault in Relight itself; a crash file was written (see troubleshooting) |
| 130 | Cancelled |

## 8. Changing a switch by hand: `relight\relight.cfg`

The loader's settings are a small text file in the game folder, `relight\relight.cfg`. You may
edit it with Notepad. Relight judges the file by what the loader will make of it:

| Line | Set to 0 (or removed), it switches off |
|---|---|
| `enabled=1` | everything: the game runs as if Relight were not there |
| `k1dc=1` | the graphics fix |
| `memfix=1` | the crash guards |
| `hud=1` | the HUD pinning (the HUD as the game lays it out) |
| `ui=1` (observe), `ui=2` or `3` (enlarged; with `uifonts=1` and `uirows=1`) | the interface experiment (1.1.0) |
| `savefix=2` (observe) or `1` (on) | the save fix |

- A change the loader honours is fine: `status` and `verify` show the install as installed, with
  a note "edited by hand" and what is in effect.
- A line the loader would ignore, or does not know, makes the install "damaged", and `verify`
  names that line. `relight install` writes a clean file.
- A plain `relight install` keeps what you set by hand for `k1dc`, `memfix`, `hud`, `savefix` and
  `ui=1`. Name the part to change it (`--graphics-fix on`, for example). It switches
  `enabled` back on, takes out `ui`, `uifonts` and `uirows` lines the loader does not take, and takes out
  `ui=2` or `3` once the file was edited by hand (any line): the scaling experiment goes in only with
  `--ui-scale on`.
- The loader takes `ui=2` or `3` only as the size's own factor (2 at 2560x1440 and 2560x1600, 3 at
  3840x2160) and with `hud=1`, and `ui=1` at any widescreen size; another `ui=` value makes the install
  "damaged". Use `--ui-scale` rather than editing these lines.
- `relight uninstall` removes the file whatever it holds.

Do not edit `width=` and `height=` by hand; use `--resolution`, which also sets the game's own
settings. A switch is on only when it is exactly `1`; the last line for a key wins.

## 9. Troubleshooting, by symptom

Two commands come first each time; both change nothing: `.\relight verify` and `.\relight doctor`.

### The game does not start

- **Windows names a missing `binkw32.dll` or `relight_bink.dll`.** A file was removed (see
  "Antivirus" below). `.\relight install` repairs; `.\relight uninstall` goes back.
- **It starts and closes at once.** Start it again. Relight's crash guard is designed for this:
  when a start dies in its first half minute with Relight's changes in, the next start applies
  nothing. Then run `.\relight verify`; it says what happened. If the game runs without
  Relight's changes but not with them, switch parts off one at a time (`--hud original`, then
  `--resolution off`, then `--graphics-fix off`), and send a report.
- **It does not start even with `enabled=0`.** Then Relight's changes are not the cause of that
  start. `.\relight uninstall`, try again, and check the game itself with Steam's "Verify
  integrity of game files".

### Windows blocks the loader

On a PC with Smart App Control (or a similar rule) switched on, Windows may refuse to load
Relight's `binkw32.dll`, or the graphics fix it loads, because neither is code-signed and Windows
does not know them yet. The game then does not start, or starts without Relight. `.\relight verify`
shows "Windows crash record" as `[FAIL]`: "Windows refused to load binkw32.dll into the game" (or
`k1-modern-driver-compatibility.asi`).

Relight cannot work on that PC while the rule is on, and offers no way around it. It never asks
you to switch protection off. `.\relight uninstall` puts the game back as it was. Please report
it (an issue with "false positive" in its title), with the Windows edition. Why Relight is unsigned:
[ADR 0015](adr/0015-signing.md).

### Saving crashed, or a save is damaged

1. Start the game again and load the newest save that still works.
2. `.\relight verify`. If the save fix is on and it reports a crash with code `c0000374`, or says
   the game did not end normally, switch the fix off at once: `.\relight install --save-fix off`.
3. `.\relight report` and send it.
4. Relight's copies of your saves are in its data folder (`.\relight status` shows where):
   `saves-<date>-<time>` from the first install, and `saves-<date>-<time>-before-save-fix` from
   when the save fix was switched on. Copy a save folder from there back into the game's `saves`
   folder yourself if you need it; Relight never writes into your saves.

Without the save fix, a crash while saving is the game's own known problem: quit and restart the
game now and then in long sessions ([known-issues.md](known-issues.md)).

### A black screen

A black screen was not seen on the one PC tested, so this is a procedure, not a known cure.
Close the game (Alt+F4, or Task Manager), then:

1. `.\relight verify` and `.\relight doctor`. Look at the "Screen" check: the saved size and
   refresh rate must be something the connected screen offers.
2. `.\relight install --resolution off`, start again.
3. `.\relight install --graphics-fix off`, start again. If the picture is back, the graphics
   fix is involved.
4. `.\relight report` and send it, whatever the result.

### The game runs in a small 4:3 picture instead of widescreen

The game does not check what it is told: given a size or refresh rate the screen does not offer,
it silently falls back to a small size. Two causes are known from the design:

- The screen changed since install (laptop panel against monitor). `doctor` warns under
  "Screen". Run `.\relight install --resolution <size>` on the screen in use.
- `verify` says `wide not applied: too late, the game had already started`. The loader did not
  get in before the game's own code; it then leaves the size alone on purpose. Nothing is
  broken. Please send a report: in the PC test of 1.0.0-rc.8 the loader was in time on every start.

### The HUD looks wrong at widescreen

The HUD pinning has been seen on one PC, at 1920x1080, 1920x1200 and 2560x1440. If a part of the HUD is out
of place, cut in two, overlaps another, or jumps back after loading a save or entering a new area: take a
screenshot of the whole screen and run `.\relight report` (the loader's log has a `hud` line for each part it
moved or stretched). `.\relight install --hud original` puts the HUD back as the game lays it out (in the
top-left corner). A mod that replaces the HUD's layout files has not been tried with the pinning.

If `verify` says the HUD pinning is switched off because the game did not survive a start with it: the crash
guard saw the game end right after the HUD was first changed. `.\relight report` first, then
`.\relight install` tries the pinning again, and `.\relight install --hud original` keeps it off.

### The interface is tiny on a 4K screen

Expected: the game draws its interface at its original pixel sizes. Play at 1920x1080 instead
(`.\relight install --resolution 1920x1080`); the screen enlarges it exactly twice. See
[Widescreen](#widescreen-optional). From 1.1.0 there is also an experiment that enlarges it x3 at
3840x2160, not yet working in the real game: [the interface scaling experiment](#the-interface-scaling-experiment-optional).

### Clicks land beside the buttons, a label is blank, or a menu is cut off, with interface scaling on

The experiment does not work yet in the real game (1.1.0-rc.1: clicks landed beside the buttons). Take a
screenshot, run `.\relight report`, then `.\relight install --ui-scale off` and start the game again. If `verify` says the crash guard switched the interface scaling and the HUD
pinning off: `.\relight report` first; `.\relight install` (or `--ui-scale off`) keeps the scaling off and
pins the HUD again, and `.\relight install --ui-scale on` tries the scaling again.

### An antivirus program removed `binkw32.dll` (or another file)

On VirusTotal (2026-12-15) no engine flagged the files of the last candidate, 1.0.0-rc.11 (the code of 1.0.0; the same
loader): `relight.exe` 0 of 67, and the loader 0 of 69. The loader is the `binkw32.dll` Relight puts into the game
folder. The loader of an earlier test build (version 9) was flagged by 3 of 69 engines, with labels from
machine-learning models. Loader version 10 (version information and hardening) was not flagged; which change made the
difference is not known. A scanner's verdict can change with its next update: the loader is a small unsigned DLL that
stands in for the game's video library, loads the graphics fix and changes the game's code in memory. Malware does the
same things, so a scanner that judges a file by its shape may call it a trojan.

The game cannot start without `binkw32.dll`. `.\relight status` then says the install is
damaged. Each of these brings the game back:

- Restore the file from the antivirus program's quarantine, or allow it there, and run `.\relight install`,
  which puts back what is missing. Relight never asks you to switch protection off or to add an exclusion;
  that decision is yours alone.
- `.\relight uninstall` returns the game's own file. If the file was emptied or cut short rather than
  removed, uninstall replaces it with the game's own as well.
- Steam's "Verify integrity of game files" returns the game's own file too.

Please note the product's name and the exact label, and report it (an issue with "false positive" in its title;
[SUPPORT.md](../SUPPORT.md)). The project's self-test kit is not part of a release: scanners flag its stand-in
game by heuristics. How to check the loader against its published SHA-256, and the full account:
[security.md](security.md#what-antivirus-scanners-say-about-relight).

### Steam's "Verify integrity of game files" put the original file back

Steam then replaces Relight's loader with the game's own `binkw32.dll`. Relight is switched
off and the game runs unmodified; `status`, `doctor` and `verify` say that the game's own video
library is back ("Steam's file check does this").
Run `.\relight install` again: it puts the loader back. Or `.\relight uninstall` to remove the rest.

### A game update brought a new `binkw32.dll`, or another mod replaced it

- **A new version of the game's own file:** `install` refuses and says to uninstall first.
  `.\relight uninstall` leaves the new file as it is (it is the game's), removes the rest and
  finishes. Then install again.
- **Another mod's loader:** `uninstall` leaves that file alone, removes what it can and ends
  "incomplete" (exit code 4), naming the way on: remove that mod, or use Steam's "Verify
  integrity of game files", then run uninstall again.

After any uninstall, `binkw32.dll` is the game's own file or another mod's untouched file. It is
never missing, and never Relight's loader without the game's file beside it.

### Relight's record cannot be read

`status` says "Relight's record of this install cannot be read" (or that a newer Relight made
it). Then `install` and plain `uninstall` refuse, and say to run:

```
.\relight uninstall --forget-record
```

It removes Relight's files by recognising them, and sets the record aside in the data folder as
`journal.set-aside-<date>-<time>.json` instead of deleting it. Settings changed at install
(V-Sync, refresh rate, size) cannot be put back that way: set them in the game's options. The
copy of your saves is kept. `restore --forget-record` is refused, because without the record
the settings file cannot be restored. Afterwards `.\relight install` works again.

### The game is in two Steam libraries

`install`, `uninstall`, `restore` and `run` refuse and ask which copy you mean. Add
`--game-dir "<folder>"`.

### The compatibility settings are "another kind of registry value"

Windows keeps the boxes of `swkotor.exe`'s Properties > Compatibility tab as one line of text in
the registry. If that value is something else (a list or a number, written by another tool or by
hand), Relight cannot tell what it says. Then `doctor` warns, `install` refuses and changes
nothing, `verify` warns, and `uninstall` leaves that value as it is. To clear it, open the
Registry Editor, go to
`HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers` and delete
the value named after `swkotor.exe`'s full path (no administrator needed). Then set again any
setting you want on the Compatibility tab, and run `.\relight doctor`. Checked by unit tests on a
simulated PC; not yet run on a real PC.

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
`applying` and neither of the others, while the game is not running, means that start died early.

| What happened | What verify says | What the loader does next | What you do |
|---|---|---|---|
| One start did not finish | `[warn]` | The next start applies nothing; the one after tries again | Usually nothing. Ending the game from Task Manager or Steam's Stop button in its first half minute also counts |
| The second in a row | `[FAIL]` | Stays off until `relight install` is run | `.\relight report` first (it keeps the log), then `.\relight install` to try again; `--hud original`, `--resolution off` or `uninstall` if it keeps happening |

`verify` may also say "The loader stopped: relight\relight.cfg cannot be read". Then another
program held that file when the game started (an editor, a backup or antivirus program), or
Windows refused access to it; nothing was applied on that start. Close that program and start
again; if it keeps happening, `.\relight install` writes the file again.

If the start died while a movie was playing (the start-up movies play in that first half
minute), it may be the game's own "fullscreen bug", not Relight: see
[known issues](known-issues.md#the-movie-fullscreen-bug) for how to tell by turning the movies
off once. After any crash, run `.\relight report` before you start the game again: the next
start writes a new log over the one that shows what happened.

When `install` resets the guard, it keeps the old log as `relight\relight.previous.log`, and the
one kept at the reset before as `relight\relight.previous2.log`, so the evidence survives the
repair; `relight report` includes both. Limits: a crash after the first half
minute (while saving, for example) is not noticed by the guard; verify's Windows crash record
covers that case.
One exception: a game that ends within five seconds of the HUD's first change, at any time.
The guard then keeps only the HUD pinning off at the next start, until `relight install`.

### The game's own driver switches in `swkotor.ini`

These are the game's own workarounds for graphics drivers, older than Relight and unrelated to
it. Players use them when the game crashes while loading an area, or draws wrongly, with no mod
at all. Under `[Graphics Options]` in `swkotor.ini`:

| Line | What it does | Source |
|---|---|---|
| `Disable Vertex Buffer Objects=1` | The game stops using a newer OpenGL way of sending models to the driver | [VOGONS](https://www.vogons.org/viewtopic.php?p=769103) (not re-read since: the page refused an automated read); [GOG forum, "Crash on loading"](https://www.gog.com/forum/star_wars_knights_of_the_old_republic_series/crash_on_loading), 30 January 2015, which says only "try disabling Vertex Buffer in swkotor.ini" (no exact key, no game named) |
| `Frame Buffer=0` | Frame buffer effects off (also Options > Graphics in the game) | the KOTOR FAQ, as a fix for lag ([kotor.neocities.org/faq/k1](https://kotor.neocities.org/faq/k1)) |

Relight never writes these lines, and keeps a line you added by hand through install and
uninstall (`restore` puts the whole file back as it was before install, so a line added after
install goes with it). If one of them helps, say so in a report: it tells where a problem comes
from.

### VirtualStore

`doctor` warns "Windows keeps its own copies of ... in ...\VirtualStore\...". When the game once
could not write to its own folder (a library under `C:\Program Files`, for example), Windows sent
its writes to `%LOCALAPPDATA%\VirtualStore\<the game folder without its drive>`, and the game now
reads those copies instead: its settings, its saves, even a `relight` folder that is not the one
Relight installed. Do not delete that folder blindly: your newest saves may be there. Copy the
saves you want to keep into the game's `saves` folder, move the VirtualStore folder somewhere
else (do not delete it until the game runs as you expect), then start the game and run
`.\relight doctor` again. Why Windows does this: [known issues](known-issues.md#a-stale-copy-in-windows-virtualstore-wins).

### Relight itself failed (exit code 70)

"Relight failed in a way it did not expect. This is a fault in Relight, not something you did."
The details are in a crash file, `%LOCALAPPDATA%\Relight\logs\crash-<date>-<time>.txt`, with your
user name and PC name taken out; the message names it. Please attach it to a bug report.
Relight's own logs and crash files older than 30 days are deleted when the tool next runs.

## 10. Sending a report

```
.\relight report
.\relight report --output D:\somewhere\report.zip
```

It writes one zip, `relight-report-<date>-<time>.zip`, to your Desktop if it finds it (also when
OneDrive holds it), otherwise to the current folder. It prints where, and lists what is inside:

| In the zip | What it is |
|---|---|
| `about.txt` | Relight's version (and the source commit) and what is bundled in it |
| `status.json`, `doctor.json`, `verify.json` | What those three commands show |
| `game/relight.log`, `game/relight.cfg` | The loader's log of the last game start, and its settings |
| `game/relight.previous.log`, `game/relight.previous2.log` | The loader's logs kept at the last two resets of the crash guard, if there are any |
| `game/swkotor.ini-sections.txt` | The `[Graphics Options]` and `[Game Options]` sections of the game's settings file, whole |
| `game/K1DriverCompat.log` | The graphics fix's log of the last game start (the end of it, past a million characters) |
| `relight/journal.json` | Relight's record of what it changed |
| `windows-record.txt` | What Windows recorded about crashes of the game in the last seven days (on Windows only) |
| `windows/AppCrash_swkotor.exe_<...>.wer.txt` | Windows' own reports of the newest five crashes of the game (`Report.wer` from `ReportArchive` and `ReportQueue` under `%ProgramData%\Microsoft\Windows\WER` and `%LocalAppData%\Microsoft\Windows\WER`, the newest five of all four): the modules loaded and where; left out where Windows does not let a normal user read them |
| `relight/relight-<date>.log` | Relight's own logs, the last five days |
| `relight/crash-<date>-<time>.txt` | Relight's crash files (after an exit code 70), the newest three |

Your user name, home folder and PC name are replaced by `<user>`, `<home>` and `<pc>`, and the
organisation in a work OneDrive folder ("OneDrive - Contoso") by `<org>`. Nothing
is sent anywhere: open the zip, look, and attach it yourself to an issue
([SUPPORT.md](../SUPPORT.md)). Also useful: screenshots, your graphics chip and driver version,
and what you did step by step. Never attach game files.

## 11. Uninstall, and remove everything

```
.\relight uninstall     puts back what install changed
.\relight restore       the same, and swkotor.ini back exactly as it was before Relight changed it
```

Both show a plan and ask first. `uninstall` leaves settings you changed yourself since install
alone; `restore` returns the whole settings file, so changes made since are lost (it also
undoes the two settings the graphics fix switches on by itself). A read-only flag you set on
`swkotor.ini` stays set. `restore` refuses when the backup of `swkotor.ini` is not the one
Relight made (changed since, or made by a version before 1.0.0-rc.3); `uninstall` then still
takes Relight's settings out one by one. Afterwards the copies of your
saves (the one made before install, and the one made before the save fix was switched on, if
any), and Relight's logs, are still in `%LOCALAPPDATA%\Relight`; the output says where.

To leave nothing behind:

```
.\relight restore --purge --delete-saves-backup
```

`--purge` also removes Relight's record and logs for this game. `--delete-saves-backup` (only
together with `--purge`) also deletes the copies of your saves. Your saves in the game folder
are never touched. The last line then reads "Nothing of Relight is left for this game." Delete
the folder with `relight.exe` yourself; that is all there is.

With `--purge` alone the copies of your saves are kept, and the plan says where. They are then
the only thing of Relight's left under `%LOCALAPPDATA%\Relight`.

If the tool cannot run at all, the manual way is in
[testing.md](testing.md#backing-out-completely).
