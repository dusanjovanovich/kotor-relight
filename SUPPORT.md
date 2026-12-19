# Getting help

Relight is a free tool made in spare time. There is no guaranteed answer and no promised response time, but a
clear report usually gets one.

## Where to ask

| You have | Go to |
|---|---|
| A question: how to use it, whether it fits your PC | Discussions: https://github.com/dusanjovanovich/kotor-relight/discussions |
| A fault: the tool misbehaves, or the game has a problem with Relight installed | A new issue, "Something does not work": https://github.com/dusanjovanovich/kotor-relight/issues/new/choose |
| An idea | A new issue, "Idea" |
| Something that could harm other players' PCs | Privately: [SECURITY.md](SECURITY.md) |

Try these first. They change nothing on your PC:

```
relight doctor      health checks, with advice for each problem
relight verify      checks the install and reads what happened the last time the game started
```

If the game will not start at all, `relight uninstall` puts everything back. If even that is not possible, use
Steam > the game > Properties > Installed Files > "Verify integrity of game files", then delete `relight_bink.dll`
and the `relight` folder from the game folder.

## If an antivirus program flags or removes a file

The loader is the file `binkw32.dll` that Relight puts into the game folder. It is a small unsigned DLL that stands
in for the game's video library, loads the graphics fix and changes the game's code in memory, and a scanner that
judges a file by its shape may question that.

On VirusTotal, on 2026-12-18, no engine flagged the files of 1.2.0: the loader (version 13), `relight.exe` and
the zip, both of the test build 1.2.0-rc.1 and of the release. On 2026-12-17 none flagged the files of 1.1.0 (the
loader, version 12, 0 of 69). Earlier, the loader of the test build 1.1.0-rc.1 was flagged by one engine
(2026-12-16). On 2026-12-15 no engine flagged the files of the last test build of 1.0.0, 1.0.0-rc.11, which is the
code of 1.0.0 with the same loader: `relight.exe` 0 of 67, the loader 0 of 69. The loader of an earlier test build
was flagged by three engines' machine-learning models. Loader version 10 added version information and hardening
and was not flagged; which change made the difference is not known. Each release's numbers are in its notes on
GitHub. A scanner's verdict can change with its next update. The numbers, the reason and a way to check the file yourself are in
[docs/security.md](docs/security.md#what-antivirus-scanners-say-about-relight). The self-test kit for developers is
not part of a release; scanners flag its stand-in game by heuristics (16 of 69 engines).

When `binkw32.dll` is removed or blocked, the game does not start. Each of these brings it back:

- restore or allow the file in the antivirus program (your decision), then `relight install`;
- `relight uninstall`;
- Steam's "Verify integrity of game files".

Relight never asks you to switch protection off or to add an exclusion.

Please tell us in an issue with "false positive" in its title: the product's name and version, the exact label it
gave (for example `Trojan:Win32/Wacatac.B!ml`), the file it named, and what `relight --version` prints. Don't
attach the flagged file.

## What to attach

Run `relight report`. It makes one zip with `relight.log`, `relight.cfg`, `K1DriverCompat.log`, Relight's own
record and logs, and what `relight status`, `relight doctor` and `relight verify` print. Your user name, home folder
and PC name are replaced by `<user>`, `<home>` and `<pc>`. Open the zip and look inside before you attach it: you
decide what leaves your PC. Relight never sends anything anywhere by itself.

Also tell us what `relight --version` prints, your graphics chip and driver version, your Windows version, and what
you did, step by step.

Never attach game files, and never the game's exe. A Windows crash dump holds the game's memory and may hold your
user name, so never attach one to a public issue. Say that you have it, and send it only when a maintainer asks.
The guide for your graphics card says how to make the report and, for a crash nobody can explain, a dump: [Intel](docs/guides/intel.md#8-report-a-bug), [AMD](docs/guides/amd.md#8-report-a-bug),
[NVIDIA](docs/guides/nvidia.md#8-report-a-bug).

## What is out of scope

| Not supported | Why |
|---|---|
| Other games, including Knights of the Old Republic II | Relight knows one game, by the fingerprint of its exe, and refuses anything else |
| The GOG, retail disc or any other non-Steam copy | Not supported in version 1. The tool refuses an exe it cannot identify, and this cannot be switched off |
| Pirated or cracked copies | Never. Reports about them are closed |
| macOS, Linux, Proton, Steam Deck | Version 1 is for Windows 10 and 11 |
| Faults inside K1 Modern Driver Compatibility itself | That is Synchro's project ([CREDITS.md](CREDITS.md)). If you are not sure where a fault lies, report it here first |

## What has been tried

Relight has been tried on one real PC: a laptop with Intel Arc graphics, Windows 11 and the Steam game, with the
test builds of 1.0.0, 1.1.0 and 1.2.0. The test build 1.0.0-rc.11 is the code of 1.0.0 (loader version 10). The test
build 1.1.0-rc.2 has the loader of 1.1.0 (version 12); on 2026-12-17 every part of its check passed, and one start
stayed black once ([known issues](docs/known-issues.md#movies-are-black-with-widescreen)). The test build 1.2.0-rc.1
has the loader of 1.2.0 (version 13); on 2026-12-18 every step of its check went as written, and the released 1.2.0
zip ran on the same PC. It has not been tried on AMD or NVIDIA graphics yet.

A report from another PC is welcome, even when everything works. Post it in Discussions, with your graphics chip
and driver version. What 1.2.0 does not do is listed in [the known limits](docs/known-issues.md#known-limits-of-120).

## The HUD at widescreen, and interface scaling

At widescreen, Relight pins the in-game HUD to the screen's edges at its original size.
`relight install --hud original` leaves it as the game lays it out, in the top-left corner. Issues about the HUD
carry the label `hud`. These are known limits, not faults to report:

- Menus, the HUD and text keep their original pixel size: small, and tiny at 3840x2160. On a 4K screen,
  play at 1920x1080 ([known issues](docs/known-issues.md#the-interface-is-small-at-3840x2160)).
- Relight has no interface scaling. It was tried in a 1.1.0 test build and failed in the real game, so 1.1.0
  removed it ([known issues](docs/known-issues.md#interface-scaling-is-removed-110)).
- Change the screen size with `relight install --resolution`, not in the game's own options.
- A HUD that a mod's own layout files replace has not been tried.

Please do report a HUD part that is out of place, cut in two, or jumps back after a load. Attach a screenshot of
the whole screen and the zip from `relight report`; `relight.log` has a `hud` line for each part it moved or
stretched.
