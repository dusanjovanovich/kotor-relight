# Changelog

All notable changes to Relight are written here, in the style of
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow
[Semantic Versioning](https://semver.org/). Before 1.0, anything may change between versions.

1.0.0 is the first published version. Everything before it was a local development step: the candidates
1.0.0-rc.1 to 1.0.0-rc.11 and the 0.x versions were never published, and their tags were never pushed. They are
kept below as [development history](#development-history-local-candidates-never-published).

## [Unreleased]

### Fixed

- **Loader 14 never takes write away from a page of the game's code.** After writing a patch, the loader puts each
  page's protection back. When Windows refused that, loader 13 asked for "read and execute" instead, which took
  write away from a page that had it, and the game could then crash on its next write there. Loader 14 asks once;
  if Windows refuses, the page stays writable and the log says so (`code page ... it stays writable`), as loader
  13 already did when both requests were refused. In the real game the loader patches a page only once Steam has
  made it executable ("read and execute"), so there the two loaders differ only for a page that was writable, as
  when a group that failed is put back while Steam is still unwrapping it. Built, checked by host tests on the
  build machine and in the stand-in game in CI; not yet run on a real PC.
- The release zip's licence file no longer lists `Microsoft.NET.ILLink.Tasks`, a package used only for the build.
- `uninstall --forget-record` no longer looks at a network path named in a record it does not believe. A game path
  or target such as `\\host\share\swkotor.exe` made it ask Windows whether that folder exists, which opens a
  connection to that computer and may send the user's Windows credentials. Such a path is now left alone and not
  named. Found by a safety review on 2026-12-19; checked by unit tests on a simulated PC.
- When Windows names no local application data folder for the user (a missing or unreadable profile folder), Relight
  no longer keeps its records in a `Relight` folder under wherever it was started. It stops with advice instead:
  sign in with a working profile, or set `RELIGHT_HOME`. Seen 2026-12-19 on the development Mac; checked by unit
  tests.

### For developers

- The stand-in suite has 64 scenarios (five new): a code page whose protection cannot be put back, a write that
  fails part-way through a group and is rolled back, a log whose very first line fails, and the copy of the last
  start's log (`relight.died.log`) that cannot be made or fails part-way. Two limits in
  [testing](docs/testing.md#not-yet-verified) are gone with them.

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

The sections below are the notes of each local candidate and development version, as they were written at the
time. A sentence such as "not yet tried on a real PC" describes that day, not version 1.0.0. The first section,
for the last two candidates, was written with 1.0.0.

### 1.0.0-rc.10 and 1.0.0-rc.11 - 2026-12-15

The changes since 1.0.0-rc.9, written with 1.0.0. The loader's log is version 10 (it was version 9 in
1.0.0-rc.10). The items marked "(after rc.10)" are the changes of 1.0.0-rc.11, which is the code of 1.0.0. It ran
on the PC (2026-12-15); that was a normal install and play, so the new refusals and failure lines are tested on
the build machine only.

#### Changed

- **The HUD rule (version 2).** Across, the HUD's layout has three columns: a control in the left third stays, a
  control in the middle third moves right by half of the extra width, a control in the right third by all of it.
  Down, there are two halves, as before: a control in the lower half moves down by the extra height. A control
  that reaches across the layout (the combat message, the box the target arrows move in) is stretched instead of
  moved. The rule of 1.0.0-rc.9 had two halves across, and the combat queue lies across the middle: its icon
  went to the right edge alone (the empty circle of the rc.9 test). Applied to the game's 800x600 HUD layout,
  the new rule puts all 108 controls within a few pixels of where the game's own layouts for 1024x768, 1280x960
  and 1600x1200 have them.
- The loader's log: `hud pinned <layout> <w>x<h> to <W>x<H>: moved=N kept=M stretched=K`, and one line
  `hud stretch <l>,<t> -> <l>,<t> <W>x<H>` for each stretched control, next to the `hud control` lines.
- `--ui-scale` is no longer listed in `relight install --help`. It stays retired, and its code stays in Relight,
  switched off.
- **Loader version 10 (after rc.10).** The DLL now carries version information (a file description, a product
  name, a copyright line), because heuristic antivirus models give a bare DLL a worse score. What the loader
  does is unchanged.
- The loader's log, version 10 (after rc.10). The counts line of the workaround for Intel's driver ends with
  `declined=N`. New lines, each written only when it happened:
  `gate: the protection of N import slot(s) could not be put back`,
  `k1dc nul guard: the protection of the fix's import page could not be put back`,
  `hud not pinned: stopped after some controls were moved: the panel can no longer be written` and
  `hud: a HUD layout was seen; the line that says what became of it was lost`. A game whose headers cannot be
  read is refused with one of three new reasons. `relight status` and `relight verify` read and show all of
  them.
- **A release has three files (after rc.10):** the tool zip, `SHA256SUMS.txt` and the bill of materials. The
  self-test kit is no longer part of a release: antivirus scanners flag its stand-in game more than any other
  file (16 of 69 engines), and a player does not need it. It is a developer tool now, built and checked by the
  gates; `pwsh eng/pack.ps1 -SelfTest` writes it to `artifacts/selftest`. The diagnostic build of the loader
  (`relight-diag-saveleak`) is no longer shipped either; its source stays in `native/diag` and is still
  compiled by the gates.
- **The guides (after rc.10).** The three guides for Intel, AMD and NVIDIA graphics are built from one source
  each (`docs/guides/src/<card>.md`, `pwsh eng/guides.ps1`), have nine sections, and are in the tool zip, in
  the folder `guides`.
- `--json` (after rc.10): `bink.kind` can be `Other` (a DLL under the video library's name with another export
  table), `relight.lastRun.nulGuard` has `declined`, and `relight.lastRun.hud.problem` has one more text.
- The self-test kit's third test is named for the HUD: `run-selftest-hud.cmd` and `result-3-hud.txt` (before:
  `run-selftest-ui.cmd`, `result-3-interface.txt`).

#### Fixed

- The crash guard's HUD rule now applies when it should. The loader writes its `applying hud` line within a
  quarter of a second of its first change to the HUD, and at exit if it is still missing. Before, the line came
  up to five seconds late, and not at all when the game died first, so a start that died right after the HUD was
  pinned was not blamed on the HUD.
- A second HUD rule for the crash guard, for a crash after the first half minute.
  The line is now `applying hud t=<ms>`, with the time of the HUD's first change.
  Five seconds later, if the game is still running, the loader writes `hud held`.
  A log with `applying hud t=` and no `hud held` after it: the game ended within those five seconds.
  The next start then leaves the HUD pinning off until `relight install` is run.
  Nothing else is switched off, and no strike is counted.
- A new log line, `hud not pinned: the panel-loaded call did not go in`, so that `relight status` and
  `relight verify` can name that failure.
- `relight verify` advises `relight install --hud original` after a crash with the HUD pinned that the crash
  guard does not count.
- `eng/loader-run.ps1`: an apostrophe in a scenario's name had joined two scenarios into one, and the HUD
  scenario contradicted the loader. The suite has 41 scenarios. A new step of `eng/check.ps1`, `eng scripts`
  (`eng/scripts-check.ps1`), checks the shape of every scenario on any machine.
- From the reviews made before 1.0.0 ([security](docs/security.md#reviews-before-100-and-what-they-found) lists
  every finding). In the loader: the HUD pinning looks again at the panel and at each control's function after
  the game's own code has run, reads a short layout name at the end of readable memory, and leaves no control
  outside its panel when it has to stop part-way; nothing is applied when the log cannot be written, or when
  the previous start's log exists but cannot be read; a graphics-fix file over 64 MiB is refused.
- `relight run` prints the place of a crash as text: a module name with a square bracket made Relight itself
  fail. Text from Windows' event log is reduced to printable characters everywhere.
- `relight report` takes only Windows' own crash reports of the game (version 1, naming the game's exe, the
  user's own store first, no links followed), reads a UTF-16 report without a byte-order mark, and its name
  removal can no longer take long on unusual text.
- `relight verify` and `relight status` no longer blame the last start for settings made after it ("not
  started since the settings changed"), say when the crash guard has switched the HUD pinning off, and read a
  loader version of more than one digit.
- `relight doctor` reports a game found in two Steam libraries, and its advice for an install record that
  cannot be read names a command that works. `relight restore` without a record is refused with the reason.
  `relight uninstall` puts the game's video library back first, as its plan says. An old Steam folder at the
  default place no longer makes the game look installed twice.
- `relight run` tells an early end from a failed start, a start the crash guard skipped, and Steam handing the
  start on. A lifetime is cut to tenths of a second, never rounded up.
- Hardening of the loader (after rc.10; ten items). An import slot is written without taking execute off its
  page, and a protection that cannot be put back is reported. The game's headers and import table are checked
  before they are read. The first thread claims the HUD hooks in one atomic step. The counts of the workaround
  for Intel's driver are atomic. The crash guard has one read loop, shared with the tests. A HUD left part-way
  says so, and a lost HUD result line is said, not mistaken for "no HUD". The save fix's scan for callers
  checks that the code can be read.
- In the tool (after rc.10). `relight uninstall`'s plan and its engine place the settings step by one rule.
  `relight doctor`'s Screen row gives advice that works when the install record cannot be read. The log's
  first line is read exactly as the loader's crash guard reads it. The game's video library is recognised by
  its export table, so a foreign DLL under that name is called what it is. A record remembers the earlier
  value that is on the PC when a change stops half-way.
- Tests (after rc.10). Three new fuzz targets (the HUD hooks, the workaround for Intel's driver, the save
  fix): seven in all. The end-to-end suite asserts `--version` and the help on the real program and kills a
  real process at eighteen moments of install, uninstall and restore: 119 tests. `summary.json` of the full
  gate names the coverage floor.

### 1.0.0-rc.9 - 2026-12-14

Seen on the real PC (2026-12-14), version 1.0.0-rc.8 on the Intel Arc laptop (Intel driver 32.0.101.8991),
with the graphics fix on: every start ran past half a minute (`healthy`), no crash and no error from Windows;
the start gate and the four crash guards went in on every start; the workaround for Intel's driver terminated
every fragment program (67 per drawing context, up to 335 in one session, none passed on) and the fix's
lighting was back; widescreen worked at 1920x1080, 1920x1200 and 3840x2160; saving and loading worked, also
with an old save from Steam Cloud; 8x anti-aliasing, 16x anisotropic filtering, frame-buffer effects and soft
shadows worked. It also showed the HUD in the top-left corner at widescreen, a tiny interface at 3840x2160, and
`--ui-scale auto` emptying the buttons of the main menu and small popups. This round answers those three.

#### Added

- The HUD is pinned to the screen's edges at widescreen, at its original size. At any width but 1024, 1280 and
  1600 the game loads its 800x600 HUD layout (`mipc28x6`) with absolute positions, so the HUD sat in the
  top-left corner. Right after the HUD's layout is loaded, each control left of the layout's centre stays and
  each right of it moves right by (screen width - layout width); above the centre stays, below moves down by
  (screen height - layout height); sizes are unchanged (the rule of the open-source engine reone). Through each
  control's own set-rectangle function, with the interface scaler's checks; one refused control leaves the
  panel as it was. On by default with widescreen (`hud=1` in `relight.cfg`); `install --hud pinned|original`.
  Loader log version 8: `hud pinned <layout> <w>x<h> to <W>x<H>: moved=N kept=M`, `hud control l,t -> l,t`,
  `hud not pinned: <reason>`, `hud off in relight.cfg`. `verify` says "HUD pinned to WxH (N element(s)
  moved)"; JSON `relight.lastRun.hud` and `relight.hud`. Self-test 3 is the HUD test. ADR 0018. Not yet tried
  on a real PC.

#### Changed

- The graphics fix is on by default on Intel Arc too: `--graphics-fix auto` is on on every graphics card, with
  Relight's workaround for Intel's driver, which worked on one real Arc PC. A plain install keeps an existing
  `k1dc=0` and says that `--graphics-fix auto` now switches the fix on. `doctor`'s "Graphics card" check gives
  a note, not a warning, until a start shows the workaround in and `healthy`.
- `--ui-scale` is retired for 1.0 and refused with a message. It doubled the text everywhere but enlarged only
  the 640x480 screens, so on the real PC the 800x600 main menu and small popups lost their button labels (text
  that no longer fits is not drawn). Install no longer writes `ui`, `uifonts` or `uirows` and takes them out of
  an older install; the loader ignores a `ui=` line (`ui retired: ignored`). The scaler's code and tests stay,
  dormant, for a later interface milestone (ADR 0018, which amends ADR 0014). On a 4K screen the advice is
  1920x1080, which the screen enlarges exactly twice.
- `verify` no longer warns about Windows crash records from before the last start that ended well (`healthy`
  in a newer loader log): an `[ok]` with a short note instead.

### 1.0.0-rc.8 - 2026-12-14

The graphics fix on Intel Arc: the cause of Intel's driver crash was found in the driver code held in the
crash dumps (it ignores the length given with each shader program and reads past the end), and Relight's
loader now hands it each program with a zero byte at the end. The fix stays off by default on Intel Arc;
`--graphics-fix on` brings it with the workaround. Everything of 1.0.0-rc.7 is included. None of it has run
in the game yet: the PC test of this build decides.

#### Added

- Loader log version 7: after `k1dc loaded`, `k1dc nul guard in` or `k1dc nul guard not in: <why>`, and the
  counts `k1dc nul guard handed=N calls=N terminated=N passed=N nomem=N missing=N` (when they change and at
  exit). `verify`'s "Last game start" says "Intel driver workaround in: N program(s) handed over terminated",
  or why it is not in. `doctor`'s "Graphics card" check still warns when the graphics fix is on with Intel Arc
  graphics, until a start shows the workaround in and the game still running after half a minute; then it
  passes.
- Self-test 5 (`run-selftest-gl.cmd`, in `run-all.cmd`): a stand-in graphics fix hands its fragment programs
  without a zero byte to a stand-in OpenGL library with two drawing contexts, which checks that each arrives
  with one. New stand-in scenarios in `eng/loader-run.ps1`, among them a test build without the workaround
  against a stand-in driver that ignores the length. On the development Mac, a simulated end-to-end host test
  of the workaround against a fake driver that ignores the length. ADR 0017.

#### Fixed

- A workaround for the crash of Intel's 32-bit OpenGL driver with the graphics fix (crash 2 of the second PC
  test). The cause, found in the crash dumps: the fix passes each fragment program with a length and no zero
  byte at the end, which the OpenGL specification allows; Intel's driver ignores the length and reads to the
  first zero byte, so it reads past the end, the compile fails, and the driver crashes in its error handling.
  Right after loading the fix, Relight's loader points the fix's own import slot for `GetProcAddress` at a
  small function of Relight's, which hands the fix wrappers for `wglGetProcAddress` and `glProgramStringARB`;
  each fragment program then reaches the driver as a copy with a zero byte added, at the same length. Every
  other name passes through unchanged. The fix's file is not changed. It applies on every graphics card (a
  driver that follows the specification never reads the added byte), needs no new setting and no new import
  (still nineteen). The graphics fix stays off by default on Intel Arc; `--graphics-fix on` brings it with the
  workaround. `native/LOADER.lock` is updated. Not yet tried on a real PC.

