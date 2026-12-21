# How it works: a learning series

This series is for a software developer who has never modded a game. After reading it you should understand
how an old Windows game is changed without its source code, how this particular game (Star Wars: Knights of
the Old Republic, 2003) was taken apart by the community, and why Relight has each of its safety rules.

It describes version 1.2.0 (loader 13, without interface scaling).
The command-line tool installs, verifies and removes the loader, the Intel graphics fix and four crash
guards. It can make the engine run at one of seven screen sizes (`--resolution`), and it pins the HUD to the
screen's edges (`--hud`). Everything else in these ten chapters is about how this kind of modding works.

## What was seen on a real PC

Every test so far ran on one laptop with Intel Arc graphics and Windows 11.

- **Second test (1.0.0-rc.5, 2026-12-13).** Install, verify and a byte-exact restore were proven on a copy of
  the game. But every start with Relight's changes applied crashed. The crash dumps showed two causes. One was
  Relight's own bug: its crash guards went in while Steam was still unpacking the game's code (chapter 3). The
  other was Intel's OpenGL driver, which read each of the graphics fix's programs past its end (chapter 6).
  1.0.0-rc.7 and rc.8 fixed the first and worked around the second.
- **Third test (1.0.0-rc.8, 2026-12-14): no start crashed.** The crash guards went in, and the graphics fix ran
  with Relight's workaround and its lighting. Widescreen worked at 1920x1080, 1920x1200 and 3840x2160, and
  saving and loading worked. The test also showed the HUD in the top-left corner at widescreen, and the
  interface scaler (removed since) emptying buttons.
- **Fourth test (1.0.0-rc.9, 2026-12-14).** The HUD was pinned at 1920x1080, 1920x1200 and 2560x1440. Combat,
  dialogue, saving and loading were fine. One flaw remained: an empty circle in the combat queue. 1.0.0
  answers it with a three-column rule (chapters 7 and 10).
- **Fifth test (1.0.0-rc.10, 2026-12-15).** The three-column rule at 2560x1440 and 1920x1200: the combat queue
  whole, in the middle. Everything else as in the fourth test.
- **Sixth test (1.0.0-rc.11, the code of 1.0.0, 2026-12-15).** Loader version 10 at 2560x1440 and 1920x1200:
  uninstall, install, a fight (the combat queue whole in the middle, the target arrows at the screen's
  edges), saving and loading. `verify` and `doctor` were green.
- **Seventh test (1.1.0-rc.1, 2026-12-16).** The save fix ran in the real game, first in observe mode and
  then on. Everything else behaved as written. Interface scaling, back as an experiment, failed, and 1.1.0
  removed it.
- **Eighth test (1.1.0-rc.2, 2026-12-17).** Loader 12, the loader of 1.1.0, after it ran in a stand-in game in CI
  the same day (54 scenarios): a fresh install, widescreen and the HUD at two sizes with a fight, saving and
  loading, the save fix observing, the crash guard and a start without Steam, the self-test kit. Every part
  passed. Once, on the first start after the install, the movies played on a black screen; the crash guard ran
  the next start without Relight's changes, as designed.
- **Ninth test (1.2.0-rc.1, 2026-12-18).** Loader 13, the loader of 1.2.0, after it ran in a stand-in game in CI
  the same day (59 scenarios): an update over 1.1.0, a fresh install, widescreen and the HUD with a save, the save
  fix observing, the crash guard, the legacy console, `doctor` as administrator, `first-test.ps1` under Windows
  PowerShell 5.1, the self-test kit, uninstall keeping the logs. Every step went as written; no black start. The
  released 1.2.0 zip ran on the same PC afterwards.

AMD and NVIDIA graphics have not been tried at all.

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

The chapters say "since 0.2.0" and the like. These are the versions that added each part; the full list is
in [CHANGELOG.md](../../CHANGELOG.md). 1.0.0 is the first published version. Everything before it was a
local candidate.

