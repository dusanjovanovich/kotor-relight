# Changelog

All notable changes to Relight are written here, in the style of
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow
[Semantic Versioning](https://semver.org/). Before 1.0, anything may change between versions.

As of 2026-12-13 no version has been published. The versions below 1.0.0 are local milestones;
their tags are never pushed.

## [Unreleased]

## [1.0.0-rc.1] - 2026-12-13

A release candidate for the first test on a real PC. Built and checked by unit tests on a
simulated PC. Not yet run on a real PC: the part that runs inside the game has never been
executed anywhere. Not published.

### Added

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

### Changed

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

### Fixed

- The pack script could put an older loader into a release. It now builds the loader itself,
  stops at the first failure and leaves no zip behind.
- A build without the native compiler could pass the gate without building the loader. Where
  `RELIGHT_REQUIRE_NATIVE=1` is set, that is now a failure.
- An exe built on macOS had no manifest.
- The licence texts of the .NET runtime and of the packages inside the exe were missing from
  the zip.
- The self-test scripts delete an old log before a run and return the stand-in game's exit code.

### Removed

- High FPS Fixes from the credits: it was planned as an option and is not part of Relight.
- From the plan for version 1: full-size movies, sharp HD fonts, sizes other than 1920x1080,
  1920x1200 and 3840x2160.

## [0.3.0] - 2026-12-13

A first, experimental version of interface scaling. Built and tested on a pretend PC; not yet run on a real game.

### Added

- `relight install --ui-scale auto|off` (needs `--resolution`): the game's full-screen menus and
  text enlarged by two (1920x1080, 1920x1200) or four (3840x2160). Not covered yet, and
  mismatched with it on: the main menu, the in-game HUD, popups, tooltips, dialogue.
- The loader logs every panel the game loads, with its size and layout name, and whether it was
  enlarged or why not.
- The crash guard treats the scaler separately: if the game dies with it in, only the scaler is
  switched off.
- A third self-test script for the scaler.

### Fixed

- The stand-in game used by the self-tests had its own code compiled into its wrapper section,
  so the widescreen self-test of 0.2.0 could not reach the start gate. Use 0.3.0's self-tests.

## [0.2.0] - 2026-12-12

Widescreen for the engine. Built and tested on a pretend PC; not yet run on a real game.

### Added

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

### Changed

- Install writes a refresh rate the screen offers at the game's size, not always 60.
- The loader's log is version 2 and stays open while the game runs.

## [0.1.0] - 2026-12-12

First version that changes anything. Built and tested on a pretend PC; not yet run on a real game.

### Added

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

### Changed

- A second copy of the graphics fix in the game folder is now a conflict (Relight brings its own).
- `status --json` gained `bink` and `relight`; `location` gained `ambiguous`.

### Earlier (M1)

- The `relight` command-line tool, read-only: `status`, `doctor`, `about`, with `--game-dir`,
  `--json` and `--no-color`.
- Finds the Steam game, identifies its exe by fingerprint, recognises other mods, reads settings.
- Eight health checks with advice.

<!-- Link placeholders. They lead somewhere only for versions published on GitHub; 1.0.0-rc.1 is a
     local candidate whose tag is not pushed. OWNER is replaced by eng/set-owner.ps1. -->
[Unreleased]: https://github.com/OWNER/kotor-relight/compare/v1.0.0-rc.1...HEAD
[1.0.0-rc.1]: https://github.com/OWNER/kotor-relight/releases/tag/v1.0.0-rc.1
