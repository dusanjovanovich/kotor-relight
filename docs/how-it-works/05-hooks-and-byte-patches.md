# 5. Hooks and byte patches

Chapter 4 got our code into the game's process. This chapter explains what that code then does to the
game's code, and the rules that keep it from breaking the game.

Most byte values and addresses here are upstream's, quoted to teach the method. Relight's own patches live in
its loader (`native/loader/patches.c`): four crash guards (since 0.1.0), the widescreen change (since 0.2.0),
two hooks for the HUD pinning (since 1.0.0-rc.9; the interface scaler of 0.3.0 used them first) and the save
fix (since 1.0.0-rc.2). Loader 12, the loader of 1.1.0, removes the interface scaler's other sites
and the line-breaker guard ([ADR 0020](../adr/0020-interface-scaling-removed.md)). All of them are built,
inspected and unit-tested.

What the real PC showed:

- In the second test on a real Windows PC (version 1.0.0-rc.5, 2026-12-13) the four crash guards found their
  expected original bytes in the real game and went in (`memfix applied 4/4`). But every start with Relight's
  changes applied crashed, with widescreen and without. The crash dumps showed two causes. Without
  widescreen, the crash guards went in while Steam was still unpacking the game's code, and the loader then
  made those pages read-only under Steam's feet (chapter 3; the rules below now prevent it). With the
  graphics fix on, Intel's OpenGL driver crashed inside it (chapter 6). Fixes for both are in 1.0.0-rc.7 and
  1.0.0-rc.8.
