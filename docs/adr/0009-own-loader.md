# 0009: Relight has its own small loader; KotOR Patch Manager's runtime is not used

Status: accepted (2026-12-12). Settles open question 3. Amended by 0013 (the loader-lock rule; thread pausing and the save-leak fix revisited).

## Context

Something has to get code into the game. The plan was to build KotOR Patch Manager's runtime (a
`binkw32.dll` proxy plus `KotorPatcher.dll`, driven by `patch_config.toml`), as KMRP does. The
maintainer asked that upstream solutions be examined rather than adopted, and that Relight stay lean.

A read-through of the runtime (upstream `master`, 2026-12-12) found:

- If a single hook site never shows its expected bytes, it waits 30 s and then applies nothing.
- When a hook fails, the hooks already written stay: the game runs half-patched. KMRP's own audit
  lists this as open.
- It reports only through the debugger channel. There is no log file.
- It generates machine code at run time, and one of the patches needs `sqlite3.dll` and a database.
- The two crash fixes Relight wants do not list the Steam exe; KMRP re-hosts them to get around that.

Synchro's graphics fix needs none of it. Its standalone build is a plain DLL that waits for the
game's code to be unwrapped and hooks its own 28 places.

## Decision

Write our own loader: `native/loader`, about 400 lines of C, built as `binkw32.dll`.

- It forwards every export of the game's own video library to that library, kept as
  `relight_bink.dll`: the 85 names and ordinals of the Steam build's file, recorded in
  `tests/contract/binkw32-exports.txt` (until 2026-12-13, 59 names from KotOR Patch Manager's
  KOTOR 1 and 2 list, which missed 28; the first PC test found it).
- Its entry point starts one thread and returns; nothing else runs under Windows' loader lock.
- It loads exactly one file, `relight\k1-modern-driver-compatibility.asi`, and only if its SHA-256
  equals the one compiled in.
- It applies VexFlint's four crash guards only when all four places hold the expected bytes, and
  puts everything back if a write fails. All or nothing.
- Every outcome is written to `relight\relight.log`.
- It imports sixteen functions from `kernel32.dll` and nothing else. No C runtime, no Windows SDK.

Left out on purpose: pausing the game's threads while patching (the places are not running at
start-up; pausing is the one step that could hang the game, and it is what injectors do), and the
save-game leak fix (upstream never re-derived who owns that buffer; a wrong free while saving is
the worst bug Relight could ship).

## Consequences

Much less code to trust, and none we have not read. `eng/native.ps1` checks the exact exports, an
import whitelist, the pin and a reproducible link. The cost: the loader is ours to maintain, and
it ran inside the game for the first time only in the second test on a real PC, with version
1.0.0-rc.5 (see [../testing.md](../testing.md)). If `relight_bink.dll`
goes missing, Windows will not start the game; `doctor` says so, and `uninstall` or Steam's
"Verify integrity of game files" fixes it. The widescreen code (version 0.2.0) builds on this loader, not on KPM.
