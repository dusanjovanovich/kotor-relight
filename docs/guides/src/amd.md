# Relight 1.3.0 with an AMD Radeon card: set up, check, troubleshoot, undo

{sub} For Star Wars: Knights of the Old Republic (Steam), made for Windows 11. About 30 minutes. This page works
offline, and your ticks are remembered in this browser.

{md} For Star Wars: Knights of the Old Republic (Steam), made for Windows 11. About 30 minutes. The same guide with
tick boxes and copy buttons is [amd.html](amd.html), also in the release zip (folder `guides`). Other cards:
[Intel graphics](intel.md), [NVIDIA GeForce](nvidia.md). Which guide to use: [README.md](README.md).

## What Relight does, and what has been tested {#does nav="What it does"}

Relight makes the Steam version of Star Wars: Knights of the Old Republic (2003) run properly on a modern PC:

- **A graphics fix:** Synchro's "K1 Modern Driver Compatibility", bundled unchanged and loaded only when its
  fingerprint is the expected one, with Relight's workaround for a bug in Intel's OpenGL driver (section 5).
- **Four crash guards** for known crashes of the game itself (from the KotOR Patch Manager project).
- **Widescreen** at seven sizes: 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 and 3840x2160.
- **The HUD pinned** to the screen's edges at its original size.
- **Its own crash guard:** a start that dies with Relight's changes in is followed by one without them; after two
  in a row Relight stays off until you run `relight install`. If the game ends within five seconds of the HUD
  first appearing, only the HUD pinning is left off at the next start.
- **Exact undo:** `relight uninstall` and `relight restore` put back everything Relight changed.

Relight needs no installer and no administrator rights, and never uses the network. It never changes the game's
exe or your saves; before the first install it copies the saves to its own data folder. It has no interface
scaling, so menus and text look small at high resolutions (section 2).

