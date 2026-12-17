# 0008: Three local gates; CI runs the same scripts

Status: accepted (2026-12-12)

## Context

The maintainer's other repository uses three gate tiers run locally. Relight will also have CI, but not until it is published, and the gates must mean the same thing in both places.

## Decision

`eng/check.ps1` before each commit (format, build, unit and command-line tests). `eng/verify.ps1` before a merge (adds coverage floor, end-to-end tests, dependency audit, native build, docs check). `eng/verify-full.ps1` before a release (adds the zip and screenshots). They are PowerShell 7 scripts, quiet on success, ending in one line and a real exit code. CI calls `verify.ps1`.

## Consequences

One definition of 'passing'. Optional tools (LLVM, VHS) are skipped with a message when absent, so the gates run anywhere. Snapshots use a 40-line helper of our own instead of a library, because the library required a sponsorship declaration to build.
