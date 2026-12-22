# Contributing

The short version, the licence of contributions and the code of conduct are in
[CONTRIBUTING.md](../CONTRIBUTING.md). This page has the detail for building and changing the code.

The project is developed on macOS. The GitHub workflows run the Windows side: the gate on GitHub's Windows
machine for every ready pull request, and the release build (1.0.0 was the first, on 2026-12-15). The built
tool and loader have run on one real Windows PC, up to the candidate 1.2.0-rc.1 (2026-12-18) with loader 13, the
loader of 1.2.0 ([testing.md](testing.md#the-pc-check-of-loader-13)).

## Setup

On a Mac, this is everything you install. [dependencies.md](dependencies.md) says why each one is needed, what
else the project uses without installing it, and who publishes it.

```bash
xcode-select --install                       # Apple's command line tools: git, cc (host tests), xcrun (fuzzing)
brew bundle                                  # the Brewfile: pwsh for eng/, LLVM for the loader, gh, the .NET SDK
brew unlink dotnet                           # Homebrew's .NET, which pwsh brings, must not hide the cask's SDK
pwsh eng/tools.ps1 -Name gitleaks,actionlint,zizmor   # pinned downloads, SHA-256 checked at each use, into artifacts/tools
pwsh eng/install-hooks.ps1                   # the pre-push guard
pwsh eng/mac.ps1                             # says what is still missing; changes nothing
```

The `Brewfile` at the root is the one list of what comes from Homebrew. A gate's own tool never does: gitleaks,
actionlint and zizmor are pinned downloads, and a copy of them on PATH is not used outside CI.

- .NET SDK: the exact version pinned in `global.json` (the `dotnet-sdk@10` cask; when Homebrew has moved past
  that version, install the pinned one from Microsoft). Another SDK alongside is fine. Homebrew's `powershell`
  formula depends on Homebrew's own `dotnet` formula, whose `dotnet` sees only its own SDK; linked, it sits ahead of
  the cask's on the PATH and the build finds no SDK for `global.json`. `brew unlink dotnet` puts the cask's first
  (`pwsh` does not need the link), and `pwsh eng/mac.ps1` says when a `brew upgrade` has linked it again.
- LLVM (clang, lld-link and the llvm tools) builds the loader and runs the fuzzing; Apple's clang has no
  libFuzzer. LLVM publishes no macOS build, so it comes from Homebrew. `RELIGHT_LLVM_BIN` points the scripts
  at another folder and wins over Homebrew's. clang and lld-link must be the same LLVM version: `native.ps1`
  prints both, and `-UpdateLock` refuses a mix. When Homebrew moves past the version in `native/LOADER.lock`,
  `pwsh eng/mac.ps1` prints a note and the loader built on the Mac is a developer build (the table below); the
  lock moves only with a deliberate loader change, since CI and the release build with the locked version.
- Python: macOS's own `python3` runs `eng/make-icon.py` (standard library only).
- git: `git config --global transfer.fsckObjects true` makes git check every object it fetches.
- Homebrew checks each bottle's build record when `HOMEBREW_VERIFY_ATTESTATIONS=1` is set (it uses `gh`). Put
  `export HOMEBREW_VERIFY_ATTESTATIONS=1` in `~/.zprofile` after `gh auth login`.
- Screenshots only: `brew install vhs`, then `pwsh eng/screens.ps1`, then `brew uninstall vhs ffmpeg`. vhs
  brings ffmpeg and its codec libraries; `brew autoremove --dry-run` lists what is left over, but it lists every
  library nothing needs any more, not only these, so remove by name what vhs brought. Without vhs that step says
  "SKIPPED" and passes. vhs drives a native browser, so run a screenshot session outside any sandbox.
- A Release build (`dotnet build -c Release`, which is what `eng/pack.ps1` publishes) stops when the loader is
  not in `artifacts/payload/`. Run `pwsh eng/native.ps1` first.

What you get depends on the LLVM you have:

| LLVM on the machine | What `pwsh eng/native.ps1` gives | The tool built after it |
|---|---|---|
| Version 23.1.7, the one in `native/LOADER.lock` | The release loader: its SHA-256 must equal the lock, or the gate fails | Can install; `eng/pack.ps1` can pack it |
| Another version | A loader with another fingerprint. The script says it is a developer build, not the release loader | Carries that loader. `eng/pack.ps1` refuses to pack it |
| None | The cross-build is skipped with a message | A developer build without a loader: `relight about` and `relight doctor` say so, and `relight install` refuses |

So you need LLVM 23.1.7 to build what a release contains. With `RELIGHT_REQUIRE_NATIVE=1` (set in CI's
Windows and `native-host` jobs and in the release workflow), the second and third rows are failures, not skips.

If you change the loader on purpose, its fingerprint changes. Record it with
`pwsh eng/native.ps1 -UpdateLock`, commit `native/LOADER.lock` with the change, and say why in the commit
message. Never update the lock to make a gate pass.

## Everyday commands

| Command | When | What it runs |
|---|---|---|
| `pwsh eng/install-hooks.ps1` | once per clone, before the first push | turns on the pre-push guard (`eng/hooks/pre-push`): no path on the internal list, no address but a GitHub noreply one, no tag but `vX.Y.Z` or `vX.Y.Z-rc.N`, no tag at all from an automated coding tool's shell (`CLAUDECODE` set: tags are pushed by hand from a normal terminal), never `main`, no secret gitleaks finds ([CONTRIBUTING.md](../CONTRIBUTING.md#after-cloning)) |
| `pwsh eng/check.ps1` | before each commit | the eng scripts' own tests (`eng/scripts-check.ps1`: every script parses, every scenario of `loader-run.ps1` has its shape; the gate helpers, the pinned tools' lookup, the guides' converter and that the built guides are current, the docs check's own test); format check; build with analyzers; unit and command-line tests; the maintainer's local hook tests (SKIPPED in a clone without them); the tests of the first-test, signing and pre-push guard scripts |
| `pwsh eng/verify.ps1` | before a pull request is marked ready | the native build and the loader run (Windows only) first, then check + coverage floor (88%, hand-written code), end-to-end tests, dependency audit, docs check, leak check, package age, secret scan (gitleaks) and the workflows' lint (actionlint, zizmor) |
| `pwsh eng/native.ps1` | after changing `native/` | the loader's unit tests, cross-build, inspection, comparison with `native/LOADER.lock` |
| `pwsh eng/loader-run.ps1` | on Windows | the loader in the stand-in game, 64 scenarios; on macOS it says SKIPPED. It runs in CI on GitHub's Windows machine (passed on 2026-12-15; all 50 of loader 11 on 2026-12-16; all 54 of loader 12 on 2026-12-17; all 59 of loader 13 on 2026-12-18; all 64 of loader 14 on 2026-12-22) |
| `pwsh eng/docs-check.ps1` | after changing docs | every relative link points at a file that is in the repository (not a gitignored one); every script in `eng/` the docs name exists; every how-it-works chapter has a diagram and a "How we know" section; the user-facing pages name the version of `CHANGELOG.md`'s newest release in the places a release updates (the README's release line, the known-limits heading and its links, the guides' titles; `eng/docs-check-test.ps1` tests this part, in `eng/check.ps1`); the built guides in `docs/guides/` are what their sources build (`eng/guides.ps1 -Check`) |
| `pwsh eng/leak-check.ps1` | before a push (part of verify) | no tracked file is on the internal list (`eng/internal-paths.txt`) or holds this computer's user name, home folder or host name (read at run time), an address other than a GitHub noreply one, or image metadata (PNG/ICO text chunks); `-SelfTest` proves it catches each |
| `pwsh eng/verify-full.ps1` | before a release | verify + the native fuzzing (seven targets, 25 s each; CI's `native-host` job runs them on every pull request that changes code) + the Windows zip + fresh screenshots |
| `pwsh eng/pack.ps1` | to try the tool on Windows | builds the loader, then `artifacts/release/`: the tool zip and `SHA256SUMS.txt` ([releasing.md](releasing.md)). With `-SelfTest` it also writes the self-test kit to `artifacts/selftest/`: a developer tool for a test on a Windows PC, never part of a release ([testing.md](testing.md#the-stand-in-game)) |
| `pwsh eng/screens.ps1` | after changing what the tool prints | re-renders `docs/screens/*.png` |
| `dotnet run --project src/Relight.Cli -- status` | while developing | runs the tool from source |
| `dotnet format Relight.slnx` | when `check` complains about format | fixes it |

The scripts are quiet when things pass. Read the last line and the exit code.

A step that cannot run on this machine (no tool, no network, not Windows) says SKIPPED with its reason, never a
silent pass. These switches turn such a skip into a failure; CI and the release build set them:

| Switch | A failure instead of SKIPPED when |
|---|---|
| `RELIGHT_REQUIRE_NATIVE=1` | the loader's host tests cannot run (no C compiler, off Windows), the loader cannot be built as recorded in `native/LOADER.lock`, or the loader run cannot run; the .NET tests that read the built loader fail instead of skipping, and `eng/pack.ps1` refuses uncommitted changes |
| `RELIGHT_REQUIRE_FUZZ=1` | no LLVM clang with libFuzzer is found for the fuzzing (`eng/fuzz.ps1`; CI's `native-host` job) |
| `RELIGHT_REQUIRE_TOOLS=gitleaks,...` | a named tool is not found (`eng/supply-chain.ps1`) |
| `RELIGHT_REQUIRE_NUGET_AGE=1` | nuget.org cannot be asked for the packages' publication dates (the package age step) |
| `RELIGHT_REQUIRE_ADMIN=1` | the guides' crash-dump steps cannot run as an administrator (`eng/guides-dump-test.ps1`) |

## Rules of the code

- Dependencies point inwards: Cli -> Core <- Infrastructure. Core has no OS or console code.
- Anything that touches the machine goes through a port in `Core/Ports`, with a fake in the TestKit.
- Only `Terminal/` draws. Only `Theme.cs` names colours.
- No network code anywhere. No game files or real game bytes anywhere.
- Warnings are errors. A switched-off analyzer rule needs its reason next to it in `.editorconfig`.
- A check or refusal is never weakened to make something pass. If one is wrong, fix it with a test.
- You will see short IDs in comments and commit messages (`H-N3`, `M5e/L1`, `M6/T12`...). They point into the
  maintainers' own review notes, which are not published. The comment next to each says what was found.

## Branches, pull requests and commits

GitHub is the source of truth: `main` moves only through a pull request, squash-merged on GitHub.

1. Branch from an up-to-date `main`: `git switch main && git pull --ff-only && git switch -c fix/<what>`.
2. Commit as you go, each commit after `pwsh eng/check.ps1` passed.
3. Push the branch (`git push -u origin fix/<what>`) and open a **draft** pull request
   (`gh pr create --draft`). A draft runs no CI.
4. When the change is done, run `pwsh eng/verify.ps1` locally and read its exit code, then `gh pr ready`. CI
   runs once, sized to the change ([releasing.md](releasing.md#ci-minutes)).
5. The maintainer reviews it and squash-merges it. Afterwards: `git switch main && git pull --ff-only`.

Merging, tagging, releasing, starting a workflow by hand and changing a repository setting or a remote are the
maintainer's ([releasing.md](releasing.md)).
Nobody pushes `main` or force-pushes someone else's branch.

- `main` is always green. Work happens on `feat/<name>`, `fix/...`, `docs/...`, `ci/...`, `chore/...`.
- Conventional Commits. Scopes: `core`, `cli`, `infra`, `native`, `tests`, `docs`, `eng`, `ci`, `deps`,
  `release`. Subjects are lowercase and describe the result, not the action:
  `feat(cli): doctor warns about old-windows compatibility modes`.
- The body says why, in two to four lines.
- A pull request's title becomes the squash commit's subject on `main`: a plain sentence that describes the
  result (`The gate tables say where the native fuzzing runs`).
- A pull request is merged only when `ci passed` is green on it. CI runs Linux and Windows jobs; the Mac's gates
  run locally (`pwsh eng/verify.ps1`) before a pull request is marked ready.

## Dependencies

Versions live in `Directory.Packages.props`. Lock files are committed, and CI restores in locked mode. Adding a
package means a reason, its licence in `THIRD_PARTY_NOTICES.md`, and a look at what it pulls in. Prefer no
dependency: the snapshot helper is 40 lines of our own, because the library we tried first required a
sponsorship declaration to build.

## Docs

Docs change in the same commit as the behaviour they describe. Small decisions are explained in the commit
message; decisions that are expensive to reverse get an ADR.

Write what is true. Say "built", "checked by unit tests on a simulated PC", "seen on the real PC (date,
version)" or "not yet tried on a real PC". Nothing in the docs may claim that something works on real hardware
before it has been seen to. A claim names the hardware by its kind (Intel Arc graphics and the driver version),
never by a brand or model of PC.

GitHub links point at `github.com/dusanjovanovich/kotor-relight`. No personal names or local paths.
