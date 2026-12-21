# 9. What Relight changes on your PC

A mod should be able to say exactly what it puts on your computer and how to take it away again. This
chapter is that list.

How far it has been tested: `install`, `verify`, `uninstall` and `restore` are tested against a fake game on
the development Mac. They run in memory and on a real disk folder, including a crash at every step, and as
real processes on a real disk. On the one real Windows PC:

- In the second test (version 1.0.0-rc.5) install, verify and a byte-exact restore were proven on a copy of
  the Steam game, and the loader ran inside the game for the first time. But every start with Relight's
  changes applied crashed, with widescreen and without. The crash dumps showed two causes: Relight's crash
  guards were written while Steam was still unpacking the code (chapter 3), and Intel's OpenGL driver crashed
  inside the graphics fix (chapter 6). Fixes for both are in 1.0.0-rc.7, and 1.0.0-rc.8 adds a workaround
  for the driver crash's cause.
- In the third test (version 1.0.0-rc.8, 2026-12-14) no start crashed
  ([known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).
- Since 1.0.0-rc.9 the graphics fix is on by default on Intel Arc too, the HUD is pinned with widescreen
  (`--hud`), and the interface scaler (`--ui-scale`) is retired (and removed in 1.1.0). In the fourth test
  (version 1.0.0-rc.9, 2026-12-14) the HUD was pinned at three sizes, and `verify` and `doctor` were fully
  green.
- In the fifth (version 1.0.0-rc.10, 2026-12-15) the three-column HUD rule was seen.
- In the sixth (version 1.0.0-rc.11, the code of 1.0.0, 2026-12-15) loader version 10 ran: a fight, saving
  and loading.
- In the seventh (version 1.1.0-rc.1, 2026-12-16) the save fix ran there for the first time, observe and then
  on, with saving and loading as usual. Interface scaling failed, and 1.1.0 removes it
  ([ADR 0020](../adr/0020-interface-scaling-removed.md)).

- In the eighth (version 1.1.0-rc.2, 2026-12-17) loader 12, the loader of 1.1.0, ran: a fresh install,
  widescreen and the HUD at two sizes, a fight, saving and loading, the crash guard, uninstall. The first start
  after the install stayed black once
  ([known issues](../known-issues.md#movies-are-black-with-widescreen)).

- In the ninth (version 1.2.0-rc.1, 2026-12-18) loader 13, the loader of 1.2.0, ran: an update over 1.1.0, a
  fresh install, widescreen and the HUD with a save, the save fix observing, the crash guard, uninstall keeping
  the logs. No start stayed black. The released 1.2.0 zip ran on the same PC afterwards.

Loader 12 of 1.1.0 also ran in the stand-in game in CI on 2026-12-17, and loader 13 of 1.2.0 on 2026-12-18 (all
59 scenarios). Both have run on one real PC only.

## The commands

| Command | Changes anything? | What it does |
|---------|-------------------|--------------|
| `relight`, `relight about` | no | start screen; the version, the bundled files with their fingerprints, credits (`--licenses` prints licence texts) |
| `relight status` | no | the game, its exe, the video library, Relight's state, other mods, settings |
| `relight doctor` | no | health checks with advice |
| `relight verify` | no | compares an install with its record and backups, reads what happened at the last game start, and (on Windows) what Windows recorded about a crash or hang of the game |
| `relight run` | no (starts the game) | starts the game (through Steam for Steam's own install, directly for a `--game-dir` copy), waits until it is closed, then shows what `verify` shows. While it waits it keeps a read-only handle to the game's process, to see when it ends and with which exit code; it reads nothing else from the process and never writes to it. With `--resolution` and another size it first changes the size, as install does |
| `relight install` | **yes** | installs; run again it repairs (after a Steam file check, an interrupted run, antivirus removing the loader), updates, and resets the crash guard |
| `relight install --resolution <native\|WxH\|off>` | **yes** | the same, and switches widescreen on (at the screen's own size, or a given one) or off |
| `relight install --hud <pinned\|original>` | **yes** | the same, and pins the HUD to the screen's edges or leaves it as the game lays it out (with widescreen). `--ui-scale` was retired in 1.0.0-rc.9 and is removed in 1.1.0: an unknown option (exit code 2) |
| `relight install --save-fix <observe\|on\|off>` | **yes** | the same, and sets the experimental save fix (`on` is refused on a first install and until an observe run over two saves saw nothing wrong without Windows' Fault Tolerant Heap, and takes a fresh copy of the saves first) |
| `relight install --graphics-fix <auto\|on\|off>`, `--crash-fixes <on\|off>` | **yes** | the same, with that part switched on or off; `auto` (what a first install does) is on on every graphics card since 1.0.0-rc.9, Intel Arc included, with Relight's workaround for Intel's driver (seen working on the real PC, 2026-12-14) |
| `relight uninstall` | **yes** | removes Relight and puts back what it changed |
| `relight restore` | **yes** | uninstall, and also puts `swkotor.ini` back byte for byte as it was before install |
| `relight uninstall --purge`, `relight restore --purge` | **yes** | the same, and also removes Relight's record and logs for the game; with `--delete-saves-backup` also the copies of the saves |
| `relight uninstall --forget-record` | **yes** | when Relight's record cannot be read: removes Relight's files by recognising them and sets the record aside |
| `relight report` | writes one zip, nothing else | collects the logs and the state of the game for a bug report; sends nothing |

Options for the three that change things: `--dry-run` (show the plan and stop), `--yes` (do not ask),
`--no-input` (never ask; refuse instead), `--verbosity quiet|normal|detailed` or `-q` / `-v` (`detailed`
lists every recorded change with its fingerprints). `relight install` also takes `--graphics-fix`
(`auto`, `on` or `off`), `--crash-fixes` (`on` or `off`; `--without-graphics-fix` and `--without-crash-fixes`
mean `off`),
`--resolution`, `--hud` and `--save-fix`; a part that is not named keeps what is set up. These
options are accepted only by those three commands; `--game-dir` and `--no-color` work everywhere, `--json`
wherever there is a result to print ([json.md](../json.md)).

`--resolution` in short (chapter 7 has the reasons): `native` is the size the main screen is running at
now; a size is written as `1920x1200`; only 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440,
2560x1600 and 3840x2160 are accepted, and only if the screen offers them. Without the option, an install keeps what an earlier install set up, and a
first install leaves the size alone. Anything else after `--resolution` is a usage error (exit 2).

| Exit code | Meaning |
|-----------|---------|
| 0 | done, nothing to do, or a dry run |
| 1 | failed and everything was undone; `verify` / `doctor` found a problem; or something on the PC stopped the command (a file in use, a folder it may not write) |
| 2 | the command line was not understood |
| 3 | refused: nothing was changed |
| 4 | something could not be put back; the output lists what |
| 70 | a fault in Relight itself; a crash file was written (below) |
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
| The exe's import table | `swkotor.exe`, the part Steam leaves readable | which of the Windows calls the loader's start gate watches this exe imports (chapter 3); shown as `exe.startCalls` in `status --json` |
| The main screen's modes | Windows (`EnumDisplaySettings`): every size, colour depth and refresh rate it offers, and what it runs at now | to check a wanted size before writing it, and to warn when the saved size is not offered any more |
| One compatibility value | `HKCU\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`, the value named after the full path of `swkotor.exe` | to warn if an old compatibility mode is set (install takes it off) |
| The list of running programs | Windows | to see whether the game is running |
| `binkw32.dll` and `relight_bink.dll` | the game folder | whose video library this is: the game's, Relight's loader, or another mod's |
| Relight's record of an install | `%LOCALAPPDATA%\Relight\games\<id>\journal.json` | whether Relight is installed, and whether the files still match |
| Two log files | `relight\relight.log` and `logs\K1DriverCompat.log` in the game folder | what happened the last time the game started |
| Windows' event logs (`verify` and `report`, on Windows only) | the Application log (event 1000, a crash of `swkotor.exe`; event 1002, Windows closing it as not responding) and the code-integrity log (events 3033 and 3077, Windows refusing `binkw32.dll` or the graphics fix), the last seven days | what Windows itself recorded about a crash of the game; read only |

The only thing these commands write is the tool's own log: one text file per day, `relight-<date>.log`, in
`%LOCALAPPDATA%\Relight\logs`. (`%LOCALAPPDATA%` is your account's folder for program data, usually
`C:\Users\<you>\AppData\Local`.) If the log cannot be written, the command carries on without it. The
first time a run writes its log, it deletes Relight's own logs and crash files there that are older than
30 days. After a fault in Relight itself (exit code 70) it also writes `crash-<date>-<time>.txt` there,
with the user's and the PC's names taken out.

`relight report` reads the same things and writes one more file, a zip, described in "The report" below.

```
   relight status / doctor / verify

   HKCU\Software\Valve\Steam ───────────┐
   Steam library files ─────────────────┤
   game folder: swkotor.exe, mod files ─┤ read only     ┌──────────┐      report on screen
   swkotor.ini ─────────────────────────┼──────────────►│ relight  │ ───► (or --json)
   HKCU ...\AppCompatFlags\Layers ──────┤               └────┬─────┘
   Relight's journal, the two logs ─────┤                    │
   the screen's modes ──────────────────┤                    │
   running programs ────────────────────┘                    │ the only write
                                                             ▼
                                              %LOCALAPPDATA%\Relight\logs\relight-<date>.log
```

## What install puts on the PC

| Place | Item | Change | On uninstall |
|-------|------|--------|--------------|
| Game folder | `relight\k1-modern-driver-compatibility.asi` | added: Synchro's graphics fix, unmodified (chapter 6) | removed, if its fingerprint is still the one installed |
| Game folder | `relight\relight.cfg` | added: `enabled=1`, `k1dc=1`, `memfix=1`; with widescreen also `width=1920` and `height=1200` (the chosen size) and, unless `--hud original`, `hud=1`; with the save fix `savefix=2` (observe) or `savefix=1` (on). It is meant to be edited by hand ("Kill switch" under "Fail-safe behaviours" below) | removed, whatever it holds |
| Game folder | `relight\LICENSES.txt` | added: licence texts for the installed files | removed, same rule |
| Game folder | `relight_bink.dll` | added: a copy of the game's own `binkw32.dll` (chapter 4) | removed, but only after `binkw32.dll` is the game's own again |
| Game folder | `binkw32.dll` | replaced by Relight's loader. **Last step of install, first step of uninstall** | the game's own file is put back |
| `swkotor.ini` | `V-Sync=1` and `RefreshRate` in `[Graphics Options]` | set, and nothing else in the file is touched. The refresh rate is one the screen offers at the game's size: 60 when offered, else the nearest (with a note). Skipped, with a note, if the file does not exist yet or is read-only | each key goes back to its old value, if it still has Relight's |
| `swkotor.ini` | `Width` and `Height` in `[Graphics Options]` | **only with `--resolution`**: set to the chosen size. Refused, not skipped, if the file is missing or read-only | each goes back to its old value, if it still has Relight's. `--resolution off` does the same without uninstalling |
| Registry, HKCU | `Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`, the value named by the full path of `swkotor.exe` | the word `HIGHDPIAWARE` is added, so Windows does not scale the picture a second time. An old compatibility mode (an older Windows such as `WINXPSP3`, `640X480`, `256COLOR`, `16BITCOLOR`) is taken off, one recorded step per word: those modes break in-memory patching. Other words in the value stay | the word is removed, if Relight added it; each mode Relight took off goes back (the value exactly as it was, when nothing else in it changed); an older Windows stays off when you chose another Windows version for the game since, and the report says so |
| `%LOCALAPPDATA%\Relight\games\<id>\` | `journal.json` | the record of the install (below) | deleted last, only when everything else went back |
| same, `backups\` | `binkw32.dll`, `swkotor.ini` | copies made before the first change | deleted with the journal |
| same, `backups\` | `saves-<date>-<time>\` | a copy of your `saves` folder, made before the first install. It is made as `incomplete-saves-<date>-<time>` and renamed when complete, so a copy cut short is never taken for a backup | **kept**, unless you ask for `--purge --delete-saves-backup` |
| same, `backups\` | `saves-<date>-<time>-before-save-fix\` | a fresh copy of your saves, made when the save fix is switched on | **kept**, the same rule |
| same, `kept-logs\` | `<UTC time>\relight.log`, `K1DriverCompat.log`, ... | not made by install: an uninstall or `restore` keeps the game's logs of its last starts here, and a third reset of the crash guard keeps the oldest kept log (below). The newest three folders stay | **kept**, unless you ask for `--purge` |
| `%LOCALAPPDATA%\Relight\logs\` | `relight-<date>.log` | the tool's own log, one file per day | **kept**, unless you ask for `--purge` (below) |

`<id>` is a short code made from the game folder's path, so two copies of the game get two records.

Written later, when the game runs, not by the tool:

| File | Written by | On uninstall |
|------|-----------|--------------|
| `relight\relight.log` | Relight's loader, at every game start. It starts with `relight-loader 13 strikes=N ui=on\|off` in 1.2.0 (10 in 1.0.0, 12 in 1.1.0), and the loader keeps it open while the game runs so it can add `healthy` after 30 seconds, the HUD's lines and the counts every few seconds, and `exit` when the game closes. If it cannot be created, the loader applies nothing on that start | moved to the data folder's `kept-logs` |
| `relight\relight.previous.log` | not the loader: `relight install` renames `relight.log` to this when it resets the crash guard, so the log of the start that went wrong survives the repair; the one kept before becomes `relight\relight.previous2.log` (two generations; the loader reads neither). At a third reset the oldest goes to `kept-logs` first | moved to `kept-logs` |
| `relight\relight.died.log` | Relight's loader, since version 13 (1.2.0), only on a start that its crash guard skips because the start before it died: it copies that start's log here first, at most its first MiB, so the next start does not wipe out the evidence. A later skipped start replaces it; the loader never reads it | moved to `kept-logs` |
| `logs\K1DriverCompat.log` | the graphics fix | moved to `kept-logs`, unless the file was already there before install (then it stays) |
| `K1DriverCompat.ini` (and `.toml` files of the same name, if any) | the graphics fix | removed, unless the file was already there before install |

"Moved" means copied into a new folder `games\<id>\kept-logs\<UTC time>\`, checked, and only then deleted from
the game folder (since 1.2.0; 1.1.0 deleted them). A log longer than 1 MiB is kept by its end. When the copy fails,
the log is deleted as before and the output says so; the uninstall still finishes. A log that is a link is deleted
as a link, never read. `--purge` keeps nothing.

The graphics fix also turns on Soft Shadows and Frame Buffer in the game's settings on its first run. That
change is the fix's, made while the game runs, so `uninstall` does not see it. `relight restore` puts the
whole `swkotor.ini` back from the backup and so undoes it too.

The record and backups live outside the game folder on purpose. Steam owns the game folder and may replace
or remove files in it. It does not look in `%LOCALAPPDATA%\Relight`, so the record survives a Steam repair.

## Removing everything: `--purge`

A plain `uninstall` or `restore` leaves three things of Relight's in `%LOCALAPPDATA%\Relight`: the copy of
your saves made before install, the game's logs it kept, and the tool's logs. The output says where they are.

| Command | Also removed | Left on the PC |
|---------|--------------|----------------|
| `relight uninstall` / `restore` | - | the copy of the saves; the game's kept logs; Relight's logs |
| `... --purge` | Relight's record and logs for this game, the kept game logs included | the copy of the saves (the output says where) and, as long as that copy is there, the tool's own daily logs |
| `... --purge --delete-saves-backup` | and the copy of the saves made before install | nothing of Relight |

Each of these is a numbered step of the plan you are shown before you say yes. `--delete-saves-backup` is
refused without `--purge`. Your saves in the game folder are never touched. When no other game has a record
or a saves copy in the data folder, the tool's own logs and the then empty `%LOCALAPPDATA%\Relight` folder
are removed last, and nothing is written afterwards. The folder you unzipped `relight.exe` into is yours
to delete.

## The report

`relight report` makes one zip for a bug report. Without `--output <file>` it goes to the Desktop folder of
your user profile if there is one, otherwise to the current folder. A file that already exists is never
overwritten.

| In the zip | From |
|------------|------|
| `about.txt` | the tool: its version and what is bundled in it |
| `status.json`, `doctor.json`, `verify.json` | what those commands show |
| `game/relight.log`, `game/relight.previous.log`, `game/relight.previous2.log`, `game/relight.died.log`, `game/relight.cfg`, `game/K1DriverCompat.log` | the game folder |
| `relight/journal.json` | Relight's record of the install |
| `kept-logs/<time>/...` | the game's logs that an uninstall or a reset of the crash guard kept in Relight's data folder |
| `windows-record.txt` | Windows' event logs, the last seven days (on Windows only): crashes, hangs and refusals |
| `windows/AppCrash_...`, `windows/AppHang_...` | Windows' own reports of crashes and hangs of the game |
| `relight/relight-<date>.log` | the tool's own logs, the last five |

Before anything is written, your user name, your home folder and the PC's name are replaced by `<user>`,
`<home>` and `<pc>`. The command prints the list of what it put in. Nothing is sent anywhere: you open the
zip, look, and attach it yourself. A game folder outside your home folder is shown as it is.

## What Relight never touches

| Never | Detail |
|-------|--------|
| `swkotor.exe` on disk | read and fingerprinted, never written, replaced or renamed (chapters 1 and 3). A test checks its bytes and its timestamp after install, repair and uninstall |
| System folders | nothing in `C:\Windows` or `Program Files` outside the game folder |
| HKLM | no computer-wide registry setting; only the one HKCU value above |
| Administrator rights | never asked for |
| The network | no download, no update check, no reporting; the tool has no network code |
| Antivirus settings | no exclusions added, and none asked of you (chapter 4) |
| Save games in the game folder | never changed; only copied out once. (`--delete-saves-backup` deletes that copy, never the saves themselves) |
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
        │       not fully covered, two copies of the game, a build without the loader,
        │       a --resolution the screen does not offer or that is not on the list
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
        │         a. copy binkw32.dll, swkotor.ini and the saves to the data folder (first install;
        │            the drive is asked for room first; Ctrl+C here stops cleanly, exit 130)
        │            save fix switched on: a fresh copy of the saves, "...-before-save-fix"
        │            on a later install: first put back what is no longer wanted (widescreen
        │            switched off: Width and Height), and reset the crash guard if it has a
        │            strike (relight.log becomes relight.previous.log)
        │         b. write the journal, complete, marked "installing"
        │         c. relight\ files  ──►  relight_bink.dll  ──►  ini keys  ──►  registry word
        │         d. binkw32.dll becomes the loader          (the only step that switches Relight on)
        │         e. mark the journal "installed"
        │       a step fails ──► first install: undo everything done so far; exit 1 (or 4 if the
        │                        undo was incomplete). An update or repair: the earlier install is
        │                        left in place and the failure reported; exit 4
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
    { "kind": "File",          "target": "binkw32.dll", "before": "<sha-256>", "after": "<sha-256>" } ],
  "iniBackupSha256": "<sha-256>" }
```

`iniBackupSha256` is the fingerprint of the backup of `swkotor.ini`: `restore` puts back only a backup that
still has it (since 1.0.0-rc.3; a record without it gets `restore` refused, and `uninstall` works).

A record that took an old compatibility mode off (since 1.0.0-rc.6) also holds a step
`{ "kind": "RegistryTokenRemoved", "key": "WINXPSP3", "before": "~ WINXPSP3", "after": "" }` per word
("after" empty: nothing was left, so the value was removed) and is written as `"schema": 2`; a record without
one stays `"schema": 1`, so an older Relight still reads it.

For files, "before" and "after" are fingerprints (SHA-256, chapter 2); `null` means "no such file". When
`install` runs over an existing journal (a repair, an update, another screen size) it keeps the original
"before" values and never overwrites a backup. Otherwise Relight's own value would become "the original".

A step can carry a third value, `prior`: what an **earlier** install wrote there, when this one writes
something different. It exists for the moment in between. Say widescreen is changed from 1920x1200 to
1920x1080 and the PC loses power after the new journal is written but before `Height` is: the file still
says 1200, which is neither the original 960 nor the new 1080. Without `prior`, undo would have to treat
that as "someone else changed it" and leave it. With `prior: "1200"` it knows the value is still Relight's
and puts 960 back. The same field covers files (a loader replaced by a newer one). Version 0.2.0 extended it from
files to settings after a crash-at-every-step test found exactly this case.

With widescreen on, the journal has two more `IniKey` steps, `Width` and `Height`. That is also how
Relight remembers the size: `status` shows it as "Widescreen", and an install without `--resolution` keeps
it. Switching widescreen off removes those two steps, after first putting the two values back while the old
journal still describes them.

A journal is only believed if it is about this game folder and names nothing but Relight's own five files,
the game's ini file and the exe's compatibility value.

What `relight status` makes of the journal and the disk together:

```
   no journal ──┬── no Relight files in the game folder ──────────────► NOT INSTALLED
                └── loader, relight_bink.dll or relight.cfg present ──► ORPHANED
                                                                         (the record was lost)
   journal ─────┬── phase Installing or Removing      ─────────────────► INTERRUPTED
                ├── phase Installed, every file as recorded ──────────► INSTALLED
                ├── ... but binkw32.dll is the game's own again ──────► REVERTED BY STEAM
                ├── ... but a file is missing or changed ─────────────► DAMAGED
                ├── ... but relight.cfg asks for something the loader ► DAMAGED (the line is named)
                │       would ignore, or has a line it does not know
                └── written by a newer Relight, or unreadable ────────► DAMAGED (left alone)

   (relight.cfg edited by hand in a way the loader honours stays INSTALLED, with a note)
```

| State | `install` | `uninstall` / `restore` |
|-------|-----------|-------------------------|
| Not installed | installs | nothing to do |
| Installed | nothing to do, or updates if this Relight carries newer files | removes |
| Reverted by Steam | puts the loader back | removes the rest |
| Interrupted | finishes the install | undoes it |
| Damaged (file missing, for example removed by antivirus) | repairs | removes what is still Relight's |
| Orphaned | refuses; asks for `uninstall` first | removes the files it can recognise for certain; cannot put settings back |
| Damaged: the record cannot be read, or is a newer Relight's | refuses; names `uninstall --forget-record` | refuses without `--forget-record`; with it, `uninstall` removes the files it recognises and sets the record aside as `journal.set-aside-<date>-<time>.json`; `restore` refuses (no record, no settings file to restore) |
| The game in two Steam libraries | refuses until `--game-dir` names one | the same |

## How undo decides

Undo goes through the journal backwards, so the video library comes first. Each step stands alone: one that
cannot be done does not stop the others.

| Thing | Put back when | Otherwise |
|-------|---------------|-----------|
| `binkw32.dll` | it is Relight's loader, missing, emptied or cut short. The game's own file is taken from `relight_bink.dll`, or from the backup, whichever still has the recorded fingerprint | already the game's own: nothing to do. A newer version of the game's own file (a game update): left, and uninstall finishes. Another mod's loader: left alone, reported, and the way on named (exit 4) |
| A file Relight added | its fingerprint is still the one Relight wrote | changed since: left in place and reported |
| An ini key (V-Sync, RefreshRate, and with widescreen Width, Height) | its value is still the one Relight set (or the one an earlier Relight install set, see `prior`) | you changed it since, in the game's options or by hand: it is yours, left as it is |
| The registry word | Relight added it (it was not in the value before) | it was there before install: stays |
| Run-time files (logs, the fix's settings file) | they did not exist before install | they did: kept |
| The journal and the two file backups | everything above went back | something was reported: the journal is kept, the exit code is 4, and the command can be run again |

Relight does not guess. If a file is neither what it wrote nor what was there before, someone else changed
it; it names the file and leaves it. (`relight.cfg` is the exception: it is removed whatever it holds.)

The rule that holds after **any** removal: `binkw32.dll` is the game's own file or another mod's untouched
file. It is never missing, and never Relight's loader without the game's file beside it. If that cannot be
reached (the loader is there and no copy of the game's file is left anywhere), the removal ends
"incomplete" and names Steam's file check, rather than saying it is done.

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

## Widescreen, the screen, and what the tool tells you

Since version 0.2.0 the read-only commands say more:

| Where | New | Meaning |
|-------|-----|---------|
| `status`, under Relight | **Widescreen** `1920x1200` or `off` | the size this install was set up for |
| `status`, under Settings | **Screen now** `1920x1200 at 60 Hz` | what the main screen is running at |
| `status` / `verify` / `doctor`, "Last game start" | `widescreen 1920x1200 in place` | the loader reached the start gate and changed the size check (chapter 3) |
| the same line | `wide not applied: too late ...` | the gate was missed; the game ran at a small size that time. Nothing is broken |
| the same line | "the loader stopped: the last start did not finish" | the crash guard skipped one start (below) |
| `doctor` | a **Screen** check | warns when the saved size, or its refresh rate, is not offered by the screen now connected; when a widescreen size is in the ini without Relight's widescreen; when the screen lacks 640x480 (the game's movies) |
| `status --json` | `exe.startCalls`, `display`, `relight.wide`, `relight.lastRun.strikes` / `gateReached` | the same, for scripts, and for sending back after a first run |

A laptop that moves between its own panel and a monitor is the case the Screen check is for: the size set
up for one screen may not exist on the other. `relight install --resolution native` sets it for the screen
in use.

## The crash guard

If the game dies in its first half minute with Relight's changes in, the loader notices at the next start,
from its own log (chapter 5 has the mechanism):

```
   start 1: applies ... the game dies early          (log: "applying", no "healthy", no "exit")
   start 2: applies NOTHING; the game runs as if Relight were not there     strikes=1
   start 3: tries again
               │ fine  ──► back to normal, strikes=0
               │ dies  ──► start 4 and every later start: nothing applied   strikes=2
                           until `relight install` is run
```

`relight verify` (and `status`, `doctor`) explain which of these happened, right after the start that died:
a warning the first time, a failure the second time in a row, and a failure with "run relight install" once
the guard has switched Relight off. `relight install` resets the guard by renaming `relight\relight.log` to
`relight\relight.previous.log`; when that is all there is to do, the plan has that one step. The
read-only commands never reset it. If it keeps happening, `relight install --resolution off` or
`relight uninstall` takes the suspect change away.

Since loader 6 (1.0.0-rc.7) a close less than ten seconds after `applying` also counts as a start that died,
when the log has `gate reached` between them: the game's runtime turns a crash into an ordinary close, and a
quick close before the gate is Steam handing a direct start on to itself (chapter 5).

The HUD pinning is judged on its own: a start that died before `healthy`, after the loader's `applying hud`
line, switches only the pinning off until `relight install`.
Loader 9 adds a rule for later crashes: it writes `applying hud t=<ms>`, and `hud held` five seconds after.
Without `hud held`, the game ended within five seconds of the HUD's first change, at whatever time.
The next start then leaves only the HUD pinning off, and no strike is counted.

The guard does not catch any other crash after the first half minute, and ending the game from Task Manager
in its first half minute counts as a strike (the next start runs without Relight once; harmless).

## Fail-safe behaviours

| Behaviour | What it means | State |
|-----------|---------------|-------|
| Refuse the unknown | Unknown exe, another mod's loader, a video library with functions the loader does not pass on, the game running: nothing is changed | Since 0.1.0, tested on a fake game |
| Only one pinned file is ever loaded | The loader fingerprints the graphics fix at every game start and loads it only if it is the pinned one | Since 0.1.0, built; the loader loaded the pinned file in the real game in every PC test since the second |
| Every patch group all or none | Every site of a group (crash guards; widescreen) is checked first; one mismatch and no site of that group is written; the log says why (chapter 5) | Since 0.1.0 (per group since 0.2.0), built; in the PC tests the crash guards' group was checked and went in whole (`memfix applied 4/4`). All 33 sites of all groups hold their expected bytes in the real game's code (checked for 1.0.0 against the crash dumps) |
| Widescreen in time or not at all | The size check is changed at the start gate, before the game reads its settings. If the gate is missed, it is left alone and the log says "too late" (chapter 3) | Since 0.2.0, built; the start gate was reached in the second PC test, and the widescreen starts with the graphics fix on crashed 3-4 s in, inside Intel's OpenGL driver (chapter 6); with it off a start at 1920x1200 ran. Since then widescreen was in time at 1920x1080, 1920x1200, 2560x1440 and 3840x2160 (seen on the real PC, 2026-12-14) |
| Only seven sizes can ever be written | The loader has its own list; a size in `relight.cfg` that is not on it is ignored | Since 0.2.0 (seven since 1.0.0-rc.7), unit-tested; all seven seen in the game with a 1.1.0 test build (2026-12-16) |
| Never write code Steam is still unpacking | The loader patches the game's code at the start gate, set on every start that changes anything, and only on executable pages; each page gets its own protection back (chapter 3) | Since 1.0.0-rc.7, unit-tested and built; seen on the real PC (2026-12-14, version 1.0.0-rc.8): no crash at start |
| A size the screen cannot show is refused | `install --resolution` checks the screen's modes and writes a refresh rate it offers | Since 0.2.0, tested on a fake game |
| Kill switch | `enabled=0` in `relight\relight.cfg` turns everything off without uninstalling; `k1dc=0`, `memfix=0`, `hud=0` and `savefix=0` switch one part off. The tool reads the file exactly as the loader does (shared contract cases), so such an edit is not "damage". (Do not edit `width=` / `height=` by hand: use `--resolution`, which also sets the game's own settings) | Since 0.1.0, built; no result of `enabled=0` in the real game is on record. Reading it the same way: since 1.0.0-rc.2, unit-tested on both sides |
| A way out of every state | From every state at least one of install, uninstall and restore makes progress; `binkw32.dll` is never left missing or without its original | Since 1.0.0-rc.2, tested on a fake game |
| The save fix only when asked | Off by default; observe before on; `on` refused on a first install and until a clean observe run over two saves (no Fault Tolerant Heap); a fresh saves copy every time it is switched on ([ADR 0016](../adr/0016-fixes-from-kmrp-research.md)) | Since 1.0.0-rc.2, built; the observe rule since 1.0.0-rc.3; first applied in the real game with 1.1.0-rc.1 (2026-12-16, one PC) |
| One Relight at a time | A lock file in the data folder | Since 0.1.0 |
| Crash guard | A start that died early with Relight's changes in makes the next start run without them; twice in a row switches them off until `relight install` (above) | Since 0.2.0, unit-tested; in the second PC test it counted one crash and kept everything out of the next start. Its later rules (the ten seconds, the HUD) have had no crash to act on in the game |

Known limit: if `relight_bink.dll` is deleted while the loader is in place, Windows refuses to start the
game (chapter 4). `relight doctor` says so; `relight install`, `relight uninstall` or Steam's verify fixes it.

## The HUD pinning, and the removed interface scaler

Since 1.0.0-rc.9, an install with widescreen adds one line to `relight\relight.cfg`, `hud=1`, and nothing
else on disk. The HUD is moved to the screen's edges in memory each time the game starts
([chapter 10](10-how-the-interface-is-drawn.md)). `relight install --hud original` takes the line out;
`hud=0` by hand has the same effect for the next start. The pinning was seen on the real PC (2026-12-14,
version 1.0.0-rc.9) at 1920x1080, 1920x1200 and 2560x1440. The rule of 1.0.0, with three columns, is in
chapter 10.

The interface scaler wrote `ui=` lines (1.0.0-rc.8: `ui=2` or `ui=4`; 1.1.0-rc.1: `ui=1` to `3`, with
`uifonts=1` and `uirows=1`). It is removed ([ADR 0020](../adr/0020-interface-scaling-removed.md)): the loader
ignores those lines, `relight status` notes them, and `relight install` takes them out with a note.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| What the read-only commands read, and that the tool's log is their only write | Relight source: `src/Relight.Core/Games/`, `src/Relight.Core/Changes/StateReader.cs`, `src/Relight.Infrastructure/FileLog.cs`; tests `BehaviourTests`, `EndToEndTests` | Tested on a fake game and with the real program on macOS; `status`, `doctor` and `verify` ran on the one Windows PC tested (`verify` and `doctor` fully green with 1.0.0-rc.9) |
| The inventory, the order of steps, the journal format and the undo rules | Relight source: `src/Relight.Core/Changes/` (`InstallPlanner.cs`, `ChangeEngine.cs`, `Journal.cs`, `AtomicFile.cs`) | Tested on a fake game: `ChangeTests` (in memory), `RealDiskTests` (a real folder on macOS) |
| Install then uninstall leaves the PC byte-identical, also after a crash at any step, a Steam file check, the loader being removed, and an update | `ChangeTests`, `RealDiskTests`, `BehaviourTests` | Tested on a fake game, also on CI's Windows machine; on the one PC tested, uninstall left the game as it was (1.1.0-rc.1, 2026-12-16) |
| The game can start at every instant of install and uninstall | `ChangeTests` (the rule is checked after a simulated crash at every checkpoint); seen to fail when the loader was swapped in before the copy was kept | Tested on a fake game |
| Plan, show, confirm; no change without a yes; exit codes | `src/Relight.Cli/ChangeFlow.cs`; `BehaviourTests`, text snapshots | Tested on a fake game; seen to fail when the yes rule was removed |
| The compatibility value: HKCU, key path, value named after the exe path, the word `HIGHDPIAWARE`, no administrator rights needed | KMRP: `docs/windows-dpi-scaling.md`, `src/patcher/KmrpPatcher.cs` | No - from upstream docs. Our registry code is tested against a stand-in registry; it ran on the one PC tested as part of install, and what it wrote there was not looked at by hand |
| Real Windows behaviour of the file writes (rename over a file in use, read-only flags, antivirus) | Windows documentation; our code | Install and restore ran on a Windows PC once, on a copy of the game; the edge cases (a file in use, read-only flags, antivirus) not tried |
| Verify integrity restores `binkw32.dll` and leaves extra files | KMRP: `docs/kpm-edition.md` (section 1a), which says it was not verified | No - upstream says untested |
| The graphics fix's run-time files and its change to Soft Shadows / Frame Buffer | Its `INSTALLING-STANDALONE.md` and source (chapter 6) | No - from upstream docs. The list of files it creates may be incomplete |
| The design rules behind this chapter (journal first, independent undo steps, key-by-key ini restore, detect Steam's verify by fingerprint) | Lessons from KMRP's installer bug history: KMRP `CHANGELOG.md`, `docs/audit-2026-12-findings.md` | No - from upstream docs |
| `--resolution`: what is written, what is refused, keep / change / off, and exact undo through all of them | Relight source: `InstallPlanner.cs`; `WidescreenTests`, `BehaviourTests` | Tested on a fake game, including a crash at every step of switching on, changing size and switching off |
| `prior` for settings | Relight source: `Journal.cs`, `StateReader.IsOurs`; `WidescreenTests.A_crash_at_any_moment_of_switching_widescreen_on_or_off_can_still_be_undone_exactly` (it failed before the field covered settings) | Tested on a fake game |
| The game needs size, colour depth and refresh rate to match one display mode | KMRP: `reverse-engineering/resolution-switch.md` | No - from upstream docs |
| Reading the screen's modes | Relight source: `WindowsDisplayModes.cs` | Our own code. Tests use a stand-in screen; it ran on the one PC tested as part of install and `doctor` |
| The loader's log, `strikes`, `healthy`, `exit`, kept open while the game runs | Relight source: `native/loader/loader.c`, `log.c`, `guard.c`; read back by `StateReader`, `LastRun` | Loader: built and inspected, guard rule unit-tested; ran in the real game in the second PC test, where the game's runtime turned crashes into a normal `exit` (answered in 1.0.0-rc.7 by the ten-second rule; after ten seconds it is a known limit). Reading it: tested on a fake game, and by `verify` on the one PC tested |
| `--purge`: what is removed, what stays, and that nothing of Relight is left with both options | Relight source: `RemovalPlanner.cs`, `ChangeEngine.Purge`; `RemovalTests`, snapshots `uninstall.purge.*.txt` | Tested on a fake game, also on CI's Windows machine |
| The report: what goes in, and that names are replaced | Relight source: `src/Relight.Core/Reports/ReportBuilder.cs`, `src/Relight.Cli/ReportWriter.cs`; `RemovalTests.Names_are_taken_out_of_a_report` | Tested on a fake game, also on CI's Windows machine |
| `relight install` resets the crash guard; nothing else does | `WidescreenTests.Install_resets_the_crash_guard_and_only_install_does` | Tested on a fake game |
| A failed update leaves the earlier install in place; a journal is only believed for this folder and Relight's own files | `ChangeTests.A_failed_update_leaves_the_working_install_in_place`, `A_journal_that_names_anything_but_relights_own_files_is_not_believed` | Tested on a fake game |
| Install then restore returns the exact starting PC, also when the install is cut off at a random step | `UndoPropertyTests` (150 seeded PCs, each taken out by restore and by a plain uninstall, and 150 cut off at a random step); it found that `restore` could never finish when the game had no `swkotor.ini` at install (fixed) | Tested on a fake game; in the second PC test install then restore left a copy of the Steam game byte for byte as it started |
| A way out of every state; what happens to each kind of `binkw32.dll` at uninstall; `--forget-record` | `WaysOutTests`; `LifecycleTests` (real processes on a real disk) | Tested on a fake game, also on CI's Windows machine |
| `relight.cfg` judged by meaning; the tool and the loader read it alike | `LoaderConfig.cs`, `native/loader/cfg.c`; `ContractTests` and `test_cfg_contract` over `tests/contract/cfg` (40 cases and a digest of 10,000 generated files) | Unit-tested on both sides; the loader ran in the real game in the second PC test |
| The previous log kept on a guard reset; a died start reported at once | `ChangeEngine.Install`, `LastRun.Check`; `WidescreenTests.A_start_that_died_is_reported_at_once_and_its_log_survives_the_repair` | Tested on a fake game |
| What Windows recorded; `relight run` | `WindowsCrashLog.cs`, `WindowsAdapters.cs`; `BehaviourTests` against a stand-in record and launcher | The event-log queries are written from documentation. `verify` ran them on the one PC tested; `relight run` started the game there in the walk of 1.1.0-rc.1 (2026-12-16) and behaved as written |

Previous: [8. How the game was reverse engineered](08-how-the-game-was-reverse-engineered.md) |
Back to the [series overview](README.md)
