# 2. Inside swkotor.exe

Status: written 2026-12-12, status brought up to date 2026-12-14. All numbers come from upstream documentation. We have not opened a real
`swkotor.exe` in any tool; our own tests used a synthetic stand-in file.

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

The clean KOTOR exe has four sections; Steam's copy has a fifth one named `.bind` (chapter 3). Upstream's
notes work with `.text` and `.rdata` by name. The names of the remaining sections are not established in
our sources, so the table above shows the usual convention, not a reading of this file.

## From file to memory: image base and addresses

When Windows starts the exe it copies ("maps") the headers and sections into the new process, starting at a
fixed position called the **image base**. For `swkotor.exe` the image base is `0x00400000`. (Numbers
starting with `0x` are hexadecimal, base 16. It is simply the usual way to write memory positions.)

So there are two ways to name the same byte:

- its **file offset**: how many bytes from the start of the file on disk;
- its **virtual address** (VA, or just **address**): where it is in the running process.

Reverse-engineering notes use addresses. Tools that patch files use file offsets. You need to convert.

```
   swkotor.exe on disk (clean 1.03 layout)                the same exe in memory
   file offset                                            virtual address (VA)
   0x000000 ┌─────────────────────────┐                   0x00400000 ┌─────────────────────────┐
            │ headers                 │ ────────────────►            │ headers                 │
            │  (0x926: flags, below)  │                              │                         │
   0x001000 ├─────────────────────────┤                   0x00401000 ├─────────────────────────┤
            │ .text   machine code    │ ────────────────►            │ .text                   │
            │  about 3.4 MB           │                              │  0x005F0C60 validator   │
            │                         │                   ~0x0073D000├─────────────────────────┤
            ├─────────────────────────┤                              │ .rdata                  │
            │ .rdata  constants,      │ ────────────────►            │  0x0073D00C.. import    │
            │         import table    │                              │  slots (chapter 4)      │
            ├─────────────────────────┤                              ├─────────────────────────┤
            │ other sections          │ ────────────────►            │ writable data           │
            │                         │                              │  0x0078D1D4 screen width│
   0x3DB000 └─────────────────────────┘                   0x0086D000 └─────────────────────────┘
   (4,042,752 bytes)                                      (image size 0x46D000)

                 rule for this exe:   file offset = VA - 0x00400000
```

The simple rule in the last line is special to this file: upstream states that for every place inside the
original sections of the clean 1.03 exe, the file offset is the address minus `0x400000`. In general a PE
file needs a per-section calculation. The section boundaries drawn above are derived by us from upstream's
header numbers (size of code `0x33C000`, image size `0x46D000`) and from the lowest known `.rdata`
address; they are approximate.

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
  are arranged differently, and its code is encrypted on disk (chapter 3), so the file offset of this
  instruction in Steam's file is of no use. The address in memory is the same in both.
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

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| Image base `0x400000`; clean exe has four sections, image size `0x46D000` | KMRP: `docs/kpm-edition.md` (section 4), `reverse-engineering/binary-inventory.md` (section 3) | No - from upstream docs |
| `file offset = VA - 0x400000` inside the clean exe's original sections | KMRP: `docs/windows-engine-source.md`, `reverse-engineering/movies.md` ("address convention") | No - from upstream docs |
| Section boundaries in the diagram (`.text` to about `0x0073D000`) | Derived by us from KMRP header numbers (`SizeOfCode 0x33C000`) and the import slot addresses in `docs/third-party-driver-compat.md` | No - derived from upstream docs |
| Names of the exe's third and fourth sections | not established | - |
| Validator at `0x005F0C60`; compare instruction at `0x005F0C64` / file `0x1F0C64`; width at `0x1F0C65`, height at `0x1F0C6F` | KMRP: `reverse-engineering/resolution-switch.md` (section 9), `docs/windows-engine-source.md`; UniWS `patches.ini` via research archive (F2) | Synthetic file only (our Route C script wrote these offsets in a stand-in file; never a real exe) |
| Global screen width at `0x0078D1D4` | KMRP: `reverse-engineering/resolution-switch.md` (section 2) | No - from upstream docs |
| LAA is bit `0x0020` of Characteristics; file `0x926`, `0x010F` to `0x012F` | KMRP: `reverse-engineering/large-address-aware.md` | Synthetic file only |
| LAA cannot be set on Steam; error 3:0000065432 when tried | KMRP: `docs/kpm-edition.md` (section 8), measured upstream 2026-09-28 | No - from upstream docs |
| LAA benefit for this game not demonstrated | KMRP: `reverse-engineering/large-address-aware.md` | No - from upstream docs |
| A 32-bit process gets 2 GB by default, 4 GB with LAA on 64-bit Windows | Microsoft documentation, as cited in KMRP: `reverse-engineering/large-address-aware.md` | No - public platform documentation |
| The five fingerprints and sizes | KPM `src/KPatchCore/Detectors/GameDetector.cs`; KMRP `src/patcher/InstallCore.cs`; research archive (F3) | Synthetic file only (detection logic tested against a stand-in), except the Steam one: install accepted the real Steam exe in the second PC test |
| GOG and editable exe differ by 16 bytes at file `0xAC0` | KMRP: `reverse-engineering/binary-inventory.md` (section 3), `docs/kpm-edition.md` (section 8) | No - from upstream docs |
| Steam build unchanged since 2019-08-27 (build 4143502) | Research archive (F1) | No - from upstream docs |

Previous: [1. How an old PC game is modded](01-how-an-old-pc-game-is-modded.md) |
Next: [3. Steam's wrapper](03-steams-wrapper.md)
