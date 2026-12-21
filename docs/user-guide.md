# User guide

From download to uninstall, with the exact commands and what each screen means.

This guide describes version 1.2.0, the latest release. Where 1.1.0 or 1.2.0 changed something, it says so.

Relight has been tried on one real PC: a laptop with Intel Arc graphics and Windows 11, with the test builds
1.0.0-rc.8 to rc.11, 1.1.0-rc.1, 1.1.0-rc.2 and 1.2.0-rc.1 in December 2026. The test build 1.0.0-rc.11 is the
code of 1.0.0; 1.1.0-rc.2 has the loader of 1.1.0 (version 12), and every part of its check passed on 2026-12-17,
with one start that stayed black once ([known issues](known-issues.md#movies-are-black-with-widescreen));
1.2.0-rc.1 has the loader of 1.2.0 (version 13), and every part of its check passed on 2026-12-18, with no black
start; the released 1.2.0 zip ran on the same PC afterwards. On that PC no start crashed,
the graphics fix ran with its lighting, widescreen ran at 1920x1080, 1920x1200, 2560x1440 and 3840x2160, the HUD
was pinned to the screen's edges, and saving and loading behaved as before
([known issues](known-issues.md#what-the-pc-tests-found)). It has not been tried on AMD or NVIDIA graphics yet.
What 1.2.0 does not do, and what has not been tried, is in [the known limits](known-issues.md#known-limits-of-120).
The screens quoted and shown here are the tool's real output on a simulated PC.

The guides for each graphics card take one path from the download to a checked install, with troubleshooting and
how to report a bug: [Intel](guides/intel.md), [AMD](guides/amd.md), [NVIDIA](guides/nvidia.md). This page is the
reference for every command.

## How to use, in six steps

The rest of this guide explains each step and every option.

**1. Unzip, and open a terminal there.** In File Explorer, right-click an empty place in the folder and choose
"Open in Terminal". `.\relight` shows the start screen.

![The relight start screen](screens/home.png)

**2. Look first.** `.\relight doctor` checks the game and this PC and changes nothing.

![relight doctor: every check passes](screens/doctor.png)

**3. Install.** `.\relight install` shows exactly what it will change, asks, and only then does it. For
widescreen, add `--resolution 1920x1200` or one of the other six sizes. On a 4K screen, use
`--resolution 1920x1080` ([why](#widescreen-optional)).

![relight install: the plan, then what was done](screens/install.png)

**4. Play.** Start the game from Steam as always, or let Relight do it: `.\relight run` starts the
game, waits until you have closed it, and then shows what Relight did in that session.

![relight run: the game was started, closed, and every check passed](screens/run.png)

**5. If something is wrong, collect a report.** `.\relight report` writes one zip with the logs, with your user
name and PC name taken out. Nothing is sent anywhere.

![relight report: what went into the zip](screens/report.png)

**6. Undo.** `.\relight uninstall` puts everything back. With `--purge --delete-saves-backup`, nothing of Relight
is left on the PC.

![relight uninstall --purge: everything put back and removed](screens/uninstall-purge.png)

## 1. Before you start

You need Windows 10 or 11 (64-bit) and *Star Wars: Knights of the Old Republic* installed from Steam. Relight was
made and tried on Windows 11. Start the game once from Steam before using Relight, so that its settings file
exists, then close it. You don't need administrator rights, .NET or an internet connection.

Run Relight from a normal terminal, not one opened as administrator. An elevated run keeps its record in another
profile, where a later uninstall cannot find it, so Relight refuses to change anything that way. "Elevated" here
means "Run as administrator" with User Account Control on. With User Account Control off, or as the built-in
Administrator account, nothing is refused.

What Relight will and will not do is on one page: [safety.md](safety.md). In short, it never edits the game's exe,
never uses the network, shows a plan and asks before every change, and records every change so it can be undone.
Problems the game has with or without Relight are in [known-issues.md](known-issues.md), and other mods in
[compatibility.md](compatibility.md).

## 2. Download and check

A release has one zip, `relight-<version>-win-x64.zip` (the tool), the checksum file `SHA256SUMS.txt` and a bill
of materials, `relight-<version>.spdx.json`. Download the zip and `SHA256SUMS.txt` from
https://github.com/dusanjovanovich/kotor-relight/releases . Then, in PowerShell, in the folder with the download:

```
Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
```

Compare the number with the line for that zip in `SHA256SUMS.txt`. If they differ, don't use the file. Version
1.0.0 has checksums only; from 1.1.0 on, releases also have a build attestation
([README](../README.md#verify-a-download)).

## 3. Unzip and open a terminal

Unzip anywhere you like. Nothing is installed by unzipping. The folder holds:

- `relight.exe`;
- this project's licence and notices, and a `licenses` folder;
- `SOURCE.txt`, which names the source the exe was built from;
- a `guides` folder, with the three guides as pages that work offline;
- `first-test.ps1`, a script for a first trial on a copy of the game
  ([testing.md](testing.md#first-run-on-a-real-pc)).

Relight is a command-line tool. In File Explorer, right-click an empty place in the folder and choose "Open in
Terminal". Commands are typed as `.\relight <command>`. If you double-click `relight.exe` instead, it shows the
start screen, explains this, and waits for Enter.

Windows may show "Windows protected your PC" the first time, because the exe is not code-signed
([ADR 0015](adr/0015-signing.md)). If you checked the download, choose "More info", then "Run anyway". Where Smart
App Control is switched on, Windows may block the exe with no such button. Relight then cannot be used on that PC
and offers no workaround. Some antivirus programs flag Relight's loader: see
[section 9](#an-antivirus-program-removed-binkw32dll-or-another-file).

## 4. Look first: `relight doctor`

```
.\relight doctor
```

It changes nothing. It runs nineteen checks and prints one line for each:

| Mark | Means |
|---|---|
| `[ok]` | Fine |
| `[warn]` | Not a refusal, but worth knowing; advice follows |
| `[FAIL]` | Relight would refuse to change the game in this state; advice follows |

"Everything looks good." at the end means you can go on. The nineteen checks are: Windows; not run as
administrator; this copy of Relight (is the download whole); the game folder; the game exe (is it exactly Steam's
build); the game is closed; other mods; other mods' files (plugins, OpenGL wrappers, leftovers of an on-disk
widescreen patch); Flawless Widescreen running; the video library; Windows compatibility mode; Windows' Fault
Tolerant Heap; the settings file; the folder location; Windows' VirtualStore; the screen; the graphics card (Intel
Arc and the graphics fix); Relight's own state; and the last game start.

"Graphics card" names the graphics adapters. With the graphics fix on and Intel Arc graphics, it adds a note
until a start has shown Relight's workaround for Intel's driver in place and the game still running after half a
minute. Then it passes ([known issues](known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).

"Fault Tolerant Heap" warns when Windows has switched its Fault Tolerant Heap on for the game, which Windows does
by itself after the game has crashed a few times. The game runs with it, but it quietly works around some memory
faults, so the save fix's observe run cannot be judged while it is on. To clear it, run
`Rundll32.exe fthsvc.dll,FthSysprepSpecialize` from an elevated command prompt (a terminal opened as
administrator). Microsoft warns that this clears Windows' list for every program, so another program it was
protecting may begin to crash again
([Microsoft Learn, "Fault Tolerant Heap"](https://learn.microsoft.com/en-us/previous-versions/windows/win32/win7appqual/fault-tolerant-heap);
written for Windows 7, and not yet tried on Windows 11). If `doctor` still warns after that, open the Registry
Editor and remove the word `FaultTolerantHeap` from the value named after `swkotor.exe`'s full path under
`HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers` (no administrator
needed), or under the same key in `HKEY_LOCAL_MACHINE` (as administrator). Keep the value's other words (Raymond
Chen, The Old New Thing, 2012-01-25).

If the game is not found, point at it: `.\relight doctor --game-dir "D:\Games\swkotor"`. `.\relight status`
shows the same facts as a summary.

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

`REFUSED` instead of a plan means nothing was changed. Each reason is listed with what to do: an exe that is not
Steam's own, the game running, another mod that loads through the same file, a `swkotor.ini` saved as UTF-16 by an
editor, and so on.

A plain install does this, in order:

- copies the game's `binkw32.dll`, `swkotor.ini` and your saves to Relight's data folder;
- adds a `relight` folder with the graphics fix, a settings file and licence texts;
- keeps the game's own video library as `relight_bink.dll`;
- sets V-Sync and a refresh rate your screen offers;
- adds one per-user compatibility flag, unless you already chose a high-DPI setting of your own for the game
  (that is left alone);
- takes an old compatibility mode off the game's exe if one is set for you: an older Windows such as `WINXPSP3`,
  or `640X480`, `256COLOR`, `16BITCOLOR`. These break Relight's in-memory changes and can give black screens. Each
  word is its own step of the plan, recorded, and put back by `uninstall` and `restore`. A mode set for all users
  is only warned about;
- last, replaces `binkw32.dll` with Relight's loader.

The complete list is in [chapter 9](how-it-works/09-what-relight-changes-on-your-pc.md).

A large saves folder takes a moment to copy, and the tool prints how far it has come. Ctrl+C during that copy stops
the install before anything in the game folder is touched (exit code 130), and the half-made copy is removed.
Before copying, Relight checks that the drive has room.

You can run `install` again at any time. It repairs what is missing (for example a `relight_bink.dll` an antivirus
program removed, from the backup), updates Relight's files, and keeps every part as it is set up unless you name
it.

### Choosing the parts

Every part follows one rule: **named = set it; not named = keep what is set up.** A first install switches the
graphics fix and the crash guards on, pins the HUD when you choose widescreen, and leaves everything else off. The
graphics fix is on by default on Intel Arc graphics too, with Relight's workaround for Intel's OpenGL driver, which
worked on the one Arc PC tried
([known issues](known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)). An install made by an
earlier test build keeps `k1dc=0` if it has it, and says that `--graphics-fix auto` now switches the fix on.

```
.\relight install --graphics-fix off      Synchro's graphics fix off (on switches it back)
.\relight install --graphics-fix on       on
.\relight install --graphics-fix auto     on, on every graphics card (what a first install does)
.\relight install --crash-fixes off       the four crash guards off
```

`--without-graphics-fix` and `--without-crash-fixes` still work and mean the same as `off`.

**On AMD graphics.** Nothing of Relight has been tried on AMD yet. On a PC with a Radeon card, install for the
screen's size, for example `.\relight install --resolution 2560x1440`. The interface keeps its original size, the
HUD is pinned to the screen's edges, and the graphics fix is on. If the game crashes or looks broken, try
`Frame Buffer=0` in `swkotor.ini` first ([section 9](#the-games-own-driver-switches-in-swkotorini)), then
`--graphics-fix off`. K1DC's own `look=ati` setting only changes how the lighting looks; it is not a fix. Never copy
an old `atioglxx.dll` into the game folder; `doctor` names one if it is there. More in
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
If you move between a laptop panel and a monitor, run the command again on the screen you play on.

Menus and text keep their original size. They are small and centred, and tiny at 3840x2160 (seen on the tested
PC). **On a 4K screen, play at 1920x1080:** the screen shows it at exactly twice the size, so the interface looks
as it does on a 1080p screen. For a sharp picture, switch on integer scaling in the graphics driver's settings
(Intel's or AMD's), if it offers it. 2560x1440 is a middle way: more detail in the scene, an interface a third
smaller than at 1080p, and a slightly soft picture (1440 does not divide 2160 evenly).

**Switching screens.** `run` takes the same `--resolution`, so one command sets the size for the screen you are on
and starts the game: `.\relight run --resolution 1920x1080` on the monitor, `.\relight run --resolution 1920x1200`
on the laptop panel. When that size is already set up, it says so in one line and starts the game. Otherwise it
shows install's whole plan for that size, asks, makes the change and then starts the game. Usually only the size
changes, but anything a repair install would do, such as a crash-guard reset, is in the plan too. Add `--yes` to
skip the question.

### The HUD at widescreen

```
.\relight install --hud pinned      the HUD along the screen's edges (the default with widescreen)
.\relight install --hud original    the HUD as the game lays it out
```

At widescreen sizes the game loads its 800x600 HUD layout, so without help the whole HUD sits in the top-left
corner (seen on the tested PC). Relight pins it to the screen's edges at its original size: the minimap top-left,
the menu buttons top-right, the portraits bottom-left, the action bar bottom-right, and the combat queue in the
middle of the bottom row. The few parts that reach across the whole layout, such as the combat message, are made
as wide as the screen.

The pinning is on whenever widescreen is, unless you choose `--hud original`. Relight then writes `hud=0`, so a
later plain `install` keeps that choice. Switching widescreen off with `--resolution off` forgets it, and
widescreen switched on again pins the HUD. Pinning needs widescreen: `--hud pinned` without it is refused. If a
start dies right after the HUD was pinned, the crash guard switches only the pinning off until the next
`relight install`.

The pinning was seen on the tested PC at 1920x1080, 1920x1200 and 2560x1440. An earlier test build put the combat
queue's icon at the right edge; the layout rule of 1.0.0 fixes that
([known issues](known-issues.md#the-hud-sits-in-the-top-left-corner-at-widescreen)).

While widescreen is on, don't change the screen size in the game's own options. Use
`relight install --resolution`.

### Interface scaling: not in Relight

Relight does not enlarge the game's menus or text. An experiment with it in the test build 1.1.0-rc.1 failed in
the real game on 2026-12-16: the menus kept their size and clicks landed beside the buttons. So 1.1.0
removed it ([ADR 0020](adr/0020-interface-scaling-removed.md)). In 1.0.0, `--ui-scale` was hidden and refused.
From 1.1.0 it is not an option at all: the tool says it does not know it (exit code 2) and changes nothing. On a
4K screen, play at 1920x1080 ([below](#the-interface-is-tiny-on-a-4k-screen)).

If you tried a test build with interface scaling (1.1.0-rc.1 or 1.0.0-rc.8), its settings are still in
`relight.cfg` as `ui=`, `uifonts=` and `uirows=` lines. From 1.1.0, `.\relight status` notes them, and a plain
`.\relight install` takes them out, puts in this version's loader (which ignores them in any case) and puts the HUD
pinning back if it is set up.

### The save fix (optional, experimental: it can damage saves)

The game forgets a little memory every time it saves, and Steam's version can use at most 2 GB. In long sessions
with many saves, and more so at 3840x2160, that can end in a crash while saving
([known-issues.md](known-issues.md)). The save fix has two modes:

| Command | What it does |
|---|---|
| `.\relight install --save-fix observe` | Changes nothing about saving. The loader watches what the game does with that memory and writes counts to its log |
| `.\relight install --save-fix on` | Gives that memory back. **If the fix is wrong for this game, it can damage the save being written, including an older save that is being overwritten** |
| `.\relight install --save-fix off` | Off (the default) |

The order is fixed on purpose:

1. Install without it first. `--save-fix on` is refused on a first install.
2. `--save-fix observe`, then play and save at least twice in one session, a minute or more apart (one save
   alone proves nothing), then quit normally.
3. `.\relight verify`. The "Last game start" line says, for example, "save fix observing: 24 save buffer(s)
   looked at over 2 saves; no free was seen (none handed out again, none changed)". That is not proof: Windows
   may leave freed memory as it was and reuse it much later, so a clean count is evidence for the developer to
   weigh, not a green light. Then run `.\relight report` and send it. If verify says any buffers were handed out
   again or changed, the game frees that memory itself: do **not** switch the fix on. If it says one save is not
   enough, or that nothing could be judged, don't switch it on either.
4. Only after that log has been read: `--save-fix on`. Relight refuses it, and says what is missing, unless all
   of this holds: the last start's log shows an observe run over two saves or more, ended by quitting the game
   normally; buffers were looked at and none was handed out again or changed; and Windows' Fault Tolerant Heap is
   off for the game (`doctor` checks that). The plan then shows the warning in full. Before anything else,
   Relight copies your saves as they are now to its data folder, as `saves-<date>-<time>-before-save-fix`. Only
   those saves are copied: saves made later, and copies in Steam Cloud, are not protected.

There is one exception to step 4. If you already wrote `savefix=1` into `relight.cfg` by hand, `on` is not
refused, because the fix is on already. The plan then shows the warning and copies the saves, unless a copy from
before the save fix is there.

So far the save fix has run on one PC, with a 1.1.0 test build on 2026-12-16. The observe run looked at 13
buffers over three saves, with none handed out again or changed. `on` then gave 25 back over three sessions, with
saving and loading as usual.

`relight status` shows the mode: "Save fix: off", "observing (changes nothing)" or "ON (experimental; it can
damage saves if it is wrong for this game)". With the fix on, verify warns when the game did not end normally, and
when the fix stopped itself. It does that for the rest of a session when the game's function does not behave as
expected.

Every switch from off or observe to on makes a fresh copy of your saves. When the fix is on already, the plan
names the copy that protects your saves and when it was made. A `savefix=1` written into `relight.cfg` by hand
gets no warning and no copy, and status still shows it as ON. Switching it on with `--save-fix on` later still
makes the copy, unless one from before the save fix exists.

Why the fix exists, and how it was judged: [ADR 0016](adr/0016-fixes-from-kmrp-research.md).

## 6. Play, and see what happened

Start the game from Steam as always. Afterwards:

```
.\relight verify
```

"The install is whole." is the good ending. The line "Last game start" says what the loader reported: graphics
fix loaded, crash guards applied, and what the fix itself logged. With the graphics fix on, it also says "Intel
driver workaround in: N program(s) handed over terminated", or why the workaround is not in. On Intel Arc that
line matters ([known issues](known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)). With
widescreen it says "HUD pinned to 1920x1080 (N element(s) moved)", or why the HUD was not pinned.

Or let Relight start the game and check afterwards:

```
.\relight run              starts the game, waits until you close it, then shows what verify shows
.\relight run --no-wait    starts the game and returns at once
.\relight run --resolution 1920x1080    first switches the widescreen size, then starts the game
```

With `--resolution` (the same sizes, `native` and `off` as for `install`), `run` first compares the size with
what is set up. If it is the same size, `run` says so in one line and starts the game. If it is another size, it
shows the plan of `install --resolution <size>` with nothing else in it, asks (or takes `--yes`), makes the change
under the same lock as `install`, then starts the game. A refusal (a size the screen does not offer, the game
running, the answer no) starts nothing and gives `install`'s reason and exit code. Without `--resolution`, `run`
changes nothing.

`run` asks Steam to start the game (`steam://rungameid/32370`) when the game is Steam's own install, and starts
`swkotor.exe` directly for a copy named with `--game-dir`. It waits up to three minutes for the game to appear (a
cold Steam is slow), then until you close it. The game counts as closed once it has been gone for ten seconds,
because Steam may end the first process and start the game again a few seconds later. Ctrl+C stops the waiting,
never the game. `run` recognises the game by the path of its exe, so another copy of the game that happens to run
does not count.

`run` refuses (exit code 3) when Relight is not installed or not in order, when the game is already running, and
on anything but Windows. If Windows cannot start the game, it says so (exit code 1). While it waits, it holds the
game's process (reading only), so it can say afterwards how long the game ran and with which exit code.

A game that ended within 15 seconds did not get past its opening. `run` then says "The game ended after N s (exit
code ...): a failed start.", shows Windows' crash record of that very process when there is one, asks you to run
`relight report` before the next start, and exits with 1. One early end is not a failed start: exit code 0, no
crash record, and the game's own code never ran (no `gate reached` in the loader's log). That is Steam's stub
handing a direct start on to Steam, which may take a while to start the game. `run` says so and goes on waiting
for the game, within the same three minutes. After a game that ran longer, `run` exits with verify's exit code.

From an elevated terminal ("Run as administrator"), `run --resolution` is refused like `install`. A plain `run`
changes nothing and goes ahead, but warns that a game it starts directly runs as administrator too. Start the game
from Steam or from a normal terminal instead.

### What Windows recorded

On Windows, `verify` also reads what Windows itself wrote down in the last seven days: a crash of `swkotor.exe`
(the Application log, event 1000), the game not responding and Windows closing it (event 1002, a hang), or Windows refusing to load Relight's loader or the graphics fix it loads
(code-integrity events 3033 and 3077). The line "Windows crash record" names the file the crash happened in and
whose it is:

| File named | Whose |
|---|---|
| `binkw32.dll` | Relight's loader |
| `relight_bink.dll` | the game's own video library |
| `*.asi` | the graphics fix (Synchro's file) |
| `swkotor.exe` | the game's own code |
| `ig*`, `nvogl*`, `atio*`, `atig*` | the graphics driver |
| `ntdll.dll`, `kernelbase.dll`, `kernel32.dll` | Windows; the fault only surfaced there |
| `unknown` | a module Windows could not name: often code loaded or made at run time; the address is given |

A crash is a `[warn]` with advice. Code `c0000374` means Windows found its memory bookkeeping damaged. With the
save fix on, verify then says to switch it off now, unless the crash came before the current install: the setting
may have been different then, and verify says "before the current install". A crash recorded before the last
start that ended well (`healthy` in a newer loader log, or since 1.2.0 an orderly close at least ten seconds after
the start, once the game's own code ran) is in the past, except heap damage (`c0000374`) with the save fix on. It is an `[ok]` with a short note ("N older
crash records from before the last good start"), not a warning.

A hang is a `[warn]` too: "Windows recorded the game as not responding at 15:25 and it was closed, 24 s after its
start". The game's window froze (a black screen, for example); it did not crash. Run `.\relight report` before
you start the game again: a later start writes over the graphics fix's log of the start that froze, and after a
hang past the first half minute the next start writes over Relight's log too. If it happens again, try
Alt+Tab first, then Win+Ctrl+Shift+B (Windows restarts the graphics driver; the screen blinks), before you close
the game, and say in the report whether the picture came back. After such a start, the line "Last game start"
also names the hang. After the start the crash guard skipped, it also says that the graphics fix's log in the game
folder is still that of the start that froze, and to run `.\relight report` now.

Windows refusing the loader or the graphics fix is a `[FAIL]` (see "Windows blocks the loader" below) until it is
over, also when a hang or a crash came after it (the game then ran without the refused file). For the loader, that is once the loader has started after it; for the graphics fix, once a later start's
log says the fix loaded. From then on it is named as over. Relight only reads this record.

The game's own runtime closes the game in an orderly way after a crash, so the loader's log can end in `exit` for
a start that crashed. When Windows recorded a crash of the game between that log's start and its `exit`, "Last
game start" says "The last start crashed" with what Windows recorded, whatever the log ends with.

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
| `--graphics-fix auto\|on\|off`, `--crash-fixes on\|off` | install | Switch a part on or off (`auto`: the graphics fix on, on every graphics card, Intel Arc included, with Relight's workaround for Intel's driver); not given = keep what is set up |
| `--without-graphics-fix`, `--without-crash-fixes` | install | The same as `off` |
| `--resolution`, `--hud pinned\|original`, `--save-fix` | install (`--resolution` also run) | See above |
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
| `savefix=2` (observe) or `1` (on) | the save fix |

- A change the loader honours is fine. `status` and `verify` show the install as installed, with a note "edited
  by hand" and what is in effect.
- A line the loader would ignore, or does not know, makes the install "damaged", and `verify` names that line.
  `relight install` writes a clean file.
- A plain `relight install` keeps what you set by hand for `k1dc`, `memfix`, `hud` and `savefix`. Name the part to
  change it (`--graphics-fix on`, for example). It switches `enabled` back on.
- `ui=`, `uifonts=` and `uirows=` lines are a test build's interface settings. From 1.1.0, the loader ignores
  them, they don't make the install "damaged", `status` notes them, and `relight install` takes them out.
- `relight uninstall` removes the file, whatever it holds.

Don't edit `width=` and `height=` by hand. Use `--resolution`, which also sets the game's own settings. A switch is
on only when it is exactly `1`, and the last line for a key wins.

## 9. Troubleshooting, by symptom

Two commands come first each time; both change nothing: `.\relight verify` and `.\relight doctor`.

### The game does not start

- **Windows names a missing `binkw32.dll` or `relight_bink.dll`.** A file was removed (see "Antivirus" below).
  `.\relight install` repairs it, and `.\relight uninstall` goes back.
- **It starts and closes at once.** Start it again. Relight's crash guard is designed for this: when a start dies
  in its first half minute with Relight's changes in, the next start applies nothing. Then run `.\relight verify`,
  which says what happened. If the game runs without Relight's changes but not with them, switch parts off one at
  a time (`--hud original`, then `--resolution off`, then `--graphics-fix off`), and send a report.
- **It does not start even with `enabled=0`.** Then Relight's changes are not the cause. Run
  `.\relight uninstall`, try again, and check the game itself with Steam's "Verify integrity of game files".

### Windows blocks the loader

On a PC with Smart App Control (or a similar rule) switched on, Windows may refuse to load Relight's
`binkw32.dll`, or the graphics fix it loads, because neither is code-signed and Windows does not know them yet. The
game then does not start, or starts without Relight. `.\relight verify` shows "Windows crash record" as `[FAIL]`:
"Windows refused to load binkw32.dll into the game" (or `k1-modern-driver-compatibility.asi`).

Relight cannot work on that PC while the rule is on, and offers no way around it. It never asks you to switch
protection off. `.\relight uninstall` puts the game back as it was. Please report it in an issue with "false
positive" in its title, and name your Windows edition. Why Relight is unsigned: [ADR 0015](adr/0015-signing.md).

### Saving crashed, or a save is damaged

1. Start the game again and load the newest save that still works.
2. `.\relight verify`. If the save fix is on and verify reports a crash with code `c0000374`, or says the game
   did not end normally, switch the fix off at once: `.\relight install --save-fix off`.
3. `.\relight report`, and send it.
4. Relight's copies of your saves are in its data folder (`.\relight status` shows where):
   `saves-<date>-<time>` from the first install, and `saves-<date>-<time>-before-save-fix` from when the save fix
   was switched on. If you need one, copy a save folder from there back into the game's `saves` folder yourself.
   Relight never writes into your saves.

Without the save fix, a crash while saving is the game's own known problem. In long sessions, quit and restart
the game now and then ([known-issues.md](known-issues.md)).

### A black screen

One black start was seen on the one PC tested (2026-12-17): the movies' sound played, the picture stayed black, and
Windows recorded the game as not responding 25 seconds after it started. The cause is not proven, so this is a
procedure, not a known cure ([known-issues.md](known-issues.md#movies-are-black-with-widescreen)). While it is
black:

1. Alt-Tab out of the game and back once.
2. If the picture stays black, press Win+Ctrl+Shift+B: it resets the graphics driver.

If the game is still black, close it (Alt+F4, or Task Manager). Then, **before you start it again**, run
`.\relight report`: the next start writes over the loader's log, and since 1.2.0 the crash guard keeps a copy of a
start that died as `relight\relight.died.log`. After that:

1. `.\relight verify` and `.\relight doctor`. Look at the "Screen" check: the saved size and refresh rate must be
   something the connected screen offers.
2. `.\relight install --resolution off`, start again.
3. `.\relight install --graphics-fix off`, start again. If the picture is back, the graphics fix is involved.
4. `.\relight report` and send it, whatever the result.

### The game runs in a small 4:3 picture instead of widescreen

The game does not check what it is told. Given a size or refresh rate the screen does not offer, it silently
falls back to a small size. Two causes are known from the design:

- The screen changed since install (laptop panel against monitor). `doctor` warns under "Screen". Run
  `.\relight install --resolution <size>` on the screen in use.
- `verify` says `wide not applied: too late, the game had already started`. The loader did not get in before the
  game's own code, so it left the size alone on purpose. Nothing is broken. Please send a report: on the tested PC
  the loader was in time on every start.

### The HUD looks wrong at widescreen

The HUD pinning has been seen on one PC, at 1920x1080, 1920x1200 and 2560x1440. If a part of the HUD is out of
place, cut in two, overlaps another, or jumps back after loading a save or entering a new area, take a screenshot
of the whole screen and run `.\relight report`. The loader's log has a `hud` line for each part it moved or
stretched. `.\relight install --hud original` puts the HUD back as the game lays it out, in the top-left corner. A
mod that replaces the HUD's layout files has not been tried with the pinning.

`verify` may say the HUD pinning is switched off because the game did not survive a start with it. The crash guard
saw the game end right after the HUD was first changed. Run `.\relight report` first. Then `.\relight install`
tries the pinning again, and `.\relight install --hud original` keeps it off.

### The interface is tiny on a 4K screen

This is expected: the game draws its interface at its original pixel sizes. Play at 1920x1080 instead
(`.\relight install --resolution 1920x1080`), and the screen enlarges it exactly twice. See
[Widescreen](#widescreen-optional). Relight does not enlarge the interface itself
([why](#interface-scaling-not-in-relight)).

### Clicks land beside the buttons after trying 1.1.0-rc.1's interface scaling

That test build's experiment did not work in the real game. Run `.\relight install` with 1.1.0 or later: it takes the
scaling settings out of `relight.cfg`, puts in a loader without scaling, and pins the HUD again. If `verify` says
the crash guard switched the interface and the HUD pinning off, the same `.\relight install` resets the guard.
Run `.\relight report` first if you want to keep the log.

### An antivirus program removed `binkw32.dll` (or another file)

The loader is the `binkw32.dll` Relight puts into the game folder. It is a small unsigned DLL that stands in for
the game's video library, loads the graphics fix and changes the game's code in memory. Malware does the same
things, so a scanner that judges a file by its shape may call it a trojan.

On VirusTotal, on 2026-12-15, no engine flagged the files of the last test build, 1.0.0-rc.11, which is the code
of 1.0.0 with the same loader: `relight.exe` 0 of 67, the loader 0 of 69. The loader of an earlier test build
(version 9) was flagged by 3 of 69 engines, with labels from machine-learning models. Loader version 10 added
version information and hardening and was not flagged; which change made the difference is not known. The loader
of the test build 1.1.0-rc.1 was flagged by 1 of 69 (2026-12-16), and the loader of 1.1.0 (version 12) by 0 of 69
(2026-12-17). No engine flagged the `relight.exe` and the zip of 1.1.0 either (2026-12-17). On 2026-12-18 no engine
flagged the files of 1.2.0: the loader (version 13), `relight.exe` and the zip, of the test build 1.2.0-rc.1 and of
the release. Each release's numbers are in its notes on GitHub. A scanner's verdict can change with its next update.

The game cannot start without `binkw32.dll`, and `.\relight status` then says the install is damaged. Each of
these brings the game back:

- Restore the file from the antivirus program's quarantine, or allow it there, and run `.\relight install`,
  which puts back what is missing. Relight never asks you to switch protection off or to add an exclusion;
  that decision is yours alone.
- `.\relight uninstall` returns the game's own file. If the file was emptied or cut short rather than
  removed, uninstall replaces it with the game's own as well.
- Steam's "Verify integrity of game files" is expected to return the game's own file too (other projects' notes say
  so; we have not observed it ourselves).

Please note the product's name and the exact label, and report it in an issue with "false positive" in its title
([SUPPORT.md](../SUPPORT.md)). The self-test kit for developers is not part of a release; scanners flag its
stand-in game by heuristics. How to check the loader against its published SHA-256, and the full account, are in
[security.md](security.md#what-antivirus-scanners-say-about-relight).

### Steam's "Verify integrity of game files" put the original file back

Steam then replaces Relight's loader with the game's own `binkw32.dll`. Relight is switched off and the game runs
unmodified. `status`, `doctor` and `verify` say that the game's own video library is back ("Steam's file check
does this"). Run `.\relight install` again to put the loader back, or `.\relight uninstall` to remove the rest.

### A game update brought a new `binkw32.dll`, or another mod replaced it

- **A new version of the game's own file:** `install` refuses and says to uninstall first. `.\relight uninstall`
  leaves the new file as it is (it is the game's), removes the rest and finishes. Then install again.
- **Another mod's loader:** `uninstall` leaves that file alone, removes what it can and ends "incomplete" (exit
  code 4). It names the way on: remove that mod, or use Steam's "Verify integrity of game files", then run
  uninstall again.

After any uninstall, `binkw32.dll` is the game's own file or another mod's untouched file. It is never missing,
and never Relight's loader without the game's file beside it.

### Relight's record cannot be read

`status` says "Relight's record of this install cannot be read", or that a newer Relight made it. Then `install`
and plain `uninstall` refuse, and say to run:

```
.\relight uninstall --forget-record
```

It removes Relight's files by recognising them, and sets the record aside in the data folder as
`journal.set-aside-<date>-<time>.json` instead of deleting it. Settings changed at install (V-Sync, refresh rate,
size) cannot be put back that way, so set them in the game's options. The copy of your saves is kept.
`restore --forget-record` is refused, because without the record the settings file cannot be restored. Afterwards
`.\relight install` works again.

### The game is in two Steam libraries

`install`, `uninstall`, `restore` and `run` refuse and ask which copy you mean. Add
`--game-dir "<folder>"`.

### The compatibility settings are "another kind of registry value"

Windows keeps the boxes of `swkotor.exe`'s Properties > Compatibility tab as one line of text in the registry. If
that value is something else (a list or a number, written by another tool or by hand), Relight cannot tell what it
says. From 1.1.0, `doctor` and `verify` then warn, `install` refuses and changes nothing, and `uninstall` leaves
that value as it is. (1.0.0 reads such a value as if it were absent.) To clear it, open the Registry Editor, go to
`HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers` and delete the value
named after `swkotor.exe`'s full path (no administrator needed). Then set again any setting you want on the
Compatibility tab, and run `.\relight doctor`. This is checked by unit tests on a simulated PC and has not yet run
on a real PC.

### You moved the game folder

Relight's record is kept per game folder path, so after a move its files are found without a record.
`.\relight install` refuses and says to uninstall first. `.\relight uninstall` removes the files, but cannot put
back the settings changed at install (V-Sync, refresh rate, size), so set those in the game's options. Then run
`.\relight install` again. It is better to uninstall before moving and install after. The record of the old path
stays in `%LOCALAPPDATA%\Relight\games` until you delete it by hand.

### `relight verify` says the last start did not finish

That is the crash guard reporting. Before the loader changes anything, it writes `applying` to
`relight\relight.log`. After half a minute it writes `healthy`, and on a normal close `exit`. A log with
`applying` and neither of the others, while the game is not running, means that start died early.

| What happened | What verify says | What the loader does next | What you do |
|---|---|---|---|
| One start did not finish | `[warn]` | The next start applies nothing; the one after tries again | Usually nothing. Ending the game from Task Manager or Steam's Stop button in its first half minute also counts |
| The second in a row | `[FAIL]` | Stays off until `relight install` is run | `.\relight report` first (it keeps the log), then `.\relight install` to try again; `--hud original`, `--resolution off` or `uninstall` if it keeps happening |

`verify` may also say "The loader stopped: relight\relight.cfg cannot be read". Then another program held that
file when the game started (an editor, a backup or antivirus program), or Windows refused access to it, and
nothing was applied on that start. Close that program and start again. If it keeps happening,
`.\relight install` writes the file again.

If the start died while a movie was playing (the start-up movies play in that first half minute), it may be the
game's own "fullscreen bug", not Relight. [Known issues](known-issues.md#the-movie-fullscreen-bug) says how to
tell, by turning the movies off once. After any crash, run `.\relight report` before you start the game again:
the next start writes a new log over the one that shows what happened.

When `install` resets the guard, it keeps the old log as `relight\relight.previous.log`, and the one kept at the
reset before as `relight\relight.previous2.log`, so the evidence survives the repair. `relight report` includes
both. At a third reset, the oldest of them goes to Relight's data folder (below) instead of being overwritten.

`uninstall` and `restore` keep the game's logs too: `relight.log`, the kept generations, `relight.died.log` and the
graphics fix's `logs\K1DriverCompat.log` go to `%LOCALAPPDATA%\Relight\games\<id>\kept-logs\<time>\`, the
newest three sets. The output names the folder. `relight report` includes them. `--purge` removes them.

The guard does not notice a crash after the first half minute (while saving, for example); verify's Windows crash
record covers that case. There is one exception: a game that ends within five seconds of the HUD's first change,
at any time. The guard then keeps only the HUD pinning off at the next start, until `relight install`.

### The game's own driver switches in `swkotor.ini`

These are the game's own workarounds for graphics drivers, older than Relight and unrelated to it. Players use
them when the game crashes while loading an area, or draws wrongly, with no mod at all. They go under
`[Graphics Options]` in `swkotor.ini`:

| Line | What it does | Source |
|---|---|---|
| `Disable Vertex Buffer Objects=1` | The game stops using a newer OpenGL way of sending models to the driver | [VOGONS](https://www.vogons.org/viewtopic.php?p=769103) (not re-checked since: the page could not be loaded); [GOG forum, "Crash on loading"](https://www.gog.com/forum/star_wars_knights_of_the_old_republic_series/crash_on_loading), 30 January 2015, which says only "try disabling Vertex Buffer in swkotor.ini" (no exact key, no game named) |
| `Frame Buffer=0` | Frame buffer effects off (also Options > Graphics in the game) | the KOTOR FAQ, as a fix for lag ([kotor.neocities.org/faq/k1](https://kotor.neocities.org/faq/k1)) |

Relight never writes these lines, and keeps a line you added by hand through install and uninstall. `restore`
puts the whole file back as it was before install, so a line added after install goes with it. If one of them
helps, please say so in a report: it tells where a problem comes from.

### VirtualStore

`doctor` warns "Windows keeps its own copies of ... in ...\VirtualStore\...". When the game once could not write
to its own folder (a library under `C:\Program Files`, for example), Windows sent its writes to
`%LOCALAPPDATA%\VirtualStore\<the game folder without its drive>`. The game now reads those copies instead: its
settings, its saves, even a `relight` folder that is not the one Relight installed.

Don't delete that folder blindly: your newest saves may be there. Copy the saves you want to keep into the game's
`saves` folder, and move the VirtualStore folder somewhere else (don't delete it until the game runs as you
expect). Then start the game and run `.\relight doctor` again. Why Windows does this:
[known issues](known-issues.md#a-stale-copy-in-windows-virtualstore-wins).

### Relight itself failed (exit code 70)

"Relight failed in a way it did not expect. This is a fault in Relight, not something you did."
The details are in a crash file, `%LOCALAPPDATA%\Relight\logs\crash-<date>-<time>.txt`, with your user name and
PC name taken out; the message names it. Please attach it to a bug report. Relight's own logs and crash files
older than 30 days are deleted when the tool next runs.

## 10. Sending a report

```
.\relight report
.\relight report --output D:\somewhere\report.zip
```

It writes one zip, `relight-report-<date>-<time>.zip`, to your Desktop if it finds it (also when OneDrive holds
it), and otherwise to the current folder. It prints where, and lists what is inside:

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
| `windows/AppCrash_swkotor.exe_<...>.wer.txt`, `windows/AppHang_swkotor.exe_<...>.wer.txt` | Windows' own reports of the newest five crashes and hangs of the game (`Report.wer` from `ReportArchive` and `ReportQueue` under `%ProgramData%\Microsoft\Windows\WER` and `%LocalAppData%\Microsoft\Windows\WER`, the newest five of all four): the modules loaded and where; left out where Windows does not let a normal user read them |
| `relight/relight-<date>.log` | Relight's own logs, the last five days |
| `relight/crash-<date>-<time>.txt` | Relight's crash files (after an exit code 70), the newest three |

Your user name, home folder and PC name are replaced by `<user>`, `<home>` and `<pc>`, and the organisation in a
work OneDrive folder ("OneDrive - Contoso") by `<org>`. Nothing is sent anywhere: open the zip, look, and attach
it yourself to an issue ([SUPPORT.md](../SUPPORT.md)). Screenshots help too, as do your graphics chip and driver
version and what you did, step by step. Never attach game files.

## 11. Uninstall, and remove everything

```
.\relight uninstall     puts back what install changed
.\relight restore       the same, and swkotor.ini back exactly as it was before Relight changed it
```

Both show a plan and ask first. `uninstall` leaves alone the settings you changed yourself since install.
`restore` returns the whole settings file, so changes made since are lost; it also undoes the two settings the
graphics fix switches on by itself. A read-only flag you set on `swkotor.ini` stays set.

`restore` refuses when the backup of `swkotor.ini` is not the one Relight made (changed since, or made by a test
build before 1.0.0-rc.3). `uninstall` then still takes Relight's settings out one by one.

Afterwards, Relight's logs and the copies of your saves are still in `%LOCALAPPDATA%\Relight`: the copy made
before install, and the one made before the save fix was switched on, if any. So are the game's logs of its last
starts (`relight\relight.log`, `logs\K1DriverCompat.log` and the logs the crash guard kept), moved from the game
folder to `games\<id>\kept-logs\<time>\` so that the evidence of a start that went wrong outlives the uninstall. The newest three
such folders stay. The output says where all of them are.

To leave nothing behind:

```
.\relight restore --purge --delete-saves-backup
```

`--purge` also removes Relight's record and logs for this game, the kept game logs included, and keeps no new
ones. `--delete-saves-backup`, only together with
`--purge`, also deletes the copies of your saves. Your saves in the game folder are never touched. The last line
then reads "Nothing of Relight is left for this game." Delete the folder with `relight.exe` yourself, and that is
all there is.

With `--purge` alone, the copies of your saves are kept, and the plan says where. They are then the only thing of
Relight's left under `%LOCALAPPDATA%\Relight`.

If the tool cannot run at all, the manual way is in [testing.md](testing.md#backing-out-completely).
