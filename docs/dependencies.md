# Dependencies: everything Relight uses, and why

This is the one list of every package, tool, action and vendored file the project uses: where each runs, why
it is here, how it is pinned, and who publishes it. It was checked against primary sources on 2026-12-16 (the
audit at the end). A new dependency needs a reason and a row here; anything shipped also needs a line in
[THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).

How everything is held in place:

| Kind | Pinned by | Checked by |
|---|---|---|
| NuGet packages | central versions in `Directory.Packages.props`, a `packages.lock.json` per project, restore in locked mode, nuget.org as the only source, nuget.org's repository signature required (`nuget.config`) | NuGet's signature check on Windows and Linux (CI and the release build; macOS does not check), NuGet's audit (`NuGetAuditMode=all`, every build), `eng/supply-chain.ps1 -Check age` (no version newer than 3 days; CI fails when nuget.org cannot be asked), `dependency-review-action` on pull requests |
| Tools the gates download | version and SHA-256 in `eng/pinned-tools.ps1`, downloaded by `eng/tools.ps1` into `artifacts/tools/`, never system-wide | the download is refused and deleted unless its SHA-256 matches; it is kept and hashed again before every use, and the program unpacked from it afresh (`eng/pinned-tools.ps1`); a copy on PATH counts only in CI, at the pinned version |
| GitHub Actions | the full commit SHA, the release named beside it | actionlint and zizmor (`eng/supply-chain.ps1 -Check workflows`) |
| The loader's compiler | LLVM 23.1.7, recorded in `native/LOADER.lock` with the loader's SHA-256 | `eng/native.ps1` builds and compares; the workflows check the version |
| Vendored files | `third_party/`, never edited; hashes in its manifests | the manifest test (`FileFormatTests`) and `eng/native.ps1` compare the pinned file with its manifest; `eng/pack.ps1` copies the licences |

### nuget.org's signing certificates

Since 2026-12-18 `nuget.config` sets `signatureValidationMode` to `require` and lists nuget.org's repository
certificates under `trustedSigners`: a package is restored only when nuget.org's own signature is on it. NuGet
checks this on Windows and Linux, so the Windows gate in CI and the release build enforce it; on macOS NuGet does
not check signatures by default, and Microsoft advises against turning it on there.

It was seen working on 2026-12-18 in a Linux container (`mcr.microsoft.com/dotnet/sdk:10.0.405`, digest
`sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e`) with an empty package folder: with the
listed certificates the locked restore took all 41 packages; with a wrong fingerprint every package was refused
with NU3034 ("signed but not by a trusted signer").

When nuget.org adds or replaces a certificate (it announces this ahead), restores fail with NU3034 in CI. Refresh
the list, check the new fingerprints against nuget.org's announcement, and commit `nuget.config`:

```bash
dotnet nuget trust sync nuget.org --configfile nuget.config
```

## What ships

A player runs `relight.exe` (self-contained, one file) and the loader `binkw32.dll`.

| Item | Version | Publisher | Why | Notes |
|---|---|---|---|---|
| .NET runtime (self-contained in `relight.exe`) | 10.0.16 (SDK 10.0.405) | Microsoft | the tool runs without an installed .NET | moves with `global.json`; a security release is taken before a release |
| System.CommandLine | 3.0.1 | Microsoft (dotnet) | parses the commands | |
| Spectre.Console (+ Spectre.Console.Ansi) | 0.57.2 | spectreconsole org, .NET Foundation | everything drawn in the terminal (`src/Relight.Cli/Terminal/` only) | one active human maintainer |
| System.IO.Abstractions (+ TestableIO wrappers, Testably.Abstractions.FileSystem.Interface 11.1.0) | 23.1.1 | TestableIO org | the file-system port, so every change can be tested on a pretend PC | one active human maintainer across both orgs |
| Microsoft.Extensions.DependencyInjection (+ Abstractions) | 10.0.16 | Microsoft | wiring in `RelightApp` (ADR 0002) | |
| Microsoft.Extensions.Logging.Abstractions | 10.0.16 | Microsoft | `ILogger`, written by `FileLog` | |
| System.Diagnostics.EventLog | 10.0.16 | Microsoft | reads Windows' crash records (`WindowsCrashLog`) | Windows adapter only |
| The loader, `binkw32.dll` | loader 14 on `main`, not released (loader 13 in 1.2.0; loader 12 in 1.1.0) | built here with LLVM 23.1.7 | the game's fixes, in memory | imports only `kernel32` functions on the whitelist in `eng/native.ps1`; no C runtime |
| K1 Modern Driver Compatibility (`third_party/k1dc`) | 2.0.1 | Synchro, on Codeberg (one person) | the graphics fix the loader loads | MPL-2.0; the .asi's SHA-256 and size are in `MANIFEST.json` and match the release zip |
| KotOR Patch Manager patch bytes (`third_party/kpm-patches`) | upstream `760e9239` | LaneDibello, on GitHub (one person) | the grass and texture memory fixes in `native/loader/patches.c` | MIT; byte-identical to upstream |

