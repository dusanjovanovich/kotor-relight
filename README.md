# Relight

Relight makes the Steam version of *Star Wars: Knights of the Old Republic* (2003) run well on modern
Windows 11 PCs: correct lighting, grass and reflections on today's graphics chips, and widescreen up to
3840x2160 in both 16:9 and 16:10. It is one portable command-line tool. No installer, no changes to
the game's exe on disk, and everything it does can be undone.

![The relight start screen](docs/screens/home.png)

## Status: early, read-only

This is milestone M1 of five. Today the tool only **looks**: it finds the game, identifies its exe,
spots other mods and runs health checks. It changes nothing on your PC. The fixes themselves arrive
in the next milestones ([docs/plan.md](docs/plan.md)).

| Command | What it does |
|---|---|
| `relight` | Start screen and command list |
| `relight status` | The game, its exe, other mods, current settings |
| `relight doctor` | Health checks, with advice for each problem |
| `relight about` | Credits and licences |

Options for every command: `--game-dir <folder>`, `--json`, `--no-color`, `--help`.

![relight doctor finding problems](docs/screens/doctor-problems.png)

## What Relight will never do

- Edit `swkotor.exe` on disk, or ask you to replace it.
- Use the network: no downloads, no update checks, no telemetry.
- Ask for administrator rights, or touch anything outside the game folder, your own registry
  settings and its own data folder.
- Change a game it cannot identify exactly.

The full list, and how each promise is enforced, is in [docs/safety.md](docs/safety.md).

## Learn how it works

If you have never modded a game, start with [docs/how-it-works](docs/how-it-works/README.md): nine
short chapters with diagrams, from "what is an exe" to how this game was reverse engineered.

## Build it yourself

You need the .NET 10 SDK and PowerShell 7. On macOS or Windows:

```
pwsh eng/check.ps1      # format, build, tests (fast)
pwsh eng/verify.ps1     # everything, before a merge
pwsh eng/pack.ps1       # the portable Windows zip in artifacts/release
```

More in [docs/contributing.md](docs/contributing.md). The map of the code is [ARCHITECTURE.md](ARCHITECTURE.md).

## Credits

Relight is derived from [KMRP](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch) by
RaymanGT and builds on work by Lane Dibello and the KotOR Patch Manager contributors, VexFlint,
Synchro, ndix UR and D3M0. See [CREDITS.md](CREDITS.md).

## Licence

GNU General Public License, version 3 only ([LICENSE](LICENSE)). Third-party terms are in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Relight contains no game files; you need your own copy of the game from Steam. It is not affiliated
with or endorsed by Lucasfilm, Disney, BioWare, Aspyr or Valve. Star Wars and Knights of the Old
Republic are trademarks of their owners.
