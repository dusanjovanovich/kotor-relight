# How it works: a learning series

Status: written 2026-12-12, updated with each version, brought up to date on 2026-12-14 (version
1.0.0-rc.5; the crash causes found in its dumps added the same day). Ten chapters. The command-line tool is
built: it installs, verifies and removes the loader, the Intel graphics fix and four crash guards, can make the
engine run at one of seven screen sizes (`--resolution`), and has an experimental scaler for the game's full-screen menus (`--ui-scale`).
Everything else in this series is "how this kind of modding works". The installer is tested against a fake
game. In the second test on a real Windows PC with the Steam game, install, verify and a byte-exact restore
were proven on a copy of the game, and Relight's loader ran inside the real game for the first time: it
reached the start gate, its crash guards went in, and the graphics fix loaded. But every start with Relight's
changes applied crashed, with widescreen and without. The crash dumps from that PC showed two causes: about
1 s in, Relight's own bug (its crash guards went in while Steam was still unpacking the game's code, chapter
3); 3-4 s in, Intel's OpenGL driver crashing while the graphics fix compiled its shader programs (chapter 6).
Fixes for both are in 1.0.0-rc.7 (for the driver crash: the graphics fix off by default on Intel Arc). The
driver's fault was then found: it reads each program past its end. 1.0.0-rc.8 works around it, for when the
fix is switched on there. All of it is waiting for the PC test ([known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).
The exe's headers and the game's interface files were read on that PC too (chapters 2, 7, 10). The interface
scaler and the save fix have not been tried in the game yet.

This series is for a software developer who has never modded a game. After reading it you should understand
how an old Windows game is changed without its source code, how this particular game (Star Wars: Knights of
the Old Republic, 2003) was taken apart by the community, and why Relight has each of its safety rules.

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
| 7 | [Widescreen](07-widescreen.md) | What the engine assumes about screen size, the one change Relight makes, and what a full-size interface would need | engine half full; the interface half is upstream's account, see chapter 10 for what Relight built |
| 8 | [How the game was reverse engineered](08-how-the-game-was-reverse-engineered.md) | Method, tools, what is proven and what is only inferred | full |
| 9 | [What Relight changes on your PC](09-what-relight-changes-on-your-pc.md) | The exact inventory, the commands and their options, the journal, how undo decides, `--purge`, the report, the crash guard | full |
| 10 | [How the game draws its interface](10-how-the-interface-is-drawn.md) | Menus as small drawings centred on a big screen, how Relight enlarges them, how the game ends up calling Relight, what it leaves out | full for what is built: experimental, full-screen menus only |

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

The chapters say "since 0.2.0" and the like. These are the versions that added each part (the full list is
in [CHANGELOG.md](../../CHANGELOG.md)). Nothing has been published yet.

| Version | What it added | State on 2026-12-14 |
|---------|---------------|---------------------|
| before 0.1.0 | Read-only `relight status` / `relight doctor` / `relight about` | done |
| 0.1.0 | Safe install and uninstall, our own loader, the Intel graphics fix, four crash guards | loaded in the second PC test (crash guards 4/4, graphics fix 28/28); every start with changes applied crashed: the crash guards went in while Steam was still unpacking (fixed in rc.7, not yet tried) |
| 0.2.0 | Widescreen for the engine: the size check, the start gate, the crash guard, `--resolution` | start gate reached in the second PC test; the widescreen starts crashed in Intel's OpenGL driver with the graphics fix on, and ran with it off (rc.7: the fix off by default on Intel Arc; rc.8: a workaround for the driver's fault; not yet tried) |
| 0.3.0 | The interface scaler for full-screen menus, `--ui-scale` (experimental). HUD, main menu, popups, dialogue and sharp fonts are not built | not yet tried in the game |
| 1.0.0-rc.1 | `relight report`, `--purge`, the release files | built |
| 1.0.0-rc.2 | A way out of every state, the experimental save fix (observe, then on), the line-breaker guard, `relight run`, Windows' crash record | the save fix not yet tried in the game |
| 1.0.0-rc.3 to rc.5 | Fixes from a hardening review, a new start screen, and fixes for what the first PC test found | rc.5 is the version of the second PC test |
| 1.0.0-rc.6 | Refusal of an elevated run, old compatibility modes taken off the exe, two more doctor checks, hardening | built |
| 1.0.0-rc.7 (built, superseded by rc.8 before its PC test) | A crash guard and `verify` that see a crash the game's runtime turns into a normal close; fixes for the two crash causes of the second PC test; `--graphics-fix auto`; four more widescreen sizes | built; not yet tried in the game |
| 1.0.0-rc.8 (built, PC test pending) | Relight's workaround for Intel's OpenGL driver: the graphics fix's programs handed over with a zero byte at the end (the fix still off by default on Intel Arc, `--graphics-fix on` to try it); self-test 5 | not yet tried in the game |

The HUD, sharp fonts, full-size movies and other sizes are not in version 1.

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
this series says so each time.

Sources are named in one of three ways:

- `KMRP: <path>` - a file inside our read-only snapshot of the KMRP project (KOTOR Modern Restoration Patch,
  by RaymanGT, GPL-3.0), the project Relight derives from. Example: `KMRP: docs/kpm-edition.md`.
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
| Seen in the real Steam file (2026-12-13) | Read from the owner's real Steam `swkotor.exe` on the PC (headers, sections, import table). A description only; nothing from the file is in this repository. |
| Seen in the real game's files (2026-12-13) | Read from the owner's real Steam game folder (fonts, interface layouts, movies). A description only; nothing from the files is in this repository. |
| Seen in the real game's crash dumps (2026-12-14) | Read from the full crash dumps Windows wrote on the owner's PC when the game crashed in the second PC test (the faulting code and address, the page protections, the threads' stacks). A description only; the dumps stay outside this repository. |
| Ran in the real game in the second PC test | Our native code was installed and loaded in the Steam game on a Windows PC and wrote its log (2026-12-13). Every start with Relight's changes applied then crashed, so nothing it changes has been seen working. Where a row names a log line (`memfix applied 4/4`, `gate reached`), that much was seen. |
| No - code reading only | We read upstream's source code ourselves and did not run it. |

As of 2026-12-14 the only rows that say "Yes" are about files we inspected without running them (the pinned
graphics fix's fingerprint and export list, the game's own video library's exports). The second PC test
(2026-12-13) added what the real Steam exe and game files hold (rows marked "Seen in the real ...") and a
few log lines from the real game: the start gate was reached, the four crash guards' bytes matched
(`memfix applied 4/4`) and the graphics fix installed its 28 hooks. Every start with Relight's changes
applied crashed, so no change has been seen working. The crash dumps of those starts (rows marked "Seen in
the real game's crash dumps") showed why: how Steam's wrapper unpacks the code (chapter 3) and where Intel's
driver crashed (chapter 6). When a later test verifies a fact, its row is updated in the same commit.

### How much weight to give upstream

Two things are worth knowing before you read on:

1. Much of KMRP's reverse-engineering documentation was produced with AI assistance, and most of it was
   confirmed on one PC only (an NVIDIA RTX 3080 at 3440x1440). Chapter 8 explains what that means.
2. Our exact targets are the least tested ones upstream: Intel graphics, and both of our screen shapes,
   16:9 (1600x900, 1920x1080, 2560x1440, 3840x2160) and 16:10 (1680x1050, 1920x1200, 2560x1600). Upstream calibrated its layouts on one 21:9 screen. Where upstream says "not tested", this series repeats it plainly.

This is why Relight treats every address as a claim to be checked at run time, never as a fact (chapter 5).
