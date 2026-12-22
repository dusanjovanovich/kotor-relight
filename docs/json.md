# JSON output

`--json` prints a command's result as one JSON document on stdout, for scripts. It is accepted
by `status`, `doctor`, `verify`, `about`, `install`, `uninstall`, `restore` and `run` (see
[run](#run)). `report` has no `--json`: it writes a zip that contains the JSON of `status`,
`doctor` and `verify`.

Status: version 1.2.0. What 1.1.0 added to 1.0.0 is marked "Added in 1.1.0"; 1.2.0 kept the shape (schema 2); what it
changed in what rows say is marked "Since 1.2.0".
This page is written from the code (`src/Relight.Cli/Output/JsonOutput.cs` and the types it
serialises). The output is checked by tests on a simulated PC. On the one real PC tested, it was
produced inside the report zips (`status.json`, `doctor.json`, `verify.json`); the other commands'
`--json` output has not been looked at on Windows.

## Rules

- The JSON document is the only thing on stdout. Questions, refusals to ask and parse errors go
  to stderr. A command line that cannot be understood prints no JSON and exits with 2.
- A command that cannot finish because something on the PC stopped it, or because of a fault in
  Relight itself, prints an [error](#errors) object instead of a result.
- Property names are camelCase. Every property is always present; a missing value is `null`.
- Enum values are strings, written as in the tables below (for example `"Original"`).
- The exit code means the same as without `--json` (`relight --help` lists the codes; one more,
  70, means a fault in Relight itself: see [Errors](#errors)).
- A changing command with `--json` never asks: without `--yes` it refuses (outcome `refused`,
  exit code 3). Add `--yes` to act, or `--dry-run` to get the plan only.

## The envelope

Every result is wrapped the same way:

```json
{
  "schemaVersion": 2,
  "relightVersion": "1.2.0",
  "command": "status",
  "result": { }
}
```

| Field | Type | Meaning |
|---|---|---|
| `schemaVersion` | number | The version of this format. It is `2` since 1.1.0 (`1` up to 1.0.0 and in 1.1.0-rc.1; [below](#schema-version-2-110)) |
| `relightVersion` | string | The tool's version |
| `command` | string | `status`, `doctor`, `verify`, `about`, `install`, `uninstall`, `restore` or `run` |
| `result` | object | Depends on the command; see below |

### Versioning rule

Within one `schemaVersion`, fields may be added. Removing a field, renaming it or changing what
it means raises `schemaVersion`. A script should read the fields it knows and ignore the rest.
New values may also be added to the string lists below; treat a value you do not know as
"unknown", not as an error.

### Schema version 2 (1.1.0)

Interface scaling is removed from Relight ([ADR 0020](adr/0020-interface-scaling-removed.md)), so 1.1.0 raises
`schemaVersion` from 1 to 2. This is a breaking change for a script that reads these fields:

| Removed | Was |
|---|---|
| `relight.interfaceScale` | The interface factor `relight.cfg` set (0, 1 observe, 2 or 3) |
| `relight.lastRun.interface.scale`, `fonts`, `rows` | The factor that went in; text and row heights scaled too |
| `relight.lastRun.interface.panelsScaled`, `panelsLeft` | Panels enlarged and left at their size |
| `relight.lastRun.interface.observing`, `panelsSeen`, `stopped` | Observe, panels written down, why the scaler stopped (new in 1.1.0-rc.1) |

`relight.lastRun.interface` stays, with `switchedOff` and `problem` only. Everything else is as in schema 1,
with the fields added since 1.0.0 (each marked "Added in 1.1.0").

## `status`

`result` is the snapshot of the game that every command starts from
(`src/Relight.Core/Games/GameState.cs`). Exit code 0, also when the game is not found.

| Field | Type | Meaning |
|---|---|---|
| `gameName` | string | The game's name |
| `location` | object | Where the game is, below |
| `exe` | object | The game's exe, below |
| `relightInstalled` | boolean | True when `relight.status` is `Installed` |
| `components` | array | Other mods recognised in the game folder: `id`, `name`, `kind` (`Info`, `Loader`, `Conflict`), `note` |
| `iniExists` | boolean | The settings file `swkotor.ini` exists |
| `settings` | array | The settings `status` shows: `section`, `key`, `value` (string, or `null` when absent) |
| `compatibilityFlags` | string or null | The per-user compatibility value for the exe, as stored in the registry; `null` when there is none, or when it is of another kind than plain text (then `compatibilityFlagsOfOtherKind` is true) |
| `compatibilityFlagsOfOtherKind` | boolean | True when that value is there but is not plain text (a list, a number): Relight cannot tell what it says, so `install` refuses and `uninstall` leaves it. Added in 1.1.0 |
| `gameRunning` | boolean | The game is running now |
| `simulated` | boolean | True when not on Windows: registry and process list are stand-ins (development only) |
| `elevated` | boolean | True when Relight runs elevated with a full administrator token (User Account Control on and "Run as administrator"); the changing commands then refuse. False with User Account Control off, as the built-in Administrator account, or when the token cannot be read. Added in 1.0.0-rc.6 |
| `bink` | object | The file `binkw32.dll`, below |
| `relight` | object | Relight's own state, below |
| `display` | object | The main screen, below |

`location`:

| Field | Type | Meaning |
|---|---|---|
| `found` | boolean | A game folder with the exe was found |
| `path` | string or null | The game folder |
| `source` | string | `None`, `Option` (given with `--game-dir`) or `Steam` |
| `detail` | string | One line for people |
| `ambiguous` | boolean | Steam has the game in more than one library and none was chosen with `--game-dir` |

`exe`:

| Field | Type | Meaning |
|---|---|---|
| `kind` | string | `Missing`, `Known` (a build on the built-in list) or `Unknown` (Relight will not change this game) |
| `size` | number | Bytes |
| `sha256` | string or null | Fingerprint, upper-case hex |
| `buildId` | string or null | The profile's name for this build |
| `label` | string | The build, in words |
| `supported` | boolean | True for the one build Relight changes |
| `startCalls` | array of strings, or null | Which of `GetVersion`, `GetVersionExA`, `GetStartupInfoA`, `GetCommandLineA` the exe imports by name. The real Steam game imports the last three; `GetVersion` is looked for too, for other builds. Empty means the loader's start gate cannot be set |

`bink`:

| Field | Type | Meaning |
|---|---|---|
| `kind` | string | `Missing`, `Original` (the game's own video library: a 32-bit DLL with its own code and the export table, names and numbers, that Relight's loader forwards), `RelightProxy` (Relight's loader), `ForeignProxy` (another mod's loader: its exports point at another DLL), `Invalid` (not a 32-bit DLL) or `Other` (a 32-bit DLL with its own code and another export table: another mod's file, another version of the library, or some other DLL under that name; added in 1.0.0, in the candidates before it such a file was `Original`) |
| `sha256` | string or null | Fingerprint |
| `size` | number | Bytes |
| `exports` | array of strings | Every name the file exports, in the file's order. Before an install (or after Steam put its file back) this is the game's own video library. A file whose table is not exactly the one the loader forwards (`tests/contract/binkw32-exports.txt`) has kind `Other`: `install` refuses it and names each function the loader would not pass on. The report's `status.json` carries the same list |

`relight`:

| Field | Type | Meaning |
|---|---|---|
| `status` | string | `NotInstalled`, `Installed`, `RevertedBySteam`, `Interrupted`, `Damaged` or `Orphaned` (files without a record) |
| `summary` | string | One line for people |
| `problems` | array of strings | What is wrong, when something is |
| `lastRun` | object | What the loader reported the last time the game started, below |
| `dataFolder` | string or null | Where the record and backups for this game are |
| `wide` | string or null | The widescreen size this install was set up for, as `"1920x1200"`; `null` when off |
| `hud` | boolean | The HUD pinning as set up in `relight.cfg` (`hud=1`); `false` when it is off or the file cannot be read. Install writes `hud=1` only with widescreen (the loader pins only then). Added in 1.0.0-rc.9 |
| `saveFix` | number | The save fix as set up in `relight.cfg`: 0 off, 1 on, 2 observing |
| `graphicsFix` | boolean | The graphics fix as set up in `relight.cfg` (`k1dc=1`); `false` when it is off or the file cannot be read. Added in 1.0.0-rc.7 |
| `notes` | array of strings | Things worth knowing that are not problems, such as `relight.cfg` edited by hand |

`relight.lastRun` (read from `relight\relight.log` and `logs\K1DriverCompat.log` in the game folder):

| Field | Type | Meaning |
|---|---|---|
| `found` | boolean | A loader log exists |
| `fixLoaded` | boolean | The loader loaded the graphics fix |
| `guardsApplied` | boolean | The loader applied the crash guards |
| `fixHooks` | string or null | The graphics fix's own line about its hooks |
| `fixAccepted` | boolean | The graphics fix reported that the game accepted it |
| `lines` | array of strings | The loader's log, line by line |
| `strikes` | number | Starts in a row that began applying and did not report a good end (the crash guard's count) |
| `wide` | string or null | The size the loader made the game accept; `null` if it did not |
| `gateReached` | boolean | The loader got in before the game's own code ran |
| `interface` | object or null | The crash guard's interface step at that start, below; `null` when the log's first line does not say `ui=off` and the log has no older loader's interface problem. Since schema 2 it has two fields only |
| `version` | number | The loader's log format from the log's first line (`relight-loader 10` in 1.0.0, `relight-loader 12` in 1.1.0, `relight-loader 13` in 1.2.0, `relight-loader 14` after 1.2.0, not released yet; 11 was 1.1.0-rc.1); 0 when unknown |
| `saveFix` | object or null | The save fix at that start; `null` when the log says nothing about it |
| `nulGuard` | object or null | The workaround for Intel's OpenGL driver at that start (loader 7); `null` when the log says nothing about it. Added in 1.0.0-rc.8 |
| `hud` | object or null | The HUD pinning at that start (loader 8 and later); `null` when the log says nothing about it. Added in 1.0.0-rc.9 |

`relight.lastRun.saveFix`:

| Field | Type | Meaning |
|---|---|---|
| `mode` | string or null | `observe` or `on` when it went in; `null` when it did not |
| `problem` | string or null | The loader's own words when it did not go in |
| `hits` | number | How often the game came by (one for each resource of each save) |
| `freed` | number | `on`: buffers given back |
| `repeats` | number | `observe`: buffers the game handed out again (so it frees them itself) |
| `changed` | number | `observe`: earlier buffers that no longer held what they held |
| `refused` | number | Pointers that did not look like a buffer and were left alone |
| `disarmed` | boolean | `on`: the game's function did not behave like `free()`; the fix stopped itself |
| `saves` | number | Separate saves in that session (a pause of more than two seconds starts a new one). Observe's verdict needs at least 2 |

`relight.lastRun.nulGuard` (docs/adr/0017):

| Field | Type | Meaning |
|---|---|---|
| `in` | boolean | The workaround went in when the graphics fix was loaded |
| `problem` | string or null | The loader's own words when it did not go in, or `test build` |
| `handed` | number | Wrappers handed to the graphics fix |
| `calls` | number | `glProgramStringARB` calls that came through a wrapper |
| `terminated` | number | Of those, handed to the driver as a copy ending in a zero byte |
| `passed` | number | Passed on unchanged (another target or format, a negative length, no text, too long) |
| `noMem` | number | No memory for a copy: passed on unchanged |
| `missing` | number | No driver function to call: nothing done |
| `declined` | number | Lookups the workaround declined to wrap (a later lookup of a name that returned another address): the graphics fix got the driver's own function there. The loader's last count, written from log version 10 on; `0` for a log of version 7 to 9, which has no such count. Added in 1.0.0 |

`relight.lastRun.hud` (docs/adr/0018):

| Field | Type | Meaning |
|---|---|---|
| `pinned` | boolean | The HUD was pinned to the screen's edges |
| `layout` | string or null | The HUD's layout the game loaded, such as `mipc28x6` |
| `base` | string or null | That layout's size, as `"800x600"` |
| `screen` | string or null | The screen size it was pinned to, as `"1920x1080"` |
| `moved` | number | Controls moved (`moved=` in the log's `hud pinned` line); a control that the loader stretched (version 9 and later) is not among them |
| `kept` | number | Controls left where they were |
| `stretched` | number | Controls stretched across the wider screen (the `stretched=` count of the `hud pinned` line, loader 9 and later); `0` for a log of loader 8, which has no such count. Added in 1.0.0. In the JSON it comes after `problem` |
| `problem` | string or null | Why it is not pinned: the loader's words after `hud not pinned: ` or after `hud skipped: ` (the crash guard), `off in relight.cfg`, `no HUD layout seen yet` (at `healthy` no HUD had loaded; `pinned` is then `false` but nothing is wrong), or `a HUD layout was seen; the line that says what became of it was lost` (log version 10: a HUD did load, and the log does not say what became of it; `pinned` is `false` because it is not known, and nothing is known to be wrong. Added in 1.0.0) |

`relight.lastRun.interface` (schema 2; the interface scaler it once described is removed):

| Field | Type | Meaning |
|---|---|---|
| `switchedOff` | boolean | The crash guard has switched the interface step off (`ui=off` in the log's first line): the HUD pinning, and in a log of loader 11 also its scaler or observe |
| `problem` | string or null | An older loader's own words when its interface did not go in (`ui not applied: ...` or `ui skipped: ...`, loaders 11 and 7 and older); loader 12 writes no such line |

`display`:

| Field | Type | Meaning |
|---|---|---|
| `current` | object or null | How the main screen is driven now: `width`, `height`, `bitsPerPixel`, `refreshRate`. `null` when it cannot be read |
| `modes` | array | Every mode the screen offers, each with the same four fields. Empty when it cannot be read |

## `doctor` and `verify`

Both print the same shape (`src/Relight.Core/Doctor/CheckResult.cs`). Exit code 0 when
`healthy`, otherwise 1.

| Field | Type | Meaning |
|---|---|---|
| `checks` | array | One entry per check, in the order shown on screen |
| `healthy` | boolean | True when no check has the status `Fail` |

Each check:

| Field | Type | Meaning |
|---|---|---|
| `id` | string | A stable short name, below |
| `title` | string | The name shown on screen |
| `status` | string | `Pass`, `Warn`, `Fail` or `Skip` (could not be checked, for example because the game was not found) |
| `detail` | string | What was found |
| `advice` | string or null | What to do. Always present for `Warn` and `Fail` |

The ids of `doctor` (19), in today's order: `platform`, `not-elevated`, `this-copy`, `game-found`, `exe-build`,
`game-closed`, `other-mods`, `other-files`, `flawless-widescreen`, `video-library`, `compat-mode`, `fault-tolerant-heap`,
`settings-file`, `game-path`, `virtualstore`, `screen`, `graphics-card`, `relight`, `last-run`
(`fault-tolerant-heap` and `virtualstore` added in 1.0.0-rc.3, `not-elevated`, `other-files` and `flawless-widescreen` in 1.0.0-rc.6,
`graphics-card` in 1.0.0-rc.7; added checks need no new `schemaVersion`). `graphics-card` names the graphics adapters and
warns when the graphics fix is on with Intel Arc graphics and nothing else (Intel's current OpenGL driver crashed the
game with it); since 1.0.0-rc.8 it is `Pass` there once the last start's log shows Relight's workaround for Intel's
driver in and a good end. Since 1.0.0-rc.9, with the fix on by default on Intel Arc, the time before such a start
is a note in `detail`, not a warning. It is `Skip` where the adapters cannot be read. Checks are added between
releases, so the order is not fixed: go by `id`, not by position.

The ids of `verify`: `install`, then, only when an install record can be read,
`files`, `payload`, `backups`, `exe`, `settings`, `graphics-card` (only when it warns, as in
`doctor`; added in 1.0.0-rc.7), `last-run`, `windows-record`. Because a row can be there or not, the order
is not fixed: go by `id`, not by position. The last one
("Windows crash record") is `Skip` when not on Windows, `Pass` when Windows recorded no crash of
the game in seven days, `Warn` for a crash (naming the file and whose it is; since 1.0.0-rc.9 a crash recorded
before the last start that ended well, `healthy` in a newer loader log, is a `Pass` with a note instead) and `Fail` when
Windows refused to load Relight's loader or the graphics fix. A refusal of the loader older than
the loader's latest log is over (the loader has run since); a refusal of the graphics fix is over
only when that newer log also says `k1dc loaded`. One that is over is named in a `Pass`. Since 1.2.0 the row
also reads Windows' "Application Hang" record (event 1002: the game stopped answering and Windows closed it). The
newest record being a hang is a `Warn` (a refusal not yet over stays the `Fail`, naming the hang after it) that says "not responding", when, and how long after its start, with
advice to run `relight report` first; a hang before the last good start (one that reached `healthy`, or closed in an orderly way at least ten
seconds after `applying` with `gate reached`) is in the past, like a crash; heap damage with the save fix on never is. The
`last-run` row of a start that died, or of the start the crash guard skipped after it, adds the hang of that
start to its `detail` when there is one. The JSON shape is unchanged: a hang is told only in `detail` and
`advice`, and is never a crash (see `crash` under `run`).

## `install`, `uninstall`, `restore`

`result` is the plan and what came of it (`ChangeReport` in `src/Relight.Cli/ChangeFlow.cs`).

| Field | Type | Meaning |
|---|---|---|
| `outcome` | string | One of the values below |
| `summary` | string | One line for people |
| `plan` | array | The steps, in order: `text` (string) and `alreadyDone` (boolean: the PC is already in that state) |
| `notes` | array of strings | Things worth knowing (the "Good to know" list) |
| `refusals` | array of strings | Why nothing was done; empty when it could be done |
| `done` | array of strings | What was done, step by step |
| `problems` | array of strings | What could not be done or put back |

| `outcome` | Exit code | Means |
|---|---|---|
| `done` | 0 | Everything in the plan was done |
| `nothing-to-do` | 0 | The PC is already in the wanted state |
| `dry-run` | 0 | `--dry-run`: the plan only; nothing was changed |
| `refused` | 3 | Nothing was changed: see `refusals`, or stderr (not confirmed; another Relight is working on this game) |
| `cancelled` | 130 | The question was answered with no (never with `--json`, which never asks), or Ctrl+C stopped the copy of the saves before the game folder was touched (also with `--json`) |
| `rolled-back` | 1 | A step failed and every change was undone |
| `incomplete` | 4 | Something could not be put back; see `problems`. The record is kept, and the command can be run again |

## `run`

One document when `run` ends, whatever the outcome. What `run` prints for people (starting,
waiting, the plan of a size change) goes to stderr. The game's start and the wait are as without
`--json`; a size change needs `--yes`, as any change with `--json` does.

| Field | Type | Meaning |
|---|---|---|
| `outcome` | string | Below |
| `summary` | string | One line for people |
| `resolution` | object or null | With `--resolution`: the size change as [install](#install-uninstall-restore) reports it (`nothing-to-do` when that size was already set up); `null` without `--resolution` |
| `verify` | object or null | After the game was closed: what [verify](#doctor-and-verify) found; `null` otherwise |
| `seconds` | number or null | How long the game's process lived, in seconds with one decimal; `null` when Windows did not let Relight hold the process, or it was not waited for. Added in 1.0.0-rc.7 |
| `exitCode` | string or null | The process's exit code as Windows gave it: `"0"`, `"3"`, or Windows' own codes in hex (`"0xC0000005"`); `null` when unknown. Added in 1.0.0-rc.7 |
| `crash` | string or null | For `ended-early`: Windows' crash record of that process, in words (module, offset, code); `null` when there is none. A hang record (the game not responding) is never taken for a crash here. Added in 1.0.0-rc.7 |

| `outcome` | Exit code | Meaning |
|---|---|---|
| `refused` | 3 | Not started: not Windows, the game not found or running, the exe not Steam's own (at the first look, or when it is looked at again just before the start), Relight not installed or not in order (`summary` says which) |
| `not-started` | 3, 130, 1 or 4 | The size change did not end `done` (see `resolution`): the game was not started. The exit code is the change's |
| `start-failed` | 1 | Windows could not start the game |
| `started` | 0 | `--no-wait`: the game was started |
| `not-seen` | 1 | The game did not appear within three minutes |
| `stopped-waiting` | 130 | Ctrl+C while waiting; the game was left alone |
| `ended-early` | 1 | The game's process ended within 15 seconds of its start. `summary` says which kind: "a failed start" when there is a sign of failure (Windows' crash record, an exit code other than 0, or a log the crash guard counts, which is an `exit` less than 10 seconds after `applying`), otherwise "an early end" (the crash guard's limit is 10 seconds, not 15, so it does not count such a start; a start on which the loader applied nothing is reported this way too). An early end with exit code 0, no crash record and no sign in that process's own log that the game itself ran (`gate reached` after `applying`, or a `stopped:` line) is Steam's stub handing the start on; `run` waits for the game instead. A log last written before the process started is not its own. Added in 1.0.0-rc.7; the two kinds since 1.0.0 |
| `closed` | 0 or 1 | The game was closed; the exit code is verify's |

## `about`

| Field | Type | Meaning |
|---|---|---|
| `version` | string | The tool's version |
| `commit` | string | The source commit the exe was built from (its first twelve characters); empty when unknown |
| `developerBuild` | boolean | True for a build made without the loader. Such a build cannot install anything |
| `bundled` | array | The files inside the exe that it installs into the game folder, below |
| `credits` | array | Whose work Relight builds on: `who`, `work`, `licence`, `use`, `link` |

Each `bundled` entry:

| Field | Type | Meaning |
|---|---|---|
| `id` | string | `k1dc` (the graphics fix) or `loader` |
| `name` | string | What it is |
| `sha256` | string | The fingerprint it must have, upper-case hex |
| `size` | number | Bytes |
| `version` | string | Its version (for the loader: its log format number) |
| `licence` | string | Its licence |
| `origin` | string | Where it comes from: a URL, or that it is built from this source |

`about --licenses` prints text, not JSON.

## Errors

When a command with `--json` cannot finish, stdout holds this object instead of a result. The
same message and advice also go to stderr as text. It was an addition to schema version 1 (a
command that fails used to print nothing on stdout); it is unchanged in schema version 2.

```json
{
  "schemaVersion": 2,
  "relightVersion": "1.2.0",
  "error": {
    "kind": "blocked",
    "exitCode": 1,
    "message": "Relight could not go on: ...",
    "advice": "Nothing more was changed. ..."
  }
}
```

| Field | Type | Meaning |
|---|---|---|
| `error.kind` | string | `blocked`: something on the PC stopped it (a file in use, a folder it may not read or write); exit code 1. `internal`: a fault in Relight itself; exit code 70, and a crash file was written |
| `error.exitCode` | number | The process exit code that goes with it |
| `error.message` | string | One sentence |
| `error.advice` | string | What to do next; for `internal`, where the crash file is |

A script tells a result from an error by which of `result` and `error` is present.
