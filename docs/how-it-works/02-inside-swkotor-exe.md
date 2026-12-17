# 2. Inside swkotor.exe

Status: written 2026-12-12, corrected 2026-12-14 with what the real Steam file shows. Most numbers come from
upstream documentation; our own tests used a synthetic stand-in file. On 2026-12-13 the owner's real Steam
`swkotor.exe` was read (headers, sections and import table only; nothing from it is in this repository).
Every fact taken from that reading is marked **seen in the real Steam file (2026-12-13)**; the summary is in
"What the real Steam file shows" below.

To change a program without its source you need to know how the program is stored, how it is laid out in
memory, and how to say "this exact place" in it. This chapter covers that, and then the question every
safe patcher starts with: which exe is this?

## What an exe file is

KOTOR is a **32-bit** Windows program. "32-bit" means its memory positions are numbers that fit in 32 bits,
which will matter below.

Windows programs are stored in a format called **PE** (Portable Executable). An exe and a DLL are both PE
files. A PE file has two parts:

- **Headers**: a table of contents. It says how many sections there are, where each one sits in the file,
  where each one should go in memory, and a number of flags.
- **Sections**: named blocks of content. Each holds one kind of thing.

| Section | Holds | Can the running program write to it? |
|---------|-------|--------------------------------------|
| `.text` | The machine code: the instructions the processor runs | no (read and execute) |
| `.rdata` | Read-only data: fixed text strings, constant numbers, and the import table (chapter 4) | no |
| `.data` | Variables that change while the program runs, for example the current screen width | yes |
| `.rsrc` | Resources: the icon, version information and the like | no |

The clean KOTOR exe has four sections, `.text`, `.rdata`, `.data` and `.rsrc`; Steam's copy has a fifth one
named `.bind` (chapter 3). Upstream's notes work with `.text` and `.rdata` by name; the two sections an
earlier version of this chapter called "not established" are `.data` and `.rsrc` (seen in the real Steam
file, 2026-12-13).

## From file to memory: image base and addresses

When Windows starts the exe it copies ("maps") the headers and sections into the new process, starting at a
fixed position called the **image base**. For `swkotor.exe` the image base is `0x00400000`. (Numbers
starting with `0x` are hexadecimal, base 16. It is simply the usual way to write memory positions.)

A modern program carries a list of **relocations** so that Windows may load it somewhere else (a defence
called ASLR). The Steam `swkotor.exe` has none, so Windows always loads it at `0x00400000`, and an address
from a note is the same address in every run (seen in the real Steam file, 2026-12-13).

So there are two ways to name the same byte:

- its **file offset**: how many bytes from the start of the file on disk;
- its **virtual address** (VA, or just **address**): where it is in the running process.

Reverse-engineering notes use addresses. Tools that patch files use file offsets. You need to convert.

```
   swkotor.exe on disk                                    the same exe in memory
   file offset                                            virtual address (VA)
   0x000000 ┌─────────────────────────┐                   0x00400000 ┌─────────────────────────┐
            │ headers                 │ ────────────────►            │ headers                 │
            │  Steam: PE header 0x110 │                              │                         │
   0x001000 ├─────────────────────────┤                   0x00401000 ├─────────────────────────┤
            │ .text   machine code    │ ────────────────►            │ .text   0x33B1D0 bytes  │
            │  (Steam: encrypted)     │                              │  0x005F0C60 validator   │
            │                         │                   0x0073C1D0 │  (end of the code)      │
            ├─────────────────────────┤                   0x0073D000 ├─────────────────────────┤
            │ .rdata  constants,      │ ────────────────►            │ .rdata                  │
            │         import table    │                              │  0x0073D00C.. import    │
            │                         │                              │  slots (chapter 4)      │
            ├─────────────────────────┤                   0x0078D000 ├─────────────────────────┤
            │ .data   0x17000 bytes   │ ────────────────►            │ .data   0xA8498 bytes   │
            │  (starting values)      │                              │  0x0078D1D4 screen width│
            ├─────────────────────────┤                              ├─────────────────────────┤
            │ .rsrc   resources       │ ────────────────►            │ .rsrc                   │
   0x3DB000 ├ ─ ─ end of the clean ─ ─┤                   0x0086D000 ├ ─ ─ end of the clean ─ ─┤
            │ .bind   Steam only:     │ ────────────────►            │ .bind   entry point     │
            │  SteamStub (chapter 3)  │                              │  (Steam)                │
   0x431000 └─────────────────────────┘                   0x008C3000 └─────────────────────────┘
   clean file 4,042,752 bytes; Steam 4,395,008            clean image size 0x46D000; Steam 0x4C3000

         rule for .text and .rdata:   file offset = VA - 0x00400000
```

