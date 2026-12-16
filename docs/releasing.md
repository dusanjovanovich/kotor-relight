# Releasing

How a Relight release is made, checked and published, and how anyone can check a download. Relight
1.0.0 was released on 2026-12-15 from GitHub (`https://github.com/dusanjovanovich/kotor-relight`,
private for now; what that changes is in [While the repository is private](#while-the-repository-is-private)).
GitHub is the source of truth: `main` moves only through pull requests, and a release is made only
by the release workflow on GitHub, never from a developer's machine (`eng/pack.ps1` builds the same
files locally to check them, not to publish them).

Who does what:

| | Who |
|---|---|
| Push a work branch, open or update its pull request, mark it ready | Anyone working on the change, a coding agent included |
| Merge a pull request (squash) | The owner, on GitHub |
| Push a version tag (`vX.Y.Z`), from a merged commit of `main` | The owner, from their own terminal. The pre-push guard refuses a tag from a coding agent's session |
| Approve a release run, publish the draft release | The owner |
| Start a workflow by hand (a release dry run, CI with macOS) | The owner |
| Push `main`, force-push someone else's branch, change a remote or a repository setting | Nobody: the pre-push guard refuses `main`, and the rest is the owner's on GitHub |

## What a release consists of

`pwsh eng/pack.ps1` writes these to `artifacts/release/`:

| File | What it is |
|---|---|
| `relight-<version>-win-x64.zip` | The tool, below |
| `SHA256SUMS.txt` | The SHA-256 of each file |

The release workflow adds `relight-<version>.spdx.json` (a software bill of materials: the NuGet
packages compiled into the exe) and its line in `SHA256SUMS.txt`. So a release has three files. Once the
repository is public, the workflow also stores two kinds of signed statement with GitHub (attestations):
**build provenance** for every one of the three files (which repository, workflow and commit built it, on
GitHub's machine) and the **bill of materials** attested to the zip.

The self-test kit (the loader in a stand-in game) is no longer part of a release (since 1.0.0). Antivirus
scanners flag its stand-in game more than any other file, and a player does not need it
([security.md](security.md#what-antivirus-scanners-say-about-relight)). It is a developer tool now: the gates
build and check it on every run, and `pwsh eng/pack.ps1 -SelfTest` also writes it to `artifacts/selftest`
(`relight-selftest-<version>-win-x86.zip`) for a developer's own test on a PC
([testing.md](testing.md#the-stand-in-game)). Nothing in `artifacts/selftest` is published.

The diagnostic build of the loader (`native/diag`) is no longer part of a release (since 1.0.0):
the save fix's observe mode answers what it was made for. It is still compiled and checked by
`eng/native.ps1`, so it does not rot.

Inside `relight-<version>-win-x64.zip`:

| File | What it is |
|---|---|
| `relight.exe` | One self-contained exe. It carries the loader and Synchro's graphics fix inside itself |
| `LICENSE`, `NOTICE.md`, `THIRD_PARTY_NOTICES.md`, `CREDITS.md`, `README.md` | As in the repository |
| `SOURCE.txt` | Which commit this exact build was made from, and where the source is |
| `first-test.ps1` | The script for a first trial on a copy of the game ([testing.md](testing.md#first-run-on-a-real-pc)) |
| `guides/intel.html`, `guides/amd.html`, `guides/nvidia.html` | The guides for each graphics card, as self-contained pages for offline use ([docs/guides](guides/README.md); built by `eng/guides.ps1` from one source each, `docs/guides/src/<card>.md`) |
| `licenses/K1-Modern-Driver-Compatibility-MPL-2.0.txt`, `licenses/K1-Modern-Driver-Compatibility-THIRD-PARTY-NOTICES.txt` | The graphics fix's licence and its own notices |
| `licenses/KotOR-Patch-Manager-MIT.txt` | The licence of the crash guards' source |
| `licenses/dotnet-runtime-LICENSE.txt`, `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` | From the .NET runtime pack that is inside the exe |
| `licenses/NuGet-packages-MIT.txt` | The packages compiled into the exe, each with version, authors and copyright, and the MIT text |

The exe is deliberately plain: not trimmed, not compressed, not self-extracting, not packed or
obfuscated ([ADR 0005](adr/0005-plain-self-contained-exe.md)). It has an icon and the same
manifest (run as the invoking user, long paths, UTF-8) on every build machine, and a release
build carries no paths of the machine it was built on. It is not code-signed (see
[Signing](#signing)).

On Windows, `eng/pack.ps1` also starts the packed `relight.exe` once (`--version`, `about`): every
other gate runs the Debug build. `eng/pack.ps1` restores the exe's packages in locked mode (`dotnet restore src/Relight.Cli
--locked-mode -p:RuntimeIdentifier=win-x64 -p:SelfContained=true -p:RelightSingleFile=true`) and
then publishes with `--no-restore`; the lock files must not change, or packing fails. So every NuGet
package in the exe is held to the content hash in its lock file. All four shipped projects have
`EnableSingleFileAnalyzer=true` in every build (`Directory.Build.props`), so that code which would misbehave
inside a one-file exe is a build error in each of them and the SDK's ILLink tasks are in each lock file.
What a release exe is stands in one place, the `RelightSingleFile` group of `Relight.Cli.csproj`
(`PublishSingleFile`, `SelfContained`, and no trimming, compression or self-extraction): those are set only
through `RelightSingleFile`, because as command-line properties they would reach the libraries and change
their package graph. The runtime (`-r win-x64`) stays on the command line: named in the project instead, it
gives an exe of other bytes. The switches `eng/pack.ps1` still repeats on its command line change nothing. Not covered by a lock file: the .NET runtime
pack and the apphost pack, which NuGet downloads without recording them; they come from nuget.org at
the SDK's version (`global.json` pins the SDK exactly) and NuGet checks their repository signature.

## Versions and tags

Versions come from git tags (MinVer): the tag `v1.2.3` gives version `1.2.3`, `v1.2.3-rc.1` gives
`1.2.3-rc.1`, and commits after a tag get a `-dev.N` version. Only tags from `v1.0.0` upwards start
the release workflow. The local tags from development (`v0.x`, and the release candidates up to
the first public release) are never pushed: only `vX.Y.Z` release tags go to GitHub (the first, `v1.0.0`,
on 2026-12-15), and a `vX.Y.Z-rc.N` tag only for the release rehearsal below.

The pre-push guard (`eng/hooks/pre-push`, turned on once per clone with `pwsh eng/install-hooks.ps1`,
see [CONTRIBUTING.md](../CONTRIBUTING.md#after-cloning)) holds every push to that: a tag passes it only
when it is a release tag `vX.Y.Z` or a release-candidate tag `vX.Y.Z-rc.N` (X and N from 1, no
other suffix), so a tag push goes through the same guard as any other push. A candidate tag is
pushed only for the release rehearsal below; the candidates made for tests on a PC stay local. The
guard also refuses a push to `main`, any tag pushed from a coding agent's session (where `CLAUDECODE`
is set), and commits in which gitleaks finds a secret (without gitleaks it refuses the push). It is
local and can be skipped (`--no-verify`: never). Once GitHub allows them (a public repository, or a
paid plan), its rulesets guard `main` and the tags on the server too. Until then the guard holds back pushes, but
nothing stops a deletion of `main` or a tag (a deletion sends nothing for the guard to check); immutable
releases protect only the files of published releases.

Immutable releases are on, so a published release and its files cannot be changed. Once the repository is
public, the "version tags" ruleset also keeps a pushed `v*` tag from being moved or deleted. A mistake in a release is
fixed by the next patch version, never by editing the old one.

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
| On Windows in CI and in the release workflow, LLVM comes from LLVM's own release, checked by SHA-256 (`eng/tools.ps1`), and `RELIGHT_REQUIRE_NATIVE=1` turns a skipped native build, another LLVM version or a skipped loader run into a failure | `.github/workflows/ci.yml`, `release.yml` |

## How the release workflow works

`.github/workflows/release.yml` starts when a version tag is pushed. It has two jobs, so that the
part that runs the repository's code can write nothing, and the part that can write runs none of
it:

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
 publish  Linux, waits for the owner's approval (the "release" environment, v* tags only)
          exactly three files, each matching SHA256SUMS.txt
          build provenance for every file; the bill of materials attested to the zip
          gh release create --draft --verify-tag   (--prerelease for vX.Y.Z-rc.N)
          (a private repository: the job "publish-private" instead, the same without the
           approval and the attestations)
        │
        ▼
 a DRAFT release: nothing is public until the owner presses Publish
```

- **A dry run:** Actions > release > Run workflow, from any branch or tag. Only `build` runs:
  everything above up to the workflow artifact, which holds the files for seven days. Nothing is
  attested and no release, draft or tag is made. A run started by hand cannot publish: unticking
  "dry-run" makes it fail.
- Every action is pinned to a commit SHA; every job starts with Harden-Runner in audit mode (it
  records the network connections, blocks nothing). After the first green release run (a dry run
  is enough), its Harden-Runner report gives the endpoints the build job uses; the `build` job then
  switches to `egress-policy: block` with those `allowed-endpoints:` (a comment at the job's first
  step says the same), and `ci.yml`'s jobs may follow; `actionlint` and `zizmor` check the workflows
  on every pull request (the `workflows` job of `ci.yml`, and the `workflows` step of
  `eng/verify.ps1` when the tools are installed: `pwsh eng/tools.ps1 -Name actionlint,zizmor`).
- `ci.yml` packs on every ready pull request that changes code, so packing is proven before a tag is
  pushed, but keeps the files (the `zips-not-a-release` artifact) only from a run the owner starts by
  hand on `main`; a pull request keeps nothing.
- The published exe is built by GitHub's Windows machine, so it is not byte for byte the exe of a
  local build. The loader inside must be: same source, same LLVM version, same lock.

## While the repository is private

The repository is published private first, so that a few invited people can try 1.0.0, and made
public later. A private repository on GitHub's free
plan lacks some of what the rest of this page relies on. What changes, and only until it is public:

| | Private | Public |
|---|---|---|
| Release files | The same three files, a draft the owner reviews and publishes; visible to invited people only | The same, for everyone |
| Build attestations | **None.** `publish-private` runs in place of `publish`; `SHA256SUMS.txt` is the only check, and the release notes say so | Provenance and the bill of materials, from the first release made after it is public |
| Approval before publishing (the `release` environment) | None: the tag push goes straight to the draft | The owner approves each run |
| Immutable releases | On (GitHub allows them for a private repository) | On |
| Eight settings `setup-repo.ps1 -Visibility private -Apply` left waiting (2026-12-15): the rulesets for `main` and for version tags; the `release` environment's required reviewer and its `v*` tag rule; approval of fork pull requests from all outside contributors; secret scanning with push protection; private vulnerability reporting; code scanning's default setup switched off (this repository uses `security.yml`) | Wait: GitHub refuses them, or has them only for public repositories, on the free plan | Applied by `setup-repo.ps1` run again without `-Visibility` |
| CodeQL, dependency review, Scorecard (`security.yml`) | Skipped | Run |
| Harden-Runner | Skipped (its free tier is for public repositories) | Audit mode, then block mode |
| The macOS job of `ci.yml` | Only by hand (Run workflow, "macos" ticked): a private repository has a monthly allowance of Actions minutes ([CI minutes](#ci-minutes)) and a macOS minute counts ten times | Runs on every ready pull request that changes code |
| Dependabot version updates | Paused (`open-pull-requests-limit: 0`); security updates still arrive | Monthly |

The workflows decide this from `github.event.repository.private`, so nothing has to be edited in
them when the repository becomes public. A scheduled run's event has no repository in it, so
`security.yml` asks GitHub instead, in its first job (`visibility`). While it is private, gitleaks (in the Windows gate) and the
pre-push guard are what keep secrets out, and only people the owner trusts are collaborators: a
collaborator of a personal repository can push.

### CI minutes

GitHub's free plan gives 2,000 Actions minutes a month to all of the owner's private repositories
together. A Windows minute counts twice, a macOS minute ten times, and each job is rounded up to a
whole minute. When they run out, CI stops in every private repository until the month ends. So CI
runs once per change, sized to it:

| Run | When | Minutes (measured 2026-12-15) |
|---|---|---|
| A draft pull request | Never: every job is skipped | 0 |
| A ready pull request that changes code | Opened ready, marked ready, or pushed to while ready | About 30 to 45 (Windows verify 12 to 18 x 2, MSVC 1 to 2 x 2, four Linux jobs 1 each; the Windows job took 11.5 to 17 minutes in the first runs and 18 with the 50 stand-in scenarios, 2026-12-16) |
| A ready pull request that changes only docs | The same | About 4 (the four Linux jobs) |
| A squash merge into `main` | Never: the pull request's run checked that code | 0 |
| A release (a pushed tag) | When the owner tags | About 29 (build 14 x 2, publish 1) |
| CI with macOS, by hand | When the owner asks | Not measured yet; at 15 minutes it would be 150 |

A pull request is marked ready only after `pwsh eng/verify.ps1` passed locally, so a run seldom has to
be repeated. Pushing to a ready pull request runs CI again: push the fixes for a review in one go,
or turn the pull request back into a draft (`gh pr ready --undo`) while working on it.

**When the minutes have run out** (first on 2026-12-16, until they reset on 2027-01-01; the owner's decision).
GitHub's free plan has no branch protection for a private repository, so a merge is never blocked by a red or
missing CI run: the rule is the project's own. Until the reset:

| Change | Merged on | Why |
|---|---|---|
| What the Mac can prove: the tool's logic, tests, docs, scripts | A passing `pwsh eng/verify.ps1` on the pull request's exact head commit. The CI run that marking it ready starts is cancelled at once (`gh run cancel`): the minutes are shared with the owner's other private repositories. Its description says so ("Merged on local verify at <sha>; CI not run (Actions minutes, December 2026)") | The local gate runs everything CI runs except the Windows lanes |
| Windows-only proof: `eng/loader-run.ps1`'s scenarios, Microsoft's compiler, the Windows adapters, a loader change | CI after the reset | The Mac cannot run them |
| A release | Waits for the reset | The release workflow builds on GitHub's Windows machine |

**The exception of M11 (the owner's decision, 2026-12-16; design review finding 14).** Loader 12 (interface
scaling removed) and the Windows adapters of PR #8 (the console mode, registry values of another kind, the folder
identity wiring) were merged on local verify before any CI run, against the second row above. Their Windows proof
(`eng/loader-run.ps1` with loader 12, `RealLinkTests`, `RealConsoleEscapesTests`, `RealRegistryValueTests`) comes
from January's first CI run on `main`, and **that run must be green before the repository goes public and before
1.1.0 is tagged** ([Making it public, once](#making-it-public-once)). The Windows-only tests of
`m11/windows-tests` stay a draft pull request until that run.

Pushing to `main` directly stays refused (the pre-push guard): the pull request keeps the record.

### Making it public, once

The order, in January 2027 (the owner's decision, 2026-12-16): the switch to public first, then the notes to the
credited authors with the link, then the AMD test from the public release.

1. **CI green.** The Actions minutes reset on 2027-01-01. With the owner's go-ahead, one CI run on `main`
   (`gh workflow run`). It must be green, the Windows lane included: `eng/loader-run.ps1` with loader 12 and the
   Windows-only tests ([testing](testing.md#what-was-tested-where-for-110)). Then the draft pull request of
   `m11/windows-tests` is marked ready and its run must be green too.
2. **The owner's PC check of loader 12**, about 30 minutes, with the zip `pwsh eng/pack.ps1` builds:
   [the January PC check](testing.md#the-january-pc-check-of-loader-12).
3. **The switch:**
   - [ ] With the publishing kit (the owner's own scripts, kept outside this repository): `./publish.sh
         --make-public relight`. It checks the whole published history again on a fresh clone, lists the workflow
         runs whose logs and artifacts become public with the repository, and only then changes the visibility.
   - [ ] **No tag is pushed until the next step is done:** until then the `release` environment has no approval step.
   - [ ] `pwsh eng/setup-repo.ps1`, then `-Apply`, now without `-Visibility`: everything that waited. Check what it
         set: it ends with "Done: every setting" and lists nothing as waiting; `gh api repos/dusanjovanovich/kotor-relight/rulesets`
         lists `main` and `version tags` as active; the `release` environment has the owner as reviewer and a `v*` tag rule;
         private vulnerability reporting, secret scanning and push protection are on.
   - [ ] **The flip pull request**, one for all that was true only while private: remove the three
         `open-pull-requests-limit: 0` lines from `.github/dependabot.yml`; turn the "while private" wording of this page,
         `docs/security.md` (Status), `docs/testing.md` (the `security.yml` row, after its first run), the workflow headers
         (`ci.yml`, `release.yml`, `security.yml`), `.github/dependabot.yml` and `eng/hooks/pre-push` into the past tense;
         remove the CI-minutes rule above; switch on the release badge in the README. Its run is the first under the
         `main` ruleset, and the first with the macOS job, Harden-Runner, CodeQL and dependency review. The Scorecard
         runs on the push to `main` its merge makes.
   - [ ] Read the Actions tab: every run of the flip and of `main` green.
   - [ ] Optional: delete the failed workflow runs of 2026-12-15 if they should not become public (`--make-public` lists
         the runs); remove GitHub's default labels that `.github/labels.yml` does not use.
4. **Tag `v1.1.0`, the first attested release** ([A patch release](#a-patch-release-and-every-release-after-the-first)):
   - [ ] **Attestations:** the `publish` job (approval, the two attest steps) has never run, only `publish-private`
         has. Either a release-candidate rehearsal first (below, "For a public repository only"), or accept that this
         release is its first run, as a draft that can be deleted.
   - [ ] Before the draft is published, the files GitHub built are scanned on VirusTotal (the check list under
         [Checking a draft before publishing](#checking-a-draft-before-publishing)), and the loader in its zip is the
         locked one (`native/LOADER.lock`, loader 12).
   - [ ] The notes get the `gh attestation verify` lines (the user guide and the 1.0.0 notes say releases after
         the change to public have an attestation).
   - [ ] **Harden-Runner** to block mode after a green run: the owner reads the report of the release run (or of a
         dry run started by hand, Actions > release > Run workflow), then switches the build job to block mode
         through a pull request, as described above.
5. **The notes to the credited authors**, with the public link ([credits](credits-and-licences.md#telling-the-credited-authors));
   the owner sends them. Then **the AMD test** by a player, from the public release and the
   [AMD guide](guides/amd.md).

What changes for CI minutes: standard GitHub runners are free for public repositories, so the macOS job (it switches
on by itself) and `security.yml` cost nothing there. The monthly 2,000 minutes then only cover the owner's other,
private repositories.

## The first release

Done once, by the owner, when the repository went on GitHub: `v1.0.0` was released on 2026-12-15 (a
private repository, no attestations). Kept as the record of how. The order matters: **no version tag
reaches GitHub before the repository is set up**, because a pushed `v*` tag starts the release
workflow. So no tag `v1.0.0` is made locally before the first push either (the publishing kit pushes
`main` and every local `vX.Y.Z` tag).

- [ ] The repository is published with its history cleaned of internal notes: every commit and tag
      checked for internal paths, private addresses and secrets before anything is pushed; only
      `main` and the `vX.Y.Z` release tags are pushed. `eng/clean-history.ps1` makes the clean
      copy and never changes the repository it reads: it clones it, removes every path listed in
      `eng/internal-paths.txt` from every commit and tag, sets every author, committer and tagger
      address to the given noreply address, and checks the copy (no listed path in any commit, no
      other address, no local user or host name, gitleaks, `eng/check.ps1`).
      `pwsh eng/clean-history.ps1 -Email <id>+<login>@users.noreply.github.com` is a dry run in a
      temporary folder; `-DryRun:$false -Target <new folder>` leaves the copy there.
      The cleaning changes history only: the script also proves that the files at `main` are byte
      for byte what they were (the same git tree before and after).
- [ ] The first push, with the publishing kit, sends `main` only (its dry run must say so: no
      release tag).
- [ ] `pwsh eng/setup-repo.ps1 -Visibility private`, read the dry run, then the same with `-Apply`
      (without `-Visibility` for a public repository): the description, topics, merge rules, secret
      scanning with push protection, private vulnerability reporting, Dependabot, immutable
      releases, the Actions policy, the rulesets (main: a pull request and a green `ci passed`, no
      force push, no deletion; version tags: never moved or deleted), the `release` environment with
      the owner as required reviewer, and the labels from `.github/labels.yml`. It lists whatever
      GitHub refuses, and for a private repository what waits until it is public.
- [ ] The first `ci` run is green from top to bottom (fixes go through pull requests; a failing
      check is never weakened to pass).
- [ ] Optional, first: a dry run of the release workflow started by hand from `main` (Actions >
      release > Run workflow); only `build` runs, and its artifact is checked as in "Checking a
      draft" below, as far as it applies. It finds a broken build before any tag exists.
- [ ] For a public repository only, a rehearsal with a release-candidate tag (`vX.Y.Z-rc.N`) on
      `main`, with a number no local tag has used (the candidates made for PC tests stay local) and
      its own CHANGELOG section (the workflow refuses a tag without one): push only that tag
      (`git push origin vX.Y.Z-rc.N`). The draft pre-release it makes is checked as below, then
      deleted or published as a pre-release. Unlike the dry run it also runs `publish`: the
      approval, the attestations and the draft. The tag stays on GitHub for good (the version tags
      ruleset). A private repository needs no rehearsal: its first release is seen by invited
      people only, and its draft can be deleted and made again.
- [ ] `v1.0.0`: tag the commit of `main` whose `ci` run is green, push only that tag, then as in
      the next section from "Approve" (a private repository has no approval step).

## A patch release (and every release after the first)

- [ ] **Branch** from an up-to-date `main`: `git switch main && git pull --ff-only && git switch -c fix/<what>`.
- [ ] **Fix**, with a test that fails before the fix and passes after it. `pwsh eng/check.ps1`
      before each commit.
- [ ] **CHANGELOG.md:** move the entries under `## [Unreleased]` into a section `## [X.Y.Z] - <date>`, point the
      `[Unreleased]` link line at `vX.Y.Z...HEAD`, and say what changed in the words a player
      would use, and the link line `[X.Y.Z]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/vX.Y.Z`.
      The release workflow refuses a tag without its section. Bump the patch number for fixes, the
      minor number for new features.
- [ ] **Pull request** into `main`: push the branch (`git push -u origin fix/<what>`), open it as a
      **draft** (`gh pr create --draft`), run `pwsh eng/verify.ps1` locally, then mark it ready
      (`gh pr ready`). CI runs on the ready pull request; the owner squash-merges it on GitHub once
      `ci passed` is green.
- [ ] **Tag** (the owner, from their own terminal) the merged commit on `main`, and push **only that tag**:

```
git switch main && git pull --ff-only
git tag -a vX.Y.Z -m "Relight X.Y.Z"
git push origin vX.Y.Z
```

  Never `git push --tags`, `--all` or `--mirror`: they would send the old local tags (the pre-push
  guard refuses the `v0.x` ones, so such a push fails as a whole, but it lets local release
  candidates `vX.Y.Z-rc.N` through).
- [ ] **Approve:** Actions > the `release` run > "Review deployments" > approve, once `build` is green.
- [ ] **Review the draft** (next section). If anything is wrong: delete the draft
      (`gh release delete vX.Y.Z -R dusanjovanovich/kotor-relight`), fix through a pull request,
      and release `vX.Y.(Z+1)`; the tag stays.
- [ ] **Publish** the draft. Download the zip once more from the public page, as a stranger would,
      and check its hash.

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
- [ ] Every line of `shasum` says OK; every `gh attestation verify` succeeds and names this
      repository and `.github/workflows/release.yml` (a release made while the repository was
      private has no attestation: leave the two `gh attestation` lines out).
- [ ] `relight.exe --version` and `relight about` on a Windows PC name the tagged version and the
      tagged commit.
- [ ] **VirusTotal:** upload the zip, `relight.exe` from inside it, and the loader (`binkw32.dll`, as
      `relight install` writes it) to https://www.virustotal.com (the files are about to be public anyway; an
      upload is shared with the antivirus vendors). A few detections by unknown engines are common for an
      unsigned exe that writes into a game folder. A label from Microsoft's scanner, or a named malware
      family from several major engines: do not publish the draft release; hold it back and report the false
      positive to each vendor (Microsoft: https://www.microsoft.com/wdsi/filesubmission , "Software developer").
      It stays a draft until the label is understood and answered. Write the result into
      [security.md](security.md#what-antivirus-scanners-say-about-relight) and the release notes either way.
      Where this stands: on 2026-12-15 the files of 1.0.0-rc.11, the code of 1.0.0, were scanned.
      `relight.exe`: 0 of 67. The loader (version 10, the locked one): 0 of 69. An earlier candidate's loader
      (version 9) had 3 of 69, Microsoft among them. The files the release workflow builds are scanned again
      before they are published, and the loader in them must be the locked one.
- [ ] **On a Windows PC:** scan the unzipped folder with Microsoft Defender; run the first-run walk
      ([testing.md](testing.md#first-run-on-a-real-pc)) with these files. The self-test kit is not among
      them: a developer builds it with `pwsh eng/pack.ps1 -SelfTest`.
- [ ] The notes read well and promise nothing that was not tried.

## How anyone can check a download

Every published file is listed in `SHA256SUMS.txt`. For a release made after the repository
became public (not 1.0.0, which was made while it was private and has checksums only), GitHub can
also confirm where each file was built and what is in it (requires the GitHub command-line tool,
`gh`):

```
gh attestation verify relight-<version>-win-x64.zip -R dusanjovanovich/kotor-relight
gh attestation verify relight-<version>-win-x64.zip -R dusanjovanovich/kotor-relight --predicate-type https://spdx.dev/Document/v2.3
```

The first command proves the zip was built by this repository's release workflow from the tagged
commit; the second shows the bill of materials attested to it. The steps for players are in the
[README](../README.md#verify-a-download).

## Signing

**Now:** version 1 is unsigned. Windows may show "Windows protected your PC" (SmartScreen) the
first time, and Smart App Control may block an unsigned exe; the README says what to do. The
provenance attestation and the checksums are what prove a file is genuine.

**Ready for it:** signing is one switch. `eng/pack.ps1` calls `eng/sign.ps1` for `relight.exe`
before zipping; it does nothing unless `RELIGHT_SIGN_COMMAND` is set. In the release workflow that
value comes from a repository variable of the same name, so signing starts the day the owner sets
that variable to a signing command (for example a SignPath or Azure Trusted Signing client) and
pushes the next tag. The value is a JSON array of strings: the program (an executable on `PATH` or
a path to one; not a PowerShell cmdlet, function, alias or script), then its arguments, for example
`["signtool", "sign", "/fd", "SHA256", "/tr", "http://time.certum.pl", "/td", "SHA256", "/a"]`; the
file's path is added as the last argument. It is never evaluated as PowerShell. Whoever can set the
variable can name any program, so it stays a setting only repository administrators can change. No signing command has ever been run through it. What signing would cost, who
may get a certificate, what happens to the loader, and the plan after the first release are in
[ADR 0015](adr/0015-signing.md).

## A local release candidate

A candidate such as `1.0.0-rc.11` is made on the development Mac for a test on a real PC. It is
not a public release: it is not attested, and it is built on macOS, not by the release workflow.
Its `SOURCE.txt` names a commit of the local history, which the cleaning for publishing replaces.

- [ ] `CHANGELOG.md` has a section for the version, with its date.
- [ ] `THIRD_PARTY_NOTICES.md` matches what ships.
- [ ] `pwsh eng/verify-full.ps1` passes, by exit code (verify, then pack, then screenshots).
- [ ] The commit is tagged locally: `git tag -a v1.0.0-rc.11 -m "Relight 1.0.0-rc.11"`. The tag is not pushed.
- [ ] `pwsh eng/pack.ps1 -SelfTest` once more, so the file names and the exe carry the tagged version.
- [ ] `artifacts/release/` holds the tool zip and `SHA256SUMS.txt`; the loader's fingerprint
      printed by `eng/native.ps1` is the one in `native/LOADER.lock`; the tool zip holds
      `first-test.ps1` and the folder `guides`. `artifacts/selftest/` holds the self-test zip, with
      `run-all.cmd` and six `run-selftest*.cmd` (five up to 1.0.0): it is the developer's own tool for this test and is not
      published.
- [ ] The owner copies the files to the PC and follows
      [testing.md](testing.md#first-run-on-a-real-pc), self-test first (stage 0).
