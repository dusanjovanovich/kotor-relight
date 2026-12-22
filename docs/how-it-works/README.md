# How it works: a learning series

This series is for a software developer who has never modded a game. It explains how an old Windows game is
changed without its source code, how this game (Star Wars: Knights of the Old Republic, 2003) was taken apart by
the community, and why Relight has each of its safety rules.

It describes version 1.2.0, the latest release (loader 13). The tool installs, verifies and removes the loader,
the Intel graphics fix and four crash guards. It can make the engine run at one of seven screen sizes
(`--resolution`) and pins the HUD to the screen's edges (`--hud`). `main` has loader 14, not released: a refused
put-back of a code page's protection leaves the page writable and logged, instead of "read and execute"
(chapter 5).

## What was seen on a real PC

Every test so far ran on one laptop with Intel Arc graphics and Windows 11, between 2026-12-13 and 2026-12-18.

- In the second test (1.0.0-rc.5) every start with Relight's changes applied crashed. The crash dumps showed two
  causes: Relight's crash guards went in while Steam was still unpacking the game's code (chapter 3), and Intel's
  OpenGL driver read the graphics fix's programs past their end (chapter 6). 1.0.0-rc.7 and rc.8 fixed the first
  and worked around the second.
- From the third test (1.0.0-rc.8, 2026-12-14) on, no start crashed. Later tests added the HUD pinning
  (chapters 7 and 10), the save fix in the real game (1.1.0-rc.1, 2026-12-16), and the PC checks of loader 12
  (1.1.0-rc.2) and loader 13 (1.2.0-rc.1, then the released 1.2.0 zip). Interface scaling failed there and 1.1.0
  removed it.
- Loader 14 ran only in CI's stand-in game (all 64 scenarios, 2026-12-22). It has not yet run on a real PC.