> [!NOTE]
> **Tested on one real PC**, the maintainer's Intel Arc laptop (driver 32.0.101.8991, Windows 11), up to
> 3840x2160: no crash, the graphics fix, widescreen, the HUD, saving and loading, combat and dialogue.
> Relight 1.3.0 has loader version 14; its test build passed its check on that PC on 2026-12-22. Not yet tried: AMD and NVIDIA
> graphics, older Intel graphics, Windows 10, other mods next to Relight.
> [What ran where](https://github.com/dusanjovanovich/kotor-relight/blob/main/docs/testing.md#what-was-tested-where).

> [!WARN]
> **Untested on AMD graphics.** Nothing is known against it, and every step can be undone, but your report is how
> it gets tested (section 8), even when everything works.

**You need:** Windows 10 or 11 (64-bit); the game from Steam, started once and closed; a normal terminal, not one
opened as administrator.

## 1. Get the files and check them {#files nav="1 Files"}

From [the Releases page](https://github.com/dusanjovanovich/kotor-relight/releases) download
`relight-1.3.0-win-x64.zip` and `SHA256SUMS.txt`.

| # | Do | What you should see |
|---|---|---|
| 1.1 | Put both files in a folder that stays, such as `Documents\relight`: you need `relight.exe` again to repair or undo. Right-click inside the folder, "Open in Terminal" (Windows 10: Shift+right-click, "Open PowerShell window here"), and run: ``Get-FileHash .\relight-1.3.0-win-x64.zip -Algorithm SHA256`` | The number equals the zip's line in `SHA256SUMS.txt` (letter case does not matter). If not, download again; do not run it. |
| 1.2 | Right-click the zip, "Properties", tick "Unblock" if it is there, OK. Then "Extract All". | A folder `relight-1.3.0-win-x64`. |
| 1.3 | Open a terminal in `relight-1.3.0-win-x64` and run: ``.\relight --version`` | A version that starts with `1.3.0`. Relight is not code-signed, so Windows may say "Windows protected your PC": "More info", "Run anyway". With no such button, see section 6. |

> [!NOTE]
> **Antivirus.** `install` puts Relight's loader into the game folder as `binkw32.dll`: an unsigned DLL that stands
> in for the game's video library and changes the game's code in memory, as malware does, so a scanner may flag
> it. On VirusTotal no engine flagged 1.3.0's test build (2026-12-22); verdicts can change.
> [Details](https://github.com/dusanjovanovich/kotor-relight/blob/main/docs/security.md#what-antivirus-scanners-say-about-relight).
> If a scanner removes the file, see section 6.

Every command below is typed in that terminal, as `.\relight ...`. `.\relight --help` lists the commands,
`.\relight install --help` the options of one.

## 2. Install {#install nav="2 Install"}

Close the game and its launcher first.

| # | Do | What you should see |
|---|---|---|
| 2.1 | Look first; this changes nothing: ``.\relight doctor`` | **Everything looks good.** "Graphics card" names your Radeon and says "nothing known against the graphics fix". `[warn]` is advice. `[FAIL]` means Relight would refuse, and says what to do. Game not found: start it once from Steam, or name the folder: `.\relight doctor --game-dir "D:\Games\swkotor"`. |
| 2.2 | Install with a size from the table below: ``.\relight install --resolution 1920x1080`` Read the plan, then answer `y`. | Nothing changes before you answer. It ends with **Relight is installed.** |
| 2.3 | ``.\relight status`` | "Installed.", your widescreen size, and "HUD" "pinned to the screen edges". |

### Which size

| Your screen | Size | How it looks |
|---|---|---|
| 1920x1080, 1920x1200 or 2560x1440 | `1920x1080`, `1920x1200` or `2560x1440` | The screen's own size; the larger, the smaller the interface. |
| 4K (3840x2160) | `1920x1080` | **The advice for 4K.** The interface is as large as on a 1080p screen. For a sharp picture, switch on integer scaling in the driver's settings (AMD Software), if it offers it. |
| 4K (3840x2160) | `2560x1440` | More detail, a smaller interface, a slightly soft picture. |
| 4K (3840x2160) | `3840x2160` | The sharpest picture; menus and text are tiny. |
| Any of the seven | `native` | The size the screen runs at now; refused, with the sizes it offers, if that is not one of the seven. |

To change the size, run `install` again with another `--resolution`. Do not change it in the game's own options.

## 3. Play and verify {#play nav="3 Play and verify"}

| # | Do | What you should see |
|---|---|---|
| 3.1 | Start the game from Steam, or with ``.\relight run`` which waits until you close it and then shows what `verify` shows. | The picture fills the screen. The intro movies and main menu stay small and centred: expected. |
| 3.2 | Load a save or start a new game; if you can, fight, change area, save and load. | Minimap top-left, menu buttons top-right, portraits bottom-left, action bar bottom-right, combat queue bottom centre. No black or flickering surfaces or wrong colours. |
| 3.3 | Quit from the game's menu after five to ten minutes, then: ``.\relight verify`` | **The install is whole.** "Last game start" reads like "Graphics fix loaded; Intel driver workaround in: 67 program(s) handed over terminated; crash guards applied; widescreen 1920x1080 in place; HUD pinned to 1920x1080 (67 element(s) moved, 3 stretched)", with your size and numbers. The "Intel driver workaround" is in on every card: a driver that follows the OpenGL specification never reads the byte it adds. These words come from the Intel test PC; nobody has seen this line on AMD yet, so please report what yours says. "HUD pinned" appears only after you were in the game itself. |
| 3.4 | ``.\relight doctor`` | **Everything looks good.** The state to come back to after any change. |

## 4. Change a setting {#change nav="4 Change a setting"}

Run `install` again with the option; what you do not name stays. It shows the plan and asks first (`--dry-run`
only shows it).

| Command | What it does |
|---|---|
| `.\relight install --hud original` | The game's own HUD layout. `--hud pinned` pins it again. |
| `.\relight install --resolution off` | No widescreen, and forgets the HUD choice. |
| `.\relight install --graphics-fix off` | No graphics fix: some lighting is wrong, but it is the first thing to rule out when the picture is wrong. `--graphics-fix auto` puts it back. |
| `.\relight install --crash-fixes off` | No crash guards. `--crash-fixes on` puts them back. |
| `.\relight install --save-fix observe` | **Experimental.** Only watches what the game does with a buffer when it saves. `--save-fix on` frees that buffer and **can damage saves if it is wrong for this game**; it has run on one PC only. Leave it off unless you want to help test it, and read the user guide first. |
| `.\relight install` | Repair: puts Relight's files back and resets its crash guard, after Steam's "Verify integrity of game files" or a game update. |

## 5. Your card: AMD Radeon {#card nav="5 Your card"}

> [!WARN]
> **Untested.** This section comes from how Relight is built and from other players' reports about this game on
> AMD cards, not from a test with Relight.

- **The graphics fix is on, as on every card** (`--graphics-fix auto`). Synchro wrote it for modern Intel and AMD
  drivers, so an AMD card is what it is meant for.
- **Relight's workaround for Intel's driver is in on AMD too.** A driver that follows the OpenGL specification
  never reads the byte it adds.
- **The crash guards, widescreen and the HUD pinning do not depend on the graphics card.**

### The known AMD problem: Frame Buffer

Some players report crashes or broken graphics on AMD cards that stop with `Frame Buffer=0` in `swkotor.ini`
(PCGamingWiki). That switches off some effects, and Relight's graphics fix is meant to make those effects work on
current drivers. So play with the fix first, and set `Frame Buffer=0` only if the game crashes or the picture is
broken (step 6.2).

**How to set it:** open `swkotor.ini` in the game folder (`.\relight status` shows it) with Notepad. Under
`[Graphics Options]`, change `Frame Buffer=1` to `Frame Buffer=0`, or add the line. In the game's menu it is
Options, Graphics, "Frame Buffer Effects". `.\relight status` shows the value under SETTINGS.

- Relight never writes this line, and keeps yours through `install` and `uninstall`. `restore` puts the whole file
  back as it was before the first install, so a line added later goes with it.
- The graphics fix's own `look=ati` setting only changes how the lighting looks; it is not a fix for AMD.
- Never copy an old `atioglxx.dll` into the game folder: it is an old fix for ATI cards, not for current drivers.
  `.\relight doctor` names one if it is there.
- If `.\relight verify` says a crash was in `atioglxx.dll`, it happened inside AMD's driver: update the driver, or
  go back to the previous one if the crashes began with a driver update.

### A laptop with two graphics chips

`.\relight doctor` names every card. To make Windows run the game on the Radeon: Settings, System, Display,
Graphics, add `swkotor.exe`, choose "High performance".

## 6. If something goes wrong {#trouble nav="6 If it goes wrong"}

> [!STOP]
> **First, always:** run `.\relight report` **before you start the game again**: the next start replaces the log.
> Rename the zip (`problem-1.zip`) and keep it.

Then run `.\relight verify`; it usually names the cause and the command to try. Otherwise go down this ladder,
starting the game after each step. Before each next step, run `.\relight report` again (`problem-2.zip`, ...).

| # | Do | What it tells you |
|---|---|---|
| 6.1 | **The game closed in its first seconds:** start it again. That start runs without Relight's changes, the next one tries again. | Two failed starts in a row: `verify` says "The loader stopped: two starts in a row did not finish; switched off until 'relight install' is run." `.\relight install` tries again. |
| 6.2 | **The picture is wrong (black, flickering, garbled), or the game closes when the 3D picture appears:** set `Frame Buffer=0` (section 5), then ``.\relight install`` to reset the crash guard. | If this helps, the game's frame buffer effects do not agree with your Radeon driver: the known AMD problem. |
| 6.3 | **Still wrong:** ``.\relight install --graphics-fix off`` | If this helps, the graphics fix is involved on your card. Everything else still works. |
| 6.4 | **The HUD is wrong, or the game closes when a save loads:** start again. If the game ended within five seconds of the HUD appearing, the pinning is off by itself (`.\relight install` puts it back). Otherwise: ``.\relight install --hud original`` | The game's own HUD layout. Report it with a photo of the whole screen. |
| 6.5 | **Nothing helps:** ``.\relight uninstall`` | The game is as it was before Relight (section 9). |

### What you see, and what to do

| What you see | What to do |
|---|---|
| `verify`: "the game's own video library is back" | Steam's file check or a game update replaced Relight's file. `.\relight install` repairs it. |
| `verify`: "wide not applied: too late, the game had already started" | Start again; if it repeats, report it. |
| `verify`: "HUD not pinned:" and a reason | If you changed the size in the game's options, set it again with `.\relight install --resolution`. Otherwise report it. |
| Windows blocks `relight.exe` or `binkw32.dll`, with no "Run anyway" | Smart App Control. Relight offers no way around it; `.\relight uninstall` puts the game back. |
| An antivirus removes or blocks `binkw32.dll` | The game does not start without it. Note the product and the exact label. To keep Relight, restore or allow the file (your decision), then `.\relight install`; to go back, `.\relight uninstall`. Report it to us and, as a false positive, to the vendor. Relight never asks you to switch protection off or add an exclusion. |
| A crash later in a long session | The game itself crashes now and then; Relight's crash guard sees only early crashes. `.\relight verify` names the file Windows' crash record points at. `atioglxx.dll` is the graphics driver: update it, try `--graphics-fix off`, report it. |
| `doctor`: `[FAIL]` for the game exe or other mods | Relight refuses a game it cannot identify, or one with a mod that changes the same parts. The line says what to do. |
| Movies, or the first start after an install, stay black with sound | Seen once on the test PC. What to do: [known issues](https://github.com/dusanjovanovich/kotor-relight/blob/main/docs/known-issues.md#movies-are-black-with-widescreen). |
| The game does not start at all | `.\relight uninstall`. If even that fails, by hand in the game folder: delete `binkw32.dll`, rename `relight_bink.dll` (the game's own file) to `binkw32.dll`, and delete the `relight` folder. With no `relight_bink.dll` there: in Steam, the game, Properties, Installed Files, "Verify integrity of game files". |

## 7. Reading the log {#log nav="7 The log"}

`verify` reads the log for you. To read it yourself: `relight\relight.log` in the game folder, one per start.
Relight 1.3.0 has loader version 14.

| Line | Meaning |
|---|---|
| `relight-loader 14 strikes=0 ui=on` | No failed start counted; HUD pinning allowed. |
| `died log kept` | The last start died, so this one applies nothing; its log is in `relight\relight.died.log`. |
| `applying t=N` | Relight starts changing things; a start that dies after this counts as failed. |
| `k1dc loaded`, `k1dc nul guard in` | The graphics fix and the Intel workaround are in. |
| `memfix applied 4/4`, `wide applied WxH`, `hud hooks in` | The crash guards, widescreen and the HUD pinning are in. |
| `hud pinned ... moved=N`, `hud held` | A HUD loaded and was moved; five seconds later the game still ran. |
| `healthy` | The game still ran after half a minute: a good start. |
| `stopped: ...`, `... not applied: ...`, `hud not pinned: ...` | Something did not go in, and why. |

The graphics fix writes its own log, `logs\K1DriverCompat.log`.

## 8. Report a bug {#report nav="8 Report a bug"}

A clear report usually gets an answer, and on AMD graphics it is how Relight gets tested.

| # | Do | What to include |
|---|---|---|
| 8.1 | Before the next start: ``.\relight report`` | A zip on your Desktop or in the current folder (it prints where) with the logs and a description of the game's files and graphics; your user name and PC name are replaced. Nothing is sent anywhere. |
| 8.2 | Look inside the zip before you attach it: you decide what leaves your PC. | Never add game files or the game's exe. |
| 8.3 | [Open an issue](https://github.com/dusanjovanovich/kotor-relight/issues/new/choose), "Something does not work", and drag the zip in. | `.\relight --version`; your card and driver version (Device Manager, Display adapters, Properties, Driver); Windows version (`winver`); size and display scaling; what you did and saw; a photo of the screen for a visual problem; which step of section 6 helped. |
| 8.4 | **Everything works?** Say so in [Discussions](https://github.com/dusanjovanovich/kotor-relight/discussions), with your card and driver. | That is a test result too. |

Something that could harm other players' PCs goes to "Report a vulnerability" on the project's Security tab, not a
public issue.

### Optional: a full Windows crash dump

Only for a crash the report cannot explain. It needs administrator rights to switch on.

> [!STOP]
> **A dump is hundreds of MB of the game's memory and may hold your Windows user name. Never attach it to a public
> issue.** Say you have one, and send it only when a maintainer asks, privately.

**1.** In your normal terminal, make the folder:

```
New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\RelightDumps"
```

**2.** In a terminal opened as administrator (right-click Start, "Terminal (Admin)"), run these, then close it:
Relight itself must not run as administrator. They ask for full dumps, the newest three kept.

```
New-Item -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe' -Force
New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe' -Name DumpFolder -PropertyType ExpandString -Value '%LOCALAPPDATA%\RelightDumps' -Force
New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe' -Name DumpType -PropertyType DWord -Value 2 -Force
New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe' -Name DumpCount -PropertyType DWord -Value 3 -Force
```

**3.** Make the crash happen, run `.\relight report`, and find `swkotor.exe.<number>.dmp` in
`%LOCALAPPDATA%\RelightDumps` (paste it into File Explorer's address bar).

**4.** Switch it off, as administrator:

```
Remove-Item -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe'
```

`relight uninstall` does not delete the dumps; delete them yourself.

## 9. Undo {#undo nav="9 Undo"}

| Command | What it does |
|---|---|
| `.\relight uninstall` | Removes Relight and puts back the files it changed. Settings you changed yourself stay. |
| `.\relight restore` | The same, and puts `swkotor.ini` back exactly as it was before the first install. |
| `.\relight restore --purge --delete-saves-backup` | The same, and removes Relight's record, logs and copy of your saves. |

Each shows its plan and asks first. Your saves in the game folder are never touched. Afterwards `.\relight status` says "Not
installed." Keep the folder with `relight.exe` as long as Relight is installed: it repairs and removes it.

{foot} Relight 1.3.0 ·
[https://github.com/dusanjovanovich/kotor-relight](https://github.com/dusanjovanovich/kotor-relight) · Also in the
release zip (folder `guides`) and the repository (`docs/guides`).

{md} ---

{md} Relight 1.3.0. Project: https://github.com/dusanjovanovich/kotor-relight
