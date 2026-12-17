# 1. How an old PC game is modded

Status: written 2026-12-12, brought up to date for version 1.0.0. Describes how this kind of modding works in
general. Relight's own parts are built, and have been tried on one real PC. In the second test on a real Windows
PC (version 1.0.0-rc.5) Relight's loader ran inside the game, but every start with its changes applied crashed.
The crash dumps showed two causes, one Relight's own (chapter 3) and one in Intel's graphics driver (chapter 6);
fixes for both are in 1.0.0-rc.7 and 1.0.0-rc.8, and in the third test (version 1.0.0-rc.8, 2026-12-14) no start
crashed (seen on the real PC, 2026-12-14;
[known issues](../known-issues.md#the-game-crashes-with-relights-changes-applied-intel-arc)).

Star Wars: Knights of the Old Republic (KOTOR) came out for Windows in 2003. Nobody outside the original
studio has its source code. Every mod for it works by changing what the finished program reads or does. This
chapter explains the parts of the game and the four ways the community changes them.

## Two worlds: files on disk and the running process

A game exists in two forms.

**On disk** it is a folder of files. They do nothing by themselves.

**In memory** it is a **process**: Windows has copied the program into the computer's working memory (RAM)
and is running it. Windows builds the process fresh each time you press Play, and throws it away when you
quit.

The difference matters for everything that follows. A change to a file lasts until someone changes the file
back. A change to a running process lasts only until the game closes; the files on disk are never touched.

```
            ON DISK (permanent)                           IN MEMORY (only while the game runs)
 ┌──────────────────────────────────────┐          ┌──────────────────────────────────────────────┐
 │ <Steam>\steamapps\common\swkotor\    │          │  process "swkotor.exe"                       │
 │                                      │  Play    │                                              │
 │   swkotor.exe      the program       │ ───────► │   copy of swkotor.exe   (code + data)        │
 │   binkw32.dll      video library     │ Windows  │   copy of binkw32.dll                        │
 │   swkotor.ini      settings          │  loads   │   copies of Windows' own DLLs                │
 │   *.bif *.erf ...  art, levels, text │          │   memory the game asks for while running     │
 │   Override\        loose replacements│          │     (textures, levels, save data ...)        │
 │   saves\           your save games   │          │                                              │
 └──────────────────────────────────────┘          └──────────────────────────────────────────────┘
        changes here stay                                  changes here vanish when the game exits
```

## The parts of the game

| Part | What it is | Example in KOTOR |
|------|------------|------------------|
| **exe** (executable) | The program itself: machine code for the processor plus some built-in data. Windows starts a game by loading its exe. | `swkotor.exe` |
| **DLL** (dynamic-link library) | A file of the same format as an exe, but it cannot be started alone. It holds functions that an exe calls. The exe names the DLLs it needs, and Windows loads them with it. | `binkw32.dll` (plays the video clips), plus many DLLs that belong to Windows |
| **Data files** | Everything that is not code: 3D models, textures, sounds, level layouts, dialogue, menu layouts. Packed into archive files. | menu layouts are **GUI files** (`.gui`), 85 of them |
| **Config file** | A text file of settings the game reads at start. | `swkotor.ini`, with keys such as `Width`, `Height`, `Grass` |
| **Saves** | Your progress. Mods should never need to touch these. | the `saves` folder |

The exe is the part that decides how everything else is used. The data files say what a menu contains; the
exe decides where on the screen it is drawn. The config file asks for 1920x1080; the exe decides whether
that request is accepted. That is why the hard problems in this project are all about the exe.

## The four kinds of mod

### 1. Config change

Edit `swkotor.ini`. Safe, trivial to undo, and limited to what the exe is willing to do. Example: `Grass=0`
turns the grass off. Example of the limit: the unmodified exe accepts only five screen sizes, all of the old
4:3 kind (one is 5:4), and falls back to 800x600 for anything else (chapter 7). No setting changes that.

### 2. Data override

Put a replacement data file where the game looks first. KOTOR has a folder named `Override` for this: a file
placed there wins over the file of the same name inside the game's archives. This is how most KOTOR mods
work (new textures, changed dialogue, bug fixes for quests). It changes what the game shows, not how the
program behaves.

### 3. Exe patch on disk

Open `swkotor.exe` as a file and overwrite some of its bytes: a number here, an instruction there. This
changes the program's behaviour permanently. It was the standard way to get widescreen in KOTOR for many
years (the tools UniWS and High Resolution Menus, chapter 7).

It has two problems. The file you run is no longer the one the publisher shipped, so nothing can vouch for
it. And on Steam it does not work at all: Steam's copy of the exe is wrapped in a protection layer that
refuses to start a changed file (chapter 3).

### 4. In-memory patch through an injected DLL

Leave the exe file alone. Get a small DLL of our own loaded into the game's process when it starts
(chapter 4), and let that DLL change the copy of the program in memory (chapter 5). The same bytes are
changed as in an on-disk patch, but only in the running process, and again at every start.

```
  kind 3: patch on disk                            kind 4: patch in memory

  swkotor.exe (file)                               swkotor.exe (file)       our.dll (file)
  ┌──────────────────┐                             ┌──────────────────┐     ┌──────────┐
  │ ... 20 03 ...    │  edited once,               │ ... 20 03 ...    │     │ patcher  │
  │      ▼           │  stays edited               │   never edited   │     └────┬─────┘
  │ ... 80 07 ...    │                             └────────┬─────────┘          │
  └────────┬─────────┘                                      │ loaded             │ loaded too
           │ loaded                                         ▼                    ▼
           ▼                                       ┌──────────────────────────────────┐
  ┌──────────────────┐                             │ process                          │
  │ process          │                             │  ... 20 03 ...  ◄── our.dll      │
  │ ... 80 07 ...    │                             │        ▼            rewrites it  │
  └──────────────────┘                             │  ... 80 07 ...      at each start│
                                                   └──────────────────────────────────┘
```

(`20 03` is the number 800 and `80 07` is the number 1920, written the way the processor stores them.
Chapter 5 explains.)

## Comparison

| | 1. Config change | 2. Data override | 3. Exe patch on disk | 4. In-memory patch |
|---|---|---|---|---|
| What is changed | `swkotor.ini` | files in `Override` | bytes of `swkotor.exe` | the program's copy in memory |
| Can change program behaviour | no | no | yes | yes |
| Game files altered | one text file | none (files added) | the exe itself | none (files added, one renamed) |
| Works with the Steam exe | yes | yes | no (chapter 3) | yes |
| Undo | restore the text file | delete the files | restore a backup of the exe | remove the added files |
| Survives Steam "Verify integrity" | not established | not established | no (Steam restores its exe) | no (Steam puts the renamed file back, chapter 9) |
| Main risk | a bad value | a bad or conflicting file | a wrong byte in a file you keep | a wrong byte in a running program; timing (chapter 3) |
| Looks suspicious to antivirus | no | no | sometimes | sometimes (chapter 4) |

## Where Relight sits

Relight is mainly kind 4, with a little of kind 1:

- **Kind 4** for everything that needs new behaviour: the graphics fix for modern Intel and AMD chips
  and the memory-safety fixes (since 0.1.0), widescreen for the engine (since 0.2.0), an experimental
  scaler for full-screen menus and their text (0.3.0, retired for 1.0, removed in 1.1.0) and the HUD pinned
  to the screen's edges (since 1.0.0-rc.9). In the second test on a real PC (2026-12-13)
  the loader ran in the game, but every start with Relight's changes applied crashed, with widescreen and
  without (the causes, found in the crash dumps, are in chapters 3 and 6). With the fixes of 1.0.0-rc.7 and
  1.0.0-rc.8, the third test (2026-12-14) ran without a crash, and the fourth (1.0.0-rc.9, the same day)
  showed the HUD pinned at three sizes.
- **Kind 1** for the few settings that go with them, such as the screen size in `swkotor.ini`.
- **No kind 3.** Relight will never write to `swkotor.exe` on disk.
- **Kind 2 is avoided where possible.** The upstream project KMRP showed that menus can be laid out at run
  time from the game's own GUI files, so no replacement menu files need to be placed in `Override`
  (chapter 7). Version 1 places no files in `Override` at all; a set of high-resolution fonts was
  considered and left out.

## Why in memory

1. **It is the only way on Steam.** Steam's exe refuses to start if a single byte of the file differs
   (chapter 3). The community's older answer was to swap in a different exe; Relight does not (chapter 3
   explains why).
2. **The publisher's file stays the publisher's file.** Anyone can hash `swkotor.exe` and see that it is
   untouched. Steam's own repair function keeps working.
3. **Undo is small.** Remove a few files and rename one back. Nothing inside a binary has to be reversed.
4. **Every start is a fresh check.** An in-memory patcher sees the real bytes before it writes, each time.
   If they are not what it expects, it can do nothing and let the game run unchanged (chapter 5).

The costs are real too, and later chapters cover them: code must be got into the process (chapter 4), it must
change running code without breaking it (chapter 5), and on Steam it must do so at the right moment
(chapter 3).

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| The game's exe is `swkotor.exe`; it loads `binkw32.dll` for video | KMRP: `docs/kpm-edition.md` (section 1a), `src/kpm-runtime/README.md` | No - from upstream docs |
| Settings are in `swkotor.ini` beside the exe, with keys such as `Width`, `Height`, `Grass` | Research archive (Part 1, finding 12; from community sources); KMRP: `reverse-engineering/resolution-switch.md` | No - from upstream docs |
| The game has 85 `.gui` menu layout files | KMRP: `docs/live-adaptive-layout.md` (coverage inventory) | No - from upstream docs |
| The unmodified exe accepts only five 4:3 sizes and falls back to 800x600 | KMRP: `reverse-engineering/resolution-switch.md` (section 9) | No - from upstream docs |
| A file in `Override` replaces the same-named game file | KMRP: `docs/live-adaptive-layout.md` (opening section) | No - from upstream docs |
| UniWS and High Resolution Menus patch the exe on disk | Research archive (finding F2; WSGF, DeadlyStream file 1159) | No - from upstream docs |
| The Steam exe refuses to start when changed on disk | KMRP: `docs/kpm-edition.md` (section 8) | No - from upstream docs |
| KMRP moved from on-disk patching to in-memory patching on 2026-09-28/29 | KMRP: `reverse-engineering/exe-patching.md` (note of 2026-10-08), `CHANGELOG.md` | No - from upstream docs |
| Relight never writes the exe and uses in-memory patches | Relight source: `native/loader/` (chapters 4 and 5) | Built; the loader ran in the real game in every PC test since the second, and its changes worked there from the third on (seen on the real PC, 2026-12-14) |

Next: [2. Inside swkotor.exe](02-inside-swkotor-exe.md)
