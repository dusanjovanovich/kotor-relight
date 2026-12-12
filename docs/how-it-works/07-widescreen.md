# 7. Widescreen

Status: short chapter, written 2026-12-12 (M1). **Expanded in M3** (engine changes) **and M4** (menus, HUD,
fonts). The engine facts are upstream's. Nothing in this chapter is built or tested by us yet.

Relight has two screen shapes as equal, first-class targets: **16:9** (1920x1080 and 3840x2160) and
**16:10** (1920x1200). These are the least tested sizes upstream. Upstream's layout rules were calibrated on
one 21:9 screen (3440x1440). 16:10 is therefore an extrapolation that we must test ourselves, and 16:9 has
only light coverage upstream (M3, M4). See the last section.

Getting KOTOR to draw at 1920x1080 is not one change. The game was built for a handful of 4:3 screens, and
that assumption is written into many separate places in the program. This chapter lists them and compares
the old way of changing them with the way Relight plans to.

## The engine accepts five sizes

At start, the game reads `Width` and `Height` from `swkotor.ini` and passes them to a small function, the
validator (address `0x005F0C60`). The validator says yes to exactly five sizes:

| Accepted size | Shape |
|---------------|-------|
| 800x600 | 4:3 |
| 1024x768 | 4:3 |
| 1280x960 | 4:3 |
| 1280x1024 | 5:4 |
| 1600x1200 | 4:3 |

For anything else the game silently takes 800x600. There is a second fallback behind it: if the display
does not offer the chosen size as a real mode with 32-bit colour, the game picks the mode nearest to
800x600.

```
   swkotor.ini: Width=1920 Height=1080
          │
          ▼
   read settings (0x005F0CE0) ──► validator (0x005F0C60): "is 1920x1080 one of my five?"
                                      │ no
                                      ▼
                                 use 800x600  (number stored at 0x005F0FB2)
                                      │
                                      ▼
   set video mode (0x005F5AB0) ──► "does the display offer this mode?"
                                      │ no
                                      ▼
                                 nearest to 800x600  (stored at 0x005F5B84)
```

No setting gets around this. It is the reason a config-only tool can never give widescreen.

## Menus live in a 640x480 design space

The menus and their mouse handling were designed for a 640x480 screen. Call that the **design space**: the
imaginary canvas the designers laid things out on. Each menu is described by a **GUI file** (`.gui`), a data
file listing its buttons, labels and lists with positions and sizes in that space.

Upstream's reading of the code: all of the game's own sizes use one 640x480 layout, placed in the middle of
the real screen. The program contains small helper routines that convert between screen positions and
design-space positions, and the numbers 640 and 480 (and their negatives) are written directly into those
routines.

```
   real screen, e.g. 1600x1200                      what the helper routines assume
  ┌────────────────────────────────────────┐
  │                                        │        offset_x = (screen_width  - 640) / 2
  │          ┌──────────────────┐          │        offset_y = (screen_height - 480) / 2
  │          │  menu, laid out  │          │
  │          │  for 640x480     │          │        a mouse click at screen (x, y) is the
  │          │                  │          │        design-space point (x - offset_x,
  │          └──────────────────┘          │                            y - offset_y)
  │                                        │
  └────────────────────────────────────────┘        640 and 480 are constants in the code
```

