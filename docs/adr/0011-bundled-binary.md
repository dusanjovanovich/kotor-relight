# 0011: The one third-party binary is committed, pinned and embedded

Status: accepted (2026-12-12)

## Context

Synchro's K1 Modern Driver Compatibility is the graphics fix. It is written in Rust and published
as a binary under MPL-2.0. Relight has no network code (ADR 0006), so it cannot fetch the file at
install time, and building it from source would add a second toolchain for no gain in trust that
a fingerprint does not already give.

## Decision

- The file lives in the repository at `third_party/k1dc/`, exactly as published, next to its
  licence, its notices and `MANIFEST.json` (version, where it came from, the publisher's zip
  fingerprint, size, SHA-256, the 28 places it patches).
- It was downloaded once, on 2026-12-12, from the author's release page, and matched fingerprints
  recorded independently four days earlier.
- The same SHA-256 is compiled into the loader (`native/loader/k1dc_pin.h`). A unit test and the
  native gate both fail if the file, the manifest and the pin disagree.
- `third_party/` is never edited: git stores it byte for byte, and the protect hook blocks edits.
- The tool carries the file as an embedded resource and checks it again before writing it.
- The file is never run on the development machine. Tests use a stand-in built from our source.

## Consequences

Updating the fix is a deliberate, reviewable commit (new file, manifest and pin together). The
release zip must carry the MPL-2.0 text and a pointer to the source: `pack.ps1` copies them, and
`relight install` writes them into the game folder as `relight\LICENSES.txt`.
