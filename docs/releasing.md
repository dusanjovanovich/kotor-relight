# Releasing

What a Relight release is, how one is made and checked, and how anyone can check a download. The repository is
`https://github.com/dusanjovanovich/kotor-relight`, public since 2026-12-17. The releases so far are in
[CHANGELOG.md](../CHANGELOG.md).

GitHub is the source of truth. `main` moves only through pull requests. A release is made only by the release
workflow on GitHub, never from a developer's machine: `eng/pack.ps1` builds the same files locally to check
them, not to publish them.

| What | Who |
|---|---|
| Push a work branch, open or update its pull request, mark it ready | Anyone working on the change |
| Merge a pull request (squash), once `ci passed` is green | The maintainer, on GitHub |
| Push a version tag (`vX.Y.Z`) from a merged commit of `main` | The maintainer, from their own terminal |
| Approve a release run, publish the draft release | The maintainer |
| Start a workflow by hand (a release dry run, CI on `main`) | The maintainer |
| Change a repository setting (`pwsh eng/setup-repo.ps1 -Apply`) or a remote | The maintainer, from their own terminal |
| Push `main`, force-push someone else's branch | Nobody. The pre-push guard refuses `main`; the rulesets refuse force pushes |

## What a release consists of

Three files: `relight-<version>-win-x64.zip` (the tool), `SHA256SUMS.txt` (the SHA-256 of each file), and
`relight-<version>.spdx.json`, a software bill of materials: the tool's NuGet packages (the few used only for the
build included) and the parts of the .NET runtime. `pwsh eng/pack.ps1` writes the first two to `artifacts/release/`;
the release workflow adds the bill of materials and its line in `SHA256SUMS.txt`.

