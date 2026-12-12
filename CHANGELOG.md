# Changelog

All notable changes to Relight are written here, in the style of
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow
[Semantic Versioning](https://semver.org/). Before 1.0, anything may change between versions.

## [Unreleased]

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
