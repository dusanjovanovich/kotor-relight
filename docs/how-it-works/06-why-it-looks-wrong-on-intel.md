# 6. Why it looks wrong on Intel

Status: written 2026-12-12, expanded the same day for version 0.1.0, corrected 2026-12-13 (KMRP issue 15
is closed; the mipmap workaround is not in version 1), brought up to date for version 1.0.0 with the PC tests.
`relight install` installs the fix and Relight's loader loads it. In the second test on a real Windows PC
(version 1.0.0-rc.5, 2026-12-13, a laptop with Intel Arc graphics) the fix loaded and installed all 28 of its
hooks, but every start with it on crashed inside Intel's OpenGL driver, 3-4 s in
([below](#on-intel-arc-the-driver-crashes-with-the-fix)). The crash dumps showed the cause: Intel's driver
ignores the length given with each program and reads on past its end. Relight's loader works around it since
1.0.0-rc.8 ([below](#relights-workaround-for-intels-driver)). **In the third test (version 1.0.0-rc.8, the
same PC, 2026-12-14) the fix ran with the workaround: no crash, every program handed over terminated, and the
lighting was back** (seen on the real PC, 2026-12-14). Since 1.0.0-rc.9 the fix is on by default on Intel Arc
too. Everything else about what the fix does comes from its author (Synchro), its source and KMRP's notes.

On a modern Intel or AMD graphics chip, the unmodified game runs but looks flat: no proper lighting on walls
and floors, no fog, no reflections, and grass that tears across the sky in streaks. This is not a broken
driver. The game is asking for things that no longer exist.

## The game asks the driver what it can do

KOTOR draws through **OpenGL**, a standard set of drawing functions. The graphics **driver** (the software
from Intel, AMD or NVIDIA that controls the chip) provides them.

In 2003, the more advanced effects were not part of the standard yet. Each chip maker offered them as
**OpenGL extensions**: optional features with a name, which a driver either lists or does not list. A game
asks at start "do you list feature X?" and picks its drawing method by the answer.

KOTOR chooses its lighting method once, at start, between two extensions of that time:

| Extension the game asks for | Whose it was | Listed by modern drivers? |
|-----------------------------|--------------|---------------------------|
| `GL_NV_register_combiners` | NVIDIA | Per upstream: on NVIDIA the lighting "has always worked"; not offered on Intel or AMD. |
| `GL_ATI_fragment_shader` | ATI (now AMD) | Per upstream: not offered on today's Intel or AMD drivers (nor on the NVIDIA driver KMRP measured). |

If neither is listed, the game falls back to a third method that, per the fix's author, was never finished.

```
   game start: "driver, do you list ...?"
          │
          ├── GL_NV_register_combiners ──── yes (NVIDIA) ───► full lighting path  (works)
          │
          ├── GL_ATI_fragment_shader ────── yes (2003 ATI) ─► full lighting path  (works)
          │
          └── neither (Intel, AMD today) ──────────────────► unfinished fallback:
                                                               no wall and floor lighting
                                                               no fog, no reflections
                                                               no soft shadows, no screen effects
                                                               grass drawn by the faulty method
```

## What goes wrong, piece by piece

| Symptom on Intel / AMD | Cause, per upstream |
|------------------------|---------------------|
| Flat lighting, no reflections, no fog, no screen effects | The fallback path does not implement them. |
| No bump mapping on characters (fine surface relief) | The game enables it only when it believes it is on a GeForce. |
| No soft shadows | Depends on the same missing path, and is also switched off by a setting in the unmodified game. |
| Reflections of the surroundings missing on Intel in particular | The game asks for "cube maps" under an old name (`GL_EXT_texture_cube_map`). Intel's driver lists the feature only under the newer name (`GL_ARB_texture_cube_map`). |
| Grass tearing across the sky | The grass routine has two drawing methods and takes the correct one only when the ATI capability answers yes. Upstream notes this is wrong even on NVIDIA. |
| The settings "Frame Buffer" and "Soft Shadows" do nothing | Their effects live in the path that is not active. |

## What Synchro's fix does

**K1 Modern Driver Compatibility** (K1DC), by Synchro, licence MPL-2.0, version 2.0.1 of 2026-10-25, is a
DLL that is loaded into the game (chapter 4) and applies hooks and byte patches in memory (chapter 5). It
does two things:

1. **It answers "yes"** when the game asks for `GL_ATI_fragment_shader`. The game then takes its complete
   lighting path.
2. **It supplies that path itself**, rebuilt on a feature every current driver has
   (`GL_ARB_fragment_program`). The game's old ATI instructions are translated to modern equivalents.

The second part is the real work. The first is only the doorway.

```
   unmodified game on Intel                      with K1DC

   game: "ATI fragment shader?"                  game: "ATI fragment shader?"
   driver: "no"                                  K1DC (hook): "yes"
        │                                             │
        ▼                                             ▼
   unfinished fallback                           game takes the full lighting path
                                                      │ its set-up calls are detoured
                                                      ▼
                                                 K1DC's own versions, written for
                                                 GL_ARB_fragment_program
                                                      │
                                                      ▼
                                                 the driver runs them: lighting, fog,
                                                 reflections, soft shadows, correct grass
```

What it writes, per its published hook table:

| Kind | Count | Examples |
|------|-------|----------|
| Detours | 18 | the capability question at `0x004367D4`; installing the lighting path at `0x004373BD`; frame-buffer effects at `0x00428859`; soft shadows at `0x0044DF8E` |
| Byte patches | 10 | the cube-map name string at `0x00740968`; two jumps that remove the soft-shadow setting gate; one that makes bump lighting run on every vendor |
| Total sites | **28** | each with its expected original bytes; it checks them itself |
| Import-table slots redirected | 9 | `glEnable`, `glDisable`, `glFogi`, `glFinish`, `SwapBuffers` and others. Our earlier research notes that it drops a `glFinish` call that blocks for more than 4 seconds on Intel under Windows. |

Its log file tells whether it worked: a line `hooks installed=28/28`, then
`capability ati_fragment_shader=accepted`.

## How the fix starts and how it reports

The fix is an ordinary DLL. From its source (Rust), read on 2026-12-12:

```
   loaded into the game ──► its entry function only starts a thread
                                   │
                                   ▼
        every 5 ms, for at most 10 s: do all 28 sites hold their original bytes?
        (on Steam they do not until the wrapper has unwrapped the code, chapter 3)
                                   │
                                   ▼
        install each site on its own ──► log: hooks installed=28/28 waited=0.345
                                   │
                                   ▼
        the game sets up its renderer and asks the capability question
                                   │
                                   ▼
                                  log: capability ati_fragment_shader=accepted
```

| What | Detail |
|------|--------|
| Sites | Fixed addresses, one table for the Steam, GOG and CD builds of 1.03; each site's original bytes are checked |
| If a site does not match | That site is skipped and named in the log (`hook 0x... holds ...`); the others still go in. `hooks nothing matched` means no site matched at all |
| The second log line | Proves the fix was in place **before** the renderer started. Without it, the fix arrived too late for that run |
| Log file | `logs\K1DriverCompat.log`, rewritten at each start |
| Settings file | `K1DriverCompat.ini`, created on first run |
| Where those two files go | Relative to the working directory, which is the game folder when the game is started from Steam. Relight's loader never changes the working directory |
| Game settings | On first run the fix turns on Soft Shadows and Frame Buffer effects in the game's options, because they work again |

`relight verify` and `relight status` read both log lines and show them (chapter 9).

## How Relight ships it

| Question | Answer |
|----------|--------|
| Which file | The **standalone** build of 2.0.1, `k1-modern-driver-compatibility.asi` (596,992 bytes), from the author's release page on Codeberg, downloaded 2026-12-12 |
| Changed by us? | No. It is shipped byte for byte under MPL-2.0, with its licence, its third-party notices and a pointer to its source in `relight\LICENSES.txt`. Since 1.0.0-rc.8 the loader changes one of its import slots in memory after loading it ([below](#relights-workaround-for-intels-driver)); the file on disk stays as released |
| How it is pinned | SHA-256 `E6DB3BE49EACC0A0F9A60A3909F5E29B9B44618DEB6D221CF6BB02DC20DF1CB7`, recorded in `third_party/k1dc/MANIFEST.json` and compiled into the loader. The installer checks it before copying; the loader checks it again at every game start and loads nothing else |
| How it is loaded | By Relight's loader (chapter 4). No ASI loader, no KOTOR Patch Manager: the file has no start-up function for an ASI loader to call, so loading it is all that is needed |
| Next to Relight's crash guards | The guards' four sites share no byte and no 4 KB memory page with these 28 (unit-tested, chapter 5) |
| A second copy | A player's own `k1-modern-driver-compatibility.asi` in the game folder is a conflict: `relight install` refuses until it is removed. Two copies must not run together |
| Switching it off | `relight install --graphics-fix off`, or `k1dc=0` in `relight\relight.cfg` |
| On Intel Arc graphics | Off by default in 1.0.0-rc.7 and rc.8; since 1.0.0-rc.8 with Relight's workaround for Intel's driver when switched on, which worked on the real PC (2026-12-14). On by default since 1.0.0-rc.9 (`--graphics-fix auto` is on everywhere; below) |

## On Intel Arc: the driver crashes with the fix

Seen in the real game's crash dumps (2026-12-14). On the one PC Relight has been tried on, an Intel Arc
laptop with Intel's driver 32.0.101.8991, every start with the fix on crashed 3-4 seconds in, with widescreen
and without. In every dump the crash is inside Intel's 32-bit OpenGL driver, in `glProgramStringARB`, while the
fix compiles its ARB fragment programs (the programs that replace the game's lost lighting path, above). The
crash came at a different program each start. Without the fix the game ran, widescreen included.

The cause, from the driver code in the same dumps: the fix passes each fragment program as text with its exact
length and no zero byte at the end, which the OpenGL specification allows. Intel's 32-bit OpenGL driver ignores
that length and reads to the first zero byte. So it reads past the end of the program into whatever lies behind
it in memory, the compile fails, and the driver then crashes in its own error handling (a second fault: a
failed compile should only report an error). Which program failed depended on whether a zero byte happened to
follow it, so it was a different one each start. The programs themselves are fine.

```
   game start ──► the fix loads ──► the game sets up its lighting path ──► the fix compiles its programs
                                                                             1, 2, 3, ...
                                                                                    │
                                    Intel Arc, driver 32.0.101.8991: the driver reads the program
                                    text past its end, to the first zero byte; the compile fails
                                    and the driver crashes in its error handling
```

What Relight did about it. 1.0.0-rc.7 switched the fix off by default on Intel Arc graphics (an Intel adapter
named Arc, or on Intel's Xe2 OpenGL driver); 1.0.0-rc.8 added the workaround (next section), used when the fix
was switched on there with `--graphics-fix on`. With the workaround seen working (below), 1.0.0-rc.9 switches
the fix on by default there too:

| Part | What it does since 1.0.0-rc.9 |
|------|--------------|
| `relight install --graphics-fix auto` | On, on every graphics card, Intel Arc included, with the workaround. This is what a first install does. A plain install keeps an existing `k1dc=0` and says that `--graphics-fix auto` now switches the fix on |
| `--graphics-fix off` | The fix off; the game draws with its own, plainer path |
| `relight doctor`, check "Graphics card" | Names the graphics adapters. With the fix on and Intel Arc graphics it adds a note until a start shows the workaround in and the game still running after half a minute; then the check passes |
| `relight verify` | Its "Last game start" row says "Intel driver workaround in: N program(s) handed over terminated", or why the workaround is not in |

With the fix off the game draws with its own, plainer path: the missing lighting, fog and reflections
described at the top of this chapter. Relight does not change the fix's file and does not change driver
settings. A newer Intel driver may behave differently; that has not been tried.

**Seen on the real PC (2026-12-14),** version 1.0.0-rc.8 with `--graphics-fix on`, on the same Intel Arc
laptop and driver 32.0.101.8991:

| What | Seen |
|------|------|
| Crashes | None. Every start ran past half a minute (`healthy`); no error from Windows |
| The workaround | In on every start. 67 programs handed over terminated for each drawing context, up to 335 in one session; none passed on without a zero byte |
| The picture | The fix's lighting was back |
| High settings | 8x anti-aliasing, 16x anisotropic filtering, frame-buffer effects and soft shadows worked |
| Widescreen | 1920x1080, 1920x1200 and 3840x2160 worked with the fix on (chapter 7) |

In the fourth test (version 1.0.0-rc.9) `relight verify` and `relight doctor` were fully green on that PC, the
"Graphics card" check among them.

## Relight's workaround for Intel's driver

New in 1.0.0-rc.8. Designed and tested on the development Mac against a simulated driver that ignores the
length, as Intel's does, and **seen working on the real PC (2026-12-14)** on the Intel Arc laptop (above).
Since 1.0.0-rc.9 the graphics fix is on by default on Intel Arc, and with it the workaround.

The idea: give the driver what it reads. Each fragment program goes to the driver as a copy with a zero byte
added after the text. The length passed stays the same, so a driver that follows the specification reads
exactly what it read before and never sees the extra byte. That is why the workaround is in on every graphics
card, not only on Intel: one way for everyone, and no new setting.

The fix finds its OpenGL functions at run time. It asks Windows for `wglGetProcAddress` through `GetProcAddress`,
and then asks `wglGetProcAddress` for `glProgramStringARB`, the call that hands a program to the driver. It
calls `GetProcAddress` through one slot of its import table, like any Windows program. Right after loading the
fix, before it looks anything up, Relight's loader points that one slot at a small function of Relight's:

```
   game ──► graphics fix (unmodified) wants a function by name
                 │   through its import slot for GetProcAddress
                 ▼
            GetProcAddress  (Relight's; the slot points here since the fix was loaded)
                 │   "wglGetProcAddress" ──► Relight's version is handed back
                 │   any other name      ──► Windows' own answer, unchanged
                 ▼
            wglGetProcAddress  (Relight's)
                 │   "glProgramStringARB" ──► Relight's version is handed back
                 │   any other name       ──► the driver's own answer, unchanged
                 ▼
            glProgramStringARB  (Relight's)
                 │   a fragment program as text: copied, a zero byte added, same length
                 │   anything else: passed on exactly as it came
                 ▼
            Intel's driver: reads to the zero byte, which is now the end of the program
```

| Rule | Why |
|------|-----|
| Only fragment programs in text form are copied. Vertex programs, other formats and a missing text pass on unchanged | Those are the ones the fix passes without a zero byte. The game's own vertex programs already end in one |
| Relight never reads the byte after the program's end | Reading it is the very bug |
| A program of length 0 becomes a single zero byte | The same meaning, and nothing to read past |
| Each call asks the driver for the function of the drawing context in use at that moment | The game has several drawing contexts, and each may have its own function |
| The copy goes into a buffer of 32 KB of the loader's own; for a longer program, or when that buffer is in use, into memory asked from Windows and given back after the call | No new Windows function is needed: the loader still imports exactly nineteen |
| No memory for a copy: the program passes on unchanged and is counted (`nomem`) | The fix then runs as it would without Relight |
| Windows' last-error value is left as the driver left it | The call looks to the fix as it would without Relight |
| Every other name, and a lookup by number, goes to Windows or the driver unchanged; a failed lookup fails as before | The fix must see the same answers as without Relight |
| The slot is written once, in one 4-byte write, and read back. An empty slot is refused. A slot that already points at Relight's function is left as it is and reported as in | Never half-written; and Relight's own function never becomes the "real" one it calls |

When the slot cannot be used, the loader says why in its log and the fix runs as it would without Relight:

```
k1dc loaded
k1dc nul guard in                                                  (the slot points at Relight's function)
k1dc nul guard not in: the fix's image cannot be read              (or: the fix does not import GetProcAddress
                                                                    by name / its GetProcAddress slot is empty /
                                                                    its GetProcAddress slot could not be written)
k1dc nul guard handed=N calls=N terminated=N passed=N nomem=N missing=N declined=N
                                                                   (when the counts change, and at exit;
                                                                    "declined=" since loader version 10)
```

`terminated` counts the programs handed over with their zero byte; it should be above 0 after a start with the
fix on. `missing` counts calls for which the driver had no function to give (the call then does nothing).
`declined` counts lookups the workaround did not wrap, because a later lookup of the same name gave another
address than the first; it should be 0, and `relight verify` says so when it is not.
`relight verify` turns the first two lines and `terminated` into its "Last game start" row. On Intel Arc a
start that ends badly is still caught by the crash guard, and `--graphics-fix auto` or `off` takes the fix out
again.

What the workaround does not change: the fix's file (it stays as released, and its fingerprint is checked as
before), its 28 sites in the game, and the programs' text. On the one Arc PC tried, Intel's driver had no
other problem behind this one; other Intel chips and drivers have not been tried.

## A side effect: hardware mipmaps

A **mipmap** is a set of smaller copies of a texture, used when a surface is far away. Graphics chips can
build these copies themselves, quickly.

KMRP found by measurement that K1DC's "yes" has an unwanted consequence. The game contains a rule written
for ATI drivers of 2003: if the ATI extension is present, do not trust the chip to build mipmaps. So with
K1DC active, the game builds the small copies on the main processor, every time such a texture is loaded.
KMRP measured stalls of about 0.9 seconds when opening one screen (on NVIDIA, with KMRP's large
uncompressed art).

KMRP's workaround, in place since 2026-10-30: once, after the first texture upload, it sets the game's
stored answer back to "the chip can do it", but only if the driver really lists the mipmap feature and
really does not list the ATI extension. KMRP reported the finding to Synchro and intends to remove the
workaround when K1DC fixes it.

For Relight: the workaround is **not in version 1**. Relight ships the fix without it. How much the stall
matters without KMRP's large art files is not established: slow texture loads (hitches when a menu or an
area opens) are the thing to watch for in the tests on a real PC. If they are seen, the workaround is looked
at again, measured first. The fix's own documentation does not
mention this side effect. The workaround itself is untested on Intel and AMD.

## The config-only fallback

Without any mod, the only cure is to switch the broken things off in `swkotor.ini`:

| Setting | Effect |
|---------|--------|
| `Grass=0` | No grass, so no streaks. Works for most reports; one user said it did not help. |
| `Soft Shadows=0`, `Frame Buffer=0` | No visible change on Intel (they do nothing there anyway); avoids trouble. |

The lighting, fog and reflections stay missing. This is what our earlier config-only script did. With K1DC
in place these settings can be turned on again.

## What is untested

| Question | State |
|----------|-------|
| K1DC on a recent Intel Arc laptop chip | Without Relight's workaround it crashes on the one PC tried (Intel Arc graphics, Intel driver 32.0.101.8991): inside Intel's OpenGL driver, 3-4 s in, because the driver reads each program past its end (above). With the workaround it ran there without a crash, with its lighting (seen on the real PC, 2026-12-14). Other Arc chips and drivers not tried. |
| Relight's workaround for Intel's driver | New in 1.0.0-rc.8. Seen working on one real PC (2026-12-14). Not tried on other Intel chips or drivers, nor on AMD or NVIDIA in the game (a driver that follows the specification never reads the added byte). |
| K1DC on Intel or AMD, tested by KMRP | "We have not tested AMD or Intel at all" (KMRP). KMRP ran it only on an NVIDIA RTX 3080 and did not compare the picture before and after. |
| The fix under Relight's loader | Loaded in the second PC test: `hooks installed=28/28`, `capability ati_fragment_shader=accepted`; every start with it on then crashed in Intel's driver. In the third (1.0.0-rc.8, with the workaround) it ran, and its lighting was seen (2026-12-14). |
| The fix on AMD or NVIDIA with Relight | Not tried. Relight keeps it on there by default ([known issues](../known-issues.md#amd-switching-off-frame-buffer)). |
| K1DC arriving late on Steam (chapter 3) | It must be in place before the game sets up its renderer. Its guide says it works however the game is started; KMRP saw it take effect on Steam with an older version. Whether it always wins the race is not established. The `capability ... accepted` log line answers it for each run. |
| The mipmap workaround on Intel | Untested upstream. |
| K1DC with content mods | KMRP's maintainer once reported crashes when loading some areas with certain mods, only with K1DC on (KMRP issue 15). The issue was closed on 2026-10-19. Relight has no measurement of it either way. |
| Anti-aliasing with a non-default brightness setting | KMRP had a black screen in this combination and traced it to its own off-screen frame code, which Relight does not have. Not expected here; not tested. |
| A scene hang on AMD | One upstream report (KMRP issue 78) suspects the fix's 2.0 changes. Unverified. |

The fix has run in the real game on one PC ([testing.md](../testing.md)): in version 1.0.0-rc.5 Intel's driver
crashed with it; in 1.0.0-rc.8, with Relight's workaround, it ran without a crash and its lighting was back
(seen on the real PC, 2026-12-14). That is one Intel Arc PC; for other chips, treat this chapter as a
description of what should happen. The fix's own issue tracker had no entries, open or closed, on 2026-12-12.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| The game picks its lighting path at start between the NVIDIA and ATI extensions; the fallback is unfinished | KMRP: `docs/third-party-driver-compat.md` (section 1), summarising Synchro's `docs/why-it-looked-wrong.md` (Codeberg, Synchro/kotor-modern-driver-compatibility) | No - from upstream docs |
| Symptoms by vendor (lighting, fog, reflections, bump mapping, soft shadows, cube maps on Intel) | KMRP: `docs/third-party-driver-compat.md` (section 5) | No - from upstream docs |
| Grass takes the wrong path unless the capability is true, also on NVIDIA | KMRP: `docs/third-party-driver-compat.md` (section 1) | No - from upstream docs |
| The degraded picture was measured on an Intel Iris Xe | KPM issue 145, via research archive (Part 1, finding 4) | No - from upstream docs |
| K1DC answers yes and reimplements the path on `GL_ARB_fragment_program` | KMRP: `docs/third-party-driver-compat.md` (section 1) | No - from upstream docs |
| 28 sites = 18 detours + 10 byte patches; the site addresses; 9 import slots | KMRP: `docs/third-party-driver-compat.md` (section 2), read from K1DC's `kotor1.hooks.toml` | No - from upstream docs |
| Drops a `glFinish` that blocks more than 4 s on Intel Windows | Research archive (F3), from K1DC's release notes | No - from upstream docs |
| Log lines `hooks installed=28/28`, `capability ati_fragment_shader=accepted` | Research archive (Part 3, step 1 facts); KMRP: `docs/third-party-driver-compat.md` (section 4) | Seen in the real game (2026-12-13): both lines in its log on the Intel Arc PC |
| Version 2.0.1 (2026-10-25), MPL-2.0 | Its release page and `LICENSE`; KMRP: `docs/third-party-driver-compat.md` | No - from upstream docs |
| The pinned file: 596,992 bytes, SHA-256 `E6DB3BE4...DF1CB7`, from the release zip (SHA-256 `A1B4F998...`) | Downloaded 2026-12-12; matches what we recorded on 2026-12-08; `third_party/k1dc/MANIFEST.json`; a test and the native build compare the file, the manifest and the loader's pin | Yes for the fingerprint. Installed with Relight in the second PC test, where the installed file was the pinned one and it loaded (28/28 hooks) |
| Start-up: thread from the entry function, 5 ms / 10 s wait, each site on its own, fixed addresses for three builds | Its source (`standalone.rs`, `hooks.rs`), read 2026-12-12 | No - code reading only |
| No start-up function for an ASI loader; its exports and imports | `llvm-readobj` on the pinned file | Yes (file inspected, not run) |
| Log and settings files are relative to the working directory | Its source (`logging.rs`) | No - code reading only |
| Turns on Soft Shadows and Frame Buffer on first run | Its `INSTALLING-STANDALONE.md` | No - from upstream docs |
| The fix's issue tracker was empty on 2026-12-12 | Codeberg | No - looked once |
| Hardware-mipmap side effect, 0.9 s stalls, the workaround and its condition | KMRP: `docs/third-party-driver-compat.md` (section 5, "Hardware mipmaps") | No - from upstream docs (measured there on NVIDIA only) |
| The workaround on Intel or AMD | same | No - upstream says untested |
| `Grass=0` as the config-only cure; one report that it did not help | Research archive (Part 1, "Dantooine grass"; Steam discussions) | No - from upstream docs |
| KMRP never tested AMD or Intel; only launched on an RTX 3080 | KMRP: `docs/third-party-driver-compat.md` (section 5, "Untested by us") | No - upstream says untested |
| On Intel Arc graphics (driver 32.0.101.8991) Intel's 32-bit OpenGL driver crashes inside `glProgramStringARB` while the fix compiles its ARB fragment programs, about 4 s after start, at a different program each start; without the fix the game ran, widescreen too | The owner's crash dumps of the second PC test, read on the development Mac (kept outside this repository) | Seen in the real game's crash dumps (2026-12-14) |
| The cause: Intel's driver ignores the length given with each fragment program and reads to the first zero byte; the fix passes its programs with a length and no zero byte, which the specification allows; the driver reads past the end, the compile fails, and the driver crashes in its error handling | The driver code held in the same four dumps, read on the development Mac; the fix's published source (how it calls `glProgramStringARB`) | Seen in the real game's crash dumps (2026-12-14) |
| Relight's workaround: the fix's import slot for `GetProcAddress` pointed at Relight's function; fragment programs handed over as a copy with a zero byte, same length; every other name unchanged | Relight source: `native/loader/glwrap.c`, `k1dc.c`; `native/tests/host_tests.c` (a simulated end-to-end: a made-up fix image, the real slot search and write, a simulated driver that ignores the length); the self-test kit's test 5 | Host-tested; seen working on the real PC (2026-12-14): `k1dc nul guard in`, 67 programs terminated per drawing context, up to 335 in a session, none passed on. The self-test kit's test 5 passed on that PC (1.0.0-rc.9). The fix's `GetProcAddress` slot is also found by Relight's import reader in the real fix image (checked for 1.0.0) |
| With the workaround, the fix runs on the Intel Arc PC: no crash, every start `healthy`, its lighting back; 8x anti-aliasing, 16x anisotropic filtering, frame-buffer effects and soft shadows work | The owner's report zips and notes of the third PC test (version 1.0.0-rc.8), kept outside this repository | Seen on the real PC (2026-12-14) |
| `--graphics-fix auto`: on everywhere since 1.0.0-rc.9 (off on Intel Arc in rc.7 and rc.8); doctor's and verify's "Graphics card" check | Relight source: `GraphicsAdapters`, `GraphicsCardCheck`, `InstallPlanner`; `GraphicsCardTests` | Tested on a fake game |
| No report on a recent Intel Arc laptop chip exists | Research archive (F3; "Not found" list in Part 1) | No - absence of evidence from our searches |
| Issue 15: crashes with some mods only with K1DC on; closed 2026-10-19 | KMRP: `docs/third-party-driver-compat.md` ("Reported mod interaction"); KMRP's issue list, read 2026-12-13 | No - from upstream docs |
| Relight installs the fix unmodified and its loader loads only the pinned file | Our own source (`third_party/k1dc/`, `native/loader/loader.c`, `src/Relight.Core/Changes/`) | Installer tested on a fake game; loader built and inspected, and loaded the pinned fix in the real game in every PC test since the second |
| The mipmap workaround is not in version 1 | Relight plan; open question 11 | Not built |
| AA + brightness black screen was KMRP's own off-screen frame; issue 78 | KMRP: `CHANGELOG.md`, `docs/windows-verification-1.6.md` | No - from upstream docs |

Previous: [5. Hooks and byte patches](05-hooks-and-byte-patches.md) |
Next: [7. Widescreen](07-widescreen.md)
