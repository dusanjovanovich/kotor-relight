# 0013: A start gate instead of pausing threads; widescreen is one small patch

Status: accepted (2026-12-12). Amends 0009 (its "nothing else runs under the loader lock"). Amended
2026-12-14 (1.0.0-rc.7): the gate is set on every start that changes anything, not only for widescreen
(see the end of Consequences). Since then the sizes are seven (1.0.0-rc.7), and the game's first call waits up to
twelve seconds while the patches are being written, three when the loader's thread does not answer.

## Context

Version 0.2.0 makes the engine run at the screen's size. Two questions came with it.

**How much to patch.** KMRP changes 75 places in the engine. Reading them showed almost all exist
for its rebuilt, full-size interface. With the game's own menus the engine needs one thing: its
size check knows five 4:3 sizes, and the first it tests is 800x600. Its centring code then
places the game's own menus in the middle by itself. KMRP's centring patches would switch that off.

**When to patch, and whether to pause the game's threads while doing it.** The maintainer asked that
pausing be looked at again. The size check must be changed before the game reads its settings,
which happens just after Steam unwraps the code. The 0.1.0 loader polls and patches at about that
moment; nobody has measured which comes first. And pausing was left out of 0.1.0 as the one step
that could hang the game. What the research found:

- Pausing threads from inside the process can deadlock: a paused thread may hold the heap lock or
  the loader lock that the patcher then needs. Microsoft's own engineers describe it and advise
  doing it from another process. MinHook and Detours pause; safetyhook has moved away from it;
  KotOR Patch Manager does not; KMRP does, and its notes never record a thread caught in a site.
- The risk for widescreen is not a half-written instruction. It is arriving late.
- Ultimate ASI Loader solves "be early" another way: it borrows a few of the program's Windows
  import slots and acts on the first call that comes from the program's own code.

## Decision

- **Widescreen is the two numbers of the 800x600 test** (`0x005F0C65`, `0x005F0C6F`), written in
  place. Nothing else of the engine is changed. Sizes are limited to 1920x1080, 1920x1200
  and 3840x2160 until the interface is rescaled; the installer and the loader share the list.
- **The start gate.** With widescreen on, `DllEntry` points the game's import slots for
  `GetVersion`, `GetVersionExA`, `GetStartupInfoA` and `GetCommandLineA` (those it imports by name)
  at small wrappers. A call from Steam's wrapper passes through. The first call from the game's
  own code puts the slots back and waits, at most three seconds, for the loader's thread, which
  is still the only code that reads files, logs, checks and patches.
- **No thread is paused.** While the patches are written the game's only thread is inside an
  ordinary function call of ours.
- **Late is late.** If the gate is not reached within 250 ms of the code being unwrapped,
  widescreen is not applied and the log says so. The crash guards and the graphics fix still are.
- **Blast radius.** With widescreen off no gate is set and the loader does what the 0.1.0 loader did.
- **One winner per step.** The gate's state only changes by compare-and-swap. The game's thread
  gives up after three seconds by closing the gate itself, so the loader's thread can never
  treat a start as early after the game has moved on; and only the side that takes the gate out
  of its first state puts the import slots back.
- **Loader-lock rule, reworded:** under the loader lock, nothing that waits and no library
  loading; two small file reads (`relight.cfg`, the previous log) and a few pointer writes are
  allowed. The crash guard is decided there, before the gate, so a start the guard switches off
  has no gate either.
- **Crash guard from the log**, no marker file: `applying`, then `healthy` after 30 s or `exit` on
  a clean close. A previous log with `applying` and neither of the others is a strike. One strike
  skips the next start; two in a row stay off until `relight install` removes the log.
- **The save-leak fix stays out.** Upstream published no analysis of who owns the buffer. A
  separate diagnostic build (`native/diag`, never inside `relight.exe`) can collect the code
  needed to judge it on the maintainer's PC.

## Consequences

Far less engine patching than planned, and nothing copied from KMRP's recipe. The gate rests on
facts that cannot be checked without the game: which of those functions the exe imports
(`relight status --json` reports them from the file) and that Steam's wrapper leaves the import
table alone. If either is false the gate is never reached, widescreen does not apply, and
`relight verify` says so. In the second test on a real PC (version 1.0.0-rc.5, 2026-12-13) both facts
held: the exe imports `GetVersionExA`, `GetStartupInfoA` and `GetCommandLineA` by name (not `GetVersion`),
and the loader logged `gate reached`. Every start with Relight's changes applied then crashed, with
widescreen and without. Full-size movies, in-game resolution switching and the hardware-mipmap workaround wait
until widescreen works in the game.

**Amendment, 2026-12-14 (1.0.0-rc.7).** The crash dumps of that test showed two causes. The widescreen
starts crashed in Intel's OpenGL driver while the graphics fix compiled its shader programs; that has nothing
to do with the gate. The starts without widescreen crashed about one second in because of the "blast
radius" rule above: with no gate, the loader patched the crash guards as soon as their bytes looked right,
which was during Steam's last pass over the already-unpacked code, while the code pages were still writable
and not executable; it then set those pages to read-and-execute, and Steam's next write crashed the game
([how-it-works, chapter 3](../how-it-works/03-steams-wrapper.md#what-the-crash-dumps-showed-about-the-unpacking)).
So the blast-radius rule is replaced:

- The gate is set on every start that changes anything (widescreen, crash guards, save fix, or the graphics
  fix alone), when the crash guard allows the start. `gate reached` in the log then always proves the game's
  own code ran, which the crash guard's quick-exit rule relies on (a close within ten seconds counts as a
  crash only past the gate).
- Without the gate, a patch site is ready only when its bytes are the expected ones **and** its page is
  executable. Only widescreen still gives up on the gate 250 ms after that ("late is late"); every other
  start waits for the game's first call or the ten-second wait limit.
- The loader writes code page by page and gives each page its own old protection back.

Built and unit-tested when this was written. Seen on the real PC since (2026-12-14, version 1.0.0-rc.8): no
start crashed, with widescreen and without
([known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)). The real game
does not import `GetVersion`, so three of the four slots are borrowed there (`GetVersionExA`,
`GetStartupInfoA`, `GetCommandLineA`); the fourth name is kept for other builds.
