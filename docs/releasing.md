# Releasing

As of 2026-12-13 nothing has been released, the repository is not on GitHub, and the release
workflow has never run. This page says what a release consists of, how a release candidate is
made locally, and where the procedure for a public release is. Releases are the owner's to
make: an agent prepares, the owner tags, pushes and publishes.

## What a release consists of

`pwsh eng/pack.ps1` writes these to `artifacts/release/`:

| File | What it is |
|---|---|
| `relight-<version>-win-x64.zip` | The tool, below |
| `relight-selftest-<version>-win-x86.zip` | The loader self-test: a stand-in game, `run-all.cmd` and a README. Needs no game and touches nothing outside its folder |
| `relight-diag-saveleak-<version>-win-x86.zip` | An optional diagnostic build of the loader and its README (`native/diag/README.md`). Not part of Relight as installed |
| `SHA256SUMS.txt` | The SHA-256 of each zip |

The public release workflow adds `relight-<version>.spdx.json` (a software bill of materials),
adds its fingerprint to `SHA256SUMS.txt`, and attaches a build-provenance attestation to every file.

Inside `relight-<version>-win-x64.zip`:

| File | What it is |
|---|---|
| `relight.exe` | One self-contained exe. It carries the loader and Synchro's graphics fix inside itself |
| `LICENSE`, `NOTICE.md`, `THIRD_PARTY_NOTICES.md`, `CREDITS.md`, `README.md` | As in the repository |
| `SOURCE.txt` | Which commit this exact build was made from, and where the source is |
| `licenses/K1-Modern-Driver-Compatibility-MPL-2.0.txt`, `licenses/K1-Modern-Driver-Compatibility-THIRD-PARTY-NOTICES.txt` | The graphics fix's licence and its own notices |
| `licenses/KotOR-Patch-Manager-MIT.txt` | The licence of the crash guards' source |
| `licenses/dotnet-runtime-LICENSE.txt`, `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` | From the .NET runtime pack that is inside the exe |
| `licenses/NuGet-packages-MIT.txt` | The packages compiled into the exe, each with version, authors and copyright, and the MIT text |

The exe is deliberately plain: not trimmed, not compressed, not self-extracting, not packed or
obfuscated ([ADR 0005](adr/0005-plain-self-contained-exe.md)). It has an icon and the same
manifest (run as the invoking user, long paths, UTF-8) on every build machine, and a release
build carries no paths of the machine it was built on. It is not code-signed
([ADR 0015](adr/0015-signing.md)).

## Versions

Versions come from git tags (MinVer): the tag `v1.0.0-rc.1` gives version `1.0.0-rc.1`; commits
after a tag get a `-dev.N` version. The local tags `v0.1.0`, `v0.2.0`, `v0.3.0` and any local
release-candidate tag mark versions that were never released. They are never pushed
([publishing.md](publishing.md), step 4).

## The loader lock

A release carries exactly the loader that was reviewed. `native/LOADER.lock` holds its SHA-256
and the LLVM version that produces it (23.1.7).

| Rule | Where it is enforced |
|---|---|
| `eng/pack.ps1` builds the loader itself, from the sources as they are, and stops at the first failure | `eng/pack.ps1`, step "loader" |
| An older loader is never shipped: `eng/native.ps1` removes `artifacts/payload` before it builds | `eng/native.ps1` |
| The loader that was built must be the one in the lock, or nothing is packed | `eng/pack.ps1` |
| The exe must contain exactly that loader | `eng/pack.ps1`, step "the exe carries the locked loader" |
| A loader change is a decision: `pwsh eng/native.ps1 -UpdateLock` records the new fingerprint, and the commit message says why | `eng/native.ps1`; review |
| In CI and in the release workflow `RELIGHT_REQUIRE_NATIVE=1` turns a skipped native build, another LLVM version or a skipped loader run into a failure | `.github/workflows/ci.yml`, `release.yml` |

## A local release candidate

This is how a candidate such as `1.0.0-rc.2` is made, on the development Mac, for the owner's
first test. It is not a public release: it is not attested, and it is built on macOS, not by the
release workflow.

- [ ] `CHANGELOG.md` has a section for the version, with its date.
- [ ] `THIRD_PARTY_NOTICES.md` matches what ships.
- [ ] `pwsh eng/verify-full.ps1` passes, by exit code (verify, then pack, then screenshots).
- [ ] The owner tags the commit locally: `git tag -a v1.0.0-rc.2 -m "Relight 1.0.0-rc.2"`. The tag is not pushed.
- [ ] `pwsh eng/pack.ps1` once more, so the file names and the exe carry the tagged version.
- [ ] `artifacts/release/` holds three zips and `SHA256SUMS.txt`; the loader's fingerprint
      printed by `eng/native.ps1` is the one in `native/LOADER.lock`; the tool zip holds
      `first-test.ps1`; the self-test zip holds `run-all.cmd` and four `run-selftest*.cmd`.
- [ ] The owner copies the files to the PC and follows
      [testing.md](testing.md#first-run-on-a-real-pc), self-test first.

What the candidates have and have not been through is in
[milestones/m5-release.md](milestones/m5-release.md) and
[milestones/m5a-refinement.md](milestones/m5a-refinement.md). In short: built and checked by unit
tests on a simulated PC; never run on Windows.

## A public release

The ordered list for the day the repository goes on GitHub and a version is published is
[publishing.md](publishing.md). It is the owner's list. In outline:

```
 CHANGELOG.md has the version ──► tag v1.x.y on main ──► the owner pushes that one tag
                                                           │
                                                           ▼  .github/workflows/release.yml (Windows)
   waits for the owner's approval ─► verify ─► pack ─► bill of materials ─► provenance ─► DRAFT release
                                                           │
                                                           ▼
        the owner downloads the files, checks them, scans them, then publishes the draft
```

- The workflow starts only for tags from `v1.0.0` upwards (also `v1.2.3-rc.1`), and refuses a
  tag whose commit is not on `main` or whose name is not the version the build gives itself.
- It always ends with a draft. Publishing is done by a person, never by the workflow.
- With release immutability switched on, a published release and its tag cannot be changed.
- The published exe is built by GitHub's Windows machine, so it is not byte for byte the exe of
  a local candidate. The loader inside must be: same source, same LLVM version, same lock.

How a user checks a download (checksums, `gh attestation verify`) is in the
[README](../README.md#download-and-check).

## Signing

Version 1 is unsigned. `eng/pack.ps1` calls `eng/sign.ps1` for `relight.exe`; it does nothing
unless `RELIGHT_SIGN_COMMAND` is set, and no signing command has ever been run through it.
What signing would cost, who may have a certificate, what happens to the loader, and the plan
after the first release are in [ADR 0015](adr/0015-signing.md).

## After the workflow has made a draft

The full list is step 12 of [publishing.md](publishing.md). The short one:

- [ ] Download every file; every line of `SHA256SUMS.txt` checks; `gh attestation verify` succeeds for each zip.
- [ ] On the PC: the self-test, then the first-run walk, with these files.
- [ ] Scan with Microsoft Defender. If it flags a file, do not publish; report a false positive
      at https://www.microsoft.com/wdsi/filesubmission . Uploading to VirusTotal makes a file
      public and is the owner's decision.
- [ ] The notes promise nothing that was not tried.
- [ ] Publish the draft.
