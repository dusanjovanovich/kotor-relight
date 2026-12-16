# 3. Steam's wrapper

Status: written 2026-12-12, the start gate added the same day (version 0.2.0), status brought up to date for
version 1.0.0, with what the crash dumps showed about Steam's unpacking. The timings quoted here were measured
upstream (KMRP), on one PC; we have not timed anything on the Steam exe ourselves. In the second test on a real
Windows PC (version 1.0.0-rc.5, 2026-12-13) Relight's loader ran in the Steam game and **the start gate was
reached**; the file's headers and import table were read there too (chapter 2). But every start with
Relight's changes applied crashed, with widescreen and without. The starts without widescreen crashed because
of this chapter's subject: the loader wrote to the code while Steam was still unpacking it
([below](#what-the-crash-dumps-showed-about-the-unpacking)). The widescreen starts crashed in Intel's
graphics driver (chapter 6). Fixes for both are in 1.0.0-rc.7 and 1.0.0-rc.8. In the third test (version
1.0.0-rc.8, 2026-12-14) the start gate was reached and the crash guards went in on every start, and no start
crashed (seen on the real PC, 2026-12-14;
[known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).

The Steam copy of `swkotor.exe` is not the plain program. It is the program inside a protective shell. This
one fact decides Relight's whole design: it is why the exe cannot be edited on disk, why the mod must work
in memory, and why the mod's most difficult problem is a matter of a few hundred milliseconds.

## What a DRM wrapper is

**DRM** (digital rights management) is software that tries to make sure a program only runs for someone who
bought it. A **DRM wrapper** is DRM added to a finished exe from the outside: the publisher takes the
finished program, encrypts its code, and bolts a small extra program (a "stub") onto the file. When you
start the exe, the stub runs first, checks with the store that you may play, decrypts the real code in
memory, and hands over to it.

Steam's wrapper is called **SteamStub**. What upstream measured on KOTOR:

| Property | Clean exe (CD 1.03 / GOG) | Steam exe |
|----------|---------------------------|-----------|
| File size | 4,042,752 bytes | 4,395,008 bytes |
| Sections | four | five; the fifth is named `.bind` and belongs to the stub |
| Image size in memory | `0x46D000` | `0x4C3000` |
| Code (`.text`) on disk | readable machine code | encrypted; a disassembler sees no functions in it |
| Code in memory, once running | - | byte for byte the CD 1.03 code: all 3,387,856 bytes of `.text` |
| Other differences in memory | - | only the `.bind` section and the letter case of eight DLL names in the import table |

The last two rows are the good news. Once the stub has done its work, the program in memory is the same
program as the clean 1.03 build, at the same addresses. One set of addresses serves both (chapter 8).

```
   Steam's swkotor.exe on disk                         in memory, shortly after start
  ┌───────────────────────────────┐                   ┌───────────────────────────────┐
  │ headers                       │                   │ headers                       │
  ├───────────────────────────────┤                   ├───────────────────────────────┤
  │ .text    ###################  │   the stub        │ .text    the real code,       │
  │          ## encrypted ######  │   decrypts  ───►  │          identical to the     │
  │          ###################  │   in memory       │          clean 1.03 build     │
  ├───────────────────────────────┤                   ├───────────────────────────────┤
  │ .rdata   readable             │                   │ .rdata                        │
  │ (other sections)              │                   │ (other sections)              │
  ├───────────────────────────────┤                   ├───────────────────────────────┤
  │ .bind    SteamStub: checks    │ ◄── this part     │ .bind    (its work is done)   │
  │          the file, asks Steam,│     runs first    │                               │
  │          decrypts             │                   │                               │
  └───────────────────────────────┘                   └───────────────────────────────┘
```

## Why editing the Steam exe on disk does not work

There are two separate reasons, and either one is enough.

1. **The code is not there to edit.** In the file, `.text` is encrypted. The validator's fifteen bytes from
   chapter 2 do not appear anywhere in Steam's file. A patch tool has nothing to find.
2. **The stub refuses a changed file.** Upstream tested the smallest change there is: setting the one Large
   Address Aware bit in the header (chapter 2), at the correct place for Steam's layout. The game would not
   start and showed "Application load error 3:0000065432" (measured upstream on 2026-09-28).

So on Steam, mod kind 3 from chapter 1 (exe patch on disk) is closed.

## What the community did instead, and why Relight does not

For years the community's answer was: do not use Steam's exe. Replace it with a different `swkotor.exe` that
has no wrapper, then patch that one on disk. The replacement in common use is the "KOTOR Editable
Executable" from the modding site DeadlyStream (file 1320, published 2018-07-24, several hundred thousand
downloads).

Our research on that file:

| Finding | Detail |
|---------|--------|
| What it is | A no-CD crack of the CD 1.03 release. DeadlyStream's page says it was "originally produced by FairLight" and that the site offers no technical support for it. |
| How it relates to a legitimate file | Byte-identical to the GOG release's exe except 16 bytes of leftover text in unused header space. |
| Terms | The Steam Subscriber Agreement restricts modifying software obtained through Steam. Community guides themselves describe the file as "technically a pirated exe". |
| Practical side effects | Guides say to start it directly, not through Steam. Steam Cloud save syncing then does not happen. One report of the Steam overlay crashing it. |
| The clean alternative | Buying the game again on GOG gives a wrapper-free 1.03 exe legitimately. It costs a second purchase and is not the Steam version. |

A second route sometimes mentioned is a tool that strips SteamStub from the exe (Steamless). That is removal
of DRM. KMRP refuses it, and so does Relight.

Relight's position:

- It installs on the unmodified Steam exe only, and never replaces or edits it.
- It does not ship, download, link to, or ask for any other exe.
- It does not remove or bypass the wrapper. It waits until the wrapper has finished its own normal work,
  and then changes the running program, the same way mods for many other games do.

This keeps the owner's game a normal Steam game: started with Play, synced with Steam Cloud, repairable by
Steam.

## What "Verify integrity of game files" does

Steam keeps a list of every file a game should have, with a fingerprint for each. The menu item "Verify
integrity of game files" compares the game folder with that list and downloads again whatever is missing or
different.

| File | Effect of Verify integrity |
|------|----------------------------|
| `swkotor.exe` | Restored to Steam's original if it was changed or replaced. This is the community's standard undo for an exe swap. |
| `binkw32.dll` | Restored to the original. For an in-memory mod that uses the proxy technique (chapter 4), this switches the mod off: the game runs unmodified. |
| Files Steam does not know (added by a mod) | Left where they are, per upstream's description of its own install: after a verify, the renamed original `binkw32Hooked.dll` is still there as a now-duplicate file. |

Upstream describes this from the design ("by its design replaces `binkw32.dll`") and lists Steam's verify
among the things it has not actually run. Chapter 9 explains what Relight does about it: it detects the
state, says so, and `relight install` puts the loader back.

## The timing consequence

Here is the cost of working in memory on Steam. A patch can only be written to code that is readable, and
on Steam the code is readable only after the stub has decrypted it. The game then starts running at once.

Upstream's measurements, all on one PC:

| Event | Time after the process starts |
|-------|-------------------------------|
| Code readable (decrypted) | about 332 ms |
| The game's window exists | about 20 ms after that |
| KMRP's patch applied, various runs | 457 ms, 501 ms, 913 ms; the overall range in our notes is about 0.45 to 1.2 s |
| The same patch on the clean exe (no wrapper) | applied before any game code runs |

The patcher does not know when decryption will finish. Upstream's loader (KPM) looks every 15 ms, for up to
30 seconds, to see whether the bytes at its patch sites have become the expected ones. If they never do, it
gives up and the game runs unpatched.

```
  time ─────────────────────────────────────────────────────────────────────────────────────────►
  0 ms                      ~332 ms    ~352 ms              ~450 .. 1200 ms
   │                           │          │                        │
   │  SteamStub checks and     │ code is  │ window                 │ patch lands
   │  decrypts                 │ readable │ exists                 │ (measured upstream)
   ├───────────────────────────┼──────────┴────────────────────────┼─────────────────────────────
   │  code unreadable:         │   the game is already running:    │  patched from here on
   │  nothing can be patched   │   reads swkotor.ini, checks the   │
   │  (patcher polls, 15 ms)   │   screen size, creates the window │
   │                           │   and the graphics context        │
   └───────────────────────────┴───────────────────────────────────┴─────────────────────────────
                               ◄──────── the race window ─────────►
```

The exact order of the game's own start-up steps inside the race window is not established. What is
established is that the patch can land after the window exists (upstream logged both "before its window" and
"after its window" on Steam).

## What the crash dumps showed about the unpacking

Seen in the real game's crash dumps (2026-12-14). In the second PC test, every start with the crash guards on
and widescreen off closed about one second in. Windows wrote full crash dumps of those starts. They show how
Steam's wrapper unpacks the code, which upstream's timings do not:

| What | Seen in the dumps |
|------|-------------------|
| Where the unpacker runs | From memory the wrapper allocated for itself (private memory, not part of any file). The write that crashed came from there |
| The code pages while it unpacks | Writable and not executable: the whole code section |
| A last pass | It writes again over pages that already hold the original code. So "the bytes look right" does not yet mean "Steam has finished" |
| Afterwards | The code pages are read-and-execute: in the dumps of the running game, the whole code section is |

```
   Steam's unpacker, running from its own private memory
   ───────────────────────────────────────────────────────────────┬────────────────────────────────►
   code pages: writable, not executable                           │ read-and-execute
   bytes:      encrypted ──► original code ──► last pass over it  │ the game's own code runs
                                  ▲                               │      ▲
            before rc.7, patched here: the bytes looked right     │      rc.7 patches here: at the
                    (no gate without widescreen)                  │      game's first call (the gate)
```

What went wrong was Relight's. Up to 1.0.0-rc.6 the start gate was set only for widescreen. Without it, the
loader patched the crash guards as soon as their four places held the expected code, and that already happened
during Steam's last pass. After writing, the loader set each page to read-and-execute (its rule then: a page
that was not executable became read-and-execute). Steam's next write to that page was refused by Windows, and
the game crashed. In the dump the whole code section was still writable, except exactly the three pages the
crash guards had patched. The game's own runtime turned the crash into an orderly close, so the loader's log
ended with an ordinary `exit` (chapter 5 has what the crash guard makes of such a close since 1.0.0-rc.7).

What the loader does since 1.0.0-rc.7 (seen on the real PC, 2026-12-14, version 1.0.0-rc.8: the gate reached
and the crash guards in on every start, no crash):

- The start gate (below) is set on every start that changes anything, not only for widescreen. The crash
  guards go in at the gate, when the game's own code has started, so Steam has finished.
- A page is patched only when it is executable. The expected bytes alone are not enough.
- After a write each page gets its own old protection back, page by page: a page that was writable stays
  writable, so Steam can go on writing it.
- Without widescreen nothing needs an early start, so a start that does not reach the gate waits for the
  game's first call (at most ten seconds) instead of patching when the bytes look right.

## Why this race is the main design problem for widescreen

Some fixes only work if they are in place before the game does a particular thing once, at start:

| Fix | Must be in place before | If it arrives late |
|-----|-------------------------|--------------------|
| Accepting a widescreen size (chapter 7) | the game reads `Width` and `Height` from `swkotor.ini` and validates them | the size is rejected and the game runs at 800x600 for that whole session |
| The graphics capability answers (chapter 6) | the game sets up its renderer and asks the driver what it supports | the renderer can be initialised on the degraded path (Synchro's fix reports in its own log whether it made it) |
| Telling Windows the game handles screen scaling itself | the window is created | the picture can be scaled twice on a display set to 125% or 150% (Relight sets this with a registry flag at install, so it does not depend on timing) |

Upstream's own statement is cautious: every screen it checked on Steam was built after the patch applied,
"a change the game reads in its first ~450 ms would be missed, and none has been found". But upstream tested
Steam only in menus and character creation, at 1920x1080, on one PC. Our own review of the upstream code
(the bug hunt, item A5) found that its start-up steps assume they run before the game reads its settings,
which on Steam is not guaranteed, and that a late or failed apply can leave the game silently unpatched or
half-configured.

A slower disk, a slower processor, or an antivirus scan at start can all move the events in the diagram. So
Relight treats the race as a design problem, not as a rare accident. Nobody has measured whether "poll until
the code is readable" lands before or after the game reads its settings. Relight does not bet on it.

## Relight's answer: the start gate

The idea: do not race the game. Make the game wait, at a known point, by an ordinary function call.

Every Windows program reaches the operating system through its **import table** (chapter 4): a list of
slots, one per Windows function it uses, each holding the address of that function. The import table is not
part of the encrypted code. And a program built with the compiler of that era calls a few Windows functions
as the very first thing its own code does: asking for the Windows version, the start-up information, the
command line.

So, on every start that changes anything in the game (since 1.0.0-rc.7; before, only when widescreen was
switched on):

1. Relight's loader is loaded by Windows before Steam's wrapper has started (chapter 4). In that first moment it
   looks up four of those early functions in the game's import table, by name: `GetVersion`, `GetVersionExA`,
   `GetStartupInfoA`, `GetCommandLineA`. For each one the exe really imports, it saves what the slot holds and
   points the slot at a small wrapper of its own. The real Steam game imports three of them; it does not import
   `GetVersion`, so that name finds no slot there and is kept for other builds. It never touches the functions
   Steam's wrapper itself needs.
2. Steam's wrapper runs, checks, decrypts. If the wrapper calls one of those functions, the call comes from
   the `.bind` section (or from the private memory its unpacker runs in, above), not from the game's code
   section. The loader's wrapper sees that and passes it straight through.
3. The game's own code starts. Its first call to one of them comes from the game's code section. That
   call is **held**. First the slots are put back exactly as they were.
4. While the game's only thread waits inside that call, the loader's own thread does all the work: checks
   the original bytes, applies the crash guards and, if asked, the widescreen change (chapter 5), writes the
   log.
5. The loader's thread says "done", the held call goes on to the real Windows function, and the game
   continues. It has not read its settings yet.

```
  0 ms                                  ~332 ms (upstream's figure)
   │                                       │
   │ Windows loads binkw32.dll (ours):     │ the game's own code starts
   │ three import slots now point at       │   └─ first act: call GetVersionExA / GetCommandLineA ...
   │ our wrappers                          │             │
   │                                       │             ▼
   │ SteamStub runs from ".bind"           │      ┌──────────────┐   loader's thread:
   │   its calls ──► wrapper ──► straight  │      │  THE GATE    │   check bytes ─► crash guards
   │                 through               │      │  call held,  │   ─► widescreen ─► log
   │                                       │      │  slots put   │        │
   │                                       │      │  back        │ ◄──────┘ "done"
   │                                       │      └──────┬───────┘
   │                                       │             ▼
   │                                       │   the real function runs; the game goes on,
   │                                       │   reads swkotor.ini, checks the size: accepted
```

The hold is normally a few milliseconds. It can never be longer than about three seconds: after that the
call goes through whatever the loader's thread is doing. Nothing is suspended from outside and no thread is
paused by force; the game simply sits inside a function call a little longer than usual. That is also why
Relight needs no thread pausing (chapter 5).

What if the gate is never reached? Then the loader's thread watches the code itself. A place counts as
ready only when it holds the expected code **and** its page is executable, so Steam has finished with it
(above). With widescreen on, if 250 ms pass after that with no gate, it applies the crash guards (the graphics
fix is loaded either way), and writes `wide not applied: too late, the game had already started`. It does
**not** apply widescreen late: that would do nothing for this session and would only open the game's
untested in-game resolution switching. `relight status` and `relight verify` show the line.

Without widescreen the loader does not give up on the gate that soon: it waits for the game's first call, or
at most ten seconds, because looking ready is not proof that Steam has finished. After that wait the crash
guards go in only on executable pages; otherwise the log says `memfix not applied: ... Steam was still
unwrapping the game's code`.

`gate reached` in the log also proves that the game's own code ran. The crash guard relies on that (chapter
5): a start that closes within ten seconds counts as a crash only past the gate. Started directly, the first
process is often Steam's wrapper handing the start on to Steam, and it closes before the gate.

Two things this rests on were open until the second PC test (2026-12-13), and both are now answered:

- Which of the four functions the real `swkotor.exe` imports by name: `GetVersionExA`, `GetStartupInfoA`
  and `GetCommandLineA`. `GetVersion` is not imported, which is harmless, because the gate needs only one
  (seen in the real Steam file, 2026-12-13). `relight status --json` lists them (`exe.startCalls`). Had it
  imported none, the gate could not be set, widescreen would always be "too late", and `relight install`
  would warn about it.
- That Steam's wrapper leaves the import table alone: the loader's log said `gate reached` in the real
  game. Had the wrapper rewritten the slots, the gate would never have been reached, and the result would
  again have been "too late", not a broken game.

The technique is not new. Ultimate ASI Loader, a widely used mod loader, starts its plugins the same way:
on the first call from the game's own code to an early Windows function, ignoring calls that come from a
protection wrapper. Relight's version is much smaller and does one thing.

The gate is built, its parts are unit-tested on the build machine, and a stand-in game that starts the way
Steam's does (an entry point in `.bind`, then the "game's" first call) is built to exercise it; since
1.0.0-rc.7 it can also keep the patched pages writable and not executable while a last pass rewrites them, as
Steam's wrapper does. That stand-in ran on the real PC in the self-test kit (five PASS with 1.0.0-rc.9); the
larger suite of scenarios around it, `eng/loader-run.ps1`, passed in CI on GitHub's Windows machine on 2026-12-15. In the second PC
test the gate was reached on the real game in the widescreen starts, which then crashed in Intel's graphics
driver (chapter 6); the starts without widescreen had no gate and crashed as described above. In the third
test (1.0.0-rc.8) the gate was reached on every start, with widescreen and without, and no start crashed (seen
on the real PC, 2026-12-14). A direct start of `swkotor.exe` without Steam running was tried on the same PC with 1.1.0-rc.1 (2026-12-16, the owner's report: it works).

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| Steam exe: 4,395,008 bytes, five sections, fifth `.bind`, image size `0x4C3000` | KMRP: `docs/kpm-edition.md` (section 4); KPM `GameDetector.cs` | Seen in the real Steam file (2026-12-13): five sections, the fifth `.bind`, the entry point inside it (the size through the fingerprint) |
| Steam `.text` is encrypted on disk; a disassembler sees no procedures | KMRP: `docs/kpm-edition.md` (section 4); KMRP `reverse-engineering/` notes | Seen in the real Steam file (2026-12-13): `.text` has the high entropy of encrypted data |
| Decrypted `.text` equals CD 1.03 byte for byte (3,387,856 bytes); only `.bind` and the case of eight DLL names differ | KMRP: `docs/kpm-edition.md` (sections 4 and 7), read from a running game upstream on 2026-09-28 | No - from upstream docs. Seen in the real Steam file (2026-12-13): `.text` is `0x33B1D0` = 3,387,856 bytes, and 8 of the 11 DLL names are in capitals |
| Any on-disk change gives "Application load error 3:0000065432" | KMRP: `docs/kpm-edition.md` (sections 5 and 8) | No - from upstream docs |
| The editable exe: origin, download page, relation to GOG | DeadlyStream file 1320; KMRP: `reverse-engineering/binary-inventory.md`; research archive (F1) | No - from upstream docs |
| Steam Subscriber Agreement wording; community's own description | Research archive (F1) | No - from upstream docs |
| KMRP refuses to strip SteamStub | KMRP: `docs/kpm-edition.md` (section 9) | No - from upstream docs |
| Verify integrity restores `binkw32.dll` and leaves `binkw32Hooked.dll` | KMRP: `docs/kpm-edition.md` (section 1a) | No - upstream says untested ("not verified: Steam's verify integrity") |
| Decrypted at about 332 ms; window 20 ms later; applied at 457, 501, 913 ms | KMRP: `docs/kpm-edition.md` (sections 1a, 4, 7) | No - from upstream docs (one PC) |
| Loader polls every 15 ms for up to 30 s, then leaves the game unpatched | KMRP: `docs/kpm-edition.md` (section 4), `docs/audit-2026-12-findings.md` | No - from upstream docs |
| Steam tested upstream only in menus and character creation at 1920x1080 | KMRP: `docs/kpm-edition.md` (section 7, "Not verified") | No - from upstream docs |
| Late start-up steps can leave the game half-configured (A5) | Our bug hunt of KMRP `src/controller-native/K1KpmApplier.cpp` (read only, nothing run) | No - code reading only |
| What the game reads first inside the race window | not established | - |
| The start gate: slots swapped at load, calls from `.bind` passed through, first call from the code section held at most about 3 s, 250 ms grace (widescreen only), "too late" instead of a late apply; since 1.0.0-rc.7 set on every start that changes anything | Relight source: `native/loader/loader.c` (`set_gate`, `gate`, `loader_thread`) | Built and inspected; `gate reached` in the real game in the widescreen starts of the second PC test (2026-12-13), which then crashed in Intel's graphics driver (chapter 6). The gate on every start: seen on the real PC (2026-12-14, version 1.0.0-rc.8) |
| Steam's unpacker runs from private memory; the code pages are writable and not executable while it unpacks; it makes a last pass over pages that already hold the original code; afterwards they are read-and-execute | The owner's crash dumps of the second PC test, read on the development Mac (kept outside this repository) | Seen in the real game's crash dumps (2026-12-14) |
| The crash about 1 s in: Steam's unpacker writing to one of the three pages the crash guards had patched, which the loader had set to read-and-execute; every other page of the code section still writable | The same dumps; Relight source of 1.0.0-rc.5 (`native/loader/apply.c`, `loader.c`) | Seen in the real game's crash dumps (2026-12-14) |
| Since 1.0.0-rc.7: patch only executable pages, each page's own protection put back, no early fallback without widescreen | Relight source: `native/loader/apply.c` (`write_code`, `group_is_ready`), `patches.c` (`rl_code_settled`, `rl_protect_after`), `loader.c`; `native/tests/host_tests.c`; the scenario "crash guards without widescreen wait for Steam to finish unwrapping" in `eng/loader-run.ps1` (the stand-in game's `steamrw` mode) | Unit-tested (the two rules, seen to fail with the old rule); built and inspected; the scenario passed in CI on GitHub's Windows machine (2026-12-15, the stand-in game). In the game: seen on the real PC (2026-12-14, version 1.0.0-rc.8), the crash guards in at the gate without widescreen, no crash |
| Finding an import slot by name, safely, in a mapped program | Relight source: `native/loader/imports.c`; `native/tests/host_tests.c` (`test_imports`) | Unit-tested. Checked against the real game's code (the crash dumps): the reader finds the gate's three imported functions in the real game image, and the graphics fix's `GetProcAddress` slot |
| Which of the four functions the real exe imports: `GetVersionExA`, `GetStartupInfoA`, `GetCommandLineA` by name; not `GetVersion` | The owner's Steam exe, read on the PC | Seen in the real Steam file (2026-12-13) |
| SteamStub leaves the game's import table to the Windows loader | Inferred from Steamless's description of the stub header; Ultimate ASI Loader's source (`startup.cpp`) relies on the same | Seen in the real game (2026-12-13): the loader's log said `gate reached` |
| Ultimate ASI Loader starts plugins on the first early kernel32 call from the game's code, skipping calls from `.bind` | Its source, read 2026-12-12 | No - code reading only |

Previous: [2. Inside swkotor.exe](02-inside-swkotor-exe.md) |
Next: [4. Getting code into the game](04-getting-code-into-the-game.md)