(The formulas are our plain-words summary of what "recentring" means; the exact arithmetic of each routine
is in upstream's notes, not re-derived by us.)

If you only make the engine accept 3840x2160, the result is a menu the size of a postcard in the middle of
a large screen, with text too small to read. Making the game usable at a new size therefore has two halves:
the engine must accept and use the size (M3), and the interface must be laid out and scaled for it (M4).

## What must change

| # | Area | What the unmodified game does | What has to happen | Known sites (addresses) |
|---|------|-------------------------------|--------------------|-------------------------|
| 1 | Validator | Accepts five sizes | Accept the wanted size | `0x005F0C60`; numbers at `0x005F0C65`, `0x005F0C6F` |
| 2 | Start-size fallbacks | Fall back to 800x600 twice | Fall back to something sensible (KMRP uses the desktop size) | `0x005F0FB2`, `0x005F5B84` |
| 3 | Design-space constants | 640 and 480 written into the centring and mouse routines | Replace with the real width and height | `0x0040AA65`, `0x0040AA85`, `0x0040B6C7`, `0x0040B6DA`, `0x0040BA6C`, `0x0040BA83` |
| 4 | HUD selector | Picks one of a few ready-made HUD layouts by comparing the width with 1024, 1280 and 1600 | Give the wanted width a defined answer | `0x0068C4E3` and the two comparisons after it |
| 5 | Area map | Map picture and overlay sized by constants (512x256, 440x256) and centred with 640 and 480 | Size and centre for the real screen | `0x006928B3`, `0x006928C3`, `0x0069505C` and neighbours |
| 6 | Movies | Switches the display to 640x480 for every video clip, then back; scales the picture by width only | Stay at the running size; fit the video keeping its shape | `0x00403D6C`, `0x00403D78`, `0x005F5B3B`, `0x005F5B43`, `0x00403EAD`, `0x00403EB9`, `0x004057AC` |
| 7 | Fonts | Text is a fixed size in pixels, whatever the resolution | Scale text with the screen | font metrics, below |
| 8 | Lists, pop-ups, icons | Row heights, icon sizes, box limits are fixed pixel constants | Multiply by the scale factor | about two dozen operands, listed in upstream's tables |
| 9 | Changing size in the game's options | Rebuilds only the HUD and two boxes; other open screens keep the old size's layout | Lay the live screens out again | mode switch function at `0x005F1830` (KMRP hooks inside it at `0x005F18F6`); `SetSize` at `0x0040BE70` |
| 10 | Windows display scaling | Not declared as scaling-aware | Tell Windows the game handles scaling itself (chapter 9) | a compatibility value, not a code site |

Row 3 as bytes, for 3840x2160. Each is a byte patch of the kind shown in chapter 5:

```
   meaning            before (640 / 480)        after (3840 / 2160)
   width              80 02 00 00               00 0F 00 00
   height             E0 01 00 00               70 08 00 00
   minus width        80 FD FF FF               00 F1 FF FF
   minus height       20 FE FF FF               90 F7 FF FF
```

Two details worth knowing:

- **Movies.** The 640x480 mode switch around each video is what makes modern displays flicker, lose
  signal, or minimise the game. And because the scale is computed from the width alone, a 4:3 logo on a
  wide screen is blown up until its top and bottom fall off the screen. KMRP changes both.
- **HUD selector.** In the KMRP version we studied, this comparison is rewritten to one fixed width (3440,
  its author's own screen), and the HUD is then placed by KMRP's own code. A build for other screens has to
  handle this site deliberately.

## One scale factor

Upstream scales pixel-sized things by a single rule based on the screen height:

```
   s = max(1, H / 720)
```

| Screen | H | s | A 56-pixel inventory row becomes |
|--------|---|---|----------------------------------|
| 800x600 | 600 | 1.0 | 56 |
| 1920x1080 | 1080 | 1.5 | 84 |
| 1920x1200 | 1200 | 1.667 (computed by us from the rule) | not listed upstream |
| 3440x1440 | 1440 | 2.0 | 112 |
| 3840x2160 | 2160 | 3.0 | 168 |

The rule uses the height only; the width plays no part in it. So 1920x1080 (16:9) and 1920x1200 (16:10)
get different factors although they are equally wide, and both of our shapes need their own tests.

## Fonts

The game draws text from font textures: one image holding all the letters. Beside each sits a small text
file, the **TXI**, with the font's measurements (`fontheight`, `texturewidth` and others). Upstream found
that the engine computes a letter's size on screen from these numbers, not from the image: pixel height is
`fontheight x 100`.

So text can be scaled by changing the TXI numbers as the game reads them (hook at `0x00422CC1`), with no
new art. The cost: the same small image is stretched. At `s = 3` (2160 lines) it looks blurry. Sharp text at
4K needs larger font images. Relight's plan (M4) is to use KMRP's own "HD Original" font set, which is under
an open font licence; it is the one planned exception to "no custom images".

## The old way and the in-memory way

| | Old: UniWS + High Resolution Menus | In memory: KMRP, and Relight's plan |
|---|---|---|
| Where the change is made | Bytes of the exe file on disk | The running process (chapters 4, 5) |
| Works on the Steam exe | No. Needs a replaced exe (chapter 3) | Yes |
| Engine side | UniWS rewrites the validator numbers and the HUD selector | The same sites and more (the table above), each byte-guarded |
| Menu side | High Resolution Menus (by ndix UR, GPL-3) rewrites the ten 640/480 constants and ships ready-made `.gui` sets, one per resolution, copied into `Override` | Menus laid out at run time (next section) |
| Sizes | One size per patched exe; switching means patching again and swapping the file set | Any size the display offers; can change in the game's options |
| Fonts | Not scaled. Tiny at 4K | Scaled through the TXI numbers; HD font set planned |
| Movies | With UniWS's movie edits they go black; without, they play small in the middle | Fitted to the screen with no display switch (upstream; rarely tested) |
| Reported limits | Minimum 1440x900; mouse clicks misaligned at 2560x1440 and 4K; some screens not covered | See "unverified" below |

The old tools are also our maps: their byte sites, published years ago, are how the community first learned
where these constants are (chapter 8).

## Menus laid out at run time

KMRP first shipped a full set of rewritten `.gui` files for each of dozens of resolutions. In its version
1.6 (2026-11-13) it replaced most of that with what its author calls Live Adaptive Layout: when a screen
size is made ready, the mod takes whichever `.gui` file the game would load - the game's own, or one from
another mod - and writes an adjusted copy for the current screen, computed from rule tables.

```
   the file the game would load:  "inventory.gui"  (640x480 design space)
          │
          ▼  read by the mod while the game runs
   rule table for this screen:  what stretches, what keeps its shape,
          │                     how lists fit their rows
          ▼
   an adjusted copy for the real screen (e.g. 1920x1200), pixel-sized things scaled by s,
   kept in the mod's own cache folder
          │
          ▼  the mod registers that folder with the game (hook at 0x00407230)
   the game loads the adjusted copy - nothing is placed in Override, nothing ships per resolution
```

| Fact (upstream) | Value |
|-----------------|-------|
| GUI files in the game | 85 |
| Laid out by this shared path | 73 |
| HUD | placed by a separate table in code |
| Where it was seen working in the game | at 3440x1440 only |
| Origin of the rules | partly derived from High Resolution Menus' hand-made layouts (GPL-3), partly hand-tuned for 3440x1440 |

This is what lets Relight plan for "no custom menu files". It is also the most expensive part to carry
over: in KMRP the layout code is entangled with an asset pack that Relight will not ship, so M4 has to
re-plumb it and write a small asset manager of its own. Our code review also noted a multi-second freeze on
first use in upstream's cache building, which the new design must avoid.

## What is unverified

| Question | State |
|----------|-------|
| 3840x2160 in the game | Upstream: explicitly untested in game. Its bug list has open or recent 4K layout issues. |
| 16:10 (1920x1200) | A first-class target for Relight, equal to 16:9. Mostly unverified on Windows upstream. The layout rules were calibrated on a 21:9 screen (3440x1440) and carried to other shapes as a ratio, so 16:10 is an extrapolation that we must test ourselves (M4). |
| 16:9 (1920x1080) | A first-class target. The best-covered of our three sizes: Steam was checked there in the main menu, character creation, options and one movie. Not gameplay. |
| Intel or AMD graphics | Not tested at all upstream. |
| The HUD built from the game's own files without KMRP's art | Claimed in upstream code comments; not demonstrated. |
| Steam start-up race (chapter 3) | A late patch means the widescreen size is rejected and the game starts at 800x600. |
| Movies | Upstream has an open report of black movies on one Windows 7 / AMD setup. |
| Arithmetic at our sizes | Our code review found no number overflow at 3840x2160 and no rounding fault specific to 1920x1200. That was reading, not running. |

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| The five accepted sizes; 800x600 fallbacks at `0x005F0FB2`, `0x005F5B84`; function addresses | KMRP: `reverse-engineering/resolution-switch.md` (section 9) | No - from upstream docs |
| Validator number sites `0x005F0C65`, `0x005F0C6F` (file `0x1F0C65`, `0x1F0C6F`) | KMRP: `docs/windows-engine-source.md`; research archive (F2) | Synthetic file only |
| One 640x480 layout drawn in the middle of the screen | KMRP: `reverse-engineering/resolution-switch.md` (section 3) | No - from upstream docs |
| The six 640/480 sites and their functions; map sites | KMRP: `reverse-engineering/resolution-switch.md` (section 6); High Resolution Menus `hires_patcher.pl` via research archive | Synthetic file only (file offsets written in a stand-in by our earlier script) |
| Byte values for 3840, 2160 and their negatives | Research archive (F2) | Synthetic file only |
| HUD selector compares with 1024, 1280, 1600 at `0x0068C4E3`; KMRP fixes it to 3440 | KMRP: `reverse-engineering/binary-inventory.md`, `docs/windows-engine-source.md`; UniWS `patches.ini` via research archive | No - from upstream docs |
| Movies switch to 640x480; three operand pairs; width-only scaling at `0x004057AC` | KMRP: `reverse-engineering/movies.md`, `reverse-engineering/resolution-switch.md` (section 9) | No - from upstream docs |
| What the game rebuilds on a size change; mode switch `0x005F1830`, KMRP's hook at `0x005F18F6` | KMRP: `reverse-engineering/resolution-switch.md` (sections 2 to 4), `reverse-engineering/runtime-resolution-preview.md` | No - upstream says sections 1 to 4 were not traced in a running game |
| `s = max(1, H/720)` and the values at 1080, 1440, 2160 | KMRP: `docs/universal-resolution-math.md` ("Executable fields") | No - from upstream docs |
| `s` at 1920x1200 | Our arithmetic | Arithmetic only |
| Font size comes from TXI numbers; `fontheight x 100` pixels; hook `0x00422CC1` | KMRP: `reverse-engineering/font.md`, `reverse-engineering/font-atlases.md`; our architecture report | No - from upstream docs |
| Scaled original fonts look blurry at 2160 lines | Our architecture report (reading of KMRP source and docs) | No - from upstream docs |
| UniWS and High Resolution Menus behaviour and limits | Research archive (F2; WSGF, DeadlyStream file 1159) | No - from upstream docs |
| Live Adaptive Layout: 73 of 85 files; seen in game at 3440x1440 only | KMRP: `docs/live-adaptive-layout.md` | No - from upstream docs |
| Adjusted copies go to a cache folder registered with the game (hook `0x00407230`) | Our architecture report (reading of KMRP `src/controller-native/K1RuntimeAssets.cpp`) | No - code reading only |
| Layout calibration carried from 21:9 as a ratio | Our bug hunt (KMRP `macos/tools/kmrp-guiadapt.c`) | No - code reading only |
| 3840x2160 untested in game; 16:10 mostly unverified; Intel/AMD untested | KMRP: `docs/universal-resolution-math.md` ("Validation status"), `docs/kpm-edition.md` (section 7); our RE-notes report | No - upstream says untested |
| 16:9 and 16:10 are both first-class targets (1920x1080, 3840x2160, 1920x1200) | Relight plan (owner's decision, 2026-12-12) | Not built yet; no size tested by us |
| Engine changes in M3, interface in M4, HD Original fonts | Relight plan | Not built yet |

Previous: [6. Why it looks wrong on Intel](06-why-it-looks-wrong-on-intel.md) |
Next: [8. How the game was reverse engineered](08-how-the-game-was-reverse-engineered.md)
