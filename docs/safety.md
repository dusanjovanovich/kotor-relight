# Safety

Relight changes how another program runs on someone's daily PC. This page says what could go
wrong, what the design does about it, and what enforces each rule. Every rule on this page is
built. One thing no rule can replace: as of 2026-12-13 (version 1.0.0-rc.1) the part that runs
inside the game has never been run, inside the game or anywhere else, and the tool has only
been tested against a simulated PC. See [testing.md](testing.md).

## What could go wrong

| Risk | Example | Answer |
|---|---|---|
| The game is damaged | A patch written over the wrong bytes; a half-finished install | Refuse on unknown state; journal; all-or-nothing |
| The damage cannot be undone | Original files overwritten without a copy | Backups outside the game folder; `restore` replays the journal backwards |
| The user's Windows is affected | A machine-wide setting changed; admin rights used | Per-user only; no administrator rights, ever |
| The tool is mistaken for malware | Packed exe, DLL injection, network calls | Plain unpacked exe, source in the open, no network, provenance for every release |
| A bug report gives a person away | A log with the user's name in a folder path, posted in public | `relight report` replaces user, home folder and PC names; nothing is ever sent by the tool |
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
(exercised by `eng/loader-run.ps1`, scenario "one site is one byte off"; written, not yet run).

### 2. Read-only means read-only

`status`, `doctor`, `verify` and `about` change no file, setting or registry value. Their only
side effect is a line in Relight's own log. `report` reads the same things and writes one more
file: the zip, where the user says or on the Desktop (rule 11).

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

One exception, asked for by name: `relight report` writes its zip to the Desktop folder, or
to the place given with `--output`. It never overwrites a file that is already there.

### 6. No network

No downloads, no update check, no telemetry, no crash upload. Everything the tool needs is inside
the zip.

*Enforced by:* `eng/banned/BannedSymbols.Network.txt` (build error on any use of HTTP, sockets or DNS types in
shipped code) and `ArchitectureTests.No_shipped_assembly_references_networking`.

### 7. Bundled binaries are pinned

Anything not built from source in this repository (in version 1: Synchro's graphics fix, and
nothing else) is listed with its version, origin, licence and SHA-256
(`third_party/k1dc/MANIFEST.json`). The tool checks its own payload against that list before
installing it, and the loader checks the installed file again, against a fingerprint compiled into
it, every time the game starts. It will load nothing else ([ADR 0011](adr/0011-bundled-binary.md)).

*Enforced by:* `FileFormatTests.The_pin_compiled_into_the_loader_is_the_manifest_fingerprint_of_the_bundled_file`
and `The_bundled_payload_is_readable_checked_and_carries_its_licences`; `eng/native.ps1`
("loader carries the pinned fingerprint"); `eng/loader-run.ps1` ("fix file changed by one byte").

The loader itself is pinned the other way round: `native/LOADER.lock` holds the SHA-256 of the
loader that was reviewed and the compiler version that produces it. `eng/pack.ps1` builds the
loader afresh and packs nothing if it is not that one; a changed loader needs
`pwsh eng/native.ps1 -UpdateLock` and a reason in the commit message.

### 8. Fail whole, fail loud

If anything is not as expected inside the game, the crash guards are not applied (all four or
none) and the game runs on. The reason goes to `relight\relight.log`, which `relight status`,
`doctor` and `verify` show. The upstream loader could leave a game half-patched and said so only
to a debugger; Relight's loader is built so that this cannot happen ([ADR 0009](adr/0009-own-loader.md)).
One limit: Synchro's fix applies its own 28 changes one by one, by its own rules; Relight reports
what it logged but does not control it.

The same holds for every group of patches: the crash guards, and widescreen. Widescreen has two
more rules. A size is written into the game only if it is on a list of three that the installer
and the loader share. And it is applied only if the loader got in before the game's own code ran
(the start gate, [ADR 0013](adr/0013-start-gate.md)); otherwise it is left out for that start
and reported as "too late". No thread of the game is ever paused from outside.

*Enforced by:* `apply_group` in `native/loader/apply.c`; `native/tests/host_tests.c` (a size off
the list builds nothing; golden bytes for the three sizes);
`WidescreenTests.The_installer_and_the_loader_agree_on_the_list_of_sizes`; scenarios in
`eng/loader-run.ps1`.

### 8a. Code of ours that the game calls (the interface scaler)

With the experimental interface scaler switched on, the game calls three functions of Relight's from inside its own: when a panel has
finished loading, when a font's settings were read, and (for the log only) when a panel starts
loading. The rules for them, each enforced by a unit test against made-up memory:

- look at everything first, change nothing unless all of it is as documented;
- touch only what can be recognised: a panel that is exactly 640x480, a control whose function
  table lies in the game and that belongs to this panel, a font whose name is a font's;
- never the same panel or font twice; never from inside another call of ours; never on a second thread;
- no files, no memory allocation, no waiting, no floating point: notes go to a ring that the
  loader's thread writes to the log;
- the wrapper restores every register and the flags before the game's own instructions run.

What this cannot guarantee: that the documented offsets are right for this game. If they are
wrong in a way the checks do not see, the game can crash in a menu. The scaler is therefore
opt-in, has its own stricter crash guard, and is removed by one command.

