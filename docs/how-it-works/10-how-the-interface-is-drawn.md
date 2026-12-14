# 10. How the game draws its interface, and how Relight enlarges it

*Status, 2026-12-14: built in version 0.3.0 without seeing the game, and not yet tried in the
game. (In the second test on a real Windows PC every start with Relight's changes applied crashed, for
two causes found later in the crash dumps, neither of them the scaler; the scaler needs widescreen, and it
was not switched on there. See
[known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc).) In version 1
the scaler is experimental and opt-in (`--ui-scale auto`). How the game works inside comes from other
people's notes; what the game's interface files hold was read on that PC and is marked "seen in the real
game's files (2026-12-13)". What Relight does with it has only been tested against made-up data. "First
wave" below means what is built; no second wave is planned before a test on a real PC has shown
what the scaler really does in the game.*

## Menus are small drawings on a big sheet

The game's menus were drawn for a screen of 640 by 480 dots. Each menu is described in a small
file (a ".gui" file) that lists its parts: buttons, labels, lists. Every part has a rectangle:
how far from the left, how far from the top, how wide, how high.

When the screen is bigger than 640x480, the game does not stretch the menu. It draws the same
640x480 drawing in the middle:

```
 screen 1920 x 1200
 ┌──────────────────────────────────────────────┐
 │                                              │
 │              ┌──────────────┐                │
 │              │   640 x 480  │  <- the menu,  │
 │              │     menu     │     original   │
 │              └──────────────┘     size       │
 │                                              │
 └──────────────────────────────────────────────┘
   left edge of the menu = (1920 - 640) / 2
```

That sum is in the game's code, with the numbers 640 and 480 written into it in six places: two
for drawing, four for working out which part the mouse is over.

## What Relight changes

Relight makes everything in that drawing a whole number of times bigger: 2 on a 1920-wide
screen (1920x1080, 1920x1200), 4 at 3840x2160. Whole numbers keep the game's own art crisp. At the
other widescreen sizes (1600x900, 1680x1050, 2560x1440, 2560x1600) no whole number fits, so the
scaler is not used and the interface keeps its original size.

```
 1. The game loads a menu and fills in each part's rectangle from the file.
 2. The game calls "this panel has finished loading".   <- Relight listens here
 3. Relight looks at the panel. Is it exactly 640x480? Is the game at the size it was set up for?
    Does every part look the way the notes say a part looks? If anything is off: leave it alone.
 4. Otherwise it asks each part, through the game's own "set your rectangle" function,
    to take a rectangle 2 (or 4) times larger. Each part then arranges its own insides.
 5. The six numbers 640 / 480 in the game's code were changed to 1280 / 960 beforehand,
    so the game centres the bigger drawing and the mouse still lands on the right part.
```

Text is separate. Letters come from font pictures, and each font has a small table of
measurements (how high a line is, how wide the picture counts as). Relight multiplies those
measurements by the same whole number when the game reads them, so text grows with the menus.
The letters themselves are the game's own, enlarged dot for dot: the right size, a little blocky.

## How the game ends up calling Relight

Steps 2 and 3 need the game to call a function of Relight's. That is done with a "call site"
(chapter 5 explains plain patches; this is the third kind):

```
 the game's function                         Relight's wrapper (made at run time)
 ┌──────────────────────┐                    ┌──────────────────────────────────────┐
 │ jmp ─────────────────┼───────────────────►│ save the flags and every register    │
 │ (first instructions  │                    │ call Relight's C function            │
 │  were here)          │                    │ put every register and the flags back│
 │ rest of the function │◄───────────────────┼ run the first instructions           │
 └──────────────────────┘      jump back     │ that were replaced                   │
                                             └──────────────────────────────────────┘
```

The game's own instructions run only after everything is back as it was, so the game cannot
tell the difference, except that its panel is now bigger.

## The rules Relight's function keeps

