# 4. Getting code into the game

Status: written 2026-12-12 (M1). The loader described here is upstream's (KOTOR Patch Manager, used by KMRP).
Relight plans to build it from upstream source in M2, after reviewing it. M1 only aims to prove that our
toolchain can produce a 32-bit proxy DLL; nothing has been loaded into the game.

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
`BinkCopyToBuffer` at `0x0073D46C` and `BinkBufferSetScale` at `0x0073D484`. The full list of functions the
game imports is not in our sources; the diagram shows three known ones.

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

With `binkw32.dll`:

1. The game's own `binkw32.dll` is renamed to `binkw32Hooked.dll`. Nothing is deleted.
2. A new, small `binkw32.dll` is put in its place. This is the proxy.
3. The proxy exports every function name the original exports. Each export is only a signpost that says
   "this function is really in `binkw32Hooked.dll`". Windows supports such signposts natively; they are
   called forwarded exports. The game's video calls reach the original library unchanged.
4. When the proxy is loaded, it also loads one more DLL: the patcher.

```
  before                                   after install

  swkotor.exe                              swkotor.exe            (file not changed)
     │ imports "binkw32.dll"                  │ imports "binkw32.dll"
     ▼                                        ▼
  binkw32.dll  (Bink video library)        binkw32.dll  ◄── the proxy (ours, small)
                                              │  every video call        │ on load, also
                                              │  is forwarded            │ loads
                                              ▼                          ▼
                                           binkw32Hooked.dll          the patcher DLL
                                           (the original, renamed)    (next section)
```

Why this DLL and not another: it belongs to the game, not to Windows, so no system file is involved; the
game imports it directly, so it is loaded at the very start; and the game's exe does not have to change by
one byte to make it happen.

## Alternatives, and why they were not chosen

| Technique | How it works | Why not for Relight |
|-----------|--------------|---------------------|
| **ASI loader** as `dinput8.dll` | The same proxy idea with a different DLL. `dinput8.dll` is a Windows input library; a file of that name in the game folder is loaded in its place and forwards to the real one. The well-known Ultimate ASI Loader (by ThirteenAG, MIT) then loads every file ending in `.asi` in the folder (an `.asi` is just a renamed DLL). Synchro's standalone build of the graphics fix uses this. | A `dinput8.dll` of ours would clash with any other ASI loader the player already has. And upstream found that its earlier runtime loaded this way had no wait for SteamStub. The loader also loads every `.asi` it finds, which is more than we want to vouch for. |
| **External injection** | A separate launcher program starts the game and then forces a DLL into the new process from outside. KPM's default mode on Windows works like this. | It fails on Steam. When Steam's exe is started by anything other than Steam, it hands the start over to Steam and exits after about half a second. The launcher has injected into a process that then ends; the game Steam starts is a different process with no mod in it (measured upstream on 2026-09-28). Reaching into another process is also exactly what antivirus tools watch for most closely. |
| **Editing the exe's import table on disk** | Add a line for our DLL to the exe's own list. | It changes the exe file. Not possible on Steam (chapter 3), and against Relight's rule. |
| **Proxy `binkw32.dll`** | As above. | Chosen. Works when the game is started normally from Steam. |

## The loader chain

The proxy stays tiny. The work is split into steps, each with one job. This is KPM's runtime as upstream
describes it:

```
  Steam starts swkotor.exe
        │  Windows loads the DLLs the exe asks for
        ▼
   binkw32.dll  ◄── the proxy: same name, passes video calls on
        │  forwards to                   │ also loads
        ▼                                ▼
  binkw32Hooked.dll                 KotorPatcher.dll  (the patcher)
  (the original)                         │ reads
                                         ▼
                                    patch_config.toml
                                      - which exe build this install is for (its SHA-256)
                                      - the list of patches, in order
                                      - for each patch: its hook table (chapter 5)
                                         │ on Steam: wait until the code is decrypted
                                         │ (looks every 15 ms, gives up after 30 s)
                                         ▼
                                    for each patch, in order:
                                      1. load  patches\<id>.dll      (the patch's own code)
                                      2. check the original bytes at every site
                                      3. write the hooks
                                         │
                                         ▼
                                    the game runs on, with the fixes applied in memory
```

| Piece | Job | Planned origin in Relight |
|-------|-----|---------------------------|
| `binkw32.dll` (proxy) | Forward video calls; load the patcher | Built from KPM's upstream source (MIT), reviewed first (M2) |
| `KotorPatcher.dll` | Read the config; wait for decryption; verify and write hooks | Same |
| `patch_config.toml` | Plain-text list of what to apply and to which exe build | Written by `relight install` (M2) |
| `patches\*.dll` | The fixes themselves | M2: Synchro's K1 Modern Driver Compatibility, bundled unmodified. M3: our own `relight.dll` |

Things in upstream's loader that Relight must look at before relying on it:

