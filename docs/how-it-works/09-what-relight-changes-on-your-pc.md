# 9. What Relight changes on your PC

Status: written 2026-12-12 (M1), rewritten the same day for M2. `install`, `verify`, `uninstall` and
`restore` now exist. They are tested against a fake game on the development Mac, in memory and on a real
disk folder, including a crash at every step. They have **not yet been run on a Windows PC or against the
real game**. M3 and M4 will add files; each will get a row here.

A mod should be able to say exactly what it puts on your computer and how to take it away again. This
chapter is that list.

## The commands

| Command | Changes anything? | What it does |
|---------|-------------------|--------------|
| `relight`, `relight about` | no | start screen; credits and licences |
| `relight status` | no | the game, its exe, the video library, Relight's state, other mods, settings |
| `relight doctor` | no | health checks with advice |
| `relight verify` | no | compares an install with its record and backups, and reads what happened at the last game start |
| `relight install` | **yes** | installs; run again it repairs (after a Steam file check, an interrupted run, antivirus removing the loader) and updates |
| `relight uninstall` | **yes** | removes Relight and puts back what it changed |
| `relight restore` | **yes** | uninstall, and also puts `swkotor.ini` back byte for byte as it was before install |

Options for the three that change things: `--dry-run` (show the plan and stop), `--yes` (do not ask),
`--no-input` (never ask; refuse instead). `relight install` also takes `--without-graphics-fix` and
`--without-crash-fixes`.

| Exit code | Meaning |
|-----------|---------|
| 0 | done, nothing to do, or a dry run |
| 1 | failed and everything was undone; or `verify` / `doctor` found a problem |
| 2 | the command line was not understood |
| 3 | refused: nothing was changed |
| 4 | something could not be put back; the output lists what |
| 130 | cancelled (Ctrl+C, or the question was answered with no) |

## What the read-only commands read

Two terms first. The **registry** is Windows' own database of settings. **HKCU** (`HKEY_CURRENT_USER`) is
the part that belongs to your user account; **HKLM** (`HKEY_LOCAL_MACHINE`) is the part shared by the whole
computer, which only an administrator may change.

| What is read | Where | Why |
|--------------|-------|-----|
| Steam's folder | registry value `SteamPath` under `HKCU\Software\Valve\Steam` | to find Steam |
| Steam's library files | `steamapps\libraryfolders.vdf` and `steamapps\appmanifest_<id>.acf` | to find the game folder (skipped when you give `--game-dir`) |
| The game folder | `swkotor.exe` (size and SHA-256 fingerprint, chapter 2); whether files of known mods are present | which build this is; what else is installed |
| `swkotor.ini` | the game folder | to show the current screen and graphics settings |
| One compatibility value | `HKCU\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`, the value named after the full path of `swkotor.exe` | to warn if an old-Windows compatibility mode is set |
| The list of running programs | Windows | to see whether the game is running |
| `binkw32.dll` and `relight_bink.dll` | the game folder | whose video library this is: the game's, Relight's loader, or another mod's |
| Relight's record of an install | `%LOCALAPPDATA%\Relight\games\<id>\journal.json` | whether Relight is installed, and whether the files still match |
| Two log files | `relight\relight.log` and `logs\K1DriverCompat.log` in the game folder | what happened the last time the game started |

The only thing these commands write is the tool's own log: one text file per day, `relight-<date>.log`, in
`%LOCALAPPDATA%\Relight\logs`. (`%LOCALAPPDATA%` is your account's folder for program data, usually
`C:\Users\<you>\AppData\Local`.) If the log cannot be written, the command carries on without it.

```
   relight status / doctor / verify

   HKCU\Software\Valve\Steam ───────────┐
   Steam library files ─────────────────┤
   game folder: swkotor.exe, mod files ─┤ read only     ┌──────────┐      report on screen
   swkotor.ini ─────────────────────────┼──────────────►│ relight  │ ───► (or --json)
   HKCU ...\AppCompatFlags\Layers ──────┤               └────┬─────┘
   Relight's journal, the two logs ─────┤                    │
   running programs ────────────────────┘                    │ the only write
                                                             ▼
                                              %LOCALAPPDATA%\Relight\logs\relight-<date>.log
```

## What install puts on the PC

