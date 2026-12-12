# Safety

Relight changes how another program runs on someone's daily PC. This page says what could go
wrong, what the design does about it, and what enforces each rule. Rules marked "from M3" are
decided and not yet built. One thing no rule can replace: as of 2026-12-12 the part that runs
inside the game has not been run inside the game. See [testing.md](testing.md).

## What could go wrong

| Risk | Example | Answer |
|---|---|---|
| The game is damaged | A patch written over the wrong bytes; a half-finished install | Refuse on unknown state; journal; all-or-nothing |
| The damage cannot be undone | Original files overwritten without a copy | Backups outside the game folder; `restore` replays the journal backwards |
| The user's Windows is affected | A machine-wide setting changed; admin rights used | Per-user only; no administrator rights, ever |
| The tool is mistaken for malware | Packed exe, DLL injection, network calls | Plain unpacked exe, source in the open, no network, provenance for every release |
| The tool *is* a supply-chain risk | A dependency or bundled binary is swapped | Locked dependencies, pinned fingerprints, builds from tagged source in public |
| Saves are lost | A crash loop after a bad patch corrupts a save | Saves are backed up before the first install; crash-loop guard |

## The rules

### 1. Refuse on unknown state

The game's exe is identified by its SHA-256 fingerprint against a list built into the tool
(`src/Relight.Core/Profiles/kotor1-steam.json`). There is no option, file or environment variable
that adds to that list. An exe that is not on it is "unknown", and Relight will not change that
game. Inside the game every patch first compares the bytes it is about to replace with the bytes
it expects, and if any single one differs, nothing at all is applied.

