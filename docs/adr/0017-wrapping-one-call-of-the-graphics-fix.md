# 0017: Relight's loader wraps one call of the bundled graphics fix, for Intel's OpenGL driver

Status: accepted (2026-12-14). New in 1.0.0-rc.8; designed and tested on the development Mac, then seen
working on the real PC (2026-12-14: the Intel Arc laptop, no crash, every fragment program handed over
terminated). With that, 1.0.0-rc.9 switches the graphics fix on by default on Intel Arc (`--graphics-fix auto`
is on everywhere). Builds on 0011 (the graphics fix is shipped unmodified) and 0009 (our own loader).

## Context

In the second PC test (version 1.0.0-rc.5, an Intel Arc laptop, Intel's driver 32.0.101.8991) every start
with the graphics fix on crashed 3-4 seconds in, inside Intel's 32-bit OpenGL driver, while the fix compiled its
ARB fragment programs. 1.0.0-rc.7 turned the fix off by default on Intel Arc (`--graphics-fix auto`).

Reading the driver code held in the four crash dumps then showed the cause. The fix passes each fragment program
to `glProgramStringARB` as text with its exact length and no zero byte at the end. The OpenGL specification
allows that. Intel's driver ignores the length and reads to the first zero byte, so it reads past the end of the
program into whatever lies behind it in memory. The compile fails, and the driver then crashes in its own error
handling. Which program failed depended on whether a zero byte happened to follow it, which is why it was a
different one each start. The programs are fine; a copy with a zero byte after it would compile.

Facts about the fix (version 2.0.1, the pinned file) that a way out can rest on:

- It imports Windows' `GetProcAddress` by name, through one slot of its import table, and finds its OpenGL
  functions at run time: `wglGetProcAddress` through `GetProcAddress`, then `glProgramStringARB` through
  `wglGetProcAddress` (or through `GetProcAddress` as a fallback).
- It looks them up when the game sets up drawing, once per drawing context, seconds after it is loaded. Its
  entry function looks up nothing it compiles with.
- The game's own vertex programs reach the driver with a zero byte already; only the fix's fragment programs
  lack one.

## Decision

- **Right after loading the fix**, Relight's loader points the fix's own import slot for `GetProcAddress` at a
  small function of Relight's. The file on disk is not changed. The slot is found by name in the loaded image,
  with every offset checked against the image's size; it is written once, in one aligned 4-byte write, and read
  back. An empty slot is refused. A slot that already points at Relight is left as it is and reported as in: a
  second install changes nothing, and Relight's own function never becomes the "real" one it calls. (Corrected
  for 1.0.0: this page first said such a slot is refused; the code reports it as in.)
- **Two names are answered differently, every other name is not.** `GetProcAddress("wglGetProcAddress")` hands
  back Relight's `wglGetProcAddress`; `glProgramStringARB` (through either path) hands back Relight's
  `glProgramStringARB`. Lookups by number, other names and failed lookups give exactly Windows' or the driver's
  answer.
- **Only fragment programs in text form are copied** (`GL_FRAGMENT_PROGRAM_ARB`, `GL_PROGRAM_FORMAT_ASCII_ARB`, a
  length of 0 or more and a text): the copy has a zero byte added after it, and the length passed stays the
  same. Everything else is passed on unchanged and counted. Relight never reads the byte after the program,
  since that read is the driver's bug.
- **Per call, the current drawing context's function** is asked for from the driver, because each context may
  have its own.
- **The copy's memory** is a 32 KB buffer of the loader's own, taken with an interlocked flag; for a longer
  program, or when it is in use, memory from `VirtualAlloc`, given back after the call. No memory: the program
  is passed on unchanged and counted. Windows' last-error value is left as the driver left it. The loader still
  imports exactly nineteen `kernel32.dll` functions.
- **On every graphics card, whenever the fix is loaded, with no new key in `relight.cfg`.** A driver that
  follows the specification never reads the added byte. One way for everyone keeps the code paths and the
  settings contract as they are; `--graphics-fix off` remains the off switch.
- **The fix stays off by default on Intel Arc** (`--graphics-fix auto`, unchanged); `--graphics-fix on` brings
  it with the workaround. The default may change after the workaround has been seen to work there.
- **Logged.** Loader log version 7: after `k1dc loaded`, `k1dc nul guard in` or `k1dc nul guard not in: <why>`,
  and the counts `k1dc nul guard handed=N calls=N terminated=N passed=N nomem=N missing=N`, written by the
  loader's thread when they change and at exit (loader version 10 adds `declined=N` at the end: lookups it
  did not wrap). `relight verify` shows the result in its last-start row;
  `relight doctor`'s "Graphics card" check warns while the fix is on with Intel Arc graphics until a start
  shows the workaround in and the game still running after half a minute.

**Not chosen:**

- **A fix by the fix's author.** One line in the fix (adding the zero byte) is the best place for it, and a
  report is drafted, not yet sent. It does not help the pinned 2.0.1, and a new release needs a new pin and
  new tests. If it comes, the workaround becomes a harmless no-op and can be removed.
- **Replacement shader files with a zero byte at the end.** The fix reads override files for its programs as
  they are, so this would work with the unmodified file. But the texts would have to be generated from the
  fix's source for each look, the files would be more to install and remove, and an update of the fix could
  change the programs under them.
- **Another OpenGL library** (a Mesa `opengl32.dll` next to the exe). Mesa's Windows OpenGL has a weak record
  with this game, and it would replace the whole driver to change one call.
- **A fork of the fix** under MPL-2.0. A second toolchain (32-bit Rust), a fork to maintain, and a file no longer
  as released.

## Consequences

- The fix's file is still shipped exactly as released and checked against its fingerprint before it is loaded;
  nothing about how it is distributed under MPL-2.0 changes. What changes is one data slot in its image in memory, in
  the game's process only, and only while the game runs.
- A future release of the fix may look up its functions differently. The install then reports
  `k1dc nul guard not in: <why>` and the fix runs as before; a new pin is needed for any new release anyway, and
  the workaround is checked again then.
- Failure modes are logged, not silent: a slot that cannot be used (`not in` with the reason), no memory for a
  copy (`nomem`), no driver function for the context in use (`missing`), and `handed=0` when the fix never
  looked the names up through the slot. A start that still crashes is caught by the crash guard.
- At the time of the decision it was proven only by host tests on the development Mac (a simulated end-to-end
  run against a fake driver that ignores the length) and by a stand-in test in the self-test kit (test 5,
  Windows only). The real proof came the same day: a start on the Intel Arc PC with `--graphics-fix on`, version
  1.0.0-rc.8, with 67 programs for each drawing context handed over terminated and none passed on
  ([known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)). The self-test
  kit's test 5 passed on that PC with 1.0.0-rc.9.
- If Intel's driver has another problem behind this one, the workaround does not help with it; the fix stayed
  off by default there for that reason until 1.0.0-rc.9. It has been seen on one Intel chip and one driver
  version only.
