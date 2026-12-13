# Third-party notices

Relight's own code is GPL-3.0-only. This file lists everything else that ships in a release.

## In the command-line tool

| Component | Licence | Source |
|---|---|---|
| .NET runtime (bundled in the self-contained exe) | MIT | https://github.com/dotnet/runtime |
| System.CommandLine | MIT | https://github.com/dotnet/command-line-api |
| Spectre.Console | MIT | https://github.com/spectreconsole/spectre.console |
| System.IO.Abstractions | MIT | https://github.com/TestableIO/System.IO.Abstractions |
| Microsoft.Extensions.DependencyInjection, Logging.Abstractions | MIT | https://github.com/dotnet/runtime |
| System.Diagnostics.EventLog (to read Windows' own crash record; reading only) | MIT | https://github.com/dotnet/runtime |

Build and test only (not shipped): MinVer (Apache-2.0), xunit.v3 (Apache-2.0),
Microsoft.CodeAnalysis.BannedApiAnalyzers (MIT), Microsoft.Testing.Extensions.CodeCoverage
(Microsoft licence), TestableIO.System.IO.Abstractions.TestingHelpers (MIT).

## Installed into the game folder (since 0.1.0)

| Component | Licence | How it ships |
|---|---|---|
| K1 Modern Driver Compatibility 2.0.1 (Synchro), standalone build | MPL-2.0 | The unmodified binary from the author's release, inside `relight.exe`, checked against the SHA-256 in `third_party/k1dc/MANIFEST.json`. Source: https://codeberg.org/Synchro/kotor-modern-driver-compatibility . Its licence and its own third-party notices are in `third_party/k1dc/`, in the release zip under `licenses/`, and written to `relight\LICENSES.txt` in the game folder. |
| Texture Bucket Memory Safety 1.0.0 and Grass Buffer Double Free 1.0.0 (VexFlint), from KotOR Patch Manager | MIT, Copyright (c) 2025 Lane Dibello and KotOR Patch Manager contributors | The patch bytes are copied into Relight's loader (`native/loader/patches.c`). The unchanged definitions and the licence are in `third_party/kpm-patches/`. |
| The list of Bink function names (KotOR Patch Manager's proxy) | MIT, as above | Used in `native/loader/proxy.def`. |
| The save-buffer leak fix's place and bytes (KotOR Patch Manager's SaveGameMemoryLeak patch) | MIT, as above | Only the address `0x005DDE32`, its six original bytes and the game's `free` at `0x006FB7B2` are taken; the handler, its observe mode and its checks are Relight's own code (`native/loader/savefix.c`, `save.c`), GPL-3.0-only. |
| The line-breaker fix's place and original bytes (KMRP, `tools/build_wrap_progress_fix.py`) | GPL-3.0, like Relight | Only the analysis and the documented address and original bytes; the new code is Relight's own (`native/loader/patches.c`, group `uiwrap`). |

Relight's own loader (`binkw32.dll`) is GPL-3.0-only, like the rest of Relight.

## Where the licence texts are

| Place | What is there |
|---|---|
| The release zip, next to `relight.exe` | `LICENSE` (GPL-3.0, Relight itself), `NOTICE.md`, this file, `CREDITS.md`, and `SOURCE.txt`, which names the exact commit the exe was built from and where the source is |
| The release zip, `licenses/` | `K1-Modern-Driver-Compatibility-MPL-2.0.txt` and `K1-Modern-Driver-Compatibility-THIRD-PARTY-NOTICES.txt` (Synchro's fix and its own notices); `KotOR-Patch-Manager-MIT.txt`; `dotnet-runtime-LICENSE.txt` and `dotnet-runtime-THIRD-PARTY-NOTICES.txt` (from the .NET runtime pack inside the exe); `NuGet-packages-MIT.txt` (each package compiled into the exe, with version, authors and copyright, and the MIT text) |
| The game folder, after install | `relight\LICENSES.txt`: the texts for the files Relight installs there |
| The tool | `relight about --licenses` prints the same texts |
| The source | `third_party/`, each folder with its licence and, for a pinned file, a manifest |

`eng/pack.ps1` reads the package list from the lock file and stops if a package declares any
licence other than MIT, so this file and the zip cannot drift apart unnoticed.

## Not in version 1

Named in earlier plans; nothing of these is in the repository or in a release.

| Component | Licence | Status |
|---|---|---|
| KMRP source files (RaymanGT) | GPL-3.0 | None reused. Relight's code is its own, written from KMRP's published research and documented addresses |
| High FPS Fixes (D3M0) | MIT | Not included |
| KMRP "HD Original" fonts (RaymanGT) | SIL OFL 1.1 | Not included; no custom images ship |
| LZMA SDK (Igor Pavlov) | public domain | Not needed |

Not reusable in any case, because their authors gave permission to KMRP only: the HD menu art,
the HD icon pack and the party portraits. See docs/credits-and-licences.md.