*Enforced by:* `test_call_sites`, `test_panels`, `test_fonts`, `test_ring` in
`native/tests/host_tests.c`; `eng/native.ps1` ("no floating-point or SSE instruction in the
loader": the built DLL is disassembled and searched).

### 9. Kill switch and crash guard

`enabled=0` in `relight\relight.cfg` turns the loader off without uninstalling; a missing or
unreadable file means off. `k1dc=0`, `memfix=0` and `ui=0` switch off the graphics fix, the
crash guards and the interface scaler one by one.

The loader also guards against a start that dies with its changes in. Before it changes anything
it writes `applying` to its log; after half a minute `healthy`; on a normal close `exit`. If the
previous log has `applying` and neither of the others, that start died early. Then:

```
 one such start        -> this start applies nothing; the game runs as if Relight were not there
 next start            -> tries again
 two in a row          -> stays off until `relight install` is run (it removes the log)
```

The interface scaler is judged on its own: a start that dies after `applying ui` switches only
the scaler off, at once, and it stays off until `relight install`. Everything else keeps working.

`relight status`, `doctor` and `verify` say which of these happened and what to do. Limits, said
plainly: a crash after the first half minute is not noticed, and ending the game from Task
Manager in its first half minute counts as a strike.

*Enforced by:* `rl_guard` (`native/loader/guard.c`) with twelve cases in `native/tests/host_tests.c`;
`WidescreenTests.Install_resets_the_crash_guard_and_only_install_does` and
`Trouble_at_the_last_start_is_reported_with_advice`.

### 9a. The screen is asked before the game's size is written

The game does not check what it is told. Given a size, colour depth and refresh rate that the
screen does not offer together, it silently falls back to a small 4:3 size. So `relight install`
reads the screen's modes: it refuses a widescreen size the screen lacks, and writes a refresh
rate the screen offers at the size the game will ask for (60 when offered). `doctor` warns when
the saved size is not a mode of the screen now connected.

*Enforced by:* `WidescreenTests.A_size_that_is_not_on_the_list_or_not_offered_by_the_screen_is_refused`,
`The_refresh_rate_written_is_one_the_screen_offers_at_that_size`,
`Doctor_warns_when_the_screen_cannot_show_what_the_game_is_set_to`.

### 10. Nothing of the game in the repository

No game files, no real game bytes, not even in tests. Fixtures are synthetic
(`tests/Relight.TestKit/FakeExe.cs`). The reference copy of KMRP is a local read-only copy
outside the repository. It is untrusted input: it is read, never built or run.

### 11. What is left behind, and what leaves the PC

After `uninstall` or `restore`, two things of Relight's stay on the PC, in
`%LOCALAPPDATA%\Relight`: the copy of the saves made before the first install, and Relight's
own logs. The output says where they are. They stay because a copy of someone's saves is not
Relight's to delete unasked.

`--purge` also removes Relight's record and logs for the game. `--delete-saves-backup`, which
is only accepted together with `--purge`, also deletes that copy of the saves. Both are shown
as steps of the plan and need the same yes as every change. After both, nothing of Relight is
left for the game. The tool's own daily logs go last, as a step of the same plan, once no game
is on record any more: only files named `relight-*.log` in its `logs` folder are deleted, and a
folder is removed only if it is then empty, so anything else found there is left alone. Nothing
is written after that. With `--purge` alone only the saves copy stays. None of this happens
unless the plan was shown, confirmed and carried out: "nothing to do" deletes nothing. The saves in the
game folder are never touched by any command. Purge refuses to remove the record of a game in
which Relight is still installed.

Nothing leaves the PC by Relight's doing. `relight report` writes one zip to the user's own
disk and sends nothing. Before anything goes into the zip, the user name, the home folder and
the PC name are replaced by `<user>`, `<home>` and `<pc>`, and any other account's folder
under `Users` by `<user>`. The command lists every file it put in, and tells the user to look
before attaching the zip anywhere. A report is something people post in public: it must not
name them. What it cannot promise: a game folder path outside the home folder is kept as it is.

*Enforced by:* `RemovalTests.Purge_removes_the_record_and_keeps_the_saves_copy_unless_told_otherwise`,
`Purge_with_the_saves_copy_leaves_nothing_of_relight_on_the_pc`,
`Purge_refuses_to_drop_the_record_of_a_game_that_is_still_installed` and
`Names_are_taken_out_of_a_report`; the snapshots `uninstall.purge.*.txt`.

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
| The patch sometimes landed after the game had read its settings, and nobody was told | The start gate holds the game's first own call; if it is missed, widescreen is not applied and the log says "too late" |
| The game ran at a size the screen did not offer, unreadable | The screen's modes are read before a size or refresh rate is written |
| Threads were paused from inside the process while patching | Nothing is paused; the game's one thread waits inside a normal call |

## For releases

Unpacked, uncompressed, untrimmed single exe; version resource, icon and manifest; a loader
whose fingerprint is locked; SHA-256 checksums (`SHA256SUMS.txt`); the licence texts of
everything inside; and, for a public release, a software bill of materials and build
provenance. Version 1 is unsigned ([ADR 0015](adr/0015-signing.md)). A Microsoft Defender scan
by the owner before publishing; an upload to VirusTotal is the owner's decision.
See [releasing.md](releasing.md) and [publishing.md](publishing.md).
