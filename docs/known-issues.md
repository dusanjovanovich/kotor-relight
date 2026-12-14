# Known issues

Problems a player may meet with Relight installed. Most belong to the game itself and are there
without Relight too; the last group is Relight's own limits. Each says what to do. Relight has been tried
on one real PC so far (2026-12-13), so most of this list comes from the game's history,
from [PCGamingWiki's page for the game](https://www.pcgamingwiki.com/wiki/Star_Wars:_Knights_of_the_Old_Republic),
from the issues reported to KMRP (a much larger mod that Relight's research builds on) and from
how Relight is built. Where an item was not tried with Relight, it says so.

First, one problem that was Relight's, with fixes waiting to be tried on the PC:
[the game crashes with Relight's changes applied](#the-game-crashes-with-relights-changes-applied-intel-arc).

The game's own problems, by kind: [saving](#saving), [movies](#movies),
[graphics drivers](#graphics-drivers), [during play](#during-play) and
[Windows, security and Steam](#windows-security-and-steam). Then [Relight's own limits](#relights-own-limits).

## Under investigation

### The game crashes with Relight's changes applied (Intel Arc)

Status, 2026-12-14: on the one PC Relight has been tried on (an Intel Arc 140V laptop, Windows 11 26H2,
Intel graphics driver 32.0.101.8991, version 1.0.0-rc.5), **every start with Relight's changes applied
crashed**. Crash dumps from that PC showed two separate causes:

- **About 1 second after start, without widescreen: Relight's own bug.** Steam unpacks the game's code
  when it starts. The crash guards went in while Steam was still writing that code, and Relight set the
  pages back to read-only under Steam's feet, so Steam's next write crashed the game. **Fixed in
  1.0.0-rc.7:** Relight now waits for the game's own first call (the start gate) on every start, and never
  writes to code Steam has not finished with.
- **3-4 seconds after start, with or without widescreen: Intel's OpenGL driver.** It crashes while the
  graphics fix (Synchro's K1 Modern Driver Compatibility) hands it its shader programs, at a different
  program each start: a fault inside the driver, not in the programs or in widescreen. Without the graphics
  fix the game ran, widescreen included. **Since 1.0.0-rc.7 the graphics fix is off by default on Intel Arc
  graphics** (`--graphics-fix auto`): the game then draws with its own, plainer path (flatter lighting,
  less shine and fewer reflections, no screen effects). `relight doctor` names the graphics card.

What to do:

- **On Intel Arc:** install as usual; Relight leaves the graphics fix off and says so. To try it anyway,
  for example after an Intel driver update: `.\relight install --graphics-fix on`, and back with
  `--graphics-fix auto` if the game closes a few seconds after start.
- **After a crash, run `.\relight report` before starting the game again**, and send the report. Since
  1.0.0-rc.7 the report keeps one more log, Windows' own crash reports and the game's graphics settings,
  and `relight verify` checks Windows' crash record against the last start.

Both fixes still need the PC test of 1.0.0-rc.7; this page will say how it went. Nothing has been tried on
other graphics chips yet. Relight does not change driver settings. Not tried with Relight.

### The game crashes at start in the graphics driver

When Windows' record of a crash at start names `nvoglv32.dll` (NVIDIA), `atioglxx.dll` (AMD) or
an `ig...icd32.dll` (Intel), the crash happened inside the graphics driver's OpenGL part.
`relight verify` shows the file Windows named (check "Windows crash record"). Update the
graphics driver or, if it began with a driver update, go back to the previous one; then try the
game without Relight's graphics fix (`relight install --graphics-fix off`) to see whether it is
involved, and send a report. An `atioglxx.dll` in the game folder itself is an old fix for ATI
cards, not the driver: `relight doctor` names it (check `other-files`).
On Intel Arc graphics, Intel's current OpenGL driver crashes with Relight's graphics fix, so Relight
leaves it off there: [see above](#the-game-crashes-with-relights-changes-applied-intel-arc).

### AMD: switching off `Frame Buffer`

On AMD cards some players report crashes or broken graphics that stop with `Frame Buffer=0` in
`swkotor.ini`, under `[Graphics Options]` (the in-game option "Frame Buffer Effects"; PCGamingWiki).
It switches off some effects. Relight's graphics fix is meant to make those effects work on
current drivers, so try it with the fix first; the switch is the game's own and Relight leaves it
as you set it ([user guide, section 9](user-guide.md#the-games-own-driver-switches-in-swkotorini)).

## During play

### The game minimises itself after Taris

Some players report that, after leaving Taris, the game keeps minimising itself, often at a
movie. The workaround reported on PCGamingWiki: play in a window for that stretch (`FullScreen=0`
in `swkotor.ini`, under `[Graphics Options]`) until Dantooine, then set it back to `1`. Not tried
with Relight; with widescreen on, a window at that size may not fit a laptop screen.

### No mouse pointer in the menus

If the mouse pointer is missing in the menus, the game's configuration program (`swconfig.exe`
in the game folder) has a switch for the hardware mouse: change it, and try again (PCGamingWiki).
Relight does not change it.

### Dialogue skips after hours of play

After many hours in one session, spoken lines can be cut short or skipped. Save, quit and start
the game again; each start begins fresh (PCGamingWiki). Restarting now and then also helps with
the memory problem under [saving](#saving).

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

## Windows, security and Steam

### Antivirus programs and Smart App Control

Relight puts a small DLL into the game folder that loads one more file into the game. Antivirus
programs sometimes question that shape, for any game mod built that way; vendors that have
flagged such files in public reports include McAfee, Trapmine and Arctic Wolf. If yours removes
or blocks a Relight file:

- Check that your download is genuine (its SHA-256 against `SHA256SUMS.txt`, see the
  [README](../README.md#verify-a-download)).
- Report the false positive to the antivirus vendor (each has a form for it) and to Relight
  (label "false-positive", with the vendor, the product and the file's name). Relight never asks
  you to switch protection off or to add an exclusion.
- `relight install` puts a removed file back from its backup; `relight uninstall` puts the game
  back as it was.

Smart App Control is a Windows 11 protection that blocks programs Windows does not know. Newer
Windows 11 updates let it be switched on or off in Windows Security without resetting Windows.
Where it is on, Windows may block `relight.exe` or Relight's loader (below). Relight works within
whatever protection you chose and offers no way around it.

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
verify` reads Windows' record of such a crash instead. The game's own runtime turns a crash into
a normal close (sometimes with a message box such as "R6025" or "abnormal program termination"),
so the loader cannot see a crash as such; it counts a close less than ten seconds after it began
changing the game as a crash, since nobody quits that early. A close later than that reads as a
normal close.

**After a crash, run `relight report` before starting the game again.** The next start writes a
new log over the old one, and the old one is the record of what happened. (`relight install`
keeps the earlier logs as `relight.previous.log` and `relight.previous2.log`; a plain game start
does not.)

### Windows may refuse the unsigned loader

On a PC with Smart App Control switched on, Windows may refuse to load Relight's `binkw32.dll`
because it is not code-signed and Windows does not know it yet (KMRP issue 156 shows the same
for its own loader). The game then does not start, or starts without Relight. `relight verify`
says so when Windows recorded it. There is no way around it that Relight offers; `relight
uninstall` puts the game back as it was. Why Relight is unsigned:
[ADR 0015](adr/0015-signing.md).

### Run as administrator: refused

Relight never needs administrator rights, and it refuses to install, uninstall, restore or change
the size with `run --resolution` when it runs elevated: started with "Run as administrator" while
User Account Control is on (a full administrator token). With User Account Control switched off,
or as the built-in Administrator account, it is not refused. On Windows 11 with Administrator
protection switched on (Microsoft's 2026 security baselines switch it on), an elevated program
runs under a separate hidden account with its own profile, so `%LOCALAPPDATA%\Relight`, where
Relight keeps its record and backups, would be that account's folder, and a later normal
`relight uninstall` would not find the record. Close the elevated terminal and open a normal one.
`relight doctor` says when it runs elevated (check `not-elevated`). A plain `relight run`
changes nothing and is not refused, but warns that a game it starts directly runs as
administrator too: start the game from Steam or from a normal terminal instead.

An install made elevated by 1.0.0-rc.5 or an earlier test build, under Administrator
protection, cannot be removed by later versions from either kind of terminal: its record is in
the hidden account's profile, which only an elevated run reaches, and an elevated run is now
refused. Remove it by hand, as in [Backing out completely](testing.md#backing-out-completely)
(the table after "If the tool itself fails"). The steps in the game folder are the same; the
compatibility flag (step e) and Relight's data folder (step f) belong to the hidden account, so
reach them from an elevated terminal: `regedit` started there, and `echo $env:LOCALAPPDATA`
there for the folder (copy out the saves copies you want before deleting it). This has not been
tried on a PC. Only the owner's test PCs can have such an install: no version was published.

### The interface scaler is experimental

It enlarges only the game's full-screen 640x480 menus. The main menu, the in-game HUD, popups,
tooltips and dialogue keep their size and look mismatched next to it. `relight install
--ui-scale off` switches it off.

### Two monitors and black screens

KMRP has an unsolved report of a black screen on AMD with two monitors (issue 91). Relight has not
been tried with two monitors. If the game shows black, try with one monitor connected, and send a
report (`relight report`).
