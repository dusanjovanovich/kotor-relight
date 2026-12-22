# 10. How the game draws its interface, and what Relight does with it

Relight does one thing with the game's interface. The **HUD pinning** (since 1.0.0-rc.9, `--hud`) moves the
in-game display to the screen's edges at its original size. Relight has no interface scaling: a scaler was tried
three times and removed for good on 2026-12-16 (loader 12, the loader of 1.1.0;
[ADR 0020](../adr/0020-interface-scaling-removed.md)). The end of this chapter says
[why](#why-relight-has-no-interface-scaling).

The HUD pinning's rule of 1.0.0 was seen on the one PC tested, at 2560x1440 and 1920x1200 (2026-12-15), and again
with the loaders of 1.1.0 and 1.2.0 (2026-12-17 and 2026-12-18; [testing.md](../testing.md#what-was-tested-where)). How the game works inside comes from
other people's notes; what its interface files hold was read on the test PC (chapter 7).

## Menus are small drawings on a big sheet

The game's menus were drawn for a screen of 640 by 480 dots. Each menu is a small ".gui" file that lists its parts
(buttons, labels, lists), each with a rectangle: how far from the left, how far from the top, how wide, how high.
On a bigger screen the game does not stretch the menu; it draws the same 640x480 drawing in the middle, with the
numbers 640 and 480 written into its code in six places. Chapter 7 has the picture and the
[addresses](07-widescreen.md#menus-live-in-a-640x480-design-space).

The HUD is different: it comes from one of a few layouts picked by the screen's width, and at any widescreen
width the game takes its 800x600 layout and draws it in the top-left corner
([chapter 7](07-widescreen.md#the-hud-picked-by-width-pinned-by-relight)). That is what Relight changes.

## How the game ends up calling Relight

To change a panel, Relight needs the game to call a function of Relight's at the right moment. That is done with
a "call site" (chapter 5 explains plain patches; this is the third kind):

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

The game's own instructions run only after everything is back as it was, so the game cannot tell the difference,
except that its panel now has its controls at the screen's edges.

## The rules Relight's function keeps

It runs inside the game, on the game's own thread, so it is written to be as careful as possible:

| Rule | Why |
|---|---|
| Look at everything first; change nothing unless all of it is as expected | A half-changed panel would be worse than one left alone |
| Only a panel that can be recognised with certainty: a HUD layout (`mipc...`) at the size the game was set up for | Anything else is left as the game made it |
| Never the same panel twice | Twice would move it a second time |
| No files, no memory requests, no waiting | Any of them could stall or deadlock the game |
| No decimal-number arithmetic | The game may be in the middle of its own |
| Leave a note, do not write the log | Notes go to a fixed list in memory; Relight's own thread writes them to the log every few seconds |

The same rules held for the removed scaler. Their safety rule is
[8a in safety.md](../safety.md#8a-code-of-ours-that-the-game-calls-the-hud-pinning).

## Pinning the HUD

Relight moves the HUD's controls to the screen's edges, at their original size, with two hooks:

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

Since loader 11 (1.1.0-rc.1), steps 5 and 6 are meant to be all or nothing. Each control is looked at again just
before it is moved, because the game's own code ran for the controls before it. If one has changed, or the game's
function does not behave as documented, or the panel can no longer be written, the controls already moved are put
back where they were. The log says why and at which control it stopped (for example `hud not pinned: a control
changed while the panel was being moved; every control was put back (at control 4 of 80)`). Some controls can
still stay moved: one the game's function misbehaved on, one that something else changed after it was moved, and
every control left once a call has misbehaved; the log's reason then says so. This is built and checked by unit
tests on made-up memory. The putting back has not been seen on a real PC.

### The first rule: two halves (1.0.0-rc.9)

The first rule was the one the open-source engine reone uses for its HUD. A control left of the layout's centre
stayed; a control right of it moved right by (screen width - layout width). Above the centre stayed; below it
moved down by (screen height - layout height). No size changed.

Seen on the real PC (2026-12-14, at 1920x1080, 1920x1200 and 2560x1440): the minimap top-left, the menu buttons
top-right, the portraits bottom-left, the action bar bottom-right; 67 controls moved; combat, dialogue, saving and
loading worked. And one flaw: the largest circle of the combat queue was empty.

```
   800x600 layout, bottom row                    the centre line
                                                       │
   ┌─────────────┐              ┌──────────────────────┼─────────┐               ┌────────────┐
   │ portraits   │              │   the combat queue   │  icon   │               │ action bar │
   └─────────────┘              └──────────────────────┼─────────┘               └────────────┘
     stays                        begins left of the   │  begins right of it:
                                  line: stays          │  moves to the right edge, alone
```

The combat queue is one group of controls in the middle of the bottom row, and it straddles the centre line. The
rule looked at each control by itself, so it cut the group in two.

### The rule of 1.0.0: three columns, and stretching

The game itself shows how a HUD should grow: it has its own layouts for 1024x768, 1280x960 and 1600x1200.
Compared with the 800x600 layout they follow a simple pattern, and that pattern is the rule (rule v2, loader 9).
With the layout `w` wide and `h` high, and the screen wider by `dx` and taller by `dy`:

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

   800x600 layout on a 1920x1080 screen: right-hand controls move 1120 to the right,
   controls in the middle 560, bottom controls 480 down
```

- **Three columns.** The combat queue's controls all have their middle in the middle third, so they all move by
  the same half of `dx`: the group stays together, in the middle.
- **Two halves down**, as in the first rule. Where the layout is larger than the screen (the 1600x1200 layout at
  1600x900), the bottom controls move up.
- **Stretching.** A few controls reach across the whole layout, such as the combat message and the box the target
  arrows move in. Moving them would be wrong; they are made as much wider as the screen is. This is the only case
  in which Relight changes a control's size.

Applied to the game's 800x600 layout, the rule puts all 108 controls within a few pixels of where the game's own
layouts for 1024x768, 1280x960 and 1600x1200 have them (checked against the game's files on the development
machine). Everything else the game draws is left as it is: the menus stay centred and at their original size.

It is on whenever widescreen is (`hud=1` in `relight\relight.cfg`); `relight install --hud original` switches it
off (`hud off in relight.cfg` in the log). The loader's log says what it did (the same lines since loader 9):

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

`relight verify` turns this into "HUD pinned to 1920x1080 (N element(s) moved, K stretched)", or the reason.

The crash guard judges the pinning on its own ([chapter 5](05-hooks-and-byte-patches.md#the-crash-guard)). A start
that dies before `healthy`, after `applying hud`, switches only the pinning off until `relight install`. The line
is written with a time (`applying hud t=<ms>`), and `hud held` five seconds later; a log without `hud held` means
the game ended within five seconds of the HUD's first change, and the next start leaves the pinning off, also when
this happened after the first half minute.

What can still go wrong: the HUD's own code keeps some positions of its own once the layout is loaded (where the
portraits sit, the minimap, the action description). Relight pins right after loading, before that code goes on.
The PC test of 1.0.0-rc.9, which loaded saves, reported one flaw only (the empty circle). If a control jumps back
after a load or in a new area, the log and a screenshot say which. A mod that replaces the HUD's layout files has
not been tried.

## Why Relight has no interface scaling

The scaler was tried three times. Each time the same thing stood in the way: **every panel of the game shares the
same fonts, and the game keeps more state about a panel than the panel's own rectangle**, so panels and text could
not be enlarged together, consistently, from outside the game.

The first scaler (`--ui-scale auto`, 0.3.0 to 1.0.0-rc.8) made every exactly-640x480 menu a whole number of times
bigger, through the same "panel finished loading" hook: 2 on a 1920-wide screen, 4 at 3840x2160 (whole numbers
keep the game's art crisp; at the other sizes no whole number fits, so it did nothing). It changed the six 640/480
numbers in the game's code to match, so the game centred the bigger drawing and the mouse still landed on the right
part, and it multiplied every font's measurements by the same number. On the real PC (2026-12-14) the 640x480 menus
were enlarged, but **text that no longer fits its box is not drawn at all**:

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

| When | What | What happened |
|---|---|---|
| 0.3.0 to 1.0.0-rc.8 | The first scaler: 640x480 menus and every font x2 | On the real PC (2026-12-14) the main menu (800x600), the small popups (`confirm`, 290x87; `skillinfo`) and others lost their button labels |
| 1.0.0-rc.9 to 1.0.0 | Retired: `--ui-scale` refused, its code kept dormant, a hand-written `ui=` line ignored | [ADR 0018](../adr/0018-pin-the-hud-retire-interface-scaling.md); the HUD pinning took its place |
| 1.1.0-rc.1 | Back as an experiment, off by default: every panel of the game listed in a census, all enlarged by one whole number, fonts last ([ADR 0019](../adr/0019-interface-scaling-from-a-census.md)) | On the real PC (2026-12-16) `observe` found the list right, but with `on` the scaler stopped at the very first panel (`tooltip6x4`, which the game builds before it knows the screen), and clicks then landed beside the buttons until `--ui-scale off`. By our reading of the code, the numbers it had written into the game's code at start (the centring and mouse mapping, the row heights) stayed enlarged after the stop, and cannot be written back while the game runs |
| 1.1.0 (decided 2026-12-16) | **Removed** | [ADR 0020](../adr/0020-interface-scaling-removed.md) |

KMRP, the project Relight builds on, tried the same font doubling and gave interface scaling up too. A working
scaler has to lay out every panel for the screen and fit every string to its box, as KMRP and the macOS
`K1WidescreenPatch` of KotOR Patch Manager set out to do. That is a large system inside someone else's code, not a
fix; what it would need is listed in ADR 0018. Relight keeps what helps without it: the HUD pinning, and on a 4K
screen the advice to play at 1920x1080, which the screen enlarges exactly twice
([known issues](../known-issues.md#the-interface-is-small-at-3840x2160)).

**What is left of it.** Loader 12 and later have no scaler, no census and no font, row or line-breaker code.
Relight still reads what an earlier version may have left behind, so an update is safe:

- a `relight.cfg` of 1.0.0-rc.8 or 1.1.0-rc.1 may hold `ui=`, `uifonts=` or `uirows=` lines: the loader ignores
  them like any key it does not know; `relight status` notes them; `relight install` takes them out;
- the log of a loader 11 start may hold `applying ui`: the crash guard still reads it, so a start that died with
  the old scaler in still counts as a start that died;
- the first line of every log still ends in ` ui=on` or ` ui=off`: that is the HUD pinning's crash-guard mark.

## How we know

| Claim | Source | Verified by us? |
|---|---|---|
| Menus are 640x480 drawings centred by `x - (W - 640) / 2`, with 640/480 at six addresses | KMRP's reverse-engineering notes; the same six numbers are what the older High Resolution Menus patcher changes | No. Relight does not change them (the scaler that did is removed) |
| "Panel finished loading" is at `0x0040B8F0`; a part's rectangle is at +4, its "set rectangle" function is the second in its table | KMRP's notes and source | No. Relight checks what it can (the table lies in the game, the function in the game's code, the part belongs to the panel) and leaves the panel alone otherwise |
| The wrapper restores everything before the game's instructions run; the function refuses anything unexpected and never acts twice | Our unit tests: the generated bytes one by one, and the function against made-up memory laid out as the notes describe | Yes, as bytes and against made-up memory; it has run in the stand-in game and, since 2026-12-14, in the real game |
| The HUD layout is picked by width; any width but 1024, 1280 and 1600 gets `mipc28x6` (800x600) | KMRP's notes on `CSWGuiMainInterface` (`0x0068C100`) | Seen on the real PC (2026-12-14): the HUD in the top-left corner at 1920x1080 and 3840x2160 |
| The first pinning rule (1.0.0-rc.9): left/top of the centre stays, right/bottom moves by the difference, sizes unchanged | reone's `PositionRelativeToCenter`; the report zips and photos of the PC test of 1.0.0-rc.9, kept outside this repository | Seen on the real PC (2026-12-14) at 1920x1080, 1920x1200 and 2560x1440: 67 controls moved; the combat queue's icon alone at the right edge |
| The rule of 1.0.0: three columns, two halves, a control that reaches across is stretched; it puts all 108 controls of the 800x600 layout within a few pixels of the game's own 1024x768, 1280x960 and 1600x1200 layouts | Relight source: `native/loader/ui.c` (`hud_place`); host tests on made-up HUD panels in `native/tests/host_tests.c` (16 representative controls against the game's own 1600x1200 numbers); the self-test kit's HUD test; the game's own HUD layout files, read on the development machine (nothing of them is in this repository) | Host-tested and checked against the real game's files. Seen on the real PC with 1.0.0-rc.10 (2026-12-15) at 2560x1440 and 1920x1200: the combat queue whole, in the middle |
| All or nothing since loader 11: controls put back when one changed or a call misbehaved | Relight source: `native/loader/ui.c`; host tests on made-up memory | Unit-tested. The HUD moved whole with loader 11 on the real PC (2026-12-16) and with loader 12 (2026-12-17: `HUD pinned to 2560x1440 (67 element(s) ...)`); the putting back has not been seen on a real PC |
| Text size depends only on five font measurements | KMRP's notes; the open reimplementations reone and xoreos read fonts the same way | No |
| With `--ui-scale auto` the text was enlarged everywhere and only the 640x480 menus with it; the 800x600 main menu and small popups (the load game's Yes/No question) lost their button labels; text that no longer fits is not drawn | The report zips and notes of the third PC test (version 1.0.0-rc.8), kept outside this repository | Seen on the real PC (2026-12-14) |
| 86 panels in effect (84 in `gui.bif`, five replaced and two added by `patch.erf`) | The census of 1.1.0-rc.1, read from a copy of the game's interface files on the development machine (2026-12-16); removed with loader 12 | Read from the real game's files; `observe` on the real PC (2026-12-16) found every panel it saw on the list but `computercamera` |
| The scaler of 1.1.0-rc.1 stopped at the first panel (`tooltip6x4`, `screen=0x0`), set the fonts back, and clicks then landed beside the buttons | The report zips and PowerShell transcript of the walk of 1.1.0-rc.1, kept outside this repository | Seen on the real PC (2026-12-16). Why the clicks were off is our reading of the code, not confirmed |
| Loader 12 ignores `ui=`, `uifonts=` and `uirows=` in `relight.cfg`, and its crash guard still reads `applying ui` from an older loader's log | Relight source: `native/loader/cfg.c`, `native/loader/guard.c`; host tests in `native/tests/host_tests.c` (`test_cfg_old_ui_keys`, the guard tests); the contract cases with old interface lines in `tests/contract/cfg`; stand-in scenarios in `eng/loader-run.ps1` (an rc.1 `relight.cfg`, a loader 11 log) | Checked by unit tests on the build machine; the stand-in scenarios passed in CI on Windows (2026-12-17). Loader 12 ran on one real PC (2026-12-17), after 1.1.0-rc.1 had been uninstalled; old interface lines in `relight.cfg` were not part of that check |
| KMRP tried the same global font doubling and abandoned it | KMRP's notes and history | No - from upstream docs |

Previous: [9. What Relight changes on your PC](09-what-relight-changes-on-your-pc.md) |
Back to the [series overview](README.md)
