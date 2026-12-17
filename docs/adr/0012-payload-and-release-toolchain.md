# 0012: The loader is built with clang everywhere and embedded in the tool

Status: accepted (2026-12-12). Refines 0007.

## Context

ADR 0007 planned clang on macOS and Microsoft's compiler for releases. With a real loader that
would mean the maintainer tests one binary and users get another.

## Decision

- `eng/native.ps1` builds the loader with clang and lld-link wherever it runs, and copies it to
  `artifacts/payload/`. The link is reproducible: the gate links twice and compares.
- The .NET build embeds that file in `relight.exe`. A build without it still compiles and tests,
  and the tool then refuses to install ("a developer build").
- `eng/verify.ps1` runs the native build first; `eng/pack.ps1` refuses to make a zip without it.
- Microsoft's compiler still builds the same sources in CI (`native/CMakeLists.txt`), as a second
  set of warnings only.
- The loader's own version is a constant in its source, not the tool's version, so its
  fingerprint only changes when its code does.

## Consequences

The loader in a release is the one that was tested. Windows machines that build releases need
LLVM, which GitHub's Windows machines have; this has not been tried yet because the workflows are
dormant. The MSVC build has also never run.
(2026-12-16: both have run since. GitHub's Windows machine built the locked loader with LLVM 23.1.7 in CI and for
the 1.0.0 release on 2026-12-15, byte for byte as `native/LOADER.lock` holds, and the MSVC build (`msvc-compiles`)
passes.)
