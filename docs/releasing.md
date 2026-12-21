# Releasing

This page says what a Relight release is, how one is made and checked, and how anyone can check a
download. Relight 1.0.0 was released on 2026-12-15, 1.1.0, the first release with attestations, on
2026-12-17, and 1.2.0 on 2026-12-18. The repository (`https://github.com/dusanjovanovich/kotor-relight`) has been
public since 2026-12-17; what was different before that, and how each release went, is in the [history](#history)
at the end. What is still open is in [After 1.2.0](#after-120).

GitHub is the source of truth. `main` moves only through pull requests. A release is made only by the
release workflow on GitHub, never from a developer's machine: `eng/pack.ps1` builds the same files locally
to check them, not to publish them.

Who does what:

| | Who |
|---|---|
| Push a work branch, open or update its pull request, mark it ready | Anyone working on the change |
| Merge a pull request (squash), once `ci passed` is green | The maintainer, on GitHub |
| Push a version tag (`vX.Y.Z`) from a merged commit of `main` | The maintainer, from their own terminal |
| Approve a release run, publish the draft release | The maintainer |
| Start a workflow by hand (a release dry run, CI on `main`) | The maintainer |
| Change a repository setting (`pwsh eng/setup-repo.ps1 -Apply`) or a remote | The maintainer, from their own terminal |
| Push `main`, force-push someone else's branch | Nobody. The pre-push guard refuses `main`; the rulesets refuse force pushes |

## What a release consists of

`pwsh eng/pack.ps1` writes these to `artifacts/release/`:

| File | What it is |
|---|---|
| `relight-<version>-win-x64.zip` | The tool, below |
| `SHA256SUMS.txt` | The SHA-256 of each file |

The release workflow adds `relight-<version>.spdx.json`, a software bill of materials listing the NuGet
packages compiled into the exe, and its line in `SHA256SUMS.txt`. So a release has three files.

The workflow also stores two kinds of signed statement with GitHub (attestations), for every release made
since the repository became public:

- **build provenance** for each of the three files: which repository, workflow and commit built it, on
  GitHub's machine;
- the **bill of materials**, attested to the zip.

Two things that used to ship no longer do, since 1.0.0:

- **The self-test kit** (the loader in a stand-in game). Antivirus scanners flag its stand-in game more than
  any other file, and a player does not need it
  ([security.md](security.md#what-antivirus-scanners-say-about-relight)). It is a developer tool now. The gates
  build and check it on every run, and `pwsh eng/pack.ps1 -SelfTest` also writes it to `artifacts/selftest`
  (`relight-selftest-<version>-win-x86.zip`) for a developer's own test on a PC
  ([testing.md](testing.md#the-stand-in-game)). Nothing in `artifacts/selftest` is published.
- **The diagnostic build of the loader** (`native/diag`). The save fix's observe mode answers what it was
  made for. `eng/native.ps1` still compiles and checks it, so it does not rot.

Inside `relight-<version>-win-x64.zip`:

| File | What it is |
|---|---|
| `relight.exe` | One self-contained exe. It carries the loader and Synchro's graphics fix inside itself |
| `LICENSE`, `NOTICE.md`, `THIRD_PARTY_NOTICES.md`, `CREDITS.md`, `README.md` | As in the repository |
| `SOURCE.txt` | Which commit this exact build was made from, and where the source is |
| `first-test.ps1` | The script for a first trial on a copy of the game ([testing.md](testing.md#first-run-on-a-real-pc)) |
| `guides/intel.html`, `guides/amd.html`, `guides/nvidia.html` | The guides for each graphics card, as self-contained pages for offline use ([docs/guides](guides/README.md); `eng/guides.ps1` builds each from one source, `docs/guides/src/<card>.md`) |
| `licenses/K1-Modern-Driver-Compatibility-MPL-2.0.txt`, `licenses/K1-Modern-Driver-Compatibility-THIRD-PARTY-NOTICES.txt` | The graphics fix's licence and its own notices |
| `licenses/KotOR-Patch-Manager-MIT.txt` | The licence of the crash guards' source |
| `licenses/dotnet-runtime-LICENSE.txt`, `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` | From the .NET runtime pack that is inside the exe |
| `licenses/NuGet-packages-MIT.txt` | The packages compiled into the exe, each with version, authors and copyright, and the MIT text |

### How the exe is built

The exe is deliberately plain: not trimmed, not compressed, not self-extracting, not packed or obfuscated
([ADR 0005](adr/0005-plain-self-contained-exe.md)). It has an icon and the same manifest on every build
machine (run as the invoking user, long paths, UTF-8). A release build carries no paths of the machine it was
built on. It is not code-signed (see [Signing](#signing)).

On Windows, `eng/pack.ps1` also starts the packed `relight.exe` once (`--version`, `about`). Every other gate
runs the Debug build.

Every NuGet package in the exe is held to the content hash in its lock file. `eng/pack.ps1` restores the exe's
packages in locked mode and then publishes with `--no-restore`:

```
dotnet restore src/Relight.Cli --locked-mode -p:RuntimeIdentifier=win-x64 -p:SelfContained=true -p:RelightSingleFile=true
```

If a lock file would change, packing fails.

All four shipped projects set `EnableSingleFileAnalyzer=true` in every build (`Directory.Build.props`). Code
that would misbehave inside a one-file exe is then a build error in each of them, and the SDK's ILLink tasks
are in each lock file.

What a release exe is stands in one place: the `RelightSingleFile` group of `Relight.Cli.csproj`
(`PublishSingleFile`, `SelfContained`, and no trimming, compression or self-extraction). These are set only
through `RelightSingleFile`. Given as command-line properties they would reach the libraries and change their
package graph. The runtime (`-r win-x64`) stays on the command line: named in the project instead, it gives an
exe of other bytes. The switches `eng/pack.ps1` still repeats on its command line change nothing.

Not covered by a lock file: the .NET runtime pack and the apphost pack. NuGet downloads them without recording
them. They come from nuget.org at the SDK's version (`global.json` pins the SDK exactly), and NuGet checks
their repository signature.

## Versions and tags

Versions come from git tags (MinVer). The tag `v1.2.3` gives version `1.2.3`, `v1.2.3-rc.1` gives
`1.2.3-rc.1`, and commits after a tag get a `-dev.N` version. Only tags from `v1.0.0` upwards start the
release workflow.

Only `vX.Y.Z` release tags go to GitHub (the first, `v1.0.0`, on 2026-12-15). A `vX.Y.Z-rc.N` tag goes there
only for a [release rehearsal](#rehearsing-a-release). The local tags from development (`v0.x`, and the
release candidates up to the first public release) are never pushed, and neither are the candidates made for
tests on a PC.

The pre-push guard (`eng/hooks/pre-push`) holds every push to that. Turn it on once per clone with
`pwsh eng/install-hooks.ps1` (see [CONTRIBUTING.md](../CONTRIBUTING.md#after-cloning)). It lets a tag through
only when it is a release tag `vX.Y.Z` or a release-candidate tag `vX.Y.Z-rc.N` (X and N from 1, no other
suffix). It also refuses a push to `main`, every tag pushed from an automated coding tool's shell (`CLAUDECODE` set: tags
are pushed by hand from a normal terminal), and commits in which gitleaks finds a secret; without gitleaks it
refuses the push. The guard is local and can be skipped with `--no-verify`, which is never done.

On the server, GitHub's rulesets guard `main` and the version tags, deletions included (a deletion sends
nothing for the guard to check). Immutable releases are on, so a published release and its files cannot be
changed, and the "version tags" ruleset keeps a pushed `v*` tag from being moved or deleted. A mistake in a
release is fixed by the next patch version, never by editing the old one.

## The loader lock

A release carries exactly the loader that was reviewed. `native/LOADER.lock` holds its SHA-256 and the LLVM
version that produces it (23.1.7).

| Rule | Where it is enforced |
|---|---|
| `eng/pack.ps1` builds the loader itself, from the sources as they are, and stops at the first failure | `eng/pack.ps1`, step "loader" |
| An older loader is never shipped: `eng/native.ps1` removes `artifacts/payload` before it builds | `eng/native.ps1` |
| The loader that was built must be the one in the lock, or nothing is packed | `eng/pack.ps1` |
| The exe must contain exactly that loader | `eng/pack.ps1`, step "the exe carries the locked loader" |
| A loader change is a decision: `pwsh eng/native.ps1 -UpdateLock` records the new fingerprint, and the commit message says why | `eng/native.ps1`; review |
| On Windows in CI and in the release workflow, LLVM comes from LLVM's own release, checked by SHA-256 (`eng/tools.ps1`, pins in `eng/pinned-tools.ps1`). `RELIGHT_REQUIRE_NATIVE=1` turns a skipped native build, another LLVM version or a skipped loader run into a failure | `.github/workflows/ci.yml`, `release.yml` |

## How the release workflow works

`.github/workflows/release.yml` starts when a version tag is pushed. It has two jobs. The job that runs the
repository's code can write nothing, and the job that can write runs none of it:

```
 push tag vX.Y.Z (on main)
        │
        ▼
 build    Windows, read-only token
          the tag is a version, its commit is on main, the build calls itself that version
          LLVM and gitleaks: pinned downloads, checked by SHA-256 (eng/tools.ps1)
          eng/verify.ps1 (the full gate; gitleaks reads the whole history and must run)
          eng/pack.ps1 ─► the tool zip + SHA256SUMS.txt ─► bill of materials (.spdx.json)
          release notes: the CHANGELOG section for the version + how to check the download
          ─► one workflow artifact
        │
        ▼
 publish  Linux, waits for approval (the "release" environment, v* tags only)
          exactly three files, each matching SHA256SUMS.txt
          build provenance for every file; the bill of materials attested to the zip
          gh release create --draft --verify-tag   (--prerelease for vX.Y.Z-rc.N)
        │
        ▼
 a DRAFT release: nothing is public until the draft is published by hand
```

- **A dry run:** Actions > release > Run workflow, from any branch or tag. Only `build` runs: everything
  above up to the workflow artifact, which holds the files for seven days. Nothing is attested, and no
  release, draft or tag is made. A run started by hand cannot publish: unticking "dry-run" makes it fail.
- Every action is pinned to a commit SHA.
- Every job starts with Harden-Runner. **On the Linux jobs it blocks** (`egress-policy: block`, since
  2026-12-18): a connection to a host that is not in the job's `allowed-endpoints:` list fails the job. Each list
  was taken from what the jobs connected to in audit mode (the 1.1.0 release run, CI and `security.yml` runs of
  2026-12-17). That is the release's `publish` job, `ci.yml`'s `changes`, `native-host`, `workflows`, `docs` and `ci passed`, and
  `security.yml`'s jobs. **On the Windows jobs it only records** (audit): Harden-Runner offers block
  mode on GitHub's Linux runners only. The release's `build` job runs on Windows, so it records and blocks
  nothing. A job that fails with a blocked connection needs that host added to its list in a pull request, after
  checking why it is needed. Every host on a list must resolve: when one does not, Harden-Runner undoes its rules and the
  job runs unblocked (seen 2026-12-18 with a made-up host). GitHub's own domains (`github.com`, `*.github.com`,
  `*.githubapp.com`) are always allowed by Harden-Runner itself.
- `actionlint` and `zizmor` check the workflows on every pull request: the `workflows` job of `ci.yml`, and
  the `workflows` step of `eng/verify.ps1` when the tools are installed
  (`pwsh eng/tools.ps1 -Name actionlint,zizmor`).
- `ci.yml` packs on every ready pull request that changes code, so packing is proven before a tag is pushed.
  It keeps the files (the `zips-not-a-release` artifact) only from a run started by hand on `main`; a pull
  request keeps nothing.
- GitHub's Windows machine builds the published exe, so it is not byte for byte the exe of a local build.
  The loader inside must be: same source, same LLVM version, same lock.

## CI minutes

Standard GitHub runners cost nothing for a public repository, so CI and `security.yml` use no paid Actions
minutes. CI still runs once per change, sized to it:

| Run | When | Run time (measured 2026-12-15) |
|---|---|---|
| A draft pull request | Never: every job is skipped | None |
| A ready pull request that changes code | Opened ready, marked ready, or pushed to while ready | Windows verify 12 to 18 minutes (11.5 to 17 in the first runs, 18 with the 50 stand-in scenarios, 2026-12-16; about 12.5 with the 59 of loader 13 and with the 64 of the loader 14 pull request, 2026-12-21), MSVC 1 to 2, `native-host` (the loader's host tests and the fuzzers on Linux, since 2026-12-19) about 4 (expected, not yet measured), four Linux jobs about 1 each |
| A ready pull request that changes only docs | The same | The four Linux jobs, about 1 minute each |
| A squash merge into `main` | Never for `ci.yml`: the pull request's run checked that code (`security.yml` runs on the push) | None for `ci.yml` |
| A release (a pushed tag) | When a version tag is pushed | About 15 minutes (build 14, publish 1) |

CI has no macOS job: the gates run on the development Mac (`pwsh eng/verify.ps1`) before every pull request is
marked ready.

A pull request is marked ready only after `pwsh eng/verify.ps1` passed locally, so a run seldom has to be
repeated. Each push to a ready pull request runs CI again. Push the fixes for a review in one go, or turn the
pull request back into a draft (`gh pr ready --undo`) while working on it.

## After 1.2.0

1.1.0 was released on 2026-12-17 ([history](#110-the-first-attested-release-2026-12-17)), and 1.2.0 on 2026-12-18
([history](#120-2026-12-18)). Still open:

- [x] **Harden-Runner to block mode** (2026-12-18, in 1.2.0): on every Linux job, the release's `publish` job included.
      The Windows jobs, the release's `build` among them, stay in audit mode: block mode is not offered there.
- [ ] The notes to the credited authors, with the public link
      ([credits](credits-and-licences.md#telling-the-credited-authors)). Then a player's test on AMD graphics,
      from the public release and the [AMD guide](guides/amd.md).
- [x] GitHub's default labels that `.github/labels.yml` does not use were removed (2026-12-18).

## Rehearsing a release

Two ways to try the release workflow before the real tag. Both start from `main`.

- **A dry run** (Actions > release > Run workflow): only `build` runs. Check its artifact as in
  [Checking a draft](#checking-a-draft-before-publishing), as far as it applies. It finds a broken build before
  any tag exists.
- **A rehearsal with a release-candidate tag** (`vX.Y.Z-rc.N`), as 1.2.0-rc.1 was. Pick a number no
  local tag has used (the candidates made for PC tests stay local), and give it its own CHANGELOG section: the
  workflow refuses a tag without one. Push only that tag (`git push origin vX.Y.Z-rc.N`). Unlike the dry run,
  it also runs `publish`: the approval, the attestations and the draft. Check the draft pre-release as below,
  then delete it or publish it as a pre-release. The tag stays on GitHub for good (the version tags ruleset).

## A patch release (and every release after the first)

- [ ] **Branch** from an up-to-date `main`: `git switch main && git pull --ff-only && git switch -c fix/<what>`.
- [ ] **Fix**, with a test that fails before the fix and passes after it. Run `pwsh eng/check.ps1` before each
      commit.
- [ ] **CHANGELOG.md:** move the entries under `## [Unreleased]` into a section `## [X.Y.Z] - <date>`, and say
      what changed in the words a player would use. Point the `[Unreleased]` link line at `vX.Y.Z...HEAD`, and
      add the link line `[X.Y.Z]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/vX.Y.Z`. The
      release workflow refuses a tag without its section. Bump the patch number for fixes, the minor number for
      new features.
- [ ] **The version in the user-facing pages:** `README.md` (the latest release), `SUPPORT.md`, `ARCHITECTURE.md`
      (State), the known-limits heading in `docs/known-issues.md` and every link to its anchor, the status lines of
      the other docs, `docs/guides/README.md` (its opening line and the zip's name), and the three guides (the titles and the tick-box key in `eng/guides.ps1`, the text in
      `docs/guides/src/*.md`, then `pwsh eng/guides.ps1`). `eng/docs-check.ps1` (the docs job and `verify`) fails
      while any of these names another version than CHANGELOG's newest numbered section (since 2026-12-18; when
      1.1.0 was prepared, every guide still named 1.0.0 and nothing noticed).
- [ ] **Placeholders for the release day.** A release pull request may be prepared ahead. What only the day can
      fill in is marked with an HTML comment that starts with `RELEASE-DAY:` (for example a scan result), and
      the CHANGELOG date ends in `-XX` until then. The release workflow lists
      every one left and refuses the tag (step "No placeholder left for the release day").
- [ ] **Pull request** into `main`: push the branch (`git push -u origin fix/<what>`), open it as a **draft**
      (`gh pr create --draft`), run `pwsh eng/verify.ps1` locally, then mark it ready (`gh pr ready`). CI runs
      on the ready pull request, and it is squash-merged once `ci passed` is green.
- [ ] **Tag** the merged commit on `main` from your own terminal, and push **only that tag**:

```
git switch main && git pull --ff-only
git tag -a vX.Y.Z -m "Relight X.Y.Z"
git push origin vX.Y.Z
```

  Never `git push --tags`, `--all` or `--mirror`: they would send the old local tags. The pre-push guard
  refuses the `v0.x` ones, so such a push fails as a whole, but it lets local release candidates
  `vX.Y.Z-rc.N` through.
- [ ] **Approve:** Actions > the `release` run > "Review deployments" > approve, once `build` is green.
- [ ] **Review the draft** (next section). If anything is wrong, delete the draft
      (`gh release delete vX.Y.Z -R dusanjovanovich/kotor-relight`), fix it through a pull request, and release
      `vX.Y.(Z+1)`. The tag stays.
- [ ] **Publish** the draft. Download the zip once more from the public page, as a stranger would, and check
      its hash.

## Checking a draft before publishing

```
gh release download vX.Y.Z -R dusanjovanovich/kotor-relight -D release-check
cd release-check
tr -d '\r' < SHA256SUMS.txt | shasum -a 256 -c -
gh attestation verify relight-X.Y.Z-win-x64.zip -R dusanjovanovich/kotor-relight
gh attestation verify relight-X.Y.Z-win-x64.zip -R dusanjovanovich/kotor-relight --predicate-type https://spdx.dev/Document/v2.3
```

- [ ] The draft lists exactly three files: `relight-X.Y.Z-win-x64.zip`, `SHA256SUMS.txt`,
      `relight-X.Y.Z.spdx.json`.
- [ ] Every line of `shasum` says OK. Every `gh attestation verify` succeeds and names this repository and
      `.github/workflows/release.yml`.
- [ ] `relight.exe --version` and `relight about` on a Windows PC name the tagged version and the tagged
      commit.
- [ ] **VirusTotal:** upload the zip, `relight.exe` from inside it, and the loader (`binkw32.dll`, as
      `relight install` writes it) to https://www.virustotal.com. The files are about to be public anyway, and
      an upload is shared with the antivirus vendors.
      - A few detections by unknown engines are common for an unsigned exe that writes into a game folder.
      - A label from Microsoft's scanner, or a named malware family from several major engines: do not publish.
        Keep the release a draft and report the false positive to each vendor (Microsoft:
        https://www.microsoft.com/wdsi/filesubmission , "Software developer"). It stays a draft until the label
        is understood and answered.
      - Either way, write the result into [security.md](security.md#what-antivirus-scanners-say-about-relight)
        and the release notes. The loader in the files the workflow built must be the locked one. Earlier
        results are in the [history](#history).
- [ ] **On a Windows PC:** scan the unzipped folder with Microsoft Defender, and run the first-run walk
      ([testing.md](testing.md#first-run-on-a-real-pc)) with these files. The self-test kit is not among them:
      a developer builds it with `pwsh eng/pack.ps1 -SelfTest`.
- [ ] The notes read well and promise nothing that was not tried.

## How anyone can check a download

Every published file is listed in `SHA256SUMS.txt`. For a release made after the repository became public,
GitHub can also confirm where each file was built and what is in it. 1.0.0 was made while the repository was
private and has checksums only. The check needs the GitHub command-line tool, `gh`:

```
gh attestation verify relight-<version>-win-x64.zip -R dusanjovanovich/kotor-relight
gh attestation verify relight-<version>-win-x64.zip -R dusanjovanovich/kotor-relight --predicate-type https://spdx.dev/Document/v2.3
```

The first command proves that this repository's release workflow built the zip from the tagged commit. The
second shows the bill of materials attested to it. The steps for players are in the
[README](../README.md#verify-a-download).

## Signing

**Now:** version 1 is unsigned. Windows may show "Windows protected your PC" (SmartScreen) the first time, and
Smart App Control may block an unsigned exe; the README says what to do. The provenance attestation and the
checksums are what prove a file is genuine.

**Ready for it:** signing is one switch. `eng/pack.ps1` calls `eng/sign.ps1` for `relight.exe` before zipping.
`eng/sign.ps1` does nothing unless `RELIGHT_SIGN_COMMAND` is set. In the release workflow that value comes from
a repository variable of the same name, so signing starts the day that variable holds a signing command (for
example a SignPath or Azure Trusted Signing client) and the next tag is pushed.

The value is a JSON array of strings: the program, then its arguments. The program is an executable on `PATH`
or a path to one, not a PowerShell cmdlet, function, alias or script. For example:

```
["signtool", "sign", "/fd", "SHA256", "/tr", "http://time.certum.pl", "/td", "SHA256", "/a"]
```

The file's path is added as the last argument. The value is never evaluated as PowerShell. Whoever can set the
variable can name any program, so only repository administrators can change it. No signing command has ever
been run through it. What signing would cost, who may get a certificate, what happens to the loader, and the
plan after the first release are in [ADR 0015](adr/0015-signing.md). SignPath has not been applied for yet (the
maintainer's decision, as of 2026-12-19).

## A local release candidate

A candidate for the test on a real PC now goes through the release workflow as a pre-release
([a rehearsal](#rehearsing-a-release); 1.2.0-rc.1 did, on 2026-12-18). Up to 1.1.0-rc.2 a candidate was made on
the development Mac instead. Such a local candidate is not a public release: it is not attested, and it is built
on macOS, not by the release workflow. If one is needed again:

- [ ] `CHANGELOG.md` has a section for the version, with its date.
- [ ] `THIRD_PARTY_NOTICES.md` matches what ships.
- [ ] `pwsh eng/verify-full.ps1` passes, by exit code (verify, the native fuzzing, then pack, then screenshots).
- [ ] The commit is tagged locally: `git tag -a v1.0.0-rc.11 -m "Relight 1.0.0-rc.11"`. The tag is not pushed.
- [ ] `pwsh eng/pack.ps1 -SelfTest` once more, so the file names and the exe carry the tagged version.
- [ ] `artifacts/release/` holds the tool zip and `SHA256SUMS.txt`. The loader's fingerprint printed by
      `eng/native.ps1` is the one in `native/LOADER.lock`. The tool zip holds `first-test.ps1` and the folder
      `guides`. `artifacts/selftest/` holds the self-test zip, with `run-all.cmd` and five `run-selftest*.cmd`
      (six in 1.1.0-rc.1); it is the developer's own tool for this test and is not published.
- [ ] Copy the files to the PC and follow [testing.md](testing.md#first-run-on-a-real-pc), self-test first
      (stage 0).

## History

### The first release

`v1.0.0` was released on 2026-12-15, from a private repository, without attestations. This is how it was done.

The order mattered: **no version tag reaches GitHub before the repository is set up**, because a pushed `v*`
tag starts the release workflow. So no `v1.0.0` tag was made locally before the first push either: the
first push sent `main` and every local `vX.Y.Z` tag.

1. The history was cleaned of internal notes before anything was pushed. Every commit and tag was checked for
   internal paths, private addresses and secrets; only `main` and the `vX.Y.Z` release tags are pushed.
   A one-off script made the clean copy (used once, 2026-12-15; no longer in the repository, kept in the
   maintainer's notes). It never changed the repository it read. It cloned it,
   removed every path listed in `eng/internal-paths.txt` from every commit and tag, set every author,
   committer and tagger address to the noreply address, and checked the copy: no listed path in any commit,
   no other address, no local user or host name, gitleaks, `eng/check.ps1`. The cleaning changed history
   only: the script also proved that the files at `main` were byte for byte what they had been (the same git
   tree before and after).
2. The first push sent `main` only. Its dry run must say so: no release tag.
3. `pwsh eng/setup-repo.ps1 -Visibility private`, its dry run read, then the same with `-Apply` (without
   `-Visibility` for a public repository; the switch was removed on 2026-12-19, and the script now refuses a
   private repository). It sets the description, topics, merge rules, secret scanning with
   push protection, private vulnerability reporting, Dependabot, immutable releases, the Actions policy, the
   rulesets (main: a pull request and a green `ci passed`, no force push, no deletion; version tags: never
   moved or deleted), the `release` environment with the maintainer as required reviewer, and the labels from
   `.github/labels.yml`. It lists whatever GitHub refuses, and for a private repository what waits until it
   is public.
4. The first `ci` run was green from top to bottom. Fixes go through pull requests; a failing check is never
   weakened to pass.
5. Optional: a [dry run](#rehearsing-a-release) of the release workflow from `main`. A private repository
   needs no rehearsal with a candidate tag: its first release is seen by invited people only, and its draft
   can be deleted and made again.
6. `v1.0.0`: the commit of `main` whose `ci` run was green was tagged, only that tag was pushed, and the
   release went on as in [A patch release](#a-patch-release-and-every-release-after-the-first) from
   "Approve" (a private repository has no approval step).

VirusTotal, 2026-12-15: the files of 1.0.0-rc.11, the code of 1.0.0, were scanned. `relight.exe`: 0 of 67. The
loader (version 10, the locked one): 0 of 69. An earlier candidate's loader (version 9) had 3 of 69, Microsoft
among them. The files the release workflow builds are scanned again before they are published.

### Before the repository was public (2026-12-15 to 2026-12-17)

The repository went on GitHub as a private repository on 2026-12-15, so that a few invited people could try
1.0.0, and was made public on 2026-12-17. A private repository on GitHub's free plan lacks some of what this
page relies on:

| | Private (2026-12-15 to 2026-12-17) | Public |
|---|---|---|
| Release files | The same three files, a draft reviewed and published by hand; visible to invited people only (1.0.0) | The same, for everyone |
| Build attestations | **None.** `publish-private` ran in place of `publish`; `SHA256SUMS.txt` was the only check, and the release notes said so | Provenance and the bill of materials, from the first release made after it became public |
| Approval before publishing (the `release` environment) | None: the tag push went straight to the draft | Each run is approved by hand |
| Immutable releases | On (GitHub allows them for a private repository) | On |
| Eight settings `setup-repo.ps1 -Visibility private -Apply` left waiting (2026-12-15): the rulesets for `main` and for version tags; the `release` environment's required reviewer and its `v*` tag rule; approval of fork pull requests from all outside contributors; secret scanning with push protection; private vulnerability reporting; code scanning's default setup switched off (this repository uses `security.yml`) | Waited: on the free plan GitHub refuses them, or has them only for public repositories | Applied by `setup-repo.ps1` run again without `-Visibility` |
| CodeQL, dependency review, Scorecard (`security.yml`) | Skipped | Run |
| Harden-Runner | Skipped (its free tier is for public repositories) | Audit mode, then block mode on the Linux jobs (2026-12-18); audit on Windows |
| The macOS job of `ci.yml` | Only by hand (Run workflow, "macos" ticked): a private repository has a monthly allowance of Actions minutes, and a macOS minute counts ten times | Still only by hand, then removed after 1.2.0: GitHub gave it no runner either time it was started (2026-12-17), and the Mac runs the same gates before every push |
| Dependabot version updates | Paused (`open-pull-requests-limit: 0`); security updates still arrived | Monthly |
| `main` and the tags on the server | The pre-push guard held back pushes, but nothing stopped a deletion of `main` or a tag; immutable releases protected only the files of published releases | The rulesets guard them, deletions included |

Up to 1.2.0 the workflows decided this at run time, from `github.event.repository.private` (a scheduled run's event
has no repository in it, so `security.yml` asked GitHub in a first job, `visibility`). The repository stays public,
and that code was removed after 1.2.0. While the
repository was private, gitleaks (in the Windows gate) and the pre-push guard kept secrets out (both still
run), and only trusted people were collaborators: a collaborator of a personal repository can push.

The Actions minutes of December 2026 ran out on 2026-12-16. Pull requests #8, #9, #13 and #14 were merged on a
passing local `pwsh eng/verify.ps1` on their exact head commit, without CI; each description says so. From
2026-12-17 CI runs on every ready pull request again.

### The switch, 2026-12-17

The repository was switched to public on 2026-12-17, earlier than planned, with
`gh repo edit --visibility public`. Then `pwsh eng/setup-repo.ps1 -Apply` (without `-Visibility`) applied the
settings that had waited (the table above). Pull request #10 put what was true only while private into the
past tense, or switched it on: the three `open-pull-requests-limit: 0` lines left `.github/dependabot.yml`;
this page, `docs/security.md`, `docs/testing.md`, the workflow headers and `eng/hooks/pre-push` were reworded;
the release badge in the README came on. No workflow logic changed, only comments.

The first public CI runs were green the same day. The Windows job ran `eng/loader-run.ps1` with loader 12: 48
scenarios on `main`, and all 54 on pull request #12, with the Windows-only tests. CodeQL and dependency review
ran on the pull requests. `pwsh eng/setup-repo.ps1 -Apply` ended with "Done: every setting": the rulesets
`main` and `version tags` are active, and the `release` environment requires approval for `v*` tags.

### 1.1.0, the first attested release (2026-12-17)

- The PC check of loader 12 passed on the test PC with the candidate 1.1.0-rc.2
  ([testing](testing.md#the-pc-check-of-loader-12)).
- The release pull request (#11) merged on green CI. The maintainer tagged `v1.1.0` on its merge commit
  (`699993f`) and approved the `release` environment. The run built the files, found no placeholder for the release
  day, checked that the exe carries the locked loader, attested the build and the SBOM, and made the draft.
- The draft held exactly the three files. `SHA256SUMS.txt` checked, and both `gh attestation verify` lines passed:
  built by `release.yml` at `refs/tags/v1.1.0` from `699993f`. On VirusTotal no engine flagged `relight.exe`,
  the zip or the loader ([security](security.md#what-antivirus-scanners-say-about-relight)).
- Published the same day. A download without signing in checked against `SHA256SUMS.txt`.
- GitHub answered both the edit of the draft's notes and the publishing with "HTTP 500", yet both had been
  applied. After a server error, read the release's state (`gh api repos/dusanjovanovich/kotor-relight/releases`)
  before trying again.

### 1.2.0 (2026-12-18)

- The candidate 1.2.0-rc.1 was made by the release workflow, from its pushed tag, as a draft pre-release (kept, never published): a rehearsal
  of the release. Its files went through [the PC check of loader 13](testing.md#the-pc-check-of-loader-13)
  on the test PC and were scanned on VirusTotal.
- The release pull request (#26) was merged and `v1.2.0` tagged on its merge commit (`91924e5`); the release was
  published the same day.
- On VirusTotal no engine flagged `relight.exe`, the zip or the loader
  ([security](security.md#what-antivirus-scanners-say-about-relight)). The released zip, as downloaded from
  GitHub, ran on the test PC.
