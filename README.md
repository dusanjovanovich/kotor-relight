# Relight

Relight makes the Steam version of *Star Wars: Knights of the Old Republic* (2003) run well on modern
Windows 11 PCs: correct lighting, grass and reflections on today's graphics chips, and widescreen up to
3840x2160 in both 16:9 and 16:10. It is one portable command-line tool. No installer, no changes to
the game's exe on disk, and everything it does can be undone.

![The relight start screen](docs/screens/home.png)

## Status: early, not yet tried on a real game

This is milestone M4 (first wave) of five ([docs/plan.md](docs/plan.md)). The tool installs
Synchro's graphics fix for modern drivers and four crash guards, and, if you ask for it, runs the
game at your screen's size (1920x1080, 1920x1200 or 3840x2160). A first version of interface
scaling (`--ui-scale auto`) enlarges the game's full-screen menus and text by two or four; the
main menu, the in-game HUD, popups and dialogue are not covered yet and look mismatched with it on.

**Everything has been built and tested on a pretend PC only.** The part that runs inside the game
has not yet been run inside the game. The first real test is the owner's
([docs/testing.md](docs/testing.md#first-run-on-a-real-pc)). Until that is done, treat it as
untested.

| Command | What it does | Changes anything? |
|---|---|---|
| `relight` | Start screen and command list | no |
| `relight status` | The game, its exe, other mods, settings, Relight's own state | no |
| `relight doctor` | Health checks, with advice for each problem | no |
| `relight install` | Shows a plan, asks, then installs. Also repairs and updates | yes |
| `relight install --resolution native` | The same, with the game at the screen's size (`off` switches that back) | yes |
| `relight install --resolution native --ui-scale auto` | And the game's menus and text enlarged (first version; `--ui-scale off` switches that back) | yes |
| `relight verify` | Checks an install and reads what happened the last time the game started | no |
| `relight uninstall` | Puts back what install changed | yes |
| `relight restore` | Uninstall, and the game's settings file back exactly as it was | yes |
| `relight about` | Credits and licences | no |

Options: `--game-dir <folder>`, `--dry-run`, `--yes`, `--no-input`, `--verbosity`, `--json`,
`--no-color`, `--help`. What exactly is changed, and how it is undone, is in
[chapter 9](docs/how-it-works/09-what-relight-changes-on-your-pc.md).

![relight install with widescreen](docs/screens/install-wide.png)

![relight doctor finding problems](docs/screens/doctor-problems.png)

## What Relight will never do

- Edit `swkotor.exe` on disk, or ask you to replace it.
- Use the network: no downloads, no update checks, no telemetry.
- Ask for administrator rights, or touch anything outside the game folder, your own registry
  settings and its own data folder.
- Change a game it cannot identify exactly.
- Change anything before showing you the plan and getting a yes.

The full list, and how each promise is enforced, is in [docs/safety.md](docs/safety.md).

## Learn how it works

If you have never modded a game, start with [docs/how-it-works](docs/how-it-works/README.md): nine
short chapters with diagrams, from "what is an exe" to how this game was reverse engineered.

## Build it yourself

You need the .NET 10 SDK and PowerShell 7, and LLVM (clang, lld) for the part that runs inside the
game. On macOS or Windows:

```
pwsh eng/check.ps1      # format, build, tests (fast)
pwsh eng/verify.ps1     # everything, before a merge
pwsh eng/native.ps1     # the 32-bit loader, its unit tests and inspection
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