Upstream states the simple rule in the last line for the clean 1.03 exe: the file offset of a place in the
code or the constants is its address minus `0x400000`. In general a PE file needs a per-section
calculation, and so does this one after `.data`: `.data` takes `0x17000` bytes on disk but `0xA8498` bytes
in memory (the rest starts as zeros), so `.rsrc` sits further along in memory than in the file. The edges
of `.text`, `.rdata`, `.data` and `.bind` drawn above were seen in the real Steam file (2026-12-13); an
earlier version of this chapter only estimated them from upstream's header numbers.

Apart from its headers, Steam's file is the clean file with `.bind` appended: `.bind` starts at file offset
`0x3DB000`, exactly the clean exe's size, and at address `0x0086D000`, exactly where the clean image ends
(seen in the real Steam file, 2026-12-13). Windows starts the program at its **entry point**, and in Steam's file that is inside
`.bind`, which is how SteamStub runs before the game (chapter 3).

### Worked example: the resolution validator

The function that decides whether a screen size is allowed (chapter 7) starts at address `0x005F0C60`.
Four bytes into it, at `0x005F0C64`, is the instruction that compares the requested width with 800.

| What | Address (VA) | Calculation | File offset (clean layout) |
|------|--------------|-------------|----------------------------|
| Start of the validator function | `0x005F0C60` | `0x005F0C60 - 0x400000` | `0x1F0C60` |
| The instruction "compare width with 800" | `0x005F0C64` | `0x005F0C64 - 0x400000` | `0x1F0C64` |
| The number 800 inside that instruction | `0x005F0C65` | `0x005F0C65 - 0x400000` | `0x1F0C65` |
| The number 600 in the next comparison | `0x005F0C6F` | `0x005F0C6F - 0x400000` | `0x1F0C6F` |

The old widescreen tool UniWS finds this place by its file offset `0x1F0C64`; KMRP's in-memory patcher finds
it by its address `0x005F0C64`. They are the same fifteen bytes.

Two cautions:

- These file offsets are valid only for the clean (CD or GOG) layout. Steam's file is longer, its headers
  are arranged differently, and its code is encrypted on disk (chapter 3): the real Steam file's `.text`
  has the high entropy of encrypted data, not of machine code (seen 2026-12-13). So the file offset of this
  instruction in Steam's file is of no use, and the bytes at a patch site can only be checked in memory,
  after SteamStub has decrypted the code. The address in memory is the same in both.
- An address is only right for one version of the program. A different release of the game has its code
  at different places. That is what fingerprints are for (below).

## The 2 GB limit and the "Large Address Aware" bit

A 32-bit program can name at most 4 GB of memory positions. By default Windows gives a 32-bit process only
the lower half: 2 GB. Everything the game loads (levels, textures, sounds) must fit. A game from 2003 with
large modern texture mods can run out and crash.

One flag in the PE header changes this. If the **Large Address Aware** (LAA) bit is set, 64-bit Windows
lets the process use up to 4 GB. "4 GB patcher" tools do nothing more than set this bit.

