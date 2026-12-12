# Testing

## Levels

| Level | Project | What it proves | Runs in |
|---|---|---|---|
| Unit | `tests/Relight.Core.Tests` | Parsers, locator, inspector, each doctor check, the layering rules | `check` |
| Command line | `tests/Relight.Cli.Tests` | Real argument parsing and real drawing, in-process, against a fake PC; output pinned by snapshots | `check` |
| End to end | `tests/Relight.E2E` | The built program as a process: exit codes, JSON, stderr, and that nothing on disk changes | `verify` |
| Native inspection | `eng/native.ps1` | The 32-bit files have the expected machine type, exports and imports | `verify` |

Put a test at the lowest level that can prove the thing. A new feature adds at most one
end-to-end test.

## The fake PC

`FakeGame.Create(options)` (in `tests/Relight.TestKit`) builds, in memory: a Steam folder with its
library list and app manifest, the game folder with a settings file and saves, a registry, a
process list and an environment. Options add trouble: another mod, a running game, a
compatibility mode, an unknown exe, a second Steam library, no Steam at all.

`FakeExe.Build` makes the stand-in for `swkotor.exe`: the real file's size, a valid 32-bit PE
header with the documented layout (five sections ending in `.bind` for Steam, four for the
unwrapped build), and the documented original bytes at the places patches will look at. It
contains no byte of the real game. `FakeGame` teaches a test profile its fingerprint; the shipped
program cannot be taught, so in end-to-end tests the fake exe is, correctly, "Unknown".

## Snapshots

`tests/Relight.Cli.Tests/snapshots/*.txt` hold what each command prints. When output changes, the
test fails and writes `name.received.txt` next to the snapshot.

1. Compare the two files line by line.
2. If the change is intended: `RELIGHT_ACCEPT_SNAPSHOTS=1 dotnet test --project tests/Relight.Cli.Tests`
3. Commit the updated `.txt` with the code change.

`*.received.txt` files are git-ignored and fail `check` if left behind. Snapshots are made the
same on every OS: the fake disk's root is shown as `{PC}`, slashes are forward, trailing spaces
are trimmed.

## Screenshots

`docs/screens/*.tape` are scripts for [VHS](https://github.com/charmbracelet/vhs). Each types a
command into a terminal and saves a PNG. `pwsh eng/screens.ps1` renders them all. The command they
run is `tests/Relight.Screens`: the shipped drawing code pointed at a fake PC, so screenshots show
a healthy game without needing one. Look at each PNG before committing. Screenshots are for
people; regressions are caught by the text snapshots, not by comparing pixels.

## Coverage

`verify` measures line coverage of the shipped assemblies and fails below 70%. Raise the floor as
it becomes true; lower it only with a reason in the commit message.

## Proving a gate

A new gate is not trusted until it has been seen to fail. Each milestone plan lists the deliberate
failures to try (for M1: a `Console.WriteLine` in Core, Core referencing Infrastructure, a changed
snapshot, an unformatted file, an edit to a lock file).

## What cannot be tested here

Anything that needs the real game, a real Windows registry or a real graphics driver. Those are
tested by the owner on Windows, with `relight doctor --json` and the logs as the report format.
From M3 a stand-in "game" exe (`native/proof/fakegame.c` grows into it) lets patches be tried
under Wine or in a virtual machine.
