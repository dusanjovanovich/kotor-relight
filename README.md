# Relight: KOTOR 1 fix for Windows 10 and 11

**Star Wars: Knights of the Old Republic (KOTOR 1) for Windows 10 and 11: widescreen, crash fixes,
the Intel/AMD graphics fix, fully reversible.**

[![Licence: GPL-3.0-only](https://img.shields.io/badge/licence-GPL--3.0--only-blue)](LICENSE)
<!-- Switched on when the repository is public (a private repository's badges do not show). No ci badge: CI runs on
pull requests, not on main, so it would show an old run.
[![Release](https://img.shields.io/github/v/release/dusanjovanovich/kotor-relight?include_prereleases)](https://github.com/dusanjovanovich/kotor-relight/releases)
-->

Relight is a small, portable command-line tool that makes the Steam version of *Star Wars: Knights
of the Old Republic* (2003) run properly on a modern Windows PC. It installs Synchro's graphics fix
for current Intel and AMD drivers, four crash guards and, if you ask for them, widescreen (with the
HUD pinned to the screen's edges) and an experimental save fix. It shows a plan and asks before it
changes anything, records every change, never edits the game's exe on disk, needs no administrator
rights and no internet, and one command puts everything back.

![The relight start screen](docs/screens/home.png)

> **Status: 1.0.0.** Tried on one real PC (a laptop with Intel Arc graphics, Windows 11; candidates rc.8 to
> rc.11, December 2026). Not yet tried on AMD or NVIDIA graphics. On that PC no start crashed, the graphics fix
> ran with its lighting, widescreen worked at four sizes, the HUD was pinned to the screen's edges, and combat,
> dialogue, saving and loading worked. What exactly was tried is under [What is tested](#what-is-tested); what
> 1.0.0 does not do is in the [known limits](docs/known-issues.md#known-limits-of-100). On any other PC, run
> `relight doctor` first, and undo everything if something looks wrong: `relight uninstall`.
>
> The code of 1.0.0 is that of the last candidate, rc.11 (loader version 10). It was checked on that PC on
> 2026-12-15, at 2560x1440 and 1920x1200: a fight, saving and loading, with `verify` and `doctor` green.

**Contents:** [What it fixes](#what-it-fixes) · [What is tested](#what-is-tested) ·
[Who it is for](#who-it-is-for) · [Quick start](#quick-start) · [How to](#how-to) · [Safety and undo](#safety-and-undo) ·
[Compatibility](#compatibility) · [Known limits](#known-limits) · [FAQ](#faq) ·
[Credits and licence](#credits-and-licence) · [Technical details](#technical-details)

## What it fixes

| Problem in the original game | What Relight does | When |
|---|---|---|
| Dark, flat or broken lighting, fog, reflections and grass streaks on current Intel and AMD drivers | Installs Synchro's K1 Modern Driver Compatibility 2.0.1, unmodified; with Relight's workaround for Intel's OpenGL driver, which crashed with it otherwise (seen working on one Intel Arc PC) | On, unless `--graphics-fix off` |
| Known crashes in the game's memory handling (texture buckets, grass buffers) | Four crash guards by VexFlint, applied in memory, byte for byte | On, unless `--crash-fixes off` |
| The game accepts only a few old screen sizes, none of them wide | Widescreen at 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 or 3840x2160, with a refresh rate your screen offers | Only with `--resolution` |
| At widescreen the game puts its whole HUD in the top-left corner | The HUD pinned to the screen's edges, at its original size: the minimap top-left, the menu buttons top-right, the portraits bottom-left, the action bar bottom-right, the combat queue in the middle of the bottom row | With widescreen, unless `--hud original` |
| Menus and text are tiny at large sizes | Nothing in 1.0: interface scaling is retired, as its larger text emptied buttons. On a 4K screen, play at 1920x1080 or 2560x1440 ([known issues](docs/known-issues.md#the-interface-is-small-at-3840x2160)) | Not in 1.0 |
| The game loses a little memory every time it saves; long sessions can end in a crash while saving | `observe` watches what the game does there; `on` frees that memory. **Experimental, seen on one PC only: if it is wrong for a game build it can damage saves** ([why](docs/adr/0016-fixes-from-kmrp-research.md)) | Only with `--save-fix` |

It also checks the PC before it touches anything (`relight doctor`: nineteen checks, from the
game's exe to Windows' compatibility modes, VirtualStore and other mods), takes old compatibility
modes off the game's exe, sets V-Sync and the high-DPI flag, and after each game start tells you
what happened (`relight verify`), including what Windows recorded if the game crashed.

## What is tested

Relight is checked by automated tests on a simulated PC (the tool) and on made-up memory (the part that runs
inside the game). On a real PC it has been tried on **one** machine: a laptop with Intel Arc graphics (Intel
driver 32.0.101.8991), Windows 11, the Steam game.

| Part | Seen on that PC | Not tried |
|---|---|---|
| Install, verify, doctor, report, restore | Yes. A byte-exact restore on a copy of the game (1.0.0-rc.5); `verify` and `doctor` fully green (1.0.0-rc.9, 1.0.0-rc.11); `uninstall`, then `status` naming the video library as the game's own, and `report` (1.0.0-rc.11) | Windows 10; other mods next to Relight |
| The crash guards and the start gate | Yes: in on every start, no crash (1.0.0-rc.8); also when `swkotor.exe` is started directly, without Steam (1.1.0-rc.1, 2026-12-16, the owner's report) | Other PCs |
| The graphics fix with the workaround for Intel's driver | Yes: its lighting back; 67 programs for each drawing context handed over with a zero byte at the end, none without (1.0.0-rc.8) | AMD and NVIDIA graphics; other Intel chips and drivers |
| Widescreen | Yes, at 1920x1080, 1920x1200, 3840x2160 (1.0.0-rc.8) and 2560x1440 (1.0.0-rc.9); all seven sizes on a 16:10 and a 16:9 screen (1.1.0-rc.1, 2026-12-16, the owner's report) | Other screens |
| The HUD pinned | Yes, at 1920x1080, 1920x1200 and 2560x1440 with 1.0.0-rc.9, whose rule left the combat queue's icon alone at the right edge. The three-column rule of 1.0.0 was seen at 2560x1440 and 1920x1200 (1.0.0-rc.10, 1.0.0-rc.11): the combat queue whole, in the middle, the target arrows at the screen's edges | A HUD from a mod's layout files |
| Saving and loading, combat, dialogue | Yes, also an old save from Steam Cloud | The memory check of the test walk: no result on record |
| The save fix | Yes, on one PC with the 1.1.0 candidate (2026-12-16): observe over three saves clean, then `on` for three sessions, saving and loading as usual | Any other PC or game build |
| The self-test kit (a developer tool, not part of a release: a stand-in game, six tests since 1.1.0) | Yes: five PASS (1.0.0-rc.9); all six of the 1.1.0 candidate PASS (2026-12-16) | The larger stand-in suite (50 scenarios) passed in CI on GitHub's Windows machine on 2026-12-16; not run on a PC |

Also checked without the PC, against the real game's code as that PC's crash dumps hold it: all 33 places
Relight can patch hold exactly the bytes Relight expects, the functions of the start gate are found (the game
imports three of the four), and the game's video library exports exactly the 85 functions the loader forwards.
The walk behind this table, step by step: [docs/testing.md](docs/testing.md#first-run-on-a-real-pc).

The code of 1.0.0 is that of the last candidate, 1.0.0-rc.11 (loader version 10). It ran on that PC on
2026-12-15: `relight uninstall`, then install and play at 2560x1440 and 1920x1200 (a fight, saving and loading),
with `relight verify` and `relight doctor` green. What no test has run yet, and how each point will be verified:
[Not yet verified](docs/testing.md#not-yet-verified).

## Who it is for

- You own *Knights of the Old Republic* (KOTOR 1) **on Steam** and play on Windows 10 or 11.
- You want the game to look right on a current Intel (Arc, Iris Xe) or AMD graphics chip, to crash
  less, or to fill a widescreen monitor, without a modified exe.
- You want to be able to undo it exactly, at any time.

Not for: the GOG or disc versions, KOTOR II, or a game that already has another mod that patches
the engine (KMRP, KotOR Patch Manager, UniWS). `relight doctor` tells you which applies.

## Quick start

**A step-by-step guide for your graphics card**, from the download to a checked install, with what to do when
something goes wrong and how to report it: [Intel](docs/guides/intel.md), [AMD](docs/guides/amd.md),
[NVIDIA](docs/guides/nvidia.md) ([which one, and what was tested where](docs/guides/README.md)). The same guides
are in the download as pages with tick boxes, in the folder `guides`. The short version:

You need Windows 10 or 11 (64-bit; made and tried on Windows 11) and the game installed from
Steam and started once. Nothing else: no .NET install, no administrator rights, no internet
connection.

1. **Download** `relight-<version>-win-x64.zip` and `SHA256SUMS.txt` from the
   [releases page](https://github.com/dusanjovanovich/kotor-relight/releases).
2. **Verify the hash** in PowerShell, in the download folder. The number must equal the zip's line
   in `SHA256SUMS.txt`:
   ```
   Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
   ```
3. **Unzip it outside the Steam folder**, for example into a folder in Documents. There is nothing
   to install. In that folder, right-click an empty place and choose "Open in Terminal" (a normal
   one, not "Run as administrator").
4. **Check first:** `.\relight doctor` looks at the game and the PC and changes nothing.

   ![relight doctor: every check passes](docs/screens/doctor.png)

5. **Install:** `.\relight install` shows exactly what it will change, asks, and only then does it.

   ![relight install: the plan, then what was done](docs/screens/install.png)

6. **Run:** start the game from Steam as always, or with `.\relight run`, which starts it, waits
   until you close it, and then shows what Relight did in that session.

   ![relight verify: the install is whole and the last start went well](docs/screens/verify.png)

Windows may say "Windows protected your PC" the first time, because Relight is not code-signed:
check the hash as above, then "More info" and "Run anyway". See the [FAQ](#faq) for antivirus
programs (one may flag the loader) and Smart App Control.

## How to

The [user guide](docs/user-guide.md) has every option and a troubleshooting section by symptom.
The common tasks:

**Widescreen.** `.\relight install --resolution 1920x1200` (or another of the seven sizes under
[Known limits](#known-limits), or `native` for the size the screen runs at now; `off` switches it
back). Only sizes your screen offers are accepted. Menus and text keep their original size, small and
centred; the HUD is pinned to the screen's edges (`--hud original` leaves it as the game lays it out, in the
top-left corner). On a 4K screen, use 1920x1080: the screen shows it at exactly twice the size, and the
interface looks as it does on a 1080p screen. *Seen on the one PC tested at 1920x1080, 1920x1200, 2560x1440
and 3840x2160; the other three sizes have not been tried.*

**Switching screens.** On a laptop with a monitor, let Relight set the size for the screen you are
on and start the game in one command: `.\relight run --resolution 1920x1080` on the monitor,
`.\relight run --resolution 1920x1200` on the laptop panel. When the size is already right it
says so in one line; otherwise it shows the plan and asks first. Do not change the size in the
game's own options while widescreen is on.

**The save fix (experimental).** Start with `.\relight install --save-fix observe`: it changes
nothing about saving and only logs what the game does with the memory it loses. `--save-fix on`,
which frees that memory, is refused until an observe run over two saves or more saw nothing
wrong, and **can damage saves if it is wrong for this game**; it makes a fresh copy of your saves
first. Read [ADR 0016](docs/adr/0016-fixes-from-kmrp-research.md) before switching it on.

**Uninstall and restore.** `.\relight uninstall` puts back what install changed and keeps
settings you changed yourself since. `.\relight restore` also puts `swkotor.ini` back byte for
byte. Add `--purge --delete-saves-backup` and nothing of Relight is left on the PC.

![relight uninstall --purge: everything put back and removed](docs/screens/uninstall-purge.png)

**Report a problem.** `.\relight report` writes one zip with the logs and the state of the game,
with your user name, home folder and PC name replaced. Nothing is sent anywhere: look inside, then
attach it to the "Something does not work" form on the
[issues page](https://github.com/dusanjovanovich/kotor-relight/issues/new/choose). After a crash,
make the report before starting the game again.

<details>
<summary>All commands</summary>

| Command | What it does | Changes anything? |
|---|---|---|
| `relight` | Start screen | no |
| `relight status` | The game, its exe, other mods, settings, Relight's own state | no |
| `relight doctor` | Nineteen health checks, with advice for each problem | no |
| `relight install` | Shows a plan, asks, then installs. Also repairs and updates. Options: `--resolution`, `--hud`, `--save-fix`, `--graphics-fix`, `--crash-fixes` | yes |
| `relight run` | Starts the game, waits until it is closed, then shows what `verify` shows; with `--resolution` it first sets that size | only with `--resolution` |
| `relight verify` | Checks an install, reads what happened the last time the game started, and what Windows recorded if it crashed | no |
| `relight uninstall` | Puts back what install changed | yes |
| `relight restore` | Uninstall, and `swkotor.ini` back exactly as it was | yes |
| `relight report` | Collects logs into one zip for a bug report; sends nothing | writes that zip only |
| `relight about` | Version, bundled files with their fingerprints, credits; `--licenses` prints licence texts | no |

Everywhere: `--game-dir <folder>`, `--no-color`; `--json` for scripts ([docs/json.md](docs/json.md));
`--dry-run`, `--yes`, `--no-input`, `--verbosity` on the commands that change things. Option
words are accepted in any case. `relight --help` lists the exit codes.

</details>

## Safety and undo

- **Plan, ask, apply.** Every changing command shows its numbered plan first and changes nothing
  without a "y" (or `--yes`). `--dry-run` only shows the plan.
- **A journal of every change.** Before each change Relight writes down what it will do, with
  fingerprints, and keeps backups of every file it replaces in `%LOCALAPPDATA%\Relight`. Undo
  works through that record step by step; a cut-off install can always be finished or undone.
- **Never edits the exe on disk.** `swkotor.exe` stays Steam's own file. The changes are made in
  the game's memory at each start, and only where the original bytes are exactly as expected.
- **Never runs elevated.** It needs no administrator rights and refuses to change anything when
  started with "Run as administrator", because an elevated run can keep its record in another
  profile, where a later uninstall would not find it.
- **Refuses what it does not recognise.** An exe that is not Steam's build, another mod's loader,
  a video library with functions it does not pass on, the game running: nothing is changed.
- **No network.** The tool has no network code at all; it never downloads, updates or reports
  anything.
- **A way out of every state.** If the tool itself cannot run: Steam > the game > Properties >
  Installed Files > "Verify integrity of game files", then delete `relight_bink.dll` and the
  `relight` folder from the game folder.

The full list of promises, and the test that enforces each one: [docs/safety.md](docs/safety.md).
Exactly what is changed on a PC, file by file: [how it works, chapter 9](docs/how-it-works/09-what-relight-changes-on-your-pc.md).

## Compatibility

- **Steam version 1.03 only.** Relight identifies the exe by its fingerprint and refuses any
  other: the GOG and disc versions are not supported, and neither is KOTOR II.
- **Other mods.** Content mods (textures, models, the KOTOR 1 Community Patch) should work; K1CP is
  recommended with widescreen. Mods that patch the engine or replace `binkw32.dll` (KMRP, KotOR
  Patch Manager, UniWS, a hand-installed copy of Synchro's fix) cannot be combined, and Relight
  refuses next to them. Flawless Widescreen should not run alongside. The full table:
  [docs/compatibility.md](docs/compatibility.md).
- **Windows.** Made for Windows 11 (64-bit), where it was tried; Windows 10 (64-bit) should work
  but has not been tried.

## Known limits

The complete list for 1.0.0, with what to do about each:
[docs/known-issues.md](docs/known-issues.md#known-limits-of-100). In short:

- Tried on one PC only (Intel Arc graphics, Windows 11). Not yet tried on AMD or NVIDIA graphics.
- Seven widescreen sizes only (1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600,
  3840x2160), and only if your screen offers them. All seven were tried by the owner on 2026-12-16 (1.1.0-rc.1), on the laptop's 16:10 screen and on a 16:9 monitor: all seven offered and fine.
- Menus, the HUD and text keep their original size: small, and tiny at 3840x2160. The menus are
  centred; the HUD is pinned to the screen's edges. Interface scaling is retired for 1.0.
- **Interface scaling is a work in progress.** 1.1.0 (not released) brings it back as an experiment, but
  `--ui-scale on` does not work yet: in its first run in the real game (2026-12-16) clicks missed the buttons.
  Only `--ui-scale observe` is useful in 1.1.0: it changes nothing you see and its report helps the fix, planned
  for a later version ([known issues](docs/known-issues.md#interface-scaling-is-experimental-110)).
- No full-size movies: the game still switches the screen to 640x480 for each movie. No sharp or
  larger fonts.
- While widescreen is on, change the size with `relight install --resolution`, not in the game's
  own options.
- The save fix is experimental and has run on one PC only (the 1.1.0 candidate, 2026-12-16).
- The crash guard counts only a start that dies in its first half minute.
- Not code-signed: SmartScreen asks on the first run, and Smart App Control may block it.
- The Steam version only, with its English 1.03 executable. Relight's own texts are in English.

Problems the game has with or without Relight (black movies, the "fullscreen bug", Alt-Tab, the
mouse on a second monitor, NVIDIA's present method, saving in long sessions) and what to do about
each: [docs/known-issues.md](docs/known-issues.md).

## FAQ

**My antivirus or SmartScreen warns about it.** Relight is not code-signed, and it puts a small
DLL into the game folder that loads one more file, a shape some antivirus programs question.
Check the download's hash (above, and [how to verify a download](#verify-a-download)). For
SmartScreen: "More info", then "Run anyway". If an antivirus program removes a file, report the
false positive to its vendor and to us; `relight install` puts the file back. Where Smart App
Control blocks Relight, it cannot be used on that PC; Relight never asks you to switch protection
off or to add an exclusion. Why version 1 is unsigned: [ADR 0015](docs/adr/0015-signing.md).

**My antivirus says the loader is a trojan.** On 2026-12-15 the files of the last candidate, 1.0.0-rc.11 (the code of
1.0.0; the same loader), were uploaded to VirusTotal. The files built for the release are scanned again before they are
published. `relight.exe`: flagged by 0 of 67 engines. The loader, the small `binkw32.dll` Relight puts into the game
folder (version 10): 0 of 69. The loader of an earlier test build (version 9) was flagged by 3 of 69 engines, with
labels from machine-learning models, which judge a file by its shape. Loader version 10 (version information and
hardening) was not flagged; which change made the difference is not known. A scanner's verdict can change with its next
update. The loader has a shape such models question, for a plain reason: it is a small unsigned DLL that stands in for
the game's video library, loads the graphics fix and changes the game's code in memory. Malware does the same things.
Relight does them in the open: each is documented, the source is in this repository, and the loader is built
reproducibly, so its SHA-256 (in `native/LOADER.lock`, and printed by `relight about`) must equal that of the
`binkw32.dll` in your game folder. Microsoft Defender did not block the installed loader on the tested PC.

If an antivirus removes or blocks `binkw32.dll`, the game does not start. Each of these brings it back:
restore or allow the file in the antivirus program (your decision) and run `relight install`; or
`relight uninstall`; or Steam's "Verify integrity of game files". Tell us the product's name and the exact
label ([SUPPORT.md](SUPPORT.md)). The project's self-test kit is not part of a release: scanners flag its
stand-in game by heuristics. The full account:
[what antivirus scanners say about Relight](docs/security.md#what-antivirus-scanners-say-about-relight).

**Steam's "Verify integrity of game files" undid it.** That is expected: Steam puts its own
`binkw32.dll` back, and Relight's loader no longer loads. `relight status` says so, and
`relight install` puts the loader back. Nothing breaks either way.

**Does it touch my saves or Steam Cloud?** It never writes into your saves. Before the first
install (and before the save fix is switched on) it copies them to its data folder. Steam Cloud
keeps working as before, but it is not a full backup for this game: once the saves pass 10 MB it
stops syncing ([details](docs/known-issues.md#steam-cloud-is-not-a-full-backup)).

**Can I use it with the KOTOR 1 Community Patch (K1CP)?** Yes, as far as anyone knows (not tried
together yet): K1CP changes the game's data files, Relight the game's code in memory, and they
touch no file in common. With widescreen it is
recommended, as it fixes where party members stand in some cutscenes that a wider picture shows.

**Why not patch the exe on disk, as other widescreen guides do?** Steam's copy protection wraps
`swkotor.exe`, so an on-disk patch needs an exe with that wrapper taken off, which breaks Steam's file check and
updates and cannot be undone exactly. Relight changes the game in memory at each start instead,
with every change checked against the original bytes and recorded for undo. On-disk patches can
do some things Relight cannot (any size, the 4 GB patch, the GOG version); the comparison is in
[docs/compatibility.md](docs/compatibility.md#relight-and-on-disk-exe-patches).

**Where do I get help?** Run `relight doctor` and `relight verify` first; both change nothing and
give advice. Then [SUPPORT.md](SUPPORT.md). Security problems: [SECURITY.md](SECURITY.md).

## Credits and licence

Relight builds on the research and work of others, credited in full in [CREDITS.md](CREDITS.md):
[KMRP](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch) by RaymanGT, the
research Relight rests on (which places in the game to change, and why); Lane Dibello and the
[KotOR Patch Manager](https://github.com/LaneDibello/Kotor-Patch-Manager) contributors (the proxy
idea and the crash guards' home); VexFlint (the four crash guards);
[Synchro](https://codeberg.org/Synchro/kotor-modern-driver-compatibility) (the graphics fix,
bundled unmodified); and ndix UR (the first account of the menu layout at other sizes).

Relight is licensed under the GNU General Public License, version 3 only ([LICENSE](LICENSE)).
Third-party terms are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and
[docs/credits-and-licences.md](docs/credits-and-licences.md).

Relight contains no game files; you need your own copy of the game from Steam. It is not
affiliated with or endorsed by Lucasfilm, Disney, BioWare, Aspyr or Valve. Star Wars and Knights
of the Old Republic are trademarks of their owners.

## Technical details

### How it works

- **A proxy video library.** The game loads `binkw32.dll`, the Bink video library, at start.
  Relight keeps the game's own file as `relight_bink.dll` and puts a small loader in its place
  that forwards all 85 functions of the original, each under its own name and ordinal, so the
  game's movies work as before. Install refuses a video library whose functions the loader does
  not all forward.
- **In-memory patches with original-byte checks.** Once Steam's wrapper has unpacked the game's
  code, the loader patches it in memory. Every site is checked against its expected original
  bytes first, and each group (the crash guards, widescreen, the HUD pinning) goes in whole or not at
  all; a mismatch leaves the game untouched and says why in the log.
- **Crash guards.** Besides the four memory-safety guards, the loader remembers whether the game
  survived its first half minute: a start that died makes the next start run without Relight's
  changes, and two in a row switch them off until `relight install`.
- **The start gate.** The changes must go in after Steam has unpacked the game's code and before
  the game reads its settings. The loader borrows a few of the game's import slots (three in the
  real game) and makes its changes on the first call from the game's own code; if it would be too
  late for widescreen, it leaves the size alone and says so.
- **The graphics fix** is loaded by the loader only if its SHA-256 matches the pinned file.
- **The journal.** The tool writes a record before each change, with fingerprints of every file
  it replaces and every setting it changes, and undoes from that record in reverse.

The whole story, for someone who has never modded a game, is in ten chapters with diagrams:
[docs/how-it-works](docs/how-it-works/README.md). The map of the code: [ARCHITECTURE.md](ARCHITECTURE.md)
and [docs/internals.md](docs/internals.md). Security model and threat model:
[docs/security.md](docs/security.md).

### Build from source

You need the .NET SDK named in [`global.json`](global.json) (10.0.404), PowerShell 7 (`pwsh`), and
LLVM (clang and lld) at the version recorded in [`native/LOADER.lock`](native/LOADER.lock)
(23.1.7) for the loader. It builds on macOS and Windows:

```
pwsh eng/check.ps1     the fast gate: build, format, tests
pwsh eng/verify.ps1    the full gate, as CI runs it
pwsh eng/pack.ps1      the release files, into artifacts/release
```

The released loader must match the fingerprint in `native/LOADER.lock` byte for byte, so a build
from the same commit with the same LLVM gives the same file. Details:
[docs/contributing.md](docs/contributing.md) and [CONTRIBUTING.md](CONTRIBUTING.md).

### Verify a download

A release has three files: `relight-<version>-win-x64.zip` (the tool, with the guides in its folder `guides`),
`SHA256SUMS.txt` and `relight-<version>.spdx.json` (the bill of materials: which packages are inside). In
PowerShell, compare the hash with the zip's line in `SHA256SUMS.txt` (capital or small letters make no
difference):

```
Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
```

Version 1.0.0 has checksums only. It was built while the repository was private, and there are no
build-provenance attestations for a private repository; they come with the first release after it is public. From
that release on, GitHub's command-line tool can check that a zip was built by this repository's release
workflow from a tagged commit:

```
gh attestation verify relight-<version>-win-x64.zip -R dusanjovanovich/kotor-relight
```

`relight about` lists the bundled files with their SHA-256, and `SOURCE.txt` in the zip names the
exact commit. How releases are made and checked: [docs/releasing.md](docs/releasing.md).
