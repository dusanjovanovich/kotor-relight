# Known issues

Problems a player may meet with Relight installed. Some belong to the game itself and are there
without Relight too; some are limits of Relight. Each says what to do. As of 2026-12-13 none of
this has been seen on a real PC with Relight: the list comes from the game's history, from the
issues reported to KMRP (a much larger mod that Relight's research builds on) and from how
Relight is built.

## The game's own

### Saving: memory that is never given back

Every time the game writes a save it forgets one buffer for each part of the save. Steam's
version of the game can use at most 2 GB of memory, and cannot be given more (KMRP issue 159:
Steam's wrapper blocks the usual "4 GB" change). In a long session with many saves, and more at
3840x2160 than at 1080p, the game can run out of memory, and when that happens during a save it
can crash in the middle of writing it. A report from 2018 describes exactly that at 2560x1080.

- **What helps without anything new:** quit and restart the game now and then in long sessions.
  Each start begins with the memory empty.
- **What Relight offers:** the save fix (`relight install --save-fix observe`, later `on`). It is
  experimental and **can damage saves if it is wrong for this game**: read
  [ADR 0016](adr/0016-fixes-from-kmrp-research.md) before switching it on. Observe it first; it
  changes nothing.
- **If saving crashed:** `relight verify` says what Windows recorded about the crash. Load the
  newest save that still works; Relight's copies of your saves are in its data folder
  (`relight status` shows where).

### Steam Cloud is not a full backup

Steam Cloud keeps the game's `saves` folder only in part: the game's cloud space is 10 MB, and
once the saves are bigger than that, syncing stops
([Steam community, "PSA: Steam Cloud will stop working at some point in the game"](https://steamcommunity.com/app/32370/discussions/0/4695658043402201794/),
25 October 2024), and SteamDB lists the cloud folder as `swkotor/Saves` with a size limit
([steamdb.info/app/32370/ufs](https://steamdb.info/app/32370/ufs/)). If a save folder in the
game's list has no `SAVEGAME.sav`, the game may freeze when loading it; KMRP's notes trace this to
Steam Cloud not holding that file, with no mod at all. None of this is something Relight does or
can fix. Keep a copy of saves you care about outside the game folder. Relight's own copies of the
saves (in its data folder) are taken before the first install and when the save fix is switched
on; saves made after that are not in them.

### The movie "fullscreen bug"

The game can crash or minimise itself at start, or between two movies played one after the other,
with no mod at all. The KOTOR FAQ calls this the "fullscreen bug"; a widescreen size makes it more
likely ([kotor.neocities.org/faq/k1](https://kotor.neocities.org/faq/k1);
[appuals.com](https://appuals.com/fix-kotor-crashing-on-windows-10/)). The start-up movies play in
the first half minute, so with Relight installed such a crash counts against Relight in its crash
guard (below), and two in a row switch Relight off.

- **How to tell:** turn the movies off once, as the FAQ advises: in `swkotor.ini`, under
  `[Game Options]`, set `Disable Movies=1`. The key is real (it is in the `swkotor.ini` files
  players post, as `Disable Movies=0` under `[Game Options]`, and KMRP's notes on the game's
  start-up code name it), but that `=1` skips the movies in KOTOR 1 is not confirmed by any other
  source; a KOTOR 2 player reported that it did not. If the movies still play, it proves nothing. "If you disable movies and you're still crashing, the fullscreen
  bug isn't the problem" (FAQ). Set it back to `0` afterwards. Relight keeps a key you set by
  hand, through install and uninstall.
- A screen that offers no 640x480 mode can crash the game when a movie starts, since the game
  switches the screen to 640x480 for each one. `relight doctor` warns about it (check `screen`):
  in the graphics driver's settings, let the graphics card do the scaling, or add 640x480 as a
  custom resolution.
- When you report a start that died, say whether a movie was playing.

### Windows' Fault Tolerant Heap outlives an uninstall

After the game has crashed a few times, Windows may switch on its Fault Tolerant Heap for
`swkotor.exe` by itself. It quietly works around some memory faults and stays on after Relight is
uninstalled, and after the crashes stop. `relight doctor` says when it is on; the save fix's
observe run cannot be judged while it is, so `relight install --save-fix on` is refused. To clear
it, run `Rundll32.exe fthsvc.dll,FthSysprepSpecialize` from an elevated command prompt (a
terminal opened as administrator). Microsoft's caution: this clears Windows' list for every
program, so another program it was protecting may begin to crash again
([Microsoft Learn, "Fault Tolerant Heap"](https://learn.microsoft.com/en-us/previous-versions/windows/win32/win7appqual/fault-tolerant-heap),
written for Windows 7; not yet tried on Windows 11). No source says that this removes the game's
own entry, which is what `doctor` reads: if `doctor` still warns, open the Registry Editor and
remove the word `FaultTolerantHeap` from the value named after `swkotor.exe`'s full path under
`HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers` (no
administrator needed) or the same key under `HKEY_LOCAL_MACHINE` (as administrator), keeping the
value's other words (Raymond Chen, The Old New Thing, 2012-01-25, places the entry there and says to
delete it).

### A stale copy in Windows' VirtualStore wins

The game's exe is an old 32-bit program without a manifest. When the game is installed under
`Program Files`, Windows may send its writes to `%LOCALAPPDATA%\VirtualStore\` instead, and from
then on the game reads its `swkotor.ini`, its saves or the `relight` folder from there rather than
from the game folder. Microsoft: virtualization "supports only 32-bit apps", is off for an app
whose manifest names a requested execution level, and "Read requests are redirected to the
virtualized per-user location first" ([Microsoft Learn, "User Account Control architecture"](https://learn.microsoft.com/en-us/windows/security/application-security/application-control/user-account-control/architecture)). Relight changes the real game folder, so a stale copy there can bring the
small 4:3 picture back, or hide saves. `relight doctor` warns, naming the folder (check
"VirtualStore"). Move what you want to keep out of that folder, delete the rest, and start the
game again.

### Alt-Tab rebuilds everything

Coming back to the game with Alt-Tab in full screen makes the game rebuild its picture and
reload every texture. That is slow, it uses memory, and players have reported freezes at that
moment (KMRP issue 96). Avoid Alt-Tab during long sessions, especially at 3840x2160, and save
before you switch away.

### The mouse can leave the game on a second monitor

With two monitors the mouse can move onto the other screen while the game is in full screen.
Relight does not fix this: the fix needs Windows functions that Relight's loader, by design, does
not use ([ADR 0016](adr/0016-fixes-from-kmrp-research.md)). Play on one screen, or disconnect the
other monitor while you play.

### No keyboard or mouse after the intro movies

Sometimes, after the startup movies, the game does not react to the keyboard or mouse. Minimise
the game (Windows key) and bring it back; it then reacts. Relight does not fix this, for the same
reason as above.

### Steam's "Application load error 5:0000065434"

Starting a copy of the game's folder (its `swkotor.exe` somewhere other than where Steam installed
it) ends in this message from Steam, and the game does not start. The Steam build's copy
protection runs the game only from the folder Steam installed it in. This is expected and not a
fault of Relight; it happens without Relight too, and nothing is changed by it. Relight's
`first-test.ps1` therefore never starts its copy: it checks install and restore on the copy's
files, and the first start with Relight is on the Steam install ([testing.md](testing.md#first-run-on-a-real-pc)).
Seen on the first PC test, 2026-12-13.

## Relight's own limits

### Changing the screen size in the game's options

With widescreen or the interface scaler on, the game's own Options > Graphics > Resolution list
can be used to pick another size, and the game then falls back to a small 4:3 picture or shows
the menus wrongly. Change the size with Relight instead:
`relight install --resolution 1920x1080` (or `1920x1200`, `3840x2160`, `off`).

### The crash guard can switch Relight off after two quick kills

Relight's loader remembers whether the game survived its first half minute. If two starts in a
row end before that, it assumes Relight caused it and keeps everything out on the next start.
Closing the game from Task Manager or with Steam's Stop button within half a minute counts as
well. `relight verify` says when this has happened; `relight install` switches Relight back on.
A crash later than half a minute (while saving, for example) is not caught by it; `relight
verify` reads Windows' record of such a crash instead. Nor is a start that the game's own runtime
ends with a message box ("R6025", "abnormal program termination"): to Windows, and so to the
loader, that is a normal close.

**After a crash, run `relight report` before starting the game again.** The next start writes a
new log over the old one, and the old one is the record of what happened. (`relight install`
keeps one earlier log as `relight.previous.log`; a plain game start does not.)

### Windows may refuse the unsigned loader

On a PC with Smart App Control switched on, Windows may refuse to load Relight's `binkw32.dll`
because it is not code-signed and Windows does not know it yet (KMRP issue 156 shows the same
for its own loader). The game then does not start, or starts without Relight. `relight verify`
says so when Windows recorded it. There is no way around it that Relight offers; `relight
uninstall` puts the game back as it was. Why Relight is unsigned:
[ADR 0015](adr/0015-signing.md).

### Run as administrator: refused

Relight never needs administrator rights, and it refuses to install, uninstall, restore or change
the size with `run --resolution` when it runs elevated (a terminal opened with "Run as
administrator"). On Windows 11 with Administrator protection switched on (Microsoft's 2026 security
baselines switch it on), an elevated program runs under a separate hidden account
with its own profile, so `%LOCALAPPDATA%\Relight`, where Relight keeps its record and backups,
would be that account's folder. A later normal `relight uninstall` would not find the record.
Close the elevated terminal and open a normal one. `relight doctor` says when it runs elevated.

### The interface scaler is experimental

It enlarges only the game's full-screen 640x480 menus. The main menu, the in-game HUD, popups,
tooltips and dialogue keep their size and look mismatched next to it. `relight install
--ui-scale off` switches it off.

### Two monitors and black screens

KMRP has an unsolved report of a black screen on AMD with two monitors (issue 91). Relight has not
been tried with two monitors. If the game shows black, try with one monitor connected, and send a
report (`relight report`).
