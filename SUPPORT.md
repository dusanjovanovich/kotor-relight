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

Version 1.0.0 has been tried on one real PC: an Intel Arc laptop with Windows 11 and the Steam game. It has
not been tried on AMD or NVIDIA graphics yet. A report from another PC is welcome, also when everything
works: say so in Discussions, with your graphics chip and driver version. What 1.0.0 does not do is listed in
[the known limits](docs/known-issues.md#known-limits-of-100).

## The HUD at widescreen, and the retired interface scaler

Relight pins the in-game HUD to the screen's edges at widescreen, at its original size
(`relight install --hud original` leaves it as the game lays it out, in the top-left corner). Issues about
it carry the label `hud`. Known limits, not faults to report:

- Menus, the HUD and text keep their original pixel size: small, and tiny at 3840x2160. On a 4K screen,
  play at 1920x1080 ([known issues](docs/known-issues.md#the-interface-is-small-at-3840x2160)).
- Interface scaling (`--ui-scale`) is retired: its larger text emptied the buttons of screens it
  did not enlarge ([known issues](docs/known-issues.md#interface-scaling-is-retired-for-10)).
- Change the screen size with `relight install --resolution`, not in the game's own options.
- A HUD that a mod's own layout files replace has not been tried.

What is useful to report: a HUD part that is out of place, cut in two or jumps back after a load, with a
screenshot of the whole screen and the zip from `relight report` (`relight.log` has a `hud` line for each part
it moved or stretched).
