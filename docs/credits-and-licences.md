# Credits and licences

What Relight takes from whom, on what terms, and what it must not take. Checked on 2026-12-12
against KMRP's `LICENSE`, `THIRD_PARTY_NOTICES.md` and the projects' own pages.

## The base: KMRP

KMRP (RaymanGT) is GPL-3.0. The repository has no per-file licence headers, so Relight treats it
as version 3 only, not "or later". A derivative is allowed if it is also GPL-3.0, ships its
source, keeps the original notices, and says clearly what was changed. KMRP says nothing about its
name, so Relight uses its own name and states that it is a separate project (`NOTICE.md`).

Every source file reused from KMRP will carry a header: where it came from (path and snapshot
date), that it was modified, and a summary of the changes. The first reused files arrive in M3.

## What may be reused

| Work | Author | Licence | Notes |
|---|---|---|---|
| KMRP's own code and docs | RaymanGT | GPL-3.0 | The base |
| Four crash guards (texture bucket x2, grass x2) and the list of Bink function names, from KotOR Patch Manager. Its runtime is **not** used (ADR 0009) | VexFlint (the guards); Lane Dibello and contributors | MIT | Keep the copyright notice: `third_party/kpm-patches/LICENSE`, shipped in the zip and in `relight\LICENSES.txt` |
| K1 Modern Driver Compatibility 2.0.1, standalone build | Synchro | MPL-2.0 | Ship the binary unmodified, with the licence, its own third-party notices and a link to the source (done: `third_party/k1dc/`, ADR 0011) |
| High FPS Fixes | D3M0 | MIT | Optional |
| Menu layout rules derived from KotOR High Resolution Menus | ndix UR | GPL-3.0 | Via KMRP's layout table |
| "HD Original" fonts | RaymanGT | SIL OFL 1.1 | Font images only |
| LZMA SDK | Igor Pavlov | public domain | Only if needed |

## What must not be reused without asking each author

| Work | Why not |
|---|---|
| HD menu art and HD icon pack (JackInTheBox) | No licence; permission was given to KMRP only |
| Party portraits (MadDerp) | Same |
| Controller additions (Saul0097) | Licence pending upstream; out of scope anyway |
| KotorUniResPatch (J0-o) | No licence |
| The "Old Republic" font | Not openly licensed |

None of these are needed: Relight ships no art, icons, portraits or controller code.

## Before publishing (M5)

Write to RaymanGT, Synchro and Lane Dibello: what Relight is, what it reuses, how they are
credited, and ask whether they want anything worded differently. This is courtesy, not a legal
requirement, and it is the owner's to send.
