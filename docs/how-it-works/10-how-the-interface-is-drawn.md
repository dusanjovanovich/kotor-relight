# 10. How the game draws its interface, and what Relight does with it

*Status: version 1.0.0, and the change for 1.1.0 (not released; loader version 11). Two pieces of Relight are
described here. The **interface scaler** (version 0.3.0, `--ui-scale`) was tried on the real PC in the third
test (version 1.0.0-rc.8, an Intel Arc laptop, 2026-12-14): it enlarged the full-screen 640x480 menus, but its
doubled text emptied the buttons of the screens it did not enlarge (seen on the real PC, 2026-12-14). It was
**retired for 1.0** (refused from 1.0.0-rc.9 to 1.0.0; [ADR 0018](../adr/0018-pin-the-hud-retire-interface-scaling.md)).
For 1.1.0 it comes back as an **experiment**, off by default, built on a census of every panel in the game's
own interface files ([ADR 0019](../adr/0019-interface-scaling-from-a-census.md)). That scaler is built and
checked by unit tests on made-up memory and in a stand-in game. Its first run in the real game (1.1.0-rc.1,
2026-12-16) failed: it stopped at the first panel, and clicks then landed beside the buttons (the end of
this chapter). The **HUD pinning** (1.0.0-rc.9, `--hud`)
moves the in-game display to the screen's edges at its original size. It was seen on the real PC with
1.0.0-rc.9 (2026-12-14) at 1920x1080, 1920x1200 and 2560x1440, under that version's rule, which left one flaw
(an empty circle in the combat queue). The rule 1.0.0 ships has three columns and is described below; it was
seen on the same PC with 1.0.0-rc.10 (2026-12-15) at 2560x1440 and 1920x1200. How the
game works inside comes from other people's notes; what the game's interface files hold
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

## What the first scaler did (up to 1.0.0-rc.8)

Up to 1.0.0-rc.8, with `--ui-scale auto`, Relight made everything in that drawing a whole number of times
bigger: 2 on a 1920-wide screen (1920x1080, 1920x1200), 4 at 3840x2160. Whole numbers keep the game's own art
crisp. At the other widescreen sizes (1600x900, 1680x1050, 2560x1440, 2560x1600) no whole number fits, so the
scaler was not used. From 1.0.0-rc.9 to 1.0.0 none of this was applied. This section describes it as it was
built; [the scaler of 1.1.0](#the-scaler-of-110-experimental-every-panel-from-a-census) below keeps its hooks and
changes the rules.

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
| Only a panel that is exactly 640x480 (up to rc.8); from 1.1.0 only a panel whose name and rectangle are on the census list | That is what can be recognised with certainty |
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

## What the PC showed, and why the scaler was retired for 1.0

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

The scaler's code stayed (the hooks, the panel and font handlers, the row and line-breaker code, and their
tests). From 1.0.0-rc.9 to 1.0.0 (loaders 8 to 10):

