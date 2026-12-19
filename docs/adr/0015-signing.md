# 0015: Version 1 is unsigned; signing is one switch

Status: accepted (2026-12-13). Replaces the signing table in docs/releasing.md.

## Context

Windows trusts a program more when it carries a code signature. Relight ships an exe and
installs a DLL into a game folder, so it is exactly the kind of program Windows looks at twice.
What a signature costs and who may have one, checked on 2026-12-13:

| Option | Cost | Who can get it | Publisher shown | Notes |
|---|---|---|---|---|
| Microsoft Azure Artifact Signing | not looked into | Individual developers only in the USA and Canada | the person | Closed to this project's maintainer. https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart |
| SignPath Foundation | free for open source | A project that is already released, is built verifiably from its public repository, uses multi-factor sign-in, has an uninstall path, and has "a certain verifiable reputation" | "SignPath Foundation" | Signs in CI. Cannot be applied for before the first release. https://signpath.org/terms |
| Certum Open Source Code Signing in the cloud | about EUR 49 a year | A natural person, after sending identity documents | "Open Source Developer, <name>" | No official CI integration, so signing would be done by hand on the maintainer's PC. https://shop.certum.eu/open-source-code-signing-on-simplysign.html |
| An ordinary OV certificate | roughly USD 150-300 a year | A person or a company | the person or company | Needs a hardware key |

What a signature does and does not do:

- A newly signed file still shows the SmartScreen prompt ("Windows protected your PC") until
  the certificate has built a reputation. The difference is that the prompt names the publisher,
  and the reputation carries over to the next version. An unsigned file starts from nothing
  with every release.
  https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation
- Smart App Control, where it is switched on, can block unsigned executables and DLLs that have
  no reputation. There is no "run anyway" button for that.
- A signature says who published a file. It does not say the file is harmless.

No certificate is available to this project today for free, and the free one cannot be asked
for until a release exists.

## Decision

Version 1 is not code-signed. A user can still check that a download is the real one, in four
ways that do not depend on a certificate:

| Check | What it proves | How |
|---|---|---|
| `SHA256SUMS.txt` | The file arrived whole | Compare the SHA-256 of the zip with the line in the file |
| Build provenance attestation | The file was built by this repository's release workflow, on GitHub's machine, from the tagged commit | `gh attestation verify <zip> -R dusanjovanovich/kotor-relight` |
| Software bill of materials | Which packages are inside | `relight-<version>.spdx.json` next to the zip; it is in `SHA256SUMS.txt` and attested too |
| Immutable releases | Nobody, the maintainer included, can swap a file or move the tag after publishing | A repository setting (docs/releasing.md) |

Signing is prepared as one switch so that turning it on later changes no code:

