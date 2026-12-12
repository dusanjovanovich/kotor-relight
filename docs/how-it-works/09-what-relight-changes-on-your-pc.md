# 9. What Relight changes on your PC

Status: written 2026-12-12 (M1). Today Relight changes nothing: its commands only read. The install,
uninstall and restore described below are **planned for M2 and do not exist yet**. This chapter will be
updated when they are built, and again when M3 and M4 add files.

A mod should be able to say exactly what it puts on your computer and how to take it away again. This
chapter is that list, first for the tool as it is now, then for the install that is planned.

## What the M1 commands do today

M1 has four commands: `relight` (a start screen), `relight status`, `relight doctor` and `relight about`,
with the options `--game-dir`, `--json` and `--no-color`. All of them are read-only.

Two terms first. The **registry** is Windows' own database of settings. **HKCU** (`HKEY_CURRENT_USER`) is
the part that belongs to your user account; **HKLM** (`HKEY_LOCAL_MACHINE`) is the part shared by the whole
computer, which only an administrator may change.

| What is read | Where | Why |
|--------------|-------|-----|
| Steam's folder | registry value `SteamPath` under `HKCU\Software\Valve\Steam` | to find Steam |
| Steam's library files | `steamapps\libraryfolders.vdf` and `steamapps\appmanifest_<id>.acf` | to find the game folder (skipped when you give `--game-dir`) |
| The game folder | `swkotor.exe` (size and SHA-256 fingerprint, chapter 2); whether files of known mods are present | which build this is; what else is installed |
| `swkotor.ini` | the game folder | to show the current screen and graphics settings |
| One compatibility value | `HKCU\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`, the value named after the full path of `swkotor.exe` | to warn if an old-Windows compatibility mode is set |
| The list of running programs | Windows | to see whether the game is running |

The only thing M1 writes is its own log: one text file per day, `relight-<date>.log`, in
`%LOCALAPPDATA%\Relight\logs`. (`%LOCALAPPDATA%` is your account's folder for program data, usually
`C:\Users\<you>\AppData\Local`.) If the log cannot be written, the command carries on without it.

```
   relight status / relight doctor                                   (M1, exists)

   HKCU\Software\Valve\Steam ───────────┐
   Steam library files ─────────────────┤
   game folder: swkotor.exe, mod files ─┤ read only     ┌──────────┐      report on screen
   swkotor.ini ─────────────────────────┼──────────────►│ relight  │ ───► (or --json)
   HKCU ...\AppCompatFlags\Layers ──────┤               └────┬─────┘
   running programs ────────────────────┘                    │ the only write
                                                             ▼
                                              %LOCALAPPDATA%\Relight\logs\relight-<date>.log
```

## What install will touch (planned for M2, not implemented)