### 1.0.0-rc.7 - 2026-12-14

The crash round: the PC test of rc.5 crashed on every start with Relight's changes applied, and full
crash dumps showed why. Relight patched the game's code while Steam was still unpacking it (fixed),
and Intel Arc's OpenGL driver crashes inside the graphics fix (the fix is now off there by default).
The crash guard, `run`, `verify` and `report` notice a start that dies within seconds. Four more
widescreen sizes. None of it has run in the game yet: the PC test of this build decides.

#### Added

- Widescreen at 1600x900, 1680x1050, 2560x1440 and 2560x1600, next to 1920x1080, 1920x1200 and
  3840x2160. No whole-number interface scale fits the added sizes, so the interface keeps its
  original size there: `--ui-scale auto` says so and writes no scale. The loader's list and the
  installer's grow together; `native/LOADER.lock` is updated.
- `install --graphics-fix auto`: the graphics fix on, but off where Intel Arc is the only graphics (an Intel
  adapter named Arc, or on Intel's Xe2 OpenGL driver), read from the machine-wide display adapter
  key. A first install does this. `--graphics-fix on` still forces the fix there, with a warning.
  `doctor` has a new check, "Graphics card" (nineteen checks), which warns when the fix is on with
  Intel Arc graphics; `verify` shows the same row when it warns.

#### Fixed

- The loader no longer writes the crash guards while Steam's wrapper is still unpacking the game's
  code. Crash dumps from the second PC test showed the cause of the crash about 1 s in without
  widescreen: the guards went in during the wrapper's last pass over pages that already held the
  original code, while those pages were writable and not executable, and the loader then set them to
  read-and-execute, so the wrapper's next write crashed the game. The start gate is now set on every
  start that changes anything, not only for widescreen; a page is patched only when it is
  executable; each page gets its own old protection back; and a start without widescreen waits for
  the game's first call (at most ten seconds) instead of patching when the bytes look right.
  `native/LOADER.lock` is updated (log format unchanged). Not yet run in the game.
- The crash guard counts a start whose game closed less than ten seconds after the loader began
  changing it as a start that died. The game's 2004 C runtime turns a crash into an orderly close,
  so the loader wrote `exit` and a crash 1 or 3-4 seconds in counted as a good start (seen on the
  first PC tests; known limit H-N11). Loader version 6 writes `applying t=<ms>` and `exit t=<ms>`
  (milliseconds since the loader was loaded); `verify` and install's crash-guard reset read the
  same rule, and a log of loader 5 or older keeps its old meaning. A close after ten seconds is
  still no strike, and so is a quick close before the game's own code reached the start gate (no
  `gate reached` in the log: Steam's wrapper handing a direct start on to Steam, a DRM message).
  `native/LOADER.lock` is updated.
- `run` no longer says "The game has been closed" for a game that died in its first second. It
  holds the game's process while it waits (reading only) and says how long it ran; a game that
  ended within 15 seconds is "a failed start" with its exit code, Windows' crash record of that
  process (matched by process number and start), and the advice to run `relight report`; exit
  code 1. `run --json` has the outcome `ended-early` and the fields `seconds`, `exitCode` and
  `crash`. An early end with code 0, no crash record and no `gate reached` in the loader's log is
  Steam's stub handing a direct start on to Steam: `run` goes on waiting for the game.
- `verify` checks the last start against Windows' crash record: a crash of the game between the
  log's start and its `exit` (loader 6 writes the times) makes "Last game start" say "The last
  start crashed", though the log ends in an ordinary close.
- `report` holds the whole `[Graphics Options]` and `[Game Options]` sections of `swkotor.ini`
  (it had eight keys), Windows' own reports of the newest five crashes of the game (`Report.wer`
  from Windows' report archive and queue, for the machine and for the user, cut to 256 KB each,
  left out where a normal user may not read them), and one more generation of the loader's log: a second reset of the crash guard moves
  `relight.previous.log` to `relight.previous2.log`, so the crashed start's log survives it.
