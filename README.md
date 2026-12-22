# Relight

**Widescreen, crash fixes and a graphics fix for KOTOR 1, all of it reversible. Made for Windows 11 and current Intel,
AMD and NVIDIA drivers; so far it has run on one PC (Intel Arc, Windows 11): [what is tested](#what-is-tested).**

[![Licence: GPL-3.0-only](https://img.shields.io/badge/licence-GPL--3.0--only-blue)](LICENSE)
[![Release](https://img.shields.io/github/v/release/dusanjovanovich/kotor-relight?include_prereleases)](https://github.com/dusanjovanovich/kotor-relight/releases)
<!-- No ci badge: CI runs on pull requests, not on main, so it would show an old run. -->

Relight is a small, portable tool that gets the Steam version of *Star Wars: Knights of the Old Republic* (2003)
running properly on a modern Windows PC. It installs:

- Synchro's graphics fix for current Intel and AMD drivers, which brings back the lighting, fog and reflections
  (seen on one Intel Arc PC; not yet tried by us on AMD);
- four crash guards by VexFlint, for known crashes in the game's memory handling;
- if you ask for it, widescreen at seven sizes, with the HUD pinned to the screen's edges.

Relight shows you a plan and asks before it changes anything. It never edits the game's exe on disk, needs no
administrator rights and no internet connection, and one command puts everything back.

![The relight start screen](docs/screens/home.png)

> **Latest release: 1.2.0.** So far it has been tried on one real PC, a laptop with Intel Arc
> graphics and Windows 11, and not yet on AMD or NVIDIA graphics. On any other PC, run `relight doctor` first. If
> something looks wrong, `relight uninstall` undoes everything.

**Contents:** [What it fixes](#what-it-fixes) · [Who it is for](#who-it-is-for) · [Quick start](#quick-start) ·
[What is tested](#what-is-tested) · [How to](#how-to) · [Safety and undo](#safety-and-undo) ·
[Known limits](#known-limits) · [FAQ](#faq) ·
[Credits and licence](#credits-and-licence) · [Technical details](#technical-details)

## What it fixes

| Problem in the original game | What Relight does | When |
|---|---|---|
| Dark, flat or broken lighting, fog, reflections and grass streaks on current Intel and AMD drivers | Installs Synchro's K1 Modern Driver Compatibility 2.0.1, unmodified, plus a workaround for Intel's OpenGL driver, which crashed with the fix otherwise (seen on one Intel Arc PC) | On, unless `--graphics-fix off` |
| Known crashes in the game's memory handling (texture buckets, grass buffers) | Four crash guards by VexFlint, applied in memory, byte for byte | On, unless `--crash-fixes off` |
| Only a few old screen sizes, none of them wide | Widescreen at 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 or 3840x2160, at a refresh rate your screen offers | Only with `--resolution` |
| At widescreen, the whole HUD sits in the top-left corner | The HUD pinned to the screen's edges at its original size | With widescreen, unless `--hud original` |
| The game loses a little memory each time it saves, so long sessions can end in a crash while saving | An experimental save fix: `observe` watches, `on` frees that memory. **It can damage saves if it is wrong for a game build** ([why](docs/adr/0016-fixes-from-kmrp-research.md)) | Only with `--save-fix` |

Menus and text keep their original size, which is small at high resolutions. Relight does not enlarge them
([why](docs/adr/0020-interface-scaling-removed.md)); on a 4K screen, play at 1920x1080 or 2560x1440.

Before it touches anything, `relight doctor` runs nineteen checks, from the game's exe to Windows' compatibility
modes, VirtualStore and other mods. After each game start, `relight verify` tells you what happened, including what
Windows recorded if the game crashed.

## Who it is for

- You own *Knights of the Old Republic* (KOTOR 1) **on Steam**, version 1.03, and play on Windows 11 (Windows 10 is
  in scope but has not been tried yet).
- You want the game to look right on a current Intel or AMD graphics chip, to crash less, or to fill a widescreen
  monitor, without a modified exe, and to be able to undo it exactly.

Relight identifies the exe by its fingerprint and refuses any other: not the GOG or disc versions, not KOTOR II.
Content mods (textures, models, the KOTOR 1 Community Patch) should work, and K1CP is recommended with widescreen.
Mods that patch the engine or replace `binkw32.dll` (KMRP, KotOR Patch Manager, UniWS, a hand-installed copy of
Synchro's fix) cannot be combined, and Relight refuses to install next to them. Flawless Widescreen should not run
alongside. `relight doctor` tells you if any of that applies; the full table is in
[docs/compatibility.md](docs/compatibility.md).

## Quick start

There is a step-by-step guide for each family of graphics cards, from the download to a checked install:
[Intel](docs/guides/intel.md), [AMD](docs/guides/amd.md), [NVIDIA](docs/guides/nvidia.md)
([which one to use](docs/guides/README.md)). The download has them too, in the folder `guides`.

You need Windows 10 or 11 (64-bit) and the game installed from Steam and started once. You don't need .NET,
administrator rights or an internet connection.

1. **Download** `relight-<version>-win-x64.zip` and `SHA256SUMS.txt` from the
   [releases page](https://github.com/dusanjovanovich/kotor-relight/releases), and
   [check the hash](#verify-a-download).
2. **Unzip it outside the Steam folder**, for example into a folder in Documents. There is nothing to install.
   Right-click an empty place in that folder and choose "Open in Terminal" (a normal terminal, not "Run as
   administrator").
3. **Look first:** `.\relight doctor` checks the game and the PC and changes nothing.

   ![relight doctor: every check passes](docs/screens/doctor.png)

4. **Install:** `.\relight install` shows exactly what it will change, asks, and only then does it.

   ![relight install: the plan, then what was done](docs/screens/install.png)

5. **Play:** start the game from Steam as always, or with `.\relight run`, which starts it, waits until you close
   it, and then shows what Relight did in that session.

   ![relight verify: the install is whole and the last start went well](docs/screens/verify.png)

Relight is not code-signed, so Windows may say "Windows protected your PC" the first time. Check the hash, then
choose "More info" and "Run anyway".

## What is tested

The tool is checked by unit tests on a simulated PC, and the loader (the part that runs inside the game) on made-up
memory and in CI's stand-in game. On real hardware it has run on **one** PC: a laptop with Intel Arc graphics and
Windows 11, where 1.2.0's test build passed its check on 2026-12-18. AMD and NVIDIA graphics, other Intel chips,
Windows 10 and other mods next to Relight have not been tried. What ran where, date by date:
[docs/testing.md](docs/testing.md#what-was-tested-where).

## How to

The [user guide](docs/user-guide.md) has every option and a troubleshooting section by symptom. The common tasks:

**Widescreen.** `.\relight install --resolution 1920x1200` (or another of the seven sizes, or `native` for the size
the screen runs at now); `--resolution off` switches it back. Only sizes your screen offers are accepted.
`--hud original` leaves the HUD in the top-left corner, as the game lays it out. On a laptop with a monitor,
`.\relight run --resolution <size>` sets the size for the screen you are on and starts the game.

**The save fix (experimental).** Start with `.\relight install --save-fix observe`, which only logs. `--save-fix on`
frees the memory the game loses; Relight refuses it until an observe run over two saves or more saw nothing wrong,
and copies your saves first. **It can damage saves if it is wrong for this game**:
read [ADR 0016](docs/adr/0016-fixes-from-kmrp-research.md) first.

**Uninstall and restore.** `.\relight uninstall` puts back what install changed and keeps settings you changed
yourself since. `.\relight restore` also puts `swkotor.ini` back byte for byte. Add `--purge --delete-saves-backup`
and nothing of Relight is left on the PC.

![relight uninstall --purge: everything put back and removed](docs/screens/uninstall-purge.png)

**Report a problem.** `.\relight report` writes one zip with the logs and the state of the game, with your user
name, home folder and PC name replaced. Nothing is sent anywhere: look inside, then attach it to the "Something
does not work" form on the [issues page](https://github.com/dusanjovanovich/kotor-relight/issues/new/choose).
After a crash, make the report before you start the game again.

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

Everywhere: `--game-dir <folder>`, `--no-color`; `--json` for scripts ([docs/json.md](docs/json.md)).
`--dry-run`, `--yes`, `--no-input` and `--verbosity` work on the commands that change things. Option words are
accepted in any case. `relight --help` lists the exit codes.

</details>

## Safety and undo

- **Plan, ask, apply.** Every command that changes something shows its numbered plan first and changes nothing
  without a "y" (or `--yes`). `--dry-run` only shows the plan.
- **A record of every change.** Before each change, Relight writes down what it will do, with fingerprints, and
  keeps a backup of every file it replaces in `%LOCALAPPDATA%\Relight`. Undo follows that record, and an install
  that was cut off can always be finished or undone.
- **The exe on disk stays Steam's own file.** The changes are made in the game's memory at each start, and only
  where the original bytes are exactly as expected.
- **No administrator rights.** Relight refuses to change anything when started with "Run as administrator",
  because an elevated run can keep its record in another profile, where a later uninstall would not find it.
- **It refuses what it does not recognise:** an exe that is not Steam's build, another mod's loader, a video
  library with functions it does not pass on, or the game running.
- **No network.** The tool has no network code at all. It never downloads, updates or reports anything.
- **A way out of every state.** If the tool itself cannot run, in the game folder: delete `binkw32.dll`, rename
  `relight_bink.dll` (the game's own file) to `binkw32.dll`, and delete the `relight` folder. With no
  `relight_bink.dll` there, use Steam's "Verify integrity of game files".

Every promise, and the test that enforces it, is in [docs/safety.md](docs/safety.md). What changes on your PC,
file by file: [how it works, chapter 9](docs/how-it-works/09-what-relight-changes-on-your-pc.md).

## Known limits

The complete list for 1.2.0, with what to do about each, is in
[docs/known-issues.md](docs/known-issues.md#known-limits-of-120). In short: one PC tried; seven widescreen sizes;
menus and text keep their small original size, as Relight has no interface scaling
([why](docs/known-issues.md#interface-scaling-is-removed-110)); no full-size movies or larger fonts; the save fix is
experimental; the crash guard counts only a start that dies in its first half minute; not code-signed; English only.
The game's own problems (black movies, the "fullscreen bug", Alt-Tab, saving in long sessions and more) are on the
same page.

## FAQ

**My antivirus or SmartScreen warns about it.** Relight is not code-signed ([why](docs/adr/0015-signing.md)), and
its loader stands in for the game's video library and changes the game's code in memory, as malware does, so a
scanner that judges a file by its shape may question it. On VirusTotal no engine flagged the files of 1.2.0
(2026-12-18), but verdicts change. Check the download's hash ([how](#verify-a-download)). `relight about` prints the
loader's SHA-256, which must equal that of the `binkw32.dll` in your game folder and, for 1.2.0, the one in
`native/LOADER.lock` at the tag `v1.2.0` (the lock on `main` holds the newest, unreleased loader). Relight never asks
you to switch protection off or to add an exclusion. If an antivirus removes the loader:
[known issues](docs/known-issues.md#antivirus-programs-and-smart-app-control). Every scan so far:
[docs/security.md](docs/security.md#what-antivirus-scanners-say-about-relight).

**Steam's "Verify integrity of game files" undid it.** That is expected: Steam's check should put the game's own
`binkw32.dll` back (other projects' notes say so; we have not observed it ourselves). `relight install` puts the
loader back.

**Does it touch my saves or Steam Cloud?** It never writes into your saves, and copies them to its data folder
before the first install and before the save fix is switched on. Steam Cloud is not a full backup for this game: it
stops syncing once the saves pass 10 MB ([details](docs/known-issues.md#steam-cloud-is-not-a-full-backup)).

**Can I use it with the KOTOR 1 Community Patch (K1CP)?** Yes, as far as we know, though the two have not been
tried together: K1CP changes the game's data files and Relight the game's code in memory. With widescreen K1CP is
recommended, as it fixes where party members stand in some cutscenes.

**Why not patch the exe on disk, as other widescreen guides do?** Steam's copy protection wraps `swkotor.exe`, so an
on-disk patch needs an exe with that wrapper taken off, which breaks Steam's file check and updates and cannot be
undone exactly. On-disk patches can do some things Relight cannot (any size, the 4 GB patch, the GOG version):
[the comparison](docs/compatibility.md#relight-and-on-disk-exe-patches).

**Where do I get help?** Run `relight doctor` and `relight verify` first: both change nothing and give advice.
Then see [SUPPORT.md](SUPPORT.md). For security problems, see [SECURITY.md](SECURITY.md).

## Credits and licence

Relight builds on the research and work of others, credited in full in [CREDITS.md](CREDITS.md):

- [KMRP](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch) by RaymanGT, the research Relight
  rests on: which places in the game to change, and why.
- Lane Dibello and the [KotOR Patch Manager](https://github.com/LaneDibello/Kotor-Patch-Manager) contributors:
  the proxy idea and the home of the crash guards.
- VexFlint: the four crash guards.
- [Synchro](https://codeberg.org/Synchro/kotor-modern-driver-compatibility): the graphics fix, bundled
  unmodified.
- ndix UR: the first account of the menu layout at other sizes.

Relight is licensed under the GNU General Public License, version 3 only ([LICENSE](LICENSE)). Third-party terms
are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [docs/credits-and-licences.md](docs/credits-and-licences.md).

Relight contains no game files; you need your own copy of the game from Steam. It is not affiliated with or
endorsed by Lucasfilm, Disney, BioWare, Aspyr or Valve. Star Wars and Knights of the Old Republic are trademarks
of their owners.

## Technical details

### How it works

The game loads `binkw32.dll`, the Bink video library, at start. Relight keeps the game's own file as
`relight_bink.dll` and puts a small loader in its place, which forwards all 85 of its functions. On the game's first
call from its own code (the start gate), after Steam's wrapper has unpacked it, the loader checks every patch site
against its expected original bytes and patches the game in memory; each group goes in whole or not at all. It loads
the graphics fix only if its SHA-256 matches the pinned file, and a start that died runs the next one without
Relight's changes. The tool records every change in a journal first, and undo works through it in reverse.

The whole story, for someone who has never modded a game, is in ten chapters with diagrams:
[docs/how-it-works](docs/how-it-works/README.md). The map of the code is in [ARCHITECTURE.md](ARCHITECTURE.md) and
[docs/internals.md](docs/internals.md), and the security and threat model in [docs/security.md](docs/security.md).

### Build from source

You need the .NET SDK named in [`global.json`](global.json) (10.0.405), PowerShell 7 (`pwsh`), and, for the
loader, LLVM (clang and lld) at the version recorded in [`native/LOADER.lock`](native/LOADER.lock) (23.1.7). It
builds on macOS and Windows:

```
pwsh eng/check.ps1     the fast gate: build, format, tests
pwsh eng/verify.ps1    the full gate, as CI runs it
pwsh eng/pack.ps1      the release files, into artifacts/release
```

The loader a commit builds must match the fingerprint in that commit's `native/LOADER.lock` byte for byte, so a
build from the same commit with the same LLVM gives the same file. Details:
[docs/contributing.md](docs/contributing.md) and [CONTRIBUTING.md](CONTRIBUTING.md).

### Verify a download

A release has three files: `relight-<version>-win-x64.zip` (the tool, with the guides in its folder `guides`),
`SHA256SUMS.txt`, and `relight-<version>.spdx.json`, the bill of materials. In PowerShell, in the download folder,
compare the hash with the zip's line in `SHA256SUMS.txt` (capital or small letters make no difference). If they
differ, don't use the file.

```
Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
```

From 1.1.0 on, a release also has a build attestation: GitHub's command-line tool can check that the zip was built
by this repository's release workflow from a tagged commit. (1.0.0 was built while the repository was private and
has checksums only.)

```
gh attestation verify relight-<version>-win-x64.zip -R dusanjovanovich/kotor-relight
```

`relight about` lists the bundled files with their SHA-256, and `SOURCE.txt` in the zip names the exact commit.
How releases are made and checked: [docs/releasing.md](docs/releasing.md).
