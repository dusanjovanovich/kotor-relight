# 8. How the game was reverse engineered

Every address in this series was found by someone looking at a finished program with no source code. That
work is called reverse engineering. Knowing how it is done tells you how much to trust its results.

We have done no reverse engineering of the game ourselves. The nearest we came was in two places:

- On 2026-12-14 we read the crash dumps of the second PC test: where each crash happened, the memory pages'
  protections, the threads' stacks (chapters 3 and 6).
- For 1.0.0 we compared the game's code in those dumps with the bytes Relight expects at each of its patch
  sites, and the game's own HUD layout files with Relight's HUD rule (chapters 7 and 10).

This chapter describes how others did it, how much of it is proven, and what Relight does about the
difference.

## The tools

| Tool kind | What it does | Named in upstream's notes |
|-----------|--------------|---------------------------|
| **Disassembler** | Turns the bytes of `.text` into readable instructions, one line each (chapter 5 showed examples). Exact, but low-level. | capstone, llvm-objdump |
| **Decompiler** | Goes a step further and guesses C-like code from the instructions. Much easier to read, and only an approximation. | Ghidra |
| **Debugger** | Runs the real program under control: stop at a chosen address, look at memory and registers, continue. | x32dbg |
| Byte comparison | Lists every byte that differs between two files or between a file and memory. | upstream's own scripts |

A disassembler or decompiler reads the file without running it ("static"). A debugger watches the program
run ("dynamic"). Static reading tells you what the code can do. Only dynamic observation tells you what it
did.

## The method in general

```
   swkotor.exe (bytes, no names, no comments)
        │
        ▼ 1. disassemble / decompile
   thousands of unnamed functions:  FUN_005F0C60, FUN_005F0CE0, ...
        │
        ▼ 2. find a foothold
   ┌─────────────────────────┬──────────────────────────┬──────────────────────────────┐
   │ strings                 │ constants                │ imports                      │
   │ which code uses the     │ where do 800 and 600, or │ which code calls the Windows │
   │ text "Width" or         │ 640 and 480, appear as   │ function that lists display  │
   │ "GL_ATI_fragment_       │ numbers in instructions? │ modes, or the video library? │
   │ shader"?                │                          │                              │
   └────────────┬────────────┴─────────────┬────────────┴───────────────┬──────────────┘
                └──────────────────────────┼────────────────────────────┘
                                           ▼ 3. read the code around it, follow who calls whom
   a hypothesis: "this function validates the resolution"
        │
        ▼ 4. give it a name, write it down, with the address and the bytes
        │
        ▼ 5. test: change it (in a copy), or stop there in a debugger, and see what the game does
   a confirmed fact - or a corrected hypothesis
```

The footholds in more detail:

| Technique | Why it works | Example from this game |
|-----------|--------------|------------------------|
| Strings | Text the program uses is stored readably in `.rdata`. The code that refers to it is nearly always the code that deals with that topic. | The settings reader refers to `Width` and `Height`; the renderer set-up refers to extension names such as `GL_ATI_fragment_shader`. |
| Constants | Unusual numbers stand out. 800 next to 600, or 640 next to 480, is rarely a coincidence. | The validator's `cmp eax, 800`; the 640 and 480 in the menu centring routines. |
| Imports | Calls to Windows or library functions go through named slots (chapter 4), so they are easy to list. | The resolution list is filled from the Windows function that lists display modes (slot `0x0073D3E4`). |
| Naming | Each understood function gets a name, which makes its callers easier to understand, and so on. | Upstream's names (`CSWGuiManager::SetSize` and the like) come from a shared Ghidra project archive with about 24,000 named functions. |
| Comparing builds | Two versions of a file that differ in a known way show exactly which bytes carry the difference. | KMRP's inventory of every byte that differs between the clean exe and its reference build; the comparison of decrypted Steam code with the CD build (below). |
| Watching at run time | Stop at a function and read real values. | Font measurements read at a breakpoint in the text-drawing function; the time at which Steam's code becomes readable; which memory ranges are free. |

