# Getting help

Relight is a free tool made in spare time. There is no guaranteed answer and no promised response time, but a clear
report usually gets one.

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

If the game will not start at all, `relight uninstall` puts everything back. If even that is not possible, by
hand in the game folder: delete `binkw32.dll`, rename `relight_bink.dll` (the game's own file) to `binkw32.dll`, and
delete the `relight` folder. With no `relight_bink.dll` there, use Steam > the game > Properties > Installed Files >
"Verify integrity of game files".

## What to attach

Run `relight report`. It makes one zip with the loader's and the graphics fix's logs, Relight's own record and logs,
and what `relight status`, `relight doctor` and `relight verify` print. Your user name, home folder and PC name are
replaced by `<user>`, `<home>` and `<pc>`. Open the zip and look inside before you attach it: you decide what leaves
your PC. Relight never sends anything anywhere by itself.

Also tell us what `relight --version` prints, your graphics chip and driver version, your Windows version, and what
you did, step by step.

Never attach game files, and never the game's exe. A Windows crash dump holds the game's memory and may hold your
user name, so never attach one to a public issue: say that you have it, and send it only when a maintainer asks.
The guide for your graphics card says how to make the report and, for a crash nobody can explain, a dump:
[Intel](docs/guides/intel.md#8-report-a-bug), [AMD](docs/guides/amd.md#8-report-a-bug),
[NVIDIA](docs/guides/nvidia.md#8-report-a-bug).

## If an antivirus program flags or removes a file

The loader, `binkw32.dll` in the game folder, is a small unsigned DLL that changes the game's code in memory, and a
scanner that judges a file by its shape may question it. If it is removed, the game does not start; how to bring it
back is in [known issues](docs/known-issues.md#antivirus-programs-and-smart-app-control). Relight never asks you to
switch protection off or to add an exclusion.

Please tell us in an issue with "false positive" in its title: the product's name and version, the exact label it
gave (for example `Trojan:Win32/Wacatac.B!ml`), the file it named, and what `relight --version` prints. Don't attach
the flagged file. Every scan so far, and how to check the file yourself:
[docs/security.md](docs/security.md#what-antivirus-scanners-say-about-relight).

## The HUD at widescreen

These are known limits, not faults to report:

- Menus, the HUD and text keep their original pixel size: small, and tiny at 3840x2160. On a 4K screen, play at
  1920x1080 ([known issues](docs/known-issues.md#the-interface-is-small-at-3840x2160)).
- Relight has no interface scaling ([why](docs/known-issues.md#interface-scaling-is-removed-110)).
- Change the screen size with `relight install --resolution`, not in the game's own options.
- A HUD that a mod's own layout files replace has not been tried.

Please do report a HUD part that is out of place, cut in two, or jumps back after a load. Attach a screenshot of the
whole screen and the zip from `relight report`. Issues about the HUD carry the label `hud`.

## What has been tried

Relight has run on one real PC, a laptop with Intel Arc graphics, Windows 11 and the Steam game, and not yet on AMD
or NVIDIA graphics ([what ran where](docs/testing.md#what-was-tested-where)). A report from another PC is welcome,
even when everything works: post it in Discussions, with your graphics chip and driver version.
What 1.3.0 does not do is listed in [the known limits](docs/known-issues.md#known-limits-of-130).

## What is out of scope

| Not supported | Why |
|---|---|
| Other games, including Knights of the Old Republic II | Relight knows one game, by the fingerprint of its exe, and refuses anything else |
| The GOG, retail disc or any other non-Steam copy | Not supported in version 1. The tool refuses an exe it cannot identify, and this cannot be switched off |
| Pirated or cracked copies | Never. Reports about them are closed |
| macOS, Linux, Proton, Steam Deck | Version 1 is for Windows 10 and 11 |
| Faults inside K1 Modern Driver Compatibility itself | That is Synchro's project ([CREDITS.md](CREDITS.md)). If you are not sure where a fault lies, report it here first |
