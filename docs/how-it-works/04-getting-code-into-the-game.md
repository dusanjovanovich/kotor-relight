# 4. Getting code into the game

Status: written 2026-12-12, rewritten the same day for Relight's own loader (version 0.1.0), status brought
up to date for version 1.0.0. The loader (`native/loader/`) is built and inspected, and its portable parts are
unit-tested. It ran inside the real game for the first time in the second test on a real Windows PC (version
1.0.0-rc.5, 2026-12-13): it reached the start gate, applied its crash guards and loaded the graphics fix, but
every start with its changes applied crashed. The crash dumps showed two causes: the loader wrote the crash
guards while Steam was still unpacking the game's code (chapter 3), and Intel's OpenGL driver crashed inside
the graphics fix (chapter 6). Fixes for both are in 1.0.0-rc.7 and 1.0.0-rc.8; in the third test (version
1.0.0-rc.8, 2026-12-14) no start crashed (seen on the real PC, 2026-12-14;
[known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)). It has never been run under Wine
(Wine could not be installed on the development Mac: Homebrew's Wine packages are disabled because they fail
Apple's Gatekeeper check).

An in-memory mod needs its own code to run inside the game's process. The game was not built to load
plugins. This chapter explains the standard trick for getting in anyway, the alternatives, and why this
trick makes antivirus tools nervous.

## The import table

An exe does not contain everything it needs. To open a file, draw on the screen, or play a video it calls
functions that live in DLLs. The exe carries a list of these needs, the **import table**: for each DLL, the
DLL's file name and the names of the functions wanted from it.

When Windows starts the exe, before any of the game's own code runs, the Windows loader walks this list:

1. For each DLL name in the list, find the file and load it into the process.
2. For each function wanted, look up where it now is in memory and write that position into a slot in the
   exe's import table.

From then on, when the game calls such a function, it reads the slot and jumps to wherever the slot points.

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

Upstream documents real slots in KOTOR's table, for example `glEnable` at address `0x0073D390`,
`BinkCopyToBuffer` at `0x0073D46C` and `BinkBufferSetScale` at `0x0073D484`. The real Steam exe imports from
11 DLLs, every function by name, 20 of them from `binkw32.dll` (seen in the real Steam file, 2026-12-13;
chapter 2); the diagram shows three known ones.

Two properties of the import table matter later:

- The game asks for DLLs **by file name only**. It says "binkw32.dll", not a full path.
- The table lives in `.rdata`, which on the Steam exe is **not encrypted** (chapter 3). It is readable and
  usable from the first moment.

## Where Windows looks for a DLL

When a program asks for a DLL by bare name, Windows searches a list of folders in order, and the folder of
the exe comes before the Windows system folders. `binkw32.dll` is not part of Windows at all. It is the
Bink video library, shipped by the game in the game's own folder, and that is where it is found.

So whatever file is named `binkw32.dll` in the game folder gets loaded into the game at every start, before
the game runs a single instruction of its own. That is the way in.

## The proxy DLL technique

A **proxy DLL** is a DLL that takes the place and the name of a real one, passes every call on to the real
one, and does something extra on the side.

With `binkw32.dll`, as `relight install` does it:

1. The game's own `binkw32.dll` is copied to `relight_bink.dll` in the same folder. Nothing is deleted, and a
   second copy goes to Relight's data folder (chapter 9).
2. A new, small `binkw32.dll` is put in its place, last of all and in one step. This is the proxy: Relight's
   loader.
3. The proxy exports the same 85 function names as the game's own library, with the same numbers
   (ordinals). Each export is only a signpost that says "this function is really in `relight_bink.dll`".
   Windows supports such signposts natively; they are called **forwarded exports**. The game's video calls
   reach the original library unchanged. The list is the Steam build's own export table, recorded in
   `tests/contract/binkw32-exports.txt`; the installer refuses a library that exports a name the proxy
   does not forward.
4. The proxy has one export of its own, `RelightLoader`. It does nothing; it is a marker. The installer
   recognises its own loader by it, and treats any other `binkw32.dll` that forwards calls as another mod's.
5. When the proxy is loaded, it starts one thread of its own (next sections).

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

One limit follows from forwarding and cannot be designed away: Windows resolves the signposts itself, before
any of our code runs. If `relight_bink.dll` goes missing while the proxy is in place, Windows refuses to start
the game. `relight doctor` detects this; `relight uninstall`, `relight install` or Steam's "Verify integrity
of game files" fixes it.

Why this DLL and not another: it belongs to the game, not to Windows, so no system file is involved; the
game imports it directly, so it is loaded at the very start; and the game's exe does not have to change by
one byte to make it happen.

## Alternatives, and why they were not chosen

| Technique | How it works | Why not for Relight |
|-----------|--------------|---------------------|
| **ASI loader** as `dinput8.dll` | The same proxy idea with a different DLL. `dinput8.dll` is a Windows input library; a file of that name in the game folder is loaded in its place and forwards to the real one. The well-known Ultimate ASI Loader (by ThirteenAG, MIT) then loads every file ending in `.asi` in the folder (an `.asi` is just a renamed DLL). Synchro's standalone build of the graphics fix is normally loaded this way. Relight ships that same `.asi` file but loads it itself. | A `dinput8.dll` of ours would clash with any other ASI loader the player already has. And upstream found that its earlier runtime loaded this way had no wait for SteamStub. The loader also loads every `.asi` it finds, which is more than we want to vouch for. |
| **External injection** | A separate launcher program starts the game and then forces a DLL into the new process from outside. KPM's default mode on Windows works like this. | It fails on Steam. When Steam's exe is started by anything other than Steam, it hands the start over to Steam and exits after about half a second. The launcher has injected into a process that then ends; the game Steam starts is a different process with no mod in it (measured upstream on 2026-09-28). Reaching into another process is also exactly what antivirus tools watch for most closely. |
| **Editing the exe's import table on disk** | Add a line for our DLL to the exe's own list. | It changes the exe file. Not possible on Steam (chapter 3), and against Relight's rule. |
| **KOTOR Patch Manager's runtime** | A `binkw32.dll` proxy that loads `KotorPatcher.dll`, which reads a `patch_config.toml` and applies each patch's hook table. KMRP uses it, and Relight first planned to build it from source. | Dropped on 2026-12-12 after reading its source; see "Why Relight wrote its own loader" below. |
| **Proxy `binkw32.dll`, our own** | As above. | Chosen. |

## The loader chain

The proxy stays small and does one job at a time. This is Relight's loader, `native/loader`: plain C with no
C runtime, whose only dependency is `kernel32.dll` (nineteen functions; the build checks the list). It began in
0.1.0 as about 400 lines; with the start gate, the HUD pinning, the save fix and the workaround for Intel's
driver it is about 3,900 lines in 1.0.0. The diagram shows the first version's four steps; the order of
everything it does today is in [internals.md](../internals.md#native).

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

- **Nothing happens in the entry function except starting a thread.** Windows holds a lock while it loads
  DLLs (the "loader lock"); code that waits or loads further DLLs under it can stall the start.
- **Exactly one file can be loaded**, and only if its fingerprint equals the one compiled in
  (`native/loader/k1dc_pin.h`). The file is held open while it is fingerprinted and loaded, so it cannot be
  swapped in between.
- **Paths are built from the loader's own location.** Nothing is found by searching folders.
- **The working directory is never changed**: the graphics fix writes its own log and settings relative to it.
- **Every outcome goes to a log file.** If anything is not as expected, the game starts as if Relight were
  not there, and the log says why.
- **`enabled=0` in `relight.cfg` switches everything off** without uninstalling.

## Why Relight wrote its own loader

Relight first planned to build KOTOR Patch Manager's runtime from source. On 2026-12-12 we read that source
(`src/KProxy`, `src/KotorPatcher`, release 0.8.2) and decided against it:

| Found in upstream's runtime | Consequence | Relight's loader |
|---|---|---|
| If one hook site never shows its original bytes, it waits 30 seconds and then applies nothing at all | One clash with another mod silently disables every fix | Each part reports on its own; the graphics fix and the crash guards do not depend on each other |
| It applies hooks one by one, stops at the first that fails, and keeps the ones already written | A partly patched game | The crash guards are all-or-nothing, with put-back on failure (chapter 5) |
| It logs only to the Windows debugger channel | A player cannot see what happened | A log file the tool reads back |
| The save-leak patch needs `sqlite3.dll` and an address database; the runtime contains a machine-code generator and a TOML parser | Much more code inside the game than our job needs | A few thousand lines of plain C (about 400 at first), one dependency |
| Its `DllMain` parses the config and loads DLLs directly | Work under the loader lock | One `CreateThread` call |

Synchro's graphics fix needs none of that runtime. Its standalone build is an ordinary DLL that finds and
hooks its own 28 places, so loading it is enough.

## Why antivirus tools are wary, and what Relight does about it

Look at the technique with a defender's eyes: a DLL takes the name of another DLL so that a program loads
it without knowing, and then it rewrites that program's code in memory. Malware does exactly this (it is
known as DLL hijacking or side-loading). An antivirus tool cannot see intent. It sees the pattern.

Other things raise the score further: an unsigned file from an unknown publisher, a file that very few
people have ever downloaded, code that is compressed or scrambled so it cannot be inspected, and programs
that fetch more code from the internet.

Upstream's experience: KMRP's installer is unsigned, built by hand and uploaded by one author. At one point
it was flagged by 2 of 68 engines on VirusTotal, with generic machine-learning labels and no named malware
family. Our earlier research also noted three engines flagging it in the past.

Relight cannot make the technique look like something else. What it can do is remove every other reason for
suspicion and make the files checkable. The loader itself is kept as plain as possible for this reason: it is
tiny, not packed or compressed, built from the source in the repository, imports nothing but `kernel32.dll`,
does not pause or reach into other threads, and can load exactly one pinned file.

| Measure | What it means | Planned for |
|---------|---------------|-------------|
| Source in the open | Every line of the tool and of our DLLs is in the repository under GPL-3.0. | From the start |
| Reproducible builds | The build is deterministic: building the same source again gives the same bytes, so anyone can confirm that a released file comes from the published source. | Partly. The loader is linked twice in every build and must come out the same, and its SHA-256 is recorded in `native/LOADER.lock` together with the compiler version. For the tool, deterministic settings are on, but nobody has compared two builds byte for byte |
| No packing | No compression, no self-extracting exe, no obfuscation, no trimming tricks. The files are plain and inspectable. | From the start |
| Published hashes | Every release lists the SHA-256 of each file. The one third-party binary we bundle unmodified (Synchro's fix) is pinned by its SHA-256 in `third_party/k1dc/MANIFEST.json`; the tool checks it before installing and the loader checks it again before loading. | In place since 0.1.0 |
| No network code | The tool never downloads, updates, or reports anything. There is no network code in it at all. | From the start |
| No administrator rights | It never asks for elevation and never writes to system folders (chapter 9). | From the start |
| Builds made by public automation, with a provenance record | Releases are to be built by GitHub's build servers from a tagged commit, with a signed statement of which commit produced which file. | The workflow is written. Version 1.0.0 was built while the repository was private, so it has checksums and no provenance record; that comes with the first release after the repository is public |
| Code signing | Version 1 is unsigned. Planned after the first release: an application to a free signing programme for open-source projects, with a paid certificate as fallback. Not certain to succeed (ADR 0015). | After the first release |
| Honest instructions | Relight will never tell anyone to add an antivirus exclusion. If a scanner flags a release, the right response is to report the false positive to the vendor. | always |

A false alarm remains possible, especially for the first releases. That is stated here so that nobody is
surprised by it.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| The game imports `binkw32.dll` directly, so the loader loads it before the game's entry point | KMRP: `docs/kpm-edition.md` (section 1a), `src/kpm-runtime/README.md` | Seen in the real Steam file (2026-12-13): 20 Bink functions imported by name |
| Import slot addresses (`glEnable` `0x0073D390`, `SwapBuffers` `0x0073D00C`, `BinkCopyToBuffer` `0x0073D46C`) | KMRP: `docs/third-party-driver-compat.md` (section 2), citing K1DC's source | No - from upstream docs |
| How the Windows loader fills import slots; forwarded exports; exe folder searched before system folders | Microsoft documentation (PE format, DLL search order) | No - public platform documentation |
| Steam's `.rdata` import table is readable from the start | KMRP: `docs/kpm-edition.md` (section 4: only `.text` is described as encrypted; the import table differs only in letter case) | No - from upstream docs |
| Upstream's proxy forwards every Bink export to `binkw32Hooked.dll` and loads `KotorPatcher.dll` | KPM source read on 2026-12-12: `src/KProxy/kproxy.cpp`, `bink_forwards.def` | No - code reading only |
| The 85 names and ordinals Relight's proxy forwards | The export table of the Steam build's own `binkw32.dll`, read with `llvm-readobj` from the owner's copy on 2026-12-13 (names and ordinals only, `tests/contract/binkw32-exports.txt`; the copy was deleted). The earlier list, from KPM's `bink_forwards.def`, missed 28 names and install refused the real file | Yes - read from the real file |
| Relight's loader: exactly the 85 forwards of the contract file with their ordinals, the marker export, imports only `kernel32.dll`, 32-bit, links the same twice | `eng/native.ps1` and `FileFormatTests` inspect the built DLL; seen to fail on a renamed forward, an added import and the old 59-name list | Built and inspected; ran in the real game in the second PC test (installed, loaded, its log written); every start with changes applied crashed (causes found in the crash dumps: chapters 3 and 6; fixed in 1.0.0-rc.7 and rc.8). In the third test no start crashed (seen on the real PC, 2026-12-14). The video library's 85 exports were also checked against the contract file for 1.0.0 |
| The loader's four steps, its log lines and its rules | Our own source, `native/loader/loader.c` | Built and inspected, portable parts unit-tested; the loader ran in the real game in the second PC test (`gate reached`, `memfix applied 4/4`, the graphics fix loaded) and without a crash from the third on (seen on the real PC, 2026-12-14) |
| Windows starts a thread created in a DLL's entry function only after the loader lock is released | Microsoft documentation (DllMain best practices) | No - public platform documentation |
| A missing forward target stops the game from starting | Microsoft documentation (forwarded exports are resolved by the Windows loader) | No - public platform documentation |
| ASI loader as `dinput8.dll`; loads every `.asi`; Ultimate ASI Loader by ThirteenAG | KMRP: `docs/third-party-driver-compat.md` (section 3) | No - from upstream docs |
| Injection fails on Steam: the exe hands off to Steam and exits after about half a second | KMRP: `docs/kpm-edition.md` (sections 1a "Rejected, for the loader" and 8) | No - from upstream docs |
| Upstream's runtime: 15 ms / 30 s wait then nothing applied, stop at first failure keeping earlier hooks, debugger-only log, work in `DllMain`, sqlite dependency of one patch | KPM source read on 2026-12-12: `src/KotorPatcher/src/core/patcher.cpp`, `dllmain.cpp`, `platform_win32.cpp` | No - code reading only |
| Loader-lock concern in KMRP's patch module | Our bug hunt (item A5), code reading of KMRP `src/controller-native/K1KpmApplier.cpp` | No - code reading only |
| Synchro's standalone build needs no ASI loader (no `InitializeASI` export; its entry function only starts a thread) | Its source, read on 2026-12-12; exports of the pinned file listed with `llvm-readobj` | No - code reading only; loaded by Relight in the second PC test with all 28 hooks installed. Its effect, the lighting, was seen in the third (seen on the real PC, 2026-12-14) |
| KMRP installer flagged by 2 of 68 engines; unsigned | Our history and licences report (from KMRP docs) | No - from upstream docs |
| Import slot `BinkBufferSetScale` `0x0073D484` | KMRP: `docs/third-party-driver-compat.md` (section 4) | No - from upstream docs |
| Relight's antivirus measures | Relight plan; hashes and the plain loader are in place, signing and provenance are not | Hashes and the plain loader are in place; signing and provenance are not. On the one PC tested, Windows let the unsigned files run; no result of a scan of the release files is on record |

Previous: [3. Steam's wrapper](03-steams-wrapper.md) |
Next: [5. Hooks and byte patches](05-hooks-and-byte-patches.md)
