# Credits

Relight exists because of other people's work. This file is the full list; `relight about` shows the
same names (a test keeps the two in step). Details of what is reused under which terms are in
[docs/credits-and-licences.md](docs/credits-and-licences.md).

| Who | Work | Licence | How Relight uses it |
|---|---|---|---|
| RaymanGT (RayesDiyab) | [KMRP - KOTOR Modern Restoration Patch](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch) | GPL-3.0 | The research Relight rests on: which places in the game to change, and why, including the cause of the line-breaker crash that Relight's `uiwrap` guard answers. Relight's own code follows its published notes and documented addresses. No KMRP code is shipped. |
| Lane Dibello and contributors | [KotOR Patch Manager](https://github.com/LaneDibello/Kotor-Patch-Manager) | MIT | The patch format and proxy idea Relight's loader follows, the list of video functions it forwards, the home of the crash guards below, and the save-buffer leak fix whose place and bytes Relight's own experimental save fix follows (the code is Relight's). |
| VexFlint | Texture Bucket Memory Safety and Grass Buffer Double Free (in KotOR Patch Manager) | MIT | The four crash guards Relight's loader applies, byte for byte. |
| Synchro | [K1 Modern Driver Compatibility](https://codeberg.org/Synchro/kotor-modern-driver-compatibility) | MPL-2.0 | The graphics fix for modern Intel and AMD drivers, bundled unmodified (version 2.0.1). |
| ndix UR | [KotOR High Resolution Menus](https://deadlystream.com/files/file/1159-kotor-high-resolution-menus/) | GPL-3.0 | The first working account of how the game lays out its menus at other sizes. No file of it is shipped. |

Also thanks to the reverse-engineering and modding community around DeadlyStream, PCGamingWiki and the
Widescreen Gaming Forum, whose notes made the above possible.

## Considered, not included

| Who | Work | Why it is named here |
|---|---|---|
| D3M0 | High FPS Fixes (distributed with KotOR Patch Manager, MIT) | Planned once as an optional part for screens faster than 60 Hz. It is not in version 1 and nothing of it is shipped. |
| RaymanGT (RayesDiyab) | KMRP's "HD Original" fonts (SIL OFL 1.1) | Considered for sharp text at large sizes. Not in version 1; nothing of them is shipped. |

Relight is not affiliated with or endorsed by Lucasfilm, Disney, BioWare, Aspyr or Valve. Star Wars and
Knights of the Old Republic are trademarks of their owners. Relight contains no game files.
