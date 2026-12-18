# Contract files

The loader (C) and the tool (C#) are two programs that must read the same small files the same
way. These files are that agreement, written down once and read by the tests of both sides:

- `cfg/NAME.cfg` is a loader settings file, byte for byte (some have a BOM, some have Unix line
  ends, on purpose). `cfg/NAME.expect` is one line saying what is in effect once the loader has
  read it: `enabled=E k1dc=K memfix=M width=W height=H savefix=S hud=U` (single spaces). Since loader 12
  neither reader takes `ui=`, `uifonts=` or `uirows=` (the interface scaler was removed): cases 03, 11, 27
  and 33 to 40 hold such lines from earlier installs, and expect them ignored.

Readers: `tests/Relight.Core.Tests/ContractTests.cs` (through `LoaderConfig.Parse`) and
`native/tests/host_tests.c` (through `rl_cfg_parse`; `eng/native.ps1` passes the folder). Both
list the folder, so every case is read by both; both read at most the first 4096 bytes, a
byte-order mark among them, and skip the mark only after that cut (case 25).

- `guard/NAME.log` is a loader log, byte for byte (the previous start's, as the crash guard reads it at
  the next start). `guard/NAME.expect` is one line: `died= strikes= ui_off= skip=`, what the guard
  makes of it (`died=1`: that start died with Relight's changes in; the rest is the next start's
  count, whether the interface step (the HUD pinning) stays off and whether that start applies nothing). The cases pin the
  times of loader 6: an `exit t=` less than 10,000 ms after `applying t=`, with `gate reached`
  between the last `applying` line before it and it, is a start that died; without that gate line
  (a Steam relaunch, or `gate missed`) it is not; a log without times keeps the old meaning.

Readers of `guard/`: `native/tests/host_tests.c` (`test_guard_contract`, through `rl_guard_died` and
`rl_guard_decide`, whole and in short pieces) and `ContractTests.Every_guard_case_is_read_as_the_loader_reads_it`
(through `LoaderRun.DiedAfterApplying` for `died=`, `LoaderRun.NextStart`, the tool's twin of `rl_guard_decide`, for the
other three, and install's crash-guard reset, which follows whenever any of them is set). The fuzz
target `fuzz_guard` starts from these cases too.

Cases 26 to 36 pin the HUD pinning's rules of loader 9 (`applying hud t=N`, `hud held`: a log with the first
and without the second after it switches the HUD pinning off, `ui_off=1`, whatever else it says; loader 8's
bare `applying hud` does not). Cases 37 to 40 pin how a line is read: a word counts only as a whole line,
from its first character to a carriage return or the line's end; the tool reads the lines the same way.
Cases 41 to 45 pin the first line: it is everything before the first line feed (a carriage return and what follows it
included, and nothing of a second line); the count is the digit after the last `strikes=` that has one; `ui=off`
counts wherever it stands. The loader writes each once, so only a made-up log shows the difference.
Cases 53 to 57 are logs of loader 13, with its time lines (`k1dc t=N`, `gate t=N`, `alive t=N`): neither reader
takes any of them for a word, so a start that died, a healthy start and a quick exit after `gate missed` mean what
they meant in loader 12 (`gate t=` is not `gate reached`). Cases 56 and 57 hold loader 13's other new lines,
`died log kept: N bytes` and a group's `the protection of the page ... could not be put back`: no word either.
`cfg` cases 30 to 32 are a NUL byte inside a line and lone carriage returns.

To add a case, add the two files. A case that one side reads differently fails that side's tests.
Write a `.cfg` with a script that writes exact bytes (line ends, a mark, a length past 4096 are
the point of most cases), never with an editor.

## The video library's exports

`binkw32-exports.txt` is the export table of the game's own `binkw32.dll` (the Steam build of
KOTOR 1), one `ordinal name` per line: names and ordinals only, read with `llvm-readobj
--coff-exports` from a copy that was deleted afterwards. `native/loader/proxy.def` forwards each
name with the same ordinal to `relight_bink`, and `native/testgame/fakebink.def` exports the same
set. Readers: `eng/native.ps1` (inspection of both built DLLs) and `FileFormatTests` and
`ChangeTests` (the built loader, the stand-in library, and install accepting a library with
exactly these exports). The file's header says how to refresh it.

## The random files

`cfg/random-digest.txt` holds one SHA-256. Both test suites generate the same 10,000 settings
files and must read them to it: `test_cfg_digest` (C) and
`ContractTests.Ten_thousand_made_up_files_are_read_as_the_loader_reads_them` (C#). The two
generators are the same, pick for pick:

- SplitMix64 on an unsigned 64-bit state, seed `0x52454C4947485431`; `pick(n)` is the next number
  `% n`.
- A file: a byte-order mark if `pick(10) == 0`; then `1 + pick(400)` lines if `pick(4) == 0`, else
  `1 + pick(16)`. Each line by `pick(10)`: 0-5 a setting (a near-miss key if `pick(4) == 0`, else
  a real one; a space or tab before `=` if `pick(8) == 0`; no `=` if `pick(16) == 0`; the value by
  `pick(4)`: 0 random digits, 1 a value from a fixed list, else one that makes sense for the key; a
  trailing space, tab or carriage return if `pick(8) == 0`); 6-7 up to eleven junk tokens (`=`,
  `#`, `;`, `x`, `1`, NUL, a high byte, a mark, space, tab, CR, `enabled`); 8 a comment of up to
  299 `x`; 9 empty. Then the line end by `pick(8)`: 0-3 CR LF, 4-5 LF, 6 CR CR LF, 7 none.
- What is read: the `.expect` line for each file (C# reads the bytes as Latin-1), joined by LF,
  hashed as ASCII.

Both also check that enough files go past 4096 bytes, start with a mark, and switch each setting
on, so agreeing proves something. Each side writes what it read to `artifacts/contract/random-c.txt`
or `random-cs.txt`; on a mismatch it names the first file the other side read differently. A
change to either reader that changes the digest is a change of the contract: find out which side
is wrong first, then fix it; the digest changes only with the generator, in both suites at once.