- In the third test (version 1.0.0-rc.8, 2026-12-14) the crash guards went in on every start, widescreen
  worked at three sizes, and no start crashed
  ([known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).
- In the fourth test (version 1.0.0-rc.9) the HUD pinning's hooks went in and the HUD was pinned at three
  sizes.
- The save fix was first applied in the real game with 1.1.0-rc.1 (2026-12-16, one PC). It gave back 25
  buffers over three sessions.
- Loader 12 ran in the stand-in game in CI on 2026-12-17, and the same day in the real game on the one test PC
  (1.1.0-rc.2): the graphics fix reported `hooks installed=28/28`, widescreen and the HUD pinning went in.

For 1.0.0 we also compared all 33 patch sites with the real game's code as the crash dumps hold it. Every one
holds exactly the bytes Relight expects; loaders 12 and 13 patch 8 of them.

## Code is bytes

The processor does not run text. Each instruction is a short run of bytes in `.text`. A tool called a
disassembler (chapter 8) shows them in readable form:

```
  address     bytes                       meaning
  005F0C64    3D 20 03 00 00              compare the register eax with 800
  005F0C69    75 12                       if not equal, jump 18 bytes ahead
  005F0C6B    81 7C 24 08 58 02 00 00     compare the value at [esp+8] with 600
```

These fifteen bytes are part of the game's resolution validator (chapter 7). Two things to notice:

- Instructions have different lengths: here 5, 2 and 8 bytes. Nothing in the bytes marks where one ends
  and the next begins. You only know by decoding from a correct starting point.
- Numbers are stored inside instructions, lowest byte first. 800 is `0x00000320` in hexadecimal and is
  stored as `20 03 00 00`. 600 is `0x258`, stored as `58 02 00 00`.

## Byte patch

A **byte patch** overwrites a few bytes with other bytes of the same count. Nothing moves; the program is
the same length as before.

The classic example changes the two numbers above so that the validator accepts 1920x1080 where it used to
accept 800x600. 1920 is `0x780`, 1080 is `0x438`:

```
  address     before                      after                       what changed
  005F0C64    3D 20 03 00 00              3D 80 07 00 00              800  -> 1920
  005F0C69    75 12                       75 12                       (unchanged)
  005F0C6B    81 7C 24 08 58 02 00 00     81 7C 24 08 38 04 00 00     600  -> 1080
                 └────────┬────────┘
              only the eight number bytes are written; the instruction bytes stay
```

This is what the old tool UniWS writes into the exe file, and what an in-memory patcher writes into the
process. Other typical byte patches, all documented upstream for this game:

| Kind | Example | Effect |
|------|---------|--------|
| Change a number | `80 02 00 00` (640) to the screen width, at `0x0040AA65` | The menu code centres for the real width (chapter 7) |
| Change a jump | `75 37` (jump if not equal) to `90 90` at `0x005F92A8` | The jump never happens. `90` is "no operation" (NOP): an instruction that does nothing. |
| Change a text string | `GL_EXT_texture_cube_map` to `GL_ARB_texture_cube_map` in `.rdata` at `0x00740968` | The game asks the graphics driver for a feature under the name modern drivers use (chapter 6) |

A byte patch is enough when the new behaviour fits in the old space. Often it does not.

## Hooks and detours

A **hook** makes the game run our code at a chosen point. The usual way to build one is a **detour**:

1. Pick the point. Overwrite the bytes there with one jump instruction that leads to our code. A jump is 5
   bytes: `E9` followed by a 4-byte distance.
2. The instructions that used to be in those bytes are gone from their place. They are called the **stolen
   bytes**. Our code must make up for them: run a copy of them, or do something that replaces them.
3. At the end, our code jumps back to the first instruction after the overwritten ones. The game continues
   as if nothing happened, except that our code ran in between.

A real site, from KMRP's movie fix. The game computes how large to draw a video here, and gets it wrong for
wide screens:

```
  BEFORE                                         AFTER
  004057AC  8B 4E 48   mov ecx,[esi+0x48]        004057AC  E9 4F 18 47 00   jmp  our code
  004057AF  8B 01      mov eax,[ecx]             004057B1  90               nop
  004057B1  3B D8      cmp ebx,eax               004057B2  90               nop
  004057B3  ...        (next instruction)        004057B3  ...              (untouched)
```

Three whole instructions (3 + 2 + 2 = 7 bytes) were replaced by a 5-byte jump and two NOPs.

```
     game code (.text)                                    our code (in memory our DLL owns)
   ┌──────────────────────────┐                         ┌─────────────────────────────────────┐
   │ ...                      │                         │ 1. do the new work                  │
   │ 004057AC  jmp ───────────┼────────────────────────►│    (here: fit the video to the      │
   │ 004057B1  nop            │                         │     screen, keeping its shape)      │
   │ 004057B2  nop            │                         │ 2. make up for the stolen bytes     │
   │ 004057B3  next ◄─────────┼─────────────────────────┤    (run them, or replace them)      │
   │ ...       instruction    │       jump back         │ 3. jmp 004057B3                     │
   └──────────────────────────┘                         └─────────────────────────────────────┘
```

How the jump's 4 distance bytes work: the distance is counted from the end of the jump instruction. In
upstream's reference build the target was `0x00877000`, so the distance is `0x00877000 - 0x004057B1 =
0x0047184F`, stored lowest byte first as `4F 18 47 00`. In a running game our code sits wherever Windows
gave our DLL memory, so the patcher has to compute these four bytes at run time.

### Stolen bytes must be whole instructions

A jump needs 5 bytes, but instructions do not come in 5-byte units. Another upstream hook shows the
problem plainly. Its site holds `8B 44 24 08` (one instruction, 4 bytes) followed by `85 C0` (one
instruction, 2 bytes). A 5-byte jump would overwrite the first instruction and the first half of the second.
The leftover byte `C0` would then be decoded as the start of some other instruction. The processor would
read garbage as code and crash, usually somewhere that looks unrelated.

So the rule is: take 5 bytes or more, always ending on an instruction boundary, and fill any rest with NOPs.
That hook takes six bytes, both instructions whole.

Two more things the stolen instructions must not do without special care: refer to a position relative to
themselves (a copy at another address would point somewhere else), and be the target of a jump from
elsewhere in the game (that jump would land inside our overwritten bytes).

## The safety rules

Writing into the code of a running program is dangerous in ways ordinary programming is not. These rules
are standard practice. Upstream's applier (KMRP's) follows them, and our read-only review of that code found
this part sound. Relight's loader follows all but rule 3. "Why Relight does not pause threads" below says
why, and what it does instead.

| # | Rule | Why |
|---|------|-----|
| 1 | **Verify every original byte before writing anything.** Each patch site lists the exact bytes it expects. | The address is only right for one build of the game. If the bytes differ, this is another build, another mod already changed the place, or (on Steam) the code is not decrypted yet. Writing anyway corrupts the program. |
| 2 | **All or nothing.** Check all sites first; write only if every check passed. | A half-patched game is worse than an unpatched one. Example: the screen is switched to 4K but the menu code still centres for 640x480. |
| 3 | **Suspend the game's other threads while writing.** A thread is one of several lines of execution inside the process. | Another thread could be running the very bytes we are replacing, and would execute half old, half new. Upstream also retries if a thread is stopped inside a site. |
| 4 | **Change page protection, then restore it.** Windows marks code memory "read and execute, not write". The patcher asks for write access, writes, and puts the old protection back. | Leaving code writable weakens the process and is a pattern security tools flag. Putting back the *wrong* protection is worse: on Steam it crashed the game (chapter 3). Since 1.0.0-rc.7 Relight's loader restores each page's own old protection, page by page |
| 5 | **Flush the instruction cache.** After writing, tell Windows that code changed. | The processor may hold an already-decoded copy of the old bytes. |
| 6 | **Roll back on failure.** Keep a copy of everything overwritten; if any write fails, put all of it back. | Rule 2 again: never leave a mix. |

```
   for every site:  bytes in memory == expected original bytes ?
              │                                   │
          all match                          any mismatch
              ▼                                   ▼
   suspend other threads                  write NOTHING
   make pages writable                    log the reason
   write all sites  ──► a write fails ──► roll back, restore protection, resume, log
   restore protection                     game runs unmodified
   flush instruction cache
   resume threads
              ▼
   game runs with all fixes
```

Rule 1 is also how the loader waited for Steam (chapter 3): it kept checking until the bytes at its sites
became the expected ones. On the real game that was not enough: Steam's wrapper writes over pages that
already hold the expected code once more, while they are still writable and not executable (seen in the real
game's crash dumps, 2026-12-14). Since 1.0.0-rc.7 a site also needs its page to be executable, and the crash
guards normally wait for the start gate.

## Patches as data: sites and groups

Since version 0.2.0 the loader does not have "the four guards" written into its logic. It has a small table, and one
routine that applies any table (`rl_build_group` in `native/loader/patches.c`, `apply_group` in
`apply.c`).

| Word | Meaning |
|------|---------|
| **site** | One place in the game: its address, the bytes that must be there now, and what goes there instead |
| **stub site** | The new code is longer than the old. The site gets a jump to new code kept elsewhere, which ends by jumping back |
| **in-place site** | The new bytes are exactly as long as the old ones and are written over them. Nothing else is needed |
| **fixup** | A number filled into the new bytes at run time, at a stated position: today the wanted width or height |
| **group** | Sites that belong together. A group is applied whole or not at all, and has its own switch and its own log line |

```
   group "memfix"  (crash guards)          group "wide"  (widescreen)
   ├─ stub site  0041FEB5                   └─ in-place site  005F0C64
   ├─ stub site  0046BE64                        fixup: width  at byte 1
   ├─ stub site  004A847C                        fixup: height at byte 11
   └─ stub site  004A8380

   groups "uinames", "hud"  (HUD pinning)  group "savefix"  (save fix, opt-in)
   ├─ call site  0040A680                   └─ call site  005DDE32  (our function is called)
   └─ call site  0040B8F0

   for each group:   every site holds its original bytes?
                        │ yes                      │ no
                        ▼                          ▼
                 write every site            write none of them
                 (put back on a failure)     log "<group> not applied: ..."
```

Groups are independent: if widescreen cannot go in, the crash guards still do, and the log says both.
The HUD pinning's two call sites (groups `uinames` and `hud`, since 1.0.0-rc.9) are described in chapter 10, with
the interface scaler that loader 12 removed.

## Relight's first patches: the four crash guards

Since 0.1.0 Relight ships four small patches of the game's own code, switched by `memfix=1` in `relight\relight.cfg`. They are
by VexFlint, from two patches in KOTOR Patch Manager (MIT): Texture Bucket Memory Safety and Grass Buffer
Double Free. The unchanged definitions are kept in `third_party/kpm-patches/`; the bytes are copied into
`native/loader/patches.c` with credit.

| Site | Function (upstream's name) | The fault | The guard |
|------|----------------------------|-----------|-----------|
| `0x0041FEB5` | `AurTextureGetMaxTexID` | Returns a count used to walk three arrays of 5000 entries; nothing caps it | Cap the result at 4999 |
| `0x0046BE64` | `AddPartToMeshBuckets` | Indexes those arrays with a texture number chosen by the graphics driver. Modern drivers hand out numbers above 5000 | Skip the insert for such numbers and rejoin the function at `0x0046BEB1`, where it is safe |
| `0x004A847C` | `DestroyGrassPolys` | Frees one buffer twice, through two fields holding the same pointer | Pass 0 for the second free when both fields are equal; the game's `free` ignores 0 |
| `0x004A8380` | `~CAurTriangleBin` | The same double free in another function | The same |

Upstream calls this kind of patch a "replace" hook: the new code is longer than the old, so it cannot be
written in place. The site gets a 5-byte jump (`E9` + distance) and no-ops up to the end of the replaced
instructions. The new code lives in a **stub**: the replacement bytes followed by a jump back to just after
the site. The loader puts all four stubs (105 bytes) in one page of memory it asks Windows for.

The first guard, worked through:

```
  BEFORE, in the game                       AFTER, in the game
  0041FEB0  ...        (eax = the count)    0041FEB0  ...             (unchanged)
  0041FEB5  C3         ret                  0041FEB5  E9 xx xx xx xx  jmp stub
  0041FEB6  90 90 90 90  (padding)

                                            the stub (somewhere in memory; 13 + 5 bytes)
                                              3D 88 13 00 00    cmp eax, 5000
                                              72 05             jb  +5        ; below 5000: keep it
                                              B8 87 13 00 00    mov eax, 4999 ; else cap it
                                              C3                ret
                                              E9 xx xx xx xx    jmp 0041FEBA  ; never reached here:
                                                                              ; both paths return
```

`88 13 00 00` is 5000 and `87 13 00 00` is 4999, lowest byte first. The five original bytes were a `ret` and
four bytes of padding, so here the "stolen" instruction is simply done by the stub's own `ret`.

All four replacements name the game's addresses in full (for example `mov eax, 0x006FA390` then `call eax`
for the game's `free`) and never by distance. So the same bytes are correct wherever the stub page happens to
be. The only bytes the loader computes itself are the two jumps per site, and a unit test checks them for a
page above the game and for one below it.

How the loader applies them (`apply_group` in `native/loader/apply.c`; the same routine applies every
group):

```
   every 5 ms, for at most 10 s:  has the start gate been reached (chapter 3)?
   (widescreen only: or 250 ms since all four sites held their original bytes on executable pages)
              │ then: all four original, all four pages executable?
              │ yes                                         │ no
              ▼                                             ▼
   ask Windows for one page; build the 4 stubs      log which site held what, or that Steam
   make the page read+execute                       was still unwrapping; apply nothing
              ▼
   look at all four sites once more ── changed ──► free the page, log, apply nothing
              ▼
   for each site, page by page: make writable, write, put that page's own protection back
   (refused: the page stays writable, and the log says so); flush, read back
              │ all four fine                  │ one failed
              ▼                                ▼
   log "memfix applied 4/4"            write the original bytes back over the sites already
                                       done; log it; the game runs unpatched
```

The wait at the top is how the loader knows Steam has unwrapped the code (chapter 3). Before that, the sites
hold encrypted noise, and then the original code on pages Steam still holds writable. Nothing is written to
a page that is not executable yet. That rule and the gate on every start are new in 1.0.0-rc.7, after the
second PC test's crash about one second in. With them the crash guards went in on every start of the third
test (2026-12-14), and no start crashed.

## Relight's second patch: the size check

The widescreen change is the classic byte patch from the top of this chapter, done in memory and with rules.
The site is the fifteen bytes at `0x005F0C64` in the game's size check (chapter 7):

```
  005F0C64  3D 20 03 00 00            cmp eax, 800               ; the width
  005F0C69  75 12                     jne (try the next size)
  005F0C6B  81 7C 24 08 58 02 00 00   cmp dword [esp+8], 600     ; the height

  for 1920x1200 the loader writes, over the same fifteen bytes:
            3D 80 07 00 00  75 12  81 7C 24 08 B0 04 00 00
               └─ 1920 ─┘                      └─ 1200 ─┘
```

It is one in-place site with two fixups. Only the number bytes differ from the original: the instructions,
their lengths and the jump stay. The effect is that the game accepts the wanted size in the place where it
used to accept 800x600. That is the whole of Relight's widescreen change to the engine.

Rules specific to this patch:

- **A size is written only if it is on a list.** The list has seven entries (1600x900, 1680x1050,
  1920x1080, 1920x1200, 2560x1440, 2560x1600, 3840x2160). It is compiled into the loader, and the installer
  has the same list; a test compares the two.
  A size that is not on it, or half a size, builds no patch at all. So nothing the settings file says can
  make the loader write an arbitrary number into the game.
- **It is applied at the start gate or not at all** (chapter 3). If the loader gets in too late, it leaves
  the size check alone and logs `wide not applied: too late`.
- The exact bytes for 1920x1080, 1920x1200, 2560x1440 and 3840x2160 are fixed in a unit test ("golden
  bytes"), and the two numbers are checked at every size on the list.

## Why Relight does not pause threads

Rule 3 says: pause the game's other threads while writing. The first loader (0.1.0) left it out. When
widescreen was added (0.2.0) the question was looked at again, with what established tools do:

| Who | What it does | Note |
|-----|--------------|------|
| MinHook, Microsoft Detours (hooking libraries) | Pause every other thread, and move any thread caught inside the bytes being replaced | Microsoft's own engineers document the hazard: a paused thread may be holding the memory-allocator lock or the loader lock, and the patcher then waits for that lock forever |
| safetyhook (a newer library) | Moved away from pausing threads to another method | Because of such problems |
| KOTOR Patch Manager's loader | Does not pause | Writes its jumps directly |
| KMRP's applier | Pauses, and retries if a thread is inside a site | Its notes never record a thread actually being found inside one |
| Synchro's graphics fix | Does not pause | 28 sites |

Pausing threads from inside the same process can hang the game, which is worse than the rare fault it
guards against. And for start-up patches the real danger is not a torn instruction. It is arriving late.

The start gate (chapter 3) answers both. When the gate is reached, the game has exactly one thread, and that
thread is sitting inside an ordinary function call that the loader holds. Nothing is running the bytes
being written. Nothing was suspended from outside, so nothing can be left holding a lock. When the loader's
thread is done, the call returns and the game goes on.

When the gate is missed, the loader writes only the crash guards. They patch code for loading textures and
tearing down grass, which does not run in the first second of the process. The loader re-checks the bytes
immediately before writing and reads them back after. This is a judgement call.

In the second PC test the starts without widescreen had no gate at all (up to 1.0.0-rc.6 it was set only for
widescreen) and crashed about one second in. That was not the risk this judgement is about: no game thread
was in the bytes, but Steam's wrapper was still writing those pages (chapter 3). Since 1.0.0-rc.7 the gate
is set on every start that changes anything. So the crash guards normally go in at the gate too, and without
it only on pages Steam has finished with. In the third PC test (version 1.0.0-rc.8, 2026-12-14) they went in
at the gate on every start.

## The line-breaker guard (up to loader 11; removed)

Loader 12 has no line-breaker guard: it went in only with the interface scaler's enlarged text, and went with
it ([ADR 0020](../adr/0020-interface-scaling-removed.md)). It stays here as a worked example of a stub.

The game breaks text into lines in a function at `0x0045A2F0`. When a line has no space to break at, it
steps back one character and tries again, and it only gives up when it is back at the start of the whole
string. If it lands on the start of the current **line** instead, the line restarts where it began and the
loop never ends: every turn adds a line-break entry until memory runs out. It needs a label narrower than
its text with no space in it, which the original fonts avoid by a pixel and enlarged fonts do not. So the
guard (group `uiwrap`) went in just before the interface scaler's enlarged text, and only then; if the guard
could not go in, the enlarged text stayed out.

It is one stub site at `0x0045A5E0`. The 16 original bytes are checked as always; the new code compares
with the start of the line, and when there was no progress takes the rest of the text as one line and
jumps to the game's own "append this line and go on" at `0x0045A785`, by absolute address:

```
  BEFORE  0045A5E0  8B 46 14           mov eax,[esi+14]     ; start of the string
          0045A5E3  4B                 dec ebx              ; back one character
          0045A5E4  3B D8              cmp ebx,eax
          0045A5E6  89 4C 24 10        mov [esp+10],ecx
          0045A5EA  0F 84 44 02 00 00  je  0045A834         ; give up only at the string's start

  STUB    8B 46 14          mov eax,[esi+14]     ; the original's first instruction, unchanged
          4B                dec ebx
          3B 5C 24 18       cmp ebx,[esp+18]     ; the LINE's start
          89 4C 24 10       mov [esp+10],ecx     ; what the original also did
          77 12             ja  (jump back)      ; progress: carry on as before at 0045A5F0
          8B 5C 24 18       mov ebx,[esp+18]     ; no progress: from the line's start ...
          80 3B 00    scan: cmp byte [ebx],0     ; ... to the end of the text
          74 03             je  done
          43                inc ebx
          EB F8             jmp scan
          68 85 A7 45 00 done: push 0045A785      ; the game's own "append and go on"
          C3                ret
```

The cause and the cure are documented by KMRP (`tools/build_wrap_progress_fix.py`); the bytes were ours,
decoded by hand and fixed in a unit test up to loader 11. The stub started with the original's own `mov eax,[esi+14]`, so EAX
holds what the game's code expects on both ways out; KMRP's stub, and Relight's own before 1.0.0-rc.3,
left it out, and with it EAX held whatever it held before the site. KMRP also removes two earlier checks so that very short texts
still show in a too-narrow label; that is about looks, not the crash, and is not taken.

## The save fix: observe first, then free

Every time the game writes a save, `CERFFile::WriteResource` (`0x005DDBC0`) hands a buffer to the file
writer and, as far as anyone has published, never frees it. Upstream (KotOR Patch Manager, then KMRP)
ships a detour at `0x005DDE32` that frees the pointer still held in `ESI` with the game's `free` at
`0x006FB7B2`. Nobody published who owns that buffer, and KMRP's own audit says that analysis was "not
re-derived". If the game frees it too, the fix frees it twice, while a save is being written. Relight
therefore builds its own version in two modes, both off by default
([ADR 0016](../adr/0016-fixes-from-kmrp-research.md)).

```
   005DDE32  8B 8B C0 00 00 00   mov ecx,[ebx+0C0]       the call site (group "savefix")
                │
                ▼  our wrapper saves every register, calls Relight's function with them,
                   restores them, runs the 6 original bytes unchanged, and jumps back
   rl_save_buffer_written(frame)
        observe (savefix=2): remember ESI and the first 16 bytes it points to (a ring of 64);
                             count hits, distinct pointers, pointers seen again, snapshots
                             that changed. Never frees.
        on      (savefix=1): free ESI only if it is not null, 8-aligned, outside the game's
                             image, not within 1 MB of the stack, and readable. The call goes
                             through a small generated thunk:
                               53 57 55 56 8B F4 FF 76 18 FF 56 14
                               8B C6 2B C4 8B E6 5E 5D 5F 5B C3
                             which puts the stack and EBX, EDI, EBP, ESI back itself and returns
                             how many bytes the function left on it. A one-argument C function leaves 4; anything
                             else switches the fix off for the rest of the run ("disarmed").
```

Before the site is patched, in either mode, the loader writes the evidence a person needs to judge the fix
to the log once: the 160 bytes after the site, the first 32 bytes of `0x006FB7B2` and of `0x006FA390` (the
`free` the crash guards already call), and how many `call` instructions in the game's code go to each. In
`on` it goes in only if `0x006FB7B2` lies in the game's code and is called from at least fifty places. The
counts are written every few seconds by the loader's own thread, and once more when the game exits. A
pause of more than two seconds between calls starts a new save; a buffer the game keeps until a save is over
would only show itself at the next save, so the tool judges observe's counts only over two saves or more:

```
savefix applied mode=observe
savefix observed saves=2 hits=24 distinct=24 repeats=0 changed=0 refused=0
savefix applied mode=on
savefix freed=24 saves=2 hits=24 refused=0 disarmed=0
```

This handler is the one exception to "code the game calls does no memory work": it calls the game's own
`free`. A crash while saving comes long after the crash guard's half minute, so the tool looks for it
afterwards instead: a log with the fix on and no `exit` line, or a Windows crash record with code
`c0000374` (heap damage).

A separate **diagnostic build** of the loader (`native/diag/`, never inside `relight.exe`) writes much more of
the surrounding code to a file. Observe mode logs the core of the same evidence, so since 1.0.0 that build is
no longer part of a release; its source stays, the gates still compile it, and a gate check makes sure the
shipped loader does not contain it.

## The crash guard

A patch that makes the game die at start could make it unstartable. The loader guards against that with
its own log, and nothing else: no extra file, no extra Windows function.

The log (`relight\relight.log`) starts with `relight-loader 13 strikes=N ui=on|off` (the number is the log
format: 4 since 1.0.0-rc.2, 5 since 1.0.0-rc.3, 6 since 1.0.0-rc.7, 7 since 1.0.0-rc.8, 8 since 1.0.0-rc.9, 9 in
1.0.0-rc.10, 10 in 1.0.0, 11 in 1.1.0-rc.1, 12 in 1.1.0, 13 in 1.2.0), and four lines matter:

| Line | Written when |
|------|--------------|
| `applying t=<ms>` | before the graphics fix is loaded (it changes the game as it loads) and before Relight changes the first byte |
| `gate reached` | the game's own code has made its first call (chapter 3): proof that it ran |
| `healthy` | 30 seconds later, if the game is still running |
| `exit t=<ms>` | when the game closes in an orderly way, or its runtime ends it after a crash |

The times are milliseconds since the loader was loaded.

Loader 13 adds times on lines of their own, for reading a log after a bad start: `k1dc t=<ms>` when the graphics
fix had finished loading, `gate t=<ms>` when the game's code reached the gate (or the loader stopped waiting), and
`alive t=<ms>` every five seconds until `healthy`. `alive` comes from the loader's own thread: it shows that the
game's process was still alive then, not that its window was drawing or answering. The crash guard reads none of
these lines. Loader 13 also keeps the log of a start that died: the start the guard skips copies the old log to
`relight\relight.died.log` before it writes its own (at most its first MiB). Checked by host tests and by stand-in
scenarios in CI on Windows (2026-12-18); on the one test PC, in the PC check of loader 13 (1.2.0-rc.1, 2026-12-18), the
time lines were read in a report, and `relight.died.log` was part of the walk (the maintainer's account).

At the next start the loader reads the previous log before replacing it:

```
   previous log has "applying"  and neither "healthy" nor "exit"?
   or "exit" less than 10 s after "applying", with "gate reached" between them?
        │ no                                   │ yes: the game died early with our changes in
        ▼                                      ▼
   carry on as usual                    that is a STRIKE
                                          one strike:   apply nothing this time; next start tries again
                                          two in a row: stay off until `relight install` is run
```

A start that skipped everything keeps the strike count, so "crash, skip, crash" counts as two in a row and
stops. A good start (applied, then `healthy` or `exit`) clears the count. `relight verify`, `status` and
`doctor` say what happened and what to do; `relight install` moves the log aside to
`relight\relight.previous.log`, which resets the guard and keeps the evidence.

Why the ten seconds: the game's 2004 C runtime turns a crash into an orderly close, so a crash still ends
in `exit`. In the PC tests the crashes 1 and 3-4 seconds in left logs that looked like normal closes, and
counted as good starts. Nobody quits that early, so since 1.0.0-rc.7 such a close counts as a
crash, but only past `gate reached`: started directly, the first process is often Steam's wrapper handing
the start on to Steam, and it closes before the game's code runs. A quick close without the gate (a Steam
relaunch, a DRM message) is no strike; `verify`'s check of Windows' crash record still reports a real crash
there. A log without the times (loader 5 and older) keeps the old meaning. Unit-tested; the PC tests since
have had no crash for it to count.

The HUD pinning is judged on its own, so that a fault in it does not switch everything off. The loader writes
`applying hud` when it first changes a HUD (chapter 10). A start that died before `healthy` with that line in
its log counts against the HUD pinning alone: the next start writes `ui=off` in its first line and `hud
skipped: ...`, and everything else goes in as usual, until `relight install` is run.
Loader 9 adds a second rule: it writes `applying hud t=<ms>`, and `hud held` five seconds later.
A log with `applying hud t=` and no `hud held` means the game ended within five seconds of that change.
That also counts after `healthy`, switches only the HUD pinning off, and is no strike.

Limits, stated plainly: a crash after the first half minute is not caught, except by that second HUD rule. Ending the game from Task Manager
in its first half minute looks like a crash (one start then runs without Relight; harmless). A power cut
does too.

Our sites (the four guards, the size check, the HUD pinning's two call sites and the save fix's call site) share no byte and no 4 KB page of memory with the 28 sites
of the graphics fix (chapter 6), so the two can change page protection at the same moment without
disturbing each other. A unit test holds both lists and checks this.

## How a hook table expresses this

Relight's loader has its few patches as a table in its own source. Upstream's loader (KPM) works differently, and
its way matters here because the graphics fix and KMRP are both described in its terms. KPM does not have
hooks written into its code. Each patch ships a table in a plain-text
format (TOML), and the loader applies whatever the table says. One entry, shortened from KMRP's own table:

```toml
[[hooks]]
address        = 0x0041A9D0                              # where
type           = "detour"                                # jump to our code (other kind: plain bytes)
function       = "KeyboardNavigateK1"                    # which function in the patch DLL to call
original_bytes = [0x8B, 0x44, 0x24, 0x08, 0x85, 0xC0]    # what must be there now (rule 1)
skip_original_bytes  = false                             # keep the stolen instructions' effect
exclude_from_restore = []                                # registers our function may change

[[hooks.parameters]]                                     # what to hand to our function
source = "ecx"
type   = "pointer"
```

| Field | Meaning |
|-------|---------|
| `address` | The site, as a virtual address (chapter 2) |
| `original_bytes` | The guard. Also tells the loader how many bytes to steal, so it must end on an instruction boundary |
| `type` | `detour` for a jump to code; other kinds exist for plain byte replacement |
| `function` | The exported name of our function in `patches\<id>.dll` |
| `skip_original_bytes` | Whether the stolen instructions are dropped or still run after our function |
| `exclude_from_restore` | The loader saves the processor's registers before calling us and restores them after. Registers named here are left as our function set them, for example when a hook must hand a value back in `eax` |
| `parameters` | Where the loader finds each argument for our function (a register, or a place on the stack) |

The advantage of a table: every change to the game is listed in one readable file, with the bytes it
expects. Tools can check tables against each other. Upstream did this for Synchro's graphics fix (28 sites)
against KMRP's own changes and found no site in common.

KMRP adds a second mechanism beside the table, the "engine recipe": 92 guarded byte runs (855 bytes) plus a
small block of generated machine code, applied by its own applier under rules 1 to 6. Relight's widescreen
change does **not** reuse that recipe: almost all of it serves KMRP's rebuilt interface (chapter 7). It
needs one site of it.

## Failure modes found in upstream, and what Relight intends

Our review of upstream's code read it without running it. It found no confirmed crash on the normal path of
the code we would keep. The real problems were all about what happens when something does not go to plan.

| Finding | What can happen | Relight's intent |
|---------|-----------------|------------------|
| KPM's loader stops at the first hook that fails and keeps the earlier ones | A partly patched game. Later patches silently missing. | Done since 0.1.0 by not using that loader: the crash guards go in all four or none, with put-back. Since 0.2.0 the rule is per group. |
| After 30 s of waiting on Steam KPM's loader gives up without telling anyone | Game runs unpatched; the player sees wrong graphics and no reason | Done since 0.1.0: every outcome is a line in `relight\relight.log`, which `relight status` and `relight verify` read and explain. |
| The engine is patched for a high resolution before the menu files for it are known to be ready; later failures are swallowed | 640x480 menus on a 4K picture for the whole session, one log line | Order the steps so nothing is switched until everything it depends on is ready. |
| Start-up steps assume they run before the game reads its settings; on Steam they may not | Widescreen size rejected; graphics fix misses renderer set-up | Built since 0.2.0, and seen on the real PC (2026-12-14): the start gate holds the game's first call until the patches are in; if it is missed, widescreen is reported as too late and not applied (chapter 3). |
| A helper routine calls `exit(1)` on an error | The whole game closes silently | No code path in our DLL may end the process. |
| KMRP's applier pauses at most 256 threads; some small writes are made without pausing | Rare timing faults | Relight does not pause at all (see "Why Relight does not pause threads"). Its start-up patches go in at the gate, while the game's only thread is held. The HUD pinning's hooks touch code that runs every frame; they also go in at the gate. |
| Some features rely on several hooks all being present | Wrong behaviour if one is missing | Group hooks that depend on each other; a group applies together or not at all. |

Two further guards sit on top:

- **Crash guard** (since 0.2.0; described above). Unit-tested. In the second PC test it counted one crash
  and kept everything out of the next start; its later rules have not had a crash to act on in the game.
- **Kill switch.** One setting (`enabled=0` in `relight\relight.cfg`) turns the whole mod off without
  uninstalling it. This exists since 0.1.0.

Upstream's own audit says that for most of its recent fixes "nothing was built, run, or tried in the game".
The four crash guards are in the same position on the Steam exe. Upstream's two patches list only the GOG and
CD builds, KMRP applies copies of them on Steam, and neither reports a play-test there. That is why they are
byte-guarded, switchable (`relight install --crash-fixes off`), and treated as unproven. In the second PC
test their original bytes matched on the real Steam game (`memfix applied 4/4`), which puts their sites at
"bytes match" (chapter 8). The crash dumps tie the crash about one second in to when and how they were
written (while Steam was still unpacking, chapter 3), not to what they change. What they change has still
not been seen working.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| Validator bytes `3D 20 03 00 00 75 12 81 7C 24 08 58 02 00 00` at `0x005F0C64` | UniWS `patches.ini` and KMRP `testing/reference/ResolutionPatch.cs` via our research notes; KMRP: `docs/windows-engine-source.md` | Synthetic file only (our script matched and rewrote these bytes in a stand-in file, never a real exe) |
| Byte values for 1920, 1080 (`80 07`, `38 04`) | Arithmetic; our research notes | Synthetic file only |
| Sites `0x0040AA65`, `0x005F92A8`, `0x00740968` and their bytes | KMRP: `docs/windows-engine-source.md`, `docs/third-party-driver-compat.md` (section 2) | No - from upstream docs |
| Detour at `0x004057AC`: original `8B 4E 48 8B 01 3B D8`, replaced by `E9 4F 18 47 00 90 90`; the disassembly | KMRP: `docs/windows-engine-source.md` (run table), `reverse-engineering/movies.md` | No - from upstream docs |
| What the code behind that jump contains in detail | KMRP: `reverse-engineering/movies.md` ("Aspect fit"); not read in full by us | No - from upstream docs |
| Hook entry format and the six-byte example at `0x0041A9D0` | KMRP: `src/controller-native/kotor1.hooks.toml` | No - from upstream docs |
| Loader rules: detours need 5 or more stolen bytes, one hook per address, registers restored except those listed | KMRP: `docs/kpm-edition.md` (sections 5 and 9) | No - from upstream docs |
| Applier: all bytes verified before any write, threads paused, rollback, protection restored, cache flushed | KMRP: `docs/kpm-edition.md` (section 4); the "checked and sound" list of our review of `src/controller-native/K1KpmApplier.cpp` | No - code reading only |
| Stolen bytes are whole instructions in upstream's hook tables | Our review of upstream's code ("checked and sound") | No - code reading only; not checked against a real exe (none was available) |
| K1DC's 28 sites share no byte with KMRP's | KMRP: `docs/third-party-driver-compat.md` (section 4) | No - from upstream docs |
| Engine recipe: 92 guarded runs, 855 bytes | KMRP: `docs/windows-engine-source.md`, `reverse-engineering/binary-inventory.md` | No - from upstream docs |
| The failure modes in the table above, the 256-thread limit, unpaused writes | Our review of KMRP source (read only, nothing run) | No - code reading only |
| KPM's loader stops at first failure and keeps earlier hooks; gives up after 30 s | KPM source read on 2026-12-12 (`src/KotorPatcher/src/core/patcher.cpp`); KMRP: `docs/audit-2026-12-findings.md` | No - code reading only |
| The four crash guards: addresses, original and replacement bytes, what each fixes | KPM `Patches/TextureBucketSafety` and `Patches/GrassMemorySafety` at commit `760e9239`, kept in `third_party/kpm-patches/` | The original bytes matched in the real Steam game, in memory: `memfix applied 4/4` in the second PC test (2026-12-13). What each fixes: no - from upstream source |
| How a "replace" hook is laid out (jump, no-ops, stub, jump back) | KPM `patcher.cpp` (`ApplyReplaceHook`), read on 2026-12-12; our `native/loader/patches.c` | Unit-tested on the build machine (jump targets, golden bytes, 105 bytes in total); the four stubs went in in the second PC test (`memfix applied 4/4`); without widescreen they went in too early and the start crashed (chapter 3; fixed in 1.0.0-rc.7). In the third PC test they went in at the gate on every start, no crash (seen on the real PC, 2026-12-14) |
| Sites, fixups and groups; the size check as one in-place site; golden bytes for 1920x1080, 1920x1200, 2560x1440 and 3840x2160, the two numbers at every listed size; a size off the list builds nothing | Our own source, `native/loader/patches.c`, `cfg.c`; `native/tests/host_tests.c` (`test_wide`, `test_cfg_numbers`) | Unit-tested; in the second PC test every widescreen start with the graphics fix on crashed in Intel's OpenGL driver 3-4 s in, and a start at 1920x1200 with it off ran (chapter 6). Widescreen then worked at 1920x1080, 1920x1200, 3840x2160 and 2560x1440 (seen on the real PC, 2026-12-14) |
| The installer and the loader hold the same seven sizes | `WidescreenTests.The_installer_and_the_loader_agree_on_the_list_of_sizes` | Unit-tested |
| What hooking libraries do about threads: MinHook and Detours pause them; safetyhook moved away from it; the deadlock on the allocator or loader lock | Their sources and issue trackers; Raymond Chen's articles on Microsoft's developer blog; read 2026-12-12 | No - code and documentation reading only |
| KMRP's applier pauses threads and never recorded a thread found inside a site | KMRP: `src/controller-native/K1KpmApplier.cpp` and its audits, read only | No - code reading only |
| The save-leak fix: frees a copy of a register through the game's `free`, clears nothing; no published ownership analysis | KPM `Patches/SaveGameMemoryLeak` (manifest, hooks, `main.cpp`) and its merge request, read 2026-12-12; KMRP: `docs/audit-2026-12-findings.md` | No - code reading only |
| The diagnostic build is separate and not in the shipped loader | `native/diag/README.md`; `eng/native.ps1` ("the shipped loader has no diagnostic code") | Built and inspected; never run. Not part of a release since 1.0.0 |
| The line-breaker's endless loop, its cause and the place `0x0045A5E0` with 16 original bytes | KMRP: `tools/build_wrap_progress_fix.py`, read only, 2026-12-13; [ADR 0016](../adr/0016-fixes-from-kmrp-research.md) | Up to loader 11, our stub bytes were decoded by hand and fixed in a host test. The 16 original bytes: checked against the real game's code (the crash dumps). Removed in loader 12 |
| The save fix's site `0x005DDE32` (`8B 8B C0 00 00 00`), the buffer in `ESI`, `free` at `0x006FB7B2` | KPM `Patches/SaveGameMemoryLeak`; KMRP's hook table and audit | The six original bytes at the site: checked against the real game's code (the crash dumps). The rest: no - from upstream source and docs. Whether the game frees the buffer itself is still an open question |
| The save fix's two modes, its checks, the cdecl thunk and disarming | Our own source, `native/loader/savefix.c`, `save.c`, `patches.c`; `native/tests/host_tests.c` (`test_savefix`, `test_cdecl_thunk`) | Unit-tested against made-up memory; deliberate faults (no disarm, a wrong original byte, no stack check) seen to fail; passed in the self-test kit's stand-in game on the one PC tested; observe and on in the real game on that PC with 1.1.0-rc.1 (2026-12-16) |
| The crash guard's rule (strikes, skip once, stay off after two, cleared by a good start) | Our own source, `native/loader/guard.c`; `native/tests/host_tests.c` (`test_guard`) | Unit-tested; in the second PC test it counted one crash and kept everything out of the next start, and missed crashes the game's runtime turned into a normal exit. The rule for a close within ten seconds past the gate (since 1.0.0-rc.7): unit-tested and shared contract cases (`tests/contract/guard`); no crash for it to count in the PC tests since |
| `relight install` resets the guard; read-only commands do not | `WidescreenTests.Install_resets_the_crash_guard_and_only_install_does` | Tested on a fake game |
| A page is patched only when executable; each page's own protection is put back (since 1.0.0-rc.7) | Our own source, `native/loader/apply.c` (`write_code`, `group_is_ready`), `patches.c` (`rl_code_settled`, `rl_protect_after`); `native/tests/host_tests.c` | Unit-tested (seen to fail with the old rule); built and inspected; seen on the real PC (2026-12-14, version 1.0.0-rc.8): no crash at start |
| A refused put-back leaves the page writable, never with fewer rights than it had (loader 14; loader 13 fell back to "read and execute", which took write away) | Our own source, `native/loader/patches.c` (`rl_protect_back`), `apply.c` (`write_code`); `native/tests/host_tests.c` (`test_protect_back`); the scenario "code pages that cannot be given their protection back" in `eng/loader-run.ps1` | Unit-tested (seen to fail against loader 13); in the stand-in game in CI, where loader 13 crashed the stand-in (run 50912275709); not yet run on a real PC |
| The loader's wait, re-check, all-or-none, put-back and log lines | Our own source, `native/loader/loader.c`, `apply.c`, `log.c` | Built and inspected; a stand-in game exercises it (`native/testgame/`): its five self-tests passed on the one PC tested (1.0.0-rc.9), the stand-in suite (`eng/loader-run.ps1`) has passed in CI on GitHub's Windows machine since 2026-12-15, with all 54 scenarios of loader 12 on 2026-12-17 and all 59 of loader 13 on 2026-12-18. The loader itself ran in the real game in every PC test since the second (`gate reached`, `memfix applied 4/4`) |
| Our four sites share no byte or page with the graphics fix's 28 | `native/tests/host_tests.c`, from the site list in `third_party/k1dc/MANIFEST.json` | Unit-tested |
| Upstream's two patches list only the GOG and CD builds; KMRP applies copies on Steam; the save-leak fix's ownership analysis was not redone | KPM patch manifests; KMRP: `docs/kpm-edition.md` (section 5), `src/controller-native/kotor1.hooks.toml`, `docs/audit-2026-12-findings.md` | No - from upstream docs |
| The graphics fix writes its sites without pausing threads | Its import list (no `SuspendThread`), read with `llvm-readobj`; its source | No - code reading only |
| "Nothing was built, run, or tried in the game" for most recent fixes | KMRP: `docs/audit-2026-12-findings.md`, `docs/crash-audit-2026-12.md` | No - upstream says untested |
| Fail whole and loud; kill switch | Our own source, `native/loader/loader.c` | Built and inspected; the loader ran in the real game in the second PC test |

Previous: [4. Getting code into the game](04-getting-code-into-the-game.md) |
Next: [6. Why it looks wrong on Intel](06-why-it-looks-wrong-on-intel.md)
