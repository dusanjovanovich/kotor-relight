# Notice

Relight - makes Star Wars: Knights of the Old Republic (Steam) run well on modern Windows PCs.
Copyright (C) 2026 Relight contributors.

This program is free software: you can redistribute it and/or modify it under the terms of the GNU
General Public License, version 3, as published by the Free Software Foundation.

This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without
even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General
Public License in the file LICENSE for more details.

## Derived work

Relight is a derivative of **KMRP - KOTOR Modern Restoration Patch**, Copyright (C) RaymanGT
(RayesDiyab), licensed under GPL-3.0. Relight is a separate project: it is not KMRP, is not endorsed
by its author, and removes large parts of it (the installer, the controller and Xbox-style interface,
the art packs, audio changes, Linux and macOS support).

What was changed relative to KMRP is recorded per milestone in `docs/history.md` and, for each reused
source file, in a header in that file. As of milestone M2 no KMRP source code is in this repository
yet: the command-line tool and the loader are Relight's own, written from KMRP's and others'
published research, and the loader deliberately does not follow KMRP's design (docs/adr/0009).

Relight ships one third-party binary, unmodified: K1 Modern Driver Compatibility by Synchro, under
the Mozilla Public License 2.0. Its source is at
https://codeberg.org/Synchro/kotor-modern-driver-compatibility . The four crash guards applied by
the loader are by VexFlint, from KotOR Patch Manager (MIT). See THIRD_PARTY_NOTICES.md.

Everyone whose work Relight builds on is listed in CREDITS.md.