Short patterns are a trap. Upstream records a community helper that searched for the six bytes
`00 00 C7 44 24 10` to find one movie site. That sequence occurs 250 times in the exe, and its first match
is in unrelated code. This is why a patch site is identified by a fixed address plus the full expected
bytes, never by a short pattern alone.

## Earlier community patches as maps

Nobody started from zero. Each generation of tools published where it writes, and the next generation read
that.

| Earlier work | What it gave later projects |
|--------------|-----------------------------|
| UniWS (2006; Wogg, Mird-OC, Arcus) | The validator and the HUD selector, as byte signatures |
| High Resolution Menus (ndix UR, GPL-3) | The ten places where 640 and 480 are written into the menu and map code |
| A 2016 guide for movie resolution | The byte sequences of the movie mode pairs |
| KotorUniResPatch (J0-o) | Font and list-row scaling sites |
| Synchro's area-map research | The two map tile-size constants and their ratio |
| KOTOR Patch Manager's patches (Lane Dibello, VexFlint and others) | The memory-safety sites; the hook table format |
| The shared Ghidra archive | Function names and structure for the whole engine |

KMRP's notes say its authors checked such borrowed addresses against their own copy of the clean exe before
using them. That is the right habit, and it is the one Relight copies.

## How the specific findings were made

| Finding | How upstream says it was established | Strength |
|---------|--------------------------------------|----------|
| The validator, its five sizes, the 800x600 fallbacks | Decompiled from the Ghidra archive; bytes read with a disassembler from the clean exe; consistent with UniWS's old signature | Static, two independent sources |
| What the game rebuilds on a size change | Decompiled only. Upstream states that nothing in those sections was traced in a running game | Static only |
| The 640/480 constants | From High Resolution Menus' offsets, re-checked by disassembly; their effect seen in play at 3440x1440 | Static plus play on one PC |
| Movies: the mode pairs and the width-only scaling | Disassembly. An earlier version of the note claimed the scaling kept the picture's shape; that was wrong and was corrected on 2026-09-06 after reading the instructions again | Static; corrected once; playback confirmed later by a user report |
| Font size comes from the TXI numbers | Breakpoint in the running game, plus an experiment (a font image four times larger with unchanged numbers drew at the same size) | Dynamic |
| Steam's decrypted code equals CD 1.03 | Memory of a running Steam game compared with the clean file | Dynamic, measured |
| Steam timing (332 ms and so on) | Measured from outside the process, a few runs, one PC | Dynamic, small sample |
| The Intel lighting problem and its fix | Synchro's own research, published with its source | External project |
| The hardware-mipmap side effect | Timing samples in a running game on NVIDIA | Dynamic, one vendor |

## One address set for two builds

The Steam exe's code is encrypted on disk, so it cannot be disassembled from the file at all. Upstream read
the code out of a running Steam game after the wrapper had decrypted it (chapter 3) and compared it with the
clean CD 1.03 file: all 3,387,856 bytes of `.text` were identical.

This is what makes the whole project practical. All the reverse engineering was done on the clean exe,
where tools work normally, and every address carries over unchanged to the Steam game in memory.

## How much of this is proven

Three things about upstream's documentation should be said plainly.

1. **Much of it was produced with AI assistance.** By its own account, the reverse-engineering notes were
   largely written by AI coding agents working the debugger and disassembler under the author's direction.
   Such a tool can read the code correctly and still draw a wrong conclusion with complete confidence. The
   notes keep visible corrections where that happened; the movie-scaling note above is one.
2. **Little was confirmed in play, and on one PC.** Play-tests were done by one person on one machine: an
   NVIDIA RTX 3080 at 3440x1440. The Steam version was checked only in menus and character creation, at
   1920x1080. Intel and AMD were not tested. 3840x2160 was not tested in the game. Upstream's own audits of
   December 2026 say that for most of the fixes in them nothing was built, run or tried in the game.