It runs inside the game, on the game's own thread, so it is written to be as careful as possible:

| Rule | Why |
|---|---|
| Look at everything first; change nothing unless all of it is as expected | A half-enlarged menu would be worse than a small one |
| Only a panel that is exactly 640x480 | That is the one kind that can be recognised with certainty |
| Never the same panel or font twice | Twice would make it four times too big |
| No files, no memory requests, no waiting | Any of them could stall or deadlock the game |
| No decimal-number arithmetic | The game may be in the middle of its own; font numbers are doubled by changing one field of their binary form |
| Leave a note, do not write the log | Notes go to a fixed list in memory; Relight's own thread writes them to the log every few seconds |

## Which panels the rule reaches

The game's own files on the owner's PC (seen in the real game's files, 2026-12-13) show how far "exactly
640x480" goes:

```
   gui.bif: 84 panels
   ├── 49 exactly 640x480 ........ the scaler can enlarge these
   ├── 16 popups, smaller ........ left alone by the exact-640x480 rule
   └── the rest, among them:
       HUD:        mipc*, mipc2*  one file per size, 8x6 .. 16x12 (800x600 .. 1600x1200)
       main menu:  mainmenu*      all 800x600
   patch.erf: a new 800x600 main menu, plus mipc212x10 and tooltip12x10
   none of them is laid out for a wide screen
```

The fonts the measurements belong to are TPC textures in `TexturePacks/swpc_tex_gui.erf`, each with its
TXI: 18 fonts, one of them a double-size `dialogfont32x32` (seen in the real game's files, 2026-12-13).

## What the first wave does not do

Fonts are shared by every screen, but only 640x480 menus are enlarged. So with the scaler on,
some screens have large text in boxes of the original size:

- the main menu (its layout files are all 800x600, not 640x480);
- the in-game display (health bars, action buttons, minimap), which comes as one layout per
  size (800x600 to 1600x1200, none wide) whose parts have to be pinned to the screen's corners instead of
  being centred;
- popups (16 of them are smaller than 640x480), tooltips, the dialogue bars, the area map;
- frames and scrollbars of enlarged parts keep their original thickness.

These wait for a real run. The log lists every panel the game loaded, its size, its layout file
and whether it was enlarged or why not: that list is what any further work would be built from.
Whether there is any is decided once the scaler has been tried on a real PC.

## How we know

| Claim | Source | Verified by us? |
|---|---|---|
| Menus are 640x480 drawings centred by `x - (W - 640) / 2`, with 640/480 at six addresses | KMRP's reverse-engineering notes; the same six numbers are what the older High Resolution Menus patcher changes | No. The bytes are checked before they are changed; a mismatch means nothing is changed |
| "Panel finished loading" is at `0x0040B8F0`; a part's rectangle is at +4, its "set rectangle" function is the second in its table | KMRP's notes and source | No. Relight checks what it can (the table lies in the game, the function in the game's code, the part belongs to the panel) and leaves the panel alone otherwise |
| Text size depends only on five font measurements | KMRP's notes; the open reimplementations reone and xoreos read fonts the same way | No |
| 84 panels in `gui.bif`, 49 exactly 640x480, 16 smaller popups; HUD (`mipc*`, `mipc2*`) and main menu (`mainmenu*`, 800x600) one file per resolution; none widescreen | The owner's Steam game, read on the PC | Seen in the real game's files (2026-12-13) |
| Fonts: TPC textures with TXI measurements in `TexturePacks/swpc_tex_gui.erf`, 18 of them, incl. `dialogfont32x32` | The owner's Steam game, read on the PC | Seen in the real game's files (2026-12-13) |
| The wrapper restores everything before the game's instructions run | Our unit tests check the generated bytes one by one | Yes, as bytes. Not yet as a running program |
| The function refuses anything unexpected and never acts twice | Our unit tests, against made-up memory laid out as the notes describe | Yes, against made-up memory only |
