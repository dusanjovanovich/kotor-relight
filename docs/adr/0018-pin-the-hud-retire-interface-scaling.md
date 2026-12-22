# 0018: The HUD is pinned to the screen's edges at its original size; interface scaling is retired for 1.0

Status: accepted (2026-12-14). Amends 0014. New in 1.0.0-rc.9; designed and tested on the development Mac,
then seen on the real PC (2026-12-14, version 1.0.0-rc.9: the HUD pinned at 1920x1080, 1920x1200 and
2560x1440). Amended for 1.0.0: the rule has three columns and stretches what reaches across
([below](#amendment-100-three-columns-and-stretching)). Amended by [0019](0019-interface-scaling-from-a-census.md)
(2026-12-16): interface scaling came back as an experiment. Amended for 1.1
([below](#amendment-11-the-hud-is-moved-whole-or-put-back)): the HUD is moved whole or put back. Amended by
[0020](0020-interface-scaling-removed.md) (2026-12-16): interface scaling is removed, its dormant code with it;
the HUD pinning stays as decided here.

## Context

The PC test of 1.0.0-rc.8 (an Intel Arc laptop with a 1920x1200 panel and a 4K monitor, seen on the
real PC on 2026-12-14) ran without a crash. It showed three problems with the interface:

- **The HUD stays in the top-left corner at widescreen.** The game's HUD (`CSWGuiMainInterface`, built at
  `0x0068C100`) picks its layout by the screen's width: 1024 gives `mipc210x7`, 1280 `mipc212x9`, 1600
  `mipc216x12`, and any other width the 800x600 layout `mipc28x6`. The layout's positions are absolute, so at
  1920 or 3840 wide the whole HUD sits in the top-left 800x600 of the screen. (The selector is KMRP's reading
  of the code; the photos of the test match it.)
- **The interface is tiny at 3840x2160.** Expected: the game draws its interface at its original pixel
  sizes.
- **`--ui-scale auto` broke menus.** The first wave of ADR 0014 doubled every font (group `uifonts`) but
  enlarged only panels that are exactly 640x480. The 800x600 main menu and small popups (`confirm`, 290x87;
  `skillinfo`) kept their size, the doubled text no longer fitted, and the game draws no line of text that
  does not fit: buttons without labels, among them the Yes/No question when loading a game. ADR 0014 had
  accepted "large text in boxes of the original size"; it had not foreseen that such text disappears.

KMRP tried the same global font doubling and abandoned it. The approaches that work are large systems:
KMRP's live layout of each panel, and the macOS `K1WidescreenPatch` of KotOR Patch Manager (MIT). Both lay
each panel out for the screen, fit each string to its box, fit popups, and fix word-wrap and list rows.

The open-source engine reone places its HUD with a simpler rule (`PositionRelativeToCenter`): a control left
of the layout's centre keeps its distance from the left edge, a control right of it keeps its distance from
the right edge, and the same for top and bottom. No size changes.

## Decision

- **Pin the HUD at its original size.** Right after the game has loaded the HUD's layout, each of its
  controls is moved in memory: a control whose left edge is left of the layout's centre stays; one right of
  it moves right by (screen width - layout width). A control whose top is above the centre stays; one below
  it moves down by (screen height - layout height). Sizes are unchanged. The panel then covers the screen.
- **Which panel:** one whose layout name starts with `mipc` (every HUD layout). Every other panel is left
  alone.
- **The same safety rules as the scaler.** It reuses the scaler's two hooks (the layout's name as it starts
  loading, `0x0040A680`; "a panel has finished loading", `0x0040B8F0`) as a new group `hud`. Every control is
  checked first (function table, set-rectangle function, owner) and moved through its own set-rectangle
  function; one control that fails a check leaves the whole panel as it was. The screen size must be the one
  in `relight.cfg`.
- **On by default with widescreen.** `relight.cfg` gets `hud=1`; `relight install --hud original` leaves the
  HUD as the game lays it out, `--hud pinned` switches it back on. Not named: keep what is set up; a first
  install with widescreen pins.
- **Logged.** Loader log version 8: `hud pinned <layout> <w>x<h> to <W>x<H>: moved=N kept=M`, one line
  `hud control l,t -> l,t` per moved control, or `hud not pinned: <reason>`; `hud off in relight.cfg`.
  `relight verify` says "HUD pinned to WxH (N element(s) moved)".
- **Retire interface scaling for 1.0.** `--ui-scale` is refused with a message; install no longer writes `ui`,
  `uifonts` or `uirows`, and removes them from an older install; the loader ignores a hand-set `ui=` and logs
  `ui retired: ignored`. On a 4K screen the advice is 1920x1080, which the screen enlarges exactly twice.
- **Keep the scaler's code, dormant.** `ui.c`, its patch groups, the font, row and wrap code, the tool's
  reading of its log lines, and their tests stay, and keep running in the host tests and fuzzing so they do not
  rot. Switching it back on later is one switch in the loader and the tool's option.

**Not chosen:**

- **Fix the scaler for the main menu and popups.** Each needs its own layout rule, and the text-fit problem is
  in every panel the text is shared with. That is the large system above, not a fix.
- **Pin and enlarge the HUD.** Enlarged text in HUD boxes has the same fit problem as the menus.
- **KMRP's offsets for the HUD's minimap group.** Its code derives from a project without a licence; the
  minimap stays in the top-left corner and needs no move anyway.

## Consequences

- At widescreen the HUD should sit along the screen's edges, at the size it has on an 800x600 screen. Small at
  2560x1440 and tiny at 3840x2160, as the rest of the interface.
- A control in the middle of the layout (the combat queue) follows the half rule: it moves with one edge or
  stays, it is not centred. Where the layout is larger than the screen (1600x1200 at 1600x900), the bottom
  controls move up.
- The HUD's constructor keeps some positions of its own after loading (portrait places, the minimap, the
  action description). Pinning before it goes on should keep them consistent; if the PC shows a control
  jumping back, the log names it, and KMRP's documented offsets are the next step.
- 1.0 has no interface scaling. A later attempt at the interface would need, at least: a layout rule per panel
  (full-screen menus, the 800x600 main menu, popups, tooltips, dialogue), text that fits its box (per string,
  not one global font size), popups that fit their text, and the word-wrap and list-row fixes. References:
  KotOR Patch Manager's macOS `K1WidescreenPatch` (MIT, usable with credit) and KMRP (GPL-3.0, Relight's own
  licence, [0001](0001-gpl3-derivative-of-kmrp.md)). ADR 0014's call sites, checks and ring remain the base for
  it.
