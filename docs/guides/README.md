# Guides for your graphics card

Three guides for Relight 1.0.0, one for each family of graphics cards. Each goes from the download to a
checked install in the same ten sections: get the files, the self-test, install, play and verify, change a
setting, your card, if something goes wrong, reading the log, report a bug, undo. Only section 6, "Your
card", and a few lines of the troubleshooting differ.

| Your graphics card | Guide | As a page |
|---|---|---|
| Intel: Arc, and older Intel graphics (Iris Xe, UHD Graphics) | [intel.md](intel.md) | [intel.html](intel.html) |
| AMD Radeon | [amd.md](amd.md) | [amd.html](amd.html) |
| NVIDIA GeForce | [nvidia.md](nvidia.md) | [nvidia.html](nvidia.html) |

The Markdown and the HTML version of a guide say the same. The HTML pages have tick boxes for the steps and
a copy button for each command. They are single files that load nothing from the internet, so they work
offline. **They are in the release zip too**: `relight-1.0.0-win-x64.zip`, folder `guides`. Open one with a
double-click; the ticks are remembered in that browser.

## Which card do I have?

```
.\relight doctor
```

The line "Graphics card" names the cards the PC has. It changes nothing and can be run before anything is
installed.

## Two graphics cards

Many laptops have two: an integrated chip (Intel or AMD) and a second one (NVIDIA or AMD). **Follow the
guide of the card the game runs on.** Windows may run this old game on the integrated chip. To choose:
Settings, System, Display, Graphics, add `swkotor.exe`, and pick "High performance" for the second chip.
Everything except section 6 is the same in the three guides, so you lose nothing if you started with the
other one.

## What has been tested, and where

| | Tested by the project |
|---|---|
| Intel Arc | **Yes, on one real PC**: a laptop, Intel driver 32.0.101.8991, Windows 11, the Steam game, December 2026, at 1920x1080, 1920x1200, 2560x1440 and 3840x2160. No crash; the graphics fix with Relight's workaround for Intel's driver; widescreen; the HUD pinned; saving and loading (also an old Steam Cloud save); combat; dialogue; `verify` and `doctor` green; the five self-tests pass |
| Older Intel graphics (not Arc) | Not yet |
| AMD Radeon | Not yet |
| NVIDIA GeForce | Not yet |
| Windows 10 | Not yet |
| The sizes 1600x900, 1680x1050 and 2560x1600 | Not yet |
| The experimental save fix in the real game | Not yet |
| Starting `swkotor.exe` without Steam | Not yet |
| Other mods next to Relight | Not yet |

So the AMD and NVIDIA guides say plainly that they are untested by the project. Your report is how they get
tested, also when everything works: section 9 of each guide says what to send and where. The full list of
limits is in [known issues](../known-issues.md#known-limits-of-100).

## For maintainers

The pages are built by `eng/guides.ps1` from `src/head.html` (the style sheet), `src/<card>.html` (the
body) and `src/tail.html` (the script). The builder sets the page title, the accent colour and the key the
ticks are stored under. The built pages are committed, and `eng/pack.ps1` copies them into the tool zip.

```
pwsh eng/guides.ps1          build the three pages
pwsh eng/guides.ps1 -Check   exit 1 when a page is not what its sources build (part of eng/docs-check.ps1)
```

The Markdown guides are kept by hand beside the bodies: change both together.
