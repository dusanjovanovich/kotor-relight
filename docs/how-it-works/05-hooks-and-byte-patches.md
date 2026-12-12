# 5. Hooks and byte patches

Status: written 2026-12-12 (M1). The byte values and addresses are upstream's, quoted to teach the method.
Relight's own patcher is planned for M2 (loader) and M3 (our DLL). None of it exists yet.

Chapter 4 got our code into the game's process. This chapter explains what that code then does to the
game's code, and the rules that keep it from breaking the game.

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
are standard practice. Upstream's applier follows them, and our read-only review of that code found this
part sound.

| # | Rule | Why |
|---|------|-----|
| 1 | **Verify every original byte before writing anything.** Each patch site lists the exact bytes it expects. | The address is only right for one build of the game. If the bytes differ, this is another build, another mod already changed the place, or (on Steam) the code is not decrypted yet. Writing anyway corrupts the program. |
| 2 | **All or nothing.** Check all sites first; write only if every check passed. | A half-patched game is worse than an unpatched one. Example: the screen is switched to 4K but the menu code still centres for 640x480. |
| 3 | **Suspend the game's other threads while writing.** A thread is one of several lines of execution inside the process. | Another thread could be running the very bytes we are replacing, and would execute half old, half new. Upstream also retries if a thread is stopped inside a site. |
| 4 | **Change page protection, then restore it.** Windows marks code memory "read and execute, not write". The patcher asks for write access, writes, and puts the old protection back. | Leaving code writable weakens the process and is a pattern security tools flag. |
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

Rule 1 is also what makes the Steam wait possible (chapter 3): the loader keeps checking until the bytes
at its sites become the expected ones, which is the moment the code has been decrypted.

## How a hook table expresses this