| Place | Item | Change | On uninstall |
|-------|------|--------|--------------|
| Game folder | `relight\k1-modern-driver-compatibility.asi` | added: Synchro's graphics fix, unmodified (chapter 6) | removed, if its fingerprint is still the one installed |
| Game folder | `relight\relight.cfg` | added: three lines, `enabled=1`, `k1dc=1`, `memfix=1` | removed, same rule |
| Game folder | `relight\LICENSES.txt` | added: licence texts for the installed files | removed, same rule |
| Game folder | `relight_bink.dll` | added: a copy of the game's own `binkw32.dll` (chapter 4) | removed, but only after `binkw32.dll` is the game's own again |
| Game folder | `binkw32.dll` | replaced by Relight's loader. **Last step of install, first step of uninstall** | the game's own file is put back |
| `swkotor.ini` | `V-Sync=1` and `RefreshRate=60` in `[Graphics Options]` | set, and nothing else in the file is touched. Skipped, with a note, if the file does not exist yet or is read-only | each key goes back to its old value, if it still has Relight's |
| Registry, HKCU | `Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`, the value named by the full path of `swkotor.exe` | the word `HIGHDPIAWARE` is added, so Windows does not scale the picture a second time. Other words in the value stay | the word is removed, if Relight added it |
| `%LOCALAPPDATA%\Relight\games\<id>\` | `journal.json` | the record of the install (below) | deleted last, only when everything else went back |
| same, `backups\` | `binkw32.dll`, `swkotor.ini` | copies made before the first change | deleted with the journal |
| same, `backups\` | `saves-<date>-<time>\` | a copy of your `saves` folder, made before the first install | **kept**; Relight never deletes it |

`<id>` is a short code made from the game folder's path, so two copies of the game get two records.

Written later, when the game runs, not by the tool:

| File | Written by | On uninstall |
|------|-----------|--------------|
| `relight\relight.log` | Relight's loader, at every game start | removed |
| `logs\K1DriverCompat.log`, `K1DriverCompat.ini` (and `.toml` files of the same name, if any) | the graphics fix | removed, unless the file was already there before install |

The graphics fix also turns on Soft Shadows and Frame Buffer in the game's settings on its first run. That
change is the fix's, made while the game runs, so `uninstall` does not see it. `relight restore` puts the
whole `swkotor.ini` back from the backup and so undoes it too.

The record and backups live outside the game folder on purpose. Steam owns the game folder and may replace
or remove files in it. It does not look in `%LOCALAPPDATA%\Relight`, so the record survives a Steam repair.

## What Relight never touches

| Never | Detail |
|-------|--------|
| `swkotor.exe` on disk | read and fingerprinted, never written, replaced or renamed (chapters 1 and 3). A test checks its bytes and its timestamp after install, repair and uninstall |
| System folders | nothing in `C:\Windows` or `Program Files` outside the game folder |
| HKLM | no computer-wide registry setting; only the one HKCU value above |
| Administrator rights | never asked for |
| The network | no download, no update check, no reporting; the tool has no network code |
| Antivirus settings | no exclusions added, and none asked of you (chapter 4) |
| Save games in the game folder | never changed; only copied out once |
| Other mods' files | reported, never altered or removed. KMRP, KOTOR Patch Manager, another `binkw32.dll` proxy or a second copy of the graphics fix make `install` refuse |

## Plan, show, confirm, apply

```
   relight install
        │
        ▼
   1. inspect   the same read-only look as `relight status`
        ▼
   2. plan      every step worked out in full; nothing touched
        │       exe not Steam's own, game running, another mod's loader, video library
        │       not fully covered, two copies of the game, a build without the loader
        │       ───────────────────────────────────────────────► REFUSED (exit 3), reasons listed
        ▼
   3. show      the numbered plan; steps already in place are marked "(already so)"
        │       --dry-run stops here
        ▼
   4. confirm   "Proceed? [y/N]"   only y or yes typed at a terminal counts
        │       no terminal and no --yes ──► REFUSED       anything else ──► cancelled (130)
        ▼
   5. look again   take the lock; plan once more; if anything moved while the question
        │          was on screen ──► REFUSED
        ▼
   6. apply     in this order:
        │         a. copy binkw32.dll, swkotor.ini and the saves to the data folder
        │         b. write the journal, complete, marked "installing"
        │         c. relight\ files  ──►  relight_bink.dll  ──►  ini keys  ──►  registry word
        │         d. binkw32.dll becomes the loader          (the only step that switches Relight on)
        │         e. mark the journal "installed"
        │       a step fails ──► undo everything done so far; exit 1 (or 4 if the undo was incomplete)
        ▼
   7. report    what was done
