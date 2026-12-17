# Credits and licences

This page says what Relight takes from whom, on what terms, and what it must not take. It was checked on
2026-12-12 against KMRP's `LICENSE`, `THIRD_PARTY_NOTICES.md` and the projects' own pages, and brought up to date
for version 1.0.0-rc.2 on 2026-12-13.

## The base: KMRP

KMRP (RaymanGT) is licensed under GPL-3.0. Its repository has no per-file licence headers, so Relight treats it as
version 3 only, not "or later". A derivative is allowed if it is also GPL-3.0, ships its source, keeps the original
notices, and says clearly what was changed. KMRP says nothing about its name, so Relight uses its own name and
states that it is a separate project (`NOTICE.md`).

What Relight takes from KMRP in version 1 is its research: which places in the game to change, the documented
addresses and original bytes, and the lessons of its installer's history. No KMRP source file and no KMRP asset is
in the repository or in a release; the tool and the loader are written here. If a source file is ever reused, it
will carry a header saying where it came from (path and snapshot date), that it was modified, and what changed.

## What is used, and what may be

| Work | Author | Licence | In version 1 |
|---|---|---|---|
| KMRP's own code and docs | RaymanGT | GPL-3.0 | Research and documented addresses only; no code shipped |
| Four crash guards (texture bucket x2, grass x2) and the list of Bink function names, from KotOR Patch Manager. Its runtime is **not** used (ADR 0009) | VexFlint (the guards); Lane Dibello and contributors | MIT | Used: the guards' bytes are in `native/loader/patches.c`. The copyright notice is kept in `third_party/kpm-patches/LICENSE`, and shipped in the zip (`licenses/KotOR-Patch-Manager-MIT.txt`) and in `relight\LICENSES.txt` |
| The save-buffer leak fix (KotOR Patch Manager's SaveGameMemoryLeak patch: the place `0x005DDE32`, its six original bytes, the buffer in `ESI`, the game's `free` at `0x006FB7B2`) | KotOR Patch Manager contributors; shipped by KMRP | MIT (KPM) | The idea, and the documented addresses and bytes, only. The code, its observe mode, its checks and its thunk are Relight's own (`native/loader/savefix.c`, `save.c`; ADR 0016) |
| The line-breaker fix (KMRP's `tools/build_wrap_progress_fix.py`: the cause, the place `0x0045A5E0` and its 16 original bytes) | RaymanGT | GPL-3.0 | Not included since 1.1.0. It went in only with enlarged text, and interface scaling is removed (ADR 0020). 1.1.0-rc.1 carried a guard built from this analysis |
| K1 Modern Driver Compatibility 2.0.1, standalone build | Synchro | MPL-2.0 | Used: the binary ships unmodified, with the licence, its own third-party notices and a link to the source (`third_party/k1dc/`, ADR 0011) |
| High FPS Fixes | D3M0 | MIT | Not included |
| KotOR High Resolution Menus | ndix UR | GPL-3.0 | Credited as the first working account of how the game lays out its menus at other sizes; no file of it is shipped |
| "HD Original" fonts | RaymanGT | SIL OFL 1.1 | Not included (no sharp fonts in version 1) |
| LZMA SDK | Igor Pavlov | public domain | Not needed |

## What must not be reused without asking each author

| Work | Why not |
|---|---|
| HD menu art and HD icon pack (JackInTheBox) | No licence; permission was given to KMRP only |
| Party portraits (MadDerp) | Same |
| Controller additions (Saul0097) | Licence pending upstream; out of scope anyway |
| KotorUniResPatch (J0-o) | No licence |
| The "Old Republic" font | Not openly licensed |

None of these are needed: Relight ships no art, icons, portraits or controller code.

The .NET runtime and the NuGet packages inside `relight.exe` are listed in
[THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md). Their licence texts ship in the release zip, under
`licenses/`.

## Telling the credited authors

The licences above allow everything Relight does with these works, so no permission is needed. Still, now that
the repository is public, the maintainer will write a short note to RaymanGT, Synchro and Lane Dibello (and
VexFlint). It will say what Relight is, what it reuses and how they are credited, with the link, and ask whether
they want anything worded differently. This is a courtesy, not a legal requirement.
