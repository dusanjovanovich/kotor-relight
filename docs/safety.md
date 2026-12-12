# Safety

Relight changes how another program runs on someone's daily PC. This page says what could go
wrong, what the design does about it, and what enforces each rule. Rules marked "from M2" are
decided now and implemented with the first commands that change anything.

## What could go wrong

| Risk | Example | Answer |
|---|---|---|
| The game is damaged | A patch written over the wrong bytes; a half-finished install | Refuse on unknown state; journal; all-or-nothing |
| The damage cannot be undone | Original files overwritten without a copy | Backups outside the game folder; `restore` replays the journal backwards |
| The user's Windows is affected | A machine-wide setting changed; admin rights used | Per-user only; no administrator rights, ever |
| The tool is mistaken for malware | Packed exe, DLL injection, network calls | Plain unpacked exe, source in the open, no network, provenance for every release |
| The tool *is* a supply-chain risk | A dependency or bundled binary is swapped | Locked dependencies, pinned fingerprints, builds from tagged source in public |
| Saves are lost | A crash loop after a bad patch corrupts a save | Saves are backed up before the first install; crash-loop guard |

## The rules

### 1. Refuse on unknown state

The game's exe is identified by its SHA-256 fingerprint against a list built into the tool
(`src/Relight.Core/Profiles/kotor1-steam.json`). There is no option, file or environment variable
that adds to that list. An exe that is not on it is "unknown", and Relight will not change that
game. Inside the game (from M3) every patch first compares the bytes it is about to replace with
the bytes it expects, and if any single one differs, nothing at all is applied.

*Enforced by:* `GameTests.One_changed_byte_makes_the_exe_unknown`; the E2E tests run the real
program against a synthetic exe and expect "Unknown".

### 2. Read-only means read-only

`status`, `doctor` and `about` change no file, setting or registry value. Their only side effect
is a line in Relight's own log.

*Enforced by:* `BehaviourTests.Commands_change_nothing_in_the_game_folder_and_write_only_their_log`
and `EndToEndTests.No_command_changes_a_single_byte_of_the_game_or_steam_folders`.

### 3. Plan, show, confirm, apply (from M2)

A command that changes something first builds the full list of changes, shows it, and asks.
`--dry-run` stops after showing. Without a terminal it needs `--yes`, and fails closed without it.
Commands are idempotent: running `install` twice is the same as running it once.

### 4. Journal before acting (from M2)

```
 plan ──► journal entry written ──► change made ──► result verified ──► entry marked done
              (what, where,            (temp file, then          (fingerprint
               before-fingerprint)      atomic replace)           after == expected)

 restore:  read the journal backwards, put each "before" back, verify, mark undone
```

Backups and the journal live under `%LOCALAPPDATA%\Relight`, not in the game folder, so Steam's
"Verify integrity of game files" cannot remove them. `restore` refuses if a file is no longer in
the state the journal recorded, and says what it found instead of guessing.

### 5. Least privilege

No administrator rights (`asInvoker` manifest). Only three places are ever written: the game
folder, the user's own registry hive (one compatibility value), and Relight's data folder. Never
HKLM, never system folders, never antivirus settings. Relight will never suggest adding an
antivirus exclusion.

### 6. No network

No downloads, no update check, no telemetry, no crash upload. Everything the tool needs is inside
the zip.

*Enforced by:* `eng/banned/BannedSymbols.Network.txt` (build error on any use of HTTP, sockets or DNS types in
shipped code) and `ArchitectureTests.No_shipped_assembly_references_networking`.

### 7. Bundled binaries are pinned (from M2)

Anything not built from source in this repository (Synchro's graphics fix, later the optional
frame-rate fix) is listed with its version, origin, licence and SHA-256. The tool checks its own
payload against that list before installing it.

### 8. Fail whole, fail loud (from M3)

If anything is not as expected inside the game, no patch is applied and the game runs as if
Relight were not there. The reason goes to a log that `relight status` shows. The upstream code
had states where hooks were installed but the engine changes were not; Relight's design goal is
that this cannot happen.

### 9. Crash-loop guard and kill switch (from M3)

The native code leaves a marker when the game starts and removes it after the game has run
healthily for a while. If the marker is still there on the next start, Relight stays disabled for
that run and the tool explains why. A single setting turns Relight off without uninstalling.

### 10. Nothing of the game in the repository

No game files, no real game bytes, not even in tests. Fixtures are synthetic
(`tests/Relight.TestKit/FakeExe.cs`). The reference copy of KMRP on the owner's Desktop is
untrusted input: it is read, never built or run.

## For releases

Unpacked, uncompressed, untrimmed single exe; version resource and manifest; SHA-256 checksums;
software bill of materials; build provenance; a VirusTotal check by the owner before announcing.
See [releasing.md](releasing.md).
