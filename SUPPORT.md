# Getting help

Relight is a free tool made in spare time. There is no guaranteed answer and no response time,
but a clear report usually gets one.

## Where to ask

| You have | Go to |
|---|---|
| A question: how to use it, whether it fits your PC | Discussions: https://github.com/dusanjovanovich/kotor-relight/discussions |
| A fault: the tool misbehaves, or the game has a problem with Relight installed | A new issue, "Something does not work": https://github.com/dusanjovanovich/kotor-relight/issues/new/choose |
| An idea | A new issue, "Idea" |
| Something that could harm other players' PCs | Privately: [SECURITY.md](SECURITY.md) |

Try these first; they change nothing on your PC:

```
relight doctor      health checks, with advice for each problem
relight verify      checks the install and reads what happened the last time the game started
```

If the game will not start at all: `relight uninstall` puts everything back. If even that is
not possible, use Steam > the game > Properties > Installed Files > "Verify integrity of game
files", then delete `relight_bink.dll` and the `relight` folder from the game folder.

## If an antivirus program flags or removes a file

On VirusTotal (2026-12-15) no engine flagged the files of the last candidate, 1.0.0-rc.11 (the code of 1.0.0; the same
loader): `relight.exe` 0 of 67, and the loader 0 of 69. The loader is the file `binkw32.dll` that Relight puts into the
game folder. The loader of an earlier test build was flagged by three engines' machine-learning models. Loader version
10 (version information and hardening) was not flagged; which change made the difference is not known. A scanner's
verdict can change with its next update. Such a model judges the file by its shape: a small unsigned DLL that stands in
for the game's video library, loads the graphics fix and changes the game's code in memory. The numbers, the reason and
a way to check the file yourself are in [docs/security.md](docs/security.md#what-antivirus-scanners-say-about-relight).
The project's self-test kit is not part of a release: scanners flag its stand-in game by heuristics (16 of 69 engines).

What to do: when `binkw32.dll` is removed or blocked, the game does not start. Each of these brings it back:

- restore or allow the file in the antivirus program (your decision), then `relight install`;
- `relight uninstall`;
- Steam's "Verify integrity of game files".

Relight never asks you to switch protection off or to add an exclusion.

What to tell us, in an issue with "false positive" in its title: the product's name and version, the **exact
label** it gave (for example `Trojan:Win32/Wacatac.B!ml`), the file it named, and what `relight --version`
prints. Do not attach the flagged file.

## What to attach

Run `relight report`. It makes one zip with `relight.log`, `relight.cfg`, `K1DriverCompat.log`,
Relight's own record and logs, and what `relight status`, `relight doctor` and `relight verify`
print. Your user name, home folder and PC name are replaced by `<user>`, `<home>` and `<pc>`.
Open the zip and look inside before you attach it: you decide what leaves your PC. Relight never
sends anything anywhere by itself.

Also say: what `relight --version` prints, your graphics chip and driver version, your Windows
version, and what you did step by step.

Never attach game files, and never the game's exe. A Windows crash dump holds the game's memory and may
hold your user name: never attach one to a public issue. Say that you have it, and send it only when a
maintainer asks. The guide for your graphics card says how to make the report and, for a crash nobody can
explain, a dump: [Intel](docs/guides/intel.md#8-report-a-bug), [AMD](docs/guides/amd.md#8-report-a-bug),
[NVIDIA](docs/guides/nvidia.md#8-report-a-bug).

## What is out of scope

| Not supported | Why |
|---|---|
| Other games, including Knights of the Old Republic II | Relight knows one game, by the fingerprint of its exe, and refuses anything else |
| The GOG, retail disc or any other non-Steam copy | Not supported in version 1. The tool refuses an exe it cannot identify; this cannot be switched off |
| Pirated or cracked copies | Never. Reports about them are closed |
| macOS, Linux, Proton, Steam Deck | Version 1 is for Windows 10 and 11 |
| Faults inside K1 Modern Driver Compatibility itself | That is Synchro's project ([CREDITS.md](CREDITS.md)). If you are not sure where a fault lies, report it here first |

## What has been tried

Relight has been tried on one real PC: a laptop with Intel Arc graphics, Windows 11 and the Steam game, with
the candidates up to 1.0.0-rc.11. The last one is the code of 1.0.0 (loader version 10).
It has not been tried on AMD or NVIDIA graphics yet. A report from another PC is welcome, also when everything
works: say so in Discussions, with your graphics chip and driver version. What 1.0.0 does not do is listed in
[the known limits](docs/known-issues.md#known-limits-of-100).

## The HUD at widescreen, and the retired interface scaler

Relight pins the in-game HUD to the screen's edges at widescreen, at its original size
(`relight install --hud original` leaves it as the game lays it out, in the top-left corner). Issues about
it carry the label `hud`. Known limits, not faults to report:

- Menus, the HUD and text keep their original pixel size: small, and tiny at 3840x2160. On a 4K screen,
  play at 1920x1080 ([known issues](docs/known-issues.md#the-interface-is-small-at-3840x2160)).
- Interface scaling (`--ui-scale`) was retired for 1.0: its larger text emptied the buttons of screens it
  did not enlarge. 1.1.0 (not released) brings it back as an experiment, off by default; its first run in
  the real game failed (clicks beside the buttons) ([known issues](docs/known-issues.md#interface-scaling-is-experimental-110)).
- Change the screen size with `relight install --resolution`, not in the game's own options.
- A HUD that a mod's own layout files replace has not been tried.

What is useful to report: a HUD part that is out of place, cut in two or jumps back after a load, with a
screenshot of the whole screen and the zip from `relight report` (`relight.log` has a `hud` line for each part
it moved or stretched).
