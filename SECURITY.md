# Security

## Reporting a problem

Until the project is published there is no public tracker: tell the owner directly. Once it is on
GitHub, use the repository's private vulnerability reporting (Security > Report a vulnerability).
Please do not open a public issue for something that could harm other players' PCs.

## What the tool guarantees

Each promise names what enforces it. The reasoning is in [docs/safety.md](docs/safety.md).

| Promise | Enforced by |
|---|---|
| No network use of any kind | Banned-API analyzer on every shipped project (`eng/banned/BannedSymbols.Network.txt`); an architecture test on the compiled assemblies |
| No administrator rights | `asInvoker` in `src/Relight.Cli/app.manifest`; only per-user registry access exists in the code |
| Never edits the game's exe on disk | There is no code path that writes it; from M2 a test asserts the exe's fingerprint is unchanged by every command |
| Never changes a game it cannot identify | Exe builds are matched by SHA-256 against a built-in list that cannot be extended at run time |
| M1 commands change nothing | Tests hash the whole fake game before and after every command |
| No game files in the repository | `.gitignore` entries; fixtures are synthetic (`tests/Relight.TestKit/FakeExe.cs`) |

## What leaves your machine

Nothing. The tool writes one log file per day under `%LOCALAPPDATA%\Relight\logs`. It contains the
commands you ran and what they found (including your game folder path). It is never sent anywhere.

## Releases

Release zips are built by a public workflow from a tagged commit, come with SHA-256 checksums, a
software bill of materials and a build-provenance attestation, and are not packed or obfuscated.
The exe is not yet code-signed, so Windows SmartScreen will warn on first run; see
[docs/releasing.md](docs/releasing.md).
