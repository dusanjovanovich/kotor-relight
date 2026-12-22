# 3. Steam's wrapper

The Steam copy of `swkotor.exe` is not the plain program: it is the program inside a protective shell. This one
fact decides Relight's whole design. It is why the exe cannot be edited on disk, why the mod must work in memory,
and why its hardest problem is a matter of a few hundred milliseconds.

The timings here were measured upstream (KMRP), on one PC. We have not timed anything on the Steam exe
ourselves. What we did see is in the crash dumps of the second PC test
([below](#what-the-crash-dumps-showed-about-the-unpacking)).

## What a DRM wrapper is

**DRM** (digital rights management) is software that tries to make sure a program only runs for someone who
bought it. A **DRM wrapper** is DRM added to a finished exe from the outside: the publisher encrypts the
program's code and bolts a small extra program (a "stub") onto the file. When you start the exe, the stub runs
first, checks with the store that you may play, decrypts the real code in memory, and hands over to it.

Steam's wrapper is called **SteamStub**. What upstream measured on KOTOR:

| Property | Clean exe (CD 1.03 / GOG) | Steam exe |
|----------|---------------------------|-----------|
| File size | 4,042,752 bytes | 4,395,008 bytes |
| Sections | four | five; the fifth is named `.bind` and belongs to the stub |
| Image size in memory | `0x46D000` | `0x4C3000` |
| Code (`.text`) on disk | readable machine code | encrypted; a disassembler sees no functions in it |
| Code in memory, once running | - | byte for byte the CD 1.03 code: all 3,387,856 bytes of `.text` |
| Other differences in memory | - | only the `.bind` section and the letter case of eight DLL names in the import table |

The last two rows are the good news. Once the stub has done its work, the program in memory is the clean 1.03
program at the same addresses, so one set of addresses serves both (chapter 8).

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

Two separate reasons, either one enough:

1. **The code is not there to edit.** `.text` is encrypted in the file. The validator's fifteen bytes from
   chapter 2 appear nowhere in Steam's file, so a patch tool has nothing to find.
2. **The stub refuses a changed file.** Upstream tried the smallest change there is, setting the Large Address
   Aware bit (chapter 2) at the right place for Steam's layout. The game would not start and showed
   "Application load error 3:0000065432" (measured upstream on 2026-09-28).

So on Steam, mod kind 3 from chapter 1 (exe patch on disk) is closed.

## What the community did instead, and why Relight does not

For years the community's answer was: do not use Steam's exe. Replace it with a `swkotor.exe` that has no
wrapper, then patch that on disk. The replacement in common use is the "KOTOR Editable Executable" from the
modding site DeadlyStream (file 1320, published 2018-07-24, several hundred thousand downloads).

| Finding | Detail |
|---------|--------|
| What it is | A no-CD crack of the CD 1.03 release, "originally produced by FairLight" per DeadlyStream, which offers no support for it. Byte-identical to the GOG exe except 16 bytes of leftover header text. |
| Terms | The Steam Subscriber Agreement restricts modifying software obtained through Steam. Community guides call the file "technically a pirated exe". |
| Side effects | Guides say to start it directly, not through Steam, so Steam Cloud save syncing does not happen. One report of the Steam overlay crashing it. |
| The clean alternative | Buying the game again on GOG gives a wrapper-free 1.03 exe legitimately: a second purchase, and not the Steam version. |

Another route is a tool that strips SteamStub from the exe (Steamless). That is removal of DRM; KMRP refuses
it, and so does Relight.

Relight's position:

- It installs on the unmodified Steam exe only, and never replaces or edits it.
- It does not ship, download, link to, or ask for any other exe.
- It does not remove or bypass the wrapper. It waits until the wrapper has finished its own normal work, then
  changes the running program, as mods for many other games do.

Your game stays a normal Steam game: started with Play, synced with Steam Cloud, repairable by Steam.

## What "Verify integrity of game files" does

Steam keeps a list of every file a game should have, with a fingerprint for each. "Verify integrity of game
files" compares the game folder with that list and downloads again whatever is missing or different.

| File | Effect of Verify integrity |
|------|----------------------------|
| `swkotor.exe` | Restored to Steam's original if it was changed or replaced: the community's standard undo for an exe swap. |
| `binkw32.dll` | Restored to the original (seen on the test PC, 2026-12-22). For a proxy mod (chapter 4) this switches the mod off: the game runs unmodified. |
| Files Steam does not know (added by a mod) | Left where they are, per upstream's description of its own install: after a verify, the renamed original `binkw32Hooked.dll` is still there as a duplicate. |

Upstream describes this from the design and has not run it. Relight detects the state, says so, and
`relight install` puts the loader back (chapter 9).

## The timing consequence

This is the cost of working in memory on Steam. A patch can only be written to code that is readable, and on
Steam the code is readable only after the stub has decrypted it. The game then starts running at once.

Upstream's measurements, all on one PC:

| Event | Time after the process starts |
|-------|-------------------------------|
| Code readable (decrypted) | about 332 ms |
| The game's window exists | about 20 ms after that |
| KMRP's patch applied, various runs | 457 ms, 501 ms, 913 ms; the overall range in our notes is about 0.45 to 1.2 s |
| The same patch on the clean exe (no wrapper) | applied before any game code runs |

The patcher does not know when decryption will finish. Upstream's loader (KPM) looks every 15 ms, for up to 30
seconds, to see whether its patch sites hold the expected bytes yet. If they never do, it gives up and the game
runs unpatched.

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

The order of the game's own start-up steps inside the race window is not established. What is established is
that the patch can land after the window exists (upstream logged both "before its window" and "after its
window" on Steam).

## What the crash dumps showed about the unpacking

In the second PC test (1.0.0-rc.5, 2026-12-13) every start with the crash guards on and widescreen off closed
about one second in. We read Windows' crash dumps of those starts on 2026-12-14. They show how Steam's wrapper
unpacks the code, which upstream's timings do not:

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

The fault was Relight's. Up to 1.0.0-rc.6 the start gate (below) was set only for widescreen. Without it, the
loader patched the crash guards as soon as their four places held the expected code, which already happened
during Steam's last pass. After writing, it set each page to read-and-execute. Steam's next write to that page
was refused by Windows, and the game crashed. In the dump the whole code section was still writable except
exactly the three pages the crash guards had patched. The game's runtime turned the crash into an orderly
close, so the loader's log ended with an ordinary `exit` (chapter 5 has what the crash guard makes of such a
close).

Since 1.0.0-rc.7 the loader follows four rules, and from the third PC test (1.0.0-rc.8, 2026-12-14) on no start
crashed:

- The start gate is set on every start that changes anything. The crash guards go in at the gate, when the
  game's own code has started, so Steam has finished.
- A page is patched only when it is executable. The expected bytes alone are not enough.
- After a write each page gets its own old protection back: a page that was writable stays writable, so Steam
  can go on writing it.
- Without widescreen nothing needs an early start, so a start that does not reach the gate waits for the game's
  first call (at most ten seconds) instead of patching when the bytes look right.

## Why this race is the main design problem for widescreen

Some fixes only work if they are in place before the game does a particular thing once, at start:

| Fix | Must be in place before | If it arrives late |
|-----|-------------------------|--------------------|
| Accepting a widescreen size (chapter 7) | the game reads `Width` and `Height` from `swkotor.ini` and validates them | the size is rejected and the game runs at 800x600 for that whole session |
| The graphics capability answers (chapter 6) | the game sets up its renderer and asks the driver what it supports | the renderer can be initialised on the degraded path (Synchro's fix reports in its own log whether it made it) |
| Telling Windows the game handles screen scaling itself | the window is created | the picture can be scaled twice on a display set to 125% or 150% (Relight sets this with a registry flag at install, so it does not depend on timing) |

Upstream says "a change the game reads in its first ~450 ms would be missed, and none has been found", but it
tested Steam only in menus and character creation, at 1920x1080, on one PC. Our review of its code found start-up
steps that assume they run before the game reads its settings, which Steam does not guarantee: a late apply can
leave the game silently unpatched or half-configured. A slower disk or processor, or an antivirus scan at start,
can move every event in the diagram, and nobody has measured where the patch lands. So Relight does not bet on
the race.

## Relight's answer: the start gate

Do not race the game. Make it wait, at a known point, inside an ordinary function call.

Every Windows program reaches the operating system through its **import table** (chapter 4): one slot per
Windows function it uses, each holding that function's address. The import table is not part of the encrypted
code. And a program built with the compiler of that era calls a few Windows functions as the very first thing
its own code does: asking for the Windows version, the start-up information, the command line.

So, on every start that changes anything in the game:

1. Windows loads Relight's loader before Steam's wrapper starts (chapter 4). In that first moment it looks up
   four of those early functions in the game's import table, by name: `GetVersion`, `GetVersionExA`,
   `GetStartupInfoA`, `GetCommandLineA`. For each one the exe really imports, it saves what the slot holds and
   points the slot at a small wrapper of its own. The real Steam game imports three of them; `GetVersion` finds
   no slot there and is kept for other builds. It never touches the functions Steam's wrapper itself needs.
2. Steam's wrapper runs, checks, decrypts. If it calls one of those functions, the call comes from `.bind` (or
   from the private memory its unpacker runs in), not from the game's code section, and the loader's wrapper
   passes it straight through.
3. The game's own code starts. Its first call to one of them comes from the game's code section. That call is
   **held**, and first the slots are put back exactly as they were.
4. While the game's only thread waits inside that call, the loader's own thread does all the work: checks the
   original bytes, applies the crash guards and, if asked, the widescreen change (chapter 5), writes the log.
5. The loader's thread says "done", the held call goes on to the real Windows function, and the game continues.
   It has not read its settings yet.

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

The hold is normally a few milliseconds and never longer than about three seconds when the loader's thread does not
answer: after that the call goes through. While that thread is writing its patches the call waits for it to finish,
twelve seconds at most. Nothing is suspended from outside and no thread is paused by force; the game simply sits
inside a function call a little longer than usual. That is also why Relight needs no thread pausing (chapter 5).

**If the gate is never reached**, the loader's thread watches the code itself. A place counts as ready only
when it holds the expected code **and** its page is executable, so Steam has finished with it.

- With widescreen on: if 250 ms pass after that with no gate, it applies the crash guards (the graphics fix is
  loaded either way) and writes `wide not applied: too late, the game had already started`. It does **not**
  apply widescreen late: that would do nothing for this session and would only open the game's untested
  in-game resolution switching. `relight status` and `relight verify` show the line.
- Without widescreen: it waits for the game's first call, at most ten seconds, because looking ready is not
  proof that Steam has finished. After that the crash guards go in only on executable pages; otherwise the log
  says `memfix not applied: ... Steam was still unwrapping the game's code`.

`gate reached` in the log also proves that the game's own code ran. The crash guard relies on that (chapter 5):
a start that closes within ten seconds counts as a crash only past the gate. Started directly, the first
process is often Steam's wrapper handing the start on to Steam, and it closes before the gate.

Two things the gate rests on were answered by the real Steam file and the second PC test (2026-12-13):

- Which of the four functions the real `swkotor.exe` imports by name: `GetVersionExA`, `GetStartupInfoA` and
  `GetCommandLineA`, not `GetVersion`. One is enough. `relight status --json` lists them (`exe.startCalls`).
  Had it imported none, the gate could not be set, widescreen would always be "too late", and
  `relight install` would warn about it.
- That Steam's wrapper leaves the import table alone: the loader's log said `gate reached` in the real game.
  Had the wrapper rewritten the slots, the result would again have been "too late", not a broken game.

The technique is not new. Ultimate ASI Loader, a widely used mod loader, starts its plugins the same way: on the
first call from the game's own code to an early Windows function, ignoring calls from a protection wrapper.
Relight's version is much smaller and does one thing.

The gate is built and unit-tested. CI's stand-in game starts the way Steam's does (an entry point in `.bind`,
then the "game's" first call, and pages kept writable and not executable during a last pass) and runs the gate's
scenarios in `eng/loader-run.ps1`. In the real game the gate has been reached on every start since 1.0.0-rc.8,
with widescreen and without, and a direct start without Steam running was fine with 1.1.0-rc.1 (2026-12-16).
What ran where: [testing.md](../testing.md#what-was-tested-where).

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| Steam exe: 4,395,008 bytes, five sections, fifth `.bind`, image size `0x4C3000` | KMRP: `docs/kpm-edition.md` (section 4); KPM `GameDetector.cs` | Seen in the real Steam file (2026-12-13): five sections, the fifth `.bind`, the entry point inside it (the size through the fingerprint) |
| Steam `.text` is encrypted on disk; a disassembler sees no procedures | KMRP: `docs/kpm-edition.md` (section 4); KMRP `reverse-engineering/` notes | Seen in the real Steam file (2026-12-13): `.text` has the high entropy of encrypted data |
| Decrypted `.text` equals CD 1.03 byte for byte (3,387,856 bytes); only `.bind` and the case of eight DLL names differ | KMRP: `docs/kpm-edition.md` (sections 4 and 7), read from a running game upstream on 2026-09-28 | No - from upstream docs. Seen in the real Steam file (2026-12-13): `.text` is `0x33B1D0` = 3,387,856 bytes, and 8 of the 11 DLL names are in capitals |
| Any on-disk change gives "Application load error 3:0000065432" | KMRP: `docs/kpm-edition.md` (sections 5 and 8) | No - from upstream docs |
| The editable exe: origin, download page, relation to GOG; the Steam Subscriber Agreement's wording and the community's own description | DeadlyStream file 1320; KMRP: `reverse-engineering/binary-inventory.md`; our research notes | No - from upstream docs |
| KMRP refuses to strip SteamStub | KMRP: `docs/kpm-edition.md` (section 9) | No - from upstream docs |
| Verify integrity restores `binkw32.dll` and leaves `binkw32Hooked.dll` | KMRP: `docs/kpm-edition.md` (section 1a) | No - upstream says untested ("not verified: Steam's verify integrity") |
| Decrypted at about 332 ms; window 20 ms later; applied at 457, 501, 913 ms; KPM polls every 15 ms for up to 30 s, then leaves the game unpatched; Steam tested upstream only in menus and character creation at 1920x1080 | KMRP: `docs/kpm-edition.md` (sections 1a, 4, 7 "Not verified"), `docs/audit-2026-12-findings.md` | No - from upstream docs (one PC) |
| Late start-up steps can leave the game half-configured | Our review of KMRP `src/controller-native/K1KpmApplier.cpp` (read only, nothing run) | No - code reading only |
| What the game reads first inside the race window | not established | - |
| The start gate: slots swapped at load, calls from `.bind` passed through, first call from the code section held at most about 3 s (12 s while the patches are being written), 250 ms grace (widescreen only), "too late" instead of a late apply; since 1.0.0-rc.7 set on every start that changes anything | Relight source: `native/loader/gate.c` (`set_gate`, `gate`), `native/loader/loader.c` (`loader_thread`) | Built and inspected; `gate reached` in the real game since the second PC test (2026-12-13), on every start since 1.0.0-rc.8 (seen on the real PC, 2026-12-14) |
| How Steam's unpacker works (private memory; code pages writable and not executable until a last pass is done; then read-and-execute), and the crash about 1 s in: the unpacker writing to one of the three pages the crash guards had patched and set to read-and-execute | The crash dumps of the second PC test, read on the development Mac (kept outside this repository); Relight source of 1.0.0-rc.5 (`native/loader/apply.c`, `loader.c`) | Seen in the real game's crash dumps (2026-12-14) |
| Since 1.0.0-rc.7: patch only executable pages, each page's own protection put back, no early fallback without widescreen | Relight source: `native/loader/apply.c` (`write_code`, `group_is_ready`), `patches.c` (`rl_code_settled`, `rl_protect_after`), `loader.c`; `native/tests/host_tests.c`; the scenario "crash guards without widescreen wait for Steam to finish unwrapping" in `eng/loader-run.ps1` (the stand-in game's `steamrw` mode) | Unit-tested (the two rules, seen to fail with the old rule); built and inspected; the scenario passes in CI's stand-in game. In the game: seen on the real PC (2026-12-14, version 1.0.0-rc.8), the crash guards in at the gate without widescreen, no crash |
| Finding an import slot by name, safely, in a mapped program | Relight source: `native/loader/imports.c`; `native/tests/host_tests.c` (`test_imports`) | Unit-tested. Checked against the real game's code (the crash dumps): the reader finds the gate's three imported functions in the real game image, and the graphics fix's `GetProcAddress` slot |
| Which of the four functions the real exe imports: `GetVersionExA`, `GetStartupInfoA`, `GetCommandLineA` by name; not `GetVersion` | The real Steam exe, read on the test PC (chapter 2) | Seen in the real Steam file (2026-12-13) |
| SteamStub leaves the game's import table to the Windows loader | Inferred from Steamless's description of the stub header; Ultimate ASI Loader's source (`startup.cpp`) relies on the same | Seen in the real game (2026-12-13): the loader's log said `gate reached` |
| Ultimate ASI Loader starts plugins on the first early kernel32 call from the game's code, skipping calls from `.bind` | Its source, read 2026-12-12 | No - code reading only |

Previous: [2. Inside swkotor.exe](02-inside-swkotor-exe.md) |
Next: [4. Getting code into the game](04-getting-code-into-the-game.md)
