# Contributing

## Setup

- .NET SDK 10 (the exact version is pinned in `global.json`; SDK 11 alongside is fine).
- PowerShell 7 (`pwsh`) for the scripts in `eng/`.
- Optional on macOS: `brew install llvm lld` for the native proof, `brew install vhs` for
  screenshots. Without them those steps say "skipped" and pass.

## Everyday commands

| Command | When | What it runs |
|---|---|---|
| `pwsh eng/check.ps1` | before each commit | format check, build with analyzers, unit and command-line tests |
| `pwsh eng/verify.ps1` | before a merge | check + coverage floor, end-to-end tests, dependency audit, native build, docs check |
| `pwsh eng/verify-full.ps1` | before a release | verify + the Windows zip + fresh screenshots |
| `pwsh eng/pack.ps1` | to try the tool on Windows | `artifacts/release/relight-<version>-win-x64.zip` and `SHA256SUMS` |
| `pwsh eng/screens.ps1` | after changing what the tool prints | re-renders `docs/screens/*.png` |
| `dotnet run --project src/Relight.Cli -- status` | while developing | runs the tool from source |
| `dotnet format Relight.slnx` | when `check` complains about format | fixes it |

The scripts are quiet when things pass. Read the last line and the exit code.

## Rules of the code

- Dependencies point inwards: Cli -> Core <- Infrastructure. Core has no OS or console code.
- Anything that touches the machine goes through a port in `Core/Ports`, with a fake in the TestKit.
- Only `Terminal/` draws. Only `Theme.cs` names colours.
- No network code anywhere. No game files or real game bytes anywhere.
- Warnings are errors. A switched-off analyzer rule needs its reason next to it in `.editorconfig`.
- A check or refusal is never weakened to make something pass. If one is wrong, fix it with a test.

## Branches and commits

- `main` is always green. Work happens on `feat/mN-name`, `fix/...`, `docs/...`, `chore/...`.
- Conventional Commits. Scopes: `core`, `cli`, `infra`, `native`, `tests`, `docs`, `ai`, `eng`,
  `ci`, `deps`, `release`. Subjects are lowercase and describe the result, not the action:
  `feat(cli): doctor warns about old-windows compatibility modes`.
- The body says why, in two to four lines.
- Nothing is pushed, tagged, released or uploaded without the owner asking for it each time.

## Dependencies

Versions live in `Directory.Packages.props`; lock files are committed and CI restores in locked
mode. Adding a package means: a reason, its licence in `THIRD_PARTY_NOTICES.md`, and a look at
what it pulls in. Prefer no dependency (the snapshot helper is 40 lines of our own because the
library we tried first required a sponsorship declaration to build).

## Docs

Docs change in the same commit as the behaviour they describe. Small decisions get a line in
`docs/history.md`; decisions that are expensive to reverse get an ADR.
