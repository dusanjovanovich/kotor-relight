# Relight 1.2.0 with an AMD Radeon card: set up, check, troubleshoot, undo

{sub} For Star Wars: Knights of the Old Republic (Steam), made for Windows 11; so far it has run on one PC (Intel Arc,
Windows 11). About 30 minutes. This page
works offline and loads nothing from the internet. Tick boxes are remembered in this browser.

{md} For Star Wars: Knights of the Old Republic (Steam), made for Windows 11; so far it has run on one PC (Intel Arc,
Windows 11). About 30 minutes. The same guide as a
page with tick boxes and copy buttons is [amd.html](amd.html); it is also in the release zip, in the folder
`guides`, and works offline. The other cards: [Intel graphics](intel.md), [NVIDIA GeForce](nvidia.md). Which
guide to use: [README.md](README.md).

## What Relight does, and what has been tested {#does nav="What it does"}

Relight is a small Windows tool for the Steam version of Star Wars: Knights of the Old Republic (the first
game, 2003). It makes the game run properly on a modern PC. This guide goes from the download to a checked
install, and says what to do if something goes wrong.

- **A graphics fix.** Synchro's "K1 Modern Driver Compatibility", bundled unchanged. Relight loads that file
  only when its fingerprint is the expected one. With it comes Relight's own workaround for a bug in Intel's
  driver: the fix handed the driver its shader text without a terminating zero, and without the workaround
  that crashed the game on Intel Arc.
- **Four crash guards** for known crashes of the game itself (from the KotOR Patch Manager project).
- **Widescreen** at seven sizes: 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 and
  3840x2160.
- **The HUD pinned** to the screen's edges at its original size: minimap top-left, menu buttons top-right,
  portraits bottom-left, action bar bottom-right, combat queue bottom centre.
- **Its own crash guard.** If a start dies with Relight's changes in, the next start runs without them. After
  two such starts in a row Relight stays off until you run `relight install`. If the game ends within five
  seconds of the HUD first appearing, only the HUD pinning is left off at the next start.
- **Exact undo.** `relight uninstall` and `relight restore` put back everything Relight changed.

There is no installer. Relight needs no administrator rights and never uses the network. It does not change
the game's exe, and it never touches your saves (it only copies them to its own data folder before the first
install).

One limit to know before you start: menus and text keep their size in pixels, so they look small at high
resolutions. Relight has no interface scaling. Section 2 says which size to choose.

> [!WARN]
> **Untested on AMD graphics.** We have not yet seen Relight run with an AMD Radeon card. Nothing is known
> against it, and every step can be undone, but your report is how it gets tested (section 8), even when
> everything works.

