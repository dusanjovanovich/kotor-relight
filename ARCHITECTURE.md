# Architecture

The map, on one page. Detail lives in [docs/internals.md](docs/internals.md); the reasons behind
the big choices are in [docs/adr](docs/adr/README.md).

## What it is

Two things that ship together:

1. **`relight`**, a portable console tool (C#, .NET 10) that inspects the game install and, from
   milestone M2, installs, verifies and removes the mod.
2. **Native code** (C/C++, 32-bit) that runs inside the game and applies the fixes in memory. In M1
   this is only a toolchain proof in `native/`.

## Hard constraints

- The Steam exe is never changed on disk. All fixes are applied in memory.
- No network code, no administrator rights, nothing written outside the game folder, the user's
  own registry hive and Relight's data folder.
- Refuse on unknown state: an exe that is not a known build is never touched.
- Everything builds and tests on macOS; the game itself needs Windows.
- No game files, and no real game bytes, in the repository.

## The pieces

```
                         ┌────────────────────────────────────────────┐
  you type a command ──► │ Relight.Cli                                │
                         │  Program.cs      wires the real machine in │
                         │  RelightApp.cs   commands + services       │
                         │  Terminal/       all drawing (Spectre)     │
                         │  Output/         --json                    │
                         └───────────────┬────────────────────────────┘
                                         │ calls
                                         ▼
                         ┌────────────────────────────────────────────┐
                         │ Relight.Core     no OS, no console         │
                         │  Games/    profile, locator, inspector     │
                         │  Doctor/   health checks                   │
                         │  Ports/    what Core needs from outside    │
                         └───────────────▲────────────────────────────┘
                                         │ implement the ports
              ┌──────────────────────────┴───────────────┐
              │ Relight.Infrastructure                   │ Relight.Infrastructure.Windows
              │  environment, log file, simulations      │  registry, process list
              └──────────────────────────────────────────┘
```

Dependencies point inwards only: Cli -> Core <- Infrastructure. Core references no other Relight
project. `tests/Relight.Core.Tests/ArchitectureTests.cs` fails the build if that changes.

## How one command runs

```
relight doctor
   │
   ├─ GameLocator      --game-dir, or Steam: registry -> libraryfolders.vdf -> appmanifest_32370.acf
   ├─ GameInspector    hash the exe, match a known build, look for other mods, read swkotor.ini
   │                   and one registry value  ──►  GameState (an immutable snapshot)
   ├─ DoctorRunner     each IDoctorCheck looks at the snapshot  ──►  DoctorReport
   └─ DoctorView       draws it (or JsonOutput prints it)       ──►  exit code
```

Commands never read the disk themselves: they ask for a `GameState` and work from that.

## Where do I put...?

| Thing | Where | How |
|---|---|---|
| A new command | `src/Relight.Cli/RelightApp.cs` + a view in `Terminal/` | `add-command` skill |
| A new health check | `src/Relight.Core/Doctor/Checks.cs`, registered in `RelightApp.BuildServices` | `add-check` skill |
| A new exe build or mod signature | `src/Relight.Core/Profiles/kotor1-steam.json` | data only; add a test |
| Something that touches Windows | a port in `Core/Ports`, an adapter in `Infrastructure.Windows`, a fake in `tests/Relight.TestKit` | |
| Colours, symbols | `src/Relight.Cli/Terminal/Theme.cs` only | |
| Code that runs inside the game | `native/` | from M3 |
| A decision that is expensive to undo | `docs/adr/NNNN-title.md` | `write-adr` skill |

## Testing in one paragraph

Core and the command line are tested in-process against `FakeGame`, a pretend PC in memory with a
synthetic exe. `tests/Relight.E2E` runs the built program as a process against the same pretend PC
written to a temp folder. Output is pinned by text snapshots. See [docs/testing.md](docs/testing.md).

## Keeping this document true

When a change alters what a box above says, update this file in the same commit. The
`close-milestone` skill re-reads it against the code at the end of every milestone.