| Version | What it added | State |
|---------|---------------|-------|
| before 0.1.0 | Read-only `relight status` / `relight doctor` / `relight about` | done |
| 0.1.0 | Safe install and uninstall, our own loader, the Intel graphics fix, four crash guards | loaded in the second PC test (crash guards 4/4, graphics fix 28/28); every start with changes applied crashed: the crash guards went in while Steam was still unpacking (fixed in rc.7). In the third PC test (rc.8) no crash: crash guards 4/4, the graphics fix running |
| 0.2.0 | Widescreen for the engine: the size check, the start gate, the crash guard, `--resolution` | start gate reached in the second PC test; the widescreen starts crashed in Intel's OpenGL driver with the graphics fix on, and ran with it off (rc.7: the fix off by default on Intel Arc; rc.8: a workaround for the driver's fault). In the third PC test (rc.8) widescreen worked at 1920x1080, 1920x1200 and 3840x2160 with the fix on; in the fourth (rc.9) also at 2560x1440 |
| 0.3.0 | The interface scaler for full-screen menus, `--ui-scale` (experimental). HUD, main menu, popups, dialogue and sharp fonts are not built | tried in the third PC test: the doubled text emptied the buttons of the screens it did not enlarge; retired in rc.9, code kept dormant; removed in 1.1.0 |
| 1.0.0-rc.1 | `relight report`, `--purge`, the release files | built |
| 1.0.0-rc.2 | A way out of every state, the experimental save fix (observe, then on), the line-breaker guard, `relight run`, Windows' crash record | the save fix never applied in the real game |
| 1.0.0-rc.3 to rc.5 | Fixes from a hardening review, a new start screen, and fixes for what the first PC test found | rc.5 is the version of the second PC test |
| 1.0.0-rc.6 | Refusal of an elevated run, old compatibility modes taken off the exe, two more doctor checks, hardening | built |
| 1.0.0-rc.7 (built, superseded by rc.8 before its PC test) | A crash guard and `verify` that see a crash the game's runtime turns into a normal close; fixes for the two crash causes of the second PC test; `--graphics-fix auto`; four more widescreen sizes | tried as part of rc.8 in the third PC test; of the four new sizes, 2560x1440 ran in the fourth test, the other three in the seventh (1.1.0-rc.1, 2026-12-16) |
| 1.0.0-rc.8 | Relight's workaround for Intel's OpenGL driver: the graphics fix's programs handed over with a zero byte at the end (the fix still off by default on Intel Arc, `--graphics-fix on` to try it); self-test 5 | the version of the third PC test (2026-12-14): no crash, the workaround and the fix's lighting seen working, widescreen at three sizes, saves; the HUD in the top-left corner |
| 1.0.0-rc.9 | The HUD pinned to the screen's edges, `--hud`; `--ui-scale` retired; the graphics fix on by default on Intel Arc | the version of the fourth PC test (2026-12-14): the HUD pinned at three sizes, `verify` and `doctor` fully green, the self-test kit five PASS; the combat queue's icon alone at the right edge |
| 1.0.0-rc.10 | The HUD rule with three columns and stretching; the crash guard's HUD lines in time; loader log version 9 | the version of the fifth PC test (2026-12-15): the combat queue whole, in the middle, at 2560x1440 and 1920x1200 |
| 1.0.0 | Loader version 10: version information in the DLL and ten hardening items; three more fuzz targets; a release of three files, without the self-test kit; the guides built from one source each | the first published version; its code is that of 1.0.0-rc.11, the version of the sixth PC test (2026-12-15): a fight, saving and loading at 2560x1440 and 1920x1200, `verify` and `doctor` green |
| 1.1.0-rc.1 | Loader 11: interface scaling back as an experiment (ADR 0019), the HUD moved whole or put back | the seventh PC test (2026-12-16): the save fix observe then on, everything else as written; interface scaling failed |
| 1.1.0 | Loader 12: interface scaling removed ([ADR 0020](../adr/0020-interface-scaling-removed.md)); `--json` schema 2; a game folder reached by two names is one game; plain output on a console without escape codes; compatibility settings of another registry kind refused | ran in the stand-in game in CI (54 scenarios, 2026-12-17); ran in the real game on one PC as 1.1.0-rc.2 (2026-12-17) |
| 1.2.0 | Loader 13: the log of a start that died kept in `relight.died.log`, the times of a start logged; the game's logs kept by uninstall; Windows' "not responding" records read by `verify` and `report` | ran in the stand-in game in CI (59 scenarios, 2026-12-18); ran in the real game on one PC as 1.2.0-rc.1 (2026-12-18), then the released zip |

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

