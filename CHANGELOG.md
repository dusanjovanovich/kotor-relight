# Changelog

All notable changes to Relight are written here, in the style of
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow
[Semantic Versioning](https://semver.org/). Before 1.0, anything may change between versions.

1.0.0 is the first published version. Everything before it was a local development step: the candidates
1.0.0-rc.1 to 1.0.0-rc.11 and the 0.x versions were never published, and their tags were never pushed. They are
kept below as [development history](#development-history-local-candidates-never-published).

## [Unreleased]

Nothing changes in the tool. For contributors: the pre-push guard and its gitleaks are now copies in the clone's
`.git/hooks`. Existing clones run `pwsh eng/install-hooks.ps1` once.

## [1.3.0] - 2026-12-22

A small release: loader 14, which never leaves a page of the game's code with fewer rights than it had, and fixes for
rare cases of the tool. Built, and checked by unit tests on a simulated PC and on made-up memory. Its loader, version
14, passed all 64 stand-in scenarios in CI on 2026-12-22, and a check on one real PC (an Intel Arc laptop, Windows 11)
with the test build 1.3.0-rc.1 the same day ([testing](docs/testing.md#the-pc-check-of-loader-14)): an update over 1.2.0,
widescreen and the HUD with a save, the save fix observing, the crash guard, an uninstall, a fresh install and
Steam's file check. Every part went as written. Not yet tried on AMD or NVIDIA graphics.

### Fixed

- **Loader 14 never takes write away from a page of the game's code.** After writing a patch, the loader puts each
  page's protection back. When Windows refused that, loader 13 asked for "read and execute" instead, which took
  write away from a page that had it, and the game could then crash on its next write there. Loader 14 asks once;
  if Windows refuses, the page stays writable and the log says so (`code page ... it stays writable`), as loader
  13 already did when both requests were refused. In the real game the loader patches a page only once Steam has
  made it executable ("read and execute"), so there the two loaders differ only for a page that was writable, as
  when a group that failed is put back while Steam is still unwrapping it. Checked by host tests on the
  build machine and in the stand-in game in CI; Windows was never seen to refuse this in the real game.
- The release zip's licence file no longer lists `Microsoft.NET.ILLink.Tasks`, a package used only for the build.
- `uninstall --forget-record` no longer looks at a network path named in a record it does not believe. A game path
  or target such as `\\host\share\swkotor.exe` made it ask Windows whether that folder exists, which opens a
  connection to that computer and may send the user's Windows credentials. Such a path is now left alone and not
  named. Found by a safety review on 2026-12-19; checked by unit tests on a simulated PC.
- When Windows names no local application data folder for the user (a missing or unreadable profile folder), Relight
  no longer keeps its records in a `Relight` folder under wherever it was started. It stops with advice instead:
  sign in with a working profile, or set `RELIGHT_HOME`. Seen 2026-12-19 on the development Mac; checked by unit
  tests.
- `verify` no longer says that a change "is in" when the loader took it out again after a failed write and Windows
  refused a page its protection during that. Checked by unit tests.
- The steps for taking Relight out by hand (README, SUPPORT, the guides) no longer depend on Steam's file check:
  rename the kept `relight_bink.dll` back to `binkw32.dll`.

### For developers

- The stand-in suite has 64 scenarios (five new): a code page whose protection cannot be put back, a write that
  fails part-way through a group and is rolled back, a log whose very first line fails, and the copy of the last
  start's log (`relight.died.log`) that cannot be made or fails part-way. Two limits in
  [testing](docs/testing.md#not-yet-verified) are gone with them.
- The docs were read against the code, and about forty statements corrected, among them what `--purge` leaves, where
  `report` writes without a Desktop folder, and how long the start gate can hold the game (twelve seconds at most, not
  three).
- `eng/screens.ps1` fails when a screenshot's command has scrolled off the top, as the uninstall one's had in 1.2.0.

## [1.3.0-rc.1] - 2026-12-22

The release candidate of 1.3.0, made as a draft pre-release (never published) to rehearse the release and for the
check on a real PC; it is not a release. Everything in it is listed under 1.3.0.

## [1.2.0] - 2026-12-18

Evidence is kept: the logs of a start that went wrong survive an uninstall and the next start, and `verify` and
`report` read Windows' own "not responding" records. The release follows the black first start of 2026-12-17, whose
logs were lost to an uninstall. Built, and checked by unit tests on a simulated PC and on made-up memory. Its loader,
version 13, passed all 59 stand-in scenarios in CI on 2026-12-18, and the same day a check on one real PC (an Intel
Arc laptop, Windows 11) with the test build 1.2.0-rc.1 ([testing](docs/testing.md#the-pc-check-of-loader-13)): an
update over 1.1.0, a fresh install, widescreen and the HUD with a save, the save fix observing, the crash guard, the
legacy console, `doctor` as administrator, `first-test.ps1` under Windows PowerShell 5.1, the crash-dump steps and
an uninstall keeping the logs. Every part went as written. Not yet tried on AMD or NVIDIA graphics.

### Added

- **The logs of a start that went wrong are kept.** `uninstall`, `restore` and `--forget-record` no longer delete
  the game's logs (`relight.log`, the previous logs, `relight.died.log`, the graphics fix's `K1DriverCompat.log`):
  they are copied into Relight's data folder, under `games\<id>\kept-logs\<time>\`, checked, and only then
  deleted from the game folder. The newest three sets are kept; a log over 1 MiB is kept by its end. `--purge`
  still deletes everything. A copy that fails falls back to the old deletion, and the output says so.
- **Loader 13 keeps the log of a start that died.** On the start its crash guard skips, it first copies the log of
  the start that died to `relight\relight.died.log` (at most its first MiB), so the next start no longer wipes out
  the evidence. `relight report` includes it.
- **Windows' "not responding" records.** `verify` and `report` now read Windows' "Application Hang" record of the
  game: "Windows recorded the game as not responding at HH:MM and it was closed, N s after its start", with advice.
  A hang is never counted as a crash. Windows' `AppHang_` report folders go into `relight report`, names replaced.
- Loader 13 writes the times of its start (`k1dc t=`, `gate t=`, and `alive t=` every 5 s until `healthy`), so a
  kept log shows how far a start got.

### Changed

- A crash or hang Windows recorded before the last start that ended well is in the past also when that start was
  closed in an orderly way after ten seconds, before `healthy`, once the game's own code ran; heap damage with the
  save fix on stays a warning (seen in the check of 1.2.0-rc.1: a hang of the day
  before stayed a warning after normal starts). The advice for a hang no longer says the next start loses its logs.
- After a start that died, `verify` says the graphics fix's log is still that start's and asks for
  `relight report` at once.
- `install` stops, with nothing changed, when a compatibility setting it carries is changed by another program
  while its question is open.
- `uninstall --forget-record` also takes off the high-DPI compatibility flag of an install whose record can no longer
  be read (a junction deleted since), but only where the value holds exactly what that install left.
- A registry key closed to the user now ends in "blocked" with advice, not in a fault (exit code 70).
- `verify` warns, with advice, when the loader's log says a code page was left writable.
- **Loader version 13** (52,224 bytes, the same 19 imports): the log copy and the time lines above, and the result
  of its fallback protection call is checked and logged.
- The docs' advice for a black screen is in order: Alt-Tab, then Win+Ctrl+Shift+B, then `relight report` before
  the next start ([known issues](docs/known-issues.md#movies-are-black-with-widescreen)).

### For developers

- Harden-Runner blocks every connection not on its job's list on the Linux jobs of all workflows, the release's
  `publish` job included; the Windows and macOS jobs record only (block mode is offered on Linux only).
- The bill of materials is attested with `actions/attest` (the deprecated `attest-sbom` is gone).
- Dependabot can open NuGet pull requests again; NuGet major versions are ignored (the packages follow .NET 10).
- CI also runs `first-test.ps1`'s tests under Windows PowerShell 5.1, the guides' crash-dump steps, and checks that
  no lock file changed. The docs check fails when a user-facing page names an older release.
- The update from 1.1.0, and the uninstall back to a byte-identical PC, are tested end to end; real junctions are
  tested on CI's Windows machine. The stand-in suite has 59 scenarios.
- NuGet packages must carry nuget.org's repository signature (`nuget.config`); the package age check fails in CI
  when nuget.org cannot be asked. The pinned tools (gitleaks, actionlint, zizmor) are hashed again at every use,
  and a copy on PATH counts only in CI. A `Brewfile` lists what a Mac needs, and `pwsh eng/mac.ps1` says what is
  missing. Existing clones run `pwsh eng/tools.ps1 -Name gitleaks,actionlint,zizmor` once.

## [1.2.0-rc.1] - 2026-12-18

The release candidate of 1.2.0, made as a draft pre-release (never published) to rehearse the release and for the
check on a real PC; it is not a release. Everything in it is listed under 1.2.0, which adds only the change to past crash records
above.

## [1.1.0] - 2026-12-17

Interface scaling is gone for good, and there are fixes for less common set-ups: a game folder reached by two
names, an old console without colours, compatibility settings stored in an unusual way. 1.1.0 is the first release
made since the repository became public, and the first with a build attestation. Built, and checked by unit tests
on a simulated PC and on made-up memory. Its loader, version 12, is loader 11 of the test build 1.1.0-rc.1 without
the interface scaler and with one more check. It passed all 54 stand-in scenarios in CI on 2026-12-17, and the same
day a check on one real PC (an Intel Arc laptop, Windows 11) with the test build 1.1.0-rc.2
([testing](docs/testing.md#the-pc-check-of-loader-12)): install, widescreen and the HUD at two sizes, a fight,
saving and loading, the save fix observing, the crash guard and a start without Steam, uninstall. Every part
passed. Once, the first start after the install stayed black, and the crash guard ran the next start without
Relight's changes, as designed ([known issues](docs/known-issues.md#movies-are-black-with-widescreen)). The longer
walk on that PC was of 1.1.0-rc.1 (2026-12-16; [testing](docs/testing.md#what-was-tested-where)): the save
fix (observe, then on), all seven widescreen sizes, a start without Steam, the self-test kit and the rest of the walk
behaved as written, and its interface scaling experiment failed. Not yet tried on AMD or NVIDIA graphics.

### Removed

- **Interface scaling.** `--ui-scale` (hidden and refused in 1.0.0, an experiment in the candidate 1.1.0-rc.1) is
  now an unknown option: exit code 2, nothing changed. Its first run in the real game (1.1.0-rc.1) stopped at the
  first panel and left clicks landing beside the buttons; panels and fonts could not be scaled consistently from
  outside the game ([ADR 0020](docs/adr/0020-interface-scaling-removed.md), which supersedes
  [ADR 0019](docs/adr/0019-interface-scaling-from-a-census.md)). Scaling never shipped in a release.
- The "Interface" row of `relight status`.
- `eng/gui-census.py` and the loader's list of the game's panels (for developers).

### Changed

- **`--json` is `schemaVersion` 2** (breaking, for scripts that read it): `relight.interfaceScale` is removed, and
  `relight.lastRun.interface` keeps only `switchedOff` and `problem` ([json.md](docs/json.md#schema-version-2-110)).
- **Loader version 12**, the `binkw32.dll` Relight puts into the game folder (50,176 bytes, the same 19 imports):
  no interface scaler, no observe of the interface, no font, row or line-breaker groups; it ignores `ui=`,
  `uifonts=` and `uirows=` in `relight.cfg`. The HUD pinning and every one of its log lines are as before. It also stops, with nothing applied, when its log stops taking
  lines at the `applying` line (a full disk), so the next start's crash guard is never blind to a start that
  changed the game.
- An earlier version's interface settings in `relight.cfg` (the `ui` line of 1.0.0-rc.8; `ui`, `uifonts` and
  `uirows` of 1.1.0-rc.1) show as a note in `status`, not as damage: loader 12 ignores them. A plain `install`
  takes them out, puts in loader 12 and resets the crash guard. A log of loader 11 is still read: a start that died
  with its scaler in still counts, and `verify`'s advice names `relight install`.
- The self-test kit (for developers) has five tests again; `eng/loader-run.ps1` has 54 scenarios, two of them
  rewritten to prove the update from 1.1.0-rc.1, and six for refusal paths no scenario had reached: the log that
  breaks after `applying`, import pages that cannot be put back, and four reasons for "not the Steam game". The
  six need a fault only a test build or the stand-in can make. All 54 passed in CI on 2026-12-17.
- The HUD pinning moves a HUD whole or puts it back: when a control changes while the HUD is being moved, or the
  game's function misbehaves, the controls already moved are put back, and the log says why and at which control
  it stopped.
- The workaround for Intel's driver refuses a graphics-fix import slot that is not at a multiple of four.
- `relight.exe` carries .NET runtime 10.0.16 (Microsoft's security release of 2026-12-08; 1.0.0 carried 10.0.15).
  Relight has no network code, so most of its fixes never reached it; two concern reading JSON.

### Fixed

- The three graphics-card guides showed "[!NOTE]" as text at the start of their antivirus box; it is a note box
  again.
- A `binkw32.dll` that forwards only an export without a name is now taken for another mod's loader, not for the
  game's own library; one whose export table claims more functions than the file holds is not read.
- `first-test.ps1` refuses a folder given by an 8.3 short name (`C:\PROGRA~2`), which it cannot compare as text.
- A game folder reached by two names (a junction left after Steam was moved, a symbolic link) is one game: it no
  longer appears in two libraries (which made `install` refuse), and it has one record in Relight's data, found
  through either name. A record an earlier version made under one of the names is found through that same name:
  give the same `--game-dir` as then. Two records for one folder are refused with advice, not one picked. Checked by
  unit tests on a simulated PC; the test with a real junction ran in CI on Windows (2026-12-17).
- On a Windows console, Relight now switches escape codes on itself before it writes colour, and puts the console's
  mode back when it ends. A console that cannot switch them on (the legacy console, "Use legacy console") gets plain
  text instead of raw escape codes. Checked by unit tests on a simulated PC; the Windows adapter's test ran in CI on
  Windows (2026-12-17).
- Windows' per-user compatibility settings for the game, when stored as another kind of registry value than plain
  text, are no longer read as absent: `install` refuses with advice instead of writing over them, `doctor` and
  `verify` warn, and `uninstall` leaves them as they are. Checked by unit tests on a simulated PC; the Windows
  adapter's test ran in CI on Windows (2026-12-17).

### Corrected

- The 1.0.0 notes said the Windows stand-in suite and the project's workflows had never run. Both had run before
  the release was built: the 41 stand-in scenarios passed in CI on GitHub's Windows machine on 2026-12-15, and the
  release itself was built by the release workflow. Published release notes cannot be changed, so the correction
  is here.

## [1.0.0] - 2026-12-15

The first release of Relight.

Relight is a small, portable command-line tool for the Steam version of *Star Wars: Knights of the Old Republic*
(KOTOR 1, 2003) on Windows 10 and 11. It shows a plan and asks before it changes anything, records every change,
never edits the game's exe on disk, needs no administrator rights and no network, and one command
(`relight uninstall`) puts everything back.

### What it does

- **The graphics fix.** It installs Synchro's K1 Modern Driver Compatibility 2.0.1 for current Intel and AMD
  drivers (lighting, fog, reflections, grass). The file is shipped unmodified and loaded only when its SHA-256 is
  the pinned one. Relight adds a workaround for Intel's OpenGL driver, which crashed with the fix otherwise.
- **Four crash guards** by VexFlint, for known crashes in the game's memory handling. They are applied in memory,
  only where the game's original bytes are exactly as expected.
- **Widescreen**, with `--resolution`: 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 or
  3840x2160, at a refresh rate the screen offers.
- **The HUD pinned to the screen's edges** at widescreen, at its original size. `--hud original` leaves the HUD
  as the game lays it out.
- **A guard against its own mistakes.** A start that dies in its first half minute makes the next start run
  without Relight's changes. Two in a row switch them off until `relight install` is run.
- **Checks and reports.** `relight doctor` (nineteen checks, changes nothing), `relight verify` (what happened at
  the last game start, and what Windows recorded if the game crashed), `relight run`, and `relight report` (one
  zip for a bug report, with the user's and the PC's names replaced; nothing is sent).
- **Experimental, off by default:** the save fix (`--save-fix observe`, later `on`), for the memory the game
  loses each time it saves. It has never been applied in the real game, and it can damage saves if it is wrong
  for this game.

### What was tested on a real PC

Everything below was seen on one PC: a laptop with Intel Arc graphics (Intel driver 32.0.101.8991), Windows 11,
the Steam game. Each test used a local candidate of this version. The last candidate, 1.0.0-rc.11, is the code of
1.0.0: the same loader (version 10), and no change to the tool's code since.

- **1.0.0-rc.8 (2026-12-14):** no start crashed. The start gate was reached and the four crash guards went in on
  every start. The graphics fix ran with its lighting and with Relight's workaround for Intel's driver: 67
  programs for each drawing context were handed over with a zero byte at the end, none without. Widescreen worked
  at 1920x1080, 1920x1200 and 3840x2160. Saving and loading worked, also with an old save from Steam Cloud. High
  graphics settings worked.
- **1.0.0-rc.9 (2026-12-14):** the HUD was pinned (67 elements moved) at 1920x1080, 1920x1200 and 2560x1440.
  Combat, dialogue, saving and loading worked. `relight verify` and `relight doctor` were fully green. The
  self-test kit passed (five PASS). One flaw: the largest circle of the combat queue was empty, because its icon
  had been moved to the right edge of the screen. The three-column HUD rule of 1.0.0 answers it.
- **1.0.0-rc.10 (2026-12-15):** at 2560x1440 and 1920x1200. With the new HUD rule (three columns) the
  combat queue sat together in the middle of the bottom row, its icon in its circle, and everything else worked
  as with 1.0.0-rc.9. Its loader was version 9.
- **1.0.0-rc.11 (2026-12-15), loader version 10:** `relight uninstall`, and then `relight status` named the
  video library as the game's own. That recognition, by the library's export table, ran on a real PC for the
  first time. Then install and play at 2560x1440 and at 1920x1200: a fight (the combat queue whole in the
  middle, the target arrows at the screen's edges), saving and loading. `relight verify` and `relight doctor`
  were green, and `relight report` wrote its zip.

Also checked, on the development machine, against the real game's code as the PC's crash dumps hold it
(unpacked): all 33 places Relight can patch hold exactly the bytes Relight expects; the start gate's functions
and the graphics fix's `GetProcAddress` slot are found by Relight's import reader; and the game's video library
exports exactly the 85 functions Relight's loader forwards.

Not tried: AMD and NVIDIA graphics; Intel graphics other than that one Arc chip and driver; Windows 10; the
sizes 1600x900, 1680x1050 and 2560x1600; the save fix in the real game; a direct start of `swkotor.exe` without
Steam; other mods next to Relight; the crash-dump steps of the guides. The Windows stand-in suite
(`eng/loader-run.ps1`, 41 scenarios) has never run, so the loader's refusals that play cannot trigger are
tested on the build machine only. The project's workflows have never run. The self-test kit, which uses the
same stand-in programs in five tests, has run (with 1.0.0-rc.9); it is a developer tool and not part of this
release. Each open point, and how it will be verified:
[Not yet verified](https://github.com/dusanjovanovich/kotor-relight/blob/v1.0.0/docs/testing.md#not-yet-verified).

### What antivirus scanners say

On 2026-12-15 the files of the last candidate, 1.0.0-rc.11 (the code of 1.0.0; the same loader), were uploaded to
VirusTotal, one by one. `relight.exe`: flagged by 0 of 67 engines. The loader `binkw32.dll` (version 10, SHA-256
starting `ad365f6a`, the value in `native/LOADER.lock`): flagged by 0 of 69.

The loader of an earlier candidate (version 9, without version information) was flagged by 3 of 69 engines:
Microsoft, Symantec and Cynet, with labels from machine-learning models, which judge a file by its shape.
Loader version 10 (version information and hardening) was not flagged; which change made the difference is not
known. No false-positive report was sent.

A scanner's verdict can change with its next update. The loader is a small unsigned DLL that stands in for the
game's video library, loads the graphics fix and changes the game's code in memory, and malware does the same
things. Microsoft Defender did not block the installed loader on the tested PC in any test. If an antivirus program removes or blocks `binkw32.dll`, the game does not start until the file is
back: restore or allow the file and run `relight install`, or run `relight uninstall`, or use Steam's "Verify
integrity of game files". Then tell the project the product's name and the exact label it gave. The self-test
kit is not part of a release, because scanners flag its stand-in game by heuristics (16 of 69 engines). How to
check the loader against its published SHA-256, and the full account:
[What antivirus scanners say about Relight](https://github.com/dusanjovanovich/kotor-relight/blob/v1.0.0/docs/security.md#what-antivirus-scanners-say-about-relight).

### Known limits

The full list, with what to do about each, is in
[Known limits of 1.0.0](https://github.com/dusanjovanovich/kotor-relight/blob/v1.0.0/docs/known-issues.md#known-limits-of-100).
The main ones:

- The Steam version only, with the English 1.03 executable. Relight refuses any other exe.
- Menus and text keep their original size: small at 1920x1080 and tiny at 3840x2160. Interface scaling
  (`--ui-scale`) is retired for 1.0. On a 4K screen, play at 1920x1080 (the screen enlarges it exactly twice) or
  at 2560x1440.
- The crash guard counts only a start that dies in its first half minute. For the HUD pinning alone it also
  sees a game that ends within five seconds of the HUD's first change.
- Relight is not code-signed. SmartScreen asks on the first run, and Smart App Control may block it. An
  antivirus program may flag the loader (above).
- The release has three files: `relight-1.0.0-win-x64.zip` (the tool, with the guides for each graphics card
  in its folder `guides`), `SHA256SUMS.txt` and the bill of materials `relight-1.0.0.spdx.json`. It has
  checksums and no build attestation: the repository is private at first, and attestations come with the first
  release after it is public.
- Eight limits of the design itself were weighed and left as they are. They are listed in plain words under
  [Design limits](https://github.com/dusanjovanovich/kotor-relight/blob/v1.0.0/docs/known-issues.md#design-limits).

### Changes since the local candidates

1.0.0 is the first published version, so there is no earlier release to compare it with. What changed between
the local candidates 1.0.0-rc.9 and 1.0.0-rc.11 is in the
[development history](https://github.com/dusanjovanovich/kotor-relight/blob/v1.0.0/CHANGELOG.md#100-rc10-and-100-rc11---2026-12-15).

## Development history (local candidates, never published)

The local candidates before 1.0.0, in short. They were built on the development Mac and never published; their
local tags are never pushed. The full notes of each are in this file at the tag
[`v1.0.0`](https://github.com/dusanjovanovich/kotor-relight/blob/v1.0.0/CHANGELOG.md). A line such as "not yet run on
a real PC" describes that day, not 1.0.0. What each PC test found is in [docs/testing.md](docs/testing.md#what-was-tested-where).

### 1.0.0-rc.10 and 1.0.0-rc.11 - 2026-12-15

The HUD's three-column rule (the combat queue whole in the middle), loader 10 with version information, a
release of three files without the self-test kit and the diagnostic loader, the guides built from one source
each, and the fixes from the reviews before 1.0.0. 1.0.0-rc.11 is the code of 1.0.0.

### 1.0.0-rc.9 - 2026-12-14

The HUD pinned to the screen's edges at widescreen (ADR 0018), the graphics fix on by default on Intel Arc with
the workaround for Intel's driver, and `--ui-scale` retired. Answers what the PC test of 1.0.0-rc.8 showed.

### 1.0.0-rc.8 - 2026-12-14

A workaround for the crash of Intel's OpenGL driver with the graphics fix: the loader hands each shader program
over with a zero byte at its end, as the driver expects. Self-test 5 tests it.

### 1.0.0-rc.7 - 2026-12-14

The crash round after the PC test of 1.0.0-rc.5: the loader waits until Steam has unpacked the game before it
patches, the crash guard, `run`, `verify` and `report` notice a start that dies within seconds, and four more
widescreen sizes.

### 1.0.0-rc.6 - 2026-12-14

Refusals for situations other mods ran into (an elevated run, old compatibility modes, links where Relight's
folders should be), a security audit and its fixes, the public docs and a hardened release pipeline.

### 1.0.0-rc.5 - 2026-12-13

The two blockers of the first PC test: the loader forwards exactly the 85 functions of the game's own
`binkw32.dll`, and `first-test.ps1` no longer starts the copy of the game.

### 1.0.0-rc.4 - 2026-12-13

The start screen in blue with a new emblem. Nothing else changed.

### 1.0.0-rc.3 - 2026-12-13

`relight run --resolution`, the `doctor` checks for VirtualStore and the Fault Tolerant Heap, the save fix `on`
refused without a clean observe log, and many fixes to install, uninstall, restore and `report` on unusual PCs.

### 1.0.0-rc.2 - 2026-12-13

The experimental save fix (`--save-fix observe|on|off`), `relight run`, Windows' crash record in `verify`,
`--forget-record`, exit code 70 with a crash file, `first-test.ps1`, and bugs found by hunting through the whole
code. Not yet run on a real PC.

### 1.0.0-rc.1 - 2026-12-13

The first candidate for a test on a real PC: `relight report`, `--purge`, `about`, the start screen, the user
guide, `SHA256SUMS.txt` and the loader lock. Not yet run on a real PC.

### 0.3.0 - 2026-12-13

A first, experimental interface scaler (`--ui-scale`), later removed. Not run on a real game.

### 0.2.0 - 2026-12-12

Widescreen at 1920x1080, 1920x1200 and 3840x2160, the start gate and the crash guard. Not run on a real game.

### 0.1.0 - 2026-12-12

The first version that changes anything: `install`, `uninstall`, `restore` and `verify`, with a journal and
backups. Before it, a read-only tool with `status`, `doctor` and `about`. Not run on a real game.

[Unreleased]: https://github.com/dusanjovanovich/kotor-relight/compare/v1.3.0...HEAD
[1.3.0]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.3.0
[1.3.0-rc.1]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.3.0-rc.1
[1.2.0]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.2.0
[1.2.0-rc.1]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.2.0-rc.1
[1.1.0]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.1.0
[1.0.0]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.0.0
