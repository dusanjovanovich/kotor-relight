# Releasing

Nothing has been released yet. This page is the procedure for when it is, and the plan for
signing. Releases are the owner's to make: an agent prepares, the owner pushes the tag.

## The path

```
 CHANGELOG.md updated ──► git tag v0.1.0 ──► push the tag
                                              │
                                              ▼  .github/workflows/release.yml (on Windows)
        restore (locked) ─► verify ─► pack ─► bill of materials ─► provenance ─► DRAFT release
                                              │
                                              ▼
        owner: download the zip, check it, scan it, then publish the draft
```

Versions come from git tags (MinVer): the tag `v0.1.0` gives version `0.1.0`; commits after it
are `0.1.1-dev.N`. The first release is `v0.1.0`.

## What is in a release

- `relight-<version>-win-x64.zip`: `relight.exe` (self-contained, single file) plus `LICENSE`,
  `NOTICE.md`, `THIRD_PARTY_NOTICES.md`, `CREDITS.md`, `README.md`.
- `SHA256SUMS`.
- `relight.spdx.json`: the software bill of materials.
- A build-provenance attestation: `gh attestation verify <zip> -R <owner>/relight` proves the zip
  was built by this repository's workflow from the tagged commit.

The exe is deliberately plain: not trimmed, not compressed, not self-extracting, not packed or
obfuscated. Those are the things antivirus heuristics dislike most (ADR 0005).

## Before a release

- [ ] `pwsh eng/verify-full.ps1` passes locally.
- [ ] `CHANGELOG.md`: move Unreleased under the new version and date.
- [ ] `THIRD_PARTY_NOTICES.md` matches what ships.
- [ ] Screenshots are current.
- [ ] The owner has run the self-test zip and then the first-run checklist in
      [testing.md](testing.md#first-run-on-a-real-pc) on Windows, with the zip from `eng/pack.ps1`.
- [ ] The loader's fingerprint in the zip is the one `eng/native.ps1` printed.

## After the workflow has made the draft

- [ ] Download the zip; compare with `SHA256SUMS`; run `gh attestation verify`.
- [ ] Scan with Microsoft Defender; upload the zip to VirusTotal (the owner's decision: an upload
      is public). Note any detections in the release notes.
- [ ] If Defender flags it: report a false positive at https://www.microsoft.com/wdsi/filesubmission
- [ ] Publish the draft.

## Signing, in stages

Unsigned programs trigger Windows SmartScreen ("Windows protected your PC"), and Smart App
Control on Windows 11 can block them outright. Reputation builds per file, so every unsigned
release starts from zero.

| Stage | What | Cost | Notes |
|---|---|---|---|
| 1 (now) | Unsigned; checksums, bill of materials, provenance | free | The README explains the SmartScreen prompt |
| 2 (M5) | Apply to SignPath Foundation | free for open source | Needs a public repository, automated builds, a code-signing policy page; they may decline tools that load code into games |
| 3 (fallback) | An OV code-signing certificate | about $150-300 a year | Key on a hardware token |

Azure Artifact Signing is cheaper but, for individuals, limited to the USA and Canada.

## Building the Windows zip on a Mac

`pwsh eng/pack.ps1` works on macOS and produces a real Windows exe. Two differences from a CI
build: the exe has no icon, version resource or manifest (the SDK can only embed those on
Windows), and it is not attested. Good for testing, not for publishing.

## Bringing CI up (the day the repository goes on GitHub)

1. Create the repository; push `main`.
2. Settings > Actions: allow actions, require them pinned to a commit.
3. Settings > Code security: turn on private vulnerability reporting, Dependabot alerts, code scanning.
4. Fill in `.github/CODEOWNERS`.
5. Protect `main`: require the `ci` checks.
6. Watch the first `ci` run. The Windows native job uses the generator named in
   `native/CMakePresets.json`; if the runner image has moved on, update the name there.
