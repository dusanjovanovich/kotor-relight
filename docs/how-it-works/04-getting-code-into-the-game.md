# 4. Getting code into the game

An in-memory mod needs its own code to run inside the game's process, and the game was not built to load
plugins. This chapter explains the standard trick for getting in anyway, the alternatives, and why this trick
makes antivirus tools nervous.

Relight's loader (`native/loader/`) is built and inspected, its portable parts are unit-tested, and it has run
inside the real game on the one test PC since 1.0.0-rc.5 ([what ran where](../testing.md#what-was-tested-where)).
It has never run under Wine: Homebrew's Wine packages are disabled because they fail Apple's Gatekeeper check,
so Wine could not be installed on the development Mac.

## The import table

An exe does not contain everything it needs. To open a file, draw on the screen or play a video it calls
functions that live in DLLs. The exe carries a list of these needs, the **import table**: for each DLL, its file
name and the names of the functions wanted from it.

When Windows starts the exe, before any of the game's own code runs, the Windows loader walks this list:

1. For each DLL name, find the file and load it into the process.
2. For each function wanted, look up where it now is in memory and write that position into a slot in the
   exe's import table.

From then on, when the game calls such a function, it reads the slot and jumps to wherever it points.

```
  swkotor.exe in memory                                       DLLs loaded into the same process
  ┌────────────────────────────────────────────┐
  │ .text   ... call [slot of glEnable] ...    │
  │                      │                     │
  │ .rdata  import table ▼                     │              ┌──────────────────────────┐
  │  ┌──────────────────────────────────────┐  │              │ binkw32.dll              │
  │  │ "binkw32.dll"                        │  │         ┌───►│   BinkCopyToBuffer       │
  │  │    BinkCopyToBuffer    ► slot ───────┼──┼─────────┘ ┌─►│   BinkBufferSetScale     │
  │  │    BinkBufferSetScale  ► slot ───────┼──┼───────────┘  │   ...                    │
  │  │ "opengl32.dll"                       │  │              └──────────────────────────┘
  │  │    glEnable            ► slot ───────┼──┼───────────┐  ┌──────────────────────────┐
  │  │ ... more DLLs ...                    │  │           └─►│ opengl32.dll   glEnable  │
  │  └──────────────────────────────────────┘  │              └──────────────────────────┘
  └────────────────────────────────────────────┘     the Windows loader filled each slot at start
```

Upstream documents real slots in KOTOR's table, for example `glEnable` at `0x0073D390`, `BinkCopyToBuffer` at
`0x0073D46C` and `BinkBufferSetScale` at `0x0073D484`. The real Steam exe imports from 11 DLLs, every function
by name, 20 of them from `binkw32.dll` (chapter 2).

Two properties matter later:

- The game asks for DLLs **by file name only**: "binkw32.dll", not a full path.
- The table lives in `.rdata`, which on the Steam exe is **not encrypted** (chapter 3). It is readable and
  usable from the first moment.

## Where Windows looks for a DLL

When a program asks for a DLL by bare name, Windows searches a list of folders in order, and the exe's folder
comes before the Windows system folders. `binkw32.dll` is not part of Windows: it is the Bink video library,
shipped in the game's own folder, and that is where it is found.

So whatever file is named `binkw32.dll` in the game folder is loaded into the game at every start, before the
game runs a single instruction of its own. That is the way in.

## The proxy DLL technique

A **proxy DLL** takes the place and the name of a real DLL, passes every call on to the real one, and does
something extra on the side.

With `binkw32.dll`, as `relight install` does it:

1. The game's own `binkw32.dll` is copied to `relight_bink.dll` in the same folder. Nothing is deleted, and a
   second copy goes to Relight's data folder (chapter 9).
2. A new, small `binkw32.dll` is put in its place, last of all and in one step. This is the proxy: Relight's
   loader.
3. The proxy exports the same 85 function names as the game's own library, with the same numbers (ordinals).
   Each export is only a signpost saying "this function is really in `relight_bink.dll`". Windows supports such
   signposts natively as **forwarded exports**, so the game's video calls reach the original library
   unchanged. The list is the Steam build's own export table, recorded in
   `tests/contract/binkw32-exports.txt`; the installer refuses a library that exports a name the proxy does not
   forward.
4. The proxy has one export of its own, `RelightLoader`, which does nothing: it is a marker. The installer
   recognises its own loader by it, and treats any other `binkw32.dll` that forwards calls as another mod's.
5. When the proxy is loaded, it starts one thread of its own (below).

```
  before                                   after install

  swkotor.exe                              swkotor.exe            (file not changed)
     │ imports "binkw32.dll"                  │ imports "binkw32.dll"
     ▼                                        ▼
  binkw32.dll  (Bink video library)        binkw32.dll  ◄── the proxy: Relight's loader (small)
                                              │  every video call        │ on load, starts
                                              │  is forwarded            │ one thread
                                              ▼                          ▼
                                           relight_bink.dll           the loader thread
                                           (the original, a copy      (see "The loader chain")
                                            under another name)
```

One limit follows from forwarding and cannot be designed away: Windows resolves the signposts itself, before any
of our code runs. If `relight_bink.dll` goes missing while the proxy is in place, Windows refuses to start the
game. `relight doctor` detects this; `relight uninstall`, `relight install` or Steam's "Verify integrity of game
files" fixes it.

Why this DLL: it belongs to the game, not to Windows, so no system file is involved; the game imports it
directly, so it is loaded at the very start; and the exe does not change by one byte.

## Alternatives, and why they were not chosen

| Technique | How it works | Why not for Relight |
|-----------|--------------|---------------------|
| **ASI loader** as `dinput8.dll` | The same proxy idea with a Windows input library. Ultimate ASI Loader (by ThirteenAG, MIT) then loads every `.asi` file (a renamed DLL) in the folder. Synchro's standalone graphics fix is normally loaded this way; Relight ships that same `.asi` but loads it itself. | It would clash with any ASI loader the player already has; upstream's earlier runtime loaded this way had no wait for SteamStub; and it loads every `.asi` it finds, more than we want to vouch for. |
| **External injection** | A separate launcher starts the game and forces a DLL into it from outside. KPM's default mode on Windows. | It fails on Steam: Steam's exe started by anything but Steam hands the start to Steam and exits after about half a second, so the injected process ends and the game Steam starts has no mod in it (measured upstream on 2026-09-28). Reaching into another process is also what antivirus tools watch most closely. |
| **Editing the exe's import table on disk** | Add a line for our DLL to the exe's own list. | It changes the exe file: not possible on Steam (chapter 3), and against Relight's rule. |
| **KOTOR Patch Manager's runtime** | A `binkw32.dll` proxy that loads `KotorPatcher.dll`, which reads a `patch_config.toml` and applies each patch's hook table. KMRP uses it, and Relight first planned to build it from source. | Dropped on 2026-12-12 after reading its source; see "Why Relight wrote its own loader" below. |
| **Proxy `binkw32.dll`, our own** | As above. | Chosen. |

## The loader chain

The proxy stays small and does one job at a time. This is Relight's loader, `native/loader`: plain C with no C
runtime, whose only dependency is `kernel32.dll` (nineteen functions; the build checks the list). It was about
400 lines in 0.1.0 and about 3,900 in 1.0.0, with the start gate, the HUD pinning, the save fix and the
workaround for Intel's driver. The diagram shows the first version's four steps; the order of everything it does
today is in [internals.md](../internals.md#native).

```
  Steam starts swkotor.exe
        │  Windows loads the DLLs the exe asks for
        ▼
   binkw32.dll  ◄── Relight's loader: same name, 85 forwards to relight_bink.dll
        │  its entry function does ONE thing: start a thread, then return
        ▼
   the loader thread
        │ 1. is this the Steam game?  loaded at 0x00400000, five sections, one named
        │    ".bind", image size 0x4C3000                         no ──► log, stop
        │ 2. read relight\relight.cfg   (enabled= k1dc= memfix=)
        │    missing, or enabled is not 1                              ──► log, stop
        │ 3. k1dc=1: open relight\k1-modern-driver-compatibility.asi, compute its
        │    SHA-256, compare with the fingerprint compiled into the loader
        │    equal ──► load it          different or missing ──► log, do not load
        │ 4. memfix=1: wait until Steam has unwrapped the code, then apply the four
        │    crash guards, all or none (chapter 5)
        ▼
   relight\relight.log says what happened; the game runs on either way
```

| Piece | Job | Origin |
|-------|-----|--------|
| `binkw32.dll` | Forward video calls; run the four steps above | Relight's own source, `native/loader/` (GPL-3.0) |
| `relight_bink.dll` | The game's video library | The game's own file, renamed copy |
| `relight\relight.cfg` | A few on/off lines and numbers (`enabled`, `k1dc`, `memfix`; with widescreen `width`, `height` and `hud`; `savefix` when asked for). A switch is on only if its value is exactly `1`; a missing file means off | Written by `relight install` |
| `relight\k1-modern-driver-compatibility.asi` | The graphics fix (chapter 6) | Synchro's 2.0.1 standalone build, unmodified, pinned by SHA-256 |
| `relight\relight.log` | What the loader did on the last start | Written by the loader; read by `relight status` and `relight verify` |

Rules the loader keeps, and why:

- **The entry function does nothing that waits and loads no library.** It reads two small files (`relight.cfg` and the
  last start's log), sets the start gate (a few pointers, chapter 3) and starts one thread. Windows holds a lock while it loads DLLs
  (the "loader lock"); code that waits or loads further DLLs under it can stall the start.
- **Exactly one file can be loaded**, and only if its fingerprint equals the one compiled in
  (`native/loader/k1dc_pin.h`). The file is held open while it is fingerprinted and loaded, so it cannot be
  swapped in between.
- **Paths are built from the loader's own location.** Nothing is found by searching folders.
- **The working directory is never changed**: the graphics fix writes its own log and settings relative to it.
- **Every outcome goes to a log file.** If anything is not as expected, the game starts as if Relight were not
  there, and the log says why.
- **`enabled=0` in `relight.cfg` switches everything off** without uninstalling.

## Why Relight wrote its own loader

Relight first planned to build KOTOR Patch Manager's runtime from source. On 2026-12-12 we read that source
(`src/KProxy`, `src/KotorPatcher`, release 0.8.2) and decided against it:

| Found in upstream's runtime | Consequence | Relight's loader |
|---|---|---|
| If one hook site never shows its original bytes, it waits 30 seconds and then applies nothing at all | One clash with another mod silently disables every fix | Each part reports on its own; the graphics fix and the crash guards do not depend on each other |
| It applies hooks one by one, stops at the first that fails, and keeps the ones already written | A partly patched game | The crash guards are all-or-nothing, with put-back on failure (chapter 5) |
| It logs only to the Windows debugger channel | A player cannot see what happened | A log file the tool reads back |
| The save-leak patch needs `sqlite3.dll` and an address database; the runtime contains a machine-code generator and a TOML parser | Much more code inside the game than our job needs | A few thousand lines of plain C, one dependency |
| Its `DllMain` parses the config and loads DLLs directly | Work under the loader lock | Two small file reads, a few pointer writes and one `CreateThread` call |

Synchro's graphics fix needs none of that runtime. Its standalone build is an ordinary DLL that finds and hooks
its own 28 places, so loading it is enough.

## Why antivirus tools are wary, and what Relight does about it

Look at the technique with a defender's eyes: a DLL takes another DLL's name so that a program loads it without
knowing, then rewrites that program's code in memory. Malware does exactly this (DLL hijacking or side-loading),
and an antivirus tool sees the pattern, not the intent. An unsigned file from an unknown publisher, few
downloads, packed or scrambled code, and fetching code from the internet all raise the score further. KMRP's
installer (unsigned, built by hand, uploaded by one author) was once flagged by 2 of 68 engines on VirusTotal,
with generic machine-learning labels and no named malware family; our earlier research noted three engines in
the past.

Relight cannot make the technique look like something else. It can remove every other reason for suspicion and
make the files checkable. So the loader is tiny, not packed, built from the source in the repository, imports
nothing but `kernel32.dll`, never pauses or reaches into other threads, and can load exactly one pinned file.

| Measure | What it means | State |
|---------|---------------|-------|
| Source in the open | Every line of the tool and of our DLLs is in the repository under GPL-3.0. | From the start |
| Reproducible builds | The same source builds to the same bytes, so anyone can confirm a released file comes from the published source. | Partly. The loader is linked twice in every build and must come out the same; its SHA-256 and the compiler version are in `native/LOADER.lock`. The tool has deterministic settings on, but nobody has compared two builds byte for byte |
| No packing | No compression, self-extracting exe, obfuscation or trimming tricks. | From the start |
| Published hashes | Every release lists the SHA-256 of each file. The one third-party binary we bundle unmodified (Synchro's fix) is pinned by its SHA-256 in `third_party/k1dc/MANIFEST.json`; the tool checks it before installing and the loader again before loading. | Since 0.1.0 |
| No network code | The tool never downloads, updates or reports anything; there is no network code in it at all. | From the start |
| No administrator rights | It never asks for elevation and never writes to system folders (chapter 9). | From the start |
| Builds made by public automation, with a provenance record | Releases are built by GitHub's build servers from a tagged commit, with a signed statement of which commit produced which file. | 1.0.0 was built by GitHub's servers (2026-12-15) while the repository was private: checksums, no provenance record. 1.1.0 (2026-12-17) is the first with build-provenance and SBOM attestations |
| Code signing | Version 1 is unsigned; signing is one switch in the release build (`eng/sign.ps1`). Applying to a free signing programme for open-source projects, with a paid certificate as fallback, is the maintainer's decision and not made as of 2026-12-19. Not certain to succeed (ADR 0015). | Not yet |
| Honest instructions | Relight will never tell anyone to add an antivirus exclusion. If a scanner flags a release, the right response is to report the false positive to the vendor. | Always |

A false alarm remains possible, especially for the first releases. It is stated here so that nobody is surprised.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| The game imports `binkw32.dll` directly, so the loader loads it before the game's entry point | KMRP: `docs/kpm-edition.md` (section 1a), `src/kpm-runtime/README.md` | Seen in the real Steam file (2026-12-13): 20 Bink functions imported by name |
| Import slot addresses (`glEnable` `0x0073D390`, `SwapBuffers` `0x0073D00C`, `BinkCopyToBuffer` `0x0073D46C`, `BinkBufferSetScale` `0x0073D484`) | KMRP: `docs/third-party-driver-compat.md` (sections 2 and 4), citing K1DC's source | No - from upstream docs |
| How the Windows loader fills import slots; forwarded exports; exe folder searched before system folders; a thread created in a DLL's entry function starts only after the loader lock is released; a missing forward target stops the game from starting | Microsoft documentation (PE format, DLL search order, DllMain best practices) | No - public platform documentation |
| Steam's `.rdata` import table is readable from the start | KMRP: `docs/kpm-edition.md` (section 4: only `.text` is described as encrypted; the import table differs only in letter case) | No - from upstream docs |
| Upstream's proxy forwards every Bink export to `binkw32Hooked.dll` and loads `KotorPatcher.dll` | KPM source read on 2026-12-12: `src/KProxy/kproxy.cpp`, `bink_forwards.def` | No - code reading only |
| The 85 names and ordinals Relight's proxy forwards | The export table of the Steam build's own `binkw32.dll`, read with `llvm-readobj` from the test PC's copy on 2026-12-13 (names and ordinals only, `tests/contract/binkw32-exports.txt`; the copy was deleted). The earlier list, from KPM's `bink_forwards.def`, missed 28 names and install refused the real file | Yes - read from the real file |
| Relight's loader: exactly the 85 forwards of the contract file with their ordinals, the marker export, imports only `kernel32.dll`, 32-bit, links the same twice | `eng/native.ps1` and `FileFormatTests` inspect the built DLL; seen to fail on a renamed forward, an added import and the old 59-name list | Built and inspected; installed and loaded in the real game since the second PC test, without a crash since 1.0.0-rc.8 (seen on the real PC, 2026-12-14). The video library's 85 exports were checked against the contract file for 1.0.0 |
| The loader's four steps, its log lines and its rules | Our own source, `native/loader/loader.c` | Built and inspected, portable parts unit-tested; in the real game since the second PC test (`gate reached`, `memfix applied 4/4`, the graphics fix loaded) |
| ASI loader as `dinput8.dll`; loads every `.asi`; Ultimate ASI Loader by ThirteenAG | KMRP: `docs/third-party-driver-compat.md` (section 3) | No - from upstream docs |
| Injection fails on Steam: the exe hands off to Steam and exits after about half a second | KMRP: `docs/kpm-edition.md` (sections 1a "Rejected, for the loader" and 8) | No - from upstream docs |
| Upstream's runtime: 15 ms / 30 s wait then nothing applied, stop at first failure keeping earlier hooks, debugger-only log, work in `DllMain`, sqlite dependency of one patch; a loader-lock concern in KMRP's patch module | KPM source read on 2026-12-12: `src/KotorPatcher/src/core/patcher.cpp`, `dllmain.cpp`, `platform_win32.cpp`; KMRP `src/controller-native/K1KpmApplier.cpp` | No - code reading only |
| Synchro's standalone build needs no ASI loader (no `InitializeASI` export; its entry function only starts a thread) | Its source, read on 2026-12-12; exports of the pinned file listed with `llvm-readobj` | No - code reading only; loaded by Relight in the second PC test with all 28 hooks installed, its lighting seen from the third (seen on the real PC, 2026-12-14) |
| KMRP installer flagged by 2 of 68 engines; unsigned | Our review of KMRP's history and licences (from KMRP docs) | No - from upstream docs |
| Relight's antivirus measures | Relight plan | Hashes, the plain loader and build provenance (since 1.1.0) are in place; signing is not. On the one PC tested, Windows let the unsigned files run. Scan results: [security.md](../security.md) |

Previous: [3. Steam's wrapper](03-steams-wrapper.md) |
Next: [5. Hooks and byte patches](05-hooks-and-byte-patches.md)
