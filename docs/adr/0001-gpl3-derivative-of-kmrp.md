# 0001: Relight is a GPL-3.0 derivative of KMRP with its own name

Status: accepted (2026-12-12)

## Context

The owner wants a slim, transparent, Windows-only mod. KMRP already solves the hard problems but ships a prebuilt installer, controller support with a console-style interface, and art packs. KMRP is GPL-3.0 with no per-file headers and says nothing about its name.

## Decision

Relight is a separate project, licensed GPL-3.0-only, that reuses parts of KMRP's source from milestone M3. It has its own name and states plainly that it is not KMRP. Every reused file carries a header naming its origin and our changes. Everyone whose work is used is credited in CREDITS.md and in `relight about`. Art, icons and portraits that KMRP uses by permission are not reused.

## Consequences

The whole project must stay GPL-3.0 and ship its source. Bundled work under other licences (MIT, MPL-2.0, OFL) is listed in THIRD_PARTY_NOTICES.md. The authors are contacted before the first public release. A test keeps the in-tool credits and CREDITS.md in step.
