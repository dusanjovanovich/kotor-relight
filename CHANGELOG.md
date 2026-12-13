# Changelog

All notable changes to Relight are written here, in the style of
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow
[Semantic Versioning](https://semver.org/). Before 1.0, anything may change between versions.

As of 2026-12-13 no version has been published. The versions below 1.0.0 are local milestones;
their tags are never pushed.

## [Unreleased]

### Added

- `relight run --resolution <size|native|off>` (the owner's addition for switching screens): the
  same option and parser as `install`. The size already set up: one line, then the game starts.
  Another size: the plan of `install --resolution <size>` alone (every other part stays as it
  is), the question or `--yes`, the change under the lock, then the start. A refusal starts
  nothing and gives install's reason and exit code. Without `--resolution`, `run` is unchanged.
  `run` also takes `--json` (one document when it ends: outcome, the size change, verify),
  `--yes` and `--no-input`.
- `doctor` has a check "VirtualStore" (`virtualstore`): it warns, naming the folder, when Windows
  keeps its own copy of `swkotor.ini`, the saves or the `relight` folder in
  `%LOCALAPPDATA%\VirtualStore`, which the game then reads instead of the game folder (H-K2).

### Fixed

- `verify` (and so `run`) no longer fails "Installed files" after a sound hand edit of
  `relight\relight.cfg` such as the guide's `k1dc=0`: the file is judged by what the loader makes of
  it, as `status` does; a line the loader ignores or does not know still fails (H-C27).
- After a start that died once the interface scaler was in, `verify` says the crash guard
  switched only the scaler off; it no longer says every change is kept out (H-C29).
- `verify` reads loader 5's words: `stopped: relight\relight.cfg cannot be read (error N)` is its
  own reason with advice; the log's size-limit lines are not read as trouble, a panel count cut
  by the limit says so, and save-fix counts cut off by the limit of a start that did not exit
  are called missing.
- "Windows crash record": a refusal of the loader older than the loader's latest log no longer
  fails `verify` for seven days (the loader has run since); a heap crash from before the current
  install no longer gets the "switch the save fix off" advice from today's setting (H-C26).
- A report no longer publishes a name that JSON escapes (`O'Brien`, `Tom & Jerry`, `Ann+Bo`):
  each name is also looked for in the spelling the JSON files give it, and another account's
  folder with such a name is taken out whole (H-C28). The organisation in a work OneDrive folder
  ("OneDrive - Contoso") becomes `<org>`; a user name of one or two letters is taken out of
  paths, as before, and left alone elsewhere (H-C12).
- `report` includes Relight's newest three crash files (`crash-*.txt`, names taken out), so the
  stack trace of an exit code 70 reaches the bug report (H-C34).
- `report` writes the zip to a new temporary file beside the target and then moves it into
  place: a write cut off half way leaves no partial zip, and a file that appears at that name
  meanwhile is never replaced. `--output ""` is refused with a message (exit code 2) instead of
  a crash (exit code 70) (H-C10).
- `--game-dir` ignores a stray quote around the folder, which Windows PowerShell 5.1 leaves after
  a path ending in `\"`; a value that is no path at all is "not found", not a crash (H-C16).
- `run` counts the game as closed only after ten looks in a row (a second apart) without it, so
  Steam ending the first process and starting the game again no longer ends the wait early
  (H-C33).
- `first-test.ps1` refuses a drive, the home folder, a folder that holds the game or the home
  folder, and any folder it did not make itself (marker `relight-first-test.marker`) as `-Work`,
  which it empties; prefixes are compared with a trailing separator (H-C18). A difference in
  `swkotor.ini` after `restore` counts as Relight's (H-C24). `verify` must exit 0, the loader's
  log must hold the lines of a good start, and `Finish` counts the results of every stage, so a
  stage that failed or was skipped no longer ends in `RESULT: PASS` (H-C31). `before.json`
  records whether Fault Tolerant Heap is on for the game's exe (H-K1). Its pure parts are tested
  by `eng/first-test-test.ps1`, a step of `check`.
- A long loader log is read as its first and last megabyte, so `exit` and the newest save-fix
  counts at its end are no longer lost (H-C11).

### Changed

- A clean save-fix observe is worded as "no free was seen", with a plain note that this is not
  proof (Windows may leave freed memory as it was) (H-N10).

## [1.0.0-rc.2] - 2026-12-13

A second release candidate, made before the first test on a real PC: bugs found by hunting
through the whole code, tests of whole lifecycles, two small fixes recreated from KMRP's
research, and the experimental save fix. Built and checked by unit tests on a simulated PC. Not
yet run on a real PC: the part that runs inside the game has never been executed anywhere,
`relight run` has never started a real game, and the reading of Windows' crash record has never
run on Windows. Not published.

### Added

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

### Changed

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

### Fixed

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

### Removed

- From the plan: the "mouse stays in the game" and "input after the startup movies" fixes. They
  would need Windows functions the loader does not import ([ADR 0016](docs/adr/0016-fixes-from-kmrp-research.md));
  both are in `docs/known-issues.md` with a workaround.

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

<!-- Link placeholders. They lead somewhere only for versions published on GitHub; 1.0.0-rc.1 and
     1.0.0-rc.2 are local candidates whose tags are not pushed. OWNER is replaced by eng/set-owner.ps1. -->
[Unreleased]: https://github.com/OWNER/kotor-relight/compare/v1.0.0-rc.2...HEAD
[1.0.0-rc.2]: https://github.com/OWNER/kotor-relight/releases/tag/v1.0.0-rc.2
[1.0.0-rc.1]: https://github.com/OWNER/kotor-relight/releases/tag/v1.0.0-rc.1
