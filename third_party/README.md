# third_party

Files Relight ships or copies from that were not written here. Nothing in this folder is edited:
the protect hook blocks it, and a test compares each pinned file with its manifest.

| Folder | What | Licence | Used how |
|---|---|---|---|
| `k1dc/` | Synchro's K1 Modern Driver Compatibility 2.0.1, standalone build | MPL-2.0 | Shipped **unmodified** inside `relight.exe` and installed as `relight\k1-modern-driver-compatibility.asi`. Source: see `MANIFEST.json`. |
| `kpm-patches/` | Two patch definitions from KotOR Patch Manager (VexFlint's texture-bucket and grass fixes), commit `760e9239` | MIT | Reference only. Their bytes are copied into `native/loader/memfix.c`, with credit. |

To update a pinned file: download it from the origin in its manifest, check the publisher's
fingerprint, replace the file and the manifest together, and say why in the commit.
