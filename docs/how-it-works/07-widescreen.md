# 7. Widescreen

Getting KOTOR to look right at 1920x1080 is not one change. The game was built for a handful of 4:3 screens,
and that assumption is written into many separate places in the program. This chapter lists them and compares
the old way of changing them with Relight's.

It comes in two halves. Making the **engine** run at the size needs one small change, which Relight makes.
Making the **interface** fit the size is the large part. Relight only pins the HUD to the screen's edges and
otherwise leaves the interface at its original size ([chapter 10](10-how-the-interface-is-drawn.md)). Sharp
fonts, enlarged menus and full-size movies are not in version 1; where this chapter describes that work, read
"not built". The interface scaler that was tried is removed in 1.1.0
([ADR 0020](../adr/0020-interface-scaling-removed.md)).

The engine facts are upstream's; Relight's own change is built, inspected and unit-tested. On the one PC tried,
an Intel Arc laptop, widescreen ran with the graphics fix on and no crash, first at 1920x1080, 1920x1200 and
3840x2160 (2026-12-14), and later at all seven sizes Relight accepts (a 1.1.0 test build, 2026-12-16). What the
game's own files hold for fonts, menus and movies was read on that PC and is marked "seen in the real game's
files, 2026-12-13". Which version ran where: [testing.md](../testing.md#what-was-tested-where).

