# third_party

Files Relight ships or copies from that were not written here. Nothing in this folder is edited:
a test compares each pinned file with its manifest, and `eng/native.ps1` checks the bundled driver
against it on every loader build.

| Folder | What | Licence | Used how |
|---|---|---|---|
| `k1dc/` | Synchro's K1 Modern Driver Compatibility 2.0.1, standalone build | MPL-2.0 | Shipped **unmodified** inside `relight.exe` and installed as `relight\k1-modern-driver-compatibility.asi`. Source: see `MANIFEST.json`. Its licence and notices ship in the release zip under `licenses/`. |
| `kpm-patches/` | Two patch definitions from KotOR Patch Manager (VexFlint's texture-bucket and grass fixes), commit `760e9239` | MIT | Reference only. Their bytes are copied into `native/loader/patches.c`, with credit. The licence ships in the release zip as `licenses/KotOR-Patch-Manager-MIT.txt`. |
| `licenses/` | The text of the MIT License | - | `eng/pack.ps1` puts it at the end of `licenses/NuGet-packages-MIT.txt` in the release zip, after the list of packages compiled into `relight.exe`. |

To update a pinned file: download it from the origin in its manifest, check the publisher's
fingerprint, replace the file and the manifest together, and say why in the commit.