Every chapter ends with a table called "How we know". It lists the chapter's key facts, where each one comes
from, and whether we checked it ourselves. Most of what we know comes from reading other people's work, and
the series says so each time.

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
| No - from upstream docs | We read it in someone else's documentation or source. We did not measure it. It may be wrong. |
| No - public platform documentation | A general fact about Windows or the exe file format. We did not test it on this game. |
| No - upstream says untested | Upstream itself states it was never tested (in the game, on Intel, or at 4K). Doubly uncertain. |
| Synthetic file only | We tested our own code against a made-up stand-in file with the documented bytes at the documented places. Never against a real game file. |
| Not built yet | Our own design. It is planned and does not exist yet. |
| Our own code, read; not yet checked on a Windows PC | A statement about what the tool does, taken from its source. |
| Tested on a fake game | Our installer run by automated tests against a made-up game folder (in memory, or a real folder on macOS). Where it also ran on Windows or on the real game, the row says so. |
| Unit-tested | A small piece of our code checked on the build machine. |
| Built and inspected; not yet run inside a game | Our native code: compiled for 32-bit Windows and its file examined (imports, exports), but never started. |
| Seen in the real Steam file (2026-12-13) | Read from the real Steam `swkotor.exe` on the test PC (headers, sections, import table). A description only; nothing from the file is in this repository. |
| Seen in the real game's files (2026-12-13) | Read from the real Steam game folder on the test PC (fonts, interface layouts, movies). A description only; nothing from the files is in this repository. |
| Seen in the real game's crash dumps (2026-12-14) | Read from the full crash dumps Windows wrote on the test PC when the game crashed in the second PC test (the faulting code and address, the page protections, the threads' stacks). A description only; the dumps stay outside this repository. |
| Ran in the real game in the second PC test | Our native code was installed and loaded in the Steam game on a Windows PC and wrote its log (2026-12-13). Every start with Relight's changes applied then crashed, so nothing it changes was seen working in that test. Where a row names a log line (`memfix applied 4/4`, `gate reached`), that much was seen. |
| Seen on the real PC (2026-12-14) | Seen in the third PC test (version 1.0.0-rc.8) or the fourth (version 1.0.0-rc.9), on the same Intel Arc laptop, in the loader's log, `relight verify` and on the screen. Where it matters the row names the version. A description only; the reports and photos stay outside this repository. |
| Checked against the real game's code | Read on the development machine from the unpacked game code that the PC's crash dumps hold, or from the game's own files: the bytes at a patch site, an import, a layout's numbers. Nothing ran. A description only; the dumps and files stay outside this repository. |
| No - code reading only | We read upstream's source code ourselves and did not run it. |

As of 2026-12-14, the only rows that said "Yes" were about files we inspected without running them: the
pinned graphics fix's fingerprint and export list, and the exports of the game's own video library.

The second PC test (2026-12-13) added what the real Steam exe and game files hold (the rows marked "Seen in
the real ..."). It also gave a few log lines from the real game: the start gate was reached, the four crash
guards' bytes matched (`memfix applied 4/4`), and the graphics fix installed its 28 hooks. Every start with
Relight's changes applied crashed. The crash dumps of those starts (rows marked "Seen in the real game's crash
dumps") showed why: how Steam's wrapper unpacks the code (chapter 3), and where Intel's driver crashed
(chapter 6). The third PC test (2026-12-14, rows marked "Seen on the real PC") is the first in which
Relight's changes were seen working in the game. The fourth, the same day with version 1.0.0-rc.9, added the
HUD pinning. When a later test confirms a fact, its row is updated.

For 1.0.0 we made one more check without the PC. We compared the real game's code, unpacked as the crash dumps
hold it, with what Relight expects:

- All 33 places Relight could then patch hold exactly the bytes Relight expects. They are the crash guards'
  4, widescreen's 1, the HUD pinning's 10 together with the then dormant interface scaler's hooks and
  numbers, that scaler's 16 rows, the line-breaker guard's 1 and the save fix's 1. Loaders 12 and 13 patch 8
  of them.
- Relight's import reader finds the start gate's functions in the real game image, and the graphics fix's
  `GetProcAddress` slot.
- The video library's 85 exports match the contract file.

So the documented addresses are right for this game. That says nothing about what the code does when it
runs. The save fix, for example, first ran in the real game with 1.1.0-rc.1 (2026-12-16, one PC).

### How much weight to give upstream

Two things to keep in mind as you read on:

1. Most of KMRP's reverse-engineering notes were confirmed on one PC only (an NVIDIA RTX 3080 at 3440x1440),
   and some of their conclusions were corrected later. Chapter 8 explains what that means.
2. Our exact targets are the least tested ones upstream: Intel graphics, and both of our screen shapes,
   16:9 (1600x900, 1920x1080, 2560x1440, 3840x2160) and 16:10 (1680x1050, 1920x1200, 2560x1600). Upstream
   calibrated its layouts on one 21:9 screen. Where upstream says "not tested", this series repeats it
   plainly.

This is why Relight treats every address as a claim to be checked at run time, never as a fact (chapter 5).
