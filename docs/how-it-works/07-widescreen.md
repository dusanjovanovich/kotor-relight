# 7. Widescreen

Getting KOTOR to look right at 1920x1080 is not one change. The game was built for a handful of 4:3
screens, and that assumption is written into many separate places in the program. This chapter lists them
and compares the old way of changing them with Relight's.

It comes in two halves. Making the **engine** run at the size turned out to need one small change, which
Relight makes. Making the **interface** fit the size is the large part. Relight only pins the HUD to the
screen's edges and otherwise leaves the interface at its original size (chapter 10).

The engine facts here are upstream's; Relight's own widescreen change is built, inspected and unit-tested.
The interface half (menus, HUD, fonts) describes what upstream worked out. What Relight itself does for the
interface is small. Since 1.0.0-rc.9 it pins the HUD to the screen's edges at its original size
([below](#the-hud-picked-by-width-pinned-by-relight), and [chapter 10](10-how-the-interface-is-drawn.md)).
Its interface scaler was tried and is removed in 1.1.0 ([ADR 0020](../adr/0020-interface-scaling-removed.md)).
Sharp fonts, enlarged menus and full-size movies are not in version 1. Where this chapter talks of later
interface work, read "not built".

What the real PC showed:

- In the second test (version 1.0.0-rc.5, 2026-12-13) every start with Relight's changes applied crashed, for
  two causes that were not widescreen (chapters 3 and 6).
- **In the third test (version 1.0.0-rc.8, the same Intel Arc laptop, 2026-12-14) widescreen worked at
  1920x1080, 1920x1200 and 3840x2160, with the graphics fix on and no crash.** It also showed the HUD in the
  top-left corner and a tiny interface at 3840x2160 (below).
- In the fourth test (version 1.0.0-rc.9, 2026-12-14) the HUD was pinned at 1920x1080, 1920x1200 and
  2560x1440. It was the first time 2560x1440 ran in the game.
- What the game's own files hold for fonts, menus and movies was read on that PC too. It is marked "seen in
  the real game's files, 2026-12-13".

Relight has two screen shapes as equal, first-class targets: **16:9** (1920x1080 and 3840x2160) and
**16:10** (1920x1200). Since 1.0.0-rc.7 four more common sizes are accepted: 1600x900 and 2560x1440 (16:9),
1680x1050 and 2560x1600 (16:10). These are the least tested sizes upstream. Upstream's layout rules were
calibrated on one 21:9 screen (3440x1440). So 16:10 is an extrapolation that we must test ourselves, and
16:9 has only light coverage upstream. See "What is unverified" below.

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

For anything else the game silently takes 800x600. There is a second fallback behind it: the game asks
the display for a mode with that size, 32-bit colour **and the refresh rate from `swkotor.ini`**, all
three together. If the display has no such mode, the game picks the mode nearest to 800x600, again without
a word.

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

No setting gets around this. It is the reason a config-only tool can never give widescreen.

## What Relight changes in the engine

One thing. The validator's first test is "is this 800x600?" (the fifteen bytes shown in chapter 5).
Relight's loader writes the wanted width and height over those two numbers, in memory, so the game accepts
that size where it used to accept 800x600. Everything else in the engine is left as it is.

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

Why so little is enough: the game already knows how to draw its 3D view at any size the validator lets
through, and it already centres its own menus on whatever screen it gets (next section). The only thing
stopping it was the list of five.

### Why KMRP's 75-site recipe is not used

KMRP changes 75 places in the engine (its "engine recipe"). Reading what each one is for showed that almost
all of them exist to support KMRP's **rebuilt, full-size interface**, not to make the engine run at a size:

| KMRP's sites | What they are for | In Relight? |
|--------------|-------------------|--------|
| The validator's two numbers | Accept the size | **Yes: this is Relight's change** |
| The six 640/480 constants in the centring and mouse routines | Switch the game's own centring **off**, because KMRP's menus fill the screen | No. With the game's own menus they must stay 640 and 480, or the menus land in a corner and clicks miss. They belong to a full-size interface |
| HUD selector fixed to one width | KMRP places the HUD itself | No. Unchanged, the game falls through to one of its own HUD layouts; since 1.0.0-rc.9 Relight moves that layout's controls to the screen's edges instead ([below](#the-hud-picked-by-width-pinned-by-relight)) |
| Movies (eight sites and a piece of new code) | Play videos at the running size | Not yet (below) |
| Dialogue bars, area map, minimap, lists, pop-ups, text (about 60 sites) | Scale the interface | No. That is interface work, not in version 1 |

So for a mod that keeps the game's own menus, most of that recipe would be wrong, not merely unneeded.
Three of its interface groups also derive from a project that has no licence, which Relight must not reuse
(any later interface work must work those out independently or leave them).

### What you see with the engine change alone

- The 3D view fills the screen at its real size.
- Menus, the HUD and text are the game's own, at their original pixel size: small and in the middle at
  1920x1080 and 1920x1200 (and smaller still in the screen at 2560x1440 and 2560x1600), **tiny at
  3840x2160**. Seen on the real PC (2026-12-14) at 1920x1080, 1920x1200 and 3840x2160.
- The HUD is not in the middle but in the **top-left corner**: the game loads its 800x600 HUD layout at these
  widths ([below](#the-hud-picked-by-width-pinned-by-relight)). Seen on the real PC (2026-12-14). Since
  1.0.0-rc.9 Relight pins it to the screen's edges (seen on the real PC, 2026-12-14).
- Movies behave as in the original game: the screen switches to 640x480 for each video and back. They play,
  and the screen can flicker. Most of the videos are not 4:3 at all: the 53 story movies are 640x272 and 5 more are
  640x360; only the three logo movies are 640x480 (seen in the real game's files, 2026-12-13). Playing them at the full size needs a larger group of changes that upstream has an
  open "black movies" report for; it is not in version 1.

### Seven sizes

`relight install --resolution` takes `native` (the size the screen is running at), a size such as
`1920x1080`, or `off`. Without the option, an install keeps what was set up before, and a first install
leaves the size alone.

| Rule | Why |
|------|-----|
| Only 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600 and 3840x2160 are accepted | The common 16:9 and 16:10 sizes. 1920x1080, 1920x1200 and 3840x2160 were the first targets; the other four were added in 1.0.0-rc.7 for a test PC with a 2560x1440 screen. Other sizes are refused with the reason. 1920x1080, 1920x1200, 2560x1440 and 3840x2160 ran in the game first (seen on the real PC, 2026-12-14); all seven with a 1.1.0 test build (2026-12-16) |
| With widescreen, the HUD is pinned to the screen's edges (`hud=1`), at every size | Since 1.0.0-rc.9 ([below](#the-hud-picked-by-width-pinned-by-relight)); `--hud original` leaves it as the game lays it out. The interface scaler (by a whole number) is removed (1.1.0) |
| The screen must offer the size at 32-bit colour | Otherwise the game would fall back near 800x600 |
| The refresh rate written is one the screen offers at that size: 60 if offered, else the nearest | The same fallback. This also corrected version 0.1.0, which always wrote 60 |
| `swkotor.ini` must exist and be writable | The size lives there. Refused, not skipped |
| The loader has the same list of seven sizes | A size is never written into the game from a settings file alone (chapter 5) |
| `--resolution off` | Puts `Width` and `Height` back to what they were, and the loader leaves the validator alone |

`relight doctor` has a "Screen" check for the cases that show up later: the saved size is not offered by
the screen now connected (a laptop moved to another monitor), the refresh rate is not offered, a widescreen
size was typed into the ini by hand without Relight's widescreen, or the screen lacks 640x480 for the
movies.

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
a large screen, with text too small to read. That is exactly the state with Relight's engine change alone.
Making the game usable at a new size therefore has two halves: the engine must accept and use the size
(Relight's change, seen working in the game at four sizes), and the interface must be laid out and scaled
for it (not in version 1; chapter 10 covers what Relight built).

## What must change for a full-size interface

This is the complete list, as upstream worked it out. Row 1 is Relight's engine change (since 0.2.0). Row
10 was done in 0.1.0. Row 2 Relight answers at install time instead (it checks the screen's modes, so the
fallback is not reached). Row 4 Relight answers by moving the chosen layout's controls. The rest is not in
version 1 (the scaler that covered part of rows 3, 7 and 8 is removed; chapter 10).

| # | Area | What the unmodified game does | What has to happen | Known sites (addresses) |
|---|------|-------------------------------|--------------------|-------------------------|
| 1 | Validator | Accepts five sizes | Accept the wanted size (**Relight, since 0.2.0**) | `0x005F0C60`; numbers at `0x005F0C65`, `0x005F0C6F` |
| 2 | Start-size fallbacks | Fall back to 800x600 twice | Fall back to something sensible (KMRP uses the desktop size) | `0x005F0FB2`, `0x005F5B84` |
| 3 | Design-space constants | 640 and 480 written into the centring and mouse routines | Replace with the real width and height, **once the menus themselves are full size** | `0x0040AA65`, `0x0040AA85`, `0x0040B6C7`, `0x0040B6DA`, `0x0040BA6C`, `0x0040BA83` |
| 4 | HUD selector | Picks one of a few ready-made HUD layouts by comparing the width with 1024, 1280 and 1600; 800x600 for any other width | Give the wanted width a defined answer (Relight instead moves the chosen layout's controls to the screen's edges, since 1.0.0-rc.9) | `0x0068C4E3` and the two comparisons after it |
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

Two details:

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
4K needs larger font images. KMRP's own "HD Original" font set, which is under an open font licence, was
considered for that. It is not in version 1, and neither is larger text: Relight's scaler doubled the font
numbers for every screen, which emptied the buttons of screens that kept their size (chapter 10), and is
removed.

In the Steam game the fonts are TPC textures (the game's own texture format) inside
`TexturePacks/swpc_tex_gui.erf`, each with its TXI measurements: 18 fonts, one of them a double-size
`dialogfont32x32` (seen in the real game's files, 2026-12-13).

## What the game's own interface files hold

We read the real Steam game's files on the test PC on 2026-12-13. They are described here; nothing was
copied:

| What | Seen |
|------|------|
| Panels in `gui.bif` | 84; 49 of them exactly 640x480; 16 popups smaller than that |
| HUD | one file per resolution: `mipc*` and `mipc2*` for 8x6, 10x7, 12x9 and 16x12 (800x600 to 1600x1200) |
| Main menu | `mainmenu*`, all of them 800x600 |
| `patch.erf` | replaces the main menu at 800x600 and adds `mipc212x10` and `tooltip12x10` |
| Widescreen layouts | none |
| Movies | 53 story movies at 640x272, 5 at 640x360, the three logo movies at 640x480 |

So the game has no layout of its own for any wide screen. Apart from 800, the HUD widths are the
three the HUD selector compares with (above). Relight touches only the HUD layouts (`mipc*`), and only to
move their controls (next section); the menus, popups and the main menu are left as they are.

## The HUD: picked by width, pinned by Relight

The HUD (the minimap, the menu buttons, the party portraits, the action bar, the combat queue) comes from one
of the game's own layouts. When the HUD is built (`CSWGuiMainInterface`, at `0x0068C100`), the game picks the
layout by the screen's width:

```
   screen width ──► 1024 ──► mipc210x7   (1024x768)
                ├─► 1280 ──► mipc212x9   (1280x960)
                ├─► 1600 ──► mipc216x12  (1600x1200)
                └─► any other width ──► mipc28x6  (800x600)
```

The layout's positions are absolute pixels. So at 1920x1080 the game loads the 800x600 layout and draws it
unchanged: the whole HUD in the top-left 800x600 of the screen (seen on the real PC, 2026-12-14, at 1920x1080
and 3840x2160). Only 1600x900 among Relight's sizes gets another layout, the 1600x1200 one, which is taller
than the screen.

Since 1.0.0-rc.9, right after the HUD's layout has been loaded, Relight moves its controls in memory, each
at its original size. The rule of 1.0.0 has three columns across and two halves down. With the layout
`w x h` and the screen `W x H`:

```
   for each control of the HUD:
     its middle in the left third of the layout    ──► stays
     its middle in the middle third                ──► moves right by (W - w) / 2
     its middle in the right third                 ──► moves right by W - w
     its top in the upper half                     ──► stays
     its top in the lower half                     ──► moves down by H - h
     its size                                      ──► unchanged, with one exception:
     it reaches from the left third into the right ──► not moved across; made wider by W - w
                                                       (and taller by H - h, if it lies across
                                                       the middle line)

   800x600 layout on a 1920x1080 screen: right-hand controls move 1120 to the right,
   controls in the middle 560, bottom controls 480 down

   ┌──────────────────────────────────────────────┐
   │ minimap                         menu buttons │
   │                                              │
   │                                              │
   │ portraits        combat queue     action bar │
   └──────────────────────────────────────────────┘
```

So a control near an edge keeps its distance from that edge, and what the game put in the middle of the bottom
row (the combat queue) stays together, in the middle. A control that reaches across the layout (the combat
message, the box the target arrows move in) is stretched to the screen's width instead of moved. Where the
layout is larger than the screen (1600x1200 at 1600x900), the bottom controls move up.

This is how the game's own HUD layouts for 1024x768, 1280x960 and 1600x1200 differ from its 800x600 one: applied
to the 800x600 layout, the rule puts all 108 controls within a few pixels of where those layouts have them
(checked against the game's files on the development machine).

The first rule, in 1.0.0-rc.9, had two halves across (the rule of the open-source engine reone) and no
stretching. It was seen on the real PC (2026-12-14) at 1920x1080, 1920x1200 and 2560x1440: the HUD ran along
the edges, and the game played. But the combat queue lies across the middle of the layout, so its icon went to
the right edge alone and left an empty circle behind. The rule, the checks and the log are in chapter 10 and
[ADR 0018](../adr/0018-pin-the-hud-retire-interface-scaling.md).

## The old way and the in-memory way

| | Old: UniWS + High Resolution Menus | In memory: KMRP, and Relight |
|---|---|---|
| Where the change is made | Bytes of the exe file on disk | The running process (chapters 4, 5) |
| Works on the Steam exe | No. Needs a replaced exe (chapter 3) | Yes |
| Engine side | UniWS rewrites the validator numbers and the HUD selector | KMRP: the same sites and many more (the table above). Relight: the validator numbers only, byte-guarded |
| Menu side | High Resolution Menus (by ndix UR, GPL-3) rewrites the ten 640/480 constants and ships ready-made `.gui` sets, one per resolution, copied into `Override` | Menus laid out at run time (next section) |
| Sizes | One size per patched exe; switching means patching again and swapping the file set | Any size the display offers; can change in the game's options |
| Fonts | Not scaled. Tiny at 4K | KMRP: scaled through the TXI numbers. Relight 1.0: not scaled |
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
over: in KMRP the layout code is entangled with an asset pack that Relight will not ship, so a port has
to re-plumb it and write a small asset manager of its own. Our code review also noted a multi-second freeze on
first use in upstream's cache building, which the new design must avoid.

## What is unverified

| Question | State |
|----------|-------|
| 3840x2160 in the game | Upstream: explicitly untested in game. With Relight: runs (seen on the real PC, 2026-12-14); the interface is tiny, as expected. |
| 16:10 (1920x1200) | A first-class target for Relight, equal to 16:9. Mostly unverified on Windows upstream. With Relight: runs (seen on the real PC, 2026-12-14). |
| 16:9 (1920x1080) | A first-class target. Upstream: Steam was checked there in the main menu, character creation, options and one movie. With Relight: runs (seen on the real PC, 2026-12-14). |
| 1600x900, 1680x1050, 2560x1440, 2560x1600 | Added in 1.0.0-rc.7. 2560x1440 runs (seen on the real PC, 2026-12-14, with 1.0.0-rc.9); all four, with the other three sizes, on a 16:10 and a 16:9 screen (1.1.0-rc.1, 2026-12-16, as reported from that test). By the HUD selector's rule, 1600x900 gets the 1600x1200 layout and the others the 800x600 one. |
| The HUD pinned to the screen's edges | Seen on the real PC (2026-12-14, version 1.0.0-rc.9, the first rule) at 1920x1080, 1920x1200 and 2560x1440; one flaw, the combat queue's icon alone at the right edge. The rule of 1.0.0 (three columns) is checked against the game's own layout files and was seen on the same PC with 1.0.0-rc.10 at 2560x1440 and 1920x1200: the queue whole, in the middle. A HUD from a mod's layout files has not been tried. |
| Intel or AMD graphics | Not tested at all upstream. With Relight: one Intel Arc PC (chapter 6); AMD and NVIDIA not tried. |
| The HUD built from the game's own files without KMRP's art | Claimed in upstream code comments; not demonstrated. |
| Steam start-up race (chapter 3) | A late patch means the widescreen size is rejected and the game runs at 800x600. Relight's start gate is built for this and was reached in the real game in the second PC test (2026-12-13) and the third, where widescreen then applied (seen on the real PC, 2026-12-14). If it is missed, `relight verify` says "too late". |
| Does 16:9 show more of the scene, or crop it? | Unknown. Upstream's notes do not say whether the 3D view widens or loses top and bottom. To be seen on the PC. |
| Changing the size in the game's own options | Once the validator accepts the size, the game's options screen may offer it and switch live. Relight has done nothing about that path; untested. |
| Anti-aliasing at large sizes | Upstream records a black rectangle (1600x1200) in some set-ups, not reproduced by them. To be looked for on the PC. |
| Movies | Upstream has an open report of black movies on one Windows 7 / AMD setup. In the second PC test (Intel Arc) the widescreen starts with the graphics fix on crashed in Intel's OpenGL driver 3-4 s in; the crash dumps put the crash inside the graphics fix's shader compiling, not in the movies (chapter 6). In the third, widescreen ran without a crash; how the movies looked was not recorded. In the PC check of loader 12 (2026-12-17, 2560x1440) the first start after a fresh install stayed black while the movies' sound played; Windows recorded an "Application Hang" 25 s after the start (read 2026-12-18). Every later start was normal, and no start stayed black in the PC check of loader 13 (2026-12-18); the cause is not proven ([known issues](../known-issues.md#movies-are-black-with-widescreen)). |
| Arithmetic at our sizes | Our code review found no number overflow at 3840x2160 and no rounding fault specific to 1920x1200. That was reading, not running. |

## What Relight built for the interface

Two things, both in [chapter 10](10-how-the-interface-is-drawn.md).

- The interface scaler (0.3.0, `--ui-scale`) enlarged the full-screen menus and doubled all text. On the real
  PC it emptied the buttons of the screens it did not enlarge, and it was retired for 1.0. Its second attempt
  (1.1.0-rc.1) failed too, and loader 12 removes it.
- The HUD pinning (1.0.0-rc.9, `--hud`, above) moves the HUD's controls to the screen's edges. It was seen on
  the real PC (2026-12-14) under its first rule, and got a three-column rule in 1.0.0.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| The five accepted sizes; 800x600 fallbacks at `0x005F0FB2`, `0x005F5B84`; function addresses | KMRP: `reverse-engineering/resolution-switch.md` (section 9) | No - from upstream docs |
| Validator number sites `0x005F0C65`, `0x005F0C6F` (file `0x1F0C65`, `0x1F0C6F`) | KMRP: `docs/windows-engine-source.md`; our research notes | Synthetic file only |
| One 640x480 layout drawn in the middle of the screen | KMRP: `reverse-engineering/resolution-switch.md` (section 3) | No - from upstream docs |
| The six 640/480 sites and their functions; map sites | KMRP: `reverse-engineering/resolution-switch.md` (section 6); High Resolution Menus `hires_patcher.pl` via our research notes | Synthetic file only (file offsets written in a stand-in by our earlier script) |
| Byte values for 3840, 2160 and their negatives | Our research notes | Synthetic file only |
| HUD selector compares with 1024, 1280, 1600 at `0x0068C4E3`; KMRP fixes it to 3440 | KMRP: `reverse-engineering/binary-inventory.md`, `docs/windows-engine-source.md`; UniWS `patches.ini` via our research notes | No - from upstream docs |
| At any other width the HUD loads `mipc28x6` (800x600) with absolute positions, so it sits in the top-left corner | KMRP's reverse-engineering notes on `CSWGuiMainInterface` (`0x0068C100`) | Seen on the real PC (2026-12-14): the HUD in the top-left corner at 1920x1080 and 3840x2160 |
| Widescreen at 1920x1080, 1920x1200 and 3840x2160 runs with the graphics fix on; saving and loading worked in the same test | The report zips and notes of the third PC test (version 1.0.0-rc.8), kept outside this repository | Seen on the real PC (2026-12-14) |
| The first HUD pinning rule (1.0.0-rc.9: left/top of the centre stays, right/bottom moves by the difference, sizes unchanged) | reone's `PositionRelativeToCenter`; the report zips and photos of the fourth PC test (version 1.0.0-rc.9), kept outside this repository | Seen on the real PC (2026-12-14) at 1920x1080, 1920x1200 and 2560x1440; the combat queue's icon alone at the right edge |
| The HUD rule of 1.0.0 (three columns, two halves, stretching); it lands all 108 controls of the 800x600 layout within a few pixels of the game's own 1024x768, 1280x960 and 1600x1200 layouts | Relight source: `native/loader/ui.c` (`hud_place`), `native/tests/host_tests.c`; the game's own HUD layout files, read on the development machine | Host-tested, checked against the real game's files, and seen in the game on the one PC tested (1.0.0-rc.10, at 2560x1440 and 1920x1200) |
| Movies switch to 640x480; three operand pairs; width-only scaling at `0x004057AC` | KMRP: `reverse-engineering/movies.md`, `reverse-engineering/resolution-switch.md` (section 9) | No - from upstream docs |
| What the game rebuilds on a size change; mode switch `0x005F1830`, KMRP's hook at `0x005F18F6` | KMRP: `reverse-engineering/resolution-switch.md` (sections 2 to 4), `reverse-engineering/runtime-resolution-preview.md` | No - upstream says sections 1 to 4 were not traced in a running game |
| `s = max(1, H/720)` and the values at 1080, 1440, 2160 | KMRP: `docs/universal-resolution-math.md` ("Executable fields") | No - from upstream docs |
| `s` at 1920x1200 | Our arithmetic | Arithmetic only |
| Font size comes from TXI numbers; `fontheight x 100` pixels; hook `0x00422CC1` | KMRP: `reverse-engineering/font.md`, `reverse-engineering/font-atlases.md`; our review of KMRP's design | No - from upstream docs |
| The fonts are TPC textures with TXI measurements in `TexturePacks/swpc_tex_gui.erf`; 18 fonts, incl. a double-size `dialogfont32x32` | The real Steam game, read on the test PC | Seen in the real game's files (2026-12-13) |
| 84 panels in `gui.bif`, 49 exactly 640x480, 16 smaller popups; HUD and main menu one file per resolution (`mipc*`, `mipc2*` 8x6 to 16x12, `mainmenu*` all 800x600; `patch.erf` adds `mipc212x10`, `tooltip12x10`); none widescreen | The real Steam game, read on the test PC | Seen in the real game's files (2026-12-13) |
| Movies: 53 at 640x272, 5 at 640x360, the three logos at 640x480 | The real Steam game, read on the test PC | Seen in the real game's files (2026-12-13) |
| Scaled original fonts look blurry at 2160 lines | Our review of KMRP's design (reading of its source and docs) | No - from upstream docs |
| UniWS and High Resolution Menus behaviour and limits | Our research notes (WSGF; DeadlyStream file 1159) | No - from upstream docs |
| Live Adaptive Layout: 73 of 85 files; seen in game at 3440x1440 only | KMRP: `docs/live-adaptive-layout.md` | No - from upstream docs |
| Adjusted copies go to a cache folder registered with the game (hook `0x00407230`) | Our review of KMRP's design (reading of `src/controller-native/K1RuntimeAssets.cpp`) | No - code reading only |
| Layout calibration carried from 21:9 as a ratio | Our review of upstream's code (KMRP `macos/tools/kmrp-guiadapt.c`) | No - code reading only |
| 3840x2160 untested in game; 16:10 mostly unverified; Intel/AMD untested | KMRP: `docs/universal-resolution-math.md` ("Validation status"), `docs/kpm-edition.md` (section 7); our review of upstream's notes | No - upstream says untested |
| 16:9 and 16:10 are both first-class targets (1920x1080, 3840x2160, 1920x1200) | Relight plan | All three ran in the game (seen on the real PC, 2026-12-14) |
| 1600x900, 1680x1050, 2560x1440 and 2560x1600 accepted too | Relight plan; `native/loader/cfg.c`, `GameFiles`; `native/tests/host_tests.c`, `WidescreenTests`, the contract cases in `tests/contract/cfg` | Unit-tested and tested on a fake game. 2560x1440 ran in the game (seen on the real PC, 2026-12-14); all four with a 1.1.0 test build (2026-12-16) |
| Relight changes the validator's two numbers and nothing else in the engine | Relight source: `native/loader/patches.c` (group `wide`); `native/tests/host_tests.c` (`test_wide`, golden bytes for four of the seven sizes, the two numbers checked at each) | Unit-tested; built and inspected; in the second PC test the widescreen starts with the graphics fix on crashed in Intel's OpenGL driver (chapter 6); in the third, widescreen worked at 1920x1080, 1920x1200 and 3840x2160 (seen on the real PC, 2026-12-14) |
| What KMRP's 75 sites are each for; the centring sites switch the game's centring off | Our reading of KMRP `src/engine/windows-sites.json`, `tools/build_windows_engine.py`, `reverse-engineering/resolution-switch.md` (section 3), 2026-12-12 | No - code reading only |
| Without the HUD-selector patch the game falls through to one of its own HUD layouts at other widths | The same reading; KMRP's notes describe its modified exe, so the stock behaviour is an inference | Seen on the real PC (2026-12-14): the 800x600 layout at 1920x1080 and 3840x2160 |
| The game needs size, 32-bit colour and refresh rate to match one display mode | KMRP: `reverse-engineering/resolution-switch.md` (the mode-setting function at `0x0070D220`) | No - from upstream docs |
| `--resolution`: the seven sizes, the screen must offer the size, the refresh rate is one the screen offers, refusal when the ini cannot be written, `off` puts the old values back | Relight source: `InstallPlanner`; `WidescreenTests` | Tested on a fake game |
| The "Screen" check in `relight doctor` | Relight source: `ScreenCheck`; `WidescreenTests.Doctor_warns_when_the_screen_cannot_show_what_the_game_is_set_to` | Tested on a fake game |
| Reading the screen's modes on Windows (`EnumDisplaySettings`) | Relight source: `WindowsDisplayModes` | Our own code. It ran on the one PC tested (install read the screen's modes there for each size); not checked beyond that |
| Three of KMRP's interface groups derive from an unlicensed project | Our reading of KMRP's notes on the dialogue bars, list rows and minimap | No - from upstream docs |
| Full-size movies, enlarged menus and HD fonts are not in version 1; the interface scaler is removed and the HUD pinned instead | Relight's plan for version 1; [ADR 0018](../adr/0018-pin-the-hud-retire-interface-scaling.md), [ADR 0020](../adr/0020-interface-scaling-removed.md) | Decided (2026-12-14; removed 2026-12-16) |

Previous: [6. Why it looks wrong on Intel](06-why-it-looks-wrong-on-intel.md) |
Next: [8. How the game was reverse engineered](08-how-the-game-was-reverse-engineered.md)
