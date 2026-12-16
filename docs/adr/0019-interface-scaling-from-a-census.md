# 0019: Interface scaling comes back as an experiment: every panel with text at one scale, chosen from a census

Status: proposed (2026-12-16, M10). Amends 0018 (interface scaling retired for 1.0) and 0014. Designed on the
development Mac from the game's own interface files; nothing of it has run in the real game yet.

## Context

ADR 0018 retired `--ui-scale` after the 1.0.0-rc.8 test: the scaler doubled every font in the game but enlarged
only panels exactly 640x480, so the main menu and the popups showed their labels blank. It named what a revival
needs: a layout rule per panel kind, text that fits, popups that fit, and the word-wrap and list-row fixes.

In M10 the owner copied the game's interface files to the development Mac to be read (never run, never committed:
`chitin.key`, `gui.bif`, `patch.erf`, `dialog.tlk`, `swpc_tex_gui.erf`; `Override` empty). A census of them
(the maintainers' notes) found:

- **84 panels in `gui.bif`, five replaced or added by `patch.erf`.** In effect: 46 full-screen 640x480 menus, 17
  popups inside a 640x480 frame, 5 main menus (all 800x600, `patch.erf`'s replacing the old 640x480 one), 11 HUD
  layouts (one per resolution), 6 tooltip panels (one per resolution, each a full-size panel holding one 146x29
  label) and one full-screen fade.
- **Four fonts are named by the files, and all four are ones the loader's font hook doubles.** One of them,
  `dialogfont16x16`, is used by every kind of panel. So one font size cannot be right for some panels and wrong
  for others: **every panel that shows text must be enlarged by the same factor**, or its labels go blank.
- **Text disappears for height, not width.** At x2 the confirm popup's 22-pixel buttons and the main menu's
  24-pixel buttons get a 32-pixel line, and are blank, while their words are far narrower than the boxes: exactly
  the rc.8 photographs. The rule "a line taller than its box is not drawn" is inferred from those photographs and
  this arithmetic, not read from the game's code.
- **Box and font enlarged by the same whole number keep every fit**: no control of the 586 with text changes fit
  at x2, x3 or x4, with exact numbers or with each glyph rounded to whole pixels.
- **The largest text panels are 800x600** (main menu, HUD), so the factor is bounded by the screen's height:

| Screen | Largest factor that fits | Chosen |
|---|---|---|
| 1920x1080 | 1 | none: the option is refused at this size |
| 1920x1200, 2560x1440, 2560x1600 | 2 | 2 |
| 3840x2160 | 3 | 3 |

- **What a scaler multiplying each control by s must allow**: popup controls placed relative to the popup's own
  corner, popups at their own place in the 640x480 frame (not centred as a rule); controls overhanging their
  panel (negative positions in four popups and in every HUD); controls naming another control as parent while
  their rectangle stays in panel coordinates (208 of them); a list's rows made at run time from a template.

## Decision

- **An experiment, off by default.** `relight install --ui-scale on|off|observe`, shown in the help with the
  word EXPERIMENTAL and a warning in the plan, like the save fix (0016). `on` needs widescreen at one of the
  four sizes above and the HUD pinned (`--hud pinned`), and is **refused on a first install**: the loader must
  have started the game once without it. `observe` may be set at any time.
- **A new key, `uiscale=`**, read by both readers alike (contract cases): `0` off, `1` observe, `2` or `3` the
  factor, and only the factor the screen size takes (the table above); anything else is off. The old `ui=`,
  `uifonts=` and `uirows=` stay retired: an rc.8 install wrote them, and they must never switch the new scaler on.
- **Every panel with text, or the scaler stops.** The loader carries the census as a list: each panel's layout
  name, its kind and its rectangle. A panel is enlarged only when its name and rectangle match the list. The rule
  per kind:
  - full-screen 640x480 and popups: every control's rectangle x s (relative to the panel, overhangs allowed); the
    panel's own place x s inside the 640x480 frame, which is centred on the screen at 640s x 480s;
  - main menu: x s, centred on the screen;
  - HUD: every control x s, then pinned to the screen's edges by the three-column rule (0018) with the layout's
    size x s;
  - tooltips: the label x s; the full-size panel stays;
  - fade and the panels without text: left alone.
  Every control is checked before any is moved (owner, function table, set-rectangle function in the game's
  code, the result inside a bound), and moved only through its own set-rectangle function; a panel either moves
  whole or not at all (0018's rule, which the HUD pinning now also keeps: track B4 of M10).
- **Putting back is a change of policy, and a bounded one** (taken for the HUD in 0018's amendment for 1.1). Up to 1.0 a misbehaving set-rectangle call ended
  all calls into the game at once ("better small menus than calling something we do not understand a second
  time"). From 1.1, after such a call, the controls already moved are put back through their own functions,
  each of which behaved earlier in that same panel; the function that misbehaved is never called again, and if
  a put-back call misbehaves, no further call is made at all. The alternative is a panel left half moved: controls
  out of place with no way for the player to tell why.
- **Fonts are enlarged when the game reads them, by the same factor, and only when everything else went in**:
  the panel hooks, the list-row sites (`uirows`) and the line-breaker guard (`uiwrap`). x2 adds one to the
  float's exponent as before; x3 multiplies a finite, normal, in-range size and refuses any other.
- **When a panel is refused after the fonts are in,** its labels may be blank for the rest of that game start.
  The loader writes `ui panel refused: <name> <why>`, the panel stays as the game made it, and `relight verify`
  says which panel and advises `--ui-scale off`. Nothing in the game's memory is put back at run time: no font is
  shrunk again, no panel moved twice.
- **`observe` writes one line per panel the game loads** (name, kind, rectangle, control count, and what the
  rules would do) and changes nothing, so a PC session can check the census against the running game before `on`.
- **Mods that replace interface files make the census wrong.** `install --ui-scale on` is refused while the
  game's `Override` folder holds any `.gui`, `.tpc` or `.txi` file; `doctor` says so.
- **The crash guard keeps one interface flag** (`ui=off` in the log's first line): a start that dies after the
  interface step switches both the scaler and the HUD pinning off for the next start, and `verify` says so in
  those words.

**Not chosen:**

- **A font per panel** (enlarged copies of the font objects): it would allocate and write game objects at run
  time, which the loader does only in the save fix (0016).
- **x4 at 3840x2160:** the 800x600 panels would need 2400 rows.
- **Enlarging only the 640x480 menus and leaving fonts alone:** the menus' boxes would grow around text of the
  original size, which helps nothing.
- **Putting fonts back when a panel is refused:** run-time memory work, and the game may keep copies of the sizes.

## Consequences

- At 1920x1200, 2560x1440 and 2560x1600 the interface should be twice its size; at 3840x2160 three times. At
  1920x1080 nothing changes, and the advice stays "the screen at 1920x1080 enlarges the whole game exactly".
- Everything above is designed from files and stand-ins. What only the real game can show: whether popups and
  the main menu are placed as the rules assume; whether every panel that shows text is in the census (text set
  at run time, fonts picked by code, dialogue, mini-games); whether clicks land on enlarged controls; whether the
  list rows follow their template; whether the HUD's constructor keeps positions of its own. The owner's PC walk
  of the 1.1.0 candidate checks these, and `observe` is its first step.
- A new loader version (log 11), a new `native/LOADER.lock` and a new antivirus scan.
- 0018's three-column HUD pinning stays the default with widescreen; the scaler builds on it.