```

Every file is written the same careful way: the new bytes go to a temporary file beside the target
(`<name>.relight-new`), are pushed to the disk, read back and compared, and only then renamed over the
target in one step. After the rename the file is looked at once more, because an antivirus program may
remove a new file a moment after it appears. So a file is always either the old one or the complete new one.

Because of the order in step 6, one rule holds at every instant, including in the middle of a crash or a
power cut: **`binkw32.dll` is either the game's own file, or it is Relight's loader with the game's own file
beside it as `relight_bink.dll`.** The game can always start. Tests stop the engine after every single step
of install and of uninstall and check this rule, then check that the PC can be brought back byte for byte.

## The journal

A **journal** is a record, kept in a file, of every change with what was there before and what is there
after. Relight writes the whole journal before the first change. It does not tick steps off as it goes:
to find out how far a run got, it compares the PC with the journal. The truth is always what is on disk.

```json
{ "schema": 1, "tool": "0.1.0", "gamePath": "C:\\...\\swkotor", "phase": "Installed",
  "originalBinkSha256": "…", "savesBackup": "…\\backups\\saves-20261212-203000",
  "preexisting": [ "K1DriverCompat.ini" ],
  "ops": [
    { "kind": "File",          "target": "relight/relight.cfg", "before": null, "after": "<sha-256>" },
    { "kind": "IniKey",        "target": "swkotor.ini", "section": "Graphics Options",
                               "key": "V-Sync", "before": "0", "after": "1" },
    { "kind": "RegistryToken", "target": "C:\\...\\swkotor.exe", "key": "HIGHDPIAWARE",
                               "before": null, "after": "~ HIGHDPIAWARE" },
    { "kind": "File",          "target": "binkw32.dll", "before": "<sha-256>", "after": "<sha-256>" } ] }
```

For files, "before" and "after" are fingerprints (SHA-256, chapter 2); `null` means "no such file". When
`install` runs over an existing journal (a repair or an update) it keeps the original "before" values and
never overwrites a backup. Otherwise Relight's own value would become "the original".

What `relight status` makes of the journal and the disk together:

```
   no journal ──┬── no Relight files in the game folder ──────────────► NOT INSTALLED
                └── loader, relight_bink.dll or relight.cfg present ──► ORPHANED
                                                                         (the record was lost)
   journal ─────┬── phase Installing or Removing      ─────────────────► INTERRUPTED
                ├── phase Installed, every file as recorded ──────────► INSTALLED
                ├── ... but binkw32.dll is the game's own again ──────► REVERTED BY STEAM
                ├── ... but a file is missing or changed ─────────────► DAMAGED
                └── written by a newer Relight, or unreadable ────────► DAMAGED (left alone)
