# 0007: Native code is cross-compiled with clang on macOS and built with MSVC in CI

Status: accepted (2026-12-12). Refined by [ADR 0012](0012-payload-and-release-toolchain.md): the loader is built
with clang everywhere, and Microsoft's compiler only checks that it compiles.

## Context

The code that runs inside the game must be 32-bit Windows C/C++. The maintainer develops on an Apple Silicon Mac and has no GitHub account yet, so the Mac must be able to produce test builds. KMRP builds with Microsoft's compiler only; its code has no inline assembly, but uses structured exception handling in three files.

## Decision

Use Homebrew's LLVM (clang, lld-link, llvm-dlltool) on macOS, targeting `i686-pc-windows-msvc`. CI builds the same sources with Microsoft's compiler through CMake. A first step proves the route with two tiny files built without any Windows SDK or C runtime (`eng/native.ps1`), and inspects the results.

## Consequences

Proven early on: clang and lld-link produce correct 32-bit DLLs and exes, including a forwarded export. Not yet decided: where Windows headers and libraries come from for real code (an open question at the time). Two compilers means two sets of warnings to keep clean, which is a feature.