- Proven so far by host tests on made-up HUD panels and a stand-in HUD in the self-test kit. The real proof is
  a start on the PC at 1920x1080, 1920x1200 and 3840x2160, with screenshots and the `hud` lines of the log
  ([testing.md](../testing.md)).

## Amendment (1.0.0): three columns and stretching

**What the PC showed.** The test of 1.0.0-rc.9 (2026-12-14, the same Intel Arc laptop) pinned the HUD at
1920x1080, 1920x1200 and 2560x1440: 67 controls moved, and combat, dialogue, saving and loading worked. One
flaw: the largest circle of the combat queue was empty.

**Why two halves failed.** The decision above splits the layout at its centre line. The combat queue sits in
the middle of the bottom row and straddles that line: part of it begins left of the centre, and its icon and
one button begin right of it. So the icon and the button moved to the right edge of the screen, and the rest
stayed where it was. The same split left two wide controls (the combat message, and the box the target
arrows move in) at their 800-pixel width on a wider screen. The Consequences above expected a control in the
middle to "move with one edge or stay"; they did not expect one group of controls to be cut in two.

**The amended rule (rule v2, loader 9).** The decision to pin the HUD at its original size stands. Only the
placing rule changes. With the layout `w` wide and `h` high, and the screen wider by `dx` and taller by `dy`:

- **Three columns across.** A control whose middle lies in the left third of the layout stays. In the right
  third it moves right by `dx`. In the middle third it moves right by half of `dx`, so what the game put in the
  middle stays together and in the middle.
- **Two halves down**, as before. A control whose top lies in the lower half moves down by `dy`.
- **What reaches across is stretched, not moved.** A control that begins in the left third and ends in the right
  third is made wider by `dx`. If it also lies across the middle line from top to bottom, it is made taller by
  `dy`. This is the one case in which a size changes.

**Why this rule.** It is how the game's own HUD layouts differ from each other. Applied to the game's 800x600
layout, the rule puts all 108 controls within a few pixels of where the game's own layouts for 1024x768,
1280x960 and 1600x1200 have them (checked against the game's files on the development machine; sixteen
representative controls are held in the host tests against the game's own 1600x1200 numbers). reone's rule was
a good first guess; the game's own files are the better reference.

**What else changed with it.** The log is version 9: `hud pinned <layout> <w>x<h> to <W>x<H>: moved=N kept=M
stretched=K`, and a line `hud stretch <l>,<t> -> <l>,<t> <W>x<H>` for each stretched control. The safety rules
are unchanged: every control is checked first, each is placed through its own set-rectangle function, and one
refused control leaves the panel as it was.

**What is proven.** Host tests on made-up HUD panels, the comparison with the game's own layout files, and the
self-test kit's stand-in HUD. The first rule was seen in the real game (above). The amended rule was seen in
the real game with 1.0.0-rc.10 (2026-12-15, at 2560x1440 and 1920x1200): the combat queue
sat together in the middle with its icon in its circle. 1.0.0 keeps that rule unchanged and has loader version
10, which adds hardening and two clearer log lines for the HUD.
Loader version 10 ran in the real game with 1.0.0-rc.11 (2026-12-15, at 2560x1440 and 1920x1200): in a fight the
combat queue was whole in the middle, and the target arrows were at the screen's edges.

## Amendment (1.1): the HUD is moved whole or put back

Decided on 2026-12-16 ("the HUD pinning's skip and widen-anyway become all-or-nothing"); built and checked by
unit tests on made-up memory. The HUD has moved whole on the real PC since loader 11 (2026-12-16); the putting back
has not been seen there.

**Before.** The second pass skipped a control that had changed since the first look and moved the rest; when
the game's function misbehaved, the controls moved so far stayed moved and the panel got the screen's size.
A HUD could be left half pinned, and the log said only that the pinning stopped.

**Now.** Every target is worked out in the first pass. Each control must still be exactly as the first pass
found it (owner, function, rectangle) when its turn comes. When one is not, when a call misbehaves, or when the
panel can no longer be written at the end, the controls already moved are put back through their own
functions. This is a change of policy: 1.0 made no call into the game after a misbehaving one. 1.1 still calls
functions that behaved earlier in the same panel to put controls back. It never calls the one that misbehaved
again, and it makes no call at all after a put-back call misbehaves. The hooks stop for that game start either
way. The log names the reason and the control it stopped at (`hud not pinned: ... (at control N of M)`).

**Risk, from the native review.** 1.0 moved a control from wherever it stood in the second pass. If one of
the game's set-rectangle functions moves another control, 1.0 still pinned the HUD; 1.1 puts it back and says
so. Nothing seen on the PC points to that (the HUD was whole at three sizes in rc.9 to rc.11), but no log of
those starts was kept to prove it. The 1.1.0 walk on the PC reads the `hud pinned` line.
