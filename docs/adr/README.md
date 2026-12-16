# Decisions

One page each, for decisions that are expensive to reverse. To change one, write a new ADR and set
the old one's status to `superseded by NNNN` (or `amended by NNNN` when only part of it changes); do not rewrite it. Small calls are recorded in the
commit that makes them. Template: [template.md](template.md).

| ADR | Decision |
|---|---|
| [0001](0001-gpl3-derivative-of-kmrp.md) | Relight is a GPL-3.0 derivative of KMRP with its own name; everyone is credited |
| [0002](0002-dotnet-10-system-commandline-spectre.md) | C# on .NET 10, System.CommandLine, Spectre.Console |
| [0003](0003-layers-and-ports.md) | Layers with ports; Core has no OS or console code |
| [0004](0004-game-profile-as-fixed-data.md) | The game is described by data that cannot be changed at run time |
| [0005](0005-plain-self-contained-exe.md) | One plain self-contained exe in a zip; no installer |
| [0006](0006-no-network.md) | No network code, enforced at build time |
| [0007](0007-native-toolchain.md) | Native code: clang on macOS, MSVC in CI |
| [0008](0008-three-gates.md) | Three local gates; CI runs the same scripts |
| [0009](0009-own-loader.md) | Our own small loader; KotOR Patch Manager's runtime is not used |
| [0010](0010-journal.md) | Changes are journalled; state is read from the disk, never remembered |
| [0011](0011-bundled-binary.md) | The one third-party binary is committed, pinned and embedded |
| [0012](0012-payload-and-release-toolchain.md) | The loader is built with clang everywhere and embedded in the tool |
| [0013](0013-start-gate.md) | A start gate instead of pausing threads; widescreen is one small patch |
| [0014](0014-interface-first-wave.md) | The interface is enlarged per control, by a whole number, in a first wave built unseen (amended by 0018: retired for 1.0; superseded by 0020) |
| [0015](0015-signing.md) | Version 1 is unsigned; integrity comes from checksums, provenance and immutable releases; signing is one switch |
| [0016](0016-fixes-from-kmrp-research.md) | Which of KMRP's small fixes are recreated; the save fix is off by default and observes before it frees |
| [0017](0017-wrapping-one-call-of-the-graphics-fix.md) | The loader wraps one call of the unmodified graphics fix, so Intel's OpenGL driver gets its programs with a zero byte at the end |
| [0018](0018-pin-the-hud-retire-interface-scaling.md) | The HUD is pinned to the screen's edges at its original size; interface scaling is retired for 1.0 and its code kept dormant (amends 0014; amended for 1.0.0: three columns, and what reaches across is stretched; amended by 0019 and 0020) |
| [0019](0019-interface-scaling-from-a-census.md) | Interface scaling comes back as an experiment: every panel with text at one scale, chosen from a census of the game's interface files (M10; superseded by 0020) |
| [0020](0020-interface-scaling-removed.md) | Interface scaling is removed (loader 12): the HUD pinning stays; old `relight.cfg` keys and old logs are still read; `--json` schema 2 |

## Decided without an ADR

| Decision | When | Why it needs no ADR |
|---|---|---|
| The C# types stay `public`; analyzer rule CA1515 ("make types internal") stays switched off, with its reason in `.editorconfig` | 2026-12-13 | The tool is an exe; no one builds against its types, so making them internal changes no behaviour and costs churn across four assemblies. Cheap to reverse at any time. |
| A release has two zips (the tool, the self-test kit; changed on 2026-12-15, see the next row). The diagnostic build of the loader is no longer shipped; its source stays in `native/diag`, compiled by the gates | 2026-12-14 | Observe mode of the normal loader logs the core of the same evidence. Shipping it again is one step of `eng/pack.ps1`. |
| A release has three files: the tool zip, `SHA256SUMS.txt` and the bill of materials. The self-test kit is no longer shipped (this replaces the row above); it is a developer tool, built and checked by the gates, and written to `artifacts/selftest` by `pwsh eng/pack.ps1 -SelfTest` | 2026-12-15 | Antivirus scanners flag the kit's stand-in game more than any other file ([security.md](../security.md#what-antivirus-scanners-say-about-relight)), and a player does not need it. Shipping it again is one step of `eng/pack.ps1`. |
| The .NET runtime pack and the apphost pack inside the exe are not held by a hash committed here. NuGet does not record a `PackageDownload` in a lock file; they are held by the exact SDK pin (`global.json`, `rollForward: disable`) and NuGet's repository-signature check | 2026-12-15 | Stated as a limit in [security.md](../security.md#supply-chain-and-releases) and [releasing.md](../releasing.md). To close it: a step of `eng/pack.ps1` that compares each pack's `.nupkg.sha512` with a committed value (and a line to update per SDK update). Not worth a moving part before something calls Microsoft's signature into doubt. |
| The exe is not trimmed. A trimmed exe was measured once (77.6 MB untrimmed, 16.8 MB trimmed, no trim warnings; a trimmed macOS build ran the read-only commands) and not adopted | 2026-12-15 | [ADR 0005](0005-plain-self-contained-exe.md) stands: the plainest exe, for the fewest antivirus detections, and the trimmed Windows exe has never been run. Adopting it means a new ADR, after the lifecycle tests have run against the trimmed exe on Windows and its scan results are no worse. |
| The repository is published private first and made public later. 1.0.0 has checksums and no build attestation | 2026-12-14 | An order of steps, not a design. Attestations come with the first release after it is public ([ADR 0015](0015-signing.md) lists the checks). |