The workflow also stores two signed statements with GitHub (attestations): **build provenance** for each of the
three files (which repository, workflow and commit built it, on GitHub's machine), and the **bill of
materials**, attested to the zip.

Not part of a release:

- **The self-test kit** (the loader in a stand-in game). Antivirus scanners flag its stand-in game more than any
  other file, and a player does not need it ([security.md](security.md#what-antivirus-scanners-say-about-relight)).
  The gates build and check it on every run; `pwsh eng/pack.ps1 -SelfTest` writes it to `artifacts/selftest`
  (`relight-selftest-<version>-win-x86.zip`) for a developer's test on a PC
  ([testing.md](testing.md#the-stand-in-game)). Nothing in `artifacts/selftest` is published.
- **The diagnostic build of the loader** (`native/diag`). The save fix's observe mode answers what it was made
  for. `eng/native.ps1` still compiles and checks it, so it does not rot.

Inside `relight-<version>-win-x64.zip`:

| File | What it is |
|---|---|
| `relight.exe` | One self-contained exe. It carries the loader and Synchro's graphics fix inside itself |
| `LICENSE`, `NOTICE.md`, `THIRD_PARTY_NOTICES.md`, `CREDITS.md`, `README.md` | As in the repository |
| `SOURCE.txt` | Which commit this build was made from, and where the source is |
| `first-test.ps1` | The script for a first trial on a copy of the game ([testing.md](testing.md#first-run-on-a-real-pc)) |
| `guides/intel.html`, `guides/amd.html`, `guides/nvidia.html` | The guide for each graphics card, as self-contained pages for offline use ([docs/guides](guides/README.md); `eng/guides.ps1` builds each from `docs/guides/src/<card>.md`) |
| `licenses/K1-Modern-Driver-Compatibility-MPL-2.0.txt`, `licenses/K1-Modern-Driver-Compatibility-THIRD-PARTY-NOTICES.txt` | The graphics fix's licence and its own notices |
| `licenses/KotOR-Patch-Manager-MIT.txt` | The licence of the crash guards' source |
| `licenses/dotnet-runtime-LICENSE.txt`, `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` | From the .NET runtime pack inside the exe |
| `licenses/NuGet-packages-MIT.txt` | The packages compiled into the exe, each with version, authors and copyright, and the MIT text |

### How the exe is built

The exe is deliberately plain: not trimmed, compressed, self-extracting, packed or obfuscated
([ADR 0005](adr/0005-plain-self-contained-exe.md)). It has an icon and the same manifest on every build machine
(run as the invoking user, long paths, UTF-8), carries no paths of the machine it was built on, and is not
code-signed ([Signing](#signing)). On Windows, `eng/pack.ps1` starts the packed exe once (`--version`, `about`);
every other gate runs the Debug build.

- **Locked packages.** Every NuGet package in the exe is held to the content hash in its lock file.
  `eng/pack.ps1` restores in locked mode, then publishes with `--no-restore`; if a lock file would change,
  packing fails:

  ```
  dotnet restore src/Relight.Cli --locked-mode -p:RuntimeIdentifier=win-x64 -p:SelfContained=true -p:RelightSingleFile=true
  ```

- **One place for the exe's shape.** The `RelightSingleFile` group of `Relight.Cli.csproj` sets
  `PublishSingleFile`, `SelfContained`, and no trimming, compression or self-extraction. These are set only
  through `RelightSingleFile`: as command-line properties they would reach the libraries and change their
  package graph. The runtime (`-r win-x64`) stays on the command line, because named in the project it gives an
  exe of other bytes. The switches `eng/pack.ps1` still repeats change nothing.
- **Single-file analyzers.** All four shipped projects set `EnableSingleFileAnalyzer=true`
  (`Directory.Build.props`), so code that would misbehave inside a one-file exe is a build error, and the SDK's
  ILLink tasks are in each lock file.
- **Not locked:** the .NET runtime pack and the apphost pack. NuGet downloads them without recording them. They
  come from nuget.org at the SDK's version (`global.json` pins the SDK exactly), and NuGet checks their
  repository signature.

## Versions and tags

Versions come from git tags (MinVer): `v1.2.3` gives `1.2.3`, `v1.2.3-rc.1` gives `1.2.3-rc.1`, and commits
after a tag get a `-dev.N` version. Only tags from `v1.0.0` upwards start the release workflow.

Only `vX.Y.Z` release tags go to GitHub, plus a `vX.Y.Z-rc.N` tag for a [release rehearsal](#rehearsing-a-release).
The local tags from development (`v0.x`, and the candidates up to the first release and for PC tests) are never
pushed.

The pre-push guard (`eng/hooks/pre-push`, installed in each clone with `pwsh eng/install-hooks.ps1`; see
[CONTRIBUTING.md](../CONTRIBUTING.md#after-cloning)) lets a tag through only when it is `vX.Y.Z` or
`vX.Y.Z-rc.N` (X and N from 1, no other suffix). It also refuses a push to `main`, every tag pushed from an
automated coding tool's shell (`CLAUDECODE` set: tags are pushed by hand from a normal terminal), and commits in
which gitleaks finds a secret; without gitleaks it refuses the push. The guard is local and `--no-verify` skips
it, which is never done.

On the server, GitHub's rulesets guard `main` and the version tags, deletions included (a deletion sends nothing
for the guard to check). Immutable releases are on, so a published release and its files cannot be changed, and
the "version tags" ruleset keeps a pushed `v*` tag from being moved or deleted. A mistake in a release is fixed
by the next patch version, never by editing the old one.

## The loader lock

A release carries exactly the loader that was reviewed. `native/LOADER.lock` holds its SHA-256 and the LLVM
version that produces it (23.1.7). The lock on `main` is the loader of `main`; a release's loader is the lock at
that release's tag.

| Rule | Where it is enforced |
|---|---|
| `eng/pack.ps1` builds the loader itself, from the sources as they are, and stops at the first failure | `eng/pack.ps1`, step "loader" |
| An older loader is never shipped: `eng/native.ps1` removes `artifacts/payload` before it builds | `eng/native.ps1` |
| The loader that was built must be the one in the lock, or nothing is packed | `eng/pack.ps1` |
| The exe must contain exactly that loader | `eng/pack.ps1`, step "the exe carries the locked loader" |
| A loader change is a decision: `pwsh eng/native.ps1 -UpdateLock` records the new fingerprint, and the commit message says why | `eng/native.ps1`; review |
| On Windows in CI and in the release workflow, LLVM comes from LLVM's own release, checked by SHA-256 (`eng/tools.ps1`, pins in `eng/pinned-tools.ps1`). A step of its own compares the version with the lock's. `RELIGHT_REQUIRE_NATIVE=1` turns a skipped native build, a loader that is not the lock's or a skipped loader run into a failure | `.github/workflows/ci.yml`, `release.yml` |

## How the release workflow works

`.github/workflows/release.yml` starts when a version tag is pushed. It has two jobs: the one that runs the
repository's code can write nothing, and the one that can write runs none of it.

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

- **A dry run:** Actions > release > Run workflow, from any branch or tag. Only `build` runs; its artifact holds
  the files for seven days. Nothing is attested, and no release, draft or tag is made. A run started by hand
  cannot publish: unticking "dry-run" makes it fail.
- Every action is pinned to a commit SHA.
- **Harden-Runner** starts every job. On the Linux jobs it blocks (`egress-policy: block`): a connection to a
  host not in the job's `allowed-endpoints:` list fails the job. That covers the release's `publish` job,
  `ci.yml`'s `changes`, `native-host`, `workflows`, `docs` and `ci passed`, and `security.yml`'s jobs. On the
  Windows jobs, the release's `build` among them, it only records (audit), because block mode is offered on
  GitHub's Linux runners only. A job that fails on a blocked connection needs that host added to its list in a
  pull request, after checking why it is needed. Every host on a list must resolve: when one does not,
  Harden-Runner undoes its rules and the job runs unblocked (seen 2026-12-18 with a made-up host). GitHub's own
  domains (`github.com`, `*.github.com`, `*.githubapp.com`) are always allowed.
- `actionlint` and `zizmor` check the workflows on every pull request (the `workflows` job of `ci.yml`), and in
  the `workflows` step of `eng/verify.ps1` when installed (`pwsh eng/tools.ps1 -Name actionlint,zizmor`).
- `ci.yml` packs on every ready pull request that changes code, so packing is proven before a tag is pushed. It
  keeps the files (the `zips-not-a-release` artifact) only from a run started by hand on `main`.
- GitHub's Windows machine builds the published exe, so it is not byte for byte the exe of a local build. The
  loader inside must be: same source, same LLVM version, same lock.

## CI minutes

Standard GitHub runners cost nothing for a public repository, so CI and `security.yml` use no paid Actions
minutes. CI still runs once per change, sized to it:

| Run | When | Run time |
|---|---|---|
| A draft pull request | Never for `ci.yml`: every job is skipped (`security.yml` runs) | None for `ci.yml` |
| A ready pull request that changes code | Opened ready, marked ready, or pushed to while ready | Windows verify about 12 to 13 minutes with the 64 stand-in scenarios; `native-host` (the loader's host tests and the fuzzers on Linux) about 3.5; MSVC 1 to 2; four Linux jobs about 1 each |
| A ready pull request that changes only docs | The same | The four Linux jobs, about 1 minute each |
| A squash merge into `main` | Never for `ci.yml`: the pull request's run checked that code (`security.yml` runs on the push) | None for `ci.yml` |
| A release (a pushed tag) | When a version tag is pushed | About 15 minutes (build 14, publish 1) |

CI has no macOS job: the gates run on the development Mac (`pwsh eng/verify.ps1`) before every pull request is
marked ready, so a run seldom has to be repeated. Each push to a ready pull request runs CI again: push the
fixes for a review in one go, or turn the pull request back into a draft (`gh pr ready --undo`) while working
on it.

When the Actions minutes of December 2026 ran out (2026-12-16, while the repository was still private), pull
requests #8, #9, #13 and #14 were merged on a passing local `pwsh eng/verify.ps1` on their exact head commit,
without CI; each description says so.

## Rehearsing a release

Two ways to try the release workflow before the real tag, both from `main`:

- **A dry run** (Actions > release > Run workflow): only `build` runs. Check its artifact as in
  [Checking a draft](#checking-a-draft-before-publishing), as far as it applies. It finds a broken build before
  any tag exists.
- **A rehearsal with a release-candidate tag** (`vX.Y.Z-rc.N`), as 1.2.0-rc.1 was. Pick a number no local tag has
  used, and give it its own CHANGELOG section: the workflow refuses a tag without one. Push only that tag
  (`git push origin vX.Y.Z-rc.N`). Unlike the dry run it also runs `publish`: the approval, the attestations and
  the draft. Check the draft pre-release as below, then delete it or publish it as a pre-release. The tag stays
  on GitHub for good (the version tags ruleset). This is also how a candidate for the test on a real PC is made.

## A patch release (and every release after the first)

- [ ] **Branch** from an up-to-date `main`: `git switch main && git pull --ff-only && git switch -c fix/<what>`.
- [ ] **Fix**, with a test that fails before the fix and passes after it. Run `pwsh eng/check.ps1` before each
      commit.
- [ ] **CHANGELOG.md:** move the entries under `## [Unreleased]` into a section `## [X.Y.Z] - <date>`, in the
      words a player would use. Point the `[Unreleased]` link line at `vX.Y.Z...HEAD`, and add the link line
      `[X.Y.Z]: https://github.com/dusanjovanovich/kotor-relight/releases/tag/vX.Y.Z`. The workflow refuses a
      tag without its section. Bump the patch number for fixes, the minor number for new features or a new
      loader version.
- [ ] **The version in the user-facing pages:** `README.md` (the latest release), `SUPPORT.md`, `ARCHITECTURE.md`
      (State), the known-limits heading in `docs/known-issues.md` and every link to its anchor, the status lines
      of the other docs, `docs/guides/README.md` (its opening line and the zip's name), and the three guides
      (the titles and the tick-box key in `eng/guides.ps1`, the text in `docs/guides/src/*.md`, then
      `pwsh eng/guides.ps1`). `eng/docs-check.ps1` (the docs job and `verify`) fails while any of these names
      another version than CHANGELOG's newest numbered section.
- [ ] **Placeholders for the release day.** A release pull request may be prepared ahead. What only the day can
      fill in (a scan result, say) is marked with an HTML comment that starts with `RELEASE-DAY:`, and the
      CHANGELOG date ends in `-XX` until then. The workflow lists every one left and refuses the tag (step "No
      placeholder left for the release day").
- [ ] **Pull request** into `main`: push the branch (`git push -u origin fix/<what>`), open it as a **draft**
      (`gh pr create --draft`), run `pwsh eng/verify.ps1` locally, then mark it ready (`gh pr ready`). CI runs on
      the ready pull request, and it is squash-merged once `ci passed` is green.
- [ ] **Tag** the merged commit on `main` from your own terminal, and push **only that tag**:

```
git switch main && git pull --ff-only
git tag -a vX.Y.Z -m "Relight X.Y.Z"
git push origin vX.Y.Z
```

  Never `git push --tags`, `--all` or `--mirror`: they would send the old local tags. The pre-push guard refuses
  the `v0.x` ones, so such a push fails as a whole, but it lets local candidates `vX.Y.Z-rc.N` through.
- [ ] **Approve:** Actions > the `release` run > "Review deployments" > approve, once `build` is green.
- [ ] **Review the draft** (next section). If anything is wrong, delete the draft
      (`gh release delete vX.Y.Z -R dusanjovanovich/kotor-relight`), fix it through a pull request, and release
      `vX.Y.(Z+1)`. The tag stays.
- [ ] **Publish** the draft. Download the zip once more from the public page, as a stranger would, and check its
      hash. If GitHub answers an edit or the publishing with a server error ("HTTP 500"), read the release's
      state (`gh api repos/dusanjovanovich/kotor-relight/releases`) before trying again: at 1.1.0 both had been
      applied.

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
- [ ] `relight.exe --version` and `relight about` on a Windows PC name the tagged version and the tagged commit.
- [ ] **VirusTotal:** upload the zip, `relight.exe` from inside it, and the loader (`binkw32.dll`, as
      `relight install` writes it) to https://www.virustotal.com. The files are about to be public anyway, and an
      upload is shared with the antivirus vendors.
      - A few detections by unknown engines are common for an unsigned exe that writes into a game folder.
      - A label from Microsoft's scanner, or a named malware family from several major engines: do not publish.
        Keep the release a draft and report the false positive to each vendor (Microsoft:
        https://www.microsoft.com/wdsi/filesubmission , "Software developer"). It stays a draft until the label
        is understood and answered.
      - Either way, write the result into [security.md](security.md#what-antivirus-scanners-say-about-relight)
        and the release notes. The loader in the files the workflow built
        must be the locked one.
- [ ] **On a Windows PC:** scan the unzipped folder with Microsoft Defender, and run the first-run walk
      ([testing.md](testing.md#first-run-on-a-real-pc)) with these files. A developer builds the self-test kit
      separately with `pwsh eng/pack.ps1 -SelfTest`.
- [ ] The notes read well and promise nothing that was not tried.

## How anyone can check a download

Every published file is listed in `SHA256SUMS.txt`. For every release since the repository became public (1.1.0
onwards), GitHub also confirms where each file was built and what is in it; 1.0.0 was made while the repository
was private and has checksums only. The check needs the GitHub command-line tool, `gh`:

```
gh attestation verify relight-<version>-win-x64.zip -R dusanjovanovich/kotor-relight
gh attestation verify relight-<version>-win-x64.zip -R dusanjovanovich/kotor-relight --predicate-type https://spdx.dev/Document/v2.3
```

The first proves that this repository's release workflow built the zip from the tagged commit; the second shows
the bill of materials attested to it. The steps for players are in the
[README](../README.md#verify-a-download).

## Signing

**Now:** version 1 is unsigned. Windows may show "Windows protected your PC" (SmartScreen) the first time, and
Smart App Control may block an unsigned exe; the README says what to do. The provenance attestation and the
checksums prove a file is genuine.

**Ready for it:** signing is one switch. `eng/pack.ps1` calls `eng/sign.ps1` for `relight.exe` before zipping,
and `eng/sign.ps1` does nothing unless `RELIGHT_SIGN_COMMAND` is set. In the release workflow that value comes
from a repository variable of the same name, so signing starts the day that variable holds a signing command
(for example a SignPath or Azure Trusted Signing client) and the next tag is pushed.

The value is a JSON array of strings: the program, then its arguments. The program is an executable on `PATH` or
a path to one, not a PowerShell cmdlet, function, alias or script. For example:

```
["signtool", "sign", "/fd", "SHA256", "/tr", "http://time.certum.pl", "/td", "SHA256", "/a"]
```

The file's path is added as the last argument, and the value is never evaluated as PowerShell. Whoever can set
the variable can name any program, so only repository administrators can change it. No signing command has
ever been run through it. Cost, who may get a certificate, what happens to the loader, and the plan are in
[ADR 0015](adr/0015-signing.md). SignPath has not been applied for yet (the maintainer's decision, as of
2026-12-19).

## A local release candidate

A candidate for the test on a real PC goes through the release workflow as a pre-release
([a rehearsal](#rehearsing-a-release)). A candidate built on the development Mac instead is not a release: it is
not attested and not built by the workflow. If one is needed:

- [ ] `CHANGELOG.md` has a section for the version, with its date.
- [ ] `THIRD_PARTY_NOTICES.md` matches what ships.
- [ ] `pwsh eng/verify-full.ps1` passes, by exit code (verify, the native fuzzing, then pack, then screenshots).
- [ ] The commit is tagged locally (`git tag -a vX.Y.Z-rc.N -m "Relight X.Y.Z-rc.N"`). The tag is not pushed.
- [ ] `pwsh eng/pack.ps1 -SelfTest` once more, so the file names and the exe carry the tagged version.
- [ ] `artifacts/release/` holds the tool zip and `SHA256SUMS.txt`; the loader's fingerprint printed by
      `eng/native.ps1` is the one in `native/LOADER.lock`; the tool zip holds `first-test.ps1` and the folder
      `guides`; `artifacts/selftest/` holds the self-test zip with `run-all.cmd` and five `run-selftest*.cmd`.
      The kit is the developer's own tool and is not published.
- [ ] Copy the files to the PC and follow [testing.md](testing.md#first-run-on-a-real-pc), self-test first
      (stage 0).

## Still open

- [ ] The notes to the credited authors, with the public link
      ([credits](credits-and-licences.md#telling-the-credited-authors)). Then a player's test on AMD graphics,
      from the public release and the [AMD guide](guides/amd.md).