- `verify` words a crash in a module Windows could not name ("unknown" in its record) as such,
  with the address, instead of "a file that is neither Relight's nor the game's".

#### Changed

- The graphics fix is off by default where Intel Arc is the only graphics (an AMD or NVIDIA card
  beside it keeps it on). Crash dumps from the second PC test
  (Intel Arc graphics, driver 32.0.101.8991) showed Intel's 32-bit OpenGL driver crashing while the fix
  compiles its shader programs, 3-4 s after start, at a different program each start; without the
  fix the game ran, widescreen included. An install that keeps an existing setting warns on Intel
  Arc instead of changing it.

### 1.0.0-rc.6 - 2026-12-14

The last test build before publishing: refusals and checks for situations other mods ran into, a
security audit and its fixes, public documentation, a hardened release pipeline. Widescreen, which
failed in the PC test of rc.5, is not fixed in this build.

#### Added

- `install`, `uninstall`, `restore` and `run --resolution` refuse to work when Relight runs
  elevated (as administrator), with exit code 3 and the advice to use a normal terminal: an
  elevated run may keep its record in another profile (Windows 11's Administrator protection),
  where a later uninstall cannot find it. `doctor` has a new check, `not-elevated`, and
  `status --json` a field `elevated`. An install an earlier test build made elevated under
  Administrator protection cannot be removed this way at all; `docs/known-issues.md` says how
  to remove it by hand.
- `install` takes old compatibility modes off the game's exe (per user): an older Windows such
  as `WINXPSP3`, and `640X480`, `256COLOR`, `16BITCOLOR`. They break in-memory patching and give
  black screens. Each word is a step of the plan and of the record; `uninstall` and `restore` put
  it back (the value exactly as it was, when nothing else in it changed). Your other words and
  the high-DPI handling stay as they were. A mode set for all users is only warned about.
  A record with such a step is written in format 2, which an older Relight calls "newer".
- `doctor` has two more checks, both warnings only: `other-files` lists `.asi` plugins (in the
  game folder and in `scripts\`, `plugins\`, `update\`), `opengl32.dll` or `atioglxx.dll` in the
  game folder, interface files (`.gui`) in `Override` (from a menu or widescreen mod), and
  leftovers of a widescreen patch made on disk (`swkotor.bak*`, `hires_patcher.exe`,
  `swkotorc.undom1`); `flawless-widescreen`
  warns while Flawless Widescreen is running, and `run` says the same before it starts the game.

#### Security

- A junction or symbolic link where Relight's own folders should be (`<game>\relight`, or
  `games\<id>` in its data folder) makes `install`, `uninstall` and `restore` refuse, naming it.
  Deleting a folder of Relight's (a saves copy, its data for a game) removes a link inside it as
  a link and never touches what it points to (before, read-only flags were cleared through it).
- A record whose registry change names anything but the game's exe exactly (another program in
  the game folder, say) is not believed; before, any file in the game folder passed.
- `run` fingerprints the game's exe again right before it starts the game, and starts only
  Steam's own build (exit 3 otherwise): the exe could have been swapped while a question was on
  screen or the size was being changed.
- A folder named by `RELIGHT_HOME` must be missing, empty, one Relight marked
  (`relight-data-folder.txt`), or one that holds nothing but an earlier Relight's data
  (`games\<id>`, `logs`, `lock`: 1.0.0-rc.5 and older wrote no mark, and `first-test.ps1
  -Stage Finish` must still undo their install); a folder that holds anything else is refused,
  as purge and tidy delete there. Only a command that changes something creates and marks the
  folder; `status`, `doctor`, `verify`, `about` and `report` create neither, and write no log
  line while it is not there. Purge removes the mark with the folder.
- A crash file is created new and never overwrites an earlier one written in the same second
  (the next is named `crash-<time>-2.txt`).
- The link refusal also covers the backups folder of a game (`games\<id>\backups`), the
  logs folder, the `games` folder and the data folder itself: every folder from the top of
  Relight's data down. Purge, uninstall, the clean-up of a cut-short saves copy and the
  tidy of old logs never delete anything through such a link; purge and the tidy remove the link
  itself, and neither the log nor a crash file writes anything through one. Before, `uninstall --purge` with a junction
  `backups -> D:\Backups` deleted everything in `D:\Backups` but folders named `saves-*`.
- Lines of `relight.cfg` that the loader does not know are shown with every character outside
  printable ASCII replaced by `?`: an escape sequence in the file no longer reaches the terminal.
- A record set aside by `--forget-record` never replaces an earlier one set aside in the same
  second (or in the hour that repeats when the clocks go back): the next is named
  `journal.set-aside-<time>-2.json`.
- When taking the names out of a text for a report or a crash file takes too long (more than
  five seconds for one name), the text is left out with a note instead of ending the report with
  exit code 70.
- `run` without `--resolution` warns, with advice, when Relight runs as administrator: a copy of
  the game started directly would run as administrator too. Starting the game changes nothing,
  so it is not refused.
- The refusal of an elevated run applies only to a run elevated with UAC on (a full token,
  `TokenElevationTypeFull`). With UAC off, every program an administrator starts counts as
  elevated, and `install`, `uninstall` and `restore` refused with advice that could not be
  followed; such a run now counts as a normal one. When the token cannot be read, nothing is
  refused, as before.
- `first-test.ps1` empties an earlier work folder without following a junction or symbolic link
  inside it (Windows PowerShell 5.1's `Remove-Item -Recurse` deleted what a junction points to);
  a link is removed as a link, and a work folder that is itself a link is refused.
- The signing switch `RELIGHT_SIGN_COMMAND` is now a JSON array (the signing program, then its
  arguments), started as a program with those arguments; it is never evaluated as PowerShell
  (before, `eng/sign.ps1` ran it through `Invoke-Expression` inside the attested build). Nothing
  is signed in version 1, so no release changes.
- CI keeps the zips it packs as an artifact only for pushes to main, never for a pull request.
- A tracked pre-push guard for contributors' clones, `eng/hooks/pre-push`, turned on with
  `pwsh eng/install-hooks.ps1`: it refuses a push that would send a path on the internal list, an
  author, committer or tagger address that is not a GitHub noreply one, or a tag other than a
  release tag `vX.Y.Z` or a release-candidate tag `vX.Y.Z-rc.N` (pushed only for the release
  rehearsal).
- `eng/pack.ps1` restores the release build in locked mode for `win-x64` and then publishes
  without a restore: every package in the exe, the SDK's ILLink tasks included, is held to the
  content hash in the committed lock files (before, the publish restored with the lock off). The
  .NET runtime pack is an SDK download that lock files cannot record; it stays tied to the SDK
  version in `global.json`.

#### Fixed

- A compatibility mode written twice in the exe's flags, or in other letters
  (`~ WINXPSP3 WINXPSP3`, `~ WINXPSP3 winxpsp3`), is taken off in one step and put back exactly.
  Before, `install` ended with exit 70, or wrote a record that every later command called
  damaged. A record is now checked as it will be read back before it is written: an install
  whose record would not be believed is refused, with nothing changed.
- `uninstall` and `restore` leave an older Windows mode Relight took off (`WINXPSP3`) off when
  another Windows version was chosen for the game since (`WIN7RTM`), and say so in the plan and
  the report; before, both ended up in the value, contradicting each other.
- A record of a game folder at the top of a drive (`--game-dir E:\`) with a compatibility step
  is believed again; before, every command called it damaged.
- `relight report` reads only the last 4 MB of a long log (a graphics fix log of hundreds of
  megabytes could end it with exit 70, out of memory), and a cut file starts at a line.
- Two Relight commands in quick succession with a scanner holding the first one's lock file no
  longer end in "access denied" (exit 1): Relight waits about a second for Windows to finish
  deleting it, then says another Relight is at work (exit 3).
- The console's output encoding, which Relight sets to UTF-8 for its run, is put back when it
  ends (it stayed changed in the `cmd.exe` window that started it), and a console that refuses
  the change no longer stops Relight before it can say anything.
- Resetting the crash guard tries again when the game or a scanner holds `relight.log` for a
  moment (the install failed there), and `install` removes the temporary `*.relight-new` files
  that an earlier run cut short left in the game folder or Relight's data for the game.

#### Changed

- `--graphics-fix`, `--crash-fixes`, `--save-fix` and `--verbosity` take their words in any case,
  as `--ui-scale` did (`--graphics-fix ON`); a word they do not know is refused the same way for
  all of them (exit 2). `--verbosity` names its short forms `m` and `diag` in its help.
- The start screen says that `run --resolution` changes something too; `relight --help` says
  that exit code 1 also means something on the PC blocked the command; `--ui-scale`'s help says
  it needs a widescreen size and which screens stay small.
- `doctor`'s `screen` warning for a screen without 640x480 says the game can crash when a movie
  starts (not only that movies may not show), and points to the driver's GPU scaling or a custom
  640x480 resolution.
- `first-test.ps1` prints PowerShell's language mode first, and in ConstrainedLanguage mode (set
  by an application control policy) stops with advice before it touches anything; before, it
  failed on its first .NET call with "Method invocation is supported only on core types".
- `doctor`'s `compat-mode` check also sees the 640x480 and reduced-colour modes (`640X480`,
  `256COLOR`, `16BITCOLOR`), and says that `install` takes a per-user mode off.

### 1.0.0-rc.5 - 2026-12-13

A test build for the second PC test: the two blockers the first PC test found.

#### Fixed

- Install refused the Steam game's own `binkw32.dll` ("has functions Relight's loader does not
  pass on"), found by the first PC test on 2026-12-13. The loader forwarded 59 names copied from
  KotOR Patch Manager's KOTOR 1 and 2 list; the real file exports 85, and 28 of them
  (`_RADSetMemory@8`, `_RADTimerRead@0`, `_radfree@4`, `_radmalloc@4`, `_YUV_init@4` and 23
  `_YUV_blit_*` functions) were missing. The loader now forwards exactly the 85 names of the real
  file, each with the same ordinal, recorded in `tests/contract/binkw32-exports.txt`, and no
  longer lists the two KOTOR 2 names the file lacks. The stand-in video library exports the same
  set, and tests compare both built files with that list. A new loader fingerprint is in
  `native/LOADER.lock`; the loader's log format and version (5) are unchanged.
- The refusal for a video library the loader does not fully cover names every missing function
  and how many there are (it showed only the first three), and points at `relight report`. The
  library's whole export list was already in `status --json` (`bink.exports`) and the report's
  `status.json`; a test now holds that, and `docs/json.md` says what the list is for.

#### Changed

- `first-test.ps1` no longer starts the copy of the game: Steam's copy protection refuses a copied
  exe ("Application load error 5:0000065434", seen on the first PC test). Its stages are now
  `Prepare` (copy, install, verify), `Check` (the copy differs from how it started only by
  install's own files, `relight_bink.dll` is the game's own library byte for byte, the loader is
  in place, a report zip) and `Finish` (restore, then the copy must be byte for byte as it
  started; any difference fails, as nothing else touched it). `-Stage AfterGame` and its loader-log
  check are gone. The first game start with Relight is stage A of the walk, on the Steam install,
  after the self-test; `docs/testing.md` (the walk for rc.5) and `docs/known-issues.md` say so.

### 1.0.0-rc.4 - 2026-12-13

The start screen in blue, a new emblem. Only what the screen looks like changed: no command,
option, check, exit code or `--json` output is different.

#### Changed

- `relight` alone shows a new emblem, the Star Forge (a white-hot core in an open cage: an inner
  ring and eight separate arms fading outwards), in one blue at four brightness steps, in place of
  the amber lamp. The program's icon is drawn from the same shape. A second emblem, a dense
  diamond-shaped sun, is kept in the source as a backup (one switch in `Views.cs`).
- The start screen's text: `R E L I G H T` in bold blue, the new tagline "Knights of the Old
  Republic, reforged for modern Windows.", the version line, `GET STARTED` with a thin rule, the
  first three commands with short descriptions, and two lines on what changes anything. The narrow
  and plain start screens and `--help` use the new tagline.
- Headings and plan numbers are blue instead of yellow. Amber now means a warning only, and red a
  failure only.
- The screenshots in the README and the user guide are re-rendered in a framed window with a larger
  font.

### 1.0.0-rc.3 - 2026-12-13

#### Added

- `relight run --resolution <size|native|off>`, for switching screens: the same option and parser as `install`. Nothing to change: one line, then the game starts.
  Otherwise: install's plan for that size (usually the size alone; a repair install would make is
  in it too), the question or `--yes`, the change under the lock, then the start. A refusal starts
  nothing and gives install's reason and exit code. Without `--resolution`, `run` is unchanged.
  `run` also takes `--json` (one document when it ends: outcome, the size change, verify),
  `--yes` and `--no-input`.
- `doctor` has a check "VirtualStore" (`virtualstore`): it warns, naming the folder, when Windows
  keeps its own copy of `swkotor.ini`, the saves or the `relight` folder in
  `%LOCALAPPDATA%\VirtualStore`, which the game then reads instead of the game folder.
- `doctor` has a check "Fault Tolerant Heap" (`fault-tolerant-heap`): a warning, with a plain
  explanation and how to clear it, when Windows has switched its Fault Tolerant Heap on for
  `swkotor.exe` (for the user, or for all users), which it does by itself after a few crashes and
  which can hide the fault the save fix's observe run looks for.

#### Changed

- `relight install --save-fix on` is refused, naming what is missing, unless the last start's log
  shows an observe run over two saves or more, ended with a normal exit, in which buffers were
  looked at and none was handed out again or changed, and Windows' Fault Tolerant Heap is off for
  `swkotor.exe` (decided after a hardening review). Before, only a
  first install was refused. A `savefix=1` already written by hand is the one exception.
- A clean save-fix observe is worded as "no free was seen", with a plain note that this is not
  proof (Windows may leave freed memory as it was).

#### Fixed

- A damaged or edited record (`journal.json`) is no longer believed when an ini change in it names
  any file but `swkotor.ini`, a section or key that holds a line break, `]` or `=`, or a value
  with a line break, or when an entry is empty or has no target or value. Such a record could make
  undo write through the ini editor into another file (even `swkotor.exe`), and an empty entry
  ended every command with exit 70; now the record "cannot be read" and
  `relight uninstall --forget-record` removes Relight's files. The same now holds for a
  record with an empty game folder (it ended in exit 70), a phase that is no phase, or a
  compatibility-flag change for any word but Relight's `HIGHDPIAWARE` or with a line break in it.
- `restore` finishes after a first install made before the game had written `swkotor.ini`
  (the tool's own advice, "start the game once, then run install again", led there): the install
  that first changes the file now backs it up first, as a step of its plan.
- A save marked read-only no longer blocks Relight: a half-made copy of the saves holding it is
  cleared away by the next install (before, every later install failed), and `--purge
  --delete-saves-backup` deletes a copy holding it. A read-only record, backup or log in Relight's
  data folder is deleted all the same.
- Uninstall deletes its record before the two file backups, so a cut-off uninstall never leaves a
  record without the backups it relies on; a backup of `swkotor.ini` left that way is cleared by
  the next first install when the game has no `swkotor.ini`.
- Uninstall never deletes `relight_bink.dll` (the game's own video library) because of a record
  whose fingerprint of the game's file is Relight's loader's; a record whose fingerprints are not
  SHA-256 values "cannot be read".
- A `binkw32.dll` without forwarders is no longer taken for a newer version of the game's own file
  while Relight's loader sits in the game folder under another name (another mod's proxy that
  renamed it): uninstall leaves it, `relight_bink.dll` and the backup alone and names the way on.
- An update or repair that fails while Relight's loader is left without the game's own
  `relight_bink.dll` (or with `binkw32.dll` missing) puts the game's own `binkw32.dll` back, so the
  game starts, and names `relight uninstall`; before, it said the earlier install was in place.
- `restore` checks the backup of `swkotor.ini` against a fingerprint the record now keeps
  (`iniBackupSha256`, schema still 1) and refuses, before changing anything, a backup that differs
  or a record without the fingerprint (made before this version), naming `relight uninstall`.
  So an install made with 1.0.0-rc.2 or earlier cannot be restored by this version; `relight
  uninstall` still removes it (only rc.2 builds that were never installed exist, so no one is
  known to be affected). It
  no longer clears a read-only flag the user set on `swkotor.ini`, and it no longer undoes the
  ini settings one by one first (the whole file comes back).
- `install` over an empty or unreadable `relight\relight.cfg` switches the graphics fix and the
  crash fixes back on, as a first install would; it used to repair the file with both off. A
  switch the file names (a deliberate `k1dc=0`) is still kept.
- Switching the save fix on again after it was off makes a fresh copy of the saves every time;
  an old `-before-save-fix` copy no longer counts. When it is on already, the plan names the copy
  that protects the saves and when it was made.
- Uninstall without a record (the data folder was lost) also removes a graphics fix in
  `relight\` that another Relight build put there; it used to end "incomplete" on every run.
- A plain `uninstall` gives `swkotor.ini` back byte for byte when nothing else in it changed since
  install: spaces around a value, a `[Graphics Options]` section Relight added, and a missing final
  line end are all as before. A value Relight sets keeps the spaces around it, and a key added
  after a last line without a line end leaves the file without one.
- `--purge` tidies Relight's own logs and folders while it still holds its lock (before, after
  letting it go), and a tidy step that fails ends the command "incomplete" (exit 4) with the
  reason, no longer "done" while Relight's folder stays. The same holds for the
  empty data folder itself, which can only go once the lock is let go: when it stays, the screen
  and the `--json` result say "incomplete", as the exit code 4 does.
- The look after the "y" compares the whole plan: a backup, a crash-guard reset, a copy of the
  saves or a setting taken back that joined the plan while the question was on screen now stops
  the command, as a changed file already did.
- `RELIGHT_HOME` set to a drive's root or the user's home folder is refused (exit 1, with the
  reason); it moves the data folder that purge and tidy delete in.
- `--purge` (also with `--forget-record`) keeps a record set aside as
  `journal.set-aside-<time>.json`, as rule 4a promises; the plan says it is kept and where, and no
  longer says "nothing of Relight is left".
- A finished copy of the saves is never replaced by a later one that gets the same name (the
  clock set back, or two copies in one second): the later one is named `saves-<time>-2`.
- A high-DPI setting the user chose in the exe's properties after install (`DPIUNAWARE`,
  `GDIDPISCALING` in place of Relight's `HIGHDPIAWARE`) is left alone by a later install too; it
  used to add `HIGHDPIAWARE` back next to it.
- `status` and `doctor` read `swkotor.ini` with the same reader that install and uninstall use:
  a comment after a section name no longer hides the section's values, and of two sections with
  the same name only the first counts, as when Relight writes the file.
- A setting in `swkotor.ini` that could not be written (the file had become read-only) is no
  longer listed as done.
- `restore` says it puts `swkotor.ini` back "as it was before Relight changed it", no longer
  "as it was before install", which was not true when the file was backed up at a later install.
- `verify` (and so `run`) no longer fails "Installed files" after a sound hand edit of
  `relight\relight.cfg` such as the guide's `k1dc=0`: the file is judged by what the loader makes of
  it, as `status` does; a line the loader ignores or does not know still fails.
- After a start that died once the interface scaler was in, `verify` says the crash guard
  switched only the scaler off; it no longer says every change is kept out.
- `verify` reads loader 5's words: `stopped: relight\relight.cfg cannot be read (error N)` is its
  own reason with advice; the log's size-limit lines are not read as trouble, a panel count cut
  by the limit says so, and save-fix counts cut off by the limit of a start that did not exit
  are called missing.
- "Windows crash record": a refusal of the loader older than the loader's latest log no longer
  fails `verify` for seven days (the loader has run since); a heap crash from before the current
  install no longer gets the "switch the save fix off" advice from today's setting.
- A report no longer publishes a name that JSON escapes (`O'Brien`, `Tom & Jerry`, `Ann+Bo`):
  each name is also looked for in the spelling the JSON files give it, and another account's
  folder with such a name is taken out whole. The organisation in a work OneDrive folder
  ("OneDrive - Contoso") becomes `<org>`; a user name of one or two letters is taken out of
  paths, as before, and left alone elsewhere.
- `report` includes Relight's newest three crash files (`crash-*.txt`, names taken out), so the
  stack trace of an exit code 70 reaches the bug report.
- `report` writes the zip to a new temporary file beside the target and then moves it into
  place: a write cut off half way leaves no partial zip, and a file that appears at that name
  meanwhile is never replaced. `--output ""` is refused with a message (exit code 2) instead of
  a crash (exit code 70).
- `--game-dir` ignores a stray quote around the folder, which Windows PowerShell 5.1 leaves after
  a path ending in `\"`; a value that is no path at all is "not found", not a crash.
- `run` counts the game as closed only after ten looks in a row (a second apart) without it, so
  Steam ending the first process and starting the game again no longer ends the wait early.
- `first-test.ps1` refuses a drive, the home folder, a folder that holds the game or the home
  folder, and any folder it did not make itself (marker `relight-first-test.marker`) as `-Work`,
  which it empties; prefixes are compared with a trailing separator. A difference in
  `swkotor.ini` after `restore` counts as Relight's. `verify` must exit 0, the loader's
  log must hold the lines of a good start, and `Finish` counts the results of every stage, so a
  stage that failed or was skipped no longer ends in `RESULT: PASS`. `before.json`
  records whether Fault Tolerant Heap is on for the game's exe. Its pure parts are tested
  by `eng/first-test-test.ps1`, a step of `check`.
- A long loader log is read as its first and last megabyte, so `exit` and the newest save-fix
  counts at its end are no longer lost.
- The Fault Tolerant Heap advice (`doctor`, the user guide) gives Microsoft's command as written
  in its documentation, `Rundll32.exe fthsvc.dll,FthSysprepSpecialize` from an elevated command
  prompt, with Microsoft's caution that it clears the list for every program.
- `install --save-fix on` no longer trusts save-fix counts that may be old: an observe session
  that did not end with `exit` (a crash, or counts frozen at the log's size limit) is refused.
- An install cut off between backing up `swkotor.ini` and writing its record no longer leaves a
  backup that `restore` refuses for good: the next install takes it again.
- `run --resolution` with the size already recorded no longer starts the game at another size when
  `swkotor.ini` was changed back since: it goes through install's plan and puts the size back.
- With the save fix already on, the plan names the newest copy made before it, by time and number,
  also after a name clash.
- "Windows crash record": a refusal of the graphics fix is over only once a newer loader log says
  `k1dc loaded`; before, any newer log ended it, though the loader writes one on that very start.
- `first-test.ps1` compares the work folder as Windows resolves it (`..`, `.`, repeated and
  trailing separators, trailing dots), so `C:\RelightTest\..` is refused as the drive.
- The Fault Tolerant Heap advice goes on: if `doctor` still warns after Microsoft's reset, remove
  the word `FaultTolerantHeap` from the game's value under AppCompatFlags\Layers (HKCU without
  administrator, or HKLM).
- For building from source: a Release build stops without the loader in `artifacts/payload/`; a
  clone under a folder called `src` no longer turns the tests into shipped code;
  `RELIGHT_LLVM_BIN` wins over Homebrew's LLVM, and `native.ps1 -UpdateLock` refuses a clang and
  lld-link from different LLVM releases; `eng/pack.ps1 -Output` must be a folder inside
  `artifacts/`.

#### Documentation

- `docs/compatibility.md`: Flawless Widescreen is "do not combine" (the KOTOR FAQ links it to
  save corruption); dgVoodoo2 and DXVK do nothing for this OpenGL game, and a replaced
  `opengl32.dll` is the one that matters; Ultimate ASI Loader's other names and its `scripts\`,
  `plugins\` and `update\` folders.
- `docs/known-issues.md`: the game's own movie "fullscreen bug" and how to tell (movies off
  once); the Fault Tolerant Heap stays after an uninstall; Steam Cloud is not a full backup; a
  stale VirtualStore copy wins over the game folder.
- `docs/user-guide.md` §9: the game's own driver switches in `swkotor.ini`
  (`Disable Vertex Buffer Objects`, `Frame Buffer`), unrelated to Relight; a movie when a start
  died; `relight report` before the next start.
- Citations as their sources say them: Steam Cloud stops syncing once the saves exceed the
  game's 10 MB (Steam community, 25 October 2024); the GOG thread on the driver switch named in
  full; `Disable Movies=1` marked unconfirmed for KOTOR 1.

### 1.0.0-rc.2 - 2026-12-13

A second release candidate, made before the first test on a real PC: bugs found by hunting
through the whole code, tests of whole lifecycles, two small fixes recreated from KMRP's
research, and the experimental save fix. Built and checked by unit tests on a simulated PC. Not
yet run on a real PC: the part that runs inside the game has never been executed anywhere,
`relight run` has never started a real game, and the reading of Windows' crash record has never
run on Windows. Not published.

#### Added

- `relight install --save-fix observe|on|off` (experimental; off by default). `observe` changes
  nothing about saving: the loader logs the code around the place and counts what the game does
  with the buffer it forgets on every save; `verify` judges the counts only over two saves or
  more. `on` frees that buffer and can damage saves if it is
  wrong for this game: it is refused on a first install, makes a fresh copy of the saves
  (`saves-<time>-before-save-fix`) and shows the warning in the plan. `status` shows the mode.
- `relight run [--no-wait]`: starts the game (through Steam for Steam's own install, directly for
  a `--game-dir` copy), waits up to three minutes for it to appear and then until it is closed,
  and shows what `verify` shows. Ctrl+C stops only the waiting. The game is recognised by the
  path of its exe.
- `verify` has a check "Windows crash record" (`windows-record`): on Windows it reads what Windows
  recorded in the last seven days about a crash of the game (naming the file and whose it is) or
  about refusing to load Relight's loader or the graphics fix. `report` adds `windows-record.txt`.
- `relight uninstall --forget-record` (and `restore`, which refuses with it): for a record that
  cannot be read; removes Relight's files by recognising them and sets the record aside.
- `--graphics-fix on|off` and `--crash-fixes on|off`; a part that is not named keeps what is set
  up.
- `-q`/`--quiet`, `-v`/`--verbose`, and the verbosity names `q`, `n`, `d`, `minimal`, `diagnostic`.
- Exit code 70: a fault in Relight itself, with a crash file `logs\crash-<time>.txt` in the data
  folder (names taken out) and one sentence instead of a stack trace. In `--json` mode a failure
  is printed as an `error` object (schema version still 1).
- `about` shows the source commit the exe was built from (`commit` in its JSON).
- A guard against the game's text line-breaker looping for ever (group `uiwrap`). It goes in
  before the interface scaler's enlarged text; without it, the text is not enlarged.
- `first-test.ps1` in the tool zip: a first run of Relight on a copy of the game, in three stages,
  that checks the copy is byte for byte as before at the end.
- The self-test zip runs four tests; the fourth is the save fix.
- A start screen with an emblem and the first three commands to type; pictures for each step in
  the README and the user guide.
- `docs/known-issues.md` and `docs/compatibility.md`.

#### Changed

- `relight\relight.cfg` is judged by what the loader will do with it: a hand edit the loader
  honours is "installed" with a note; a line it would ignore or does not know is "damaged",
  naming the line. A plain `install` keeps the switches set by hand. Uninstall removes the file
  whatever it holds.
- A start that died is reported at once: a warning the first time, a failure the second time in
  a row; a crash guard that has switched Relight off is a failure that says to run
  `relight install`.
- `install` keeps the log it resets as `relight\relight.previous.log`; `report` includes it.
- The loader's log is version 4. The loader reads `relight.cfg` exactly as the tool does (shared
  test cases, read by both), up to 4 KB, and reads `swkotor.ini`'s size only in
  `[Graphics Options]` (spaces inside the brackets allowed). When it cannot create its log, it
  applies nothing. It writes the save fix's last counts when the game exits.
- The saves are copied under a temporary name and renamed when complete; the drive is asked for
  room first; a large copy shows progress, and Ctrl+C during it stops cleanly (exit 130).
- A size the screen offers is named in the advice when a size is refused; `--resolution` help
  names the three sizes.
- Relight's own logs and crash files older than 30 days are deleted.
- The start screen no longer lists every command; `relight --help` does.

#### Fixed

- `restore` could never finish when the game had no `swkotor.ini` at install (found by the new
  seeded test of undo over 300 random PCs).
- Hand-editing `relight.cfg`, as the guide said to, made the install "damaged" and uninstall
  "incomplete".
- Uninstall could never finish after a game update brought a new `binkw32.dll`. It now leaves
  the new file and finishes; another mod's file is left alone with the way on named; an emptied
  or cut-short file is replaced by the game's own.
- An unreadable or newer record sent `verify`, `install` and `uninstall` pointing at each other.
- `install` refused, against the guide, to repair a missing `relight_bink.dll`; it now restores
  it from the backup.
- Removing files without a record could leave Relight's loader without its original and report
  success.
- With the game in two Steam libraries, removal silently took the first; it now asks.
- `verify`, `doctor` and `status` said PASS right after a start that died.
- `install` deleted the loader's log when it reset the crash guard.
- A `HIGHDPIAWARE` flag was added next to a high-DPI setting the user had chosen; an empty
  compatibility value came back as `~` after uninstall.
- A UTF-16 `swkotor.ini` would have been corrupted; it is now refused with advice.
- Advice suggested sizes that are then refused.
- A user name with accents could stay in a report (JSON's escaped spelling).
- A file in use made "another Relight is working" appear; a folder that may not be written
  ended in a stack trace.
- The tool's reader of `relight.cfg` missed a byte-order mark. The loader's reader switched
  itself off on a byte-order mark, took any long line starting with `w` or `h` as a size, read
  only 512 bytes, and disagreed with the tool on the last value of a key winning.
- The loader's check of `swkotor.ini` accepted the size in any section but not as `Width =`.
- Writes retry on access denied too, not only on other I/O errors.

#### Removed

- From the plan: the "mouse stays in the game" and "input after the startup movies" fixes. They
  would need Windows functions the loader does not import ([ADR 0016](docs/adr/0016-fixes-from-kmrp-research.md));
  both are in `docs/known-issues.md` with a workaround.

### 1.0.0-rc.1 - 2026-12-13

A release candidate for the first test on a real PC. Built and checked by unit tests on a
simulated PC. Not yet run on a real PC: the part that runs inside the game has never been
executed anywhere. Not published.

#### Added

- `relight report [--output <file>]`: one zip with the loader's log, the graphics fix's log,
  Relight's record and logs, and what `status`, `doctor` and `verify` show. The names of the
  user, the home folder and the PC are replaced. It lists what it wrote. Nothing is sent anywhere.
- `relight uninstall --purge` and `relight restore --purge`: also remove Relight's record and
  logs for the game. `--delete-saves-backup` (only with `--purge`) also deletes the copy of the
  saves made before install; afterwards nothing of Relight is left on the PC.
- `relight about` shows the version, the bundled files with their SHA-256 and a warning on a
  developer build; `--licenses` prints the licence texts; `--json` is supported.
- `doctor`: a thirteenth check, "This copy of Relight": is the download whole and does it carry
  its loader.
- `--verbosity detailed` prints an "Exactly" block: every recorded change with its fingerprints.
- The exit codes are listed in `relight --help`.
- Double-clicking `relight.exe` shows the start screen, explains how to open a terminal, and
  waits for Enter.
- The release zip carries `SOURCE.txt` (the exact commit it was built from) and a `licenses`
  folder with the texts for the graphics fix, the crash guards' source, the .NET runtime and the
  packages inside the exe.
- The self-test zip has `run-all.cmd`: it runs the three tests, prints PASS or FAIL for each and
  keeps each test's output in a file.
- `SHA256SUMS.txt` next to the zips.
- `relight.exe` has an icon.
- A user guide (`docs/user-guide.md`) and a description of the `--json` output (`docs/json.md`).

#### Changed

- The interface scaler (`--ui-scale auto`) is labelled EXPERIMENTAL in help, plan and status.
- Options are accepted only where they apply: `--game-dir` and `--no-color` everywhere; `--json`
  on `status`, `doctor`, `verify`, `about`, `install`, `uninstall`, `restore`; `--dry-run`,
  `--yes`, `--no-input` and `--verbosity` only on `install`, `uninstall`, `restore`. Anywhere
  else they are now an error (exit code 2).
- `uninstall` and `restore` say where the copy of the saves and Relight's logs stay.
- Credits say what KMRP is to Relight (research and documented addresses, not shipped code).
- The loader's fingerprint and the compiler version that produces it are recorded in
  `native/LOADER.lock`; a release carries exactly that loader.
- The loader's source is split into six files by concern. No change of logic.
- The exe carries the same manifest (run as the invoking user, long paths, UTF-8) whichever
  machine builds it, and a release build contains no paths of that machine.
- The stand-in scenario script is `eng/loader-run.ps1` (was `eng/wine-test.ps1`); it runs on
  Windows only.

#### Fixed

- The pack script could put an older loader into a release. It now builds the loader itself,
  stops at the first failure and leaves no zip behind.
- A build without the native compiler could pass the gate without building the loader. Where
  `RELIGHT_REQUIRE_NATIVE=1` is set, that is now a failure.
- An exe built on macOS had no manifest.
- The licence texts of the .NET runtime and of the packages inside the exe were missing from
  the zip.
- The self-test scripts delete an old log before a run and return the stand-in game's exit code.

#### Removed

- High FPS Fixes from the credits: it was planned as an option and is not part of Relight.
- From the plan for version 1: full-size movies, sharp HD fonts, sizes other than 1920x1080,
  1920x1200 and 3840x2160.

### 0.3.0 - 2026-12-13

A first, experimental version of interface scaling. Built and tested on a pretend PC; not yet run on a real game.

#### Added

- `relight install --ui-scale auto|off` (needs `--resolution`): the game's full-screen menus and
  text enlarged by two (1920x1080, 1920x1200) or four (3840x2160). Not covered yet, and
  mismatched with it on: the main menu, the in-game HUD, popups, tooltips, dialogue.
- The loader logs every panel the game loads, with its size and layout name, and whether it was
  enlarged or why not.
- The crash guard treats the scaler separately: if the game dies with it in, only the scaler is
  switched off.
- A third self-test script for the scaler.

#### Fixed

- The stand-in game used by the self-tests had its own code compiled into its wrapper section,
  so the widescreen self-test of 0.2.0 could not reach the start gate. Use 0.3.0's self-tests.

### 0.2.0 - 2026-12-12

Widescreen for the engine. Built and tested on a pretend PC; not yet run on a real game.

#### Added

- `relight install --resolution native|WxH|off`: the game at 1920x1080, 1920x1200 or 3840x2160.
  Menus and HUD keep their original size (small and centred) until a later version.
- The loader gets in before the game's own code runs (a "start gate") so the size is accepted;
  if it could not, it says "too late" and leaves the size alone for that start.
- A crash guard: if the game dies in its first half minute with Relight's changes in, the next
  start runs without them; twice in a row switches them off until `relight install`.
- `doctor`: a Screen check (the saved size and refresh rate against the screen now connected).
- `status`: the widescreen size, the screen's current mode, and in `--json` the screen's modes
  and which start calls the exe imports.
- A separate diagnostic build for one open question (the save-game leak fix); not installed.

#### Changed

- Install writes a refresh rate the screen offers at the game's size, not always 60.
- The loader's log is version 2 and stays open while the game runs.

### 0.1.0 - 2026-12-12

First version that changes anything. Built and tested on a pretend PC; not yet run on a real game.

#### Added

- `relight install`: shows its plan, asks, then installs Relight's loader, Synchro's K1 Modern
  Driver Compatibility 2.0.1 (unmodified) and four crash guards by VexFlint; sets V-Sync, a 60 Hz
  refresh rate and the high-DPI compatibility flag. Also repairs (after Steam's file check) and updates.
- `relight uninstall` and `relight restore`: put everything back; `restore` also returns the
  settings file byte for byte.
- `relight verify`: checks files, backups and settings against the install record, and reads what
  the loader reported the last time the game started.
- `--dry-run`, `--yes`, `--no-input`, `--verbosity`; exit code 4 when something could not be put back.
- `status` and `doctor` report Relight's own state, the video library and the last game start.
- A journal and backups under `%LOCALAPPDATA%\Relight`; saves are copied there before the first install.

#### Changed

- A second copy of the graphics fix in the game folder is now a conflict (Relight brings its own).
- `status --json` gained `bink` and `relight`; `location` gained `ambiguous`.

#### Earlier (the first read-only tool)

- The `relight` command-line tool, read-only: `status`, `doctor`, `about`, with `--game-dir`,
  `--json` and `--no-color`.
- Finds the Steam game, identifies its exe by fingerprint, recognises other mods, reads settings.
- Eight health checks with advice.

[Unreleased]: https://github.com/dusanjovanovich/kotor-relight/compare/v1.2.0...HEAD
[1.2.0]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.2.0
[1.2.0-rc.1]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.2.0-rc.1
[1.1.0]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.1.0
[1.0.0]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/v1.0.0
