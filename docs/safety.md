# Safety

Relight changes how another program runs on someone's everyday PC. This page lists what could go wrong, what the
design does about it, and what enforces each rule.

Every rule on this page is built. No rule can replace seeing it run, though. The tool and the loader (the part
that runs inside the game) have run on one real PC, a laptop with Intel Arc graphics and Windows 11, and nowhere
else:

- The loader of 1.0.0 (version 10) ran there with the last candidate, 1.0.0-rc.11 (2026-12-15), which is the code
  of 1.0.0.
- With 1.1.0-rc.1 (2026-12-16) the save fix ran there too, first in observe mode and then on. The interface scaler
  ran there once and failed. Loader 12, the loader of 1.1.0, removed it (rule 8a).
- Loader 12 ran there with the candidate 1.1.0-rc.2 (2026-12-17): install, widescreen and the HUD at two sizes,
  the save fix observing, the crash guard, uninstall. One start stayed black once, and the crash guard kept
  Relight's changes out of the next one ([known issues](known-issues.md#movies-are-black-with-widescreen)).
- Loader 13, the loader of 1.2.0, ran there with the candidate 1.2.0-rc.1 (2026-12-18): an update over 1.1.0, a
  fresh install, widescreen and the HUD with a save, the save fix observing, the crash guard, `doctor` as
  administrator, uninstall. No start stayed black. The released 1.2.0 zip ran there afterwards.

