# Diagnostic build: the save-leak question

This is **not** part of Relight as it is installed, and the save-leak fix it asks about is not in
version 1. It is a one-off tool for someone who wants to help answer one question. Like the
rest of Relight's native code it has, as of 2026-12-13, never been run.

## The question

KotOR Patch Manager has a fix for a memory leak when the game saves: it frees a buffer inside the
game's `CERFFile::WriteResource`. Nobody has published who owns that buffer. If something else
still uses or frees it, the fix would corrupt memory exactly while a save is being written, so
Relight does not ship it. To decide with evidence, someone has to read that function, the game's
two "free" routines, and the code around each place that calls the function. That code only
exists, unwrapped, inside the running game.

## What this build does

It is Relight's loader with one extra step: once the game's code is unwrapped it writes those
pieces of code (about 10 KB), as text, to `relight\diag-saveleak.txt` in the game folder.
Nothing else is different. It does not change the game any more than the normal loader does.

## How to use it

1. Relight must be installed (`relight install`).
2. Copy `binkw32.dll` from this folder over the one in the game folder.
3. Start the game from Steam, wait for the main menu, quit.
4. Send `relight\diag-saveleak.txt` from the game folder: attach it to an issue at
   https://github.com/OWNER/kotor-relight/issues/new/choose , or send it together with the zip
   that `relight report` makes. The file is not put into that zip by itself.
5. Run `relight install` again: it puts the normal loader back. (`relight verify` will say the
   install is not as recorded until you do.) Delete `relight\diag-saveleak.txt`.

The file contains a small excerpt of the game's own code. It is for analysis only and is never
added to Relight's repository.

## What happens next

If the code shows the buffer is used or freed again later, the fix is dropped for good. If it
looks safe, the next step is a test build with the fix, run through many saves with Windows'
page-heap checking on, before it would ever ship.