```
   PE header field "Characteristics" (2 bytes), clean layout, file offset 0x926

            before          after
   bytes    0F 01           2F 01
   value    0x010F          0x012F          only bit 0x0020 changes
```

The offset `0x926` is upstream's, for the clean layout. In Steam's file the headers are arranged
differently: its PE header starts at file offset `0x110`, so the same field is at `0x126` (seen in the real
Steam file, 2026-12-13). That is one more reason a file offset must never be carried from one build to
another.

| Fact | Detail |
|------|--------|
| What changes | one bit; no code, no file length |
| When Windows reads it | when the process is created, from the file. It cannot be set later from inside the game. |
| On the clean (CD, GOG) exe | possible; KMRP and KPM do it |
| On the Steam exe | not possible. The bit must be in the file, and Steam's wrapper refuses a changed file. Upstream tried on 2026-09-28: the game answered "Application load error 3:0000065432". |
| Proven benefit for this game | none demonstrated upstream; it is described as a safety margin |

Consequence for Relight: no LAA on Steam, ever, because Relight never changes the exe. The game keeps its
2 GB limit. Relight helps in a different way, with the memory-safety patches (chapter 5).

## Which exe is this? Builds and fingerprints

Several different files named `swkotor.exe` exist. A patch made for one would write to the wrong places in
another. So before anything else, a patcher must identify the file.

A **hash** is a short number computed from every byte of a file, by a fixed public formula. Relight uses
SHA-256, which gives 64 hexadecimal digits. Change one byte of the file and the hash comes out completely
different. Used this way, a hash is a **fingerprint**: if the fingerprint matches a known one, the file is
that known file, byte for byte.

| Build | Size in bytes | SHA-256 | Notes |
|-------|---------------|---------|-------|
| Steam | 4,395,008 | `34E6D971C034222A417995D8E1E8FDD9F8781795C9C289BD86C499A439F34C88` | Wrapped by SteamStub (chapter 3). Relight's only install target. Unchanged on Steam since 2019-08-27 per our research. |
| GOG 1.03 | 4,042,752 | `9C10E0450A6EECA417E036E3CDE7474FED1F0A92AAB018446D156944DEA91435` | No wrapper. Recognised, not a target. |
| GOG 1.03 + LAA | 4,042,752 | `01B808251B3EE85F86F4C893FD4EE1A0448F94D9316FE9B09BD8B222C2B4132F` | The GOG file with only the LAA bit set. |
| "Editable" exe (CD 1.03 no-CD crack) | 4,042,752 | `761F9466F456A83909036BAEBB5C43167D722387BE66E54617BA20A8C49E9886` | Equal to the GOG file except 16 bytes of text ("Hellspawn Reborn") in unused header space at file offset `0xAC0`. Chapter 3. |
| "Editable" exe + LAA | 4,042,752 | `CA9D22EACB5BDFA8E2AD3F8935B0E8E2FED72DA8132D0622D576A650AA7E1889` | The same with only the LAA bit set. |

Other releases exist (upstream names a European build "514081" and a Russian one). They have different code
layouts and are outside Relight's scope.

What the fingerprint is for, in Relight:

```
   relight reads swkotor.exe ──► SHA-256 ──► compare with the known list
                                                   │
           ┌───────────────────────┬───────────────┴────────────┬──────────────────────────┐
           ▼                       ▼                            ▼                          ▼
      Steam build            GOG / editable               known exe + other          anything else
    "supported target"     "recognised, not a            mod's patches              "unknown: refuse
                            Steam install"               (UniWS etc.)                to change anything"
```

- `relight status` (read-only) reports which case applies.
- `relight install` goes ahead only for the Steam fingerprint. Unknown means refuse. There is
  no "ignore the hash" switch.
- The fingerprint identifies the file on disk. It says nothing about the code in memory, because on Steam
  the file's code is encrypted. So the in-memory patcher has a second, independent check: every place it
  wants to change must hold exactly the expected original bytes (chapter 5).

