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

## Planned, from milestone M2 on (not in the repository yet)

| Component | Licence | How it will ship |
|---|---|---|
| KMRP source files (RaymanGT) | GPL-3.0 | Reused source, each file marked with its origin and our changes |
| KotOR Patch Manager runtime (Lane Dibello and contributors) | MIT | Built from its source |
| K1 Modern Driver Compatibility (Synchro) | MPL-2.0 | Unmodified binary, fingerprint pinned, with its licence and a link to its source |
| High FPS Fixes (D3M0) | MIT | Unmodified, optional |
| LZMA SDK (Igor Pavlov) | public domain | Only if the font files need it |
| KMRP "HD Original" fonts (RaymanGT) | SIL OFL 1.1 | Font images, the one exception to "no custom images" |

Not reused, because their authors gave permission to KMRP only: the HD menu art, the HD icon pack and
the party portraits. See docs/credits-and-licences.md.

The full licence texts of shipped components are added to this file when the components are.