What was seen on that PC, and what is still open, is in [testing.md](testing.md) and in
[the known limits](known-issues.md#known-limits-of-120). What no test has run yet is listed under
[Not yet verified](testing.md#not-yet-verified). What the design itself does not do is listed as
[design limits](known-issues.md#design-limits).

## What could go wrong

| Risk | Example | Answer |
|---|---|---|
| The game is damaged | A patch written over the wrong bytes; a half-finished install | Refuse on unknown state; journal; all-or-nothing |
| The damage cannot be undone | Original files overwritten without a copy | Backups outside the game folder; `restore` replays the journal backwards |
| The user's Windows is affected | A machine-wide setting changed; admin rights used | Per-user only; no administrator rights, ever |
| The tool is mistaken for malware | Packed exe, DLL injection, network calls | A plain unpacked exe, source in the open, no network, checksums for every release (and build provenance from the first release made in public), a loader that is built reproducibly and carries version information. A scanner may still flag the loader by its shape, although none flagged the loader of 1.0.0 and one flagged that of the candidate 1.1.0-rc.1: [what they say, and what to do](security.md#what-antivirus-scanners-say-about-relight) |
| A bug report gives a person away | A log with the user's name in a folder path, posted in public | `relight report` replaces user, home folder and PC names; the tool never sends anything |
| The tool *is* a supply-chain risk | A dependency or bundled binary is swapped | Locked dependencies, pinned fingerprints, builds from tagged source in public |
| Saves are lost | A crash loop after a bad patch corrupts a save | Saves are backed up before the first install; crash-loop guard |
| Saves are damaged by a fix | The experimental save fix frees memory the game still uses, while a save is written | Off by default; observe before on; `on` refused on a first install; a fresh copy of the saves first; the warning shown in the plan (rule 8b) |
| The interface is broken by a fix | The HUD pinning moves a control the game does not expect to move, or crashes when the HUD loads | Only a HUD panel at the size Relight set up, checked whole first and moved whole or put back (rule 8a). `--hud original` removes it. The crash guard takes it out after a start that died with it, or that ended within five seconds of the HUD's first change (rule 9). Interface scaling, which failed on the real PC, is removed ([ADR 0020](adr/0020-interface-scaling-removed.md)) |
| The user is left stuck | A state where every command points at another one, or the game cannot start | A way out of every state (rule 4a); `binkw32.dll` is never left missing or without its original |

## The rules

### 1. Refuse on unknown state

The game's exe is identified by its SHA-256 fingerprint, checked against a list built into the tool
(`src/Relight.Core/Profiles/kotor1-steam.json`). No option, file or environment variable can add to that list.
An exe that is not on it is "unknown", and Relight will not change that game. Inside the game, every patch first
compares the bytes it is about to replace with the bytes it expects. If a single one differs, nothing at all is
applied.

The game's video library, `binkw32.dll`, is checked too. It must be a 32-bit library with its own code (not
another mod's proxy), and its export table must be the game's: exactly the functions, under the same numbers,
that Relight's loader passes on. `status` and `doctor` call a library with another table what it is, and it is
never replaced. This comparison cannot see through a file made to look the same from outside, such as another
mod's proxy that exports the same names and resolves them by hand. What protects the game then is the rest of
the plan: it keeps the file it found as "the original" and puts exactly that file back.

The one registry value Relight changes, the game's per-user compatibility settings, is changed only while it is
the plain text Windows writes. A value of another kind is unknown state too (rule 5).

*Enforced by:* `GameTests.One_changed_byte_makes_the_exe_unknown`; `ChangeTests.Install_refuses_and_touches_nothing`
(six cases) and `Install_refuses_a_video_library_it_does_not_fully_cover_or_cannot_read`; the E2E
test `The_real_program_refuses_to_change_a_game_it_cannot_identify`; in the loader, `group_is_stock`
(exercised by `eng/loader-run.ps1`, scenario "one site is one byte off", which has passed in CI on GitHub's
Windows machine since 2026-12-15, with loader 12 on 2026-12-17 and with loader 13 on 2026-12-18).

### 2. Read-only means read-only

`status`, `doctor`, `verify` and `about` change no file, setting or registry value. Their only side effect is a
line in Relight's own log. `report` reads the same things and writes one more file: the zip, where the user says
or on the Desktop (rule 11).

None of them creates or marks a data folder named by `RELIGHT_HOME`. When that folder does not exist yet, they
write no log line either. Only a command that changes something creates that folder and marks it, after the yes.

*Enforced by:* `BehaviourTests.Commands_change_nothing_in_the_game_folder_and_write_only_their_log`,
`Only_a_command_that_changes_something_claims_the_data_folder`
and `EndToEndTests.No_command_changes_a_single_byte_of_the_game_or_steam_folders`.

### 3. Plan, show, confirm, apply

A command that changes something first builds the full list of changes, shows it, and asks. `--dry-run` stops
after showing. Only `y` or `yes` typed at a real terminal counts; piped input is never read. Without a terminal,
with `--no-input`, or with `--json`, the command needs `--yes` and refuses without it.

After the yes it looks again, and stops if anything in the plan moved while the question was on screen: a change,
a backup, a crash-guard reset, a copy of the saves, a setting taken back, or (since 1.2.0) what a compatibility
value the plan names holds now, also one carried over under another name of the folder, whose current value is in
no step. Commands are idempotent: running `install` twice is the same as running it once.

*Enforced by:* `BehaviourTests.Nothing_is_changed_without_a_yes`,
`A_carried_compatibility_value_changed_while_the_question_is_on_screen_stops_the_install`,
`The_question_goes_to_stderr_and_y_or_yes_is_a_yes`, `ChangeTests.Installing_twice_changes_nothing_the_second_time`.

### 4. Journal before acting

```
 plan ──► whole journal written ──► each change: stage, flush, read back, swap in ──► "installed"
          (every step with its        (the game's video library is swapped LAST)
           before and after)

 undo:    video library back FIRST ──► each other step, newest first, only if still Relight's
          ──► anything that could not be put back is listed ──► journal removed last
```

Backups and the journal live under `%LOCALAPPDATA%\Relight`, not in the game folder, so Steam's "Verify integrity
of game files" cannot remove them. Progress is never remembered: what is done is read from the disk, so a run cut
off at any instant can be finished or undone ([ADR 0010](adr/0010-journal.md)). At every instant `binkw32.dll` is
either the game's own file, or Relight's loader with the game's own file beside it, so the game can always start.

Undo never guesses. A file is removed only if it is still exactly what Relight wrote. A setting is put back only
if it still holds Relight's value. A compatibility mode Relight took off goes back beside whatever words the value
holds now. The exception is an older Windows mode (`WINXPSP3`) when another Windows version was chosen for the
game since: two at once contradict each other, so the later choice stays, and the plan and the report say so.

The journal itself is not trusted blindly. It is rejected when it names another folder, or any file that is not
one of Relight's own. "Another folder" is judged by its final path: a junction or link to the same folder is the
same folder, when Windows can tell; otherwise the names are compared as text. A journal is rejected too when it
holds any of these:

- an empty entry;
- a fingerprint that is not a SHA-256;
- an ini change outside `swkotor.ini`, or with a line break, `]` or `=` in a section or key name;
- a registry change for any value but the one named after the game's exe (named by the path of the install;
  reached by another name of the same folder, it is the same exe);
- a removed compatibility mode that is not an old compatibility mode, was not in the value it was taken from, or
  is still in the value Relight left.

The same check runs on a record before it is written: an install whose record would not be believed is refused,
with nothing changed. A file is put back as the game's own video library only if it has the recorded fingerprint
and is a library with its own code, never Relight's loader. `restore` puts the backup of `swkotor.ini` back only
if it has the fingerprint recorded with it, and a read-only flag the user set on the file stays set.

One game folder has one record folder (`games\<id>`), named after the folder's final path, whatever name it is
reached by. This is so since 1.1.0; before, each name had its own. Windows is asked for the final path only of a
drive-letter path, and only a drive-letter answer is taken. A network share or a device path is compared as text,
so a path read from an edited record never makes Windows connect anywhere.

A record folder an earlier version made under one name is used through that name while it holds the record.
Nothing else there decides (copies of saves it left stay where they are), so a new record always goes under the
final path. Two records for one folder, one under each name, are refused, and neither is picked. The advice is
`--forget-record`, which sets both aside. A record accepted through another name of its folder is used under the
name it was read by, so every later step uses the record folder that was checked.

*Enforced by:* `JunctionTests` (simulated PC), `RealLinkTests` and `RealJunctionTests` (real junctions; Windows only: in CI on GitHub's Windows machine since 2026-12-17).

**A power cut.** Every file Relight writes is staged under a temporary name. Its content is pushed to the disk
(`FileStream.Flush(true)`, which is `FlushFileBuffers` on Windows) and read back, and only then is the file
renamed into place. So a file under its real name never holds half of what was written.

What is not guaranteed: the rename itself is not forced to the disk. Windows can do that with `MoveFileEx` and
`MOVEFILE_WRITE_THROUGH`, but .NET offers no way to ask for it without calling Windows directly, and Relight, by
choice, does not. If the power goes within moments of a change, a file may still be the old one, or a
`.relight-new` file may be left beside it, although the output said "done". The journal's own last write
("installed") can be lost the same way. The journal was written and flushed in full before the first change, so
such a PC shows an interrupted install: `relight install` finishes it and `relight uninstall` undoes it, from what
is on the disk.

Two things are written without the flush. One is the copy of the saves, a backup copied file by file and renamed
when complete; after a power cut at that moment, compare it with the saves before relying on it. The other is the
loader's own log when install moves it aside. None of this has been tested with a real power cut.

*Enforced by:* `AtomicFileTests.The_new_content_is_pushed_to_the_disk_before_it_is_renamed_into_place`,
`A_flush_that_fails_leaves_the_old_content_in_place` (the flush is asked for, and a failed one changes nothing);
`ChangeTests.A_crash_at_any_moment_of_install_can_be_undone_exactly_and_the_game_can_always_start`
(and the two tests beside it), `Install_then_uninstall_leaves_the_pc_byte_identical`,
`A_setting_the_user_changed_after_install_is_left_alone`,
`A_crash_at_any_moment_of_an_update_can_still_be_undone_exactly`,
`A_journal_that_names_anything_but_relights_own_files_is_not_believed`,
`CompatibilityModeTests.A_plan_whose_record_could_not_be_read_back_is_refused_and_nothing_is_written`,
`A_mode_is_not_put_back_beside_another_windows_version_the_player_chose_since`, `RealDiskTests`;
`UndoPropertyTests` (install then restore returns the exact starting PC on 300 seeded random
cases, half of them with the install cut off at a random step).

The saves are copied under the name `incomplete-saves-<time>` and renamed to `saves-<time>` only when the copy is
complete, so a copy that was cut short is never offered as a backup. The next install removes leftovers. The
drive is asked for room first.

Ctrl+C is observed only between files of that copy, before anything in the game folder is touched. The copy and
the two file backups are then taken away again, and the command ends with exit code 130. Once the game folder is
being changed, Ctrl+C is not observed.

*Enforced by:* `LifecycleTests.Ctrl_c_during_the_saves_copy_stops_with_130_and_leaves_the_game_folder_untouched`
(a real signal to a real process); `SaveFixTests.Cancelling_the_copy_made_for_the_save_fix_changes_nothing`.

### 4a. A way out of every state

From every state Relight can be in, at least one of `install`, `uninstall` and `restore` makes progress, and none
sends the user in a circle. After any removal, whichever path it took, `binkw32.dll` is the game's own file or
another mod's untouched file. It is never missing, never invalid, and never Relight's loader without the game's
file beside it. `relight_bink.dll` and the backup are deleted only after that holds.

| Found at uninstall | What happens |
|---|---|
| A newer version of the game's own `binkw32.dll` (a game update) | Left as it is; uninstall finishes |
| Another mod's `binkw32.dll` (one that passes calls on to another file, or any library while Relight's loader sits in the game folder under another name) | Left alone, with `relight_bink.dll` and the backup. Uninstall ends "incomplete" (exit 4) and names the way on: remove that mod, or run Steam's "Verify integrity of game files" |
| An emptied or cut-short `binkw32.dll` | Replaced by the game's own |
| Relight's loader, and no copy of the game's file anywhere | Not reported as done: "incomplete", with Steam's file check named |
| Relight's record cannot be read, or was written by a newer Relight | Refused, naming `uninstall --forget-record`. That removes Relight's files by recognising them and sets the record aside as `journal.set-aside-<time>.json` in the data folder. When the record's text still parses (a junction deleted since its install), the high-DPI flag it names is taken off only where the value holds exactly what that install left, only for this game's exe by a full plain path in a record about this game folder, whose folder is this one by another name or no longer exists (never a second copy of the game), and never by writing the record's own earlier value back; the plan names each value taken off, and says so for any other value and a mode the install took off, which are left (since 1.2.0; `StrandedFlagsTests`, `BehaviourTests.Forget_record_after_the_junction_was_deleted_takes_off_only_a_flag_left_exactly_as_installed`). A record set aside is never deleted: a second one in the same second is named `journal.set-aside-<time>-2.json`, then `-3`, and none is overwritten. `restore` refuses with it, because without the record the settings file cannot be restored |
| The game in two Steam libraries and no `--game-dir` | Refused; neither copy is touched. Two names of one folder (a junction left after Steam was moved) are one game, when Windows can tell (`JunctionTests`) |

`install` repairs a missing `relight_bink.dll` from the backup taken at install. If that repair (or any update)
fails while the loader has no game's file beside it, the game's own `binkw32.dll` is put back and `uninstall` is
named. A `swkotor.ini` saved as UTF-16 is refused, not rewritten. A high-DPI setting the user chose (`DPIUNAWARE`,
`GDIDPISCALING`), before install or after it, is left alone and no flag is added next to it.

*Enforced by:* `WaysOutTests` (among them `From_every_state_some_command_makes_progress`,
`After_a_game_update_brought_a_new_video_library_uninstall_finishes_and_install_works_again`,
`Another_mods_loader_is_left_alone_with_the_kept_original_and_the_way_on_is_said`,
`A_video_library_emptied_or_cut_short_is_replaced_by_the_games_own`,
`An_unreadable_record_no_longer_sends_the_user_in_a_circle`,
`With_the_game_in_two_libraries_removal_asks_which_one_and_touches_neither`,
`A_settings_file_saved_as_utf16_is_refused_not_wrecked`, `A_dpi_setting_the_user_chose_is_left_alone`).

### 5. Least privilege

No administrator rights (`asInvoker` manifest). Relight only ever writes to three places:

- the game folder;
- the user's own registry hive, one compatibility value: the word `HIGHDPIAWARE` added, and old compatibility
  modes such as `WINXPSP3` or `640X480` taken off. Each change is recorded and put back by uninstall, also after a
  reinstall under another name of the game folder, which keeps the earlier changes at the value they were made in;
- Relight's data folder.

A mode set for all users (HKLM) is only warned about. Never HKLM, never system folders, never antivirus settings.
Relight will never suggest adding an antivirus exclusion.

The compatibility value is changed only while it is plain text (REG_SZ), as Windows writes it. A value of another
kind (a list, a number) is a state Relight does not understand (rule 1). `install` then refuses with advice,
`doctor` warns (and so does `verify`, when a recorded change names that value), and `uninstall` neither deletes
nor rewrites it, and says so. Each recorded change is judged by the value it names, which is the exe's path in
the record and, under a junction, can be another name of the folder. So the plan leaves out exactly the changes
uninstall leaves alone (`IRegistryStore.ReadValue`; `CompatibilityFlagsKindTests`; the Windows adapter's half,
`RealRegistryValueTests`, passed in CI on Windows on 2026-12-17). A REG_EXPAND_SZ value, which reads as text through
`ReadString`, is still another kind and left alone. A key closed to this user stops the command with exit code 1
and advice, never a crash file (`RegistryRefusal`).

*Enforced by:* `CompatibilityModeTests`, the `OldCompatibilityModes` scenarios of `FaultInjectionTests`, and
`UndoPropertyTests`: the registry value after uninstall is the one before install, byte for byte.

The data folder is `%LOCALAPPDATA%\Relight`. The environment variable `RELIGHT_HOME` moves it; the tests and
`first-test.ps1` use it, and it works in the shipped exe too. Purge and tidy delete Relight's files and empty
folders in the data folder, so it must be a folder of Relight's own. A drive's root or the user's home folder is
refused, and so is any folder that already holds something and lacks Relight's mark. A missing or empty folder is
used. So is one holding nothing but an earlier Relight's data (`games\<id>\...`, `logs` with its logs, the `lock`
file), since version 1.0.0-rc.5 and older wrote no mark. The first command that changes something marks the
folder with `relight-data-folder.txt` (rule 2); purge removes the mark with the folder.

*Enforced by:* `RealDiskTests.Relights_data_folder_is_never_a_drive_root_or_the_home_folder`,
`Relights_data_folder_given_by_variable_is_empty_or_marked_as_relights_own`,
`A_data_folder_from_an_earlier_relight_without_a_mark_is_accepted_and_marked_when_claimed`;
`RemovalTests.Purge_removes_the_mark_relight_left_in_a_data_folder_named_by_variable`.

Relight honours one more variable of its own. `RELIGHT_STEAM_ROOT` names a Steam folder to look in for the game,
before the one the registry names. It exists for testing (the end-to-end tests use it on a PC without Steam in the
registry) and stays in the shipped exe, because it only changes where the game is looked for. A game found
through it passes every check a game found through Steam passes (fingerprint, video library, refusals), and
nothing is written because of it.

`install`, `uninstall` and `restore` refuse a junction or symbolic link where one of Relight's own folders should
be: `relight` in the game folder, and every folder in the data folder from the top down (the data folder itself,
`games`, `games\<id>`, its `backups` and `kept-logs` folders, and `logs`). Writes and deletes there would land in
the folder the link points to.

Where Relight deletes a folder of its own (a copy of the saves, its data for a game), a link inside it is deleted
as a link. Nothing it points to is looked into, changed or deleted, and the tidy of the data folder never looks
into one, a linked `games` folder included. Purge and the tidy remove a linked `backups` or `logs` folder as a
link. Uninstall, and the clean-up of a cut-short saves copy, delete nothing through one. Neither the daily log
nor a crash file writes anything into a linked `logs` folder.

*Enforced by:* `ReparsePointTests` (a link marked in the TestKit's `Faults.Links`, which records any change made
through it; real junctions exist only on NTFS: `RealLinkTests` and `RealJunctionTests` make them in CI on Windows; not tried on a real PC).

Relight refuses to change anything when it runs elevated, that is, with "Run as administrator" while User Account
Control is on, which gives a full administrator token. `install`, `uninstall`, `restore` and `run --resolution`
stop with exit code 3 and the advice to run from a normal terminal, and `doctor` fails its `not-elevated` check.
The reason: an elevated run may belong to another profile. Windows 11's Administrator protection gives elevated
programs an account of their own, so the record and backups would land in another `%LOCALAPPDATA%`, where a later
normal `uninstall` cannot find them.

Whether the run is elevated is read from the process token's elevation type, on Windows only; elsewhere it is
never elevated. Only a full token counts. With User Account Control off, or as the built-in Administrator
account, the token type is the default one and nothing is refused. A token that cannot be read counts as not
elevated. A plain `run` (without `--resolution`) changes nothing and is not refused. It warns on stderr that a game
it starts directly runs as administrator too, and advises starting it from Steam or a normal terminal.

*Enforced by:* `ElevationTests` and `BehaviourTests.An_elevated_run_is_refused_with_exit_3_and_plain_advice`,
against a stand-in. On the one PC tested, `doctor` in an administrator terminal failed its check with "Not run as
administrator" (2026-12-17 and 2026-12-18), so the real token of an elevated run was read; no `install` refused there
(exit 3) is on record.

One exception, asked for by name: `relight report` writes its zip to the Desktop folder, or to the place given
with `--output`. It never overwrites a file that is already there.

### 6. No network

No downloads, no update check, no telemetry, no crash upload. Everything the tool needs is inside the zip.

When the game is Steam's own install, `relight run` asks Windows to open `steam://rungameid/32370`. That starts
Steam, which may then use the network as it always does. That is Steam's doing; Relight itself sends and receives
nothing. For a copy named with `--game-dir`, `run` starts `swkotor.exe` directly. Only Steam's own exe is started:
its fingerprint is checked at the first look and again just before the start, since it may have been swapped
while a question was on screen. `run` never ends the game: Ctrl+C only stops the waiting.

*Enforced by:* `eng/banned/BannedSymbols.Network.txt` (build error on any use of HTTP, sockets or DNS types in
shipped code) and `ArchitectureTests.No_shipped_assembly_references_networking`.

### 7. Bundled binaries are pinned

Anything not built from source in this repository is listed with its version, origin, licence and SHA-256
(`third_party/k1dc/MANIFEST.json`). In version 1 that is Synchro's graphics fix, and nothing else. The tool checks
its own payload against that list before installing it. The loader checks the installed file again, against a
fingerprint compiled into it, every time the game starts, and will load nothing else
([ADR 0011](adr/0011-bundled-binary.md)).

*Enforced by:* `FileFormatTests.The_pin_compiled_into_the_loader_is_the_manifest_fingerprint_of_the_bundled_file`
and `The_bundled_payload_is_readable_checked_and_carries_its_licences`; `eng/native.ps1`
("loader carries the pinned fingerprint"); `eng/loader-run.ps1` ("fix file changed by one byte").

The loader itself is pinned the other way round. `native/LOADER.lock` holds the SHA-256 of the loader that was
reviewed, and the compiler version that produces it. `eng/pack.ps1` builds the loader afresh and packs nothing if
it is not that one. A changed loader needs `pwsh eng/native.ps1 -UpdateLock` and a reason in the commit message.

### 7a. One import slot of the graphics fix, changed in memory

Since 1.0.0-rc.8 the loader changes one thing in the bundled graphics fix after loading it: the fix's import slot
for Windows' `GetProcAddress` points at a function of Relight's. This is the workaround for Intel's OpenGL driver,
which reads the fix's shader programs past their end
([chapter 6](how-it-works/06-why-it-looks-wrong-on-intel.md#relights-workaround-for-intels-driver),
[ADR 0017](adr/0017-wrapping-one-call-of-the-graphics-fix.md)). It was seen working on the real PC, an Intel Arc
laptop, on 2026-12-14.

- The file on disk is not changed. It is shipped exactly as released (MPL-2.0) and checked against its
  fingerprint before it is loaded, as before.
- Only that slot changes, in the fix's own import table, in the game's own process. An import slot is data that
  Windows filled in when it loaded the fix; no instruction of the fix or of the game is changed. Relight writes
  the slot once, in one aligned 4-byte write, and reads it back. An empty slot is refused. A slot that already
  points at Relight's function is left as it is and reported as in, so a second install changes nothing.
- Every name the fix looks up goes to Windows or the driver unchanged, except `wglGetProcAddress` and
  `glProgramStringARB`. Those lead to one change only: a fragment program is handed over as a copy with a zero
  byte after it, at the same length. A driver that follows the OpenGL specification reads exactly what it read
  before.
- Nothing new is imported: the loader still imports exactly nineteen `kernel32.dll` functions.

What fails safe:

- If the fix's image cannot be read, it does not import `GetProcAddress` by name, the slot is empty, or the write
  does not stick, nothing is changed. The log says `k1dc nul guard not in: <why>`, `verify` names it, and the fix
  runs as it would without Relight.
- If no memory can be had for a copy, that program is passed on unchanged and counted (`nomem`).
- If the driver gives no function for the drawing context in use, the call does nothing and is counted
  (`missing`).
- If a start with the fix on still dies, the crash guard (rule 9) applies nothing at the next start, and
  `--graphics-fix off` takes the fix out.

Why this is acceptable: the fix reaches every Windows and OpenGL function through lookups, and the change sits in
exactly one of them, where it can be logged and counted. Changing the file would break its fingerprint and the
promise to ship it unmodified. ADR 0017 weighs the other ways out: a fix by its author, replacement shader files,
another OpenGL library, a fork. On Intel Arc the fix was off by default until the workaround had been seen to
work there (on one Arc PC, 2026-12-14); since 1.0.0-rc.9 it is on by default there too.

*Enforced by:* the simulated end-to-end test of `native/loader/glwrap.c` in `native/tests/host_tests.c`
(a made-up fix image, the real slot search and write, a fake driver that ignores the length; it fails without
the workaround); `eng/native.ps1` (nineteen imports; the test build's words are not in the shipped loader); the
fuzz target `native/fuzz/fuzz_glwrap.c`; the self-test kit's test 5 (a developer tool, Windows only; it passed on
the one PC tested, with 1.0.0-rc.9); and scenarios in `eng/loader-run.ps1` (passed in CI on GitHub's Windows
machine since 2026-12-15, with loader 12 on 2026-12-17 and with loader 13 on 2026-12-18).

### 8. Fail whole, fail loud

If anything inside the game is not as expected, the crash guards are not applied (all four or none) and the game
runs on. The reason goes to `relight\relight.log`, which `relight status`, `doctor` and `verify` show. The
upstream loader could leave a game half-patched and said so only to a debugger. Relight's loader is built so that
this cannot happen ([ADR 0009](adr/0009-own-loader.md)). One limit: Synchro's fix applies its own 28 changes one
by one, by its own rules. Relight reports what the fix logged but does not control it.

The same holds for every group of patches: the crash guards, and widescreen. Widescreen has two more rules. A
size is written into the game only if it is on a list of seven that the installer and the loader share. And it is
applied only if the loader got in before the game's own code ran (the start gate,
[ADR 0013](adr/0013-start-gate.md)). Otherwise it is left out for that start and reported as "too late". No thread
of the game is ever paused from outside.

Two limits of the start gate are decided and stay as they are
([design limits](known-issues.md#design-limits), 1 and 2). When the gate is missed, the crash guards (and the save
fix, when it is on) are still written into code the game may be running; only widescreen is refused. And the
graphics fix is fingerprinted and loaded before the gate is answered.

*Enforced by:* `apply_group` in `native/loader/apply.c`; `native/tests/host_tests.c` (a size off the list builds
nothing; golden bytes for four of the seven sizes, with the two numbers checked at each);
`WidescreenTests.The_installer_and_the_loader_agree_on_the_list_of_sizes`; scenarios in `eng/loader-run.ps1`.

### 8a. Code of ours that the game calls (the HUD pinning)

With widescreen and the HUD pinning on (since 1.0.0-rc.9), the game calls two functions of Relight's from inside
its own: one when a panel starts loading (with its layout's name), one when a panel has finished loading.

An interface scaler used the same two hooks, plus a font hook, up to 1.0.0-rc.8. It was retired for 1.0
([ADR 0018](adr/0018-pin-the-hud-retire-interface-scaling.md)), came back as an experiment in 1.1.0-rc.1
(loader 11, [ADR 0019](adr/0019-interface-scaling-from-a-census.md)), failed in its first run in the real game
(2026-12-16), and is removed in loader 12 ([ADR 0020](adr/0020-interface-scaling-removed.md); see the end of this
section).

The rules for these hooks, each enforced by a unit test against made-up memory:

- Look at everything first, and change nothing unless all of it is as documented.
- Touch only what can be recognised: a HUD panel (its layout's name starts with `mipc`) at the size Relight set
  up, and a control whose function table lies in the game and that belongs to this panel. Any other panel is left
  as the game made it.
- Move a panel whole or not at all (since 1.1.0; [ADR 0018](adr/0018-pin-the-hud-retire-interface-scaling.md),
  amendment for 1.1). Each control must still be as it was first seen (owner, function, rectangle) when its turn
  comes. When one is not, or the game's function misbehaves, or the panel can no longer be written, the controls
  already moved are put back through their own functions, each of which behaved earlier in that panel.
- A control is not put back, and stays moved, when it no longer stands where it was moved to, when its function is
  the one that misbehaved, or once any call has misbehaved. The panel then still gets its new size, and the log's
  reason says that some controls stay moved. After any misbehaving call the hooks stop for that game start, and
  the function that misbehaved is never called again. After a misbehaving call while putting back, no further
  call is made at all. The control the function misbehaved on is as that function left it (the same in 1.0).
- Never the same panel twice, never from inside another call of ours, never on a second thread.
- No files, no memory allocation, no waiting, no floating point. Notes go to a ring that the loader's thread
  writes to the log.
- The wrapper restores every register and the flags before the game's own instructions run.

What this cannot guarantee: that the documented offsets are right for this game. If they are wrong in a way the
checks do not see, the game can crash when the HUD loads. The HUD pinning moves controls and makes the few that
reach across the layout wider or taller. It changes nothing else of a control, and
`relight install --hud original` removes it with one command. Seen on the real PC (2026-12-14, version 1.0.0-rc.9,
with that version's rule): the offsets held, 67 controls were moved, and the game ran through combat, dialogue,
saving and loading.

**The interface scaler, removed.** Its first run in the real game (1.1.0-rc.1, 2026-12-16, seen on the real PC)
showed why stopping it did not lead back to the original game. Besides the hooks, it changed numbers in the
game's code once, at start, before the game runs: the centring of the 640x480 frame, the mouse's mapping into it,
the row heights. Code is never written while the game's threads run ([ADR 0013](adr/0013-start-gate.md)), so a
stop could not put those numbers back. The scaler stopped at the first panel, every panel stayed at its own size,
and clicks landed beside the buttons. Nothing on disk and no save was harmed.

Loader 12 has none of it: no scaler, no observe of the interface, no font, row or line-breaker group. What an
earlier version left behind is read safely ([ADR 0020](adr/0020-interface-scaling-removed.md)):

- Loader 12 ignores the `ui` line of a `relight.cfg` of 1.0.0-rc.8, and the `ui`, `uifonts` and `uirows` lines of
  1.1.0-rc.1. A loader of 1.1.0-rc.1 (11), or of 1.0.0-rc.8 and older (7 and older), still in place may act on
  them. `status` words its note by the loader in place and says so then, and `relight install` takes the lines out
  and puts in loader 12. They are never "unknown" and never damage.
- `--ui-scale` is an unknown option (exit 2) and changes nothing.
- An older loader's `applying ui` still counts for the crash guard (rule 9).

*Enforced by:* `test_call_sites`, `test_ring`, `test_layout_names`, `test_ui_two_threads`, `test_hud_shape`,
`test_hud` and `test_hud_refusals` (fake HUD panels; every refusal leaves the panel untouched; a control that
changes on the way, or a call that misbehaves, puts back what was moved; a panel that is not a HUD is left alone;
two threads that call a hook in the same instant), `test_cfg_old_ui_keys` (old interface lines change nothing)
and `test_fix_kinds` (the scaler's fix kind, and any kind the loader does not know, builds nothing) in
`native/tests/host_tests.c`; the fuzz target `native/fuzz/fuzz_ui.c`; `eng/native.ps1` ("no floating-point or SSE
instruction in the loader": the built DLL is disassembled and searched). For what an earlier version left behind:
`OlderScalerTests` (the legacy keys with no effect, the note worded by the loader in place, a plain install taking
the keys out, an older loader's guard and words still read, advice that never names `--ui-scale`), the contract
cases with old interface lines in `tests/contract/cfg` (both readers),
`BehaviourTests.Ui_scale_is_removed_and_is_an_unknown_option_now`, and
`UpgradeTests.A_folder_left_by_rc1_with_the_scaler_on_is_in_order_and_a_plain_install_takes_the_scaler_out`.

### 8b. The save fix (experimental)

The save fix is the one place where code of Relight's gives memory back to the game, inside the game's routine
that writes a save. If it is wrong for this game, it can damage the save being written, including an older save
being overwritten. So ([ADR 0016](adr/0016-fixes-from-kmrp-research.md)):

- It is off by default. It goes in only when `relight.cfg` says `savefix=2` (observe) or `savefix=1` (on), as its
  own group, and only if the six original bytes at `0x005DDE32` match.
- **observe** frees nothing. It writes to the log, once, the evidence a person needs to judge the fix, and counts
  what it sees.
- **on** is refused on a first install: the game is to be observed first. It is also refused, naming what is
  missing, unless both of these hold:
  - The last start's log shows an observe run over two saves or more that ended with a normal exit, with buffers
    looked at, none handed out again and none changed. The counts must not be stale: past the log's size limit
    they are written only at exit.
  - Windows' Fault Tolerant Heap is off for the exe. It can hide the very fault observe looks for, and `doctor`
    warns about it.

  The one exception is a `relight.cfg` that already says `savefix=1` (a hand edit). Then `on` switches nothing on
  and is not refused. It shows the warning the hand edit skipped, and makes a copy of the saves unless one made
  before the save fix is there. Switching the fix on makes a fresh copy of the saves,
  `saves-<time>-before-save-fix`, and the plan shows the warning in plain words, including that saves made later
  and Steam Cloud copies are not protected.
- In **on**, a pointer is freed only if it is not null, 8-aligned, outside the game's own image, not within a
  megabyte of the current stack, and readable. The function it calls must lie in the game's code and be called
  from at least fifty places, or the fix does not go in. The call goes through generated bytes that put the stack
  back themselves. If the function does not leave the stack as a one-argument C function does, the fix switches
  itself off for the rest of the run and says so. The call into the game leaves the thread's last-error value as
  it was.
- A crash while saving comes after the crash guard has stopped watching. So `verify` flags a log with the fix on
  and no `exit` line. A Windows crash record with code `c0000374` (heap damage) with the fix on gets the advice to
  switch it off now.
- Every switch from off or observe to on makes a fresh copy, whatever older copies exist. Only when the fix is on
  already and a copy from before it exists is none made; the plan then names that copy and when it was made.
- A `savefix=1` written into the file by hand gets no copy and no warning; `status` shows it as ON. Switching it
  on with `--save-fix on` afterwards still makes the copy, unless a copy from before the save fix already exists.
- `verify` reads observe's counts as a sign of a forgotten buffer only when buffers were really looked at over at
  least two separate saves. Otherwise it says nothing could be judged yet. The loader writes its last counts when
  the game exits, so a save made just before quitting counts.

This handler is the one exception to the rule "no memory work in code the game calls"
([ADR 0016](adr/0016-fixes-from-kmrp-research.md)). One limit is decided and stays: observe mode has no proof that
a buffer is still in use, so a clean observe run is evidence, not proof
([design limits](known-issues.md#design-limits), 3).

*Enforced by:* `SaveFixTests` (among them `Switching_it_on_with_a_first_install_is_refused_but_observing_is_not`,
`Switching_it_on_warns_in_plain_words_and_copies_the_saves_as_they_are_now`,
`A_save_fix_written_into_the_settings_by_hand_is_said_so`); `test_savefix` and `test_cdecl_thunk`
in `native/tests/host_tests.c` (each seen to fail with the fix never switching itself off, with one wrong
original byte at the site, and with the stack check dropped);
`BehaviourTests.A_heap_fault_with_the_save_fix_on_gets_the_plainest_advice`; the fuzz target
`native/fuzz/fuzz_savefix.c`; the self-test kit's test 4 (a developer tool with a stand-in game; it passed on the
one PC tested, with 1.0.0-rc.9); and scenarios in `eng/loader-run.ps1` (in the stand-in game on GitHub's Windows
machine, passed in CI since 2026-12-15, with loader 12 on 2026-12-17 and with loader 13 on 2026-12-18).

The save fix was first applied in the real game with 1.1.0-rc.1, on one PC (2026-12-16). Observe over three saves
saw no buffer handed out again or changed, and `on` gave 25 back over three sessions, with saving and loading as
usual.

### 9. Kill switch and crash guard

`enabled=0` in `relight\relight.cfg` turns the loader off without uninstalling; a missing or unreadable file
means off. `k1dc=0`, `memfix=0` and `hud=0` switch off the graphics fix, the crash guards and the HUD pinning one
by one.

The file is meant to be edited. The tool reads it exactly as the loader does: the tests of both read the same 40
contract cases, and 10,000 generated files checked by one digest. A hand edit the loader honours counts as
installed, with a note. A line the loader would ignore, or does not know, is reported as damage, naming that
line. The exception is the interface lines of an earlier version (`ui`, `uifonts`, `uirows`; rule 8a). Loader 12
takes nothing from them, so they are a note, not damage, and `relight install` takes them out. Uninstall removes
the file whatever it holds.

If the loader cannot create its log, it applies nothing on that start, so nothing is ever done that cannot be
told afterwards. It also stops, changing nothing, when the log breaks after its `applying` line (a line has not
reached the file: a full disk, a handle gone bad). It stops before it loads the graphics fix or patches anything,
since the next start's crash guard could not see that start. A stand-in scenario covers that stop, using a log
fault that only the test loaders have; it passed in CI on 2026-12-17. It was tested in the stand-in game only: no
start in the real game has broken its log.

The loader also guards against a start that dies with its changes in. It writes three kinds of line to its log:

- `applying t=<ms>` before it changes anything, and before it loads Synchro's graphics fix. The fix applies its
  own changes as it loads, and the game runs with them while the loader waits for its code.
- `healthy` after half a minute.
- `exit t=<ms>` on a close.

The times are milliseconds since Windows loaded the loader, at the start of the game's process. If the previous
log has `applying` and neither of the others, that start died early.

So did a start whose `exit` came less than ten seconds after `applying`. The game's 2004 C runtime turns a crash
into an orderly close, so the loader still writes `exit`, and nobody quits the game before its opening logos are
over. On the tested PC with 1.0.0-rc.5, crashes 1 and 3-4 seconds in were each logged as `exit`. Such a quick
exit counts only with `gate reached` between `applying` and `exit`. The gate is set on every start that changes
anything, so that line proves the game's own code ran. Without it (or with `gate missed`) a quick exit is no
strike. Started directly, the first process is often Steam's wrapper handing the start on to Steam, and a DRM
message closed at once looks the same; counting those would switch Relight off after two direct starts. A crash
before the gate is then left to `verify`'s Windows-record check. A close after ten seconds is no strike.

A log without the times (loader 5 and older) keeps the old meaning. Up to loader 4, `applying` came only after the
graphics fix and the wait, so a crash in between was no strike; loader 5 fixed that. Then:

```
 one such start        -> this start applies nothing; the game runs as if Relight were not there
 next start            -> tries again
 two in a row          -> stays off until `relight install` is run (it removes the log)
```

The HUD pinning is judged on its own, by two rules. A third, from loader 11, is still read in that loader's logs
(below).

The first rule (since 1.0.0-rc.9): a start that died before `healthy` with `applying hud` in its log switches only
the HUD pinning off, at once, until `relight install`. The loader then writes `hud skipped: ...`, and everything
else goes in as usual. The line is written when the HUD is first changed, not when its hooks go in, so a death
before any HUD has loaded counts as an ordinary start that died. Since loader 9 the line comes in time: the
loader's thread writes it within a quarter of a second of the first change, and the loader writes it when the
game ends if it is still missing. In loader 8 it came with the panel notes, up to five seconds late, and not at
all when the game died first, so the rule almost never applied.

The second rule, new in loader 9, catches a crash that the first rule cannot see. Loader 9 writes the line as
`applying hud t=<ms>`, at the moment the HUD is first changed. Five seconds later, if the game is still running,
it writes `hud held`. A log with `applying hud t=` and no `hud held` after it means the game ended within those
five seconds. That counts whatever came before it in the log, also after `healthy`. The next start then leaves
the HUD pinning off (`ui=off`, `hud skipped: ...`) until `relight install`. Nothing else is switched off, and no
strike is counted.

Up to 1.0.0-rc.8 the first rule applied to the interface scaler (`applying ui`). An older log with `applying ui`
is still read that way.

The third rule came with loader 11's scaler and observe, whose code ran on every panel for the whole session. A
log with `applying ui` (and `applying t=`, from loader 6 on) that has no `exit` keeps the interface step off. That
covers a crash at any time, or the game ended from Task Manager. Loader 12 never writes `applying ui`, but still
applies the rule to a log loader 11 left behind. The next start then leaves the HUD pinning off (`ui=off`,
`hud skipped: ...`), and a plain `relight install` resets the guard and puts the pinning back. No strike is
counted. A crash that the game's C runtime turns into an orderly close writes `exit` and is not caught by this
rule.

`relight status`, `doctor` and `verify` say which of these happened and what to do, at once. A start that died
(`applying`, then neither `healthy` nor `exit`, or `exit` within ten seconds past the gate, and the game not
running) is a warning the first time and a failure the second time in a row. A guard that has switched Relight
off is a failure with "run relight install". When `install` resets the guard, it keeps the old log as
`relight\relight.previous.log` and moves the one kept before to `relight\relight.previous2.log`. These two
generations, which the loader reads neither of, let the evidence survive the repair and the next one. A third reset
would overwrite `relight.previous2.log`: that one file goes to the data folder first, as below. `report` includes
both.

Uninstall, `restore` and `uninstall --forget-record` keep the game's logs too (since 1.2.0; until 1.1.0 they
deleted them). `relight\relight.log`, the two kept generations, `relight\relight.died.log` (loader 13 writes it)
and `logs\K1DriverCompat.log` go to `games\<id>\kept-logs\<UTC time>\` in the data folder, one folder per
removal:

- only the files removal deleted before are kept; one that was there before install stays where it is, as before;
- a log that is a link (a junction or symbolic link) is deleted as a link and never read;
- each copy is written like every file Relight writes (staged, flushed, read back and compared with what was read),
  and only then is the log deleted from the game folder;
- a log longer than 1 MiB is kept by its last 1 MiB, and the result says so;
- a copy that fails falls back to deleting the log, as before, with a note that says so and what to check; it never
  leaves the removal unfinished. A log that cannot be deleted from the game folder still leaves it unfinished, as
  before, and its checked copy stays;
- the newest three folders stay, the one just made always among them. Older ones are deleted, and only folders named
  as such a set, inside `kept-logs`; one that is a link goes as a link. The install plan of such a reset says so, and
  so does the uninstall plan;
- `--purge` keeps nothing and removes the folder.

The order of a removal stays the same: every change undone first, then the logs, then the check that the loader is
not left without the game's file, then the record.

Loader 13 also keeps the log of a start that died before the next start replaces it. Only on a start the guard
skips because the start before it died, the loader's thread (never `DllEntry`) copies the old log to
`relight\relight.died.log`, inside the game's `relight` folder, before it creates its new log. It copies at most
the first MiB and uses no Windows function it did not import already. A copy that fails stops nothing: the start
goes on and the new log is written, and it says what became of the copy. The guard's decision is unchanged: the
copy is made after it, from the same path reopened on the loader's thread, and is never read by the loader.
Checked by host tests and the `guard` fuzz target; stand-in scenarios passed in CI on Windows (2026-12-18, run 50369265580),
and the copy was made on the one test PC in the PC check of loader 13 (1.2.0-rc.1, 2026-12-18), by the maintainer's account. `relight report` takes the file (names replaced), and uninstall moves it to the data folder's
`kept-logs` with the other logs; `--purge` deletes it.

The limits, said plainly:

- A crash after the first half minute is not noticed by the guard, with one exception for the HUD: a game that
  ends within five seconds of the HUD's first change is noticed at any time, for the HUD pinning alone. "Ends"
  means the process. A crash that leaves an error window open for longer is not seen by this rule, and a game the
  player closes in those five seconds counts too (`relight install` switches the pinning back on). So a crash
  more than five seconds after the HUD first appeared, and after the first 30 seconds, is not counted. `verify`
  then reads Windows' crash record, and with the HUD pinned it advises `relight install --hud original`.
- Ending the game from Task Manager or with Steam's Stop button in its first half minute counts as a strike.
- A start that the game's own C runtime ends after its first ten seconds is an orderly close to Windows. That is a
  message box such as "R6025 pure virtual function call" or "abnormal program termination", then the game closes.
  The loader writes `exit`, and it counts as a good start, not a strike. The loader cannot tell that from a quit:
  Windows sets the process's exit code only after every DLL has been told the process is ending, so at that moment
  it still reads "still running". This is a [design limit](known-issues.md#design-limits), 4. Since 1.2.0 `verify` then also treats
  older Windows records as past (other than heap damage with the save fix on). Limits 7 and 8 there
  are the two of the HUD rule: `hud held` proves that the process lived five seconds, not that the game answered,
  and the rule ends five seconds after the HUD first appeared.

`verify` closes part of that gap afterwards. A Windows crash record of the game between the log's start (its last
write minus the time on `exit`) and its `exit` makes "Last game start" say the start crashed, whatever the log
ends with; the guard's count does not change. The next start replaces the log. Since loader 13, when the guard counted
the start as died, that next start first copies the old log to `relight\relight.died.log`; any other crash's lines
are lost unless `relight report` is run first. The advice after a crash says so.

*Enforced by:* `rl_guard` (`native/loader/guard.c`) with its cases in `native/tests/host_tests.c`
(`test_guard`, `test_guard_ui`, `test_guard_long_log`, `test_guard_pieces`: the log read in pieces
cut anywhere) and the fuzz target `native/fuzz/fuzz_guard.c`; the shared cases in
`tests/contract/guard`, read by `test_guard_contract` and by
`ContractTests.Every_guard_case_is_read_as_the_loader_reads_it` (the tool's `LoaderRun.DiedAfterApplying`
says what `rl_guard_died` says, the times included); the scenarios "applying is written
before the graphics fix is loaded" and "an exit three seconds after applying is a start that died" in
`eng/loader-run.ps1` (passed in CI since 2026-12-15, with loader 12 on 2026-12-17 and with loader 13 on 2026-12-18);
`WidescreenTests.Install_resets_the_crash_guard_and_only_install_does`, `KeptLogsTests` (the logs a removal and a
third reset keep),
`Trouble_at_the_last_start_is_reported_with_advice`,
`A_start_that_died_is_reported_at_once_and_its_log_survives_the_repair` and
`A_crash_guard_that_has_switched_relight_off_says_so_and_how_to_switch_it_back_on`;
`BehaviourTests.A_windows_crash_record_during_the_last_start_makes_it_a_crash_though_the_log_ends_in_exit`,
`A_crash_of_another_start_or_a_log_without_times_leaves_the_last_start_as_it_was` and
`Editing_the_settings_file_as_the_guide_says_is_not_damage_and_install_keeps_it`;
`ContractTests` and `test_cfg_contract`. For a log loader 11 left behind:
`OlderScalerTests.A_session_of_loader_11_with_the_scaler_that_ended_without_exit_keeps_it_off_and_verify_says_so`
and `A_plain_install_after_loader_11s_guard_judged_the_interface_resets_the_guard_and_takes_the_keys_out`, the
guard cases of loader 11 logs in `tests/contract/guard`, and the scenario "a start of loader 11 that died with the
scaler in" in `eng/loader-run.ps1` (Windows only; passed in CI on 2026-12-17). For the log that breaks after
`applying`: the scenario "the log breaks after its first line: applying is written, then nothing is loaded or
changed" in `eng/loader-run.ps1` (Windows only, with the test loaders' log fault; passed in CI on 2026-12-17).

### 9a. The screen is asked before the game's size is written

The game does not check what it is told. Given a size, colour depth and refresh rate that the screen does not
offer together, it silently falls back to a small 4:3 size. So `relight install` reads the screen's modes. It
refuses a widescreen size the screen lacks, and writes a refresh rate the screen offers at the size the game will
ask for (60 when offered). `doctor` warns when the saved size is not a mode of the screen now connected.

*Enforced by:* `WidescreenTests.A_size_that_is_not_on_the_list_or_not_offered_by_the_screen_is_refused`,
`The_refresh_rate_written_is_one_the_screen_offers_at_that_size`,
`Doctor_warns_when_the_screen_cannot_show_what_the_game_is_set_to`.

### 9b. What Windows recorded is only read

On Windows, `verify` and `report` read two of Windows' logs, the newest five entries of each kind (crash, hang,
refusal) within seven days, so that hangs or crashes never push a refusal out:

- the Application log: event 1000 of "Application Error" and event 1002 of "Application Hang" naming
  `swkotor.exe` (of a hang only the program, the process number, its start and the hang type are kept; the
  exe's path and the report id are not);
- the code-integrity log: events 3033 and 3077 naming `binkw32.dll` or the graphics fix.

They only read, through the `System.Diagnostics.EventLog` package, never by starting another program. A log that
cannot be read, which may be so for an ordinary user, gives an empty answer, never a failure of the command.
Elsewhere the check says "Not on Windows". What is read goes into the report as `windows-record.txt`, with names
replaced. Windows' own reports of crashes and of hangs (`AppCrash_` and `AppHang_` folders of `swkotor.exe`) are
read in the same way, the same checks for both. A hang is never counted as a crash: `run`'s `crash` stays `null`.
A refusal that is not over stays a `Fail` also when a hang or a crash came after it (the game then ran without the
refused file); the later record is named in the same row, and a heap-damage crash after the install with the
save fix on keeps rule 8b's advice to switch it off first.

*Enforced by:* `BehaviourTests.Verify_says_what_windows_recorded_about_a_crash_and_whose_file_it_was`
against a stand-in record; `HangRecordTests` (the owner's hang event of 2026-12-17, its matching to a start, the
report's entries). The real reading has run on one PC only (`verify` there, 2026-12-14; the report of 2026-12-18 with 1.2.0-rc.1
read the hang record of 2026-12-17).

### 9c. A fault in Relight itself

Anything Relight did not expect ends in one sentence, not a stack trace: exit code 70, with the details in
`logs\crash-<time>.txt` in its data folder and the user's and the PC's names taken out. The crash file is created
new: an earlier file of the same second is never overwritten, and the next gets `-2`. A file in use, or a folder
Relight may not write, is exit code 1 with advice. In `--json` mode the same is printed as an `error` object
([json.md](json.md)). Relight's own logs and crash files older than 30 days are deleted when it next writes its
log.

*Enforced by:* `BehaviourTests.A_fault_in_relight_itself_writes_a_crash_file_without_names_and_exits_70`
and `In_json_mode_an_error_is_an_object_too` (seen to fail with the handler removed),
`A_crash_file_never_overwrites_an_earlier_one_from_the_same_second`.

### 10. Nothing of the game in the repository

No game files and no real game bytes, not even in tests. Fixtures are synthetic
(`tests/Relight.TestKit/FakeExe.cs`). Names and numbers derived from the game's files are allowed, as facts about
them: the profile's fingerprints and offsets. (1.1.0-rc.1 also carried a census of the game's interface panels,
names and rectangles only; it went with loader 12.) KMRP is read on the web, in its public repository. It is
untrusted input: it is read, never built or run.

### 11. What is left behind, and what leaves the PC

After `uninstall` or `restore`, these things of Relight's stay on the PC, in `%LOCALAPPDATA%\Relight`:

- the copy of the saves made before the first install, and the one made before the save fix was switched on, if
  it ever was;
- Relight's own logs and crash files;
- the game's logs of its last starts, kept by the removal in `games\<id>\kept-logs` (rule 9), the newest three
  sets;
- a record set aside by `--forget-record`.

The output says where they are. The copies stay because a copy of someone's saves is not Relight's to delete
unasked.

`--purge` also removes Relight's record and logs for the game, but never a record set aside by `--forget-record`
(rule 4a); the plan says it is kept and where. `--delete-saves-backup`, which is only accepted together with
`--purge`, also deletes those copies of the saves. Both are shown as steps of the plan and need the same yes as
every change.

After both, nothing of Relight is left for the game, apart from a record set aside. One more folder may stay: when
the game folder is reached by two names and an earlier version made a record folder under the other name. A purge
through that name removes it, while that name still leads to it.

The tool's own daily logs go last, as a step of the same plan, once no game is on record any more. Only files
named `relight-*.log` and `crash-*.txt` in its `logs` folder are deleted, and a folder is removed only if it is
then empty, so anything else found there is left alone. This happens while the command still holds its lock; the
data folder itself, which holds the lock's file, goes right after. What cannot be removed is said, and the command
ends "incomplete" (exit 4), never "done". Nothing is written after that. With `--purge` alone only the saves copy
stays.

None of this happens unless the plan was shown, confirmed and carried out: "nothing to do" deletes nothing. No
command ever touches the saves in the game folder. Purge refuses to remove the record of a game in which Relight
is still installed.

Nothing leaves the PC by Relight's doing. `relight report` writes one zip to the user's own disk and sends
nothing. Before anything goes into the zip, these are replaced:

- the user name, the home folder and the PC name, by `<user>`, `<home>` and `<pc>` (also in the spelling JSON
  gives them);
- any other account's folder under `Users`, by `<user>`;
- the organisation in a work OneDrive folder, by `<org>`.

The command lists every file it put in, and tells the user to look before attaching the zip anywhere. People post
reports in public, so a report must not name them. What it cannot promise: a game folder path outside the home
folder is kept as it is.

*Enforced by:* `KeptLogsTests` (the logs kept, by a removal and by the crash guard's reset; a link deleted unread; a
copy that fails part way; the newest three sets; a purge keeps nothing),
`RemovalTests.Purge_removes_the_record_and_keeps_the_saves_copy_unless_told_otherwise`,
`Purge_with_the_saves_copy_leaves_nothing_of_relight_on_the_pc`,
`Purge_refuses_to_drop_the_record_of_a_game_that_is_still_installed` and
`Names_are_taken_out_of_a_report`,
`HangRecordTests.The_report_takes_only_set_named_folders_and_known_log_names_from_kept_logs_and_follows_no_link`
(a report takes kept logs only from set-named folders and by their known names, so no name of someone's own
becomes an entry name, and follows no link there; the `games` folders above `kept-logs` are read as
`journal.json` is); the snapshots `uninstall.purge.*.txt`.

## Mistakes this design is built not to repeat

These come from the history of the projects Relight learns from: KMRP's changelog and audits, and a read-through
of KotOR Patch Manager's runtime (2026-12-12).

| What went wrong elsewhere | Relight's rule |
|---|---|
| The record was written after the change; a kill in between left files nobody owned | The whole journal is on disk before the first change |
| A backup was stored before its fingerprint; a kill left a backup that blocked later installs | A backup is written, read back and compared before anything relies on it |
| Every update lost the player's settings (whole-file restore) | Settings are put back key by key, only where the value is still ours. When nothing but Relight's values changed in the file, its backup goes back whole, with the same result byte for byte. `restore` is the explicit whole-file option |
| The first failed delete stopped the rollback, and it still reported success | Undo steps are independent; failures are listed; the journal stays; exit code 4 |
| The tool said "patched" after Steam had put the game's file back | State is read from the disk on every command |
| A hook failed and the earlier hooks stayed | All or nothing in the loader |
| Failures were only visible in a debugger | A log file, shown by `status`, `doctor` and `verify` |
| Run-time files of the bundled fix were left behind after uninstall | They are removed unless they were there before install |
| A compatibility setting in the registry could not be restored after a folder move | The value name is recorded; only the one word Relight added is removed, and each mode it took off is put back |
| The patch sometimes landed after the game had read its settings, and nobody was told | The start gate holds the game's first own call; if it is missed, widescreen is not applied and the log says "too late" |
| The game ran at a size the screen did not offer, unreadable | The screen's modes are read before a size or refresh rate is written |
| Threads were paused from inside the process while patching | Nothing is paused; the game's one thread waits inside a normal call |

## For releases

A release is an unpacked, uncompressed, untrimmed single exe with a version resource, icon and manifest; a loader
whose fingerprint is locked; SHA-256 checksums (`SHA256SUMS.txt`); the licence texts of everything inside; and a
software bill of materials. From 1.1.0, the first release after the repository became public, it also has build
provenance. 1.0.0 was built while the repository was private and has checksums only. Version 1 is unsigned
([ADR 0015](adr/0015-signing.md)).

Before publishing, the maintainer scans the files with Microsoft Defender and uploads them to VirusTotal. What the
scanners said is in [security.md](security.md#what-antivirus-scanners-say-about-relight). The self-test kit is
not part of a release. See [releasing.md](releasing.md).
