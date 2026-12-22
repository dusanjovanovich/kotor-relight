# Known issues

These are problems you may meet with Relight installed, and what to do about each. Most belong to the game itself
and happen without Relight too. The last group is Relight's own limits.

This page covers version 1.2.0, the latest release. Relight has been tried on one real
PC: a laptop with Intel Arc graphics, Windows 11 and the Steam game, with the candidates 1.0.0-rc.8 to
1.0.0-rc.11, 1.1.0-rc.1, 1.1.0-rc.2 and 1.2.0-rc.1 (December 2026). The candidate rc.11 is the code of 1.0.0;
1.1.0-rc.2 has the loader of 1.1.0 (version 12), 1.2.0-rc.1 that of 1.2.0 (version 13). Nothing has been tried on AMD or NVIDIA graphics.

So most of this list comes from the game's history, from
[PCGamingWiki's page for the game](https://www.pcgamingwiki.com/wiki/Star_Wars:_Knights_of_the_Old_Republic),
from the issues reported to KMRP (a much larger mod that Relight's research builds on), and from how Relight is
built. Where an item was not tried with Relight, it says so.

The page starts with [the known limits of 1.2.0](#known-limits-of-120) in one list. Then come
[what the PC tests found](#what-the-pc-tests-found):
[the HUD in the top-left corner at widescreen](#the-hud-sits-in-the-top-left-corner-at-widescreen), which Relight
now pins to the screen's edges, and
[the crashes with Relight's changes applied](#the-game-crashes-with-relights-changes-applied-intel-arc), resolved
on that PC in 1.0.0-rc.8.

After that, the game's own problems, by kind: [saving](#saving), [movies](#movies),
[graphics drivers](#graphics-drivers), [during play](#during-play) and
[Windows, security and Steam](#windows-security-and-steam) (with
[what antivirus programs say about the loader](#antivirus-programs-and-smart-app-control)). Last come
[Relight's own limits](#relights-own-limits) in detail, and the eight [design limits](#design-limits).

## Known limits of 1.2.0

What version 1.2.0 does not do, and what has not been tried. Nothing here is hidden elsewhere: the sections further
down only say more about the same points.

### What was tried, and what was not

- **One PC.** Everything seen in a real game was seen on one laptop with Intel Arc graphics (Intel driver
  32.0.101.8991) and Windows 11: no crash, the graphics fix with Relight's workaround for Intel's driver,
  widescreen, the HUD pinned, combat, dialogue, saving and loading ([below](#what-the-pc-tests-found)). Other
  Intel chips and drivers, and Windows 10, have not been tried.
- **AMD and NVIDIA graphics have not been tried.** The graphics fix is made for Intel and AMD drivers, and
  Relight's other parts do not depend on the graphics card, but nobody has seen it run there. Start with
  `.\relight doctor`, and after the first start run `.\relight verify`. If something is wrong, run
  `.\relight report`, then `.\relight install --graphics-fix off` or `.\relight uninstall`.
- **All seven widescreen sizes have been tried, on one PC only.** 1920x1080, 1920x1200, 2560x1440 and 3840x2160
  were tried from 1.0.0-rc.8 on. All seven, including 1600x900, 1680x1050 and 2560x1600, were tried on 2026-12-16
  with 1.1.0-rc.1, on the laptop's 16:10 screen and on a 16:9 monitor. Each was offered, and each was reported
  fine. At 1600x900 the game loads its 1600x1200 HUD layout, which is taller than the screen, so Relight moves its
  lower controls up.
- **Starting `swkotor.exe` directly, without Steam running, was tried on one PC only** (1.1.0-rc.1, 2026-12-16),
  and was reported to work. Steam's wrapper then starts Steam, and Steam starts the game again. Relight is built
  for that: the first, short process is not counted as a crash. Starting the game from Steam or with
  `.\relight run` is still the advice.
- **Other mods next to Relight have not been tried** ([compatibility.md](compatibility.md)).
- **The loader of 1.2.0 (version 13) has run in the real game on one PC only.** Unit tests check it on the build
  machine, it ran in the stand-in game in CI on 2026-12-18 (all 59 scenarios, run 50369265580), and the same day it
  went through the PC check of loader 13 on the one test PC (Intel Arc, Windows 11), as 1.2.0-rc.1, with no black
  start; the released 1.2.0 zip then ran on the same PC
  ([testing.md](testing.md#what-was-tested-where)). Its forerunner, the loader of 1.1.0 (version 12), passed the PC
  check of loader 12 there on 2026-12-17, as 1.1.0-rc.2. One start in that check stayed black; Windows recorded the
  game as hung ("Application Hang") 25 s after it started, and the cause is not proven
  ([below](#movies-are-black-with-widescreen)).
- **The Windows stand-in suite runs in CI only.** `eng/loader-run.ps1` runs Relight's loader in a stand-in game, on
  Windows only. It first ran on GitHub's Windows machine in CI on 2026-12-15 (runs 49560710607 and 49611853690),
  with all 41 scenarios of that time passing; all 50 passed with loader 11 on 2026-12-16, and all 54 with loader
  12 on 2026-12-17 (run 50048396346), all 59 with loader 13 on 2026-12-18 (run 50369265580), and all 64 with
  loader 14 on 2026-12-22 (run 50943150765; on `main`, not released). That is a stand-in game, not the real one. The self-test kit uses the same
  stand-in programs. It passed on the PC with 1.0.0-rc.9 (five tests) and with 1.1.0-rc.1 (six tests by then,
  2026-12-16), with loader 12 (five tests, 2026-12-17), and with loader 13 in 1.2.0-rc.1 (2026-12-18). The kit is a developer tool and not part of a release
  ([testing.md](testing.md#the-stand-in-game)).
- **The code of 1.0.0 ran on that PC in one short check.** That was the candidate 1.0.0-rc.11 (loader version 10,
  2026-12-15): uninstall, install, a fight, saving and loading at 2560x1440 and 1920x1200, with `verify` and
  `doctor` green. Most of the loader's refusals that play cannot trigger have stand-in scenarios that passed in CI on
  Windows; the rest are tested on the build machine only ([Not yet verified](testing.md#not-yet-verified)).
- **Every open point in one table**, with how it will be verified:
  [Not yet verified](testing.md#not-yet-verified).

### What 1.2.0 does not do

- **Only the Steam version, and only its English 1.03 executable.** Relight knows that exe by its fingerprint and
  refuses any other: the GOG and disc versions, an exe of another language or version, KOTOR II. Relight's own
  texts are in English.
- **Menus and text stay small at high resolutions.** The game draws its interface at its original pixel size, and
  Relight does not enlarge it. Interface scaling was retired for 1.0, failed as an experiment in 1.1.0-rc.1, and
  was removed in 1.1.0 ([below](#interface-scaling-is-removed-110)). On a 4K screen, play at 1920x1080: the screen
  shows it at exactly twice the size. 2560x1440 is a middle way
  ([below](#the-interface-is-small-at-3840x2160)).
- **The HUD pinning knows the game's own HUD layouts only.** It moves the controls of a layout whose name starts
  with `mipc`, by a rule made for the game's own layout files. A mod that replaces those files (`.gui` files in
  `Override`) has not been tried, and its HUD may end up placed wrongly. `.\relight doctor` names such files (check
  `other-files`). `.\relight install --hud original` leaves the HUD as the game, or the mod, lays it out.
- **No full-size movies, no sharp or larger fonts**, and only the seven sizes. While widescreen is on, change the
  size with `.\relight install --resolution`, not in the game's own options
  ([below](#changing-the-screen-size-in-the-games-options)).
- **The save fix is experimental.** It has run on one real PC only (1.1.0-rc.1, 2026-12-16). Observe over three
  saves saw no save buffer handed out again or changed; `on` then gave 25 buffers back over three sessions, with
  saving and loading as usual. One PC and one game build are not proof for every PC. `on` can damage saves if it is
  wrong for a game build. It is off unless you ask for it ([saving](#saving)).
- **The crash guard sees early deaths only.** It counts a start that dies in its first half minute with Relight's
  changes in. A crash after the first half minute is not counted. Neither is a crash that the game's own C runtime
  turns into an orderly close after the first ten seconds. For the HUD pinning alone there is a second rule, which
  also works after the first half minute: a game that ends within five seconds of the HUD's first change has the
  pinning off at the next start. So a crash more than five seconds after the HUD first appeared, and after the
  first 30 seconds of the start, is not counted by the guard. `.\relight verify` reads Windows' own crash record
  for those cases, and with the HUD pinned it advises `.\relight install --hud original`
  ([below](#the-crash-guard-can-switch-relight-off-after-two-quick-kills)).

### What you rely on

- **Relight is not code-signed.** SmartScreen asks on the first run: check the download, then choose "More info"
  and "Run anyway". Smart App Control, where it is on, may block `relight.exe` or the loader inside the game, and
  Relight offers no way around it ([below](#windows-may-refuse-the-unsigned-loader)).
- **An antivirus program may flag the loader.** On VirusTotal (2026-12-15) no engine flagged the files of the last
  candidate, 1.0.0-rc.11, which has the code and the loader of 1.0.0: `relight.exe` 0 of 67, the loader 0 of 69.
  Three engines flagged the loader of an earlier candidate, and a verdict can change: the loader of the 1.1.0
  candidate (2026-12-16) was flagged by 1 of 69 (Cynet, without a family name). The loader of 1.1.0 (version 12)
  was flagged by 0 of 69 (2026-12-17), and so were `relight.exe` and the zip of 1.1.0: no engine flagged them. No
  engine flagged the files of 1.2.0 either (loader 13, `relight.exe` and the zip; 2026-12-18). If an antivirus program removes `binkw32.dll`, the game does not start until the file is back
  ([below](#antivirus-programs-and-smart-app-control)).
- **Eight limits of the design itself**, decided and left as they are for 1.0: [Design limits](#design-limits).
- **The graphics fix is a third party's work.** It is Synchro's K1 Modern Driver Compatibility 2.0.1, shipped
  unmodified. Relight did not write or review its inside. The loader loads the file only when its SHA-256 is the
  one compiled into the loader, and reports what the fix logs.
- **No build attestation for 1.0.0.** 1.0.0 was built while the repository was private; 1.1.0, the first release
  after it became public, is the first with a build attestation. A release without one is checked by its
  SHA-256 in `SHA256SUMS.txt` ([README](../README.md#verify-a-download)).

## What the PC tests found

### The HUD sits in the top-left corner at widescreen

Seen on the real PC (2026-12-14, version 1.0.0-rc.8, at 1920x1080 and 3840x2160): the in-game display (the
minimap, the menu buttons, the party portraits, the action bar) was drawn in the top-left corner of the screen at
its original size, not along the screen's edges.

The cause: the game picks its HUD layout by the screen's width. It has layouts for 1024, 1280 and 1600 pixels wide.
At any other width it loads its 800x600 layout (`mipc28x6`), whose positions are absolute, so the whole HUD lands
in the top-left 800x600 of the screen. Every widescreen size Relight offers except 1600x900 is such a width.

Since 1.0.0-rc.9 Relight pins the HUD to the screen's edges, at its original size. It is on by default with
widescreen. Seen on the real PC (2026-12-14, version 1.0.0-rc.9, at 1920x1080, 1920x1200 and 2560x1440): the HUD
ran along the screen's edges (`relight verify`: 67 elements moved), and combat, dialogue, saving and loading
worked.

That test showed one flaw: the largest circle of the combat queue was empty. The rule of 1.0.0-rc.9 split the
layout into a left and a right half. The combat queue sits in the middle of the bottom row, across that line, so
its icon went to the right edge of the screen alone, and its circle stayed behind.

The rule of 1.0.0 has three columns instead:

- A part in the left third of the layout stays where it is.
- A part in the right third moves right by the difference between the screen's width and the layout's.
- A part in the middle third moves by half of that, so the combat queue stays together, in the middle.

Down, there are two halves: a part in the lower half moves down by the difference in height. A part that reaches
across the whole layout (the combat message, the box the target arrows move in) is made wider instead of moved.

Applied to the game's 800x600 layout, this rule puts all 108 parts of the HUD within a few pixels of where the
game's own layouts for 1024x768, 1280x960 and 1600x1200 have them (checked against the game's files). With this
rule the combat queue's icon is in its circle; this was checked on the PC with 1.0.0-rc.10.

- `.\relight install --hud original` leaves the HUD as the game lays it out; `--hud pinned` switches the pinning
  back on.
- After a start, `.\relight verify` says "HUD pinned to 1920x1080 (N element(s) moved)", or why it was not pinned.
- If a part of the HUD looks out of place, or jumps back after a load or a new area: take a screenshot of the whole
  screen, run `.\relight report`, and send both.
- If the game crashes with the HUD pinned: `.\relight report` first, then `.\relight install --hud original`.

### The game crashes with Relight's changes applied (Intel Arc)

Status on 2026-12-14: **resolved on the one real PC tried.** On that PC (an Intel Arc laptop, Windows 11 26H2,
Intel graphics driver 32.0.101.8991), every start of version 1.0.0-rc.5 with Relight's changes applied crashed.
Version 1.0.0-rc.8, with the graphics fix switched on, ran there without a crash. Seen on the real PC
(2026-12-14), with its laptop panel (1920x1200) and a 4K monitor:

- Every start ran past half a minute (`healthy` in the loader's log). No crash, and no error from Windows.
- The start gate was reached and the four crash guards went in (`memfix applied 4/4`) on every start.
- With the graphics fix on, Relight's workaround handed every fragment program to the driver with a zero byte at
  the end: 67 for each drawing context, up to 335 in one session, none passed on without one. The fix's lighting
  was back.
- Widescreen worked at 1920x1080, 1920x1200 and 3840x2160.
- Saving and loading worked, also with an old save from Steam Cloud.
- High graphics settings worked: 8x anti-aliasing, 16x anisotropic filtering, frame-buffer effects and soft
  shadows.

Since 1.0.0-rc.9 the graphics fix is on by default on Intel Arc too (`--graphics-fix auto` now means on
everywhere), with the workaround. It has worked on one Arc PC with one Intel driver; other Intel chips and drivers
have not been tried.

The crash dumps of the rc.5 test had shown two separate causes:

- **About 1 second after start, without widescreen: Relight's own bug.** Steam unpacks the game's code when it
  starts. The crash guards went in while Steam was still writing that code, and Relight set the pages back to
  read-only under Steam's feet, so Steam's next write crashed the game. Fixed in 1.0.0-rc.7: Relight now waits for
  the game's own first call (the start gate) on every start, and never writes to code Steam has not finished with.
- **3-4 seconds after start, with or without widescreen: Intel's OpenGL driver.** It crashed while the graphics
  fix (Synchro's K1 Modern Driver Compatibility) handed it its shader programs, at a different program each start.
  It was not widescreen. 1.0.0-rc.7 switched the graphics fix off by default on Intel Arc, and 1.0.0-rc.8 brought
  the workaround below.

The cause of the driver crash was found later, in the same dumps. The graphics fix passes each of its fragment
programs to the driver as text with its exact length and no zero byte at the end. The OpenGL specification allows
that. Intel's 32-bit OpenGL driver ignores the length and reads on to the first zero byte, so it reads past the
end of the program into whatever lies behind it in memory. The compile then fails, and the driver crashes in its
own error handling. Whether a zero byte happened to follow a program decided which program failed, so it was a
different one each start. The programs themselves are fine.

Relight's workaround is new in 1.0.0-rc.8, and was seen working on the real PC on 2026-12-14. Relight's loader
gives the driver a copy of each fragment program with a zero byte added after it; the length it passes stays the
same. The graphics fix file stays as released, unmodified. The workaround is in on every graphics card, since a
driver that follows the specification never reads the added byte. How it works:
[chapter 6](how-it-works/06-why-it-looks-wrong-on-intel.md#relights-workaround-for-intels-driver).

What to do:

- **On Intel Arc:** install as usual; the graphics fix is on. After the first start, run `.\relight verify`. The
  line "Last game start" should say "Intel driver workaround in: N program(s) handed over terminated", with N above
  0. If it says the workaround is not in, it gives the reason: switch the fix off with
  `.\relight install --graphics-fix off` and send a report. `relight doctor`'s "Graphics card" check passes once a
  start shows the workaround in and the game still running after half a minute.
- **If the game closes a few seconds after start** with the fix on: run `.\relight report`, then turn the fix off
  with `.\relight install --graphics-fix off`.
- **After a crash, run `.\relight report` before starting the game again**, and send the report. The report keeps
  one more log, Windows' own crash reports and the game's graphics settings, and `relight verify` checks Windows'
  crash record against the last start.

Nothing has been tried on other graphics chips yet. Relight does not change driver settings.

## Saving

### Saving: memory that is never given back

Every time the game writes a save, it forgets one buffer for each part of the save. Steam's version of the game can
use at most 2 GB of memory, and cannot be given more: Steam's wrapper blocks the usual "4 GB" change (KMRP issue
159). In a long session with many saves the game can run out of memory, more so at 3840x2160 than at 1080p. When
that happens during a save, it can crash in the middle of writing it. A report from 2018 describes exactly that at
2560x1080.

- **What helps without anything new:** quit and restart the game now and then in long sessions. Each start begins
  with the memory empty.
- **What Relight offers:** the save fix (`relight install --save-fix observe`, later `on`). It is experimental and
  has run on one PC only (the 1.1.0 candidate, 2026-12-16), where observe showed no buffer handed out again or
  changed. It **can damage saves if it is wrong for a game build**: read
  [ADR 0016](adr/0016-fixes-from-kmrp-research.md) before switching it on. Observe it first; observe changes
  nothing.
- **If saving crashed:** `relight verify` says what Windows recorded about the crash. Load the newest save that
  still works. Relight's copies of your saves are in its data folder (`relight status` shows where).

### Steam Cloud is not a full backup

Steam Cloud keeps the game's `saves` folder only in part. The game's cloud space is 10 MB, and once the saves are
bigger than that, syncing stops
([Steam community, "PSA: Steam Cloud will stop working at some point in the game"](https://steamcommunity.com/app/32370/discussions/0/4695658043402201794/),
25 October 2024). SteamDB lists the cloud folder as `swkotor/Saves` with a size limit
([steamdb.info/app/32370/ufs](https://steamdb.info/app/32370/ufs/)). If a save folder in the game's list has no
`SAVEGAME.sav`, the game may freeze when loading it. KMRP's notes trace this to Steam Cloud not holding that file,
with no mod at all.

Relight neither causes this nor can fix it. Keep a copy of saves you care about outside the game folder. Relight's
own copies of the saves (in its data folder) are taken before the first install and when the save fix is switched
on; saves made after that are not in them.

## Movies

### Movies are black with widescreen

With a widescreen size, some players see the movies black, often with their sound playing. The game switches the
screen to 640x480 for every movie and back afterwards, and that switch is where it goes wrong. It is reported
without Relight too (PCGamingWiki; KMRP
[issue 48](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch/issues/48), black movies with sound
on an AMD card). With Relight it was seen once, on the test PC with Intel Arc graphics, at 2560x1440 on a
3840x2160 desktop (1.1.0-rc.2, 2026-12-17): on the first start after a fresh install the movies and music played
but the screen stayed black, and the game was ended. The crash guard counted that start and ran the next one
without Relight's changes, as it should. After uninstall and a new install, every start at the same settings was
normal. The loader's log of that start was not kept.

On 2026-12-18 the PC's own records of that start were read. Windows recorded an "Application Hang" for
`swkotor.exe` 25 seconds after it started: the program "stopped interacting with Windows and was closed". So the
game's window stopped answering while its sound went on. The cause is still not proven. Two explanations fit: the
game's own black screen around the switch for movies ([below](#the-movie-fullscreen-bug)), or the graphics fix,
which takes over how each picture is shown, stalling on that first start. Relight's own changes do not touch the
movie switch: the game's code changes the screen mode for each movie, and the loader has no patch there. In the
next check on the same PC (1.2.0-rc.1, 2026-12-18) no start stayed black.

If it happens to you, in this order:

1. Alt-Tab out of the game and back once while the movie is black.
2. If the picture stays black, press Win+Ctrl+Shift+B: it resets the graphics driver.
3. Before you start the game again, run `relight report`: the next start writes over the loader's log.

What players report helps too:

- On a laptop with two graphics chips, run the game on the dedicated one (Windows Settings > System > Display >
  Graphics, or the graphics driver's own settings).
- If it keeps happening, play at the original size (`relight install --resolution off`) or skip the intro movies
  (below).

Relight does not change how movies are played; full-size movies are not part of version 1.

### Skipping the intro movies

You can skip the three logo movies at start by renaming them. Players have done this for years, and it takes out
the first movie switches, where the "fullscreen bug" (below) most often bites. In the game's `movies` folder,
rename `leclogo.bik`, `biologo.bik` and `legal.bik` (for example to `leclogo.bik.off`). Rename them back to have
them again. Relight does not touch the `movies` folder, and Steam's "Verify integrity of game files" puts the files
back under their own names.

### The movie "fullscreen bug"

The game can crash or minimise itself at start, or between two movies played one after the other, with no mod at
all. The KOTOR FAQ calls this the "fullscreen bug", and a widescreen size makes it more likely
([kotor.neocities.org/faq/k1](https://kotor.neocities.org/faq/k1);
[appuals.com](https://appuals.com/fix-kotor-crashing-on-windows-10/)). The start-up movies play in the first half
minute, so with Relight installed such a crash counts against Relight in its crash guard (below), and two in a row
switch Relight off.

- **How to tell:** first rename the three logo movies (above). If the starts that died stop, the movies were the
  cause.

  The FAQ's own advice is to turn the movies off in `swkotor.ini`, under `[Game Options]`, with
  `Disable Movies=1`. The key is real: it is in the `swkotor.ini` files players post, as `Disable Movies=0` under
  `[Game Options]`, and KMRP's notes on the game's start-up code name it. But no other source confirms that `=1`
  skips the movies in KOTOR 1, and a KOTOR 2 player reported that it did not. If the movies still play, it proves
  nothing. "If you disable movies and you're still crashing, the fullscreen bug isn't the problem" (FAQ). Set it
  back to `0` afterwards. Relight keeps a key you set by hand, through install and uninstall.
- A screen that offers no 640x480 mode can crash the game when a movie starts, since the game switches the screen
  to 640x480 for each one. `relight doctor` warns about it (check `screen`). In the graphics driver's settings, let
  the graphics card do the scaling, or add 640x480 as a custom resolution.
- When you report a start that died, say whether a movie was playing.

### No keyboard or mouse after the intro movies

Sometimes, after the startup movies, the game does not react to the keyboard or mouse. Minimise the game (Windows
key) and bring it back; it then reacts. Relight does not fix this, for the same reason as above.

## Graphics drivers

What to try, and in which order, on each family of cards is in the guides:
[Intel](guides/intel.md#5-your-card-intel), [AMD](guides/amd.md#5-your-card-amd-radeon),
[NVIDIA](guides/nvidia.md#5-your-card-nvidia-geforce).

### NVIDIA: white flashes or half-drawn menus

NVIDIA's driver can show an OpenGL game such as KOTOR through a Direct3D swap chain instead of natively: NVIDIA
Control Panel > Manage 3D settings > "Vulkan/OpenGL present method" > "Prefer layered on DXGI Swapchain". On that
path the game can show frames it has not finished drawing: a white flash in the menus, a menu's backdrop alone, or
a half-drawn scene when a menu closes.

The driver's default, Auto, showed the game natively in KMRP's tests. The layered path is reached when the global
setting was changed to prefer it, by hand or for a feature that needs it, such as RTX HDR or Windows' Auto HDR
([KMRP, "NVIDIA present method"](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch/blob/main/docs/nvidia-present-method.md)).

If you see this, set Program Settings > `swkotor.exe` > "Vulkan/OpenGL present method" > "Prefer native". The cost
is that HDR features that need the layered path do not work for the game. Relight does not change driver
settings. Not tried with Relight.

### The game crashes at start in the graphics driver

When Windows' record of a crash at start names `nvoglv32.dll` (NVIDIA), `atioglxx.dll` (AMD) or an
`ig...icd32.dll` (Intel), the crash happened inside the graphics driver's OpenGL part. `relight verify` shows the
file Windows named (check "Windows crash record").

Update the graphics driver or, if the crashes began with a driver update, go back to the previous one. Then try
the game without Relight's graphics fix (`relight install --graphics-fix off`) to see whether it is involved, and
send a report. An `atioglxx.dll` in the game folder itself is an old fix for ATI cards, not the driver;
`relight doctor` names it (check `other-files`).

On Intel Arc graphics, Intel's current OpenGL driver crashed with Relight's graphics fix, because it reads each
shader program past its end. Since 1.0.0-rc.8 Relight's loader hands the driver each program with a zero byte at
the end. On one Arc PC the game then ran without a crash (seen on the real PC, 2026-12-14), and since 1.0.0-rc.9
the fix is on by default there:
[see above](#the-game-crashes-with-relights-changes-applied-intel-arc).

### AMD: switching off `Frame Buffer`

On AMD cards, some players report crashes or broken graphics that stop with `Frame Buffer=0` in `swkotor.ini`,
under `[Graphics Options]` (the in-game option "Frame Buffer Effects"; PCGamingWiki). It switches off some effects.
Relight's graphics fix is meant to make those effects work on current drivers, so try with the fix first. The
switch is the game's own, and Relight leaves it as you set it
([user guide, section 9](user-guide.md#the-games-own-driver-switches-in-swkotorini)).

Nothing of Relight has been tried on AMD graphics yet. For a first try on a PC with a dedicated Radeon card:

- Install for the screen's size, for example `.\relight install --resolution 2560x1440`. That is widescreen; the
  interface keeps its original size, and the HUD is pinned to the screen's edges
  ([above](#the-hud-sits-in-the-top-left-corner-at-widescreen)).
- The graphics fix is on for AMD, as everywhere (`--graphics-fix auto`). Relight's workaround for Intel's driver
  ([above](#the-game-crashes-with-relights-changes-applied-intel-arc)) is in on AMD too; a driver that follows the
  OpenGL specification never reads the byte it adds.
- If the game crashes or looks broken, try `Frame Buffer=0` first (above), then
  `.\relight install --graphics-fix off`. After a crash, run `.\relight report` before the next start.
- K1DC's own `look=ati` setting only changes how the lighting looks. It is not a fix for AMD.
- Never copy an old `atioglxx.dll` into the game folder. It is an old fix for ATI cards, not meant for current
  drivers. `relight doctor` names one if it is there (check `other-files`).

## During play

### The game minimises itself after Taris

Some players report that, after leaving Taris, the game keeps minimising itself, often at a movie. The workaround
reported on PCGamingWiki is to play in a window for that stretch (`FullScreen=0` in `swkotor.ini`, under
`[Graphics Options]`) until Dantooine, then set it back to `1`. Not tried with Relight. With widescreen on, a
window at that size may not fit a laptop screen.

### No mouse pointer in the menus

If the mouse pointer is missing in the menus, the game's configuration program (`swconfig.exe` in the game folder)
has a switch for the hardware mouse. Change it, and try again (PCGamingWiki). Relight does not change it.

### Dialogue skips after hours of play

After many hours in one session, spoken lines can be cut short or skipped. Save, quit and start the game again;
each start begins fresh (PCGamingWiki). Restarting now and then also helps with the memory problem under
[saving](#saving).

### Alt-Tab rebuilds everything

Coming back to the game with Alt-Tab in full screen makes the game rebuild its picture and reload every texture.
That is slow and uses memory, and players have reported freezes at that moment (KMRP issue 96). Avoid Alt-Tab
during long sessions, especially at 3840x2160, and save before you switch away.

### The mouse can leave the game on a second monitor

With two monitors, the mouse can move onto the other screen while the game is in full screen. Relight does not fix
this: the fix needs Windows functions that Relight's loader, by design, does not use
([ADR 0016](adr/0016-fixes-from-kmrp-research.md)). Play on one screen, or disconnect the other monitor while you
play.

## Windows, security and Steam

### Antivirus programs and Smart App Control

Relight puts a small DLL into the game folder: its loader, `binkw32.dll`. The loader stands in for the game's video
library, loads the graphics fix and changes the game's code in memory. Malware does the same things, so antivirus
programs sometimes flag such a file, for any game mod built that way. Vendors that have flagged such files in
public reports include McAfee, Trapmine and Arctic Wolf.

On VirusTotal on 2026-12-18, the files of 1.2.0, the latest release, were flagged by no engine: the loader
(version 13), `relight.exe` and the zip, both of the test build 1.2.0-rc.1 and of the release.

On 2026-12-17, the files of 1.1.0 were flagged by no engine: the loader
(version 12) by 0 of 69, and `relight.exe` and the zip of the release by none. The loader of the candidate
1.1.0-rc.1 (version 11) had been flagged by 1 of 69 the day before (Cynet, without a family name).

Before that, on 2026-12-15, the files of 1.0.0's last candidate, 1.0.0-rc.11 (the code and the loader of 1.0.0),
were flagged as follows: `relight.exe` by 0 of 67 engines, and the loader (version 10) by 0 of 69. The loader of an
earlier candidate (version 9) was flagged by 3 of 69: Microsoft, Symantec and Cynet. Their labels came from
machine-learning models, which judge a file by its shape, and none named a known malware family. Loader version
10, with version information and hardening, was not flagged; which change made the difference is not known.
Microsoft Defender did not block the installed loader on the tested PC. A scanner's verdict can change with its
next update, so the advice below stays.

The numbers, the reason, and how to check the loader against its published SHA-256 are in
[security.md](security.md#what-antivirus-scanners-say-about-relight).

If your antivirus program removes or blocks `binkw32.dll`, the game does not start, because it needs a file of
that name. Nothing else is damaged. Any of these brings the game back:

- Restore the file from the quarantine, or allow it there, and run `relight install`. Whether to allow a file is
  your decision: Relight never asks you to switch protection off or to add an exclusion.
- `relight uninstall` puts the game back as it was.
- Steam's "Verify integrity of game files" is expected to put the game's own file back. Other projects' notes say
  so; we have not observed it ourselves.

Then please tell us (label "false-positive"): the product's name, the exact label it gave, and the file's name.
Check first that your download is genuine, by comparing its SHA-256 with `SHA256SUMS.txt` (see the
[README](../README.md#verify-a-download)).

The project's self-test kit is not part of a release. Scanners flag its stand-in game by heuristics (16 of 69
engines), and a player does not need it.

Smart App Control is a Windows 11 protection that blocks programs Windows does not know. Newer Windows 11 updates
let you switch it on or off in Windows Security without resetting Windows. Where it is on, Windows may block
`relight.exe` or Relight's loader (below). Relight works within whatever protection you chose, and offers no way
around it.

### Windows' Fault Tolerant Heap outlives an uninstall

After the game has crashed a few times, Windows may switch on its Fault Tolerant Heap for `swkotor.exe` by itself.
It quietly works around some memory faults, and stays on after Relight is uninstalled and after the crashes stop.
`relight doctor` says when it is on. The save fix's observe run cannot be judged while it is, so
`relight install --save-fix on` is refused.

To clear it, run `Rundll32.exe fthsvc.dll,FthSysprepSpecialize` from an elevated command prompt (a terminal opened
as administrator). Microsoft's caution: this clears Windows' list for every program, so another program it was
protecting may begin to crash again
([Microsoft Learn, "Fault Tolerant Heap"](https://learn.microsoft.com/en-us/previous-versions/windows/win32/win7appqual/fault-tolerant-heap),
written for Windows 7; not yet tried on Windows 11).

No source says that this removes the game's own entry, which is what `doctor` reads. If `doctor` still warns,
open the Registry Editor and remove the word `FaultTolerantHeap` from the value named after `swkotor.exe`'s full
path, keeping the value's other words. The value is under
`HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers` (no administrator needed),
or under the same key in `HKEY_LOCAL_MACHINE` (as administrator). Raymond Chen (The Old New Thing, 2012-01-25)
places the entry there and says to delete it.

### A stale copy in Windows' VirtualStore wins

The game's exe is an old 32-bit program without a manifest. When the game is installed under `Program Files`,
Windows may send its writes to `%LOCALAPPDATA%\VirtualStore\` instead. From then on the game reads its
`swkotor.ini`, its saves or the `relight` folder from there, not from the game folder. Microsoft says
virtualization "supports only 32-bit apps", is off for an app whose manifest names a requested execution level,
and "Read requests are redirected to the virtualized per-user location first"
([Microsoft Learn, "User Account Control architecture"](https://learn.microsoft.com/en-us/windows/security/application-security/application-control/user-account-control/architecture)).

Relight changes the real game folder, so a stale copy there can bring the small 4:3 picture back, or hide saves.
`relight doctor` warns, naming the folder (check "VirtualStore"). Move what you want to keep out of that folder,
delete the rest, and start the game again.

### Steam's "Application load error 5:0000065434"

Starting a copy of the game's folder (its `swkotor.exe` somewhere other than where Steam installed it) ends in this
message from Steam, and the game does not start. The Steam build's copy protection runs the game only from the
folder Steam installed it in. This is expected, and not a fault of Relight: it happens without Relight too, and
nothing is changed by it.

So Relight's `first-test.ps1` never starts its copy. It checks install and restore on the copy's files, and the
first start with Relight is on the Steam install ([testing.md](testing.md#first-run-on-a-real-pc)). Seen on the
first PC test, 2026-12-13.

## Relight's own limits

### Changing the screen size in the game's options

With widescreen on, you can still pick another size in the game's own Options > Graphics > Resolution list. The
game then falls back to a small 4:3 picture or shows the menus wrongly. Relight pins the HUD only for the size it
was set up for. Change the size with Relight instead: `relight install --resolution 1920x1080` (or another of the
seven sizes, or `off`).

### The crash guard can switch Relight off after two quick kills

Relight's loader remembers whether the game survived its first half minute. If two starts in a row end before
that, it assumes Relight caused it and keeps everything out on the next start. Closing the game from Task Manager
or with Steam's Stop button within half a minute counts as well. `relight verify` says when this has happened, and
`relight install` switches Relight back on.

A crash later than half a minute (while saving, for example) is not caught by the guard; `relight verify` reads
Windows' record of such a crash instead. For the HUD pinning alone the guard has a second rule: a game that ends
within five seconds of the HUD's first change has the pinning off at the next start. That rule also works after
the first half minute, counts no strike and switches nothing else off. `relight install` switches the pinning back
on; `relight install --hud original` keeps it off.

The game's own runtime turns a crash into a normal close, sometimes with a message box such as "R6025" or
"abnormal program termination". So the loader cannot see a crash as such. It counts a close less than ten seconds
after it began changing the game as a crash, since nobody quits that early, but only once the game's own code has
started. A Steam relaunch closes before that and is not counted. A close later than ten seconds reads as a normal
close.

**After a crash, run `relight report` before starting the game again.** The next start writes a new log over the
old one, and the old one is the record of what happened. (`relight install` keeps the earlier logs as
`relight.previous.log` and `relight.previous2.log`, and since 1.2.0 the start after a start that died keeps its log
as `relight.died.log`; any other game start writes over it.)

### Windows may refuse the unsigned loader

On a PC with Smart App Control switched on, Windows may refuse to load Relight's `binkw32.dll`, because it is not
code-signed and Windows does not know it yet (KMRP issue 156 shows the same for KMRP's own loader). The game then
does not start, or starts without Relight. `relight verify` says so when Windows recorded it. Relight offers no
way around it; `relight uninstall` puts the game back as it was. Why Relight is unsigned:
[ADR 0015](adr/0015-signing.md).

### Run as administrator: refused

Relight never needs administrator rights. It refuses to install, uninstall, restore or change the size with
`run --resolution` when it runs elevated, that is, started with "Run as administrator" while User Account Control
is on (a full administrator token). With User Account Control switched off, or as the built-in Administrator
account, it is not refused.

On Windows 11 with Administrator protection switched on (Microsoft's 2026 security baselines switch it on), an
elevated program runs under a separate hidden account with its own profile. `%LOCALAPPDATA%\Relight`, where
Relight keeps its record and backups, would then be that account's folder, and a later normal
`relight uninstall` would not find the record. Close the elevated terminal and open a normal one.
`relight doctor` says when it runs elevated (check `not-elevated`). A plain `relight run` changes nothing and is
not refused, but warns that a game it starts directly runs as administrator too. Start the game from Steam or from
a normal terminal instead.

An install made elevated by 1.0.0-rc.5 or an earlier test build, under Administrator protection, cannot be removed
by later versions from either kind of terminal. Its record is in the hidden account's profile, which only an
elevated run reaches, and an elevated run is now refused. Remove it by hand, as in
[Backing out completely](testing.md#backing-out-completely) (the table after "If the tool itself fails"). The steps
in the game folder are the same. The compatibility flag (step e) and Relight's data folder (step f) belong to the
hidden account, so reach them from an elevated terminal: start `regedit` there, and run `echo $env:LOCALAPPDATA`
there to find the folder. Copy out the saves copies you want before deleting it. This has not been tried on a PC.
Only the project's own test PCs can have such an install, since no version before 1.0.0 was published.

### The interface is small at 3840x2160

Seen on the real PC (2026-12-14): at 3840x2160 the menus, the HUD and the text are tiny, and at 1920x1080 they are
small. That is expected. The game draws its interface at its original pixel sizes, whatever the size of the
screen, and Relight does not enlarge it ([below](#interface-scaling-is-removed-110)).

What helps on a 4K screen is to play at 1920x1080: `.\relight install --resolution 1920x1080`. The screen shows
1920x1080 at exactly twice the size, so the interface looks as it does on a 1080p screen. For a sharp picture,
switch on integer scaling in the graphics driver's settings (Intel's or AMD's), if it offers it.

A middle way is 2560x1440. It gives more detail in the scene than 1080p, and an interface one and a half times the
size it has at 3840x2160, but a third smaller than at 1080p. 1440 does not divide 2160 evenly, so the screen blends
neighbouring pixels and the picture is slightly soft.

### Interface scaling is removed (1.1.0)

<a id="interface-scaling-is-retired-for-10"></a>
<a id="interface-scaling-is-experimental-110"></a>

Relight does not enlarge the game's menus and text. It was tried three times
([how-it-works, chapter 10](how-it-works/10-how-the-interface-is-drawn.md#why-relight-has-no-interface-scaling)):

- **Up to 1.0.0-rc.8**, `--ui-scale auto` doubled the text everywhere but enlarged only the 640x480 menus. Seen on
  the real PC (2026-12-14): the 800x600 main menu and small popups, such as the Yes/No question when loading a
  game, lost their button labels, because the game draws no text that does not fit its box. Retired for 1.0
  ([ADR 0018](adr/0018-pin-the-hud-retire-interface-scaling.md)).
- **1.1.0-rc.1** brought it back as an experiment: every panel of the game enlarged by one whole number
  ([ADR 0019](adr/0019-interface-scaling-from-a-census.md)). Seen on the real PC (2026-12-16): it stopped at the
  very first panel, and clicks then landed beside the buttons. Numbers it had changed in the game's code at start
  could not be put back while the game ran. Nothing on disk and no save was harmed.
- **1.1.0 removes it** ([ADR 0020](adr/0020-interface-scaling-removed.md)): `--ui-scale` is an unknown option
  (exit code 2). If you tried 1.1.0-rc.1's scaling, a plain `.\relight install` takes its settings out of
  `relight.cfg`, puts in a loader without it, and puts the HUD pinning back if it is set up.

On a 4K screen, 1920x1080 is still the advice ([above](#the-interface-is-small-at-3840x2160)).

### Two monitors and black screens

KMRP has an unsolved report of a black screen on AMD with two monitors (issue 91). Relight has not been tried with
two monitors. If the game shows black, try with one monitor connected, and send a report (`relight report`).

## Design limits

There are eight things that Relight's design does not do. Each was weighed before 1.0.0 and left as it is: these
are decisions, not work waiting to be done. None of them needs anything from you. Each entry says what it means in
practice.

1. **When the start gate is missed, the crash guards still go in.** Relight normally changes the game's code while
   the game waits at its first step (the start gate). On a start where that moment is missed, widescreen is left
   out. The four crash guards, and the save fix if you switched it on, are still written, into code the game may
   already be running. Relight checks the original bytes first, but a crash at that moment cannot be ruled out. A
   thread of the game may be running the very instruction a guard replaces, and whichever order the bytes of the
   jump are written in (the jump byte or its distance first), such a thread can meet a half-written instruction.
   The loader's log then says `gate missed`, and `relight verify` reports widescreen as "too late".
2. **The graphics fix is loaded before the start gate answers.** The loader checks the fix's fingerprint and loads
   it first. Only afterwards does it learn whether the gate was reached. So the fix is in the game also on a start
   where the gate is missed. `relight install --graphics-fix off` takes the fix out.
3. **The save fix's observe mode cannot prove that a buffer is still in use.** It counts what the game does with
   the memory. A clean count is evidence, not proof. That is why the save fix is experimental and off by default,
   and why `--save-fix on` can damage saves ([saving](#saving)).
4. **A late crash can look like a normal close.** The game's own C runtime turns some crashes into an orderly exit.
   When that happens more than ten seconds after the start, the loader reads it as a clean close, and the crash
   guard counts nothing. `relight verify` reads Windows' crash record, and says so when Windows recorded a crash.
5. **The game's section headers are trusted once the exe has passed its identity check.** Relight changes nothing
   until the game's exe is identified as the Steam build. After that it believes what the exe's own headers say
   about where its code lies. An exe made to pass the check and to lie in its headers is outside what Relight
   defends against. For you this means: use Steam's own exe.
6. **Four things rely on nobody else writing into the game folder.** The fingerprint check pins the graphics fix's
   file, not its path. The loader's log is created through a name that follows links. The loader passes the video
   functions on to `relight_bink.dll` by its name. The crash guard reads the last start's log whole, by design
   (every line of it can matter), so a log made huge on purpose slows that one start. A program that can write
   into your game folder could misuse each of these, but such a program could already replace the loader or the
   game's files.
7. **`hud held` means that the game's process was alive, not that the game answered.** Five seconds after the HUD
   is first changed, the loader writes `hud held` if the process still runs. A game that hangs with a frozen
   picture also counts as "held". If the game freezes with the HUD pinned, use `relight install --hud original`
   and send a report.
8. **The HUD's crash rule ends five seconds after the HUD first appeared.** A crash later than that is not blamed
   on the HUD pinning, and the pinning stays on. `relight verify` then reads Windows' crash record, and with the
   HUD pinned it advises `relight install --hud original`
   ([above](#the-crash-guard-can-switch-relight-off-after-two-quick-kills)).

For reviewers: the same eight points, with the code they belong to, are in the tables of
[security.md](security.md#reviews-before-100-and-what-they-found), and the crash guard's rules are in
[safety.md](safety.md#9-kill-switch-and-crash-guard).