AMD and NVIDIA graphics have not been tried at all. The run-by-run record is in
[testing.md](../testing.md#what-was-tested-where).

## Reading order

Read the chapters in order the first time. Each one builds on the terms of the one before.

| # | Chapter | What you learn | State |
|---|---------|----------------|-------|
| 1 | [How an old PC game is modded](01-how-an-old-pc-game-is-modded.md) | Files on disk vs the running game; the four kinds of mod | full |
| 2 | [Inside swkotor.exe](02-inside-swkotor-exe.md) | What an exe file contains; addresses; the known builds and their fingerprints | full |
| 3 | [Steam's wrapper](03-steams-wrapper.md) | Why the Steam exe cannot be edited on disk, the timing problem that follows, and Relight's start gate | full |
| 4 | [Getting code into the game](04-getting-code-into-the-game.md) | The `binkw32.dll` proxy, Relight's own loader, and why it replaced upstream's | full |
| 5 | [Hooks and byte patches](05-hooks-and-byte-patches.md) | How running code is changed and made safe; the crash guards and the size check as worked examples; why no thread pausing; the crash guard | full |
| 6 | [Why it looks wrong on Intel](06-why-it-looks-wrong-on-intel.md) | Missing lighting, fog, reflections, broken grass; Synchro's fix and how Relight ships it | full |
| 7 | [Widescreen](07-widescreen.md) | What the engine assumes about screen size, the one change Relight makes, how the game picks its HUD and how Relight pins it, and what a full-size interface would need | engine half full; the interface half is upstream's account, see chapter 10 for what Relight built |
| 8 | [How the game was reverse engineered](08-how-the-game-was-reverse-engineered.md) | Method, tools, what is proven and what is only inferred | full |
| 9 | [What Relight changes on your PC](09-what-relight-changes-on-your-pc.md) | The exact inventory, the commands and their options, the journal, how undo decides, `--purge`, the report, the crash guard | full |
| 10 | [How the game draws its interface](10-how-the-interface-is-drawn.md) | Menus as small drawings centred on a big screen, how the game ends up calling Relight, why Relight has no interface scaling (tried three times, removed in 1.1.0), how the HUD is pinned | full for what is built: the HUD pinning with its rule of 1.0.0 |

If you only want to know whether the tool is safe to run, read chapter 9 first and come back.

```
   1 files and memory ──► 2 the exe ──► 3 Steam's wrapper ──► 4 getting code in ──► 5 changing code safely
                                                                                          │
                              ┌───────────────────────────────────────────────────────────┤
                              ▼                                                           ▼
                    6 the Intel graphics fix                            7 widescreen ──► 10 the interface
                              │                                                           │
                              └────────────────────────┬──────────────────────────────────┘
                                                       ▼
                             8 how all of this was found out ──► 9 what ends up on your PC
```

## Versions named in the chapters

The chapters say "since 0.2.0" and the like: the version that added each part. 1.0.0 is the first published
version; everything before it was a local candidate. The full list is in [CHANGELOG.md](../../CHANGELOG.md).

| Version | What it added |
|---------|---------------|
| before 0.1.0 | Read-only `relight status` / `relight doctor` / `relight about` |
| 0.1.0 | Safe install and uninstall, our own loader, the Intel graphics fix, four crash guards |
| 0.2.0 | Widescreen for the engine: the size check, the start gate, the crash guard, `--resolution` |
| 0.3.0 | The interface scaler for full-screen menus, `--ui-scale` (experimental); retired in 1.0.0-rc.9, removed in 1.1.0 |
| 1.0.0-rc.1 | `relight report`, `--purge`, the release files |
| 1.0.0-rc.2 | A way out of every state, the experimental save fix (observe, then on), the line-breaker guard, `relight run`, Windows' crash record |
| 1.0.0-rc.3 to rc.5 | Fixes from a hardening review, a new start screen, fixes for what the first PC test found |
| 1.0.0-rc.6 | Refusal of an elevated run, old compatibility modes taken off the exe, two more doctor checks, hardening |
| 1.0.0-rc.7 (superseded by rc.8 before its PC test) | A crash guard and `verify` that see a crash the game's runtime turns into a normal close; fixes for the two crash causes of the second PC test; `--graphics-fix auto`; four more widescreen sizes |
| 1.0.0-rc.8 | Relight's workaround for Intel's OpenGL driver (the graphics fix's programs handed over with a zero byte at the end); self-test 5 |
| 1.0.0-rc.9 | The HUD pinned to the screen's edges, `--hud`; `--ui-scale` retired; the graphics fix on by default on Intel Arc |
| 1.0.0-rc.10 | The HUD rule with three columns and stretching; the crash guard's HUD lines in time; loader log version 9 |
| 1.0.0 | Loader 10: version information in the DLL and ten hardening items; three more fuzz targets; a release of three files, without the self-test kit; the guides built from one source each |
| 1.1.0-rc.1 | Loader 11: interface scaling back as an experiment (ADR 0019), the HUD moved whole or put back |
| 1.1.0 | Loader 12: interface scaling removed ([ADR 0020](../adr/0020-interface-scaling-removed.md)); `--json` schema 2; a game folder reached by two names is one game; plain output on a console without escape codes; compatibility settings of another registry kind refused |
| 1.2.0 | Loader 13: the log of a start that died kept in `relight.died.log`, the times of a start logged; the game's logs kept by uninstall; Windows' "not responding" records read by `verify` and `report` |
| `main`, not released | Loader 14: a refused put-back of a page's protection leaves the page writable and logged |

Enlarged menus and text, sharp fonts, full-size movies and other sizes are not in version 1.

## Glossary pointer

There is no separate glossary. Every term is explained in plain words the first time it appears, in bold.
The main ones and where they are defined: **exe**, **DLL**, **process**, **config file** and **data
override** in chapter 1; **PE file**, **section**, **image base**, **address** (virtual address and file
offset), **Large Address Aware** and **hash / fingerprint** in chapter 2; **DRM wrapper** and **SteamStub**
in chapter 3; **import table**, **proxy DLL**, **ASI loader** and **injection** in chapter 4; **byte patch**,
**hook**, **detour** and **stolen bytes** in chapter 5; **OpenGL extension** in chapter 6; **design space**,
**GUI file** and **TXI** in chapter 7; **disassembler** and **decompiler** in chapter 8; **journal** in
chapter 9.

## The "How we know" tables

Every chapter ends with a table called "How we know": the chapter's key facts, where each comes from, and
whether we checked it ourselves. Most of what we know comes from reading other people's work, and the series
says so each time.

Sources are named in one of four ways:

- `KMRP: <path>` - a file in the KMRP project (KOTOR Modern Restoration Patch, by RaymanGT, GPL-3.0), the
  project Relight derives from. Example: `KMRP: docs/kpm-edition.md`.
- A named external project or page, for example KOTOR Patch Manager (KPM, by Lane Dibello and contributors,
  MIT) or K1 Modern Driver Compatibility (by Synchro, MPL-2.0).
- "Relight plan" - a decision of our own that is written down but not built yet.
- "Relight source" or a test name - our own code, with the test that proves the statement.

### Legend for the "Checked by us?" column

| Value | Meaning |
|-------|---------|
| No - from upstream docs | Read in someone else's documentation or source; not measured by us. It may be wrong. |
| No - public platform documentation | A general fact about Windows or the exe format; not tested on this game. |
| No - upstream says untested | Upstream itself says it was never tested (in the game, on Intel, or at 4K). Doubly uncertain. |
| No - code reading only | We read upstream's source ourselves and did not run it. |
| Yes | We inspected the real file ourselves, without running it (a fingerprint, an export list). |
| Synthetic file only | Our code tested against a made-up stand-in file with the documented bytes at the documented places, never a real game file. |
| Not built yet | Our own design, planned and not built. |
| Unit-tested | A small piece of our code checked on the build machine. |
| Tested on a fake game | Our installer run by automated tests against a made-up game folder. Where it also ran on Windows or on the real game, the row says so. |
| Built and inspected | Our native code compiled for 32-bit Windows and its file examined (imports, exports). Where it also ran, the row says where. |
| Seen in the real Steam file (2026-12-13) | Read from the real Steam `swkotor.exe` on the test PC (headers, sections, import table). |
| Seen in the real game's files (2026-12-13) | Read from the real Steam game folder on the test PC (fonts, interface layouts, movies). |
| Seen in the real game's crash dumps (2026-12-14) | Read from the crash dumps Windows wrote in the second PC test (the faulting code and address, page protections, the threads' stacks). |
| Ran in the real game in the second PC test | Our native code loaded in the Steam game and wrote its log (2026-12-13). Every start with Relight's changes applied then crashed, so only what a row names (`memfix applied 4/4`, `gate reached`) was seen. |
| Seen on the real PC (2026-12-14) | Seen from the third PC test on, on the same laptop: in the loader's log, `relight verify` and on the screen. Where it matters the row names the version. |
| Checked against the real game's code | Read on the development machine from the unpacked code the crash dumps hold, or from the game's own files: the bytes at a patch site, an import, a layout's numbers. Nothing ran. |

Everything marked "seen" or "checked against" is a description only: no game file, dump, report or photo is in
this repository. When a later test confirms a fact, its row is updated.

For 1.0.0 the documented addresses were also compared with the real game's code as the crash dumps hold it
([chapter 2](02-inside-swkotor-exe.md#what-the-real-steam-file-shows)). Every patch site held exactly the
expected bytes. That says the addresses are right for this game, not what the code does when it runs: the save
fix, for example, first ran in the real game with 1.1.0-rc.1 (2026-12-16, one PC).

### How much weight to give upstream

1. Most of KMRP's reverse-engineering notes were confirmed on one PC only (an NVIDIA RTX 3080 at 3440x1440),
   and some of their conclusions were corrected later. Chapter 8 explains what that means.
2. Our targets are the ones upstream tested least: Intel graphics, and both of our screen shapes, 16:9
   (1600x900, 1920x1080, 2560x1440, 3840x2160) and 16:10 (1680x1050, 1920x1200, 2560x1600). Upstream
   calibrated its layouts on one 21:9 screen. Where upstream says "not tested", this series repeats it.

This is why Relight treats every address as a claim to be checked at run time, never as a fact (chapter 5).