```

| State | `install` | `uninstall` / `restore` |
|-------|-----------|-------------------------|
| Not installed | installs | nothing to do |
| Installed | nothing to do, or updates if this Relight carries newer files | removes |
| Reverted by Steam | puts the loader back | removes the rest |
| Interrupted | finishes the install | undoes it |
| Damaged (file missing, for example removed by antivirus) | repairs | removes what is still Relight's |
| Orphaned | refuses; asks for `uninstall` first | removes the files it can recognise for certain; cannot put settings back |

## How undo decides

Undo goes through the journal backwards, so the video library comes first. Each step stands alone: one that
cannot be done does not stop the others.

| Thing | Put back when | Otherwise |
|-------|---------------|-----------|
| `binkw32.dll` | it is Relight's loader, or missing. The game's own file is taken from `relight_bink.dll`, or from the backup, whichever still has the recorded fingerprint | already the game's own: nothing to do. Something else entirely: left alone and reported |
| A file Relight added | its fingerprint is still the one Relight wrote | changed since: left in place and reported |
| An ini key | its value is still the one Relight set | you changed it since: it is yours, left as it is |
| The registry word | Relight added it (it was not in the value before) | it was there before install: stays |
| Run-time files (logs, the fix's settings file) | they did not exist before install | they did: kept |
| The journal and the two file backups | everything above went back | something was reported: the journal is kept, the exit code is 4, and the command can be run again |

Relight does not guess. If a file is neither what it wrote nor what was there before, someone else changed
it; it names the file and leaves it.

## What Steam's "Verify integrity of game files" does to an install

Steam's repair (chapter 3) compares the game folder with Steam's own list and puts its own files back.

| Item | After a Steam verify | Result |
|------|----------------------|--------|
| `binkw32.dll` | Steam's original again; the loader is gone | Relight is switched off; the game runs unmodified |
| `relight_bink.dll`, `relight\` | expected to stay (Steam does not know them) | harmless leftovers |
| `swkotor.ini`, the HKCU value, `%LOCALAPPDATA%\Relight` | not established; expected untouched | - |

`relight status`, `doctor` and `verify` then say **reverted by Steam**. `relight install` puts the loader
back (one step); `relight uninstall` removes the rest. This is also the emergency exit that needs no tool at
all: run Steam's verify, then delete `relight_bink.dll` and the `relight` folder.

What Steam's verify really leaves behind has not been observed by us; the tests imitate it by putting the
original `binkw32.dll` back.

## Fail-safe behaviours

| Behaviour | What it means | State |
|-----------|---------------|-------|
| Refuse the unknown | Unknown exe, another mod's loader, a video library with functions the loader does not pass on, the game running: nothing is changed | M2, tested on a fake game |
| Only one pinned file is ever loaded | The loader fingerprints the graphics fix at every game start and loads it only if it is the pinned one | M2, built; not yet run inside a game |
| Crash guards all or none | Every site is checked first; one mismatch and no site is written; the log says why (chapter 5) | M2, built; not yet run inside a game |
| Kill switch | `enabled=0` in `relight\relight.cfg` turns everything off without uninstalling; `k1dc=0` and `memfix=0` switch one part off | M2, built; not yet run inside a game |
| One Relight at a time | A lock file in the data folder | M2 |
| Crash-loop guard | A marker left at game start and cleared after a healthy run; if still there next time, the mod stays off (chapter 5) | planned for M3 |

Known limit: if `relight_bink.dll` is deleted while the loader is in place, Windows refuses to start the
game (chapter 4). `relight doctor` says so; `relight install`, `relight uninstall` or Steam's verify fixes it.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| What the read-only commands read, and that the tool's log is their only write | Relight source: `src/Relight.Core/Games/`, `src/Relight.Core/Changes/StateReader.cs`, `src/Relight.Infrastructure/FileLog.cs`; tests `BehaviourTests`, `EndToEndTests` | Tested on a fake game and with the real program on macOS; not yet run on a Windows PC |
| The inventory, the order of steps, the journal format and the undo rules | Relight source: `src/Relight.Core/Changes/` (`InstallPlanner.cs`, `ChangeEngine.cs`, `Journal.cs`, `AtomicFile.cs`) | Tested on a fake game: `ChangeTests` (in memory), `RealDiskTests` (a real folder on macOS) |
| Install then uninstall leaves the PC byte-identical, also after a crash at any step, a Steam file check, the loader being removed, and an update | `ChangeTests`, `RealDiskTests`, `BehaviourTests` | Tested on a fake game; not on Windows |
| The game can start at every instant of install and uninstall | `ChangeTests` (the rule is checked after a simulated crash at every checkpoint); seen to fail when the loader was swapped in before the copy was kept | Tested on a fake game |
| Plan, show, confirm; no change without a yes; exit codes | `src/Relight.Cli/ChangeFlow.cs`; `BehaviourTests`, text snapshots | Tested on a fake game; seen to fail when the yes rule was removed |
| The compatibility value: HKCU, key path, value named after the exe path, the word `HIGHDPIAWARE`, no administrator rights needed | KMRP: `docs/windows-dpi-scaling.md`, `src/patcher/KmrpPatcher.cs` | No - from upstream docs. Our registry code has only run against a stand-in registry |
| Real Windows behaviour of the file writes (rename over a file in use, read-only flags, antivirus) | Windows documentation; our code | Not yet run on a Windows PC |
| Verify integrity restores `binkw32.dll` and leaves extra files | KMRP: `docs/kpm-edition.md` (section 1a), which says it was not verified | No - upstream says untested |
| The graphics fix's run-time files and its change to Soft Shadows / Frame Buffer | Its `INSTALLING-STANDALONE.md` and source (chapter 6) | No - from upstream docs. The list of files it creates may be incomplete |
| The design rules behind this chapter (journal first, independent undo steps, key-by-key ini restore, detect Steam's verify by fingerprint) | Lessons from KMRP's installer bug history: KMRP `CHANGELOG.md`, `docs/audit-2026-12-findings.md` | No - from upstream docs |
| Crash-loop guard | Relight plan (M3) | Not built yet |

Previous: [8. How the game was reverse engineered](08-how-the-game-was-reverse-engineered.md) |
Back to the [series overview](README.md)