The game's video library `binkw32.dll` is checked too: it must be a 32-bit library with its own
code (not another mod's proxy), and every function it offers must be one Relight's loader passes on.

*Enforced by:* `GameTests.One_changed_byte_makes_the_exe_unknown`; `ChangeTests.Install_refuses_and_touches_nothing`
(six cases) and `Install_refuses_a_video_library_it_does_not_fully_cover_or_cannot_read`; the E2E
test `The_real_program_refuses_to_change_a_game_it_cannot_identify`; in the loader, `all_sites_stock`
(exercised by `eng/wine-test.ps1`, scenario "one site is one byte off").

### 2. Read-only means read-only

`status`, `doctor`, `verify` and `about` change no file, setting or registry value. Their only
side effect is a line in Relight's own log.

*Enforced by:* `BehaviourTests.Commands_change_nothing_in_the_game_folder_and_write_only_their_log`
and `EndToEndTests.No_command_changes_a_single_byte_of_the_game_or_steam_folders`.

### 3. Plan, show, confirm, apply

A command that changes something first builds the full list of changes, shows it, and asks.
`--dry-run` stops after showing. Only `y` or `yes` typed at a real terminal counts; piped input is
never read. Without a terminal, with `--no-input`, or with `--json`, it needs `--yes` and refuses
without it. After the yes it looks again, and stops if anything moved while the question was on
screen. Commands are idempotent: running `install` twice is the same as running it once.

*Enforced by:* `BehaviourTests.Nothing_is_changed_without_a_yes`,
`The_question_goes_to_stderr_and_y_or_yes_is_a_yes`, `ChangeTests.Installing_twice_changes_nothing_the_second_time`.

### 4. Journal before acting

```
 plan ──► whole journal written ──► each change: stage, flush, read back, swap in ──► "installed"
          (every step with its        (the game's video library is swapped LAST)
           before and after)

 undo:    video library back FIRST ──► each other step, newest first, only if still Relight's
          ──► anything that could not be put back is listed ──► journal removed last
```

Backups and the journal live under `%LOCALAPPDATA%\Relight`, not in the game folder, so Steam's
"Verify integrity of game files" cannot remove them. Nothing is remembered about progress: what is
done is read from the disk, so a run cut off at any instant can be finished or undone
([ADR 0010](adr/0010-journal.md)). At every instant `binkw32.dll` is either the game's own file,
or Relight's loader with the game's own file beside it, so the game can always start. Undo never
guesses: a file is removed only if it is still exactly what Relight wrote, a setting is put back
only if it still holds Relight's value. The journal itself is not trusted blindly: one that names
another folder, or any file that is not one of Relight's own, is rejected.

*Enforced by:* `ChangeTests.A_crash_at_any_moment_of_install_can_be_undone_exactly_and_the_game_can_always_start`
(and the two tests beside it), `Install_then_uninstall_leaves_the_pc_byte_identical`,
`A_setting_the_user_changed_after_install_is_left_alone`,
`A_crash_at_any_moment_of_an_update_can_still_be_undone_exactly`,
`A_journal_that_names_anything_but_relights_own_files_is_not_believed`, `RealDiskTests`.

### 5. Least privilege

No administrator rights (`asInvoker` manifest). Only three places are ever written: the game
folder, the user's own registry hive (one compatibility value), and Relight's data folder. Never
HKLM, never system folders, never antivirus settings. Relight will never suggest adding an
antivirus exclusion.

### 6. No network

No downloads, no update check, no telemetry, no crash upload. Everything the tool needs is inside
the zip.

*Enforced by:* `eng/banned/BannedSymbols.Network.txt` (build error on any use of HTTP, sockets or DNS types in
shipped code) and `ArchitectureTests.No_shipped_assembly_references_networking`.

### 7. Bundled binaries are pinned

Anything not built from source in this repository (Synchro's graphics fix, later the optional
frame-rate fix) is listed with its version, origin, licence and SHA-256
(`third_party/k1dc/MANIFEST.json`). The tool checks its own payload against that list before
installing it, and the loader checks the installed file again, against a fingerprint compiled into
it, every time the game starts. It will load nothing else ([ADR 0011](adr/0011-bundled-binary.md)).

*Enforced by:* `FileFormatTests.The_pin_compiled_into_the_loader_is_the_manifest_fingerprint_of_the_bundled_file`
and `The_bundled_payload_is_readable_checked_and_carries_its_licences`; `eng/native.ps1`
("loader carries the pinned fingerprint"); `eng/wine-test.ps1` ("fix file changed by one byte").

### 8. Fail whole, fail loud

If anything is not as expected inside the game, the crash guards are not applied (all four or
none) and the game runs on. The reason goes to `relight\relight.log`, which `relight status`,
`doctor` and `verify` show. The upstream loader could leave a game half-patched and said so only
to a debugger; Relight's loader is built so that this cannot happen ([ADR 0009](adr/0009-own-loader.md)).
One limit: Synchro's fix applies its own 28 changes one by one, by its own rules; Relight reports
what it logged but does not control it.

*Enforced by:* `apply_crash_guards` in `native/loader/loader.c`; scenarios in `eng/wine-test.ps1`.

### 9. Kill switch (now) and crash-loop guard (from M3)

`enabled=0` in `relight\relight.cfg` turns the loader off without uninstalling; a missing or
unreadable file means off. From M3 the native code will also leave a marker when the game starts
and remove it after the game has run healthily for a while; if the marker is still there on the
next start, Relight stays disabled for that run and the tool explains why.

### 10. Nothing of the game in the repository

No game files, no real game bytes, not even in tests. Fixtures are synthetic
(`tests/Relight.TestKit/FakeExe.cs`). The reference copy of KMRP on the owner's Desktop is
untrusted input: it is read, never built or run.

## Mistakes this design is built not to repeat

Taken from the history of the projects Relight learns from (KMRP's changelog and audits, and a
read-through of KotOR Patch Manager's runtime, 2026-12-12):

| What went wrong elsewhere | Relight's rule |
|---|---|
| The record was written after the change; a kill in between left files nobody owned | The whole journal is on disk before the first change |
| A backup was stored before its fingerprint; a kill left a backup that blocked later installs | A backup is written, read back and compared before anything relies on it |
| Every update lost the player's settings (whole-file restore) | Settings are put back key by key, only where the value is still ours; `restore` is the explicit whole-file option |
| The first failed delete stopped the rollback and it still reported success | Undo steps are independent; failures are listed; the journal stays; exit code 4 |
| The tool said "patched" after Steam had put the game's file back | State is read from the disk on every command |
| A hook failed and the earlier hooks stayed | All or nothing in the loader |
| Failures were only visible in a debugger | A log file, shown by `status`, `doctor` and `verify` |
| Run-time files of the bundled fix were left behind after uninstall | They are removed unless they were there before install |
| A compatibility setting in the registry could not be restored after a folder move | The value name is recorded; only the one word Relight added is removed |

## For releases

Unpacked, uncompressed, untrimmed single exe; version resource and manifest; SHA-256 checksums;
software bill of materials; build provenance; a VirusTotal check by the owner before announcing.
See [releasing.md](releasing.md).