Upstream's loader (KPM) does not have hooks written into its code. Each patch ships a table in a plain-text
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
| `skip_original_bytes` | Whether the stolen instructions are dropped or still run after our function (our reading of the name; to be confirmed in M2's review of the loader) |
| `exclude_from_restore` | The loader saves the processor's registers before calling us and restores them after. Registers named here are left as our function set them, for example when a hook must hand a value back in `eax` |
| `parameters` | Where the loader finds each argument for our function (a register, or a place on the stack) |

The advantage of a table: every change to the game is listed in one readable file, with the bytes it
expects. Tools can check tables against each other. Upstream did this for Synchro's graphics fix (28 sites)
against KMRP's own changes and found no site in common.

KMRP adds a second mechanism beside the table, the "engine recipe": 92 guarded byte runs (855 bytes) plus a
small block of generated machine code, applied by its own applier under rules 1 to 6. Relight plans to reuse
that recipe in M3 and to apply it under the same rules.

## Failure modes found in upstream, and what Relight intends

Our bug hunt read upstream's code without running it. It found no confirmed crash on the normal path of the
code we would keep. The real problems were all about what happens when something does not go to plan.

| Finding | What can happen | Relight's intent |
|---------|-----------------|------------------|
| The loader stops at the first hook that fails and keeps the earlier ones | A partly patched game. Later patches silently missing. | Fail whole: one check over everything, then apply everything or nothing (M2/M3). |
| After 30 s of waiting on Steam the loader gives up without telling anyone | Game runs unpatched; the player sees wrong graphics and no reason | Fail loud: a log line that `relight status` reads and explains (M2). |
| The engine is patched for a high resolution before the menu files for it are known to be ready; later failures are swallowed (A1) | 640x480 menus on a 4K picture for the whole session, one log line | Order the steps so nothing is switched until everything it depends on is ready (M3/M4). |
| Start-up steps assume they run before the game reads its settings; on Steam they may not (A5) | Widescreen size rejected; graphics fix misses renderer set-up | The Steam start-up race is M3's main design problem (chapter 3). |
| A helper routine calls `exit(1)` on an error (A3) | The whole game closes silently | No code path in our DLL may end the process. |
| The applier pauses at most 256 threads; some small writes are made without pausing | Rare timing faults | Pause all threads for every write. |
| Some features rely on several hooks all being present | Wrong behaviour if one is missing | Group hooks that depend on each other; a group applies together or not at all. |

Two further guards are planned on top:

- **Crash-loop guard** (M3, tuned in M5). The DLL leaves a marker when the game starts and clears it after
  the game has run healthily for a while. If the marker is still there at the next start, the last run died
  early. The DLL then stays switched off, the game runs unmodified, and `relight status` explains. This
  stops a bad patch from making the game unstartable.
- **Kill switch.** One setting (`enabled=0`) turns the whole mod off without uninstalling it.

M2 also brings in the memory-safety patches: fixes at five sites for known crashes and a memory leak in the
game itself (bad texture and grass data, save-game memory). They come from KPM's patches Texture Bucket
Safety, Grass Memory Safety and Save Game Memory Leak (MIT), which do not accept the Steam exe on their own;
KMRP carries copies for that reason and Relight plans to do the same. Upstream's own audit says that for
most of its recent fixes "nothing was built, run, or tried in the game", so these too will be byte-guarded
and treated as unproven until tested.

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| Validator bytes `3D 20 03 00 00 75 12 81 7C 24 08 58 02 00 00` at `0x005F0C64` | UniWS `patches.ini` and KMRP `testing/reference/ResolutionPatch.cs` via research archive (F2); KMRP: `docs/windows-engine-source.md` | Synthetic file only (our script matched and rewrote these bytes in a stand-in file, never a real exe) |
| Byte values for 1920, 1080 (`80 07`, `38 04`) | Arithmetic; research archive (F2) | Synthetic file only |
| Sites `0x0040AA65`, `0x005F92A8`, `0x00740968` and their bytes | KMRP: `docs/windows-engine-source.md`, `docs/third-party-driver-compat.md` (section 2) | No - from upstream docs |
| Detour at `0x004057AC`: original `8B 4E 48 8B 01 3B D8`, replaced by `E9 4F 18 47 00 90 90`; the disassembly | KMRP: `docs/windows-engine-source.md` (run table), `reverse-engineering/movies.md` | No - from upstream docs |
| What the code behind that jump contains in detail | KMRP: `reverse-engineering/movies.md` ("Aspect fit"); not read in full by us | No - from upstream docs |
| Hook entry format and the six-byte example at `0x0041A9D0` | KMRP: `src/controller-native/kotor1.hooks.toml` | No - from upstream docs |
| Loader rules: detours need 5 or more stolen bytes, one hook per address, registers restored except those listed | KMRP: `docs/kpm-edition.md` (sections 5 and 9) | No - from upstream docs |
| Applier: all bytes verified before any write, threads paused, rollback, protection restored, cache flushed | KMRP: `docs/kpm-edition.md` (section 4); our bug hunt, "checked and sound" list, of `src/controller-native/K1KpmApplier.cpp` | No - code reading only |
| Stolen bytes are whole instructions in upstream's hook tables | Our bug hunt ("checked and sound") | No - code reading only; not checked against a real exe (none was available) |
| K1DC's 28 sites share no byte with KMRP's | KMRP: `docs/third-party-driver-compat.md` (section 4) | No - from upstream docs |
| Engine recipe: 92 guarded runs, 855 bytes | KMRP: `docs/windows-engine-source.md`, `reverse-engineering/binary-inventory.md` | No - from upstream docs |
| Failure modes A1, A3, A5, the 256-thread limit, unpaused writes | Our bug hunt of KMRP source (read only, nothing run) | No - code reading only |
| Loader stops at first failure; gives up after 30 s | KMRP: `docs/kpm-edition.md` (section 1a), `docs/audit-2026-12-findings.md` | No - from upstream docs |
| Memory-safety patches, five sites, why KMRP carries them | KMRP: `docs/kpm-edition.md` (section 5) | No - from upstream docs |
| "Nothing was built, run, or tried in the game" for most recent fixes | KMRP: `docs/audit-2026-12-findings.md`, `docs/crash-audit-2026-12.md` | No - upstream says untested |
| Fail whole and loud, crash-loop guard, kill switch | Relight plan | Not built yet |

Previous: [4. Getting code into the game](04-getting-code-into-the-game.md) |
Next: [6. Why it looks wrong on Intel](06-why-it-looks-wrong-on-intel.md)