- The patcher applies patches in order and **stops at the first hook that fails**. Hooks written before the
  failure stay. That can leave a partly patched game (chapter 5).
- After the 30 second wait it simply leaves the game unpatched, without telling the player.
- The proxy does its work while Windows is still in the middle of loading DLLs. Windows holds a lock during
  that phase (the "loader lock"), and code that waits or loads further DLLs under it can stall. Our code
  review flagged a wait of this kind in upstream's patch module.
- The loader's source was not in our snapshot of KMRP (the folder for it was empty), so it has not been
  reviewed by us at all yet. M2 starts with that review.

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
suspicion and make the files checkable:

| Measure | What it means | Planned for |
|---------|---------------|-------------|
| Source in the open | Every line of the tool and of our DLLs is in the repository under GPL-3.0. | M1 onward |
| Reproducible builds | The build is deterministic: building the same source again gives the same bytes, so anyone can confirm that a released file comes from the published source. | Not checked yet: deterministic settings are on for the tool, but nobody has compared two builds byte for byte (M5) |
| No packing | No compression, no self-extracting exe, no obfuscation, no trimming tricks. The files are plain and inspectable. | M1 onward |
| Published hashes | Every release lists the SHA-256 of each file. Third-party binaries we bundle unmodified (Synchro's fix) are pinned by the author's own published hash, and the tool checks them before installing. | M2 onward |
| No network code | The tool never downloads, updates, or reports anything. There is no network code in it at all. | M1 onward |
| No administrator rights | It never asks for elevation and never writes to system folders (chapter 9). | M1 onward |
| Builds made by public automation, with a provenance record | Releases are to be built by GitHub's build servers from a tagged commit, with a signed statement of which commit produced which file. | M5 |
| Code signing | Planned: an application to a free signing programme for open-source projects, with a paid certificate as fallback. Not certain to succeed. | M5 |
| Honest instructions | Relight will never tell anyone to add an antivirus exclusion. If a scanner flags a release, the right response is to report the false positive to the vendor. | always |

A false alarm remains possible, especially for the first releases. That is stated here so that nobody is
surprised by it.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| The game imports `binkw32.dll` directly, so the loader loads it before the game's entry point | KMRP: `docs/kpm-edition.md` (section 1a), `src/kpm-runtime/README.md` | No - from upstream docs |
| Import slot addresses (`glEnable` `0x0073D390`, `SwapBuffers` `0x0073D00C`, `BinkCopyToBuffer` `0x0073D46C`) | KMRP: `docs/third-party-driver-compat.md` (section 2), citing K1DC's source | No - from upstream docs |
| How the Windows loader fills import slots; forwarded exports; exe folder searched before system folders | Microsoft documentation (PE format, DLL search order) | No - public platform documentation |
| Steam's `.rdata` import table is readable from the start | KMRP: `docs/kpm-edition.md` (section 4: only `.text` is described as encrypted; the import table differs only in letter case) | No - from upstream docs |
| The proxy forwards every Bink export to `binkw32Hooked.dll` and loads `KotorPatcher.dll` | KMRP: `docs/kpm-edition.md` (section 1a), `src/kpm-runtime/README.md`; KPM `src/KProxy/bink_forwards.def` (not in our snapshot) | No - from upstream docs |
| The exact list of exports the proxy must forward | not established (file not in our snapshot) | - |
| ASI loader as `dinput8.dll`; loads every `.asi`; Ultimate ASI Loader by ThirteenAG | KMRP: `docs/third-party-driver-compat.md` (section 3) | No - from upstream docs |
| Injection fails on Steam: the exe hands off to Steam and exits after about half a second | KMRP: `docs/kpm-edition.md` (sections 1a "Rejected, for the loader" and 8) | No - from upstream docs |
| Loader chain, order of steps, stop at first failure, 15 ms / 30 s wait | KMRP: `docs/kpm-edition.md` (sections 1a and 4); our architecture report | No - from upstream docs |
| Loader-lock concern in upstream's patch module | Our bug hunt (item A5), code reading of KMRP `src/controller-native/K1KpmApplier.cpp` | No - code reading only |
| KMRP installer flagged by 2 of 68 engines; unsigned | Our history and licences report (from KMRP docs) | No - from upstream docs |
| Import slot `BinkBufferSetScale` `0x0073D484` | KMRP: `docs/third-party-driver-compat.md` (section 4) | No - from upstream docs |
| A 32-bit proxy DLL can be produced by our toolchain | Relight plan (M1 toolchain proof: a tiny `hello-proxy.dll`, to be inspected, not run) | Not built yet (see the M1 milestone notes for its state) |
| Relight's antivirus measures | Relight plan | Not built yet (partly in place for the M1 tool) |

Previous: [3. Steam's wrapper](03-steams-wrapper.md) |
Next: [5. Hooks and byte patches](05-hooks-and-byte-patches.md)
