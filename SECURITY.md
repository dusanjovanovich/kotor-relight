# Security

## Reporting a problem

Use GitHub's private vulnerability reporting: the repository's Security tab > "Report a
vulnerability", or directly https://github.com/dusanjovanovich/kotor-relight/security/advisories/new .
Only the maintainer sees the report. Please do not open a public issue for something that could
harm other players' PCs.

## Supported versions

The latest release. A fix is made there and published as a new release; older releases are not
patched.

## What has and has not been tested

As of 2026-12-13 (version 1.0.0-rc.4): the tool is checked by unit tests on a simulated PC on
macOS. The loader, the part that runs inside the game, has never been executed anywhere.
Starting the game (`relight run`) and reading Windows' crash record have never run on Windows. The
promises below are enforced by the tests and build checks named; none has yet been observed on
a real Windows PC.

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
| The loader depends on nothing but Windows | `eng/native.ps1` fails on any import outside a list of nineteen `kernel32.dll` functions |
| Never changes a game it cannot identify | Exe builds are matched by SHA-256 against a built-in list that cannot be extended at run time |
| `status`, `doctor`, `verify`, `about` change nothing | Tests hash the whole fake game before and after every command |
| The loader that ships is the one that was reviewed | Its SHA-256 and compiler version are in `native/LOADER.lock`; `eng/pack.ps1` packs nothing if the built loader differs |
| A report names no person | `relight report` replaces the user name, the home folder and the PC name before anything is written to the zip; a crash file is cleaned the same way |
| Windows' event logs are only read | `WindowsCrashLog` reads through `System.Diagnostics.EventLog` and writes nothing; any failure is an empty answer |
| The save fix never frees anything unless asked | Off by default; `observe` frees nothing; `on` is refused on a first install and takes a fresh copy of the saves (`SaveFixTests`; ADR 0016) |
| No game files in the repository | `.gitignore` entries; fixtures are synthetic (`tests/Relight.TestKit/FakeExe.cs`) |

## What leaves your machine

Nothing. The tool writes one log file per day under `%LOCALAPPDATA%\Relight\logs` (and, after a
fault of its own, a crash file there with your names taken out); both are deleted after 30 days.
The log contains the commands you ran and what they found (including your game folder path).
`relight run` asks Windows to open `steam://rungameid/32370`, which starts Steam; what Steam then
does on the network is Steam's, not Relight's. The loader writes
`relight\relight.log` in the game folder each time the game starts. Neither is ever sent anywhere.

`relight report` collects those logs and the state of the game into one zip on your own disk,
with your user name, home folder and PC name replaced by `<user>`, `<home>` and `<pc>`. It
sends nothing. You look inside and decide whether to attach it to an issue.
`relight uninstall --purge` removes the logs and Relight's record for the game.

## About the loader and antivirus programs

`binkw32.dll` in the game folder is replaced by a small DLL that passes video calls on and loads
one more DLL. That is the same shape some malware has, so an antivirus program may ask about it.
Relight never asks you to add an exclusion. The loader is about 39 KB, not packed, built from
`native/loader` (plain C you can read), imports nineteen ordinary Windows functions from
`kernel32.dll` and nothing else, and will only load a file whose fingerprint is compiled into it.

What it changes in the running game, all in memory and only in the game's own process:

- four crash guards: small jumps at four fixed places in the game's code;
- with widescreen switched on: two numbers of one comparison, and for the first moments of the
  game's start a few of the game's own Windows import slots (the start gate,
  [ADR 0013](docs/adr/0013-start-gate.md));
- with the experimental interface scaler switched on (since M4): hooks inside three of the
  game's own functions, which then call Relight's code when a panel or a font is loaded, and
  some numbers the game uses to centre its menus and space its list rows
  ([ADR 0014](docs/adr/0014-interface-first-wave.md)), and, before its enlarged text, a small
  guard in the game's line-breaker (one jump at one fixed place);
- with the experimental save fix switched on (since rc.2): a call to Relight's code at one place
  in the game's save routine. In `observe` it only counts and writes evidence to the log; in `on`
  it gives one buffer per saved resource back with the game's own `free`, after checking it, and
  switches itself off at the first sign that the call does not behave as expected
  ([ADR 0016](docs/adr/0016-fixes-from-kmrp-research.md)). If it is wrong for this game it can
  damage saves, which is why it is off by default.

Each group is applied only if every byte it replaces is the one expected, all or none. The
loader never pauses the game's threads and never touches another process.

## Releases

Nothing has been released yet. Release zips will be built by a public workflow from a tagged
commit on `main`, with SHA-256 checksums (`SHA256SUMS.txt`), a software bill of materials and a
build-provenance attestation, and are not packed or obfuscated
([docs/releasing.md](docs/releasing.md)). Version 1 is not code-signed, so Windows SmartScreen
may warn on first run, and Smart App Control may block it; why, and what is planned, is in
[ADR 0015](docs/adr/0015-signing.md).