How far we have tested this: the fingerprints and sizes above are copied from upstream sources. Our own
detection code is tested against a synthetic stand-in file of the right size whose fingerprint was
injected into a test list. In the second test on a real Windows PC (2026-12-13) `relight install` accepted
the Steam game's exe, so the Steam fingerprint matched a real file. The other four fingerprints have not
been seen on a real file by us.

## What the real Steam file shows

On 2026-12-13 the owner's Steam `swkotor.exe` (the build with the Steam fingerprint above) was read on the
PC: its headers, section table and import table. Nothing was copied from it into this repository; these are
descriptions of what it holds. All of them are marked "seen in the real Steam file (2026-12-13)".

| What | Seen |
|------|------|
| Sections | five: `.text`, `.rdata`, `.data`, `.rsrc`, `.bind` |
| `.text` | starts at `0x00401000`, `0x33B1D0` bytes, ends at `0x0073C1D0`; encrypted on disk (high entropy) |
| `.rdata` | starts at `0x0073D000` |
| `.data` | starts at `0x0078D000`; `0x17000` bytes on disk, `0xA8498` bytes in memory |
| `.bind` | starts at `0x0086D000` (file offset `0x3DB000`, the clean exe's size): the Steam file is the clean file plus `.bind` |
| PE header | at file offset `0x110`; Characteristics at `0x126` |
| Entry point | inside `.bind` |
| Relocations | none: the image is always at `0x00400000` |
| Imports | from 11 DLLs, every function by name (none by ordinal); 8 of the 11 DLL names are written in capitals (chapter 3) |
| Start-gate functions (chapter 3) | `GetVersionExA`, `GetStartupInfoA` and `GetCommandLineA` are imported by name; `GetVersion` is not imported. Harmless: the gate needs one of the four |
| The video library (chapter 4) | 20 functions of `binkw32.dll` imported, all by name |
| Screen size | the width and height variables in `.data` start as 800 and 600 |

The game was also started on that PC with Relight's changes applied (version 1.0.0-rc.5). Relight's loader
reached the start gate, its four crash guards found their expected bytes and went in (`memfix applied 4/4`),
and the graphics fix loaded with all 28 of its hooks; every such start then crashed. The crash dumps showed
why: without widescreen the crash guards had gone in while Steam was still unpacking the code (chapter 3), and
with the graphics fix on, Intel's OpenGL driver crashed inside it (chapter 6). Fixes for both are in
1.0.0-rc.7 and 1.0.0-rc.8, and with 1.0.0-rc.8 no start crashed on that PC (seen on the real PC, 2026-12-14;
[known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).

The crash dumps of those starts hold the game's code as it is in memory, unpacked. For 1.0.0 that code was read
on the development machine at every place Relight can patch: all 33 hold exactly the bytes Relight expects
(the crash guards' 4, widescreen's 1, the 10 of the HUD pinning and the then dormant interface scaler's hooks
and numbers, that scaler's 16 rows, the line-breaker guard's 1 and the save fix's 1; loader 12, without the
scaler, patches 8 of them). So the documented addresses and
original bytes are right for the Steam game. Nothing from the dumps is in this repository.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| Image base `0x400000`; clean exe has four sections, image size `0x46D000` | KMRP: `docs/kpm-edition.md` (section 4), `reverse-engineering/binary-inventory.md` (section 3) | Seen in the real Steam file (2026-12-13): no relocations, so always at `0x400000`; four sections plus `.bind`, which starts where a `0x46D000` image ends. The clean file itself not seen |
| `file offset = VA - 0x400000` for the code and constants of the clean exe | KMRP: `docs/windows-engine-source.md`, `reverse-engineering/movies.md` ("address convention") | No - from upstream docs. That it cannot hold after `.data` follows from `.data`'s two sizes (seen in the real Steam file, 2026-12-13) |
| Section edges in the diagram: `.text` `0x00401000` + `0x33B1D0` (ends `0x0073C1D0`), `.rdata` `0x0073D000`, `.data` `0x0078D000` (`0x17000` on disk, `0xA8498` in memory), `.bind` `0x0086D000` at file offset `0x3DB000` | The owner's Steam exe, read on the PC | Seen in the real Steam file (2026-12-13) |
| Names of the exe's third and fourth sections: `.data`, `.rsrc` | The owner's Steam exe, read on the PC | Seen in the real Steam file (2026-12-13) |
| The Steam file is the clean file plus `.bind` appended (`.bind` at file offset `0x3DB000` = the clean size) | The owner's Steam exe, read on the PC; the clean size from the fingerprint table | Seen in the real Steam file (2026-12-13) (the clean file itself not seen) |
| Steam's PE header at file offset `0x110`, Characteristics at `0x126`; entry point inside `.bind` | The owner's Steam exe, read on the PC | Seen in the real Steam file (2026-12-13) |
| Steam's `.text` is encrypted on disk (high entropy), so patch-site bytes can be checked only in memory | The owner's Steam exe, read on the PC; KMRP: `docs/kpm-edition.md` (section 4) | Seen in the real Steam file (2026-12-13) |
| 11 import DLLs, all functions by name, 8 DLL names in capitals; `GetVersionExA`, `GetStartupInfoA`, `GetCommandLineA` imported by name, `GetVersion` not imported; 20 Bink functions by name | The owner's Steam exe, read on the PC | Seen in the real Steam file (2026-12-13) |
| Validator at `0x005F0C60`; compare instruction at `0x005F0C64` / file `0x1F0C64`; width at `0x1F0C65`, height at `0x1F0C6F` | KMRP: `reverse-engineering/resolution-switch.md` (section 9), `docs/windows-engine-source.md`; UniWS `patches.ini` via research archive (F2) | Synthetic file only for the file offsets (our Route C script wrote them in a stand-in file; never a real exe). The two numbers at `0x005F0C65` and `0x005F0C6F` in memory: checked against the real game's code (the crash dumps), and changed in the running game (seen on the real PC, 2026-12-14) |
| Global screen width at `0x0078D1D4` | KMRP: `reverse-engineering/resolution-switch.md` (section 2) | No - from upstream docs. Seen in the real Steam file (2026-12-13): the screen width and height variables start as 800 and 600 |
| LAA is bit `0x0020` of Characteristics; file `0x926`, `0x010F` to `0x012F` | KMRP: `reverse-engineering/large-address-aware.md` | Synthetic file only (clean layout). In Steam's file the field is at `0x126`: Seen in the real Steam file (2026-12-13) |
| LAA cannot be set on Steam; error 3:0000065432 when tried | KMRP: `docs/kpm-edition.md` (section 8), measured upstream 2026-09-28 | No - from upstream docs |
| LAA benefit for this game not demonstrated | KMRP: `reverse-engineering/large-address-aware.md` | No - from upstream docs |
| A 32-bit process gets 2 GB by default, 4 GB with LAA on 64-bit Windows | Microsoft documentation, as cited in KMRP: `reverse-engineering/large-address-aware.md` | No - public platform documentation |
| The five fingerprints and sizes | KPM `src/KPatchCore/Detectors/GameDetector.cs`; KMRP `src/patcher/InstallCore.cs`; research archive (F3) | Synthetic file only (detection logic tested against a stand-in), except the Steam one: install accepted the real Steam exe in the second PC test |
| GOG and editable exe differ by 16 bytes at file `0xAC0` | KMRP: `reverse-engineering/binary-inventory.md` (section 3), `docs/kpm-edition.md` (section 8) | No - from upstream docs |
| Steam build unchanged since 2019-08-27 (build 4143502) | Research archive (F1) | No - from upstream docs |

Previous: [1. How an old PC game is modded](01-how-an-old-pc-game-is-modded.md) |
Next: [3. Steam's wrapper](03-steams-wrapper.md)
