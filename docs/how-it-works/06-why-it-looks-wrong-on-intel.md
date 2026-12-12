# 6. Why it looks wrong on Intel

Status: short chapter, written 2026-12-12 (M1). **Expanded in M2**, when the fix is installed and tested for
the first time. Everything here comes from the fix's author (Synchro) and from KMRP's notes. Nobody in
either project reports a test on our target chip, the Intel Arc 140V.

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

How Relight plans to use it (M2): bundled **unmodified**, as the author's released binary, pinned by its
SHA-256, with its licence and a pointer to its source. Loaded as a patch by the loader of chapter 4 (it
needs loader version 0.7.2 or later). Relight will not rebuild or alter it.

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

For Relight: the workaround is planned as part of our own DLL (M3). M2 ships K1DC without it. How much the
stall matters without KMRP's large art files is not established. The workaround itself is untested on Intel
and AMD.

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
| K1DC on an Intel Arc 140V | No report found anywhere. Synchro's Intel results come from testers' logs on other Intel chips. |
| K1DC on Intel or AMD, tested by KMRP | "We have not tested AMD or Intel at all" (KMRP). KMRP ran it only on an NVIDIA RTX 3080 and did not compare the picture before and after. |
| K1DC arriving late on Steam (chapter 3) | It must be in place before the game sets up its renderer. Whether it always is, on Steam, is not established. |
| The mipmap workaround on Intel | Untested upstream. |
| K1DC with content mods | KMRP's maintainer reports crashes when loading some areas with certain mods, only with K1DC on (KMRP issue 15, open). Cause unmeasured. |
| Anti-aliasing with a non-default brightness setting | A black screen was reported in this combination (K1DC interplay); details not established by us. |

The first real test will be on the owner's laptop in M2. Until then, treat this chapter as a description of
what should happen.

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
| Log lines `hooks installed=28/28`, `capability ati_fragment_shader=accepted` | Research archive (Part 3, step 1 facts); KMRP: `docs/third-party-driver-compat.md` (section 4) | No - from upstream docs |
| Version 2.0.1 (2026-10-25), MPL-2.0, needs loader 0.7.2 or later | KMRP: `docs/third-party-driver-compat.md` ("How it is installed", section 9) | No - from upstream docs |
| Hardware-mipmap side effect, 0.9 s stalls, the workaround and its condition | KMRP: `docs/third-party-driver-compat.md` (section 5, "Hardware mipmaps") | No - from upstream docs (measured there on NVIDIA only) |
| The workaround on Intel or AMD | same | No - upstream says untested |
| `Grass=0` as the config-only cure; one report that it did not help | Research archive (Part 1, "Dantooine grass"; Steam discussions) | No - from upstream docs |
| KMRP never tested AMD or Intel; only launched on an RTX 3080 | KMRP: `docs/third-party-driver-compat.md` (section 5, "Untested by us") | No - upstream says untested |
| No Arc 140V report exists | Research archive (F3; "Not found" list in Part 1) | No - absence of evidence from our searches |
| Issue 15: crashes with some mods only with K1DC on | KMRP: `docs/third-party-driver-compat.md` ("Reported mod interaction") | No - from upstream docs |
| Relight bundles K1DC unmodified in M2; workaround in M3 | Relight plan | Not built yet |

Previous: [5. Hooks and byte patches](05-hooks-and-byte-patches.md) |
Next: [7. Widescreen](07-widescreen.md)
