# 10. How the game draws its interface, and what Relight does with it

*Status, 2026-12-14. Two pieces of Relight are described here. The **interface scaler** (version 0.3.0,
`--ui-scale`) was tried on the real PC in the third test (version 1.0.0-rc.8, an Intel Arc laptop,
2026-12-14): it enlarged the full-screen 640x480 menus, but its doubled text emptied the buttons of the
screens it did not enlarge (seen on the real PC, 2026-12-14). It is **retired for 1.0**: refused since
1.0.0-rc.9, its code kept in Relight switched off (dormant) for a later interface milestone
([ADR 0018](../adr/0018-pin-the-hud-retire-interface-scaling.md)). The **HUD pinning** (1.0.0-rc.9, `--hud`)
moves the in-game display to the screen's edges at its original size; it is new in 1.0.0-rc.9, not yet tried
on a real PC. How the game works inside comes from other people's notes; what the game's interface files hold
was read on the PC and is marked "seen in the real game's files (2026-12-13)".*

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

## What the scaler did (retired for 1.0)

Up to 1.0.0-rc.8, with `--ui-scale auto`, Relight made everything in that drawing a whole number of times
bigger: 2 on a 1920-wide screen (1920x1080, 1920x1200), 4 at 3840x2160. Whole numbers keep the game's own art
crisp. At the other widescreen sizes (1600x900, 1680x1050, 2560x1440, 2560x1600) no whole number fits, so the
scaler was not used. Since 1.0.0-rc.9 none of this is applied; the code is still in the loader, switched off.
This section describes it as it was built.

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

It runs inside the game, on the game's own thread, so it is written to be as careful as possible. The HUD
pinning (below) keeps the same rules:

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

## What the PC showed, and why the scaler is retired

Fonts are shared by every screen, but only 640x480 menus are enlarged. ADR 0014 expected large text in boxes
of the original size on the other screens. The real game did something else (seen on the real PC,
2026-12-14, with `--ui-scale auto`): **text that no longer fits its box is not drawn at all.**

```
   main menu, 800x600 (not enlarged)          popup "confirm", 290x87 (not enlarged)
   ┌────────────────────────┐                 ┌───────────────────┐
   │   ┌────────────────┐   │                 │ Load this game?   │
   │   │                │   │  <- a button    │  ┌────┐   ┌────┐  │
   │   └────────────────┘   │     with no     │  │    │   │    │  │  <- Yes and No,
   │   ┌────────────────┐   │     label       │  └────┘   └────┘  │     both blank
   │   │                │   │                 └───────────────────┘
   │   └────────────────┘   │
   └────────────────────────┘
   the text was doubled for every screen; in a box of the original size it no longer fits,
   and the game draws zero lines of it
```

The 640x480 menus were enlarged. But the main menu (800x600), the small popups
(`confirm`, 290x87; `skillinfo`) and others lost their button labels, and a game cannot be played with a
blank Yes/No question. KMRP tried the same global doubling of the fonts and abandoned it. The approaches that
work lay out every panel for the screen and fit every string to its box (KMRP; the macOS `K1WidescreenPatch`
of KotOR Patch Manager): a large system, not a fix. So for 1.0 the scaler is retired, and what a later
interface milestone would need is listed in [ADR 0018](../adr/0018-pin-the-hud-retire-interface-scaling.md).

The scaler's code stays (the hooks, the panel and font handlers, the row and line-breaker code, and their
tests, which keep running). Since 1.0.0-rc.9:

- `relight install --ui-scale` is refused with a message, and install writes no `ui`, `uifonts` or `uirows`
  line (it takes them out of an older install's `relight.cfg`);
- the loader ignores a `ui=` line written by hand and logs `ui retired: ignored`;
- on a 4K screen the advice is to play at 1920x1080, which the screen enlarges exactly twice
  ([known issues](../known-issues.md#the-interface-is-small-at-3840x2160)).

## Pinning the HUD

New in 1.0.0-rc.9, not yet tried on a real PC. At widescreen the game loads its 800x600 HUD layout
(`mipc28x6`) for every width other than 1024, 1280 and 1600, with absolute positions, so the HUD sits in the
top-left corner (chapter 7; seen on the real PC, 2026-12-14). Relight moves its controls to the screen's
edges, at their original size, with the scaler's two hooks:

```
 1. The game starts loading a layout.            <- Relight notes its name (hook at 0x0040A680)
 2. The game fills in each control's rectangle.
 3. The game calls "this panel has finished loading".   <- Relight listens here (0x0040B8F0)
 4. Relight looks at the panel. Is its layout a HUD (name starting with "mipc")? Is the game at the
    size it was set up for? Does every control look the way the notes say a control looks?
    If anything is off: leave the whole panel alone, and say why in the log.
 5. Otherwise, for each control, through the game's own "set your rectangle" function:
      left of the layout's centre: stays;  right of it: moves right by (screen width - layout width)
      above the centre: stays;             below it: moves down by (screen height - layout height)
      the size: unchanged
 6. The panel itself then covers the whole screen.
```

The rule is the one the open-source engine reone uses for its HUD. Each control keeps its distance from the
nearest edge: the minimap stays top-left, the menu buttons go top-right, the portraits bottom-left, the action
bar bottom-right. A control in the middle (the combat queue) moves with one side or stays; it is not centred.
Everything else the game draws is left as it is: the menus stay centred and at their original size.

It is on whenever widescreen is (`hud=1` in `relight\relight.cfg`); `relight install --hud original` switches
it off (`hud off in relight.cfg` in the log). The loader's log says what it did (version 8):

```
hud pinned mipc28x6 800x600 to 1920x1080: moved=N kept=M
hud control 640,8 -> 1760,8                 (one line per moved control, up to a limit)
hud not pinned: <reason>                    (not the configured size, a control not as documented, ...)
```

`relight verify` turns this into "HUD pinned to 1920x1080 (N element(s) moved)", or the reason.

What can still go wrong, to be seen on the PC: the HUD's own code keeps some positions of its own once the
layout is loaded (where the portraits sit, the minimap, the action description). Relight pins right after
loading, before that code goes on, so they should agree. If a control jumps back after a load or in a new
area, the log and a screenshot say which.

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
| With `--ui-scale auto` the text was enlarged everywhere and only the 640x480 menus with it; the 800x600 main menu and small popups (the load game's Yes/No question) lost their button labels; text that no longer fits is not drawn | The owner's report zips and notes of the third PC test (version 1.0.0-rc.8), kept outside this repository | Seen on the real PC (2026-12-14) |
| KMRP tried the same global font doubling and abandoned it | KMRP's notes and history | No - from upstream docs |
| The HUD layout is picked by width; any width but 1024, 1280 and 1600 gets `mipc28x6` (800x600) | KMRP's notes on `CSWGuiMainInterface` (`0x0068C100`) | Seen on the real PC (2026-12-14): the HUD in the top-left corner at 1920x1080 and 3840x2160 |
| The pinning rule: left/top of the centre stays, right/bottom moves by the difference, sizes unchanged | reone's `PositionRelativeToCenter`; Relight source: `native/loader/ui.c`; host tests on made-up HUD panels in `native/tests/host_tests.c`; the self-test kit's HUD test | Designed and host-tested; not yet tried on a real PC |
