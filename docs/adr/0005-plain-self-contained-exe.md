# 0005: Ship one plain self-contained exe in a zip; no installer

Status: accepted (2026-12-12)

## Context

The maintainer wants a no-install tool and as few antivirus false positives as possible. There is no authoritative ranking of .NET publish modes by false-positive rate, but trimmed, compressed and self-extracting single-file programs, and unsigned ahead-of-time compiled ones, have documented detections.

## Decision

Publish self-contained, single-file, win-x64; not trimmed, not compressed, no self-extraction, no packer or obfuscation; with an asInvoker and long-path manifest. Release as a zip with licence files, SHA256SUMS.txt, a bill of materials and a build-provenance attestation. Release builds come from GitHub's Windows machines; macOS can produce a test build without the icon and version resource. Signing is staged (docs/releasing.md).

## Consequences

The exe is large (the .NET runtime is inside) but needs nothing installed. If real-world scans show a different publish mode is flagged less, change it with a new ADR. An ahead-of-time compiled variant can be built in CI for comparison later.

Measured since (not adopted; [decided without an ADR](README.md#decided-without-an-adr), 2026-12-15): the exe is 77.6 MB untrimmed and would be 16.8 MB trimmed, with no trim warnings. The size alone does not change this decision: the trimmed Windows exe has never been run, and trimmed single-file programs are among those with documented detections.
