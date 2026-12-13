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

### Steam Cloud can lose a save's main file

If a save folder in the game's list has no `SAVEGAME.sav`, the game may freeze when loading it.
KMRP's notes trace this to Steam Cloud not holding that file, with no mod at all. It is not
something Relight does or can fix. Keep a copy of saves you care about outside the game folder.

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

### The interface scaler is experimental

It enlarges only the game's full-screen 640x480 menus. The main menu, the in-game HUD, popups,
tooltips and dialogue keep their size and look mismatched next to it. `relight install
--ui-scale off` switches it off.

### Two monitors and black screens

KMRP has an unsolved report of a black screen on AMD with two monitors (issue 91). Relight has not
been tried with two monitors. If the game shows black, try with one monitor connected, and send a
report (`relight report`).
