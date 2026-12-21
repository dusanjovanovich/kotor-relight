# Security

Relight changes how a game runs on someone's everyday PC. This page is for players who want to know what they are
running, and for reviewers who want to check it. It says what Relight protects, from what, where the guards are in
the code, and how to check a download. How to report a problem privately is in [SECURITY.md](../SECURITY.md). The
full safety rules, each with the tests that enforce it, are in [safety.md](safety.md).

**Status.** Version 1.2.0 is the latest release. The guards below are enforced by unit and end-to-end tests on a
simulated PC, and by build checks. Relight has been tried on one real PC, a laptop with Intel Arc graphics and
Windows 11; what was seen there is in the [README](../README.md#what-is-tested) and [testing.md](testing.md).
Where a guard has not yet run on Windows, this page does not claim it has. The loader of 1.2.0 (version 13) ran in
the real game on that PC with the candidate 1.2.0-rc.1 (2026-12-18), the loader of 1.1.0 (version 12) with the
candidate 1.1.0-rc.2 (2026-12-17), and the loader of 1.0.0 (version 10) with the candidate 1.0.0-rc.11
(2026-12-15); earlier tests used versions 5 to 9 and 11.

The repository went up on GitHub as a private repository on 2026-12-15 and was made public on 2026-12-17. While it was private there were no
build attestations, and CodeQL, the OpenSSF Scorecard and dependency review did not run. So 1.0.0 has checksums
only; 1.1.0, the first release made since then, is the first with attestations. The scans first ran on 2026-12-17,
and every run passed; the alerts they raised are [below](#code-scanning-alerts). `eng/setup-repo.ps1` sets up the repository settings
described below: rulesets, immutable releases, the approval step.

## Principles

- **Least privilege.** Relight never asks for administrator rights (its manifest says `asInvoker`), and refuses to
  change anything when it is started elevated through UAC ("Run as administrator"). It writes only the user's own
  registry hive (HKCU), and there one compatibility value for the game's exe. The machine-wide hive (HKLM) is only
  read. Without elevation there is no confused deputy: anything Relight can be tricked into writing, the user
  could already write.
- **No network code at all.** No downloads, no update check, no telemetry, no crash upload. The build fails on any
  use of HTTP, sockets or DNS in shipped code. `relight run` asks Windows to open a `steam://` link; what Steam
  then does is Steam's business.
- **Fingerprint before touching anything.** The game's exe must match a SHA-256 on a list built into the tool.
  Nothing can add to that list at run time. An unknown exe is never changed.
- **Plan, ask, apply under a lock, with a re-check.** A change is shown as a full plan first. Only `y` or `yes`
  typed at a real terminal counts; piped input is never a yes. After the yes, Relight takes a lock (a file opened
  with no sharing) and builds the plan again. If anything moved while the question was on screen, it stops.
- **Exact undo through the journal.** Every change is written to a journal before it is made, with what was there
  before. Undo puts back only what is still exactly what Relight wrote.
- **The game's exe is never edited on disk.** Patches are made in memory, inside the game's own process, and only
  after every byte to be replaced was checked against the expected original, all or none per group.
- **Atomic writes.** A file is staged, flushed, read back, then swapped in. A run cut off at any moment can be
  finished or undone.
- **A way out of every state.** From any state, `install`, `uninstall` or `restore` makes progress, and the game's
  video library is never left missing.
- **Redaction in reports.** `relight report` replaces the user name, home folder and PC name before anything goes
  into the zip. It sends nothing.
- **Pinned, checksummed third-party files.** The one file not built from source here, Synchro's graphics fix, is
  pinned by SHA-256 and checked by both the tool and the loader.

## Threat model

### What is protected

| Asset | Why it matters |
|---|---|
| The game install | A damaged game, or one that cannot start, is the first thing a player would notice |
| The saves | Hours of play. They are never touched in place, and a copy is made before the first install |
| The registry value | Relight's one per-user compatibility value for the game's exe must come back exactly as it was |
| The user's other files | Nothing outside the game folder and Relight's data folder may be written or deleted |
| The user's privacy in reports | A report is often posted in public, so it must not name the person |

### What could attack it, or go wrong

| Threat | What Relight does |
|---|---|
| A tampered download | Checksums and a bill of materials for every release file; build-provenance attestations from the first release after the repository became public ([How to check a download](#how-to-check-a-download)) |
| A tampered or swapped graphics fix | Its SHA-256 is checked when the tool reads its own payload, and again by the loader each time the game starts. The loader holds the file open, so it cannot be swapped between the check and the load |
| Another mod's DLL in the game folder | A `binkw32.dll` that is not the game's own (another mod's proxy) is recognised and left alone. Relight neither installs over it nor removes it |
| A swapped game exe | Fingerprinted at the first look, and again right before `relight run` starts it |
| An edited journal | Not trusted. It must name the same game folder, only Relight's own files, SHA-256 fingerprints in the right format, plain ini keys, and registry changes for the game's exe only |
| An edited `relight.cfg` or loader log | Read with a size limit (4096 bytes for the settings, 1 MB from each end of the log), printable text only |
| A junction or symbolic link planted in Relight's folders | Refused where Relight would write or delete through it. A link inside a folder Relight deletes is removed as a link, never followed |
| A data folder pointed at the wrong place | `RELIGHT_HOME` must name an empty folder, one Relight marked as its own, or one holding only an earlier Relight's data ([below](#environment-variables)) |
| A malicious change to the repository | Every change goes through a pull request with green checks; workflows are linted; the loader's fingerprint is locked; releases are drafts a person reviews ([Supply chain](#supply-chain-and-releases)) |
| A compromised CI tool or action | Every action is pinned by commit SHA, and every downloaded tool is checked by SHA-256. The job that can publish runs no repository code and only makes a draft |

### Trust boundaries

- **The game folder.** Writable by the user and by other mods. Everything read from it is untrusted: the exe is
  fingerprinted, the video library is parsed with every offset range-checked, and settings and logs are read with
  limits.
- **The data folder**, `%LOCALAPPDATA%\Relight` or the folder named by `RELIGHT_HOME`. Writable by the user. The
  journal and backups there are checked before they are believed, and a backup goes back only with its recorded
  fingerprint.
- **Environment variables.** Read as given; Relight's own two are checked ([below](#environment-variables)).
- **The journal and the logs.** Relight writes them, but anyone who can log in as the user can edit files on disk.
  They are treated as input, not as truth.
- **The third-party `.asi`.** Synchro's graphics fix is not built from source here. It ships exactly as released
  upstream and is trusted only because its SHA-256 matches the pin (`third_party/k1dc/MANIFEST.json`, compiled
  into the loader). Since 1.0.0-rc.8 the loader reads the loaded fix's headers and import table in memory to find
  one slot. Every offset is checked against the image's size first (`rl_image_size`, `rl_find_import`).

### Out of scope

- The game itself, its bugs and its own handling of files.
- Steam, its client, its network use and its copy protection.
- The internals of Synchro's graphics fix. Relight pins and loads it, and reports what it logs, but does not
  review or control what it does inside the game. One exception, since 1.0.0-rc.8: the loader sees the names the
  fix looks up through `GetProcAddress`, and changes the answer for two of them
  ([safety.md, rule 7a](safety.md#7a-one-import-slot-of-the-graphics-fix-changed-in-memory)).
- A compromised Windows account. Anyone who can run code as the user can already change the game, the saves and
  Relight's files. Relight does not try to defend against that.

## What Relight never does

Relight never does any of these:

- Ask for administrator rights, or change anything when started elevated.
- Write the machine-wide registry, system folders or any other program's folder.
- Edit the game's exe on disk.
- Change a game whose exe it cannot identify.
- Use the network: no downloads, updates, telemetry or uploads.
- Change anything without a plan shown and a yes typed at a terminal (or `--yes`).
- Delete a copy of your saves, unless asked with `--purge --delete-saves-backup`.
- Follow a link when it deletes.
- Load any DLL into the game but the one whose fingerprint is compiled into the loader.
- Pause the game's threads, or write to or inject into another process. One thing it does do: while it waits,
  `relight run` keeps a read-only handle to the game's process, to see when the game ends and with which exit
  code. It reads nothing else from the process and changes nothing in it.
- Ask you to add an antivirus exclusion, or to switch off SmartScreen, Smart App Control or any other protection.
- Send a report anywhere. You decide whether to attach it.

## What stays on your PC, and what the loader changes

Nothing leaves your PC by Relight's doing. The tool writes one log a day under `%LOCALAPPDATA%\Relight\logs`. After
a fault of its own it also writes a crash file there, with your names taken out. Both are deleted after 30 days.
The log holds the commands you ran and what they found, including your game folder path.

The loader writes `relight\relight.log` in the game folder each time the game starts. `relight report` collects
these into one zip on your own disk, with names replaced, lists what it put in, and asks you to look before
attaching it anywhere. A game folder outside your home folder keeps its path as it is.
`relight uninstall --purge` removes the logs and Relight's record for the game.

What the loader changes in the running game is all in memory and only in the game's own process. Each group goes
in only if every byte it replaces is the one expected:

- Four crash guards: small jumps at four fixed places in the game's code.
- With widescreen on: two numbers of one comparison and, for the first moments of the start, a few of the game's
  own import slots. This is the start gate ([ADR 0013](adr/0013-start-gate.md)); what happens when the gate is
  missed is a [design limit](known-issues.md#design-limits).
- With widescreen and the HUD pinning on (since 1.0.0-rc.9): hooks in two of the game's functions. Through them
  the HUD's controls are moved to the screen's edges, and the few that reach across the layout are stretched
  ([ADR 0018](adr/0018-pin-the-hud-retire-interface-scaling.md)). Relight has no interface scaler. The one of
  [ADR 0014](adr/0014-interface-first-wave.md) and [ADR 0019](adr/0019-interface-scaling-from-a-census.md) (hooks,
  layout numbers, row heights, fonts, a line-breaker guard) is removed in loader 12
  ([ADR 0020](adr/0020-interface-scaling-removed.md)).
- With the graphics fix on: one import slot of the fix itself (Windows' `GetProcAddress`) points at Relight's
  code, so that the fix's fragment programs reach the graphics driver with a zero byte at the end. The fix's file
  is not changed. This is the workaround for Intel's driver, new in 1.0.0-rc.8 and seen working on the real PC on
  2026-12-14 ([ADR 0017](adr/0017-wrapping-one-call-of-the-graphics-fix.md)).
- With the experimental save fix on: a call to Relight's code at one place in the game's save routine. It is off
  by default, and can damage saves if it is wrong for this game
  ([ADR 0016](adr/0016-fixes-from-kmrp-research.md), [safety.md](safety.md)).

Eight things this design does not do, each decided and left as it is for 1.0, are listed in plain words under
[Design limits](known-issues.md#design-limits) in the known issues.

## Environment variables

Relight honours two variables of its own:

- **`RELIGHT_HOME`** moves the data folder. Purge and tidy delete Relight's files there, so it must be a folder of
  Relight's own. A drive's root and the user's home folder are refused, and so is any folder that already holds
  something and lacks Relight's mark. A missing or empty folder is used, and so is one holding nothing but an
  earlier Relight's data (`games\<id>`, `logs`, `lock`). The first command that changes something marks it with
  `relight-data-folder.txt`; read-only commands create neither the folder nor the mark. Purge removes the mark
  with the folder.
- **`RELIGHT_STEAM_ROOT`** names a Steam folder to look in for the game, before the one the registry names. It is
  there for testing. It changes only where the game is looked for: a game found through it passes every check a
  game found through Steam passes, and nothing is written because of it.

System variables read: `LOCALAPPDATA` and `ProgramFiles(x86)` (where to look), `USERPROFILE` or `HOME` (the
Desktop for a report, and what to redact), `USERNAME` or `USER` and `COMPUTERNAME` (what to redact), `NO_COLOR`
and `TERM` (whether to use colour).

## How to check a download

Each release has `SHA256SUMS.txt` beside the zip. On Windows:

```
Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
```

The hash must equal the line for that file. This catches a broken or swapped download. But the checksum file comes
from the same place as the zip, and someone who could replace one could replace both. It is the weaker check.

The stronger check is GitHub's build-provenance attestation: a signed statement of which repository, workflow and
commit built the file. Version 1.0.0 has none (see Status, above). 1.1.0, the first release made since the repository
became public on 2026-12-17, is the first that has one. From then on, with the GitHub command-line tool (`gh`):

```
gh attestation verify relight-<version>-win-x64.zip --repo dusanjovanovich/kotor-relight
gh attestation verify relight-<version>-win-x64.zip --repo dusanjovanovich/kotor-relight --predicate-type https://spdx.dev/Document/v2.3
```

The first must succeed and name `.github/workflows/release.yml` in this repository. The second shows the software
bill of materials (`relight-<version>.spdx.json`, also a release file): the NuGet packages compiled into the exe.

**The bundled graphics fix.** `third_party/k1dc/MANIFEST.json` names Synchro's upstream release (`origin`), the
SHA-256 of that release zip (`originSha256`), and the SHA-256 of the `.asi` inside it (`sha256`). To check that
Relight ships it unmodified, download the zip from `origin` yourself and compare its SHA-256 with `originSha256`.
Then unzip it and compare the `.asi` with `sha256`. After an install, the file in the game folder is
`relight\k1-modern-driver-compatibility.asi`, and it must have the same `sha256`.

## SmartScreen, Smart App Control and antivirus programs

Relight is new and, in version 1, not code-signed ([ADR 0015](adr/0015-signing.md)). Expect:

- **SmartScreen** ("Windows protected your PC", "Unknown publisher") on the first run. Check the download as
  above, then choose "More info" and "Run anyway".
- **Smart App Control**, where it is switched on, may block the exe, or the loader inside the game, with no way
  past it. Relight offers none. `relight uninstall` puts the game back.
- **Antivirus programs** may flag the loader. No engine flagged the loader of 1.0.0; three flagged an earlier one,
  and one the loader of the candidate 1.1.0-rc.1. None flagged the loader of 1.1.0 or of 1.2.0. The next section says which, why, and what to do.

## What antivirus scanners say about Relight

The latest scan is of 1.2.0, the latest release (2026-12-18): no engine flagged its `relight.exe`, its zip or its
loader (version 13). Before it, no engine flagged the files of 1.1.0 (2026-12-17; its loader 0 of 69) or of 1.0.0's
last candidate, 1.0.0-rc.11 (2026-12-15); one engine flagged the loader of the candidate 1.1.0-rc.1, and three the
loader of an earlier candidate of 1.0.0. (The loader is the small `binkw32.dll` that Relight puts into the game
folder.) A scanner's verdict can also change with its next update. This section gives the files of each release,
newest first, then the history, the reason, a way to check the file yourself, and what to do.

**1.2.0, the latest release.** The loader of 1.2.0 is version 13 (SHA-256 `2ad1eed2…`, the value in
`native/LOADER.lock`; 52,224 bytes). On 2026-12-18 the maintainer uploaded the files of the test build 1.2.0-rc.1
(the loader, `relight.exe` and the zip), and then `relight.exe` and the zip of the release, to VirusTotal. No engine
flagged any of them; exact engine counts were not recorded.

| File | Engines that flagged it | Labels |
|---|---|---|
| `binkw32.dll`, the loader of 1.2.0 (version 13, SHA-256 `2AD1EED21A75A792314D8BBD9F97D4D11BBDF5CC58543354CB46AAB73386734D`, the value in `native/LOADER.lock`) | None | None |
| `relight.exe` of 1.2.0, as GitHub built it for the release (SHA-256 `BCFFFA7F21B3DEC8198ACB9141FB0BA5AAB1D9AD6AC92C03BB5C275A29E1964F`) | None | None |
| `relight-1.2.0-win-x64.zip`, the release download (SHA-256 `987E4A11D3BF99B647230C9A1BA1CE30C4604DD4D82B165C603D266D12C12EDD`) | None | None |

The loader is the same file that 1.2.0 ships and that ran in the PC check of loader 13. The exe and the zip were
scanned on the day of the release, from the published files.

**1.1.0.** The loader of 1.1.0 is version 12 (SHA-256 `03140dfa…`, the value in
`native/LOADER.lock`; 50,176 bytes, without the interface scaler). On 2026-12-17 the maintainer uploaded it to
VirusTotal (https://www.virustotal.com), and then the exe and the zip of the release:

| File | Engines that flagged it | Labels |
|---|---|---|
| `binkw32.dll`, the loader of 1.1.0 (version 12, SHA-256 `03140DFA84BFF1B7A12956D5632D728FECEFC800213586B1D33424D6D6541F58`, the value in `native/LOADER.lock`) | 0 of 69 | None |
| `relight.exe` of 1.1.0, as GitHub built it for the release (SHA-256 `C56CF629CB111CAE22B9FAB9FFF94D84E3224CEE21F58E084E683F147F90F5B6`) | None | None |
| `relight-1.1.0-win-x64.zip`, the release download (SHA-256 `B433433E16B3FF08EFA3590E81DBE66E22BE52D3F1F3FC2C666E5027EA3A82D0`) | None | None |

The loader is the same file that 1.1.0 ships and that ran in the PC check of loader 12. The exe and the zip were
scanned on the same day, from the draft release, before it was published; the release notes say the same.

**1.0.0.** On 2026-12-15 the files of the last candidate, 1.0.0-rc.11, were uploaded one by one to VirusTotal. Its
code is the code of 1.0.0, and its loader is the loader of 1.0.0.

| File | Engines that flagged it | Labels |
|---|---|---|
| `relight.exe`, the tool | 0 of 67 | None |
| `binkw32.dll`, the loader (version 10, SHA-256 `ad365f6a…`, the value in `native/LOADER.lock`) | 0 of 69 | None |

**The candidate of 1.1.0** (never published). On 2026-12-16 the files of 1.1.0-rc.1 were uploaded:

| File | Engines that flagged it | Labels |
|---|---|---|
| The tool zip `relight-1.1.0-rc.1-win-x64.zip` (SHA-256 `f99edb28…`) | 0 of 64 | None |
| `relight.exe`, the tool (SHA-256 `3c1545fd…`) | 0 of 65 | None |
| `binkw32.dll`, the loader (version 11, SHA-256 `754eb467…`, the value `native/LOADER.lock` held for that candidate) | 1 of 69 | Cynet, without a family name |
| The self-test kit's zip (a developer tool, not in the release) | 7 of 50 | Stand-ins that imitate the Steam game's layout, as above |

The one label on loader 11 is again a model's score, like those on version 9; what moved it is not known. The
installed loader ran through the whole test walk on the tested PC.

**The history.** Files of earlier candidates of 1.0.0, scanned on 2026-12-15:

| File | Engines that flagged it | Labels |
|---|---|---|
| The loader of an earlier candidate (version 9, SHA-256 `48f35033…`, without version information) | 3 of 69 | Microsoft: `Trojan:Win32/Wacatac.B!ml`. Symantec: `ML.Attribute.HighConfidence`. Cynet |
| The stand-in game of the self-test kit (a developer tool) | 16 of 69 | It imitates the layout of the Steam game's exe, and scanners read that layout as "packed" |
| The other stand-in files of the self-test kit | 1 to 4 of 69 each | |

The three labels on the version 9 loader came from machine-learning models, which score the shape of a file. None
of the three named a known malware family. Microsoft Defender did not block the installed loader on the tested PC
in any test.

Version 10 followed. It does the same job as version 9. It carries version information (a file description, a
product name and a copyright line), because heuristic models give a bare DLL a worse score, and it has ten
hardening items. Its scan is clean. Which of the changes moved the three models is not known.

**A verdict can change.** A scanner's models are updated often, and the loader still has the shape described
below. A clean scan on one day does not promise a clean scan later, so the advice in this section stays.

**Why a heuristic may flag the loader.** The loader openly does four things:

- It is a small DLL without a code signature.
- It stands in for the game's video library. It has that library's name, so the game loads it, and it passes
  every video call on to the real library.
- It loads one more DLL into the game: the graphics fix.
- It changes the game's code in memory.

Malware does the same four things, and a model that sees only the file cannot know what they are for. In Relight
each one is documented ([how it works, chapter 4](how-it-works/04-getting-code-into-the-game.md) and
[chapter 5](how-it-works/05-hooks-and-byte-patches.md)) and limited. The loader loads only the one file whose
fingerprint is compiled into it, and it changes the game's code only where the original bytes are exactly the
expected ones. The loader is plain C in `native/loader`. It is not packed, and it imports nineteen ordinary
`kernel32.dll` functions and nothing else.

**How anyone can check the loader.**

1. Read the source in `native/loader`.
2. Compare fingerprints. The loader is built reproducibly: the same source and the same compiler version give the
   same file, byte for byte. Its SHA-256 is in `native/LOADER.lock`. `relight about` prints the SHA-256 of the
   loader inside your copy of Relight. This command prints the SHA-256 of the installed file:
   `Get-FileHash "<game folder>\binkw32.dll" -Algorithm SHA256`. The three numbers must be equal.
3. Look the SHA-256 up on VirusTotal. That needs no upload.

**If an antivirus program removes or blocks `binkw32.dll`.** The game then does not start, because it needs a file
of that name. Nothing else is damaged, and your saves are not touched. `relight verify` shows what is missing. Any
of these three ways brings the game back:

- To keep Relight: restore the file from the antivirus program's quarantine, or allow it there, and run
  `relight install`. Whether to allow a file is your decision. Relight never asks you to switch protection off or
  to add an exclusion.
- To remove Relight: `relight uninstall`. It puts the game's own video library back.
- Without the tool: Steam > the game > Properties > Installed Files > "Verify integrity of game files". Steam's
  check is expected to put the game's own file back; other projects' notes say so, and we have not observed it.

**Reports to the vendors.** The project has sent no false-positive report: the scan of 1.0.0's loader was clean, so
none was needed. If a scanner flags a file of Relight on your PC, you can help in two steps:

1. Check the download first (the hash and, where the release has one, the attestation, above). If a check fails,
   do not run the file, and report it privately ([SECURITY.md](../SECURITY.md)).
2. If the checks pass, tell the vendor through its false-positive form (Microsoft:
   https://www.microsoft.com/wdsi/filesubmission ), and tell the project ([SUPPORT.md](../SUPPORT.md)). Include the
   product's name and version, the exact label, the file and the Relight version.

**What the project decided because of this.**

- The self-test kit is no longer part of a release. Its stand-in game drew the most detections, and a player does
  not need it. It is a developer tool now ([testing.md](testing.md#the-stand-in-game)).
- Loader version 10 carries version information.
- Before a release is published, the maintainer uploads the tool zip, `relight.exe` and the loader to VirusTotal.
  A label from Microsoft's scanner, or a named malware family from several major engines, holds the release back
  until it is understood and answered.
- The released loader must be the locked one: its SHA-256 equals the value in `native/LOADER.lock`.
- Code signing would help most. Why version 1 is unsigned, and the plan: [ADR 0015](adr/0015-signing.md).

## The self-contained .NET runtime

`relight.exe` carries its own .NET runtime (.NET 10), so nothing has to be installed and no other program's
runtime is used. The other side: Windows Update does not patch the runtime inside it. A security fix in .NET
reaches users only through a new Relight release.

The release policy: the SDK is pinned (`global.json`), and Dependabot proposes .NET updates monthly. (From
2026-12-15 until the repository was made public on 2026-12-17, only security updates arrived.) When a .NET security
update concerns something Relight uses (reading files, JSON, text, the console), a patch release is made with the
fixed runtime. That is best effort by a solo maintainer. Relight has no network code and runs only for the length
of one command, which keeps most .NET advisories out of its reach. The loader inside the game is plain C and does
not use .NET at all. Only the latest release is supported ([SECURITY.md](../SECURITY.md)).

## Where the guards are

For reviewers who want to read the real code rather than this page:

| Guard | Code | Tests |
|---|---|---|
| Fingerprint check of the exe | `GameInspector` (`src/Relight.Core/Games`), the list in `src/Relight.Core/Profiles/kotor1-steam.json` | `GameTests.One_changed_byte_makes_the_exe_unknown` |
| Video library is the game's own | `PeImage` (bounded parsing), `InstallPlanner` | `ChangeTests.Install_refuses_a_video_library_it_does_not_fully_cover_or_cannot_read` |
| Atomic writes, deletes that never follow links | `AtomicFile` (`src/Relight.Core/Changes`) | `AtomicFileTests`, `FaultInjectionTests` |
| Journal validation | `JournalStore` in `src/Relight.Core/Changes/Journal.cs` | `ChangeTests.A_journal_that_names_anything_but_relights_own_files_is_not_believed` |
| Link refusal (`relight` in the game folder; the data folder itself, `games`, `games\<id>`, its `backups` folder and the `logs` folder) | `AtomicFile.IsLink`, used by `InstallPlanner` and `RemovalPlanner` | `ReparsePointTests` |
| Elevated refusal | `WindowsProcessToken` (`src/Relight.Infrastructure.Windows/WindowsAdapters.cs`), the planners, doctor's `not-elevated` check | `ElevationTests`, `BehaviourTests.An_elevated_run_is_refused_with_exit_3_and_plain_advice` |
| `RELIGHT_HOME` marker | `SystemEnvironment.DataFolderFor` and `Claim` (`src/Relight.Infrastructure`), called from `ChangeFlow` | `RealDiskTests.Relights_data_folder_given_by_variable_is_empty_or_marked_as_relights_own`, `A_data_folder_from_an_earlier_relight_without_a_mark_is_accepted_and_marked_when_claimed`; `BehaviourTests.Only_a_command_that_changes_something_claims_the_data_folder` |
| Plan, yes, lock, plan again | `ChangeFlow` (`src/Relight.Cli`), `FileInstanceLock` | `BehaviourTests.Nothing_is_changed_without_a_yes` |
| `run` checks the exe again | the `run` command in `src/Relight.Cli/Commands.cs` | `BehaviourTests.Run_looks_at_the_exe_again_just_before_it_starts_the_game` |
| Crash file, created new | `CrashFile` (`src/Relight.Cli`) | `BehaviourTests.A_crash_file_never_overwrites_an_earlier_one_from_the_same_second` |
| Redaction in reports | `Redactor` in `src/Relight.Core/Reports/ReportBuilder.cs`, `ReportWriter` | `RemovalTests.Names_are_taken_out_of_a_report` |
| No network | `eng/banned/BannedSymbols.Network.txt` (a build error) | `ArchitectureTests.No_shipped_assembly_references_networking` |
| Graphics fix pinned | `EmbeddedPayloadStore` (`src/Relight.Infrastructure/Payload.cs`), `native/loader/k1dc_pin.h`, `load_graphics_fix` in `native/loader/loader.c` | `FileFormatTests.The_pin_compiled_into_the_loader_is_the_manifest_fingerprint_of_the_bundled_file` |
| Workaround for Intel's driver: one slot of the fix, written once and read back; every other name unchanged | `native/loader/glwrap.c`, `wrap_graphics_fix` in `native/loader/k1dc.c` | the simulated end-to-end test in `native/tests/host_tests.c`; `native/fuzz/fuzz_glwrap.c`; scenarios in `eng/loader-run.ps1` |
| Patches all or none, after original-byte checks | `group_is_stock` and `apply_group` in `native/loader/apply.c` | `native/tests/host_tests.c` |
| Start gate (widescreen only if the loader got in first) | `native/loader/gate.c` | scenarios in `eng/loader-run.ps1` |
| Crash guard (a start that died switches Relight off) | `rl_guard` in `native/loader/guard.c` | `test_guard*` in `native/tests/host_tests.c`, `native/fuzz/fuzz_guard.c` |
| The loader imports only what was written | `eng/native.ps1` (inspection of the built DLL) | the same step, in every `verify` |

## Reviews before 1.0.0, and what they found

Before 1.0.0 the whole repository was reviewed once more, with extra depth on what had changed since 1.0.0-rc.6.
These reviews were directed by the maintainer and carried out with AI coding tools. **They are not an independent,
third-party audit.** No finding was rated high or critical. Everything found is listed here with what became of
it.

A last pass before 1.0.0 (loader version 10) closed ten hardening items in the loader and the open items in the
tool. What was weighed and left as it is, is no longer "open": those eight points are the
[design limits](known-issues.md#design-limits) in the known issues.

| Review | Scope and method |
|---|---|
| C review of the loader, by hand | Every function of `native/loader` read whole against the Trail of Bits `c-review` bug-class catalogue; each byte table and generated stub disassembled and compared with its comment; suspected bugs confirmed with libFuzzer and AddressSanitizer on the build machine |
| C review of the loader, formal | The Trail of Bits `c-review` workflow (version 2.0.4): the code cut into units by a parser, four reviewers, a sweep over the bug classes nobody had reported, and an audit of shared state. Its coverage check accepted 340 of 352 ledger entries, so the tool marks its own coverage as unverified |
| Security review of the changes | Everything changed since 1.0.0-rc.6, read for what a hostile or damaged file, log, Windows event or crash report could make the tool or the loader do |
| Tests and build files | Every test read for assertions that prove nothing and for behaviour without a test; the project and packaging files read for build mistakes |
| Whole-repository review | Bugs, dead code, and contradictions between code and documentation |
| Against the real game | The bytes Relight expects at each of its 33 places in the game compared with the unwrapped game in memory (all 33 equal); the import reader run on the real game image and the real graphics fix; the 85 exports of the game's video library checked against the list the proxy is built from |
| Fuzzing | Seven targets, 25 seconds each in the gate: the settings reader, the game-settings reader, the import reader, the crash guard's log reader (against an independent second implementation) and, new with loader 10, the HUD hooks, the workaround for Intel's driver and the save fix's handler |

### In the loader

| Finding | Severity | Outcome in 1.0.0 |
|---|---|---|
| The HUD pinning wrote the panel's size after calling the game's own function for each control, without checking again that the panel's memory could still be written | Low | Fixed: it looks again; a test reproduces the case |
| The HUD pinning called, for each control, a function address it had saved before the game's code ran | Low | Fixed: the address is read and checked again before each call |
| A layout name shorter than sixteen characters at the very end of readable memory was not read (the HUD then stayed unpinned) | Low | Fixed |
| When the game's function misbehaved part-way, controls already moved were left outside their panel | Low | Fixed: the panel still gets the screen's size; the pinning stops for that run |
| The crash guard could not notice a game that died right after its HUD was first changed, because that usually happens after the first half minute | Low (safety) | Fixed: the loader notes the change and, five seconds later, that the game is still running. Without the second note the next start leaves the HUD unpinned ([safety](safety.md)) |
| A log that could not be written (a full disk) left the next start's crash guard blind while changes still went in | Low | Fixed: when the log's first line cannot be written, nothing is applied |
| A previous log that existed but could not be opened or read was taken for "no log", which forgets earlier failed starts | Low | Fixed: that start applies nothing and says why |
| The graphics fix's file was fingerprinted without a size limit (the byte count would wrap past 4 GiB, and reading would hold the game's start) | Low | Fixed: a file over 64 MiB is refused |
| Handler slots handed to the patch builder were left uninitialised for groups that do not use them | Info | Fixed: zeroed |
| The hexadecimal writer trusted its caller's digit count | Info | Fixed: bounded |
| The call helpers did not clear the processor's direction flag after calling the game's function; the note ring between the game's thread and the loader's relied on the compiler keeping an order; the start gate's time could be moved by a later call | Low | Fixed (three older items) |
| Page protection of an import slot was changed for an instant without execute rights; a failed restore was not checked | Low | Fixed in loader 10: a slot is written without taking execute off its page, and a restore that fails is reported in the log |
| The single-thread guard of the HUD hooks was a check and a set, not one atomic step | Low | Fixed in loader 10: the first thread claims the hooks in one atomic step |
| The game's headers and import table were read without asking first whether that memory can be read | Low | Fixed in loader 10: they are checked, and bounded to the image, before they are read. A game that fails the check is left alone, with the reason in the log |
| The counts of the workaround for Intel's driver were not atomic, and a lookup the workaround did not wrap was not counted | Low | Fixed in loader 10: atomic counters, and a `declined=` count in the log line, which `verify` reads |
| The crash guard's read loop existed in three copies (the loader, the tests, the fuzzer) | Info | Fixed in loader 10: one read loop, shared with the tests and the fuzzer |
| A HUD left part-way was logged with the words of a HUD not touched; a lost result line was read as "no HUD" | Low | Fixed in loader 10: each case has its own line |
| The save fix's scan for callers read the game's code without asking whether it can be read | Low | Fixed in loader 10: checked first |
| The fingerprint check pins the graphics fix's file, but Windows loads it by path, so the folder could be swapped in between | Info | A [design limit](known-issues.md#design-limits) (6): it needs write access to the game folder, which already allows replacing the loader itself |
| The log is created through a name that follows links; the proxy forwards the video library's functions by module name | Info | The same design limit (6), with the same precondition |
| The crash guard reads the last start's whole log, so a log made huge slows that start (found in the review of loader 11, 2026-12-16) | Info | The same design limit (6): capping the read would hide lines the guard needs |
| Code is patched in place, which is only safe while the game is held at the start gate; when the gate is missed the crash guards (and the save fix) still go in. No order of writing a jump's bytes is safe against a thread running that instruction (found in the review of loader 11, 2026-12-16) | Low | A design limit (1): widescreen is refused on a missed gate; the crash guards and the save fix check the code first |
| The graphics fix is fingerprinted and loaded before the start gate is answered | Low | A design limit (2) |
| The experimental save fix frees a buffer on the strength of address checks and third-party notes; observe mode cannot prove that a buffer is still in use | Low (it is opt-in and marked experimental) | A design limit (3): the reason it is experimental and off by default |
| A crash that the game's C runtime turns into an orderly exit more than ten seconds after the start is read as a clean close | Low | A design limit (4): `verify` reads Windows' crash record for that case |
| The game's own section headers are trusted for the bounds of its code | Low | A design limit (5): the executable must pass its identity check first, and since loader 10 the headers are checked for readability and bounds; a hostile executable is out of scope |
| `hud held` proves that the process lived five seconds, not that the game was responsive; the HUD's crash rule ends five seconds after the HUD first appeared | Low | Design limits (7) and (8) |

### In the tool

| Finding | Severity | Outcome in 1.0.0 |
|---|---|---|
| `run` printed the module name from Windows' crash record as terminal markup: a name with a square bracket made Relight itself fail, and markup in it was obeyed | Medium | Fixed: printed as text |
| Text from Windows' Application event log (module, offset, exception code) reached the terminal and the report with control characters intact | Low | Fixed: reduced to printable characters, 64 at most, where the event is read |
| `report` took Windows Error Reporting folders by name only, followed links, and mixed the user's store with the machine-wide one, which other accounts can write to | Low | Fixed: links are not followed; a report must be version 1 and name the game's exe; the user's own store comes first |
| A crash report in UTF-16 without a byte-order mark was read as UTF-8, so the user and PC names in it were not replaced | Low | Fixed: recognised; a text that still holds zero characters is left out |
| The pattern that removes other accounts' folder names from a report had no time limit, and slowed down by the square of a run of separators | Low | Fixed: linear, with the same time limit as the other patterns; past it the text is left out |
| `doctor` called a PC good on which every changing command refuses (the game in two Steam libraries); advice for an unreadable install record named commands that refuse too | Low (misleading) | Fixed |
| `restore` without an install record said it had put the settings file back, and had not | Low (misleading) | Fixed: refused, with the reason |
| `uninstall` wrote the settings file before putting the game's video library back, against its own plan and safety rule 4 | Low | Fixed: the library first, and the step is shown in the plan |

Closed in the tool in the last pass before 1.0.0:

- `uninstall`'s plan and its engine place the settings step by one shared rule, so the plan shows the order that
  is carried out.
- `doctor`'s Screen row, when the install record cannot be read, advises a command that works there.
- The tool reads the first line of the loader's log exactly as the loader's crash guard reads it.
- The game's video library is recognised by its export table. A foreign DLL under that name is called what it is,
  and `install` refuses it.
- When an install is changed several times and stops half-way, the record remembers the one earlier value that is
  on the PC.
- The tool reads and shows loader 10's new lines, among them the `declined` count.

### In the tests and scripts

- The Windows-only scenario script (`eng/loader-run.ps1`) had two mistakes that would have stopped its first run.
  Both are fixed, and a new gate step checks the shape of every scenario on any machine.
- Test logs are now built in the loader's real order and wording, and one test holds every line the tool looks for
  against the loader's source.
- The end-to-end suite grew from 15 to 101 tests of the real program, and found the last three rows of the table
  "in the tool" above. In the last pass it grew to 119: `--version` and the help's first lines are asserted on the
  real program, and a real process is killed at eighteen moments of install, uninstall and restore, then finished
  by a second run.
- Three fuzz targets were added (the HUD hooks, the workaround for Intel's driver, the save fix's handler), seven
  in all.
- `summary.json`, which the full gate writes, names the coverage floor the run was held to.

### What these reviews did not cover

- Nothing ran on Windows on the development machine. The loader's Windows scenarios (41) ran in the stand-in game
  in CI on GitHub's Windows machine, first on 2026-12-15, after these reviews. The loader itself has run in the
  real game on one PC only, a laptop with Intel Arc graphics and Windows 11: versions up to 10 with the
  candidates of 1.0.0 (the last, 1.0.0-rc.11, on 2026-12-15), version 11 with 1.1.0-rc.1 (2026-12-16), version 12, the loader of 1.1.0, which passed the
  owner's PC check on 2026-12-17 with the test build 1.1.0-rc.2 ([testing](testing.md#the-pc-check-of-loader-12)),
  and version 13, the loader of 1.2.0, in the PC check of 2026-12-18 with the test build 1.2.0-rc.1
  ([testing](testing.md#the-pc-check-of-loader-13)).
- The loader's refusal paths that play cannot trigger, some of them new in version 10. Two of them (a log that
  cannot be created, a missed start gate with widescreen on) were checked by those scenarios in the stand-in game.
  The rest (a previous log that cannot be read, a log that is created but cannot be written, a graphics-fix file
  over 64 MiB, a protection that cannot be put back, a missed start gate without widescreen) were checked on the
  build machine only. None was checked in the real game. Most of the rest have since gained stand-in scenarios in
  CI; [not yet verified](testing.md#not-yet-verified) has the current list.
- Graphics drivers other than the one PC's, and the save fix in the real game.
- The third-party graphics fix's own code: it is loaded by fingerprint, not reviewed
  ([out of scope](#out-of-scope)).

## Supply chain and releases

- **Pinned everything.** Every GitHub Action is pinned to a commit SHA, with `persist-credentials: false`. Every
  tool the gates and workflows download (LLVM, gitleaks, actionlint, zizmor) is a pinned version, refused unless
  its SHA-256 matches (`eng/pinned-tools.ps1`); the kept download is hashed again before every use, and a
  copy on PATH counts only in CI. NuGet packages are pinned by lock files and the .NET SDK by `global.json`,
  a package must carry nuget.org's repository signature (`nuget.config`; NuGet checks it on Windows and Linux, so
  in CI and the release build), and a new package must be a few days old before it is taken
  (`eng/supply-chain.ps1`; in CI a nuget.org that cannot be asked fails the check).
  [dependencies.md](dependencies.md) lists every package, tool, action and vendored file, with who publishes it
  and why it is here, and the audit of 2026-12-16 that checked each one.
- **Locked release restore.** `eng/pack.ps1` restores the exe's packages in locked mode, so every NuGet package
  compiled into the exe is held to its lock-file content hash. Pack fails if a lock file would change.

  Not covered: the .NET runtime pack (`Microsoft.NETCore.App.Runtime.win-x64`) and the apphost pack are
  `PackageDownload`s, which NuGet does not record in `packages.lock.json`. They come from nuget.org at the version
  of the SDK that `global.json` pins exactly (`rollForward: disable`), and NuGet checks their repository
  signature. That is a decision for now, not an oversight
  ([decided without an ADR](adr/README.md#decided-without-an-adr)): the two packs are held by Microsoft's
  signature and the exact SDK pin, not by a hash committed here. A pack step that compares each pack's
  `.nupkg.sha512` with a committed value would close the gap, and is the next step if that trust is ever in
  doubt.
- **Checks on every change.** On every pull request that is ready for review, gitleaks reads the whole history for
  secrets (a change to docs only runs the docs and workflow checks), actionlint and zizmor check the workflows,
  and a dependency audit fails on any known-vulnerable package. Since the repository became public (2026-12-17),
  CodeQL also scans the C# and the C, dependency review runs on pull requests, and the OpenSSF Scorecard rates the
  repository's habits.
- **Dependabot** proposes updates monthly, and waits seven days after an upstream release, so a hijacked release
  has time to be noticed and pulled. Version updates were paused while the repository was private, until
  2026-12-17; security updates arrived all along.
- **Least-privilege workflows.** No permissions at the top of any workflow; each job gets only what it needs. No
  `pull_request_target`, no `workflow_run`, no secrets. Pull requests from forks need approval to run.
- **The loader lock.** `native/LOADER.lock` holds the SHA-256 of the reviewed loader and the compiler version.
  `eng/pack.ps1` builds the loader afresh, packs nothing if it differs, and checks that the exe carries it byte for
  byte.
- **Releases.** GitHub's machines build them from a tagged commit on `main`, in a job with a read-only token. A
  second job, which runs no repository code, waits for the maintainer's approval. It checks the release files (the
  tool zip, the bill of materials, `SHA256SUMS.txt`) against their checksums, makes build-provenance attestations
  for every file, attests the bill of materials to the zip, and then creates a **draft**. Nothing is public until
  the maintainer has reviewed the draft and pressed Publish.

  Published releases cannot be changed (immutable releases are on), and a ruleset keeps version tags from being
  moved or deleted: a mistake is fixed by the next version. While the repository was private (until 2026-12-17), a
  job without the approval step and the attestations made the draft; 1.0.0 was made that way. The steps are in
  [releasing.md](releasing.md).
- **The pre-push guard.** `eng/hooks/pre-push`, turned on per clone with `pwsh eng/install-hooks.ps1`, refuses:
  - a push to `main` (changes go through pull requests);
  - any tag pushed from an automated coding tool's shell (release tags are pushed by hand);
  - a secret that gitleaks finds in what is pushed;
  - a path on the internal list;
  - an address that is not a GitHub noreply one;
  - a tag other than `vX.Y.Z` or `vX.Y.Z-rc.N`.

  Its tests are `eng/pre-push-test.ps1`, part of `check`. The hook is local, so a contributor can skip it.
  GitHub's rulesets are the server-side guard for `main` and the version tags; they have been in place since the
  repository became public on 2026-12-17, and there was none while it was private.
- **Signed commits.** Commits on `main` are squash merges, which GitHub signs with its own key. Since 2026-12-21 the
  maintainer's commits on work branches are signed with an SSH key as well. No ruleset requires a signature yet; a
  `main` ruleset can require signed commits once that is decided (2026-12-18: after the machine signs).
- **The leak gate.** `eng/leak-check.ps1`, part of every `verify`, fails when a tracked file would publish
  internal notes, a personal email address, the build machine's user or host name, or text metadata inside an
  image.

### Code scanning alerts

The first scans (2026-12-17) raised one CodeQL alert and seven Scorecard ones.

- **CodeQL, `cpp/overflowing-snprintf`**, in a host test (`native/tests/host_tests.c`). A test log was built with
  `len += snprintf(...)`, which would move past the buffer if a write were ever cut short. At those sizes it could
  not be. The test now appends through a helper that fails the test instead. Fixed.
- **Scorecard** rates habits, not code. Three alerts were dismissed on GitHub as "won't fix" on 2026-12-18, each
  with the reason below (code review, branch protection, binary artifacts). The others clear by themselves as the
  repository ages and new merges are counted, or wait for the badge:

| Check | Why it stays |
|---|---|
| Maintained | The repository is new; the check counts 90 days of activity |
| Code review | One maintainer: pull requests are merged after CI, without a second person's approval |
| Branch protection | `main` and the version tags are protected by rulesets (`eng/setup-repo.ps1`: pull requests only, CI green, no force push or deletion). Scorecard also asks for an approving review, which one maintainer cannot give |
| Binary artifacts | `third_party/k1dc/k1-modern-driver-compatibility.asi` is Synchro's graphics fix, shipped unmodified and pinned by its SHA-256 (`docs/credits-and-licences.md`) |
| SAST, CI tests | They count the recent merges. Those of December 2026 were merged on local checks while CI could not run. CodeQL and CI run on every pull request now |
| CII best practices | The OpenSSF badge has not been applied for |
