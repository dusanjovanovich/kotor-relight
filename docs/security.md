# Security

Relight changes how a game runs on someone's everyday PC. This page is for players who want to
know what they are running and for reviewers who want to check it. It says what Relight
protects, from what, where the guards are in the code, and how to check a download. How to
report a problem privately is in [SECURITY.md](../SECURITY.md). The full safety rules, each with
the tests that enforce it, are in [safety.md](safety.md).

**Status.** Version 1.0.0. The guards below are enforced by unit and end-to-end tests on a simulated PC
and by build checks. Relight has been tried on one real PC (an Intel Arc laptop, Windows 11); what was
seen there is in the [README](../README.md) and [testing.md](testing.md). Where a guard has not yet run
on Windows, this page does not claim it has.

The repository is first published private and made public later. While it is private there are no
build attestations (1.0.0 has checksums only; attestations come with the first release after it is
public), and CodeQL, the OpenSSF Scorecard and dependency review do not run. The repository settings
below (rulesets, immutable releases, the approval step) are set up by `eng/setup-repo.ps1`.

## Principles

- **Least privilege.** Relight never asks for administrator rights (its manifest says
  `asInvoker`) and refuses to change anything when it is started elevated through UAC ("Run as
  administrator"). It writes the user's own registry hive (HKCU) only, one compatibility value
  for the game's exe; the machine-wide hive (HKLM) is only read. With no elevation there is no
  confused deputy: anything Relight can be tricked into writing, the user could already write.
- **No network code at all.** No downloads, no update check, no telemetry, no crash upload. The
  build fails on any use of HTTP, sockets or DNS in shipped code. `relight run` asks Windows to
  open a `steam://` link; what Steam then does is Steam's.
- **Fingerprint before touching anything.** The game's exe must match a SHA-256 on a list built
  into the tool. Nothing can add to that list at run time. An unknown exe is never changed.
- **Plan, ask, apply under a lock, with a re-check.** A change is shown as a full plan first.
  Only `y` or `yes` typed at a real terminal counts; piped input is never a yes. After the yes,
  Relight takes a lock (a file opened with no sharing) and builds the plan again; if anything
  moved while the question was on screen, it stops.
- **Exact undo through the journal.** Every change is written to a journal before it is made,
  with what was there before. Undo puts back only what is still exactly what Relight wrote.
- **The game's exe is never edited on disk.** Patches are made in memory, inside the game's own
  process, and only after every byte to be replaced was checked against the expected original,
  all or none per group.
- **Atomic writes.** A file is staged, flushed, read back, then swapped in. A run cut off at any
  moment can be finished or undone.
- **A way out of every state.** From any state, `install`, `uninstall` or `restore` makes
  progress, and the game's video library is never left missing.
- **Redaction in reports.** `relight report` replaces the user name, home folder and PC name
  before anything goes into the zip. It sends nothing.
- **Pinned, checksummed third-party files.** The one file not built from source here, Synchro's
  graphics fix, is pinned by SHA-256 and checked by both the tool and the loader.

## Threat model

### What is protected

| Asset | Why it matters |
|---|---|
| The game install | A damaged game, or one that cannot start, is the first thing a player would notice |
| The saves | Hours of play; they are never touched in place, and a copy is made before the first install |
| The registry value | Relight's one per-user compatibility value for the game's exe must come back exactly as it was |
| The user's other files | Nothing outside the game folder and Relight's data folder may be written or deleted |
| The user's privacy in reports | A report is often posted in public; it must not name the person |

### What could attack it, or go wrong

| Threat | What Relight does |
|---|---|
| A tampered download | Checksums and a bill of materials for every release file; build-provenance attestations from the first release after the repository is public ([How to check a download](#how-to-check-a-download)) |
| A tampered or swapped graphics fix | Its SHA-256 is checked when the tool reads its own payload, and again by the loader each time the game starts, with the file held open so it cannot be swapped between the check and the load |
| Another mod's DLL in the game folder | A `binkw32.dll` that is not the game's own (another mod's proxy) is recognised and left alone; Relight does not install over it and does not remove it |
| A swapped game exe | Fingerprinted at the first look, and again right before `relight run` starts it |
| An edited journal | Not trusted: it must name the same game folder, only Relight's own files, SHA-256 fingerprints in the right format, plain ini keys, and registry changes for the game's exe only |
| An edited `relight.cfg` or loader log | Read with a size limit (4096 bytes for the settings, 1 MB from each end of the log) and printable text only |
| A junction or symbolic link planted in Relight's folders | Refused where Relight would write or delete through it; a link inside a folder Relight deletes is removed as a link, never followed |
| A data folder pointed at the wrong place | `RELIGHT_HOME` must name an empty folder, one Relight marked as its own, or one holding only an earlier Relight's data ([below](#environment-variables)) |
| A malicious change to the repository | Every change goes through a pull request with green checks; workflow lint; the loader's fingerprint is locked; releases are drafts a person reviews ([Supply chain](#supply-chain-and-releases)) |
| A compromised CI tool or action | Every action pinned by commit SHA, every downloaded tool checked by SHA-256, the job that can publish runs no repository code and only makes a draft |

### Trust boundaries

- **The game folder.** Writable by the user and by other mods. Everything read from it is
  untrusted: the exe is fingerprinted, the video library is parsed with every offset
  range-checked, settings and logs are read with limits.
- **The data folder**, `%LOCALAPPDATA%\Relight` or the folder named by `RELIGHT_HOME`. Writable
  by the user. The journal and backups there are checked before they are believed; a backup goes
  back only with its recorded fingerprint.
- **Environment variables.** Read as given; the two of Relight's own are checked
  ([below](#environment-variables)).
- **The journal and the logs.** Written by Relight, but files on disk can be edited by anyone
  who can log in as the user; they are treated as input, not as truth.
- **The third-party `.asi`.** Synchro's graphics fix is not built from source here. It ships
  exactly as released upstream and is trusted only because its SHA-256 matches the pin
  (`third_party/k1dc/MANIFEST.json`, compiled into the loader). Since 1.0.0-rc.8 the loader reads the
  loaded fix's headers and import table in memory to find one slot; every offset is checked against
  the image's size first (`rl_image_size`, `rl_find_import`).

### Out of scope

- The game itself, its bugs and its own handling of files.
- Steam, its client, its network use and its copy protection.
- The internals of Synchro's graphics fix: Relight pins and loads it, and reports what it logs,
  but does not review or control what it does inside the game. One exception since 1.0.0-rc.8: the
  loader sees the names the fix looks up through `GetProcAddress` and changes the answer for two of
  them ([safety.md, rule 7a](safety.md#7a-one-import-slot-of-the-graphics-fix-changed-in-memory)).
- A compromised Windows account. Anyone who can run code as the user can already change the
  game, the saves and Relight's files; Relight does not try to defend against that.

## What Relight never does

- Asks for administrator rights, or changes anything when started elevated.
- Writes the machine-wide registry, system folders or any other program's folder.
- Edits the game's exe on disk.
- Changes a game whose exe it cannot identify.
- Uses the network: no downloads, updates, telemetry or uploads.
- Changes anything without a plan shown and a yes typed at a terminal (or `--yes`).
- Deletes a copy of your saves unless asked with `--purge --delete-saves-backup`.
- Follows a link when it deletes.
- Loads any DLL into the game but the one whose fingerprint is compiled into the loader.
- Pauses the game's threads, or writes to or injects into another process. One thing it does do:
  `relight run` keeps a read-only handle to the game's process while it waits, to see when the game
  ends and with which exit code. It reads nothing else from the process and changes nothing in it.
- Asks you to add an antivirus exclusion, or to switch off SmartScreen, Smart App Control or any
  other protection.
- Sends a report anywhere. You decide whether to attach it.

## What stays on your PC, and what the loader changes

Nothing leaves your PC by Relight's doing. The tool writes one log a day under
`%LOCALAPPDATA%\Relight\logs` (and, after a fault of its own, a crash file there with your names
taken out); both are deleted after 30 days. The log holds the commands you ran and what they found,
including your game folder path. The loader writes `relight\relight.log` in the game folder each
time the game starts. `relight report` collects these into one zip on your own disk, with names
replaced, lists what it put in, and asks you to look before attaching it anywhere. A game folder
outside your home folder keeps its path as it is. `relight uninstall --purge` removes the logs
and Relight's record for the game.

What the loader changes in the running game, all in memory and only in the game's own process,
each group only if every byte it replaces is the one expected:

- four crash guards: small jumps at four fixed places in the game's code;
- with widescreen on: two numbers of one comparison, and, for the first moments of the start, a
  few of the game's own import slots (the start gate, [ADR 0013](adr/0013-start-gate.md));
- with widescreen and the HUD pinning on (since 1.0.0-rc.9): hooks in two of the game's functions,
  through which the HUD's controls are moved to the screen's edges, and the few that reach across the
  layout are stretched
  ([ADR 0018](adr/0018-pin-the-hud-retire-interface-scaling.md)). The interface scaler of
  [ADR 0014](adr/0014-interface-first-wave.md) (hooks, layout numbers, a line-breaker guard) is retired
  and no longer applied;
- with the graphics fix on: one import slot of the fix itself (Windows' `GetProcAddress`) points at
  Relight's code, so that the fix's fragment programs reach the graphics driver with a zero byte at
  the end; the fix's file is not changed (the workaround for Intel's driver, new in 1.0.0-rc.8, seen
  working on the real PC (2026-12-14), [ADR 0017](adr/0017-wrapping-one-call-of-the-graphics-fix.md));
- with the experimental save fix on: a call to Relight's code at one place in the game's save
  routine. It is off by default and can damage saves if it is wrong for this game
  ([ADR 0016](adr/0016-fixes-from-kmrp-research.md), [safety.md](safety.md)).

## Environment variables

Relight honours two variables of its own:

- **`RELIGHT_HOME`** moves the data folder. Purge and tidy delete Relight's files there, so it
  must be a folder of Relight's own: a drive's root and the user's home folder are refused, and
  so is any folder that already holds something and lacks Relight's mark. A missing or empty
  folder is used, and so is one holding nothing but an earlier Relight's data (`games\<id>`,
  `logs`, `lock`). The first command that changes something marks it with
  `relight-data-folder.txt`; read-only commands create neither the folder nor the mark. Purge
  removes the mark with the folder.
- **`RELIGHT_STEAM_ROOT`** names a Steam folder to look in for the game before the one the
  registry names. It is there for testing. It changes only where the game is looked for: a game
  found through it passes every check a game found through Steam passes, and nothing is written
  because of it.

System variables read: `LOCALAPPDATA` and `ProgramFiles(x86)` (where to look), `USERPROFILE` or
`HOME` (the Desktop for a report, and what to redact), `USERNAME` or `USER` and `COMPUTERNAME`
(what to redact), `NO_COLOR` and `TERM` (whether to use colour).

## How to check a download

Each release has `SHA256SUMS.txt` beside the zips. On Windows:

```
Get-FileHash .\relight-<version>-win-x64.zip -Algorithm SHA256
```

The hash must equal the line for that file. This catches a broken or swapped download, but the
checksum file comes from the same place as the zip: someone who could replace one could replace
both. It is the weaker check.

The stronger check is GitHub's build-provenance attestation, a signed statement of which
repository, workflow and commit built the file. Version 1.0.0 has none (see Status, above); it comes
with the first release after the repository is public. From then on, with the GitHub command-line
tool (`gh`):

```
gh attestation verify relight-<version>-win-x64.zip --repo dusanjovanovich/kotor-relight
gh attestation verify relight-<version>-win-x64.zip --repo dusanjovanovich/kotor-relight --predicate-type https://spdx.dev/Document/v2.3
```

The first must succeed and name `.github/workflows/release.yml` in this repository. The second
shows the software bill of materials (`relight-<version>.spdx.json`, also a release file): the
NuGet packages compiled into the exe.

**The bundled graphics fix.** `third_party/k1dc/MANIFEST.json` names Synchro's upstream release
(`origin`), the SHA-256 of that release zip (`originSha256`) and of the `.asi` inside it
(`sha256`). To check that Relight ships it unmodified: download the zip from `origin` yourself,
compare its SHA-256 with `originSha256`, unzip it, and compare the `.asi` with `sha256`. After an
install, the file in the game folder is `relight\k1-modern-driver-compatibility.asi` and must
have the same `sha256`.

## SmartScreen, Smart App Control and antivirus programs

Relight is new and, in version 1, not code-signed ([ADR 0015](adr/0015-signing.md)). Expect:

- **SmartScreen** ("Windows protected your PC", "Unknown publisher") on the first run. Check the
  download as above, then "More info" and "Run anyway".
- **Smart App Control**, where it is switched on, may block the exe, or the loader inside the
  game, with no way past it. Relight offers none. `relight uninstall` puts the game back.
- **Antivirus programs** may question the loader. It replaces `binkw32.dll` with a small DLL
  that passes the video calls on and loads one more DLL into the game: the same shape some
  malware has. The loader is plain C in `native/loader`, not packed, imports a short list of
  ordinary `kernel32.dll` functions and nothing else, and loads only the file whose fingerprint is
  compiled into it.

**VirusTotal.** Before a release is published, the owner uploads each release zip and the
`relight.exe` inside the tool zip to https://www.virustotal.com and links the results in the
release notes. You can look a file up there by its SHA-256 without uploading anything. A few
detections with generic names ("Generic", "Heuristic", "ML", "Suspicious", "Unsafe") from less
known engines are common for a new, unsigned tool that writes a DLL into another program's
folder: they are guesses from the file's shape, not a found piece of malware. A detection by
Microsoft Defender, or a named malware family from several major engines, is taken seriously: the
release is not published, or is withdrawn, until it is understood.

**If your antivirus flags a Relight file:**

1. Check the download (the hash and, where the release has one, the attestation, above). If a check
   fails, do not run it, and report
   it privately ([SECURITY.md](../SECURITY.md)).
2. If the checks pass, it is most likely a false positive. Report it to the vendor: each has a
   false-positive form (Microsoft: https://www.microsoft.com/wdsi/filesubmission ). Name the file,
   the release version and the detection name.
3. Tell the project too: an issue with the antivirus program, its version, the detection name,
   the file and the release. Reports like these decide when signing comes.

Never add an exclusion, and never switch protection off, for Relight or for anything else.
If a file was removed, `relight verify` shows what is wrong, and `relight uninstall` or Steam's
"Verify integrity of game files" puts the game back.

## The self-contained .NET runtime

`relight.exe` carries its own .NET runtime (.NET 10), so nothing has to be installed and no
other program's runtime is used. The other side: Windows Update does not patch the runtime
inside it. A security fix in .NET reaches users only through a new Relight release.

The release policy: the SDK is pinned (`global.json`) and Dependabot proposes .NET updates
weekly. When a .NET security update concerns something Relight uses (reading files, JSON, text,
the console), a patch release is made with the fixed runtime, on a best-effort basis by a solo
maintainer. Relight has no network code and runs only for the length of one command, which keeps
most .NET advisories out of its reach. The loader inside the game is plain C and does not use
.NET at all. Only the latest release is supported ([SECURITY.md](../SECURITY.md)).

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
| Graphics fix pinned | `Payload` (`src/Relight.Infrastructure`), `native/loader/k1dc_pin.h`, `load_graphics_fix` in `native/loader/loader.c` | `FileFormatTests.The_pin_compiled_into_the_loader_is_the_manifest_fingerprint_of_the_bundled_file` |
| Workaround for Intel's driver: one slot of the fix, written once and read back; every other name unchanged | `native/loader/glwrap.c`, `wrap_graphics_fix` in `native/loader/k1dc.c` | the simulated end-to-end in `native/tests/host_tests.c`; scenarios in `eng/loader-run.ps1` |
| Patches all or none, after original-byte checks | `group_is_stock` and `apply_group` in `native/loader/apply.c` | `native/tests/host_tests.c` |
| Start gate (widescreen only if the loader got in first) | `native/loader/gate.c` | scenarios in `eng/loader-run.ps1` |
| Crash guard (a start that died switches Relight off) | `rl_guard` in `native/loader/guard.c` | `test_guard*` in `native/tests/host_tests.c`, `native/fuzz/fuzz_guard.c` |
| The loader imports only what was written | `eng/native.ps1` (inspection of the built DLL) | the same step, in every `verify` |

## Reviews before 1.0.0, and what they found

Before 1.0.0 the whole repository was reviewed once more, with extra depth on what had changed since
1.0.0-rc.6. **These were reviews directed by the maintainer and carried out with AI coding tools; they
are not an independent, third-party audit.** No finding was rated high or critical. Everything found
is listed here with what became of it; the items that stay open are in
[known issues](known-issues.md#known-limits-of-100).

| Review | Scope and method |
|---|---|
| C review of the loader, by hand | Every function of `native/loader` read whole against the Trail of Bits `c-review` bug-class catalogue; each byte table and generated stub disassembled and compared with its comment; suspected bugs confirmed with libFuzzer and AddressSanitizer on the build machine |
| C review of the loader, formal | The Trail of Bits `c-review` workflow (version 2.0.4): the code cut into units by a parser, four reviewers, a sweep over the bug classes nobody had reported and an audit of shared state. Its coverage check accepted 340 of 352 ledger entries, so the tool marks its own coverage as unverified |
| Security review of the changes | Everything changed since 1.0.0-rc.6, read for what a hostile or damaged file, log, Windows event or crash report could make the tool or the loader do |
| Tests and build files | Every test read for assertions that prove nothing and for behaviour without a test; the project and packaging files for build mistakes |
| Whole-repository review | Bugs, dead code and contradictions between code and documentation |
| Against the real game | The bytes Relight expects at each of its 33 places in the game compared with the unwrapped game in memory (all 33 equal); the import reader run on the real game image and the real graphics fix; the 85 exports of the game's video library against the list the proxy is built from |
| Fuzzing | The settings reader, the game-settings reader, the import reader and the crash guard's log reader (the last against an independent second implementation), forty seconds each in the gate |

### In the loader

| Finding | Severity | Outcome in 1.0.0 |
|---|---|---|
| The HUD pinning wrote the panel's size after calling the game's own function for each control, without checking again that the panel's memory could still be written | Low | Fixed: it looks again; a test reproduces the case |
| The HUD pinning called, for each control, a function address it had saved before the game's code ran | Low | Fixed: the address is read and checked again before each call |
| A layout name shorter than sixteen characters at the very end of readable memory was not read (the HUD then stayed unpinned) | Low | Fixed |
| When the game's function misbehaved part-way, controls already moved were left outside their panel | Low | Fixed: the panel still gets the screen's size; the pinning stops for that run |
| The crash guard could not notice a game that died right after its HUD was first changed, because that usually happens after the first half minute | Low (safety) | Fixed: the loader notes the change and, five seconds later, that the game is still running; without the second note the next start leaves the HUD unpinned ([safety](safety.md)) |
| A log that could not be written (a full disk) left the next start's crash guard blind while changes still went in | Low | Fixed: when the log's first line cannot be written, nothing is applied |
| A previous log that existed but could not be opened or read was taken for "no log", which forgets earlier failed starts | Low | Fixed: that start applies nothing and says why |
| The graphics fix's file was fingerprinted without a size limit (the byte count would wrap past 4 GiB, and reading would hold the game's start) | Low | Fixed: a file over 64 MiB is refused |
| Handler slots handed to the patch builder were left uninitialised for groups that do not use them | Info | Fixed: zeroed |
| The hexadecimal writer trusted its caller's digit count | Info | Fixed: bounded |
| The call helpers did not clear the processor's direction flag after calling the game's function; the note ring between the game's thread and the loader's relied on the compiler keeping an order; the start gate's time could be moved by a later call | Low | Fixed (three older deferred items) |
| The fingerprint check holds the graphics fix's file open, but Windows loads it by path, so the folder could be swapped in between | Info | Not fixable from inside the loader; needs write access to the game folder, which already allows replacing the loader itself. Documented |
| The log is created through a name that follows links; the proxy forwards the video library's functions by module name | Info | The same precondition (write access to the game folder). Documented |
| Code is patched in place, which is only safe while the game is held at the start gate; when the gate is missed some patches still go in | Low | Open, as designed: widescreen is refused on a missed gate; the crash guards and the save fix check the code first. A known limit |
| Page protection of an import slot is changed for an instant without execute rights; a failed restore is not checked | Low | Open: a known limit |
| The single-thread guard of the interface hooks is a check and a set, not one atomic step | Low | Open: the game calls these hooks from one thread |
| The experimental save fix frees a buffer on the strength of address checks and third-party notes | Low (it is opt-in and marked experimental) | Open: the reason it is experimental and off by default |
| The game's own section headers are trusted for the bounds of its code | Low | Open: the executable is checked by size and timestamp first; a hostile executable is out of scope |

### In the tool

| Finding | Severity | Outcome in 1.0.0 |
|---|---|---|
| `run` printed the module name from Windows' crash record as terminal markup: a name with a square bracket made Relight itself fail, and markup in it was obeyed | Medium | Fixed: printed as text |
| Text from Windows' Application event log (module, offset, exception code) reached the terminal and the report with control characters intact | Low | Fixed: reduced to printable characters, 64 at most, where the event is read |
| `report` took Windows Error Reporting folders by name only, followed links, and mixed the user's store with the machine-wide one, which other accounts can write to | Low | Fixed: links are not followed; a report must be version 1 and name the game's exe; the user's own store comes first |
| A crash report in UTF-16 without a byte-order mark was read as UTF-8, so the user and PC names in it were not replaced | Low | Fixed: recognised; a text that still holds zero characters is left out |
| The pattern that removes other accounts' folder names from a report had no time limit and slowed down by the square of a run of separators | Low | Fixed: linear, with the same time limit as the other patterns; past it the text is left out |
| `doctor` called a PC good on which every changing command refuses (the game in two Steam libraries); advice for an unreadable install record named commands that refuse too | Low (misleading) | Fixed |
| `restore` without an install record said it had put the settings file back, and had not | Low (misleading) | Fixed: refused, with the reason |
| `uninstall` wrote the settings file before putting the game's video library back, against its own plan and safety rule 4 | Low | Fixed: the library first, and the step is shown in the plan |

### In the tests and scripts

- The Windows-only scenario script (`eng/loader-run.ps1`) had two mistakes that would have stopped its first
  run; both are fixed, and a new gate step checks the shape of every scenario on any machine.
- Test logs are now built in the loader's real order and wording, and one test holds every line the tool
  looks for against the loader's source.
- The end-to-end suite grew from 15 to 101 tests of the real program; it found the last three "in the tool"
  rows above.

### What these reviews did not cover

- Nothing ran on Windows on the development machine. The loader's Windows scenarios (41) have not run
  anywhere yet; the loader itself has run in the real game on one PC ([testing](testing.md)).
- Graphics drivers other than the one PC's, and the save fix in the real game.
- The third-party graphics fix's own code: it is loaded by fingerprint, not reviewed
  ([out of scope](#out-of-scope)).

## Supply chain and releases

- **Pinned everything.** Every GitHub Action is pinned to a commit SHA, with
  `persist-credentials: false`. Every tool the gates and workflows download (LLVM, gitleaks,
  actionlint, zizmor) is a pinned version refused unless its SHA-256 matches (`eng/tools.ps1`).
  NuGet packages are pinned by lock files, the .NET SDK by `global.json`, and a new package must
  be a few days old before it is taken (`eng/supply-chain.ps1`).
- **Locked release restore.** `eng/pack.ps1` restores the exe's packages in locked mode, so every
  NuGet package compiled into the exe is held to its lock-file content hash; pack fails if a lock
  file would change. Not covered: the .NET runtime pack (`Microsoft.NETCore.App.Runtime.win-x64`)
  and the apphost pack are `PackageDownload`s, which NuGet does not record in `packages.lock.json`.
  They come from nuget.org at the version of the SDK that `global.json` pins exactly
  (`rollForward: disable`), and NuGet checks their repository signature. That is the decision for
  now, not an oversight ([decided without an ADR](adr/README.md#decided-without-an-adr)): the two packs
  are held by Microsoft's signature and the exact SDK pin, not by a hash committed here. A pack step
  that compares each pack's `.nupkg.sha512` with a committed value would close it, and is the next
  step if that trust is ever in doubt.
- **Checks on every change.** gitleaks reads the whole history for secrets; actionlint and
  zizmor check the workflows; a dependency audit fails on any known-vulnerable package. Once the
  repository is public: CodeQL scans the C# and the C, dependency review runs on pull requests, and
  the OpenSSF Scorecard rates the repository's habits.
- **Dependabot** proposes updates weekly and waits seven days after an upstream release, so a
  hijacked release has time to be noticed and pulled.
- **Least-privilege workflows.** No permissions at the top of any workflow, each job gets only
  what it needs; no `pull_request_target`, no `workflow_run`, no secrets; fork pull requests need
  approval to run.
- **The loader lock.** `native/LOADER.lock` holds the SHA-256 of the reviewed loader and the
  compiler version. `eng/pack.ps1` builds the loader afresh and packs nothing if it differs, and
  checks the exe carries it byte for byte.
- **Releases.** Built by GitHub's machines from a tagged commit on `main`, in a job with a
  read-only token. A second job, which runs no repository code, waits for the owner's approval,
  checks the release files (two zips, the bill of materials, `SHA256SUMS.txt`) against their
  checksums, makes build-provenance attestations for every file and attests the bill of materials to
  the zips (once the repository is public), then creates a **draft**. Nothing is public
  until the owner has reviewed the draft and pressed Publish. Version tags cannot be moved or
  deleted, and published releases cannot be changed: a mistake is fixed by the next version.
  The steps are in [releasing.md](releasing.md).
- **The pre-push guard.** `eng/hooks/pre-push`, turned on per clone with
  `pwsh eng/install-hooks.ps1`, refuses a push that would send a path on the internal list, an
  address that is not a GitHub noreply one, or a tag other than `vX.Y.Z` or `vX.Y.Z-rc.N`
  (tests: `eng/pre-push-test.ps1`, in `check`). It is local, so a contributor can skip it; GitHub's
  rulesets remain the server-side guard for `main` and the version tags.
- **The leak gate.** `eng/leak-check.ps1`, part of every `verify`, fails when a tracked file
  would publish internal notes, a personal email address, the build machine's user or host name,
  or text metadata inside an image.
