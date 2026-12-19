# Guides for your graphics card

There are three guides for Relight 1.2.0, one for each family of graphics cards. Each goes from the download to
a checked install in the same nine sections: get the files, install, play and verify, change a setting, your
card, if something goes wrong, reading the log, report a bug, undo. Only section 5, "Your card", and a few lines
of the troubleshooting differ.

| Your graphics card | Guide | As a page |
|---|---|---|
| Intel: Arc, and older Intel graphics (Iris Xe, UHD Graphics) | [intel.md](intel.md) | [intel.html](intel.html) |
| AMD Radeon | [amd.md](amd.md) | [amd.html](amd.html) |
| NVIDIA GeForce | [nvidia.md](nvidia.md) | [nvidia.html](nvidia.html) |

The Markdown and the HTML version of a guide say the same. The HTML pages have tick boxes for the steps and a
copy button for each command. They are single files that load nothing from the internet, so they work offline.
They are in the release zip too, `relight-1.2.0-win-x64.zip`, in the folder `guides`. Open one with a
double-click; the ticks are remembered in that browser.

## Which card do I have?

```
.\relight doctor
```

The line "Graphics card" names the cards the PC has. `doctor` changes nothing and can be run before anything is
installed.

## Two graphics cards

Many laptops have two: an integrated chip (Intel or AMD) and a second one (NVIDIA or AMD). **Follow the guide of
the card the game runs on.** Windows may run this old game on the integrated chip. To choose: Settings, System,
Display, Graphics, add `swkotor.exe`, and pick "High performance" for the second chip. Everything except section
5 is the same in the three guides, so you lose nothing if you started with the other one.

## What has been tested, and where

| | Tested by us |
|---|---|
| Intel Arc | **Yes, on one real PC**: a laptop, Intel driver 32.0.101.8991, Windows 11, the Steam game, December 2026, at 1920x1080, 1920x1200, 2560x1440 and 3840x2160. No crash; the graphics fix with Relight's workaround for Intel's driver; widescreen; the HUD pinned; saving and loading (also an old Steam Cloud save); combat; dialogue; `verify` and `doctor` green; our five self-tests (a developer tool, not part of a release) pass. These tests used the test builds up to 1.0.0-rc.11 |
| The code of 1.0.0 (loader version 10; the test build 1.0.0-rc.11) | **Yes, on that PC** (2026-12-15), at 2560x1440 and 1920x1200: uninstall, install, a fight, saving and loading; `verify` and `doctor` green; a report made |
| The loader of 1.1.0 (loader version 12; the test build 1.1.0-rc.2) | **Yes, on that PC** (2026-12-17): install, widescreen and the HUD at two sizes, a fight, saving and loading, the save fix observing, the crash guard, uninstall. The first start after the install stayed black once ([known issues](../known-issues.md#movies-are-black-with-widescreen)) |
| The loader of 1.2.0 (loader version 13; the test build 1.2.0-rc.1) | **Yes, on that PC** (2026-12-18): an update over 1.1.0, a fresh install, widescreen and the HUD with a save, the save fix observing, the crash guard, the legacy console, `doctor` as administrator, the crash-dump steps, the self-test kit, uninstall. No black start. The released 1.2.0 zip ran on the same PC afterwards |
| Older Intel graphics (not Arc) | Not yet |
| AMD Radeon | Not yet |
| NVIDIA GeForce | Not yet |
| Windows 10 | Not yet |
| The sizes 1600x900, 1680x1050 and 2560x1600 | Yes, on the Intel Arc PC, with the 1.1.0 test build 1.1.0-rc.1 (2026-12-16) |
| The experimental save fix in the real game | Yes, on the Intel Arc PC, with the 1.1.0 test build 1.1.0-rc.1 (2026-12-16) |
| Starting `swkotor.exe` without Steam | Yes, on the Intel Arc PC, with the 1.1.0 test build 1.1.0-rc.1 (2026-12-16) |
| Other mods next to Relight | Not yet |

So the AMD and NVIDIA guides say plainly that we have not tested them. Your report is how they get tested, even
when everything works: section 8 of each guide says what to send and where. The full list of limits is in
[known issues](../known-issues.md#known-limits-of-120).

On VirusTotal, on 2026-12-15, no antivirus engine flagged the files of the last test build, 1.0.0-rc.11 (the code
of 1.0.0, with the same loader). An earlier test build's loader was flagged by three, and the loader of the test
build 1.1.0-rc.1 by one. None flagged the loader of 1.1.0 (version 12) on 2026-12-17: 0 of 69. No engine flagged the `relight.exe` and the zip of 1.1.0 either (2026-12-17). On 2026-12-18 no engine flagged the files of 1.2.0: the loader (version 13), `relight.exe` and the zip (exact engine counts were not recorded). Each release's numbers are in its notes on GitHub. Each guide says so in section 1, and the full account is in
[security.md](../security.md#what-antivirus-scanners-say-about-relight).

## For maintainers

Each guide has one source, `src/<card>.md`. `eng/guides.ps1` builds both `<card>.md` (plain Markdown) and
`<card>.html` from it. The page is `src/head.html` (the style sheet), the body made from the source, and
`src/tail.html` (the script), with the page title, the accent colour and the key the ticks are stored under set
per guide. The built files are committed, and `eng/pack.ps1` copies the pages into the tool zip. **Change the
source, never a built file**: the check below fails on a built file that is not what its source builds.

```
pwsh eng/guides.ps1          build the six files
pwsh eng/guides.ps1 -Check   exit 1 when a built file is stale (part of eng/check.ps1 and eng/docs-check.ps1)
pwsh eng/guides-test.ps1     the converter's own tests (part of eng/check.ps1)
```

The source is Markdown with a few conventions for what Markdown lacks:

| In the source | On the page | In the Markdown |
|---|---|---|
| `# Title`, then a paragraph starting `{sub}` | The tagline and the line under it (the name and the card's badge come from the builder) | The title; the `{sub}` paragraph is left out |
| A paragraph starting `{md}` | Left out | The paragraph, without the mark |
| A paragraph starting `{foot}` | The foot line | Left out |
| `## 3. Title {#id nav="3 Label"}` | A section with the anchor `id` and the number badge 3; `3 Label` in the navigation | `## 3. Title` |
| A table whose first column is `#` | A step table: a tick box for each row (the step's number, like 3.1, in the first cell) | The table as it is |
| Any other table | A reference table | The table as it is |
| Double backticks around a command, in a table cell | A command box with a copy button | Inline code |
| A fenced block | One command box for each line | The block as it is |
| A quote whose first line is `> [!NOTE]`, `> [!WARN]` or `> [!STOP]` | A note, warning or stop box | A plain quote, without that line |
| A quote without such a line | A quotation | The same |
| A paragraph that is only an HTML comment | Kept (a placeholder to fill in later) | Kept |

Inline there is `code`, `**bold**` and Markdown's links (the text in square brackets, then the address in round
ones). A link is written as seen from `docs/guides`, where the built files are. Everything else is text, and `<`,
`>` and `&` are escaped on the page. A mistake in a source (a section without its anchor, an unknown box, a row
with a cell missing) stops the build with a sentence that says what is wrong.
