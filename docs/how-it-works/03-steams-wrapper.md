# 3. Steam's wrapper

Status: written 2026-12-12 (M1). The measurements quoted here were made upstream (KMRP), on one PC. We have
not measured anything on the Steam exe ourselves.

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

Relight's position (install is planned for M2; nothing is installed by the M1 tool):

- It will install on the unmodified Steam exe only, and will never replace or edit it.
- It does not ship, download, link to, or ask for any other exe.
- It will not remove or bypass the wrapper. The plan is to wait until the wrapper has finished its own
  normal work, and then change the running program, the same way mods for many other games do.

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
among the things it has not actually run. Chapter 9 explains what Relight plans to do about it: detect the
state, say so, and offer to install again.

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

## Why this race is the main design problem for M3

Some fixes only work if they are in place before the game does a particular thing once, at start:

| Fix | Must be in place before | If it arrives late |
|-----|-------------------------|--------------------|
| Accepting a widescreen size (chapter 7) | the game reads `Width` and `Height` from `swkotor.ini` and validates them | the size is rejected and the game starts at 800x600 |
| The graphics capability answers (chapter 6) | the game sets up its renderer and asks the driver what it supports | the renderer can be initialised on the degraded path |
| Telling Windows the game handles screen scaling itself | the window is created | the picture can be scaled twice on a display set to 125% or 150% |

Upstream's own statement is cautious: every screen it checked on Steam was built after the patch applied,
"a change the game reads in its first ~450 ms would be missed, and none has been found". But upstream tested
Steam only in menus and character creation, at 1920x1080, on one PC. Our own review of the upstream code
(the bug hunt, item A5) found that its start-up steps assume they run before the game reads its settings,
which on Steam is not guaranteed, and that a late or failed apply can leave the game silently unpatched or
half-configured.

A slower disk, a slower processor, or an antivirus scan at start can all move the events in the diagram. So
M3 has to treat the race as a design problem, not as a rare accident:

- **Preferred direction (an idea, untested):** act before the stub finishes instead of after. The import
  table in `.rdata` is not encrypted (chapter 4). A proxy DLL could redirect one early-called Windows
  function there, and apply the patches from inside that call, on the game's own thread, at a known point
  before the settings are read.
- **Whatever the mechanism:** detect lateness. If the game has already passed the point of no return, do
  not apply half of the changes. Apply nothing, let the game run unmodified, and write a log line that
  `relight status` can show (chapter 5: fail whole and loud).

None of this is built. It is recorded here because it shapes the rest of the series.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| Steam exe: 4,395,008 bytes, five sections, fifth `.bind`, image size `0x4C3000` | KMRP: `docs/kpm-edition.md` (section 4); KPM `GameDetector.cs` | No - from upstream docs |
| Steam `.text` is encrypted on disk; a disassembler sees no procedures | KMRP: `docs/kpm-edition.md` (section 4); KMRP `reverse-engineering/` notes | No - from upstream docs |
| Decrypted `.text` equals CD 1.03 byte for byte (3,387,856 bytes); only `.bind` and the case of eight DLL names differ | KMRP: `docs/kpm-edition.md` (sections 4 and 7), read from a running game upstream on 2026-09-28 | No - from upstream docs |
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
| The early import-table idea | Relight plan (M3) | Not built yet; untested idea |

Previous: [2. Inside swkotor.exe](02-inside-swkotor-exe.md) |
Next: [4. Getting code into the game](04-getting-code-into-the-game.md)
