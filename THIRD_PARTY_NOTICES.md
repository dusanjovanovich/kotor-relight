# Third-party notices

Relight's own code is GPL-3.0-only. This file lists everything else that ships in a release, or will.

## In the command-line tool today

| Component | Licence | Source |
|---|---|---|
| .NET runtime (bundled in the self-contained exe) | MIT | https://github.com/dotnet/runtime |
| System.CommandLine | MIT | https://github.com/dotnet/command-line-api |
| Spectre.Console | MIT | https://github.com/spectreconsole/spectre.console |
| System.IO.Abstractions | MIT | https://github.com/TestableIO/System.IO.Abstractions |
| Microsoft.Extensions.DependencyInjection, Logging.Abstractions | MIT | https://github.com/dotnet/runtime |

Build and test only (not shipped): MinVer (Apache-2.0), xunit.v3 (Apache-2.0),
Microsoft.CodeAnalysis.BannedApiAnalyzers (MIT), Microsoft.Testing.Extensions.CodeCoverage
(Microsoft licence), TestableIO.System.IO.Abstractions.TestingHelpers (MIT).

## Installed into the game folder (since 0.1.0)

| Component | Licence | How it ships |
|---|---|---|
| K1 Modern Driver Compatibility 2.0.1 (Synchro), standalone build | MPL-2.0 | The unmodified binary from the author's release, inside `relight.exe`, checked against the SHA-256 in `third_party/k1dc/MANIFEST.json`. Source: https://codeberg.org/Synchro/kotor-modern-driver-compatibility . Its licence and its own third-party notices are in `third_party/k1dc/`, in the release zip under `licenses/`, and written to `relight\LICENSES.txt` in the game folder. |
| Texture Bucket Memory Safety 1.0.0 and Grass Buffer Double Free 1.0.0 (VexFlint), from KotOR Patch Manager | MIT, Copyright (c) 2025 Lane Dibello and KotOR Patch Manager contributors | The patch bytes are copied into Relight's loader (`native/loader/memfix.c`). The unchanged definitions and the licence are in `third_party/kpm-patches/`. |
| The list of Bink function names (KotOR Patch Manager's proxy) | MIT, as above | Used in `native/loader/proxy.def`. |

Relight's own loader (`binkw32.dll`) is GPL-3.0-only, like the rest of Relight.

## Planned (not in the repository yet)

| Component | Licence | How it will ship |
|---|---|---|
| KMRP source files (RaymanGT) | GPL-3.0 | Reused source, each file marked with its origin and our changes |
| High FPS Fixes (D3M0) | MIT | Unmodified, optional |
| LZMA SDK (Igor Pavlov) | public domain | Only if the font files need it |
| KMRP "HD Original" fonts (RaymanGT) | SIL OFL 1.1 | Font images, the one exception to "no custom images" |

Not reused, because their authors gave permission to KMRP only: the HD menu art, the HD icon pack and
the party portraits. See docs/credits-and-licences.md.

The full licence texts of the installed components travel with them: see `third_party/` in the
source, `licenses/` in the release zip, and `relight\LICENSES.txt` after install.
