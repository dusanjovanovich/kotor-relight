# 0020: Interface scaling is removed

Status: accepted (2026-12-16). Supersedes [0019](0019-interface-scaling-from-a-census.md), and the parts of
[0014](0014-interface-first-wave.md) and [0018](0018-pin-the-hud-retire-interface-scaling.md) that kept the scaler
dormant. 0018's HUD pinning stays as decided there. Built in loader 12 and the tool of 1.1.0; checked by unit
tests on a simulated PC and host tests on the build machine; loader 12 had not yet run on a real PC when this was
decided; loader 12 ran on the test PC on 2026-12-17.

## Context

Relight tried to enlarge the game's interface three times:

| When | What | Seen on the real PC |
|---|---|---|
| 0.3.0 to 1.0.0-rc.8 | The 640x480 menus and every font x2 (0014) | 2026-12-14: the text of every screen it did not enlarge went blank |
| 1.0.0-rc.9 to 1.0.0 | Retired, its code kept dormant (0018) | |
| 1.1.0-rc.1 | Every panel of a census at one whole number, fonts last; off by default (0019) | 2026-12-16: `observe` found the census right, but `on` stopped at the very first panel, and clicks then landed beside the buttons until `--ui-scale off` |

Each attempt met the same thing: every panel shares the game's fonts, and the game keeps state about a panel and
the mouse beyond the panel's own rectangle (the frame's centring, the mouse's mapping, the list rows), some of it
in its code. The loader may write code only before the game's threads run ([ADR 0013](0013-start-gate.md)), so a
scaler that stops half way cannot put that state back. Panels and fonts could not be scaled consistently from
outside the game. What 0019 named as needed for a next attempt (every changed number moved into data a stop can
reset, a rule for panels built before the screen is known, a rule for `computercamera`) is a large system inside
someone else's code. KMRP, the project Relight builds on, gave interface scaling up too.

1.1.0-rc.1 was a release candidate only; no release ever had the scaler switched on. 1.0.0 had `--ui-scale` hidden
and refused.

## Decision

Decided on 2026-12-16: interface scaling is dropped for good, and every trace goes, without breaking an update.

- **Loader 12** has no scaler, no `observe` of the interface, no census, and no font, row or line-breaker groups
  (`ui`, `uifonts`, `uirows`, `uiwrap`). It ignores `ui=`, `uifonts=` and `uirows=` in `relight.cfg` like any key it
  does not know. The HUD pinning keeps its two hooks, its three-column rule, the move-whole-or-put-back engine and
  every log line word for word. (The project's rule of 2026-12-14, "a retired feature is kept dormant and tested",
  is overruled for the scaler; it still holds for the diagnostic build in `native/diag`.)
- **The tool** has no `--ui-scale`: it is an unknown option (exit 2), whatever its value. `relight status` has no
  Interface row. `eng/gui-census.py` and `native/loader/ui_census.h` are deleted.
- **What an earlier version left behind is still read**, so an update is safe:
  - `ui`, `uifonts` and `uirows` are legacy keys in the tool's reader: present, never "unknown" and never damage,
    with no effect. `relight status` notes them, worded by the loader in the game folder (this version's loader
    "does not take" them; an earlier loader of Relight's "may act on them"); `relight install` takes them out, puts
    in loader 12 and resets the crash guard if it holds anything against the next start (a session of loader 11
    that ended with `exit` leaves nothing to reset);
  - the crash guard, in the loader and in the tool, still reads `applying ui` in a log of loader 11 or older, so a
    start that died with the old scaler in still counts as one; the first log line keeps ` ui=on|off`, the HUD
    pinning's guard mark;
  - the words an older loader wrote ("ui not applied", "ui skipped") are still shown for logs of loaders 1 to 7,
    and `relight verify`'s advice for a loader 11 log names `relight install`, never `--ui-scale`.
- **`--json` goes to `schemaVersion` 2**: `relight.interfaceScale` is removed, and `lastRun.interface` keeps only
  `switchedOff` and `problem` ([json.md](../json.md)).
- **The contract line** both readers of `relight.cfg` print loses its `ui= uifonts= uirows=` fields; the cases with
  old interface lines stay and expect them ignored.

**Not chosen:**

- **Keep the scaler dormant again**, as 0018 did: code and tests to maintain for a feature that failed on the one PC
  it ran on, in the loader a player runs.
- **Fix it as 0019's "Seen on the real PC" lists**: moves the scaler's numbers from code into data the game reads,
  a change to many more of the game's functions; not a fix, and not testable without the game.
- **Keep `--ui-scale` as an accepted option that does nothing**: an option that silently does nothing misleads.

## Consequences

- Loader 12 (66,048 -> 50,176 bytes, the same 19 imports), a new `native/LOADER.lock`, and a new antivirus scan.
- At 3840x2160 the interface stays small; the advice stays to play at 1920x1080, which the screen enlarges exactly
  twice ([known issues](../known-issues.md#the-interface-is-small-at-3840x2160)).
- `--json` readers that read `relight.interfaceScale` or the removed `lastRun.interface` fields must change
  (a breaking change, said in the CHANGELOG).
- A user of 1.1.0-rc.1 who had `--ui-scale on` or `observe` gets the interface settings taken out by the next
  `relight install`; until then loader 11, if still in place, may act on them, and `status` says so.
- The self-test kit has five tests again, and `eng/loader-run.ps1` 48 scenarios (the scaler's two gone, two
  rewritten to prove the upgrade: an rc.1 `relight.cfg` and a loader 11 log).
- 0019 and the history in [how-it-works chapter 10](../how-it-works/10-how-the-interface-is-drawn.md#why-relight-has-no-interface-scaling)
  stay as the record of what was tried and seen.