3. **The documentation is unusually honest about it.** Upstream follows a written standard: measured claims
   only, every site in a table, corrections kept visible, anything untested labelled untested. That is why we
   can tell which statements are strong and which are not.

Our own contribution, before the PC tests, was reading. Our code review checked upstream's hook tables and
generated machine code by hand and found them consistent with each other. But the game's exe was not
available to it, so it compared not one address or original byte with the real program. That came later,
with the crash dumps (below).

## How Relight treats every address

An address from a document is a claim. Relight plans to move each claim up a ladder, and to record where
on the ladder it stands.

```
   level 0  CLAIMED      written in an upstream document or hook table
      │
      ▼     second independent source agrees (another project's table, an old patch tool)
   level 1  CROSS-CHECKED
      │
      ▼     the expected original bytes are found at that address in the real, decrypted game,
            on a real PC (this is also the guard that runs at every start)
   level 2  BYTES MATCH
      │
      ▼     the change is applied and its effect is seen in the game, on named hardware
   level 3  SEEN WORKING
```

| Rule | Meaning | Planned for |
|------|---------|-------------|
| Byte-guarded | No site is written unless every expected original byte is there (chapter 5). A wrong address therefore cannot corrupt the game; at worst the mod declines to apply. On Steam the bytes alone are not enough: the wrapper still writes over code that already looks right (seen in the real game's crash dumps, 2026-12-14; chapter 3), so the site's page must also be executable, and the loader normally waits for the start gate | Since 0.1.0; the page rule since 1.0.0-rc.7 |
| Verified against the binary before use | Before a site ships in a release, its bytes are confirmed against the real game on a real PC, not only against documents. | Every release |
| Recorded with provenance | Each site in Relight's tables carries where it came from (file path or project), its level on the ladder, and the date and hardware of any test. | Since 0.1.0 |
| Synthetic tests are labelled as such | Our test exe is a made-up file with the documented bytes at the documented places. Passing tests prove our code does what the documents say, not that the documents are right. | From the start |

As of version 1.0.0 every site Relight can patch is at level 2. The four crash-guard sites got there in the
second test on a real Windows PC (2026-12-13), when the loader found their expected original bytes in the
real, decrypted game (`memfix applied 4/4`). We compared the others on the development machine with the
game's code as that PC's crash dumps hold it. All 33 sites hold exactly the bytes Relight expects: the crash
guards' 4, widescreen's 1, the HUD pinning's 10 together with the then dormant interface scaler's hooks and
numbers, that scaler's 16 rows, the line-breaker guard's 1 and the save fix's 1. Loaders 12 and 13,
without the scaler, patch 8 of them. The graphics fix's own check found its 28 sites as it expects them.

Level 3 means seen working on named hardware. Our named hardware is one laptop with Intel Arc graphics and
Intel driver 32.0.101.8991, and on 2026-12-14 three things reached level 3 there: the widescreen site at four
sizes, the HUD pinning's two hooks (version 1.0.0-rc.9), and the graphics fix with its lighting. The save
fix's site followed with 1.1.0-rc.1 (2026-12-16), in observe and in on, on the same PC. The crash guards
went in on every start there without harm. But the crashes they guard against are rare, and nobody has seen
one prevented. Nothing on any other hardware is at level 3.

The second test itself reached no level 3, because every start with Relight's changes applied crashed. The
crash dumps showed why. The crash guards were written while Steam was still unpacking the code: a timing bug
in Relight's loader (chapter 3), not a wrong address. And Intel's OpenGL driver crashed inside the graphics
fix (chapter 6). 1.0.0-rc.7 fixed the first and 1.0.0-rc.8 worked around the second; with 1.0.0-rc.8 no
start crashed.

## The legal and ethical frame

This is the project's position, not legal advice.

| Principle | What it means in practice |
|-----------|---------------------------|
| You must own the game | Relight is useless without a legitimately installed Steam copy. |
| Purpose: interoperability | The aim is to make a purchased program work correctly on current hardware and screens. |
| No game files redistributed | The repository and releases contain no game exe, art, text or data. Tests use synthetic files. The only game-derived material is the short runs of expected bytes used as guards (a few bytes per site) and the addresses themselves. |
| No DRM removal | The exe is never altered, decrypted to disk, or replaced. SteamStub is not stripped or bypassed; the loader waits until it has finished its normal work. The game still needs Steam to start. |
| No cracked exe | Relight does not use, ship or point to the "editable" exe (chapter 3). |
| Terms of service | The Steam Subscriber Agreement restricts modifying software obtained through Steam. In-memory mods for single-player games are common, but each user decides for themselves. KOTOR has no online play that a mod could affect. |
| Licences | Relight derives from KMRP (GPL-3.0) and is GPL-3.0 itself, with source. Components by others keep their own licences and notices (KPM: MIT; K1 Modern Driver Compatibility: MPL-2.0, bundled unmodified). Material without a clear licence is left out. |
| Credit | Everyone whose work this builds on is named: RaymanGT, Lane Dibello and KPM's contributors, VexFlint, Synchro, ndix UR, and the authors of the earlier tools. Now that the repository is public, each of them gets a short note about Relight. |
| Not affiliated | Relight is unofficial and not connected with BioWare, LucasArts, Lucasfilm, Disney, Aspyr or Valve. |

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| Tools used upstream: Ghidra archive ("Lane-reference", about 24,000 functions, kept outside the repository), x32dbg, capstone, llvm-objdump | KMRP: `reverse-engineering/resolution-switch.md` ("How this was read"), `reverse-engineering/exe-patching.md` (rules 4 and 5), `reverse-engineering/movies.md`; our review of upstream's notes | No - from upstream docs |
| Resolution list filled through import slot `0x0073D3E4` | KMRP: `reverse-engineering/resolution-switch.md` (section 1) | No - from upstream docs |
| Short signature matches 250 times | KMRP: `reverse-engineering/movies.md` ("Rejected community-patcher signature") | No - from upstream docs |
| Earlier works and what each contributed | KMRP: `reverse-engineering/font.md` ("Scope"), `docs/third-party-driver-compat.md` (section 9), `reverse-engineering/movies.md`; our research notes | No - from upstream docs |
| Size-change sections not traced in a running game | KMRP: `reverse-engineering/resolution-switch.md` ("How this was read") | No - upstream says untested |
| The movie-scaling correction of 2026-09-06 | KMRP: `reverse-engineering/movies.md` ("Correction, 2026-09-06") | No - from upstream docs |
| Font numbers confirmed at a breakpoint and by experiment | KMRP: `reverse-engineering/font.md`, `reverse-engineering/font-atlases.md` | No - from upstream docs |
| Decrypted Steam `.text` equals CD 1.03 | KMRP: `docs/kpm-edition.md` (sections 4 and 7) | No - from upstream docs |
| RE notes tested on one PC (RTX 3080, 3440x1440); visible corrections in them | Our review of upstream's notes (test records and corrections throughout its docs) | No - our reading of upstream |
| Steam checked only in menus and character creation; Intel/AMD and 4K untested | KMRP: `docs/kpm-edition.md` (section 7), `docs/third-party-driver-compat.md` (section 5), `docs/universal-resolution-math.md` | No - upstream says untested |
| Audits: "nothing was built, run, or tried in the game" | KMRP: `docs/audit-2026-12-findings.md`, `docs/crash-audit-2026-12.md` | No - from upstream docs |
| Upstream's documentation standard | KMRP: `docs/documentation-standard.md` (referenced at the top of each note) | No - from upstream docs |
| Our code review had no exe; no address was checked against the binary | Our code review's notes | (statement about our own work) |
| Licences of the components | KMRP: `THIRD_PARTY_NOTICES.md`, `LICENSE`; our review of KMRP's licences | No - from upstream docs |
| The provenance ladder and the rules | Relight plan | Not built yet |

Previous: [7. Widescreen](07-widescreen.md) |
Next: [9. What Relight changes on your PC](09-what-relight-changes-on-your-pc.md)