- `eng/sign.ps1 -Path <files>` does nothing and prints "signing: not configured (unsigned
  build)" unless the environment variable `RELIGHT_SIGN_COMMAND` is set. When it is set (a JSON
  array of strings: the program, then its arguments; the file's path is added last; never
  evaluated as PowerShell; see [releasing.md](../releasing.md#signing)), the command is run once per file, and on Windows the result must be a signature Windows accepts.
- `eng/pack.ps1` calls it for `relight.exe` before zipping. Today that is the only file it signs.
  The loader is not signed: it would have to be signed before it is embedded in `relight.exe`,
  and signing would change its fingerprint against `native/LOADER.lock`. Signing the loader is
  therefore a follow-up decision (see Consequences), not something the switch does.
- `.github/workflows/release.yml` passes the repository variable `RELIGHT_SIGN_COMMAND` through.
  It is not defined, so releases are unsigned.

The plan after the first public release (as of 2026-12-19 not applied for yet: the maintainer's decision):

1. Apply to SignPath Foundation with the text in the appendix. It may decline: Relight puts a
   DLL into a game, and "verifiable reputation" is theirs to judge.
2. If it declines, or if users report that Windows blocks the tool, buy the Certum certificate
   and sign on the maintainer's PC: `relight.exe`, the loader (`binkw32.dll`) and the diagnostic
   build of the loader.
3. Synchro's `k1-modern-driver-compatibility.asi` is never signed by us. It is not ours, and
   signing would change a file we promise to ship unmodified. It stays verified by its SHA-256
   pin (ADR 0011).

Never done, signed or not: asking a user to switch off an antivirus program, add an exclusion,
or switch off Smart App Control.

## Consequences

- On first run most users see "Windows protected your PC" with "Unknown publisher". They have
  to choose "More info", then "Run anyway". The README has to say so before the download link,
  show how to check the file first, and say that Relight never asks for an exclusion.
- On a PC with Smart App Control switched on, version 1 may not run at all, and the game may
  refuse to load the loader. The README has to say this plainly and offer no workaround.
  Reports of it are a reason to move to step 2.
- An antivirus program may question the loader for its shape: on VirusTotal (2026-12-15) 3 of 69 engines
  flagged loader version 9 with machine-learning labels; none of 69 flagged version 10, the loader of 1.0.0
  ([security.md](../security.md#what-antivirus-scanners-say-about-relight)). No false-positive report was
  sent. If a scan of release files is flagged, the maintainer reports the false positive to the vendor
  (docs/releasing.md); with a signature this would be rarer, not gone.
- With SignPath the publisher shown would be "SignPath Foundation", not the project; with
  Certum it would be the maintainer's legal name. The second is a privacy decision for the maintainer.
- A signature changes a file's bytes. The fingerprint in `native/LOADER.lock` describes the
  loader before signing, and a signed loader has to be signed before it is embedded in
  `relight.exe`. Signed releases also stop being reproducible byte for byte by other people;
  the unsigned loader inside stays reproducible. This must be worked out, with tests, in the
  change that switches signing on.
- Signing by hand (Certum) would mean the release zips are no longer exactly what the workflow
  built, so the provenance attestation would not cover them. That needs its own decision then.
- Nothing about signing has been tried: no certificate exists, `eng/sign.ps1` has only been run
  with stand-in commands on macOS, and its Windows check has never run.
  (2026-12-16: `eng/sign-test.ps1` is part of `check` and has run on GitHub's Windows machine in CI since
  2026-12-15. Still no certificate and no real signing command.)

## Appendix: draft application to SignPath Foundation

Not sent. The maintainer sends it, after the first public release, through SignPath's own form.

> **Project:** Relight - https://github.com/dusanjovanovich/kotor-relight
>
> **Licence:** GPL-3.0-only. All source is in the repository; there are no closed parts.
>
> **What it does.** Relight is a small command-line tool for Windows that prepares one game,
> the Steam version of Star Wars: Knights of the Old Republic (2003), for modern graphics
> drivers and screens. It installs a small loader DLL into that game's folder. When the game
> starts, the loader applies a fixed list of in-memory patches to the game's own process.
>
> **What it touches.** Only that one game's folder, two of the user's own settings for that
> game, and its own data folder. It needs no administrator rights and never
> writes the game's exe on disk. It identifies the game by SHA-256 and refuses anything else.
>
> **Uninstall.** Every change is written to a journal before it is made. `relight uninstall`
> restores everything from that journal; tests compare the whole folder before and after.
>
> **The loader.** Plain C, about 32 KB, no C runtime, not packed. It imports nineteen functions
> from kernel32.dll and nothing else; the build fails on any other import. It loads exactly one
> other file, and only if its SHA-256 equals a value compiled in. It never touches another process.
>
> **No network.** There is no network code anywhere in the project: no downloads, no update
> checks, no telemetry. A build-time analyzer rejects network APIs.
>
> **Verifiable builds.** Releases are built by a public GitHub Actions workflow from a tagged
> commit on the main branch, with a build provenance attestation, a software bill of materials
> and SHA-256 checksums. The loader is reproducible: built with a pinned LLVM version, its
> fingerprint is committed (`native/LOADER.lock`) and the build fails if it differs.
>
> **Account security.** The maintainer signs in with multi-factor authentication. The
> main branch and version tags are protected by rulesets; releases are immutable.
>
> **What would be signed.** `relight.exe` and our own loader `binkw32.dll`. One bundled
> third-party file (K1 Modern Driver Compatibility by Synchro, MPL-2.0) is shipped unmodified
> and would not be signed by us.
