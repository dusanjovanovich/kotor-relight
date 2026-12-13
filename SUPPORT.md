# Getting help

Relight is a free tool made in spare time. There is no guaranteed answer and no response time,
but a clear report usually gets one.

## Where to ask

| You have | Go to |
|---|---|
| A question: how to use it, whether it fits your PC | Discussions: https://github.com/dusanjovanovich/kotor-relight/discussions |
| A fault: the tool misbehaves, or the game has a problem with Relight installed | A new issue, "Something does not work": https://github.com/dusanjovanovich/kotor-relight/issues/new/choose |
| An idea | A new issue, "Idea" |
| Something that could harm other players' PCs | Privately: [SECURITY.md](SECURITY.md) |

Try these first; they change nothing on your PC:

```
relight doctor      health checks, with advice for each problem
relight verify      checks the install and reads what happened the last time the game started
```

If the game will not start at all: `relight uninstall` puts everything back. If even that is
not possible, use Steam > the game > Properties > Installed Files > "Verify integrity of game
files", then delete `relight_bink.dll` and the `relight` folder from the game folder.

## What to attach

Run `relight report`. It makes one zip with `relight.log`, `relight.cfg`, `K1DriverCompat.log`,
Relight's own record and logs, and what `relight status`, `relight doctor` and `relight verify`
print. Your user name, home folder and PC name are replaced by `<user>`, `<home>` and `<pc>`.
Open the zip and look inside before you attach it: you decide what leaves your PC. Relight never
sends anything anywhere by itself.

Also say: what `relight --version` prints, your graphics chip and driver version, your Windows
version, and what you did step by step.

Never attach game files, and never the game's exe.

## What is out of scope

| Not supported | Why |
|---|---|
| Other games, including Knights of the Old Republic II | Relight knows one game, by the fingerprint of its exe, and refuses anything else |
| The GOG, retail disc or any other non-Steam copy | Not supported in version 1. The tool refuses an exe it cannot identify; this cannot be switched off |
| Pirated or cracked copies | Never. Reports about them are closed |
| macOS, Linux, Proton, Steam Deck | Version 1 is for Windows 11 |
| Faults inside K1 Modern Driver Compatibility itself | That is Synchro's project ([CREDITS.md](CREDITS.md)). If you are not sure where a fault lies, report it here first |

## The interface scaler is experimental

`relight install --ui-scale auto` enlarges the game's full-screen menus and text. It is
experimental, has never been run in the game, and has known limits; these are not faults to report:

- Not enlarged: the main menu, the in-game HUD, popups, tooltips and dialogue. With the
  scaler on, they look small next to the parts that are enlarged.
- Only whole-number sizes: twice at 1920x1080 and 1920x1200, four times at 3840x2160.
- With the scaler on, change the screen size with `relight install --resolution`, not in the
  game's own options.

`relight install --ui-scale off` switches it off again. What is useful to report: a panel that
is cut off, overlaps, or crashes the game, together with the zip from `relight report`
(`relight.log` lists every panel the game loaded and what the scaler did with it).
