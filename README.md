# Relight

Relight is a small command-line tool for Windows 11 that prepares the Steam version of *Star Wars:
Knights of the Old Republic* (2003) for modern PCs. It installs a graphics fix for current
drivers (Synchro's K1 Modern Driver Compatibility 2.0.1), four crash guards and, if you ask for
them, widescreen and an experimental fix for the memory the game loses every time it saves. It is one portable exe: no installer, no network use, no
administrator rights, no change to the game's exe on disk, and one command undoes everything.

![The relight start screen](docs/screens/home.png)

## Status: release candidate, not yet run on a real PC

> **Version 1.0.0-rc.5 (2026-12-13) is built. A first PC test of rc.4 found two blockers, fixed in
> rc.5; the loader has not yet run in the real game.**
>
> - The tool (`relight.exe`) is checked by unit tests on a simulated PC, and whole install and
>   uninstall cycles run as real processes on a real disk, on macOS only.
> - The part that runs inside the game (the loader) has never been executed anywhere: not in
>   the game, not on Windows, not in automated builds.
> - Nothing is published yet. The first test on a real PC is the project owner's
>   ([docs/testing.md](docs/testing.md#first-run-on-a-real-pc)).
>
> **Who should try it now:** only someone who wants to help test, and is ready to run the
> self-test first, to send a report, and to undo everything if something looks wrong.
>
> **Who should wait:** everyone who simply wants to play. Wait for version 1.0.0.

This box stays until the first test on a real PC is done (milestone M6, [docs/plan.md](docs/plan.md)).

## What it does

| Part | What it is for | When |
|---|---|---|
| Graphics fix | Lighting, fog, reflections and grass on modern Intel and AMD drivers. Synchro's fix, shipped unmodified | On, unless `--graphics-fix off` |
| Crash guards | Four guards against known crashes in the game's memory handling | On, unless `--crash-fixes off` |
| Widescreen | The game at 1920x1080, 1920x1200 or 3840x2160 | Only with `--resolution` |
| Interface scaler | The game's full-screen menus and text enlarged by two or four, with a guard against the text loop that enlarged text can cause. **Experimental** | Only with `--ui-scale auto` |
| Save fix | The game forgets a little memory every time it saves; in long sessions, mostly at 3840x2160, that can end in a crash while saving. `observe` only watches what the game does there; `on` frees that memory. **Experimental: if it is wrong for this game it can damage saves** ([why, and how it is tried](docs/adr/0016-fixes-from-kmrp-research.md)) | Only with `--save-fix observe` or `--save-fix on` |

## Known limits

- Three screen sizes only: 1920x1080, 1920x1200, 3840x2160, and only if your screen offers them.
- Without the scaler, menus and HUD keep their original size: small and centred, tiny at 3840x2160.
- The interface scaler is experimental. It enlarges only the full-screen 640x480 menus. The main
  menu, the in-game HUD, popups, tooltips and dialogue are not enlarged and look mismatched
  next to it (large text in small boxes).
- No full-size movies: the game still switches the screen to 640x480 for each movie.
- No sharp fonts: enlarged text is the game's own font, pixel for pixel.
- While widescreen or the scaler is on, do not change the screen size in the game's own options.
  Use `relight install --resolution <size>` instead.
- The Steam version only. No GOG or disc copies, no Knights of the Old Republic II.
- Known problems of the game itself that Relight does not fix (the mouse leaving the game on a
  second monitor, input lost after the intro movies, Alt-Tab reloading everything):
  [docs/known-issues.md](docs/known-issues.md). Other mods: [docs/compatibility.md](docs/compatibility.md).
- The tool speaks English only.

## Requirements

Windows 11 (64-bit) and *Star Wars: Knights of the Old Republic* installed from Steam, without
other mods that change the same things (`relight doctor` names them). Nothing else: no .NET
install, no administrator rights, no internet connection.

## Download and check

Nothing is published yet. When it is, releases will be at
https://github.com/dusanjovanovich/kotor-relight/releases . Download `relight-<version>-win-x64.zip` and
`SHA256SUMS.txt`, then check the zip before you unpack it. In PowerShell:

```
Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
```

The long number must equal the line for that zip in `SHA256SUMS.txt` (capital or small letters
make no difference). For a published release you can also check where it was built, with
GitHub's command-line tool:

```
gh attestation verify relight-<version>-win-x64.zip -R dusanjovanovich/kotor-relight
```

## How to use

**1. Unzip, and open a terminal there.** Unzip anywhere, for example into a folder in Documents;
there is nothing to install. In File Explorer, right-click an empty place in that folder and
choose "Open in Terminal". Typing `.\relight` shows the start screen above. (Double-clicking
`relight.exe` only shows that screen and how to open a terminal.)

**2. Look first.** `.\relight doctor` checks the game and this PC and changes nothing.

![relight doctor: every check passes](docs/screens/doctor.png)

**3. Install.** `.\relight install` shows exactly what it will change, asks, and only then does
it. Add `--resolution 1920x1200` (or `native`, or another of the three sizes) for widescreen.

![relight install: the plan, then what was done](docs/screens/install.png)

**4. Play.** Start the game from Steam as always, or let Relight do it and report afterwards:
`.\relight run` starts the game, waits until you have closed it, and then shows what Relight did
in that session. `.\relight verify` shows the same at any time.

![relight run: the game was started, closed, and every check passed](docs/screens/run.png)

**5. If something is wrong, collect a report.** `.\relight report` writes one zip with the logs
and the state of the game, with your user name and PC name taken out. Nothing is sent anywhere:
you look inside, then attach it to a bug report.

![relight report: what went into the zip](docs/screens/report.png)

**6. Undo.** `.\relight uninstall` puts everything back. With `--purge --delete-saves-backup`
nothing of Relight is left on the PC, not even its logs or its copy of your saves.

![relight uninstall --purge: everything put back and removed](docs/screens/uninstall-purge.png)

The full walk-through, with every option, the experimental parts and what to do when something
looks wrong, is the [user guide](docs/user-guide.md).

### What Windows may show

- **"Windows protected your PC" (SmartScreen).** Relight is not code-signed, so Windows does not
  know its publisher. Check the download as above, then choose "More info" and "Run anyway".
- **Smart App Control.** Where it is switched on, Windows may block unsigned files outright,
  with no "run anyway". Relight then cannot run, and offers no way around it.
- **Antivirus.** Relight puts a small DLL into the game folder that loads one more file. Some
  antivirus programs question that shape. Relight never asks you to switch protection off or to
  add an exclusion. If a file is removed, see the user guide.

Why version 1 is unsigned, and what is planned: [ADR 0015](docs/adr/0015-signing.md).

## Commands

| Command | What it does | Changes anything? |
|---|---|---|
| `relight` | Start screen | no |
| `relight status` | The game, its exe, other mods, settings, Relight's own state | no |
| `relight doctor` | Fifteen health checks, with advice for each problem | no |
| `relight install` | Shows a plan, asks, then installs. Also repairs and updates | yes |
| `relight install --resolution native` | The same, with the game at the screen's size (or name a size, such as `1920x1200`; `off` switches it back) | yes |
| `relight install --resolution native --ui-scale auto` | And the full-screen menus enlarged (experimental; `--ui-scale off` switches it back) | yes |
| `relight install --save-fix observe` | Watches what the game does with the memory it loses when saving; changes nothing about saving (`on` frees it, experimental, refused until an observe run over two saves saw nothing wrong; `off` switches it off) | yes |
| `relight run` | Starts the game, waits until it is closed, then shows what `verify` shows | no (starts the game) |
| `relight verify` | Checks an install, reads what happened the last time the game started, and what Windows recorded if the game crashed | no |
| `relight uninstall` | Puts back what install changed | yes |
| `relight restore` | Uninstall, and the game's settings file back exactly as it was | yes |
| `relight report` | Collects logs into one zip for a bug report; sends nothing | writes that zip only |
| `relight about` | Version, bundled files with their fingerprints, credits; `--licenses` prints licence texts | no |

Options: `--game-dir <folder>` and `--no-color` everywhere; `--json` for scripts
([docs/json.md](docs/json.md)); `--dry-run`, `--yes`, `--no-input`, `--verbosity` (or `-q`, `-v`)
on the three commands that change things. `relight --help` lists the exit codes.

## Undo

- `relight uninstall` removes Relight and puts back what it changed. Settings you changed
  yourself since install stay as they are.
- `relight restore` does the same and also puts `swkotor.ini` back byte for byte.
- Both keep the copies of your saves Relight made (before install, and before the save fix was
  switched on) and Relight's logs in
  `%LOCALAPPDATA%\Relight`, and say where. `--purge` also removes Relight's record of the game;
  `--purge --delete-saves-backup` removes that copy of the saves too, and then nothing of
  Relight is left on the PC. Your saves in the game folder are never touched.
- If the tool itself cannot run: Steam > the game > Properties > Installed Files > "Verify
  integrity of game files", then delete `relight_bink.dll` and the `relight` folder from the
  game folder.

## What Relight will never do

Edit `swkotor.exe` on disk; use the network; ask for administrator rights; write outside the
game folder, one of your own registry settings and its own data folder; change a game it cannot
identify exactly; or change anything before showing the plan and getting a yes. The full list,
and what enforces each promise, is in [docs/safety.md](docs/safety.md).

## Getting help

Run `relight doctor` and `relight verify` first; they change nothing and give advice. For a
fault, run `relight report`: it writes one zip with the logs and the state of the game, with
your user name, home folder and PC name replaced. Look inside, then attach it to the
"Something does not work" form at https://github.com/dusanjovanovich/kotor-relight/issues/new/choose .
Where to ask what, and what is out of scope: [SUPPORT.md](SUPPORT.md). Security problems:
[SECURITY.md](SECURITY.md).

## How it works

[docs/how-it-works](docs/how-it-works/README.md) explains it in ten chapters with diagrams, for
someone who has never modded a game: from "what is an exe" to how this game was reverse
engineered. [Chapter 9](docs/how-it-works/09-what-relight-changes-on-your-pc.md) lists exactly
what Relight changes on a PC and how each change is undone.

## Building from source

You need the .NET 10 SDK, PowerShell 7 and LLVM 23.1.7 (clang, lld). It builds on macOS and
Windows; `pwsh eng/check.ps1` is the fast gate, `pwsh eng/verify.ps1` the full one. The details
are in [docs/contributing.md](docs/contributing.md), the map of the code in
[ARCHITECTURE.md](ARCHITECTURE.md), and how to take part in [CONTRIBUTING.md](CONTRIBUTING.md).

## Credits and licence

Relight is derived from [KMRP](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch)
by RaymanGT (its research and documented addresses, not its code) and builds on work by Lane
Dibello and the KotOR Patch Manager contributors, VexFlint, Synchro and ndix UR. See
[CREDITS.md](CREDITS.md).

GNU General Public License, version 3 only ([LICENSE](LICENSE)). Third-party terms are in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Relight contains no game files; you need your own copy of the game from Steam. It is not
affiliated with or endorsed by Lucasfilm, Disney, BioWare, Aspyr or Valve. Star Wars and
Knights of the Old Republic are trademarks of their owners.