> [!NOTE]
> **Tested by us on one real PC:** a laptop with Intel Arc graphics (Intel driver 32.0.101.8991), Windows 11,
> the Steam game, December 2026, at 1920x1080, 1920x1200, 2560x1440 and 3840x2160. Seen there: no crash; the
> graphics fix with Relight's workaround for Intel's driver; widescreen; the HUD pinned in three columns (the
> combat queue stays at the bottom centre, target arrows reach the screen's edges); saving and loading, also an
> old Steam Cloud save; combat; dialogue. `verify` and `doctor` were green, and our five self-tests (a developer
> tool, not part of a release) passed on that PC.

These tests used the test builds 1.0.0-rc.8 to 1.0.0-rc.11. The last one is the code of 1.0.0 (loader version
10). We checked it on that PC on 2026-12-15, at 2560x1440 and 1920x1200: a fight, saving and loading, with
`verify` and `doctor` green.

Relight 1.2.0 has loader version 13. We checked it on that PC on 2026-12-18 with the test build 1.2.0-rc.1: an
update over 1.1.0, a fresh install, widescreen and the HUD, saving, the save fix observing, the crash guard, the
legacy console, uninstall keeping the logs. Every part passed. With 1.1.0-rc.2 (2026-12-17), the first start after
an install stayed black once ([known issues](https://github.com/dusanjovanovich/kotor-relight/blob/main/docs/known-issues.md#movies-are-black-with-widescreen)).

> [!NOTE]
> **Not yet tried by us:** AMD and NVIDIA graphics; older Intel graphics (not Arc); Windows 10; other mods next
> to Relight. A test build of 1.1.0 also ran on the Intel Arc PC on 2026-12-16: all seven sizes, the
> experimental save fix in the real game, and a start of `swkotor.exe` without Steam.

**You need:** Windows 10 or 11 (64-bit); the game installed from Steam, started once and then closed; a normal
terminal, not one opened as administrator. Relight supports the Steam version only.

## 1. Get the files and check them {#files nav="1 Files"}

The files are on the project's Releases page:
[https://github.com/dusanjovanovich/kotor-relight/releases](https://github.com/dusanjovanovich/kotor-relight/releases).
Download `relight-1.2.0-win-x64.zip` (the tool: `relight.exe`, the licences and these guides in `guides/`) and
`SHA256SUMS.txt`.

| # | Do | What you should see |
|---|---|---|
| 1.1 | Put the two files in a folder that stays, for example `Documents\relight` (not Downloads: you need `relight.exe` again later, to repair or to undo). In File Explorer, right-click an empty place in that folder and choose "Open in Terminal" (Windows 10: hold Shift, right-click, "Open PowerShell window here"). Run: ``Get-FileHash .\relight-1.2.0-win-x64.zip -Algorithm SHA256`` | The long number equals the line for that file in `SHA256SUMS.txt` (open it with Notepad; capital or small letters do not matter). If it differs: download again, and do not run it. |
| 1.2 | Right-click the zip, "Properties", tick "Unblock" if it is there, OK. Then right-click the zip and choose "Extract All". | A new folder: `relight-1.2.0-win-x64`. |
| 1.3 | Open the folder `relight-1.2.0-win-x64`, open a terminal in it as in 1.1, and run: ``.\relight --version`` | A version that starts with `1.2.0`. Relight is not code-signed, so Windows may show "Windows protected your PC" the first time: "More info", then "Run anyway" (you checked the download in 1.1). If Windows blocks it with no such button, see section 6 (Smart App Control). |

> [!NOTE]
> **Antivirus scanners.** The loader is the file `binkw32.dll` that `install` puts into the game folder. It is a
> small unsigned DLL that stands in for the game's video library, loads the graphics fix and changes the game's
> code in memory. Malware does the same things, so a scanner that judges a file by its shape may flag it.
> On VirusTotal, on 2026-12-18, no engine flagged the files of 1.2.0: the loader (version 13), `relight.exe` and
> the zip (exact engine counts were not recorded). On 2026-12-17 no engine flagged the files of 1.1.0: the loader
> (version 12) 0 of 69, and the
> `relight.exe` and the zip by none. Earlier, the loader of the test build 1.1.0-rc.1 was flagged by 1 of 69
> (2026-12-16). On 2026-12-15 no engine flagged the files of the last test build of 1.0.0, 1.0.0-rc.11 (the code of
> 1.0.0, with the same loader): `relight.exe` 0 of 67, the loader 0 of 69. Three engines' machine-learning models
> flagged the loader of an earlier test build (version 9). Loader version 10 added version information and
> hardening and was not flagged; which change made the difference is not known. Each release's numbers are in its
> notes on GitHub. A verdict can change with a scanner's next update.
> If a scanner removes or blocks the file, the game does not start. Section 6 says how to bring it back, and what
> to tell us (the product and the exact label). Our self-test kit for developers is not part of a release;
> scanners flag its stand-in game by heuristics. The numbers, the reason and how to check the file yourself:
> [docs/security.md](https://github.com/dusanjovanovich/kotor-relight/blob/main/docs/security.md#what-antivirus-scanners-say-about-relight).

> [!NOTE]
> Every command in this guide is typed in that terminal, in the folder with `relight.exe`, in the form
> `.\relight ...`. `.\relight --help` lists the commands, and `.\relight install --help` lists the options of
> one command.

## 2. Install {#install nav="2 Install"}

Close the game and its launcher window first. Use a normal terminal: Relight refuses to change the game from a
terminal opened as administrator.

| # | Do | What you should see |
|---|---|---|
| 2.1 | Look first. This changes nothing: ``.\relight doctor`` | A list of health checks, then **Everything looks good.** **Graphics card** names your Radeon and says "nothing known against the graphics fix". A line marked `[warn]` is advice: read it. A line marked `[FAIL]` means Relight would refuse to change the game; the line says what to do. If the game is not found: start it once from Steam, close it, try again, or name the folder: `.\relight doctor --game-dir "D:\Games\swkotor"`. |
| 2.2 | Install with a size from the table below, for example: ``.\relight install --resolution 1920x1080`` Read the plan it shows, then answer `y`. | The plan says: graphics fix on, crash fixes on, widescreen at your size, HUD pinned to the screen edges. It ends with **Relight is installed.** Nothing is changed before you answer. |
| 2.3 | Run: ``.\relight status`` | The game and its folder; under RELIGHT: "Installed.", "Widescreen" with your size, and "HUD" with "pinned to the screen edges". |

### Which size

The game draws its menus and text at a fixed size in pixels. The higher the resolution, the smaller they look.
Relight does not enlarge them.

| Your screen | Size | How it looks |
|---|---|---|
| 1920x1080 or 1920x1200 | `1920x1080` or `1920x1200` | The screen's own size. The interface is small but readable. |
| 2560x1440 | `2560x1440` | The screen's own size. The interface is smaller. |
| 4K (3840x2160) | `1920x1080` | **The advice for 4K.** Exactly two screen pixels for each game pixel, so the interface is as large as on a 1080p screen. For a sharp picture, switch on integer scaling in the driver's settings (AMD Software), if it offers it. |
| 4K (3840x2160) | `2560x1440` | A middle way: more detail in the scene, a smaller interface, and a slightly soft picture (1440 does not divide 2160 evenly). |
| 4K (3840x2160) | `3840x2160` | The sharpest picture. Menus, HUD and text are tiny. |
| Any of the seven sizes | `native` | Takes the size the main screen runs at now. It is refused if that size is not one of the seven (2880x1800 on a laptop, for example); the refusal names the sizes your screen does offer. |

All seven sizes ran on our Intel Arc PC, on a 16:10 and a 16:9 screen, with a 1.1.0 test build (2026-12-16). To
change the size, run `install` again with another `--resolution`. While widescreen is on, don't change the size in
the game's own options: its list does not show these sizes.

## 3. Play and verify {#play nav="3 Play and verify"}

| # | Do | What you should see |
|---|---|---|
| 3.1 | Start the game from Steam as always. Or run ``.\relight run`` which starts the game, waits until you close it, and then shows what `verify` shows. | The picture fills the screen at your size. The intro movies and the main menu stay small and centred: that is expected. |
| 3.2 | Load a save or start a new game. Look at the HUD and the lighting. | Minimap top-left, menu buttons top-right, portraits bottom-left, action bar bottom-right. No black or flickering surfaces, no missing characters, no wrong colours. |
| 3.3 | If you can: start a fight, go through a door into another area, save, and load that save. | The combat queue at the bottom centre. Everything works as usual and the HUD stays in place. |
| 3.4 | Quit from the game's menu after five to ten minutes. Then run: ``.\relight verify`` | **The install is whole.** The line "Last game start" says: "Graphics fix loaded; Intel driver workaround in: 67 program(s) handed over terminated; crash guards applied; widescreen 1920x1080 in place; HUD pinned to 1920x1080 (9 element(s) moved)", with your size and your numbers, and then what the fix itself reports. The "Intel driver workaround" is in on every card: a driver that follows the OpenGL specification never reads the byte it adds. These words come from our Intel PC; on AMD nobody has seen this line yet, so please report what yours says. |
| 3.5 | Run: ``.\relight doctor`` | **Everything looks good.** This is the state to come back to after any change. |

> [!NOTE]
> "HUD pinned" appears only after a HUD has loaded, so only after you were in the game itself, not just in the
> main menu. A line marked `[warn]` in `verify` is something to look at. The text under it says what it means and
> which command to try.

## 4. Change a setting {#change nav="4 Change a setting"}

To change a setting, run `install` again with the option. What you don't name stays as it is. Each time,
Relight shows the plan and asks first; `--dry-run` shows the plan and stops.

| Command | What it does |
|---|---|
| `.\relight install --hud original` | The game's own HUD layout (in the top-left corner). `--hud pinned` pins it again. |
| `.\relight install --resolution off` | No widescreen: back to the size the game had. Also forgets the HUD choice. |
| `.\relight install --resolution native` | The size the main screen runs at now, if it is one of the seven. |
| `.\relight install --graphics-fix off` | Without the graphics fix. Some lighting effects are then wrong on current drivers, but it is the first thing to rule out when the picture is wrong. `--graphics-fix auto` switches it on again. |
| `.\relight install --crash-fixes off` | Without the four crash guards. `--crash-fixes on` switches them on again. |
| `.\relight install --save-fix observe` | **Experimental.** Only watches what the game does with a buffer when it saves, and counts. It changes nothing in the game. The next step, `--save-fix on`, frees that buffer and **can damage saves if it is wrong for this game**. So far it has run in the real game on one PC only (switched on with the 1.1.0 test build 1.1.0-rc.1; watching with the test builds of 1.1.0 and 1.2.0). Leave the save fix off unless you want to help test it, and read the user guide first. |
| `.\relight install` | Repair: puts Relight's files back as they should be, and resets Relight's crash guard. Use it after Steam's "Verify integrity of game files" or after a game update. |

## 5. Your card: AMD Radeon {#card nav="5 Your card"}

> [!WARN]
> **Untested by us.** Everything in this section comes from how Relight is built and from other
> players' reports about this game on AMD cards, not from a test with Relight.

- **The graphics fix is on, as on every card** (`--graphics-fix auto`). Synchro wrote it for modern Intel and
  AMD drivers, so an AMD card is what it is meant for.
- **Relight's workaround for Intel's driver is in on AMD too.** A driver that follows the OpenGL specification
  never reads the byte it adds.
- **The crash guards, widescreen and the HUD pinning do not depend on the graphics card.**

### The known AMD problem: Frame Buffer

Relight's list of known issues says this about AMD cards:

> On AMD cards some players report crashes or broken graphics that stop with `Frame Buffer=0` in
> `swkotor.ini`, under `[Graphics Options]` (the in-game option "Frame Buffer Effects"; PCGamingWiki). It
> switches off some effects. Relight's graphics fix is meant to make those effects work on current drivers, so
> try it with the fix first; the switch is the game's own and Relight leaves it as you set it.

So: play with the fix first. Only if the game crashes or the picture is broken, set `Frame Buffer=0`. Section
6 has the order of the steps.

**How to set it.** `.\relight status` shows the game's folder. Open `swkotor.ini` in that folder with Notepad,
find the section `[Graphics Options]`, and change the line `Frame Buffer=1` to `Frame Buffer=0` (add the line
if it is not there). Save, and start the game. If you can reach the game's menu, Options, Graphics, "Frame
Buffer Effects" is the same switch. `.\relight status` shows the value under SETTINGS.

- Relight never writes this line. It keeps a line you added through `install` and `uninstall`. `restore` puts
  the whole settings file back as it was before the first install, so a line added later goes with it.
- The graphics fix has its own `look=ati` setting. It only changes how the lighting looks. It is not a fix for
  AMD.
- Never copy an old `atioglxx.dll` into the game folder. It is an old fix for ATI cards, not meant for current
  drivers. `.\relight doctor` names one if it is there.
- If Windows' record of a crash names `atioglxx.dll`, the crash happened inside AMD's driver.
  `.\relight verify` shows the file Windows named. Update the graphics driver, or go back to the previous one
  if it began with a driver update.
- On a 4K screen at 1920x1080: integer scaling in the driver's settings gives a sharp picture, if it offers
  it. Relight does not change driver settings.

### A laptop with two graphics chips

`.\relight doctor` names every card the PC has. Follow the guide of the card the game runs on. To make Windows
use the Radeon: Settings, System, Display, Graphics, add `swkotor.exe`, choose "High performance".

## 6. If something goes wrong {#trouble nav="6 If it goes wrong"}

> [!STOP]
> **First, always:** run `.\relight report` right after the problem and **before you start the game again**.
> The next start replaces the log. Rename the zip it makes (for example `problem-1.zip`) and keep it.

Then run `.\relight verify`. It usually names the cause and the command to try. If it does not, go down this
ladder. Start the game after each step, stop at the first step that helps, and note which one it was.

| # | Do | What it tells you |
|---|---|---|
| 6.1 | **Start the game again.** If it closed during its first seconds, Relight has noticed: this start runs without Relight's changes, and the start after it tries again. | A later start that works: a one-off. Two failed starts in a row: Relight switches itself off until you run `.\relight install`; go on with the next step. |
| 6.2 | **The picture is wrong (black, flickering, garbled), or the game closes when the 3D picture appears:** set `Frame Buffer=0` in `swkotor.ini` under `[Graphics Options]` (section 5 says how). Then ``.\relight install`` to reset the crash guard, and start the game. | If this helps, the game's frame buffer effects do not agree with your Radeon driver. That is the known AMD problem. |
| 6.3 | **Still wrong:** ``.\relight install --graphics-fix off`` Start the game. | If this helps, the bundled graphics fix is involved on your card. The crash guards, widescreen and the HUD pinning still work. |
| 6.4 | **The HUD is in the wrong place, or the game closes when a save loads:** ``.\relight install --hud original`` | The game's own HUD layout (top-left corner) is back. Everything else stays. |
| 6.5 | **Nothing helps:** ``.\relight uninstall`` | The game is as it was before Relight (section 9). |

> [!NOTE]
> After each step that did not help: `.\relight report` again, before the next start, and rename that zip too
> (`problem-2.zip`, ...). The reports of each step are what makes a bug findable.

### What you see, and what to do

| What you see | What it means, what to do |
|---|---|
| The game closes during its first seconds | Start it again. After one failed start Relight applies nothing for one start, then tries again. After two in a row `verify` says "Relight is switched off by its crash guard: two starts in a row did not finish." Run `.\relight install` to try again. |
| The game closes when a save loads, or the HUD looks broken | Start again. If the game ended within five seconds of the HUD appearing, the HUD pinning is now off by itself; `status` and `verify` say so, and `.\relight install` switches it back on. Otherwise `.\relight install --hud original`. Report it with a photo of the whole screen. |
| Wrong lighting, a black or garbled picture | Set `Frame Buffer=0` first (section 5), then `.\relight install --graphics-fix off`. |
| `verify` says "the game's own video library is back" | Steam's file check or a game update put the game's file back, so Relight does not load. `.\relight install` repairs it. |
| `verify` says "wide not applied: too late, the game had already started" | Relight could not act before the game read its settings at that start. Start again. If it repeats, report it. |
| `verify` says "HUD not pinned:" and a reason | Relight left the HUD alone and says why. If you changed the size in the game's options, set it again with `.\relight install --resolution`. Otherwise report it. |
| Menus and text are tiny | Expected at high resolutions. On a 4K screen use `.\relight install --resolution 1920x1080` (section 2). |
| "Windows protected your PC" | SmartScreen, because Relight is not code-signed. Check the download (section 1), then "More info" and "Run anyway". |
| Windows blocks `relight.exe` or the game's `binkw32.dll`, and there is no "Run anyway" | Smart App Control is on. It may block the loader outright, and Relight offers no way around it. `.\relight uninstall` puts the game back. |
| An antivirus calls `binkw32.dll` a trojan, or removes, quarantines or blocks it | Possible: a scanner judges the file by its shape (section 1). Without the file the game does not start. Note the product and the exact label it gave. To keep Relight: restore or allow the file in the antivirus program (your decision), then run `.\relight install`. To go back: `.\relight uninstall`, or Steam's "Verify integrity of game files". Report it to us (section 8), and as a false positive to the vendor. Relight never asks you to switch protection off or to add an exclusion. |
| A crash later in a long session | The game itself also crashes now and then on modern PCs, and Relight's crash guard only sees early crashes. `.\relight verify` reads Windows' crash record and names the file the crash was in. If it names `atioglxx.dll`, the crash was inside the graphics driver: update the driver, try `--graphics-fix off`, and report it. |
| `doctor` shows `[FAIL]` for the game exe or for other mods | Relight refuses to change a game it cannot identify, or one with a mod that changes the same parts. The line says what to do first. |
| The game does not start at all | `.\relight uninstall`. If even that is not possible: Steam, the game, Properties, Installed Files, "Verify integrity of game files"; then delete `relight_bink.dll` and the `relight` folder from the game folder. |

## 7. Reading the log {#log nav="7 The log"}

The loader writes one log for each start of the game: `relight\relight.log` in the game folder
(`.\relight status` shows the folder). The next start replaces it. `verify` reads it for you; this table is for
reading it yourself. Relight 1.2.0 has loader version 13.

| Line | Meaning |
|---|---|
| `relight-loader 13 strikes=0 ui=on` | Loader version 13. No failed start is counted. The HUD pinning is allowed (`ui=off`: the crash guard keeps it off). |
| `died log kept: N bytes` | The last start died, so this start applies nothing; that start's log was first copied to `relight\relight.died.log`. |
| `applying t=N` | From here Relight changes things. A start that dies after this line counts as a failed start. N is milliseconds since the game loaded Relight's loader, at its start. |
| `k1dc loaded`, `k1dc t=N` | The graphics fix is loaded, N milliseconds in. |
| `k1dc nul guard in` | The workaround for Intel's driver is in. |
| `gate reached`, `gate t=N` ... `gate released held=N ms` | The game was held for a moment at its first step while Relight made its changes (`gate missed`: the game did not reach that step in time, and Relight went on without holding it). |
| `memfix applied 4/4` | The four crash guards are in. |
| `wide applied WxH` | The game accepts that widescreen size. |
| `hud hooks in`, `hud applied` | The HUD pinning is ready. Nothing of the HUD is changed until a HUD loads. |
| `applying hud t=N` | A HUD loaded and was changed for the first time in this start. |
| `hud control ...`, `hud stretch ...` | One line for each HUD part that was moved or made wider: from where to where. |
| `hud pinned ... moved=N kept=M stretched=K` | One line for each HUD load: N parts moved, M left in place, K made wider. |
| `hud held` | Five seconds after the HUD was first changed the game was still running: the pinning is fine. |
| `k1dc nul guard ... terminated=N passed=0 ... declined=0` | The workaround at work: N shader programs were handed to the driver with a terminating zero. `passed` should be 0, and so should `declined` (lookups the workaround did not wrap). |
| `alive t=N` | Every five seconds until `healthy`: the game's process was still running (not that its window answered). |
| `healthy` | Half a minute after the start the game was still running: the start counts as good. |
| `exit t=N` | The game closed in an orderly way. |
| `stopped: ...` | Relight applied nothing at this start, and says why (for example the crash guard after two failed starts). |
| `... not applied: ...` | One part did not go in (`memfix`, `wide`), and why. The other parts are not affected. |
| `hud skipped: ...` | The crash guard keeps the HUD pinning off until `relight install`. |
| `hud not pinned: ...` | Relight left the HUD as the game laid it out, and why. |

You will also see `savefix off` and `done` (the end of the start-up part). Relight 1.0.0 also wrote `ui off`
there, about interface scaling, which Relight does not have. The graphics fix writes its own log, `logs\K1DriverCompat.log` in
the game folder.

## 8. Report a bug {#report nav="8 Report a bug"}

Relight is a free tool made in spare time. A clear report usually gets an answer, and on AMD graphics it is
also how Relight gets tested.

| # | Do | What to include |
|---|---|---|
| 8.1 | Right after the problem, before the next start of the game: ``.\relight report`` | One zip, `relight-report-...zip`, on your Desktop (or in the current folder if there is no Desktop); it prints where. The zip holds the logs and a description of the game's files and the PC's graphics. Your Windows user name and the PC's name are replaced in it. The tool sends nothing anywhere. |
| 8.2 | Open the zip and look inside before you attach it: you decide what leaves your PC. | Logs, settings and what `status`, `doctor` and `verify` print, as text. Never add game files or the game's exe. |
| 8.3 | Open an issue, "Something does not work": [https://github.com/dusanjovanovich/kotor-relight/issues/new/choose](https://github.com/dusanjovanovich/kotor-relight/issues/new/choose). Drag the zip into it. | Say: what `.\relight --version` prints; your graphics card and its driver version; your Windows version (Win+R, `winver`); the size you used and Windows' display scaling; what you did, step by step; what you expected and what you saw. Add a photo or screenshot of the whole screen if the problem is visual, and say which step of section 6 helped. |
| 8.4 | **Everything works?** Say so in Discussions: [https://github.com/dusanjovanovich/kotor-relight/discussions](https://github.com/dusanjovanovich/kotor-relight/discussions), with your graphics card and driver version. | That is a test result too. |

> [!NOTE]
> The driver version is in Device Manager: Display adapters, your card, Properties, Driver. Something that
> could harm other players' PCs does not belong in a public issue: use "Report a vulnerability" on the
> project's Security tab.

### Optional: a full Windows crash dump

This is only for a crash that nobody can explain from the report. Windows can keep a full copy of the game's
memory at the moment of a crash. It is off by default and needs administrator rights to switch on.

> [!STOP]
> **A dump is large (hundreds of MB), holds the game's memory, and may hold your Windows user name. Never
> attach it to a public issue.** Keep it, say in the issue that you have one, and send it only when a
> maintainer asks, privately.

**1.** In your normal terminal, make the folder for the dumps:

```
New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\RelightDumps"
```

**2.** Open a second terminal as administrator (right-click Start, "Terminal (Admin)") and run these four
commands. Use this terminal only for them, then close it: Relight itself must not run as administrator.

```
New-Item -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe' -Force
New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe' -Name DumpFolder -PropertyType ExpandString -Value '%LOCALAPPDATA%\RelightDumps' -Force
New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe' -Name DumpType -PropertyType DWord -Value 2 -Force
New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe' -Name DumpCount -PropertyType DWord -Value 3 -Force
```

`DumpType` 2 means a full dump; `DumpCount` 3 keeps the newest three.

**3.** Make the crash happen again. Then run `.\relight report` as always, and look in the folder (paste
`%LOCALAPPDATA%\RelightDumps` into File Explorer's address bar) for a file named `swkotor.exe.<number>.dmp`.

**4.** Switch it off again, in a terminal opened as administrator:

```
Remove-Item -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe'
```

Delete the dumps you no longer need; they are not removed by `relight uninstall`.

## 9. Undo {#undo nav="9 Undo"}

| Command | What it does |
|---|---|
| `.\relight uninstall` | Removes Relight from the game and puts back the files it changed. Settings you changed yourself since install are left as they are. |
| `.\relight restore` | The same, and also puts the game's settings file (`swkotor.ini`) back exactly as it was before the first install. |
| `.\relight restore --purge --delete-saves-backup` | The same, and also removes Relight's own record and logs and the copy of your saves it made. Nothing of Relight is left for this game. |

Each shows its plan and asks first. Your saves in the game folder are never touched. Afterwards
`.\relight status` says "Not installed." and the game is as it was before.

If it works well: keep it installed, and keep the folder with `relight.exe`. It is what repairs Relight
(`.\relight install`, for example after Steam checked the game's files) and what removes it.

{foot} Relight 1.2.0 ·
[https://github.com/dusanjovanovich/kotor-relight](https://github.com/dusanjovanovich/kotor-relight) · This
guide is part of the release zip (folder `guides`) and of the repository (`docs/guides`).

{md} ---

{md} Relight 1.2.0. Project: https://github.com/dusanjovanovich/kotor-relight
