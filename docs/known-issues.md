# Known issues

Problems you may meet with Relight installed, and what to do about each. Most belong to the game itself and happen
without Relight too.

This page covers version 1.2.0, the latest release. Relight has run on one real PC, a laptop with Intel Arc graphics
and Windows 11 ([what ran where](testing.md#what-was-tested-where)), so most of this list comes from the game's
history ([PCGamingWiki](https://www.pcgamingwiki.com/wiki/Star_Wars:_Knights_of_the_Old_Republic), the issues
reported to KMRP, a much larger mod that Relight's research builds on) and from how Relight is built. Where an item
was not tried with Relight, it says so.

**Contents:** [the known limits of 1.2.0](#known-limits-of-120) · [what the PC tests found](#what-the-pc-tests-found) ·
[saving](#saving) · [movies](#movies) · [graphics drivers](#graphics-drivers) · [during play](#during-play) ·
[Windows, security and Steam](#windows-security-and-steam) · [Relight's own limits](#relights-own-limits) ·
[design limits](#design-limits)

## Known limits of 1.2.0

What version 1.2.0 does not do, and what has not been tried, in one list. The sections further down say more.

### What was tried, and what was not

- **One PC.** Everything seen in a real game was seen on one laptop with Intel Arc graphics (Intel driver
  32.0.101.8991) and Windows 11: no crash, the graphics fix, all seven widescreen sizes on a 16:10 and a 16:9 screen,
  the HUD pinned, combat, dialogue, saving and loading, and a start without Steam running.
- **Not tried:** AMD and NVIDIA graphics, other Intel chips and drivers, Windows 10, and other mods next to Relight
  ([compatibility.md](compatibility.md)). On AMD or NVIDIA, start with `.\relight doctor` and run `.\relight verify`
  after the first start; if something is wrong, `.\relight report`, then `--graphics-fix off` or `uninstall`.
- **Some of the loader's refusals cannot be triggered by play.** Most have scenarios in CI's stand-in game; the rest
  are checked on the build machine only ([Not yet verified](testing.md#not-yet-verified)).

### What 1.2.0 does not do

- **Only the Steam version, with its English 1.03 executable.** Relight knows that exe by its fingerprint and refuses
  any other: GOG, disc, another language or version, KOTOR II. Relight's own texts are in English.
- **Menus and text stay small at high resolutions**, and Relight does not enlarge them
  ([more](#the-interface-is-small-at-3840x2160)).
- **The HUD pinning knows the game's own HUD layouts only.** A mod that replaces them (`mipc*` `.gui` files in
  `Override`) has not been tried, and its HUD may end up placed wrongly. `.\relight doctor` names such files (check
  `other-files`); `.\relight install --hud original` leaves the HUD as the game, or the mod, lays it out.
- **No full-size movies, no sharp or larger fonts**, and only the seven sizes. While widescreen is on, change the
  size with `.\relight install --resolution`, not in the game's options ([why](#changing-the-screen-size-in-the-games-options)).
- **The save fix is experimental.** It has run on one PC with one game build. `on` can damage saves if it is wrong
  for a game build. It is off unless you ask for it ([saving](#saving)).
- **The crash guard sees early deaths only** ([more](#the-crash-guard-can-switch-relight-off-after-two-quick-kills)).

### What you rely on

- **Relight is not code-signed.** SmartScreen asks on the first run; Smart App Control, where it is on, may block
  `relight.exe` or the loader, with no way around it ([more](#windows-may-refuse-the-unsigned-loader)).
- **An antivirus program may flag the loader** ([what to do](#antivirus-programs-and-smart-app-control)).
- **The graphics fix is a third party's work:** Synchro's K1 Modern Driver Compatibility 2.0.1, shipped unmodified.
  Relight did not write or review its inside; the loader loads it only when its SHA-256 is the one compiled into the
  loader.
- **No build attestation for 1.0.0**, which was built while the repository was private; it is checked by its SHA-256
  in `SHA256SUMS.txt` ([README](../README.md#verify-a-download)).
- **Eight limits of the design itself**: [Design limits](#design-limits).

## What the PC tests found

### The HUD sits in the top-left corner at widescreen

Seen on the real PC (2026-12-14, at 1920x1080 and 3840x2160): without help, the minimap, the menu buttons, the party
portraits and the action bar are drawn in the top-left corner at their original size. The game picks its HUD layout
by the screen's width and has layouts only for 1024, 1280 and 1600 pixels; at any other width it loads its 800x600
layout, whose positions are absolute. (At 1600x900 it loads the 1600x1200 layout, which is taller than the screen,
so Relight moves its lower controls up.)

Relight pins the HUD to the screen's edges at its original size, by default with widescreen. Its rule puts all 108
parts of the HUD within a few pixels of where the game's own larger layouts have them
([the rule](how-it-works/10-how-the-interface-is-drawn.md#pinning-the-hud)). On the real PC the HUD ran along the
edges at 1920x1080, 1920x1200 and 2560x1440, with combat, dialogue, saving and loading as usual.

`.\relight install --hud original` leaves the HUD as the game lays it out. If a part looks wrong, or the game
crashes with the HUD pinned: [the user guide](user-guide.md#the-hud-looks-wrong-at-widescreen).

### The game crashes with Relight's changes applied (Intel Arc)

Status on 2026-12-14: **resolved on the one real PC tried** (an Intel Arc laptop, Windows 11 26H2, Intel graphics
driver 32.0.101.8991). An early test build crashed there on every start. 1.0.0-rc.8 ran there without a crash: every
start ran past half a minute, with the crash guards in, the graphics fix's lighting back, widescreen, high graphics
settings, and saving and loading as usual. Other Intel chips and drivers have not been tried.

There were two causes. Relight's own: the crash guards went in while Steam was still unpacking the game's code
(fixed in 1.0.0-rc.7: Relight waits for the start gate on every start). And Intel's 32-bit OpenGL driver, which reads
each of the graphics fix's shader programs past its end and crashes. Since 1.0.0-rc.8 the loader hands the driver
each program with a zero byte added after it, on every graphics card; the graphics fix's file stays unmodified
([how it works](how-it-works/06-why-it-looks-wrong-on-intel.md#relights-workaround-for-intels-driver)).

What to do:

- **On Intel Arc:** install as usual; the graphics fix is on. After the first start, `.\relight verify` should say
  "Intel driver workaround in: N program(s) handed over terminated", with N above 0. If it says the workaround is not
  in, it gives the reason: switch the fix off with `.\relight install --graphics-fix off` and send a report.
  `doctor`'s "Graphics card" check passes once a start shows the workaround in and the game still running after half
  a minute.
- **If the game closes a few seconds after start** with the fix on: run `.\relight report`, then
  `.\relight install --graphics-fix off`.

Relight does not change driver settings.

## Saving

### Saving: memory that is never given back

Every time the game writes a save, it forgets one buffer for each part of the save. Steam's version can use at most
2 GB of memory, and Steam's wrapper blocks the usual "4 GB" change (KMRP issue 159). In a long session with many
saves, more so at 3840x2160, the game can run out of memory and crash in the middle of writing a save (a report from
2018 describes exactly that at 2560x1080).

- **Without anything new:** quit and restart the game now and then in long sessions.
- **The save fix** ([user guide](user-guide.md#the-save-fix-optional-experimental-it-can-damage-saves)) has run on
  one PC, with a 1.1.0 test build (2026-12-16): observe looked at 13 buffers over three saves and saw none handed out
  again or changed; `on` then gave 25 back over three sessions, with saving and loading as usual. It **can damage
  saves if it is wrong for a game build**: read [ADR 0016](adr/0016-fixes-from-kmrp-research.md) first.
- **If saving crashed:** [the user guide](user-guide.md#saving-crashed-or-a-save-is-damaged).

### Steam Cloud is not a full backup

The game's cloud space is 10 MB, and once the saves are bigger than that, syncing stops
([Steam community, 25 October 2024](https://steamcommunity.com/app/32370/discussions/0/4695658043402201794/);
[SteamDB](https://steamdb.info/app/32370/ufs/)). A save folder without `SAVEGAME.sav` can freeze the game when
loaded; KMRP's notes trace this to Steam Cloud not holding that file. Relight neither causes this nor can fix it.
Keep a copy of saves you care about outside the game folder: Relight's own copies are taken only before the first
install and when the save fix is switched on.

## Movies

### Movies are black with widescreen

With a widescreen size, some players see the movies black, often with their sound playing. The game switches the
screen to 640x480 for every movie and back afterwards, and that switch is where it goes wrong. It is reported without
Relight too (PCGamingWiki; KMRP [issue 48](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch/issues/48),
on an AMD card).

With Relight it was seen once on the test PC, at 2560x1440 on a 3840x2160 desktop (1.1.0-rc.2, 2026-12-17): on the
first start after a fresh install the sound played, the screen stayed black, and Windows recorded an "Application
Hang" 25 seconds after the start. No later start there stayed black. The cause is not proven: the game's own black
screen around the movie switch, or the graphics fix stalling on that first start, both fit. Relight's own changes do
not touch the movie switch.

If it happens to you, follow [A black screen](user-guide.md#a-black-screen). Players also report that it helps to run
the game on the dedicated graphics chip of a laptop with two (Windows Settings > System > Display > Graphics), and,
if it keeps happening, to play at the original size (`relight install --resolution off`) or skip the intro movies.

### Skipping the intro movies

You can skip the three logo movies at start by renaming them, which takes out the first movie switches, where the
"fullscreen bug" (below) most often bites. In the game's `movies` folder, rename `leclogo.bik`, `biologo.bik` and
`legal.bik` (for example to `leclogo.bik.off`); rename them back to have them again. Relight does not touch the
`movies` folder, and Steam's "Verify integrity of game files" puts the files back under their own names.

### The movie "fullscreen bug"

The game can crash or minimise itself at start, or between two movies played one after the other, with no mod at
all. The KOTOR FAQ calls this the "fullscreen bug", and a widescreen size makes it more likely
([kotor.neocities.org/faq/k1](https://kotor.neocities.org/faq/k1);
[appuals.com](https://appuals.com/fix-kotor-crashing-on-windows-10/)). The start-up movies play in the first half
minute, so such a crash counts in Relight's crash guard, and two in a row switch Relight off.

- **How to tell:** rename the three logo movies (above). If the starts that died stop, the movies were the cause.
  The FAQ's own advice, `Disable Movies=1` under `[Game Options]` in `swkotor.ini`, is a real key, but no other source
  confirms that `=1` skips the movies in KOTOR 1 (a KOTOR 2 player reported that it did not), so movies that still
  play prove nothing. Set it back to `0` afterwards; Relight keeps a key you set by hand.
- A screen that offers no 640x480 mode can crash the game when a movie starts. `relight doctor` warns about it
  (check `screen`). In the graphics driver's settings, let the graphics card do the scaling, or add 640x480 as a
  custom resolution.
- When you report a start that died, say whether a movie was playing.

### No keyboard or mouse after the intro movies

Sometimes, after the start-up movies, the game does not react to the keyboard or mouse. Minimise the game (Windows
key) and bring it back. Relight does not fix this.

## Graphics drivers

What to try, and in which order, on each family of cards is in the guides:
[Intel](guides/intel.md#5-your-card-intel), [AMD](guides/amd.md#5-your-card-amd-radeon),
[NVIDIA](guides/nvidia.md#5-your-card-nvidia-geforce).

### NVIDIA: white flashes or half-drawn menus

NVIDIA's driver can show an OpenGL game through a Direct3D swap chain instead of natively: NVIDIA Control Panel >
Manage 3D settings > "Vulkan/OpenGL present method" > "Prefer layered on DXGI Swapchain". On that path the game can
show frames it has not finished drawing: a white flash in the menus, a menu's backdrop alone, or a half-drawn scene
when a menu closes. The driver's default, Auto, showed the game natively in KMRP's tests; the layered path is reached
when the global setting was changed, by hand or for a feature such as RTX HDR or Windows' Auto HDR
([KMRP, "NVIDIA present method"](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch/blob/main/docs/nvidia-present-method.md)).

If you see this, set Program Settings > `swkotor.exe` > "Vulkan/OpenGL present method" > "Prefer native". HDR
features that need the layered path then do not work for the game. Not tried with Relight.

### The game crashes at start in the graphics driver

When Windows' record of a crash at start names `nvoglv32.dll` (NVIDIA), `atioglxx.dll` (AMD) or an `ig...icd32.dll`
(Intel), the crash happened inside the graphics driver's OpenGL part; `relight verify` shows the file (check
"Windows crash record"). Update the graphics driver or, if the crashes began with a driver update, go back to the
previous one. Then try without Relight's graphics fix (`relight install --graphics-fix off`) to see whether it is
involved, and send a report. On Intel Arc, see [above](#the-game-crashes-with-relights-changes-applied-intel-arc).

### AMD: switching off `Frame Buffer`

On AMD cards, some players report crashes or broken graphics that stop with `Frame Buffer=0` in `swkotor.ini`, under
`[Graphics Options]` (the in-game option "Frame Buffer Effects"; PCGamingWiki). It switches off effects that the
graphics fix is meant to make work, so try with the fix first. Relight leaves the switch as you set it
([user guide](user-guide.md#the-games-own-driver-switches-in-swkotorini)).

Nothing of Relight has been tried on AMD graphics yet. For a first try on a dedicated Radeon card:

- Install for the screen's size, for example `.\relight install --resolution 2560x1440`. The graphics fix is on, as
  everywhere.
- If the game crashes or looks broken, try `Frame Buffer=0` first, then `.\relight install --graphics-fix off`.
  After a crash, run `.\relight report` before the next start.
- K1DC's own `look=ati` setting only changes how the lighting looks. It is not a fix for AMD.
- Never copy an old `atioglxx.dll` (an old fix for ATI cards) into the game folder. `relight doctor` names one if it
  is there (check `other-files`).

## During play

### The game minimises itself after Taris

Some players report that, after leaving Taris, the game keeps minimising itself, often at a movie. The workaround on
PCGamingWiki is to play in a window for that stretch (`FullScreen=0` in `swkotor.ini`, under `[Graphics Options]`)
until Dantooine, then set it back to `1`. Not tried with Relight. With widescreen on, a window at that size may not
fit a laptop screen.

### No mouse pointer in the menus

The game's configuration program (`swconfig.exe` in the game folder) has a switch for the hardware mouse. Change it
and try again (PCGamingWiki). Relight does not change it.

### Dialogue skips after hours of play

After many hours in one session, spoken lines can be cut short or skipped. Save, quit and start the game again
(PCGamingWiki). Restarting now and then also helps with the memory problem under [saving](#saving).

### Alt-Tab rebuilds everything

Coming back with Alt-Tab in full screen makes the game rebuild its picture and reload every texture. That is slow and
uses memory, and players have reported freezes at that moment (KMRP issue 96). Avoid Alt-Tab during long sessions,
especially at 3840x2160, and save before you switch away.

### The mouse can leave the game on a second monitor

With two monitors, the mouse can move onto the other screen while the game is in full screen. Relight does not fix
this: the fix needs Windows functions that Relight's loader, by design, does not use
([ADR 0016](adr/0016-fixes-from-kmrp-research.md)). Play on one screen, or disconnect the other monitor while you
play.

## Windows, security and Steam

### Antivirus programs and Smart App Control

Relight's loader, `binkw32.dll`, stands in for the game's video library and changes the game's code in memory.
Malware does the same, so antivirus programs sometimes flag such files, for any mod built that way (McAfee, Trapmine
and Arctic Wolf have, in public reports). No engine on VirusTotal flagged the files of 1.2.0 (2026-12-18), but
verdicts change. Microsoft Defender did not block the installed loader on the tested PC. Every scan, and how to check
the loader against its published SHA-256: [security.md](security.md#what-antivirus-scanners-say-about-relight).

If your antivirus program removes or blocks `binkw32.dll`, the game does not start. Nothing else is damaged. Any of
these brings the game back:

- Restore or allow the file in the quarantine, and run `relight install`. That decision is yours: Relight never asks
  you to switch protection off or to add an exclusion.
- `relight uninstall` puts the game back as it was.
- Steam's "Verify integrity of game files" is expected to put the game's own file back (other projects' notes say so;
  we have not observed it ourselves).

Then please tell us ([SUPPORT.md](../SUPPORT.md#if-an-antivirus-program-flags-or-removes-a-file)). The self-test kit
for developers is not part of a release; scanners flag its stand-in game by heuristics (16 of 69 engines).

Smart App Control is a Windows 11 protection that blocks programs Windows does not know; newer Windows 11 updates let
you switch it in Windows Security without resetting Windows. Where it is on, Windows may block `relight.exe` or the
loader ([below](#windows-may-refuse-the-unsigned-loader)).

### Windows' Fault Tolerant Heap outlives an uninstall

After the game has crashed a few times, Windows may switch on its Fault Tolerant Heap for `swkotor.exe` by itself. It
quietly works around some memory faults, and stays on after Relight is uninstalled and after the crashes stop.
`relight doctor` says when it is on. The save fix's observe run cannot be judged while it is, so
`relight install --save-fix on` is refused.

To clear it, run `Rundll32.exe fthsvc.dll,FthSysprepSpecialize` from an elevated command prompt (a terminal opened as
administrator). Microsoft's caution: this clears Windows' list for every program, so another program it was
protecting may begin to crash again
([Microsoft Learn, "Fault Tolerant Heap"](https://learn.microsoft.com/en-us/previous-versions/windows/win32/win7appqual/fault-tolerant-heap),
written for Windows 7; not yet tried on Windows 11).

No source says that this removes the game's own entry, which is what `doctor` reads. If `doctor` still warns, open
the Registry Editor and remove the word `FaultTolerantHeap` from the value named after `swkotor.exe`'s full path,
keeping the value's other words. The value is under
`HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers` (no administrator needed), or
under the same key in `HKEY_LOCAL_MACHINE` (as administrator). Raymond Chen (The Old New Thing, 2012-01-25) places the
entry there and says to delete it.

### A stale copy in Windows' VirtualStore wins

The game's exe is an old 32-bit program without a manifest. If it once could not write to its own folder (a library
under `C:\Program Files`, for example), Windows sent its writes to
`%LOCALAPPDATA%\VirtualStore\<the game folder without its drive>`, and reads from there first from then on
([Microsoft Learn, "User Account Control architecture"](https://learn.microsoft.com/en-us/windows/security/application-security/application-control/user-account-control/architecture)):
its `swkotor.ini`, its saves, even a `relight` folder. Relight changes the real game folder, so a stale copy there
can bring the small 4:3 picture back, or hide saves.

`relight doctor` warns "Windows keeps its own copies of ... in ...\VirtualStore\..." (check "VirtualStore"). Don't
delete that folder blindly: your newest saves may be there. Copy the saves you want to keep into the game's `saves`
folder, move the VirtualStore folder somewhere else (delete it only once the game runs as you expect), then start the
game and run `.\relight doctor` again.

### Steam's "Application load error 5:0000065434"

Starting a copy of the game's folder (its `swkotor.exe` somewhere other than where Steam installed it) ends in this
message from Steam, and the game does not start. The Steam build's copy protection runs the game only from the folder
Steam installed it in. This is expected and happens without Relight too. So Relight's `first-test.ps1` never starts
its copy: it checks install and restore on the copy's files, and the first start with Relight is on the Steam install
([testing.md](testing.md#first-run-on-a-real-pc)).

## Relight's own limits

### Changing the screen size in the game's options

With widescreen on, you can still pick another size in the game's Options > Graphics > Resolution list. The game then
falls back to a small 4:3 picture or shows the menus wrongly, and Relight pins the HUD only for the size it was set
up for. Change the size with Relight instead: `relight install --resolution 1920x1080` (or another of the seven
sizes, or `off`).

### The crash guard can switch Relight off after two quick kills

The loader remembers whether the game survived its first half minute. If two starts in a row end before that, it
assumes Relight caused it and keeps everything out until `relight install`. Closing the game from Task Manager or
Steam's Stop button within half a minute counts too
([what to do](user-guide.md#relight-verify-says-the-last-start-did-not-finish)).

It does not catch a crash after the first half minute (while saving, for example); `relight verify` reads Windows'
record of it instead. Nor does it see a crash as such: the game's own runtime turns crashes into an orderly close,
sometimes with a message box such as "R6025" or "abnormal program termination". So the loader counts a close less
than ten seconds after it began changing the game as a crash (nobody quits that early), but only once the game's own
code has started, so a Steam relaunch is not counted.

For the HUD pinning alone there is a second rule, at any time: a game that ends within five seconds of the HUD's
first change has the pinning off at the next start. It counts no strike and switches nothing else off.
`relight install` switches the pinning back on; `--hud original` keeps it off.

### Windows may refuse the unsigned loader

With Smart App Control on, Windows may refuse to load Relight's `binkw32.dll`, because it is not code-signed and
Windows does not know it yet (KMRP issue 156 shows the same for KMRP's own loader). The game then does not start, or
starts without Relight; `relight verify` says so when Windows recorded it
([user guide](user-guide.md#windows-blocks-the-loader)). Relight offers no way around it; `relight uninstall` puts the
game back as it was. Why Relight is unsigned: [ADR 0015](adr/0015-signing.md).

### Run as administrator: refused

Relight never needs administrator rights. It refuses to install, uninstall, restore or change the size with
`run --resolution` when it runs elevated: started with "Run as administrator" while User Account Control is on. With
User Account Control off, or as the built-in Administrator account, it is not refused. `relight doctor` says when it
runs elevated (check `not-elevated`). A plain `relight run` is not refused, but warns that a game it starts directly
runs as administrator too.

The reason: on Windows 11 with Administrator protection on (Microsoft's 2026 security baselines switch it on), an
elevated program runs under a separate hidden account with its own profile, so `%LOCALAPPDATA%\Relight`, where
Relight keeps its record and backups, would be that account's folder, and a later normal `relight uninstall` would
not find the record.

An install made elevated under Administrator protection by a test build up to 1.0.0-rc.5 (none was published) cannot
be removed by later versions. Remove it by hand, as in [Backing out completely](testing.md#backing-out-completely),
reaching the compatibility flag (step e) and Relight's data folder (step f) from an elevated terminal. This has not
been tried on a PC.

### The interface is small at 3840x2160

Seen on the real PC (2026-12-14): at 3840x2160 the menus, the HUD and the text are tiny, and at 1920x1080 small. The
game draws its interface at its original pixel sizes whatever the screen, and Relight does not enlarge it.

On a 4K screen, play at 1920x1080 (`.\relight install --resolution 1920x1080`): the screen shows it at exactly twice
the size, so the interface looks as it does on a 1080p screen. For a sharp picture, switch on integer scaling in the
graphics driver's settings (Intel's or AMD's), if it offers it. A middle way is 2560x1440: more detail in the scene,
an interface a third smaller than at 1080p, and a slightly soft picture, because 1440 does not divide 2160 evenly.

### Interface scaling is removed (1.1.0)

<a id="interface-scaling-is-retired-for-10"></a>
<a id="interface-scaling-is-experimental-110"></a>

Relight does not enlarge the game's menus and text. Two attempts failed in the real game: up to 1.0.0-rc.8 the
800x600 main menu and small popups lost their button labels (2026-12-14,
[ADR 0018](adr/0018-pin-the-hud-retire-interface-scaling.md)), and in 1.1.0-rc.1 clicks landed beside the buttons
(2026-12-16, [ADR 0019](adr/0019-interface-scaling-from-a-census.md)); nothing on disk and no save was harmed. 1.1.0
removed it ([ADR 0020](adr/0020-interface-scaling-removed.md),
[chapter 10](how-it-works/10-how-the-interface-is-drawn.md#why-relight-has-no-interface-scaling)): `--ui-scale` is an
unknown option (exit code 2), and a plain `.\relight install` cleans up after a test build that had it
([user guide](user-guide.md#interface-scaling-not-in-relight)).

### Two monitors and black screens

KMRP has an unsolved report of a black screen on AMD with two monitors (issue 91). Relight has not been tried with two
monitors. If the game shows black, try with one monitor connected, and send a report (`relight report`).

## Design limits

Eight things Relight's design does not do. Each was weighed before 1.0.0 and left as it is: decisions, not work
waiting to be done, and none needs anything from you.

1. **When the start gate is missed, the crash guards still go in.** Widescreen is left out, but the crash guards (and
   the save fix, if on) are written into code the game may already be running. The original bytes are checked
   first, but a game thread could meet a half-written instruction, so a crash at that moment cannot be ruled out. The
   log says `gate missed`, and `verify` reports widescreen as "too late".
2. **The graphics fix is loaded before the start gate answers**, so it is in the game also on a start where the gate
   is missed. `--graphics-fix off` takes it out.
3. **The save fix's observe mode cannot prove that a buffer is still in use.** A clean count is evidence, not proof:
   hence experimental, off by default, and able to damage saves when `on`.
4. **A late crash can look like a normal close.** The game's C runtime turns some crashes into an orderly exit; more
   than ten seconds after the start the guard counts nothing. `verify` reads Windows' crash record instead.
5. **The exe's section headers are trusted once the exe has passed its identity check.** An exe made to pass the
   check and to lie in its headers is outside what Relight defends against. Use Steam's own exe.
6. **Four things rely on nobody else writing into the game folder:** the fingerprint check pins the graphics fix's
   file, not its path; the loader's log is created through a name that follows links; the video functions are passed
   on to `relight_bink.dll` by name; and the crash guard reads the last log whole, so a log made huge on purpose slows
   that one start. A program that can write there could already replace the loader or the game's files.
7. **`hud held` means the game's process was alive, not that the game answered**: a frozen picture also counts. If
   the game freezes with the HUD pinned, use `--hud original` and send a report.
8. **The HUD's crash rule ends five seconds after the HUD first appeared.** A later crash is not blamed on the
   pinning, which stays on; `verify` reads Windows' crash record and advises `--hud original`.

For reviewers: the same eight points, with the code they belong to, are in
[security.md](security.md#reviews-before-100-and-what-they-found), and the crash guard's rules in
[safety.md](safety.md#9-kill-switch-and-crash-guard).
