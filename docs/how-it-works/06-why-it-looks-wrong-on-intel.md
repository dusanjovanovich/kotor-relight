# 6. Why it looks wrong on Intel

On a modern Intel or AMD graphics chip, the unmodified game runs but looks flat: no proper lighting on walls
and floors, no fog, no reflections, and grass that tears across the sky in streaks. This is not a broken
driver. The game is asking for things that no longer exist.

`relight install` installs Synchro's fix for this, and Relight's loader loads it. On the one PC tried, an
Intel Arc laptop, Intel's driver crashed with the fix
([below](#on-intel-arc-the-driver-crashes-with-the-fix)) until Relight added a workaround in 1.0.0-rc.8
([below](#relights-workaround-for-intels-driver)). With it the fix ran, without a crash, and the lighting was
back (2026-12-14). Since 1.0.0-rc.9 the fix is on by default on every graphics card. What the fix does inside
comes from its author (Synchro), its source and KMRP's notes. Which version ran where:
[testing.md](../testing.md#what-was-tested-where).

## The game asks the driver what it can do

KOTOR draws through **OpenGL**, a standard set of drawing functions. The graphics **driver** (the software
from Intel, AMD or NVIDIA that controls the chip) provides them.

In 2003 the more advanced effects were not part of the standard yet. Each chip maker offered them as
**OpenGL extensions**: optional features with a name, which a driver either lists or does not. A game asks at
start "do you list feature X?" and picks its drawing method by the answer. KOTOR chooses its lighting method
once, at start, between two extensions of that time:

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
| Grass tearing across the sky | The grass routine takes the correct of its two drawing methods only when the ATI capability answers yes. Upstream notes this is wrong even on NVIDIA. |
| The settings "Frame Buffer" and "Soft Shadows" do nothing | Their effects live in the path that is not active. |

## What Synchro's fix does

**K1 Modern Driver Compatibility** (K1DC), by Synchro, licence MPL-2.0, version 2.0.1 of 2026-10-25, is a
DLL that is loaded into the game (chapter 4) and applies hooks and byte patches in memory (chapter 5). It
does two things:

1. **It answers "yes"** when the game asks for `GL_ATI_fragment_shader`, so the game takes its complete
   lighting path.
2. **It supplies that path itself**, rebuilt on a feature every current driver has
   (`GL_ARB_fragment_program`). The game's old ATI instructions are translated to modern equivalents.

The second part is the real work; the first is only the doorway.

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

- The sites are fixed addresses, one table for the Steam, GOG and CD builds of 1.03. A site whose original bytes
  do not match is skipped and named in the log (`hook 0x... holds ...`); the others still go in. `hooks nothing
  matched` means no site matched at all.
- The second log line proves the fix was in place **before** the renderer started. Without it, the fix arrived
  too late for that run.
- Its log, `logs\K1DriverCompat.log`, is rewritten at each start; its settings file, `K1DriverCompat.ini`, is
  created on the first. Both are relative to the working directory, which is the game folder when Steam starts
  the game; Relight's loader never changes it.
- On its first run the fix turns on Soft Shadows and Frame Buffer effects in the game's options, because they
  work again.

`relight verify` and `relight status` read both log lines and show them (chapter 9).

## How Relight ships it

| Question | Answer |
|----------|--------|
| Which file | The **standalone** build of 2.0.1, `k1-modern-driver-compatibility.asi` (596,992 bytes), from the author's release page on Codeberg, downloaded 2026-12-12 |
| Changed by us? | No. It is shipped byte for byte under MPL-2.0, with its licence, its third-party notices and a pointer to its source in `relight\LICENSES.txt`. After loading it, the loader changes one of its import slots in memory ([below](#relights-workaround-for-intels-driver)); the file on disk stays as released |
| How it is pinned | SHA-256 `E6DB3BE49EACC0A0F9A60A3909F5E29B9B44618DEB6D221CF6BB02DC20DF1CB7`, recorded in `third_party/k1dc/MANIFEST.json` and compiled into the loader. The installer checks it before copying; the loader checks it again at every game start and loads nothing else |
| How it is loaded | By Relight's loader (chapter 4). No ASI loader, no KOTOR Patch Manager: the file has no start-up function for an ASI loader to call, so loading it is all that is needed |
| Next to Relight's crash guards | The guards' four sites share no byte and no 4 KB memory page with these 28 (unit-tested, chapter 5) |
| A second copy | A player's own `k1-modern-driver-compatibility.asi` in the game folder is a conflict: `relight install` refuses until it is removed. Two copies must not run together |

## On Intel Arc: the driver crashes with the fix

On the one PC tried, an Intel Arc laptop with Intel's driver 32.0.101.8991, every start with the fix on and
without Relight's workaround crashed 3-4 seconds in, with widescreen and without (version 1.0.0-rc.5,
2026-12-13). Without the fix the game ran, widescreen included. In every crash dump, read on 2026-12-14, the
crash is inside Intel's 32-bit OpenGL driver, in `glProgramStringARB`, while the fix compiles its ARB fragment
programs (the programs that replace the game's lost lighting path). It came at a different program each start.

The cause, from the driver code in the same dumps: the fix passes each fragment program as text with its exact
length and no zero byte at the end, which the OpenGL specification allows. Intel's driver ignores that length
and reads to the first zero byte. So it reads past the end of the program, the compile fails, and the driver
then crashes in its own error handling (a second fault: a failed compile should only report an error). Which
program failed depended on whether a zero byte happened to follow it. The programs themselves are fine.

```
   game start ──► the fix loads ──► the game sets up its lighting path ──► the fix compiles its programs
                                                                             1, 2, 3, ...
                                                                                    │
                                    Intel Arc, driver 32.0.101.8991: the driver reads the program
                                    text past its end, to the first zero byte; the compile fails
                                    and the driver crashes in its error handling
```

Relight's answer is the workaround in the next section. With it (version 1.0.0-rc.8, `--graphics-fix on`, the
same laptop and driver, 2026-12-14) no start crashed: every start ran past half a minute (`healthy`), with no
error from Windows. The workaround was in on every start, handing over 67 programs terminated for each drawing
context (up to 335 in one session), none without a zero byte. The fix's lighting was back, and 8x anti-aliasing,
16x anisotropic filtering, frame-buffer effects and soft shadows worked, as did widescreen at 1920x1080, 1920x1200
and 3840x2160 (chapter 7).

What the switch does today:

| Part | What it does |
|------|--------------|
| `relight install --graphics-fix auto` | On, on every graphics card, Intel Arc included, with the workaround. This is what a first install does. A plain install keeps an existing `k1dc=0` and says that `--graphics-fix auto` switches the fix on |
| `--graphics-fix off`, or `k1dc=0` in `relight\relight.cfg` | The fix off; the game draws with its own, plainer path (the missing lighting, fog and reflections above) |
| `relight doctor`, check "Graphics card" | Names the graphics adapters. With the fix on and Intel Arc graphics it adds a note until a start shows the workaround in and the game still running after half a minute; then the check passes |
| `relight verify` | Its "Last game start" row says "Intel driver workaround in: N program(s) handed over terminated", or why the workaround is not in |

Relight changes neither the fix's file nor the driver's settings.

## Relight's workaround for Intel's driver

The idea: give the driver what it reads. Each fragment program goes to the driver as a copy with a zero byte
added after the text. The length passed stays the same, so a driver that follows the specification reads
exactly what it read before and never sees the extra byte. That is why the workaround is in on every graphics
card, not only on Intel: one way for everyone, and no new setting. It was built and checked against a
simulated driver that ignores the length, then seen working on the Intel Arc laptop (above).

The fix finds its OpenGL functions at run time. It asks Windows for `wglGetProcAddress` through
`GetProcAddress`, and then asks `wglGetProcAddress` for `glProgramStringARB`, the call that hands a program to
the driver. It calls `GetProcAddress` through one slot of its import table, like any Windows program. Right
after loading the fix, before it looks anything up, Relight's loader points that one slot at a small function
of Relight's:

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

Everything else is built so the fix sees what it would see without Relight. Only fragment programs in text form
are copied; every other name, a lookup by number and a failed lookup get Windows' or the driver's own answer.
Relight never reads the byte after the program's end (that read is the very bug). The copy goes into a 32 KB
buffer of the loader's own, or memory from Windows for a longer program, so the loader still imports exactly
nineteen Windows functions. The slot is written once, in one 4-byte write, and read back.

The full design is in [ADR 0017](../adr/0017-wrapping-one-call-of-the-graphics-fix.md), and the safety rule, with
what fails safe, is [rule 7a in safety.md](../safety.md#7a-one-import-slot-of-the-graphics-fix-changed-in-memory).
In the log:

```
k1dc loaded
k1dc nul guard in                              (the slot points at Relight's function)
k1dc nul guard not in: <why>                   (the slot could not be used; the fix runs as without Relight)
k1dc nul guard handed=N calls=N terminated=N passed=N nomem=N missing=N declined=N
                                               (when the counts change, and at exit)
```

`terminated` counts the programs handed over with their zero byte, and should be above 0 after a start with the
fix on. `missing` counts calls for which the driver had no function to give (the call then does nothing).
`declined` (since loader version 10) counts lookups the workaround did not wrap because a later lookup of the
same name gave another address; it should be 0, and `relight verify` says so when it is not. `verify` turns the
first two lines and `terminated` into its "Last game start" row. The reasons for "not in" are listed in
[internals.md](../internals.md).

The workaround does not change the fix's file, its 28 sites in the game, or the programs' text. On the one Arc PC
tried, Intel's driver had no other problem behind this one.

## A side effect: hardware mipmaps

A **mipmap** is a set of smaller copies of a texture, used when a surface is far away. Graphics chips can
build these copies themselves, quickly.

KMRP found by measurement that K1DC's "yes" has an unwanted consequence. The game has a rule written for ATI
drivers of 2003: if the ATI extension is present, do not trust the chip to build mipmaps. So with K1DC active,
the game builds the small copies on the main processor every time such a texture is loaded. KMRP measured
stalls of about 0.9 seconds when opening one screen (on NVIDIA, with KMRP's large uncompressed art). Its
workaround, in place since 2026-10-30, sets the game's stored answer back to "the chip can do it" once, after
the first texture upload, but only if the driver really lists the mipmap feature and really does not list the
ATI extension. KMRP reported the finding to Synchro and intends to remove the workaround when K1DC fixes it.

Relight ships the fix without that workaround. How much the stall matters without KMRP's large art files is not
established, the fix's own documentation does not mention it, and the workaround is untested on Intel and AMD.
Slow texture loads (hitches when a menu or an area opens) are the thing to watch for on a real PC; if they are
seen, we measure first and look at the workaround again.

## The config-only fallback

Without any mod, the only cure is to switch the broken things off in `swkotor.ini`:

| Setting | Effect |
|---------|--------|
| `Grass=0` | No grass, so no streaks. Works for most reports; one user said it did not help. |
| `Soft Shadows=0`, `Frame Buffer=0` | No visible change on Intel (they do nothing there anyway); avoids trouble. |

The lighting, fog and reflections stay missing. This is what our earlier config-only script did. With K1DC in
place these settings can be turned on again.

## What is untested

The fix has run in the real game on one Intel Arc PC. For other chips, treat this chapter as a description of
what should happen.

| Question | State |
|----------|-------|
| K1DC on other Intel chips and drivers | Only the one Intel Arc PC (driver 32.0.101.8991) tried: it crashes there without the workaround and runs, with its lighting, with it (2026-12-14). Other Arc chips and drivers, a newer Intel driver included, not tried. |
| Relight's workaround elsewhere | Not tried on other Intel chips or drivers, nor on AMD or NVIDIA in the game (a driver that follows the specification never reads the added byte). |
| K1DC on Intel or AMD, tested by KMRP | "We have not tested AMD or Intel at all" (KMRP). KMRP ran it only on an NVIDIA RTX 3080 and did not compare the picture before and after. |
| The fix on AMD or NVIDIA with Relight | Not tried. Relight keeps it on there by default ([known issues](../known-issues.md#amd-switching-off-frame-buffer)). |
| K1DC arriving late on Steam (chapter 3) | It must be in place before the game sets up its renderer. Its guide says it works however the game is started; KMRP saw it take effect on Steam with an older version. Whether it always wins the race is not established. The `capability ... accepted` log line answers it for each run. |
| The mipmap workaround on Intel | Untested upstream. |
| K1DC with content mods | KMRP's maintainer once reported crashes when loading some areas with certain mods, only with K1DC on (KMRP issue 15, closed on 2026-10-19). Relight has no measurement either way. |
| Anti-aliasing with a non-default brightness setting | KMRP had a black screen in this combination and traced it to its own off-screen frame code, which Relight does not have. Not expected here; not tested. |
| A scene hang on AMD | One upstream report (KMRP issue 78) suspects the fix's 2.0 changes. Unverified. |

The fix's own issue tracker had no entries, open or closed, on 2026-12-12.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| The game picks its lighting path at start between the NVIDIA and ATI extensions; the fallback is unfinished; grass takes the wrong path unless the capability is true, also on NVIDIA; K1DC answers yes and reimplements the path on `GL_ARB_fragment_program` | KMRP: `docs/third-party-driver-compat.md` (section 1), summarising Synchro's `docs/why-it-looked-wrong.md` (Codeberg, Synchro/kotor-modern-driver-compatibility) | No - from upstream docs |
| Symptoms by vendor (lighting, fog, reflections, bump mapping, soft shadows, cube maps on Intel) | KMRP: `docs/third-party-driver-compat.md` (section 5) | No - from upstream docs |
| The degraded picture was measured on an Intel Iris Xe | KPM issue 145, via our research notes | No - from upstream docs |
| 28 sites = 18 detours + 10 byte patches; the site addresses; 9 import slots | KMRP: `docs/third-party-driver-compat.md` (section 2), read from K1DC's `kotor1.hooks.toml` | No - from upstream docs |
| Drops a `glFinish` that blocks more than 4 s on Intel Windows | Our research notes, from K1DC's release notes | No - from upstream docs |
| Version 2.0.1 (2026-10-25), MPL-2.0; turns on Soft Shadows and Frame Buffer on first run | Its release page, `LICENSE` and `INSTALLING-STANDALONE.md`; KMRP: `docs/third-party-driver-compat.md` | No - from upstream docs |
| Start-up: thread from the entry function, 5 ms / 10 s wait, each site on its own, fixed addresses for three builds; log and settings files relative to the working directory | Its source (`standalone.rs`, `hooks.rs`, `logging.rs`), read 2026-12-12 | No - code reading only |
| No start-up function for an ASI loader; its exports and imports | `llvm-readobj` on the pinned file | Yes (file inspected, not run) |
| The pinned file: 596,992 bytes, SHA-256 `E6DB3BE4...DF1CB7`, from the release zip (SHA-256 `A1B4F998...`) | Downloaded 2026-12-12, matching what we recorded on 2026-12-08; `third_party/k1dc/MANIFEST.json`; a test and the native build compare the file, the manifest and the loader's pin | Yes for the fingerprint |
| Relight installs the fix unmodified and its loader loads only the pinned file; log lines `hooks installed=28/28`, `capability ati_fragment_shader=accepted` | Our own source (`third_party/k1dc/`, `native/loader/loader.c`, `src/Relight.Core/Changes/`); KMRP: `docs/third-party-driver-compat.md` (section 4) | Installer tested on a fake game. In the real game on the Intel Arc PC (2026-12-13) the installed file was the pinned one, it loaded, and both log lines were there; it loaded in every PC test since |
| The fix's issue tracker was empty on 2026-12-12 | Codeberg | No - looked once |
| Intel's 32-bit OpenGL driver (32.0.101.8991, Intel Arc) crashes inside `glProgramStringARB` while the fix compiles its fragment programs, about 4 s after start, at a different program each start; without the fix the game ran. The cause: the driver ignores the length given and reads to the first zero byte, the compile fails, and the driver crashes in its error handling | The four crash dumps of the second PC test, read on the development Mac (kept outside this repository); the fix's published source (how it calls `glProgramStringARB`) | Seen in the real game's crash dumps (2026-12-14) |
| Relight's workaround: the fix's `GetProcAddress` slot pointed at Relight's function; fragment programs handed over as a copy with a zero byte, same length; every other name unchanged | Relight source: `native/loader/glwrap.c`, `k1dc.c`; `native/tests/host_tests.c` (a made-up fix image, the real slot search and write, a simulated driver that ignores the length); the self-test kit's test 5 | Host-tested. Seen on the real PC (2026-12-14): `k1dc nul guard in`, the counts above; test 5 passed there (1.0.0-rc.9). Relight's import reader finds the slot in the real fix image (checked for 1.0.0) |
| With the workaround the fix runs on the Intel Arc PC: no crash, every start `healthy`, its lighting back, the high settings above | The report zips and notes of the third PC test (1.0.0-rc.8), kept outside this repository | Seen on the real PC (2026-12-14) |
| `--graphics-fix auto` on everywhere since 1.0.0-rc.9 (off on Intel Arc in rc.7 and rc.8); the "Graphics card" check | Relight source: `GraphicsAdapters`, `GraphicsCardCheck`, `InstallPlanner`; `GraphicsCardTests` | Tested on a fake game |
| Hardware-mipmap side effect, 0.9 s stalls, KMRP's workaround and its condition; the workaround untested on Intel and AMD; not in Relight | KMRP: `docs/third-party-driver-compat.md` (section 5, "Hardware mipmaps"); Relight plan | No - from upstream docs (measured there on NVIDIA only); not built |
| `Grass=0` as the config-only cure; one report that it did not help | Our research notes ("Dantooine grass"; Steam discussions) | No - from upstream docs |
| KMRP never tested AMD or Intel, only launched on an RTX 3080; no report on a recent Intel Arc laptop chip exists | KMRP: `docs/third-party-driver-compat.md` (section 5, "Untested by us"); our research notes (their list of what was not found) | No - upstream says untested; absence of evidence from our searches |
| Issue 15 (crashes with some mods, only with K1DC on; closed 2026-10-19); the AA + brightness black screen was KMRP's own off-screen frame; issue 78 | KMRP: `docs/third-party-driver-compat.md` ("Reported mod interaction"), its issue list (read 2026-12-13), `CHANGELOG.md`, `docs/windows-verification-1.6.md` | No - from upstream docs |

Previous: [5. Hooks and byte patches](05-hooks-and-byte-patches.md) |
Next: [7. Widescreen](07-widescreen.md)
