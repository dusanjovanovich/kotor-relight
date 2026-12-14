# Diagnostic build: the save-leak question

This is **not** part of Relight as it is installed, and since version 1.0.0 it is not part of a
release either (up to 1.0.0-rc.9 it was a third zip, `relight-diag-saveleak`). The source stays
here, dormant: `eng/native.ps1` compiles it in every gate and checks that the shipped loader does
not contain it. It is a one-off tool for one question. The normal loader's save fix in `observe`
mode (`relight install --save-fix observe`) writes the core of the same evidence to
`relight\relight.log` itself (docs/adr/0016), so this build is needed only if the developer wants
more after reading that log. This diagnostic build has never been run, on any machine.

## The question

KotOR Patch Manager has a fix for a memory leak when the game saves: it frees a buffer inside the
game's `CERFFile::WriteResource`. Nobody has published who owns that buffer. If something else
still uses or frees it, the fix would corrupt memory exactly while a save is being written.
Relight's own save fix is therefore off by default, and its `on` mode is not recommended until
the evidence has been read (open question 12). To decide, someone has to read that function, the
game's two "free" routines, and the code around each place that calls the function. That code
only exists, unwrapped, inside the running game.

## What this build does

It is Relight's loader with one extra step: once the game's code is unwrapped it writes those
pieces of code (about 10 KB, more than observe mode logs: the code around every caller), as text,
to `relight\diag-saveleak.txt` in the game folder.
Nothing else is different. It does not change the game any more than the normal loader does.

## How to use it

1. Relight must be installed (`relight install`).
2. Build it from source: `pwsh eng/native.ps1` writes `native/build/x86-clang/diag/binkw32.dll`. Copy that
   file over the `binkw32.dll` in the game folder.
3. Start the game from Steam, wait for the main menu, quit.
4. Send `relight\diag-saveleak.txt` from the game folder: attach it to an issue at
   https://github.com/dusanjovanovich/kotor-relight/issues/new/choose , or send it together with the zip
   that `relight report` makes. The file is not put into that zip by itself.
5. Run `relight install` again: it puts the normal loader back. (`relight verify` will say the
   install is not as recorded until you do.) Delete `relight\diag-saveleak.txt`.

The file contains a small excerpt of the game's own code. It is for analysis only and is never
added to Relight's repository.

## What happens next

If the code shows the buffer is used or freed again later, the save fix's `on` mode is taken out
for good. If it looks safe, `on` is tried through many saves, first on the owner's PC
(docs/testing.md, the saving routine), before it is ever recommended.