Relight has two screen shapes as equal targets: **16:9** (1920x1080, 3840x2160) and **16:10** (1920x1200). Four
more common sizes are accepted since 1.0.0-rc.7: 1600x900 and 2560x1440 (16:9), 1680x1050 and 2560x1600
(16:10). Upstream's layout rules were calibrated on one 21:9 screen (3440x1440), so 16:10 is an extrapolation we
must test ourselves, and 16:9 has only light coverage upstream ([what is unverified](#what-is-unverified)).

## The engine accepts five sizes

At start, the game reads `Width` and `Height` from `swkotor.ini` and passes them to a small function, the
validator (address `0x005F0C60`). The validator says yes to exactly five sizes: 800x600, 1024x768, 1280x960 and
1600x1200 (4:3), and 1280x1024 (5:4).

For anything else the game silently takes 800x600. Behind that is a second fallback: the game asks the display
for a mode with that size, 32-bit colour **and the refresh rate from `swkotor.ini`**, all three together. If the
display has no such mode, the game picks the mode nearest to 800x600, again without a word.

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
   set video mode (0x005F5AB0) ──► "does the display offer this size, 32-bit colour
                                      │    and this refresh rate, as one mode?"
                                      │ no
                                      ▼
                                 nearest to 800x600  (stored at 0x005F5B84)
```

No setting gets around this, which is why a config-only tool can never give widescreen.

## What Relight changes in the engine

One thing. The validator's first test is "is this 800x600?" (the fifteen bytes shown in chapter 5). Relight's
loader writes the wanted width and height over those two numbers, in memory, so the game accepts that size where
it used to accept 800x600. Everything else in the engine is left as it is.

```
   relight install --resolution native          (the screen is 1920x1200)
          │
          ├─ swkotor.ini:  Width=1920  Height=1200  RefreshRate=60   (a rate the screen offers)
          └─ relight.cfg:  width=1920  height=1200
                 │
                 ▼  at the next start, at the start gate (chapter 3)
   validator:  "800x600?"  becomes  "1920x1200?"       (two numbers, nothing else)
                 │
                 ▼
   the game reads swkotor.ini, asks the validator: yes
   the game asks the display for 1920x1200, 32-bit, 60 Hz: offered
                 │
                 ▼
   the 3D view is drawn at 1920x1200; the game's own code centres its 640x480 menus
```

That is enough because the game already draws its 3D view at any size the validator lets through, and already
centres its own menus on whatever screen it gets ([below](#menus-live-in-a-640x480-design-space)). The only
thing stopping it was the list of five.

### Why KMRP's 75-site recipe is not used

KMRP changes 75 places in the engine (its "engine recipe"). Almost all of them exist to support KMRP's
**rebuilt, full-size interface**, not to make the engine run at a size:

| KMRP's sites | What they are for | In Relight? |
|--------------|-------------------|--------|
| The validator's two numbers | Accept the size | **Yes: this is Relight's change** |
| The six 640/480 constants in the centring and mouse routines | Switch the game's own centring **off**, because KMRP's menus fill the screen | No. With the game's own menus they must stay 640 and 480, or the menus land in a corner and clicks miss |
| HUD selector fixed to one width | KMRP places the HUD itself | No. Unchanged, the game falls through to one of its own HUD layouts, and Relight moves that layout's controls to the screen's edges ([below](#the-hud-picked-by-width-pinned-by-relight)) |
| Movies (eight sites and a piece of new code) | Play videos at the running size | Not yet (below) |
| Dialogue bars, area map, minimap, lists, pop-ups, text (about 60 sites) | Scale the interface | No. That is interface work, not in version 1 |

So for a mod that keeps the game's own menus, most of that recipe would be wrong, not merely unneeded. Three of
its interface groups also derive from a project that has no licence, which Relight must not reuse.

### What you see with the engine change alone

- The 3D view fills the screen at its real size.
- Menus, the HUD and text are the game's own, at their original pixel size: small and in the middle at 1920 wide
  (smaller still at 2560), **tiny at 3840x2160**. Seen on the real PC (2026-12-14) at 1920x1080, 1920x1200 and
  3840x2160.
- The HUD sits in the **top-left corner**, because the game loads its 800x600 HUD layout at these widths (seen
  on the real PC, 2026-12-14). Relight pins it to the edges ([below](#the-hud-picked-by-width-pinned-by-relight)).
- Movies behave as in the original game: the screen switches to 640x480 for each video and back. They play, and
  the screen can flicker. Most of the videos are not 4:3: the 53 story movies are 640x272 and 5 more are
  640x360; only the three logo movies are 640x480 (seen in the real game's files, 2026-12-13). Playing them at
  full size needs a larger group of changes, for which upstream has an open "black movies" report; it is not in
  version 1.

### Seven sizes

`relight install --resolution` takes `native` (the size the screen is running at), a size such as `1920x1080`,
or `off`; the [user guide](../user-guide.md) has the commands. The rules behind it:

| Rule | Why |
|------|-----|
| Only 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 and 3840x2160 are accepted; other sizes are refused with the reason | The common 16:9 and 16:10 sizes |
| The screen must offer the size at 32-bit colour | Otherwise the game would fall back near 800x600 |
| The refresh rate written is one the screen offers at that size: 60 if offered, else the nearest | The same fallback |
| `swkotor.ini` must exist and be writable | The size lives there. Refused, not skipped |
| The loader has the same list of seven sizes | A size is never written into the game from a settings file alone (chapter 5) |
| `--resolution off` puts `Width` and `Height` back, and the loader leaves the validator alone | |
| With widescreen the HUD is pinned (`hud=1`) unless `--hud original` | [Below](#the-hud-picked-by-width-pinned-by-relight) |

`relight doctor` has a "Screen" check for what can go wrong later: the saved size or its refresh rate is not
offered by the screen now connected (a laptop moved to another monitor), a widescreen size was typed into the ini
by hand without Relight's widescreen, or the screen lacks 640x480 for the movies.

## Menus live in a 640x480 design space

The menus and their mouse handling were designed for a 640x480 screen. Call that the **design space**: the
imaginary canvas the designers laid things out on. Each menu is described by a **GUI file** (`.gui`), a data
file listing its buttons, labels and lists with positions and sizes in that space.

Upstream's reading of the code: all of the game's own sizes use one 640x480 layout, placed in the middle of the
real screen. Small helper routines convert between screen positions and design-space positions, and the numbers
640 and 480 (and their negatives) are written directly into them: two for drawing, four for working out which
part the mouse is over.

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

(The formulas are our plain-words summary of "recentring"; the exact arithmetic of each routine is in
upstream's notes, not re-derived by us.)

So with the engine change alone, 3840x2160 gives a menu the size of a postcard in the middle of a large screen,
with text too small to read. A usable game at a new size needs both halves: the engine must accept the size
(Relight's change), and the interface must be laid out and scaled for it (not in version 1).

## What must change for a full-size interface

The complete list, as upstream worked it out. Row 1 is Relight's engine change (since 0.2.0); row 10 was done in
0.1.0. Relight answers row 2 at install time instead (it checks the screen's modes, so the fallback is not
reached), and row 4 by moving the chosen layout's controls. The rest is not in version 1.

| # | Area | What the unmodified game does | What has to happen | Known sites (addresses) |
|---|------|-------------------------------|--------------------|-------------------------|
| 1 | Validator | Accepts five sizes | Accept the wanted size (**Relight, since 0.2.0**) | `0x005F0C60`; numbers at `0x005F0C65`, `0x005F0C6F` |
| 2 | Start-size fallbacks | Fall back to 800x600 twice | Fall back to something sensible (KMRP uses the desktop size) | `0x005F0FB2`, `0x005F5B84` |
| 3 | Design-space constants | 640 and 480 written into the centring and mouse routines | Replace with the real width and height, **once the menus themselves are full size** | `0x0040AA65`, `0x0040AA85`, `0x0040B6C7`, `0x0040B6DA`, `0x0040BA6C`, `0x0040BA83` |
| 4 | HUD selector | Picks one of a few ready-made HUD layouts by comparing the width with 1024, 1280 and 1600; 800x600 for any other width | Give the wanted width a defined answer (Relight instead moves the chosen layout's controls, since 1.0.0-rc.9) | `0x0068C4E3` and the two comparisons after it |
| 5 | Area map | Map picture and overlay sized by constants (512x256, 440x256) and centred with 640 and 480 | Size and centre for the real screen | `0x006928B3`, `0x006928C3`, `0x0069505C` and neighbours |
| 6 | Movies | Switches the display to 640x480 for every video clip, then back; scales the picture by width only | Stay at the running size; fit the video keeping its shape | `0x00403D6C`, `0x00403D78`, `0x005F5B3B`, `0x005F5B43`, `0x00403EAD`, `0x00403EB9`, `0x004057AC` |
| 7 | Fonts | Text is a fixed size in pixels, whatever the resolution | Scale text with the screen | font metrics, below |
| 8 | Lists, pop-ups, icons | Row heights, icon sizes, box limits are fixed pixel constants | Multiply by the scale factor | about two dozen operands, listed in upstream's tables |
| 9 | Changing size in the game's options | Rebuilds only the HUD and two boxes; other open screens keep the old size's layout | Lay the live screens out again | mode switch function at `0x005F1830` (KMRP hooks inside it at `0x005F18F6`); `SetSize` at `0x0040BE70` |
| 10 | Windows display scaling | Not declared as scaling-aware | Tell Windows the game handles scaling itself (chapter 9) | a compatibility value, not a code site |

Row 3 as bytes, for 3840x2160 (each a byte patch of the kind shown in chapter 5):

```
   meaning            before (640 / 480)        after (3840 / 2160)
   width              80 02 00 00               00 0F 00 00
   height             E0 01 00 00               70 08 00 00
   minus width        80 FD FF FF               00 F1 FF FF
   minus height       20 FE FF FF               90 F7 FF FF
```

Two details. **Movies:** the 640x480 mode switch around each video is what makes modern displays flicker, lose
signal, or minimise the game; and because the scale is computed from the width alone, a 4:3 logo on a wide
screen is blown up until its top and bottom fall off the screen. KMRP changes both. **HUD selector:** in the
KMRP version we studied, this comparison is rewritten to one fixed width (3440, its author's own screen), and
KMRP's own code then places the HUD. A build for other screens has to handle this site deliberately.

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

The width plays no part, so 1920x1080 (16:9) and 1920x1200 (16:10) get different factors although they are
equally wide, and both shapes need their own tests.

## Fonts

The game draws text from font textures: one image holding all the letters. Beside each sits a small text file,
the **TXI**, with the font's measurements (`fontheight`, `texturewidth` and others). Upstream found that the
engine computes a letter's size on screen from these numbers, not from the image: pixel height is
`fontheight x 100`. In the Steam game the fonts are TPC textures (the game's own texture format) inside
`TexturePacks/swpc_tex_gui.erf`, each with its TXI: 18 fonts, one of them a double-size `dialogfont32x32` (seen
in the real game's files, 2026-12-13).

So text can be scaled by changing the TXI numbers as the game reads them (hook at `0x00422CC1`), with no new
art. The cost: the same small image is stretched, and at `s = 3` (2160 lines) it looks blurry. Sharp text at 4K
needs larger font images; KMRP's own "HD Original" font set, under an open font licence, was considered. Neither
larger nor sharper text is in version 1: Relight's scaler doubled the font numbers for every screen, which
emptied the buttons of screens that kept their size (chapter 10).

## What the game's own interface files hold

Read from the real Steam game on the test PC on 2026-12-13; described here, nothing copied:

| What | Seen |
|------|------|
| Panels in `gui.bif` | 84; 49 of them exactly 640x480; 16 popups smaller than that |
| HUD | one file per resolution: `mipc*` and `mipc2*` for 8x6, 10x7, 12x9 and 16x12 (800x600 to 1600x1200) |
| Main menu | `mainmenu*`, all of them 800x600 |
| `patch.erf` | replaces the main menu at 800x600 and adds `mipc212x10` and `tooltip12x10` |
| Widescreen layouts | none |
| Movies | 53 story movies at 640x272, 5 at 640x360, the three logo movies at 640x480 |

So the game has no layout of its own for any wide screen. Apart from 800, the HUD widths are the three the HUD
selector compares with. Relight touches only the HUD layouts (`mipc*`), and only to move their controls; the
menus, popups and the main menu are left as they are.

## The HUD: picked by width, pinned by Relight

The HUD (the minimap, the menu buttons, the party portraits, the action bar, the combat queue) comes from one of
the game's own layouts. When the HUD is built (`CSWGuiMainInterface`, at `0x0068C100`), the game picks the layout
by the screen's width:

```
   screen width ──► 1024 ──► mipc210x7   (1024x768)
                ├─► 1280 ──► mipc212x9   (1280x960)
                ├─► 1600 ──► mipc216x12  (1600x1200)
                └─► any other width ──► mipc28x6  (800x600)
```

The layout's positions are absolute pixels. So at 1920x1080 the game loads the 800x600 layout and draws it
unchanged: the whole HUD in the top-left 800x600 of the screen (seen on the real PC, 2026-12-14, at 1920x1080 and
3840x2160). Only 1600x900 among Relight's sizes gets another layout, the 1600x1200 one, which is taller than the
screen.

Since 1.0.0-rc.9 Relight moves the layout's controls to the screen's edges, in memory, right after the layout is
loaded, each at its original size. The rule, and how it was found from the game's own larger layouts, is in
[chapter 10](10-how-the-interface-is-drawn.md#pinning-the-hud).

## The old way and the in-memory way

| | Old: UniWS + High Resolution Menus | In memory: KMRP, and Relight |
|---|---|---|
| Where the change is made | Bytes of the exe file on disk | The running process (chapters 4, 5) |
| Works on the Steam exe | No. Needs a replaced exe (chapter 3) | Yes |
| Engine side | UniWS rewrites the validator numbers and the HUD selector | KMRP: the same sites and many more (the table above). Relight: the validator numbers only, byte-guarded |
| Menu side | High Resolution Menus (by ndix UR, GPL-3) rewrites the ten 640/480 constants and ships ready-made `.gui` sets, one per resolution, copied into `Override` | KMRP: menus laid out at run time (next section). Relight: the game's own menus |
| Sizes | One size per patched exe; switching means patching again and swapping the file set | Any size the display offers; can change in the game's options |
| Fonts | Not scaled. Tiny at 4K | KMRP: scaled through the TXI numbers. Relight 1.0: not scaled |
| Movies | With UniWS's movie edits they go black; without, they play small in the middle | KMRP: fitted to the screen with no display switch (rarely tested). Relight: as in the original game |
| Reported limits | Minimum 1440x900; mouse clicks misaligned at 2560x1440 and 4K; some screens not covered | See [what is unverified](#what-is-unverified) |

The old tools are also our maps: their byte sites, published years ago, are how the community first learned where
these constants are (chapter 8).

## Menus laid out at run time

KMRP first shipped a full set of rewritten `.gui` files for each of dozens of resolutions. In its version 1.6
(2026-11-13) it replaced most of that with what its author calls Live Adaptive Layout. When a screen size is made
ready, the mod takes whichever `.gui` file the game would load (the game's own, or another mod's) and writes an
adjusted copy for the current screen, computed from rule tables (what stretches, what keeps its shape, how lists
fit their rows, pixel-sized things scaled by `s`). The copies go to the mod's own cache folder, which it registers
with the game (hook at `0x00407230`): nothing is placed in `Override`, and nothing ships per resolution.

Upstream's figures: 73 of the game's 85 GUI files are laid out this way; the HUD is placed by a separate table in
code. It was seen working in the game at 3440x1440 only, and its rules are partly derived from High Resolution
Menus' hand-made layouts (GPL-3) and partly hand-tuned for 3440x1440.

This is what makes "no custom menu files" possible, and the most expensive part to carry over: in KMRP the layout
code is entangled with an asset pack that Relight will not ship, so a port would have to re-plumb it and write a
small asset manager of its own. Our code review also noted a multi-second freeze on first use in upstream's cache
building, which a new design must avoid.

## What is unverified

| Question | State |
|----------|-------|
| The seven sizes in the game | All seven ran on the one PC tested (a 1.1.0 test build, on a 16:10 and a 16:9 screen, 2026-12-16, as reported from that test). Upstream: 3840x2160 explicitly untested in game; 16:10 mostly unverified on Windows; 16:9 checked on Steam in the main menu, character creation, options and one movie. At 3840x2160 the interface is tiny, as expected. By the HUD selector's rule, 1600x900 gets the 1600x1200 layout and the others the 800x600 one |
| The HUD pinned to the screen's edges | Seen on the one PC tested; the history and the rule's limits are in [chapter 10](10-how-the-interface-is-drawn.md#pinning-the-hud). A HUD from a mod's layout files has not been tried |
| Intel or AMD graphics | Not tested at all upstream. With Relight: one Intel Arc PC (chapter 6); AMD and NVIDIA not tried |
| The HUD built from the game's own files without KMRP's art | Claimed in upstream code comments; not demonstrated |
| Steam start-up race (chapter 3) | A late patch means the widescreen size is rejected and the game runs at 800x600. Relight's start gate is built for this. It was reached in the real game on the one PC tested (2026-12-13), and widescreen applied there from 2026-12-14. If it is missed, `relight verify` says "too late" |
| Does 16:9 show more of the scene, or crop it? | Unknown. Upstream's notes do not say whether the 3D view widens or loses top and bottom. To be seen on the PC |
| Changing the size in the game's own options | Once the validator accepts the size, the game's options screen may offer it and switch live. Relight has done nothing about that path; untested |
| Anti-aliasing at large sizes | Upstream records a black rectangle (1600x1200) in some set-ups, not reproduced by them. To be looked for on the PC |
| Movies | Upstream has an open report of black movies on one Windows 7 / AMD set-up. On the one PC tested (2560x1440, 2026-12-17) the first start after a fresh install stayed black once while the movies' sound played, and Windows recorded an "Application Hang" 25 s after the start. Every later start was normal, none stayed black in the next PC check (2026-12-18), and the cause is not proven ([known issues](../known-issues.md#movies-are-black-with-widescreen)) |
| Arithmetic at our sizes | Our code review found no number overflow at 3840x2160 and no rounding fault specific to 1920x1200. That was reading, not running |

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| The five accepted sizes; 800x600 fallbacks at `0x005F0FB2`, `0x005F5B84`; function addresses | KMRP: `reverse-engineering/resolution-switch.md` (section 9) | No - from upstream docs |
| Validator number sites `0x005F0C65`, `0x005F0C6F` (file `0x1F0C65`, `0x1F0C6F`) | KMRP: `docs/windows-engine-source.md`; our research notes | Synthetic file only |
| The game needs size, 32-bit colour and refresh rate to match one display mode | KMRP: `reverse-engineering/resolution-switch.md` (the mode-setting function at `0x0070D220`) | No - from upstream docs |
| One 640x480 layout drawn in the middle of the screen; the six 640/480 sites and their functions; map sites | KMRP: `reverse-engineering/resolution-switch.md` (sections 3 and 6); High Resolution Menus `hires_patcher.pl` via our research notes | Synthetic file only (file offsets written in a stand-in by our earlier script) |
| Byte values for 3840, 2160 and their negatives | Our research notes | Synthetic file only |
| HUD selector compares with 1024, 1280, 1600 at `0x0068C4E3`; KMRP fixes it to 3440 | KMRP: `reverse-engineering/binary-inventory.md`, `docs/windows-engine-source.md`; UniWS `patches.ini` via our research notes | No - from upstream docs |
| At any other width the HUD loads `mipc28x6` (800x600) with absolute positions, so it sits in the top-left corner; the stock game falls through to its own layouts without the selector patch | KMRP's reverse-engineering notes on `CSWGuiMainInterface` (`0x0068C100`) and its 75 sites (KMRP's notes describe its modified exe, so the stock behaviour is an inference) | Seen on the real PC (2026-12-14) at 1920x1080 and 3840x2160 |
| What KMRP's 75 sites are each for; the centring sites switch the game's centring off | Our reading of KMRP `src/engine/windows-sites.json`, `tools/build_windows_engine.py`, `reverse-engineering/resolution-switch.md` (section 3), 2026-12-12 | No - code reading only |
| Three of KMRP's interface groups derive from an unlicensed project | Our reading of KMRP's notes on the dialogue bars, list rows and minimap | No - from upstream docs |
| Movies switch to 640x480; three operand pairs; width-only scaling at `0x004057AC` | KMRP: `reverse-engineering/movies.md`, `reverse-engineering/resolution-switch.md` (section 9) | No - from upstream docs |
| What the game rebuilds on a size change; mode switch `0x005F1830`, KMRP's hook at `0x005F18F6` | KMRP: `reverse-engineering/resolution-switch.md` (sections 2 to 4), `reverse-engineering/runtime-resolution-preview.md` | No - upstream says sections 1 to 4 were not traced in a running game |
| `s = max(1, H/720)` and the values at 1080, 1440, 2160; `s` at 1920x1200 | KMRP: `docs/universal-resolution-math.md` ("Executable fields"); our arithmetic | No - from upstream docs; arithmetic only |
| Font size comes from TXI numbers; `fontheight x 100` pixels; hook `0x00422CC1`; scaled original fonts look blurry at 2160 lines | KMRP: `reverse-engineering/font.md`, `reverse-engineering/font-atlases.md`; our review of KMRP's design | No - from upstream docs |
| The fonts (18 TPC textures with TXI in `swpc_tex_gui.erf`); the panels, HUD and main menu files; the movies' sizes | The real Steam game, read on the test PC | Seen in the real game's files (2026-12-13) |
| UniWS and High Resolution Menus behaviour and limits | Our research notes (WSGF; DeadlyStream file 1159) | No - from upstream docs |
| Live Adaptive Layout: 73 of 85 files; seen in game at 3440x1440 only; adjusted copies in a cache folder registered with the game (hook `0x00407230`); calibration carried from 21:9 as a ratio | KMRP: `docs/live-adaptive-layout.md`; our review of `src/controller-native/K1RuntimeAssets.cpp` and `macos/tools/kmrp-guiadapt.c` | No - from upstream docs and code reading |
| 3840x2160 untested in game; 16:10 mostly unverified; Intel/AMD untested | KMRP: `docs/universal-resolution-math.md` ("Validation status"), `docs/kpm-edition.md` (section 7); our review of upstream's notes | No - upstream says untested |
| Relight changes the validator's two numbers and nothing else in the engine | Relight source: `native/loader/patches.c` (group `wide`); `native/tests/host_tests.c` (`test_wide`, golden bytes for four of the seven sizes, the two numbers checked at each) | Unit-tested; built and inspected; seen on the real PC (2026-12-14) at 1920x1080, 1920x1200 and 3840x2160, with saving and loading in the same test |
| The seven sizes (1600x900, 1680x1050, 2560x1440 and 2560x1600 added to the first three) | Relight plan; `native/loader/cfg.c`, `GameFiles`; `native/tests/host_tests.c`, `WidescreenTests`, the contract cases in `tests/contract/cfg` | Unit-tested and tested on a fake game. 2560x1440 ran in the game on 2026-12-14; all seven with a 1.1.0 test build (2026-12-16) |
| `--resolution`: the screen must offer the size, the refresh rate is one it offers, refusal when the ini cannot be written, `off` puts the old values back; the "Screen" check | Relight source: `InstallPlanner`, `ScreenCheck`; `WidescreenTests` | Tested on a fake game |
| Reading the screen's modes on Windows (`EnumDisplaySettings`) | Relight source: `WindowsDisplayModes` | Our own code; it ran on the one PC tested (install read the screen's modes there for each size) |
| Full-size movies, enlarged menus and HD fonts are not in version 1; the interface scaler is removed and the HUD pinned instead | Relight's plan; [ADR 0018](../adr/0018-pin-the-hud-retire-interface-scaling.md), [ADR 0020](../adr/0020-interface-scaling-removed.md) | Decided (2026-12-14; removed 2026-12-16) |

Previous: [6. Why it looks wrong on Intel](06-why-it-looks-wrong-on-intel.md) |
Next: [8. How the game was reverse engineered](08-how-the-game-was-reverse-engineered.md)