| Place | Item | Change | Undone by restore |
|-------|------|--------|-------------------|
| Game folder | `binkw32.dll` | replaced by the proxy (chapter 4) | the original is put back |
| Game folder | `binkw32Hooked.dll` | new name of the game's original `binkw32.dll`; nothing is deleted | renamed back |
| Game folder | the patcher DLL (`KotorPatcher.dll` in upstream's loader) | added | removed |
| Game folder | `patch_config.toml` | added: which exe build, which patches, their hook tables | removed |
| Game folder | `patches\*.dll` | added. M2: Synchro's graphics fix, unmodified (chapter 6) | removed |
| Game folder | a small config file for Relight (file name not fixed yet) | added: holds the kill switch, below | removed |
| `swkotor.ini` | `Width`, `Height`, `RefreshRate`, `V-Sync` | set for your screen | old values written back |
| `swkotor.ini` | graphics keys such as `Grass`, `Soft Shadows`, `Frame Buffer` | turned on where the fix makes them work; the exact list is not decided | old values written back |
| Registry, HKCU | the `AppCompatFlags\Layers` value for `swkotor.exe` | the word `HIGHDPIAWARE` added, so Windows does not scale the picture a second time (chapter 3) | the earlier value, or no value, put back |
| `%LOCALAPPDATA%\Relight` | backups, the journal, logs | created | kept until you delete them |

Backups and the journal live outside the game folder on purpose. Steam owns the game folder and may replace
or remove files in it. It does not look in `%LOCALAPPDATA%\Relight`, so the record of what was changed
survives a Steam repair or a reinstall of the game.

M3 and M4 will add items (our own DLL in `patches\`, and the font set). Each will get a row here.

## What Relight never touches

| Never | Detail |
|-------|--------|
| `swkotor.exe` on disk | read and fingerprinted, never written, replaced or renamed (chapters 1 and 3) |
| System folders | nothing in `C:\Windows` or `Program Files` outside the game folder |
| HKLM | no computer-wide registry setting; only the one HKCU value above |
| Administrator rights | never asked for. If a step would need them, Relight stops |
| The network | no download, no update check, no reporting; the tool has no network code |
| Antivirus settings | no exclusions added, and none asked of you (chapter 4) |
| Save games | never changed. The only planned contact is copying them into a backup before the first install |
| Other mods' files | reported by `relight doctor`, never altered or removed |

## Plan, show, confirm, apply

Install will not start changing things as it goes. It first works out the complete list of changes (the
**plan**), shows it, and waits for a yes.

```
   relight install                                                   (planned for M2)
        │
        ▼
   1. inspect   the same read-only checks as `relight doctor`
        │       unknown exe, game running, conflicting mod found ───► stop, change nothing
        ▼
   2. plan      the full list: every file, ini key and registry value, with old and new state
        ▼
   3. show      print the plan
        ▼
   4. confirm   you answer yes ── anything else ──► stop, change nothing
        ▼
   5. apply     for each step: back up, write the journal entry, make the change, check the result
        │       a step fails ──► undo the steps already made, in reverse order
        ▼
   6. report    what was changed, and how to undo it
```

A `--dry-run` option is planned that stops after step 3. Nothing is written before step 5.

## The journal and restore

A **journal** is a list, kept in a file, of every change that was made, in the order it was made. Each
entry records what the thing looked like before and after, as fingerprints (SHA-256, chapter 2), and where
the backup copy is. The entry is written before the change, so a crash in the middle still leaves a record.

```
   install writes, in order                         restore reads the same list backwards

   journal (in %LOCALAPPDATA%\Relight)
   ┌───┬────────────────────────────┬──────────┬──────────┐
   │ # │ change                     │ before   │ after    │
   ├───┼────────────────────────────┼──────────┼──────────┤
   │ 1 │ rename binkw32.dll         │ hash A   │ hash A   │ ◄── undone last
   │ 2 │ add proxy as binkw32.dll   │ (none)   │ hash B   │
   │ 3 │ add patcher, config, patch │ (none)   │ hash C.. │
   │ 4 │ swkotor.ini Width          │ 800      │ 1920     │
   │ 5 │ HKCU Layers value          │ (none)   │ HIGHDPI..│ ◄── undone first
   └───┴────────────────────────────┴──────────┴──────────┘

   for each entry, from the last to the first, restore looks at the thing as it is now:

      now == "after"   ──► put "before" back            (the normal case)
      now == "before"  ──► already undone; skip         (for example, Steam did it)
      now == neither   ──► state unknown: stop, change nothing more, say which item and why
```

The third case is the important one. If a file is neither what Relight wrote nor what was there before,
someone else changed it, and Relight cannot know what is right. It refuses to guess. It names the item and
leaves the decision to you.

## What Steam's "Verify integrity of game files" does to an install

Steam's repair (chapter 3) compares the game folder with Steam's own list and puts its own files back.

| Item | After a Steam verify | Result |
|------|----------------------|--------|
| `binkw32.dll` | Steam's original again; the proxy is gone | the mod is switched off; the game runs unmodified |
| `binkw32Hooked.dll` | still there, now a duplicate of the original | harmless; restore removes it |
| Patcher DLL, `patch_config.toml`, `patches\`, config file | still there, but nothing loads them | harmless leftovers |
| `swkotor.ini` | not established | - |
| The HKCU value, and everything in `%LOCALAPPDATA%\Relight` | expected to be untouched (Steam does not manage them); not tested | - |

`relight status` will compare the folder with the journal. If the journal says "installed" and `binkw32.dll`
has the original's fingerprint again, it will report **reverted by Steam**, and offer two ways on: install
again, or restore to clear the leftovers. (Planned for M2. Upstream describes this behaviour from Steam's
design and says it has not run it.)

## Planned fail-safe behaviours

| Behaviour | What it means | Planned for |
|-----------|---------------|-------------|
| Nothing applied if any original byte differs | Inside the game, every patch site is checked first. One mismatch and no site is written; the game runs unmodified and the log says why (chapter 5). | M2, M3 |
| Crash-loop guard | A marker is left at game start and cleared after a healthy run. If it is still there at the next start, the mod stays off for that start and `relight status` explains (chapter 5). | M3, tuned in M5 |
| Kill switch | One setting in Relight's config file (`enabled=0`) turns the whole mod off without uninstalling anything. | not fixed yet (M2 or M3) |
| Refuse the unknown | Unknown exe, unknown file state, a conflicting mod, or the game running: Relight stops before changing anything. | M2 |

## How we know

| Fact | Source | Checked by us? |
|------|--------|----------------|
| What the M1 commands read, and that the log is their only write | Relight source: `src/Relight.Core/Games/GameLocator.cs`, `GameInspector.cs`, `src/Relight.Infrastructure/FileLog.cs` | Our own code, read; not yet run on a Windows PC |
| Files an installer of this kind places (proxy, renamed original, patcher, `patch_config.toml`, `patches\`) | KMRP: `docs/kpm-edition.md` (section 1a, "What KMRP's installer writes"); our architecture report | No - from upstream docs |
| `swkotor.ini` keys an install sets | Our architecture report (reading of KMRP's installer) | No - from upstream docs |
| Which graphics keys Relight will set | not established (to be decided in M2) | - |
| The compatibility value: HKCU, key path, value named after the exe path, token `HIGHDPIAWARE`, no administrator rights needed | KMRP: `docs/windows-dpi-scaling.md` ("Installed setting") | No - from upstream docs |
| Verify integrity restores `binkw32.dll` and leaves `binkw32Hooked.dll` as a duplicate | KMRP: `docs/kpm-edition.md` (section 1a) | No - upstream says untested ("not verified: Steam's verify integrity") |
| What a Steam verify does to `swkotor.ini`, the HKCU value and `%LOCALAPPDATA%` | not established | - |
| Byte guard: all sites checked before any write | KMRP: `docs/kpm-edition.md` (section 4); our bug hunt | No - code reading only |
| Inventory, plan-show-confirm-apply, journal and restore, "reverted by Steam", crash-loop guard, kill switch | Relight plan | Not built yet |
| Name of Relight's config file | not established | - |

Previous: [8. How the game was reverse engineered](08-how-the-game-was-reverse-engineered.md) |
Back to the [series overview](README.md)
