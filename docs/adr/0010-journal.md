# 0010: Changes are journalled; state is read from the disk, never remembered

Status: accepted (2026-12-12)

## Context

Version 0.1.0 is the first version that changes a PC. KMRP's history shows what goes wrong in an installer:
a record written after the change (a kill in between left files nobody owned), a backup stored
before its fingerprint (a kill left a backup that blocked every later install), a rollback that
stopped at its first failed step, whole-file restores that wiped the player's later settings, and
a status that trusted its own record after Steam had put the game's files back.

## Decision

- One journal per game folder, in `%LOCALAPPDATA%\Relight\games\<id>\journal.json`, with the
  backups beside it. Steam's file check cannot reach them there.
- The journal lists every change with its **before** and **after**. It is written in full
  **before** the first change. Its phase is `installing`, `installed` or `removing`.
- Progress is not stored. Whether a step is done is found by comparing the disk with the step's
  before and after. So a run cut off at any instant can be read, finished or undone by the next run.
- Files are written to a fixed temporary name, flushed to the disk, read back, then swapped in.
- The loader replaces `binkw32.dll` **last**; removal puts the game's file back **first**. At every
  instant `binkw32.dll` is the game's own file, or it is the loader with the game's file beside it.
- Undo steps are independent. A file is removed only if it is still exactly what Relight wrote; a
  setting is put back only if it still has Relight's value; the compatibility word is removed only
  if Relight added it. What cannot be put back is listed, the journal is kept, and the exit code is 4.
- Installing over an existing journal (repair, update) keeps the original "before" values, never
  overwrites a backup, and records the fingerprint the earlier install wrote, so a file caught
  between two versions is still known to be Relight's. A failed update leaves the earlier install
  in place; only a failed first install is rolled back.
- A journal is a file and may be damaged or edited. It is believed only if it is about this game
  folder and names nothing but the five files Relight installs, the game's ini file and the exe's
  compatibility value. Anything else makes the install "damaged" and nothing is touched.
  (Since 1.0.0-rc.3, 2026-12-13: also an empty entry, a fingerprint that is not SHA-256, an ini change outside
  the ini file or with a line break, `]` or `=` in its names. The record holds the fingerprint of
  the ini backup, and `restore` puts back only a backup that has it.)

## Consequences

`ChangeTests` crashes the engine at every checkpoint of install and of removal and demands a
byte-identical PC afterwards; `RealDiskTests` repeats that on a real folder. The journal format
has a version; a tool refuses a journal newer than it knows. Adopting a game folder that was moved
is not supported: Relight then sees files without a record and offers to remove them.