## Build only

| Item | Version | Publisher | Why |
|---|---|---|---|
| .NET SDK | 10.0.405 (`global.json`, roll-forward off) | Microsoft | builds and tests |
| MinVer | 8.0.0 | one maintainer (adamralph) | the version from the git tag; runs inside every build |
| Microsoft.CodeAnalysis.BannedApiAnalyzers | 5.6.0 | Microsoft (roslyn) | the banned-API lists in `eng/banned/` (no network code, no console outside `Terminal/`) |
| Microsoft.NET.ILLink.Tasks | with the SDK | Microsoft | the single-file analyzers (`EnableSingleFileAnalyzer`); the exe is not trimmed |
| LLVM (clang, lld-link, llvm-rc, llvm-readobj, llvm-objdump, llvm-dlltool) | 23.1.7 | LLVM project | the loader's cross-build, its inspection, and libFuzzer (`eng/fuzz.ps1`) |
| Microsoft's C compiler and CMake | on GitHub's Windows image | Microsoft, Kitware | CI's `msvc-compiles` job only: the loader must also compile there; nothing it builds ships |
| Ubuntu's clang 18 and its libFuzzer | on GitHub's `ubuntu-24.04` image | LLVM, Ubuntu | CI's `native-host` job only (since 2026-12-19): the loader's host tests and the fuzzers, which Windows cannot run; nothing it builds ships |

## Tests only

| Item | Version | Publisher | Notes |
|---|---|---|---|
| xunit.v3 (and its 8 packages) | 4.0.4 | xunit org, .NET Foundation | brings Microsoft.Testing.Platform 2.5.3 and its Telemetry extension, which would send usage data through Microsoft.ApplicationInsights 2.23.0: every gate and CI job sets `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` and `DOTNET_CLI_TELEMETRY_OPTOUT=1` (`eng/lib.ps1`), and `POWERSHELL_TELEMETRY_OPTOUT=1` (`eng/lib.ps1`, the CI and release workflows): no usage data from PowerShell either, which every `pwsh` sends at its start |
| TestableIO.System.IO.Abstractions.TestingHelpers | 23.1.1 | TestableIO | `MockFileSystem` behind the pretend PC |
| Microsoft.Testing.Extensions.CodeCoverage | 18.12.0 | Microsoft | the coverage floor in `eng/verify.ps1`; Microsoft's own licence (not open source); brings Mono.Cecil 0.11.6 (archived by its author on 2026-12-12), DiaSymReader, DependencyModel |
| Microsoft.Win32.Registry 5.0.0, System.Security.AccessControl 6.0.1, Microsoft.Bcl.AsyncInterfaces 6.0.0 | | Microsoft | old, brought by xunit's runner; tests only |

## Tools on the developer's Mac

This is everything that is installed: the `Brewfile` at the root (`brew bundle`; `pwsh eng/mac.ps1` says what
is missing) and Apple's command line tools. The commands are in [contributing.md](contributing.md#setup).

