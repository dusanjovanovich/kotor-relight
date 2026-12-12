# Credits

Relight exists because of other people's work. This file is the full list; `relight about` shows the
same names (a test keeps the two in step). Details of what is reused under which terms are in
[docs/credits-and-licences.md](docs/credits-and-licences.md).

| Who | Work | Licence | How Relight uses it |
|---|---|---|---|
| RaymanGT (RayesDiyab) | [KMRP - KOTOR Modern Restoration Patch](https://github.com/RayesDiyab/KMRP-KOTOR-Modern-Restoration-Patch) | GPL-3.0 | Relight is derived from it: the engine changes, hook tables and the run-time layout engine (from milestone M3). |
| Lane Dibello and contributors | [KotOR Patch Manager](https://github.com/LaneDibello/Kotor-Patch-Manager) | MIT | The patch format and proxy idea Relight's loader follows, the list of video functions it forwards, and the home of the crash guards below. |
| VexFlint | Texture Bucket Memory Safety and Grass Buffer Double Free (in KotOR Patch Manager) | MIT | The four crash guards Relight's loader applies, byte for byte. |
| Synchro | [K1 Modern Driver Compatibility](https://codeberg.org/Synchro/kotor-modern-driver-compatibility) | MPL-2.0 | The graphics fix for modern Intel and AMD drivers, bundled unmodified (version 2.0.1). |
| ndix UR | [KotOR High Resolution Menus](https://deadlystream.com/files/file/1159-kotor-high-resolution-menus/) | GPL-3.0 | The menu layout rules that widescreen menus derive from (from M4). |
| D3M0 | High FPS Fixes (distributed with KotOR Patch Manager) | MIT | Optional fix for screens faster than 60 Hz (M5). |

Also thanks to the reverse-engineering and modding community around DeadlyStream, PCGamingWiki and the
Widescreen Gaming Forum, whose notes made the above possible.

Relight is not affiliated with or endorsed by Lucasfilm, Disney, BioWare, Aspyr or Valve. Star Wars and
Knights of the Old Republic are trademarks of their owners. Relight contains no game files.
