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
| Never edits the game's exe on disk | There is no code path that writes it; `ChangeTests.The_exe_is_never_written` checks its bytes and its timestamp across install, repair and uninstall |
| Nothing changes without a yes | `BehaviourTests.Nothing_is_changed_without_a_yes`: no terminal, `--no-input`, `--json` without `--yes`, or any answer but y/yes changes no byte |
| Every change can be undone exactly | `ChangeTests` and `RealDiskTests`: a byte-identical PC after uninstall, also after a crash at any step |
| The loader loads one known file only | Its SHA-256 is compiled in (`native/loader/k1dc_pin.h`); `eng/native.ps1` and a unit test tie it to `third_party/k1dc/MANIFEST.json` |
| A size is written into the game only from a short list | The builder refuses any other (`native/tests/host_tests.c`); `WidescreenTests.The_installer_and_the_loader_agree_on_the_list_of_sizes` |
| The loader depends on nothing but Windows | `eng/native.ps1` fails on any import outside a list of seventeen `kernel32.dll` functions |
| Never changes a game it cannot identify | Exe builds are matched by SHA-256 against a built-in list that cannot be extended at run time |
| `status`, `doctor`, `verify`, `about` change nothing | Tests hash the whole fake game before and after every command |
| No game files in the repository | `.gitignore` entries; fixtures are synthetic (`tests/Relight.TestKit/FakeExe.cs`) |

## What leaves your machine

Nothing. The tool writes one log file per day under `%LOCALAPPDATA%\Relight\logs`. It contains the
commands you ran and what they found (including your game folder path). The loader writes
`relight\relight.log` in the game folder each time the game starts. Neither is ever sent anywhere.

## About the loader and antivirus programs

`binkw32.dll` in the game folder is replaced by a small DLL that passes video calls on and loads
one more DLL. That is the same shape some malware has, so an antivirus program may ask about it.
Relight never asks you to add an exclusion. The loader is under 20 KB, not packed, built from
`native/loader` (plain C you can read), imports seventeen ordinary Windows functions, and will
only load a file whose fingerprint is compiled into it. With widescreen switched on it also
borrows a few of the game's own Windows import slots for the first moments of the game's start
(docs/adr/0013): it never pauses the game's threads and never touches another process.

## Releases

Release zips are built by a public workflow from a tagged commit, come with SHA-256 checksums, a
software bill of materials and a build-provenance attestation, and are not packed or obfuscated.
The exe is not yet code-signed, so Windows SmartScreen will warn on first run; see
[docs/releasing.md](docs/releasing.md).