| Tool | From | Why it is installed and not fetched |
|---|---|---|
| PowerShell 7 (`pwsh`) | Homebrew `powershell` | runs every script in `eng/`. It brings Homebrew's `dotnet` formula, kept unlinked (`brew unlink dotnet`): linked, it hides the cask's SDK ([contributing.md](contributing.md#setup)) |
| LLVM + lld (23.1.7 for the release loader) | Homebrew `llvm`, `lld` (`llvm` brings `z3`) | LLVM publishes no macOS build, so it cannot be a pinned download; Apple's clang has no libFuzzer. Another version builds a developer loader only; CI and the release use 23.1.7 |
| GitHub CLI | Homebrew `gh` | pull requests; Homebrew's bottle check uses it |
| .NET SDK | Homebrew cask `dotnet-sdk@10` | the exact version in `global.json` |
| git, python3 | macOS (Xcode command line tools) | `python3` 3.9 runs `eng/make-icon.py` (standard library only) |
| vhs | Homebrew, for a screenshot session only | `eng/screens.ps1`; brings ffmpeg and its codec libraries, so it is uninstalled after |
| csharp-ls 0.29.0 | a .NET global tool (`dotnet tool install --global csharp-ls --version 0.29.0`, run from the home folder so `global.json` does not pick the SDK), optional | the editor's C# language server for the `csharp-lsp` plugin; no gate uses it. It targets .NET 11, so it needs the .NET 11 runtime (the unversioned `dotnet-sdk` cask). `pwsh eng/mac.ps1` checks both when it is installed |

Fetched by `eng/tools.ps1` (pinned in `eng/pinned-tools.ps1`, SHA-256 checked, into `artifacts/tools/`). Every
script that runs one hashes the kept download again first and refuses a copy that is not the pinned file. A
copy on PATH (Homebrew's gitleaks or actionlint, say) is never used on a developer's machine, only in CI and only
when it reports the pinned version:

| Tool | Version | Publisher | Used by | Provenance |
|---|---|---|---|---|
| gitleaks | 8.30.1 | gitleaks org | the secret scan, the pre-push guard | the pins equal the project's own checksums file |
| actionlint | 1.7.12 | one maintainer (rhysd) | the workflows check | checksums file and SLSA provenance |
| zizmor | 1.33.1 | zizmorcore org | the workflows check | SLSA and in-toto release attestations |
| LLVM (Windows installer) | 23.1.7 | LLVM project | CI and the release on Windows | GitHub's digest, SLSA provenance, signatures |

## GitHub Actions

| Action | Release | Publisher | Used in |
|---|---|---|---|
| actions/checkout | v7.0.1 | GitHub | every job that needs the code (all but ci's `changes` and `passed` and the release's `publish`) |
| actions/setup-dotnet | v6.1.0 | GitHub | ci, release |
| actions/upload-artifact, download-artifact | v7.0.2, v8.0.2 | GitHub | upload: ci, release, security; download: release |
| actions/attest-build-provenance, actions/attest | v4.2.2, v4.2.2 | GitHub | release; `actions/attest` replaced the deprecated `attest-sbom` on 2026-12-18 |
| actions/dependency-review-action | v5.0.1 | GitHub | security |
| github/codeql-action (init, analyze, upload-sarif) | v4.39.7 | GitHub | security |
| step-security/harden-runner | v2.24.0 | StepSecurity | every job, first: block mode on the Linux jobs (since 2026-12-18), audit mode on the Windows jobs, where block mode is not offered |
| anchore/sbom-action | v0.24.4 | Anchore | release: the SPDX SBOM |
| ossf/scorecard-action | v2.6.0 | OpenSSF | security |

Runners: `ubuntu-24.04`, `windows-2025` (by version label; GitHub publishes no digest for them). CI has Linux and
Windows jobs only; the Mac's gates run locally (`pwsh eng/verify.ps1` on the developer's Mac).

## The audit of 2026-12-16

Every item was checked for use, publisher, release cadence, advisories (GitHub's advisory database and OSV),
licence and weight. The answers came from the registries, the projects' own repositories and releases, and
Homebrew's formula data, never from memory.

**Nothing was compromised.** There is no advisory against any of the 36 NuGet packages; the empty answers were
checked against a package with known advisories. Every action's SHA is the commit its named release points to.
Every SHA-256 in `eng/tools.ps1` (now `eng/pinned-tools.ps1`) equals the upstream digest. The k1dc file and the KPM patch files match their
upstream byte for byte. None of the actions or tools of the 2025 incidents (tj-actions/changed-files,
reviewdog) is used.

What the audit found, and what was done:

| Finding | Done |
|---|---|
| SDK 10.0.404 built the exe with runtime 10.0.15; 10.0.16 (SDK 10.0.405, 2026-12-08) is a security release (23 CVEs, one in NuGet's restore on the building machine) | `global.json` at 10.0.405 |
| The test platform xunit.v3 brings sends usage data unless switched off; nothing switched it off | off in every gate and CI job |
| github/codeql-action 4.39.6; 4.39.7 (2026-12-14) fixes GHSA-r4rr-x8p7-qv2x | pinned to 4.39.7 |
| `Relight.Core` referenced Microsoft.Extensions.Logging.Abstractions and used none of it | reference removed |
| The setup named `brew install gitleaks` and `vhs` as always installed | four formulae and one cask; gitleaks, actionlint and zizmor fetched; vhs per session |
| System.IO.Abstractions, Spectre.Console, MinVer, KPM, k1dc: one active human maintainer each | kept: current, widely used, no advisories; the lock files, the 3-day age rule and the hashes are the guard |
| Mono.Cecil archived 2026-12-12; CodeCoverage under Microsoft's own licence | kept: tests only |
| LLVM 23.1.8 released 2026-12-15 | kept at 23.1.7: a compiler change changes the loader's bytes, so it moves only with a loader change and its lock |

Packages per lock file, before and after: Core 9 to 7, Infrastructure.Windows 11 to 9, E2E 31 to 29, TestKit
9 to 7, the rest unchanged (the tool's own set is the same). The Homebrew formulae a new Mac needs for Relight
went from `llvm lld gitleaks`, plus an always-installed vhs (with ffmpeg and 11 libraries), to
`powershell llvm lld gh`.
