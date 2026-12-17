# 0014: The interface is enlarged per control, by a whole number, in a first wave built unseen

Status: accepted (2026-12-13), amended by [0018](0018-pin-the-hud-retire-interface-scaling.md) (2026-12-14: the scaler is retired for 1.0 and kept dormant; the HUD is pinned instead), superseded by [0020](0020-interface-scaling-removed.md) (2026-12-16: interface scaling removed; kept as history)

## Context

Since version 0.2.0 the game runs at the screen's size with its own interface at original pixel size: small.
The owner decided (2026-12-13) to build the interface work without a diagnostic step on the PC
first, to scale each control when a menu loads, to use whole numbers (2 at 1920x1080 and
1920x1200, 4 at 3840x2160), and to use KMRP's HD Original fonts.

Research gave two routes. A single scale applied where the engine sets up its interface drawing
would cover everything at once, but the places to do that are not documented for the Windows
game. The per-control route is documented: KMRP's notes give the addresses, original bytes and
structure offsets for "a panel has finished loading", for the numbers by which the game centres
a 640x480 block, and for "a font's settings were read". Much else is **not** documented: the
full-screen background and fade, how the main menu's layout is chosen, where popups are centred,
most of the HUD.

At the time of this decision nothing native had run yet. This adds the first code of ours that the game calls from inside its
own functions.

## Decision

- **A first wave with a narrow aim:** the game's full-screen menus enlarged, readable and
  clickable without crashing, and a log that says exactly what the game did, so the second wave
  is built on facts. It is opt-in (`relight install --ui-scale auto`) and needs widescreen.
- **Call sites.** A third kind of patch site: a generated wrapper saves flags and registers,
  calls one C function of ours with a pointer to them, restores everything, and only then runs
  the site's original bytes. One shape for every site.
- **Only what can be recognised is touched.** A panel is enlarged only if its own rectangle is
  exactly 640x480 and the game is at the configured size. Every control is checked first (its
  function table lies in the game's data, its "set rectangle" function in the game's code, it
  belongs to this panel, its rectangle lies inside 640x480) and nothing changes unless all pass.
  Controls are resized through the game's own function, so each lays out its own parts.
- **Four groups, each all-or-nothing:** `ui` (the six centring numbers and the panel call),
  `uifonts` (font measurements times the scale), `uirows` (sixteen row heights and popup limits
  in the game's code), `uinames` (logging only). A failure in one does not undo another.
- **No floating point, no files, no memory allocation, no waiting inside a hook.** Font numbers
  are doubled by adding to their exponent bits. Hooks leave notes in a fixed ring; the loader's
  thread writes them to the log. The loader is compiled without SSE, MMX or x87 code.
- **The one call into the game is guarded.** "Set rectangle" is called through a few generated
  bytes that put the stack back themselves and report whether the function took off what the
  notes say. If it did not, the scaler stops for the rest of the run and says so in the log.
- **The scaler stays out when the game is not set to the configured size.** The loader reads
  `swkotor.ini` before applying it: its centring numbers and font sizes would be wrong for every
  menu at another size. (Changing the size inside a running game is not covered: open question 17.)
- **Memory is checked for writing before it is written**, not only for reading.
- **The crash guard judges the scaler on its own, and more strictly:** a start that dies after
  `applying ui` switches only the scaler off, until `relight install`.

## Consequences

Known and accepted after this wave: fonts are shared by every screen, but only 640x480 panels
are enlarged, so the main menu, the HUD, popups, tooltips and dialogue show large text in boxes
of the original size. `relight install` says so before it asks.

Held back from the approved plan, with reasons:

- **Sharp fonts.** KMRP's masters are baked at six times size on 2048-pixel sheets; two and four
  times cannot be made by a plain resize, the letter cells have to be repacked. In the only image
  format that can be written without seeing the game accept it (uncompressed), the four-times
  set would put roughly 200 MB into the game's `Override` folder. And none of it can be looked at
  in the game here. With whole-number scaling the game's own fonts are enlarged pixel for pixel:
  right size, blocky. Sharp fonts belong in the second wave, once the scaling itself is proven.
- **Everything not documented** (open question 17).

The handlers are unit-tested against made-up memory laid out as the notes describe. Whether the
notes are right about the game is only known on the PC. A wrong offset can crash the game in a
menu, possibly after the crash guard's half minute; `relight install --ui-scale off` or `ui=0` in
`relight.cfg` removes the scaler without touching anything else.