- `relight install --ui-scale` was refused with a message, and install wrote no `ui`, `uifonts` or `uirows`
  line (it took them out of an older install's `relight.cfg`);
- the loader ignored a `ui=` line written by hand and logged `ui retired: ignored`;
- on a 4K screen the advice was to play at 1920x1080, which the screen enlarges exactly twice
  ([known issues](../known-issues.md#the-interface-is-small-at-3840x2160)). Without the experiment, it still is.

## The scaler of 1.1.0 (experimental): every panel from a census

The PC test showed the rule that matters: the fonts are shared by every panel, so **every panel that shows
text must be enlarged by the same whole number, or its labels go blank**. A box and its font enlarged by the
same whole number keep every fit. So the scaler of loader 11 starts from a list of every panel the game has.

**The census.** `eng/gui-census.py` reads the game's own interface files (on the development machine; nothing
of them is in this repository) and writes `native/loader/ui_census.h`: each panel's layout name, its kind and
its rectangle. 86 panels: 45 full-screen 640x480 menus, 17 popups inside the 640x480 frame, 5 main menus
(800x600), 11 HUD layouts, 6 tooltip panels, and 2 the scaler leaves alone (a full-screen fade and a panel
with no controls).

**The factor.** One whole number per screen size, so that the largest panels (the 800x600 main menu and HUD)
fit:

| Screen | Factor (`ui=` in `relight.cfg`) |
|---|---|
| 2560x1440, 2560x1600 | 2 |
| 3840x2160 | 3 |
| 1600x900, 1680x1050, 1920x1080, 1920x1200 | none: `on` is refused |

1920x1200 has no factor yet. Under one reading of how the game centres the main menu, the 800x600 main menu
enlarged x2 (1600x1200) would be cut at the bottom. `observe` on a real PC is to settle it.

**What happens to a panel**, with `relight install --ui-scale on`:

```
 1. The game starts loading a layout.                 <- Relight notes its name
 2. The game calls "this panel has finished loading". <- Relight listens here
 3. Is the name on the census list, with the census's rectangle? Is the game at the size it was set up for?
    Does every control look the way the notes say?
      on the list, and the census leaves it alone ... the panel stays as it is
      on the list, everything as expected .......... every control and the panel x factor, all or none
      anything else ................................ STOP for the rest of this game session
 4. The HUD: x factor, then pinned to the screen's edges (the three-column rule below, on the larger layout).
 5. The six numbers 640 / 480 in the game's code become 640 x factor / 480 x factor, so the game centres the
    larger frame and the mouse lands on the right part.
```

**Stopping.** A panel that is not on the list, a panel whose rectangle is not the census's, or a HUD layout the
census does not list stops the enlarging for the rest of that session. The fonts are set back to their own
size at once, so no text is larger than its box (panels already enlarged keep their size, with text of the
original size). The log says which panel and why:

```
ui stopped: its layout is not on the census list (panel somename 0,0,640,480 controls=12); fonts set back: 4
```

**Text goes in last.** The row heights of lists (`uirows`) and the cure for the game's line-breaker (`uiwrap`)
go in first; the fonts only if the row heights did. Without them, enlarged text in a row of the original size is
what goes blank, or sends the line-breaker into an endless loop.

**Observe first.** `relight install --ui-scale observe` changes nothing. At any widescreen size it writes one
line for each panel the game builds, with what the census says of it, so a PC session can check the list
against the running game before `on`:

```
ui observing
ui seen inventory 0x... 0,0,640,480 controls=21 flags=0x02 census=menu
ui seen control 0x... 10,20,100,30 screen=2560x1440     (the panel's first control)
```

The crash guard has one interface step. The scaler's and observe's code runs on every panel for the whole
session, so the loader writes `applying ui` before their hooks go in, and a session with that line that ends
without `exit` (a crash at any time, even long after `healthy`, or the game ended from Task Manager) keeps the
interface and the HUD pinning off (`ui=off` in the log's first line); so does a start that died within five
seconds of the HUD's first change. A plain `relight install` resets the guard but leaves the interface off;
`--ui-scale on` or `observe` tries it again.

A few more stops, each with its `ui stopped:` reason: a panel loaded on another thread or inside one of our
calls ("a panel loaded where the scaler could not see it"), and an enlarged HUD that would not fit the screen
(the HUD is then pinned at its own size). After a stop, the numbers the scaler changed as its group went in
stay enlarged for the rest of the session: they are written into the game's code once, before the game runs,
and code is not written again while it runs.

**What the real game showed** (1.1.0-rc.1, 2026-12-16, the owner's PC). Observe at 2560x1440 and 1920x1200 saw
38 and 37 panels; the census knew every one but `computercamera`, which the game sizes to the screen. With `on`
the scaler stopped at the very first panel, `tooltip6x4`: the game builds it before its interface manager knows
the screen, and the first control reports `screen=0x0`, which the scaler read as "not at the configured size".
The fonts went back and every panel kept its own size, but clicks landed beside the buttons. How, is not yet settled: by our reading of the code, the six numbers of `ui` (four of them map the mouse into
a panel) and the 16 of `uirows` stayed enlarged after the stop, because a stop sets the fonts back and nothing
else, and code is not written again while the game runs. That the panels did not look off-centre, although two
of the six place them, is not explained yet.

The stop was safe for files and saves, but it left the game unusable until `--ui-scale off`. 1.1.0 keeps this
scaler and says in its plan that `on` does not work yet; the fix is planned for a later version. A next scaler has to keep those numbers where a
stop can set them back ([ADR 0019](../adr/0019-interface-scaling-from-a-census.md), "Seen on the real PC").

Still only the real game can show: whether popups and the main menu are placed as the rules assume, whether
clicks land on the enlarged controls, whether list rows follow their template, mini-games and long play.

## Pinning the HUD

At widescreen the game loads its 800x600 HUD layout (`mipc28x6`) for every width other than 1024, 1280 and
1600, with absolute positions, so the HUD sits in the top-left corner (chapter 7; seen on the real PC,
2026-12-14). Since 1.0.0-rc.9 Relight moves its controls to the screen's edges, at their original size, with
the scaler's two hooks:

```
 1. The game starts loading a layout.            <- Relight notes its name (hook at 0x0040A680)
 2. The game fills in each control's rectangle.
 3. The game calls "this panel has finished loading".   <- Relight listens here (0x0040B8F0)
 4. Relight looks at the panel. Is its layout a HUD (name starting with "mipc")? Is the game at the
    size it was set up for? Does every control look the way the notes say a control looks?
    If anything is off: leave the whole panel alone, and say why in the log.
 5. Otherwise it places each control, through the game's own "set your rectangle" function,
    by the rule below.
 6. The panel itself then covers the whole screen.
```

From 1.1 (M10) steps 5 and 6 are meant to be all or nothing (built and checked by unit tests on made-up
memory; not yet seen on a real PC). Each control is looked at again just before it is moved, because the game's
own code ran for the controls before it. If one has changed, or the game's function does not behave as
documented, or the panel can no longer be written, the controls already moved are put back where they were,
and the log says why and at which control it stopped (for example `hud not pinned: a control changed while
the panel was being moved; every control was put back (at control 4 of 80)`). Some controls can still stay
moved: one the game's function misbehaved on, one that something else changed after it was moved, and every
control left once a call has misbehaved. The log's reason then says that some controls stay moved.

### The first rule: two halves (1.0.0-rc.9)

The first rule was the one the open-source engine reone uses for its HUD. A control left of the layout's
centre stayed, a control right of it moved right by (screen width - layout width); above the centre stayed,
below it moved down by (screen height - layout height). No size changed.

Seen on the real PC (2026-12-14, version 1.0.0-rc.9, at 1920x1080, 1920x1200 and 2560x1440): the minimap
top-left, the menu buttons top-right, the portraits bottom-left, the action bar bottom-right; 67 controls
moved; combat, dialogue, saving and loading worked. And one flaw: the largest circle of the combat queue was
empty.

```
   800x600 layout, bottom row                    the centre line
                                                       │
   ┌─────────────┐              ┌──────────────────────┼─────────┐               ┌────────────┐
   │ portraits   │              │   the combat queue   │  icon   │               │ action bar │
   └─────────────┘              └──────────────────────┼─────────┘               └────────────┘
     stays                        begins left of the   │  begins right of it:
                                  line: stays          │  moves to the right edge, alone
```

The combat queue is one group of controls in the middle of the bottom row, and it straddles the centre line.
The rule looked at each control by itself, so it cut the group in two.

### The rule of 1.0.0: three columns, and stretching

The game itself shows how a HUD should grow: it has its own layouts for 1024x768, 1280x960 and 1600x1200.
Compared with the 800x600 layout, they follow a simple pattern, and that pattern is the rule (rule v2, loader
9). With the layout `w` wide and `h` high, and the screen wider by `dx` and taller by `dy`:

```
        left third          middle third          right third
   ┌──────────────────┬──────────────────────┬──────────────────┐
   │      stays       │  moves right by      │  moves right by  │   upper half:
   │                  │  half of dx          │  dx              │   stays
   ├ ─ ─ ─ ─ ─ ─ ─ ─ ─┼─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ┼ ─ ─ ─ ─ ─ ─ ─ ─ ─┤
   │      stays,      │  half of dx,         │  dx,             │   lower half:
   │      down by dy  │  down by dy          │  down by dy      │   moves down by dy
   └──────────────────┴──────────────────────┴──────────────────┘
   the column is chosen by the control's middle, the half by its top

   a control that reaches from the left third into the right third:
   not moved across, but made wider by dx (and taller by dy, if it lies across the middle line)
```

- **Three columns.** The combat queue's controls all have their middle in the middle third, so they all move
  by the same half of `dx`: the group stays together, and stays in the middle.
- **Two halves down**, as in the first rule.
- **Stretching.** A few controls of the HUD reach across the whole layout, such as the combat message and the
  box the target arrows move in. Moving them would be wrong; they are made as much wider as the screen is. This is the
  only case in which Relight changes a control's size.

Applied to the game's 800x600 layout, the rule puts all 108 controls within a few pixels of where the game's
own layouts for 1024x768, 1280x960 and 1600x1200 have them. That was checked against the game's files on the
development machine. Everything else the game draws is left as it is: the menus stay centred and at their
original size.

With the scaler of 1.1.0 on (experimental; it did not get this far in its first real run), the HUD is first enlarged by the factor
(an 800x600 layout becomes 1600x1200 at x2) and then pinned by this rule; the scaler needs the pinning.

It is on whenever widescreen is (`hud=1` in `relight\relight.cfg`); `relight install --hud original` switches
it off (`hud off in relight.cfg` in the log). The loader's log says what it did (since version 9; 1.0.0 has version 10):

```
hud hooks in                                (at start: the two hooks are about to go in)
hud applied                                 (both are in; nothing is changed yet)
   ... later, when the game first loads a HUD (in a game, after the main menu):
applying hud                                (the HUD is being changed; the crash guard reads this line)
layout 0x... mipc28x6
hud control 640,8 -> 1760,8                 (one line per moved control, up to a limit)
hud stretch 3,129 -> 3,129 <W>x<H>          (one line per stretched control, with its new size)
hud pinned mipc28x6 800x600 to 1920x1080: moved=N kept=M stretched=K
hud not pinned: <reason>                    (not the configured size, a control not as documented, ...)
```

`relight verify` turns this into "HUD pinned to 1920x1080 (N element(s) moved)", or the reason.

The crash guard (chapter 5) reads `applying hud`. A start that dies before its first half minute is over, after
that line, switches only the HUD pinning off until `relight install`. Since loader 9 the line is written within
a quarter of a second of the first change to the HUD, and when the game ends; in loader 8 it came up to five
seconds late, which was too late for a crash.
Loader 9 also writes the line with a time (`applying hud t=<ms>`), and `hud held` five seconds later.
A log without `hud held` after it means the game ended within five seconds of the HUD's first change.
The next start then leaves the pinning off, also when this happened after the first half minute.

What can still go wrong: the HUD's own code keeps some positions of its own once the layout is loaded (where the
portraits sit, the minimap, the action description). Relight pins right after loading, before that code goes on.
The PC test of 1.0.0-rc.9, which loaded saves, reported one flaw only (the empty circle). If a control jumps
back after a load or in a new area, the log and a screenshot say which. A mod that replaces the HUD's layout
files has not been tried.

## How we know

| Claim | Source | Verified by us? |
|---|---|---|
| Menus are 640x480 drawings centred by `x - (W - 640) / 2`, with 640/480 at six addresses | KMRP's reverse-engineering notes; the same six numbers are what the older High Resolution Menus patcher changes | No. The bytes are checked before they are changed; a mismatch means nothing is changed |
| "Panel finished loading" is at `0x0040B8F0`; a part's rectangle is at +4, its "set rectangle" function is the second in its table | KMRP's notes and source | No. Relight checks what it can (the table lies in the game, the function in the game's code, the part belongs to the panel) and leaves the panel alone otherwise |
| Text size depends only on five font measurements | KMRP's notes; the open reimplementations reone and xoreos read fonts the same way | No |
| 86 panels in effect (84 in `gui.bif`, five replaced and two added by `patch.erf`), listed with name, kind and rectangle in `native/loader/ui_census.h` | `eng/gui-census.py`, run on the development machine on a copy of the game's interface files (2026-12-16); its own tests use made-up files | Read from the real game's files; the list has not yet been compared with the running game (`observe` does that) |
| 84 panels in `gui.bif`, 49 exactly 640x480, 16 smaller popups; HUD (`mipc*`, `mipc2*`) and main menu (`mainmenu*`, 800x600) one file per resolution; none widescreen | The owner's Steam game, read on the PC | Seen in the real game's files (2026-12-13) |
| Fonts: TPC textures with TXI measurements in `TexturePacks/swpc_tex_gui.erf`, 18 of them, incl. `dialogfont32x32` | The owner's Steam game, read on the PC | Seen in the real game's files (2026-12-13) |
| The wrapper restores everything before the game's instructions run | Our unit tests check the generated bytes one by one | Yes, as bytes. Not yet as a running program |
| The function refuses anything unexpected and never acts twice | Our unit tests, against made-up memory laid out as the notes describe | Yes, against made-up memory only |
| With `--ui-scale auto` the text was enlarged everywhere and only the 640x480 menus with it; the 800x600 main menu and small popups (the load game's Yes/No question) lost their button labels; text that no longer fits is not drawn | The owner's report zips and notes of the third PC test (version 1.0.0-rc.8), kept outside this repository | Seen on the real PC (2026-12-14) |
| The scaler of 1.1.0: every listed panel x factor, all or none; a panel not on the list stops it and sets the fonts back; observe changes nothing | Relight source: `native/loader/ui.c` (`scale_panel`, `stop_scaling`, `observe_panel`), `native/loader/interface.c`; host tests in `native/tests/host_tests.c`; three stand-in scenarios in `eng/loader-run.ps1` and the self-test kit's sixth test | Checked by unit tests on made-up memory and in the stand-in game (CI, 2026-12-16). Observe seen on the real PC (2026-12-16); the scaler failed there (below) |
| KMRP tried the same global font doubling and abandoned it | KMRP's notes and history | No - from upstream docs |
| The HUD layout is picked by width; any width but 1024, 1280 and 1600 gets `mipc28x6` (800x600) | KMRP's notes on `CSWGuiMainInterface` (`0x0068C100`) | Seen on the real PC (2026-12-14): the HUD in the top-left corner at 1920x1080 and 3840x2160 |
| The first pinning rule (1.0.0-rc.9): left/top of the centre stays, right/bottom moves by the difference, sizes unchanged | reone's `PositionRelativeToCenter`; the owner's report zips and photos of the PC test of 1.0.0-rc.9, kept outside this repository | Seen on the real PC (2026-12-14) at 1920x1080, 1920x1200 and 2560x1440: 67 controls moved; the combat queue's icon alone at the right edge |
| The rule of 1.0.0: three columns, two halves, a control that reaches across is stretched | Relight source: `native/loader/ui.c` (`hud_place`); host tests on made-up HUD panels in `native/tests/host_tests.c` (16 representative controls against the game's own 1600x1200 numbers); the self-test kit's HUD test | Host-tested. Seen on the real PC with 1.0.0-rc.10 (2026-12-15) at 2560x1440 and 1920x1200: the combat queue whole, in the middle |
| Applied to the 800x600 layout, the rule of 1.0.0 puts all 108 controls within a few pixels of the game's own 1024x768, 1280x960 and 1600x1200 layouts | The game's own HUD layout files, read on the development machine; nothing of them is in this repository | Checked against the real game's files |
