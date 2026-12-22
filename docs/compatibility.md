# Compatibility with other mods and tools

Relight has been tried on one real PC (a laptop with Intel Arc graphics, Windows 11) with no other mods, so
**nothing in this table has been tried together with Relight**. Each entry says what follows from how the two are
built. `relight doctor` recognises the ones marked "refuses" or "warns" before anything is installed.

| Mod or tool | Status | Why |
|---|---|---|
| KMRP (KOTOR Modern Restoration Patch) | **Do not combine.** Relight refuses to install next to it | Both replace `binkw32.dll` and patch the same places, and KMRP does far more of the same. Use one or the other |
| KotOR Patch Manager (KPM) and its patches | **Do not combine.** Relight refuses while KPM's runtime (`KotorPatcher.dll`) is in the game folder | KPM also patches the game at start. Relight already contains KPM's two memory-safety patches |
| Another mod's `binkw32.dll` | **Do not combine.** Relight refuses: it will not replace a library it does not recognise | Only one program can be `binkw32.dll` |
| An ASI loader (Ultimate ASI Loader and others) | Not tried. `relight doctor` warns; install goes ahead | It loads other mods (`.asi` files), and whether those clash depends on what they are. `doctor` warns about `dinput8.dll` and lists any `.asi` in the game folder and in `scripts\`, `plugins\` and `update\` (check `other-files`). It does not recognise the loader under its other names (`dsound.dll`, `version.dll`, `winmm.dll`, `d3d9.dll`, `xinput1_3.dll` and others; [its README](https://github.com/ThirteenAG/Ultimate-ASI-Loader)) |
| UniWS and other widescreen patches made on disk | **Not supported.** They change the exe, so Relight no longer recognises it and refuses | Restore the original exe (Steam's "Verify integrity of game files") and use Relight's widescreen. Steam's check does not remove what such a patch added beside the exe: `doctor` lists `swkotor.bak*`, `hires_patcher.exe` and `swkotorc.undom1`, and counts the `.gui` files in `Override`, which a menu or widescreen mod may have put there (a warning only). Move those away if the menus look wrong. See [below](#relight-and-on-disk-exe-patches) |
| Flawless Widescreen | **Do not combine.** `relight doctor` warns while it is running, and `relight run` says so before it starts the game | It changes the game's memory from its own program while the game runs, and does what Relight's widescreen does. The KOTOR FAQ says it "is known to cause memory overflow and savegame corruptions" and should be "your #1 suspect" ([kotor.neocities.org/faq/k1](https://kotor.neocities.org/faq/k1); also [a Steam discussion](https://steamcommunity.com/app/32370/discussions/0/2626095297425517113/)). Close it before starting the game |
| "KotOR High Resolution Menus" | Not tried | It changes the menus for one size, which Relight leaves alone. If its `.gui` files replace a HUD layout (`mipc*`), Relight's HUD pinning would move that layout's controls by a rule made for the game's own files; use `relight install --hud original` then. `doctor` counts the `.gui` files in `Override` |
| The 4 GB patch (Large Address Aware) | Does not apply to Steam's exe | Steam's wrapper blocks it (KMRP issue 159) |
| KOTOR 1 Community Patch (K1CP) | Not tried. Expected to work, and recommended with widescreen | It changes game data (scripts, models, dialogue), not the exe or `binkw32.dll`; KMRP lists it as tested with KMRP. Among its fixes is where party members stand in cutscenes such as the one on the Leviathan, which a wider picture shows more of ([Deadly Stream](https://deadlystream.com/files/file/1258-kotor-1-community-patch/)) |
| Cutscene replacement mods (rescaled or remastered movies) | Not tried; may crop or crash | The game still switches the screen to 640x480 for each movie, and a larger movie may be cropped or, with some drivers, end the game ([known issues](known-issues.md#movies)). Try one start without Relight first |
| Content mods in `Override` (textures, models, restorations) | Not tried. Expected to work | Relight does not touch `Override`. Large texture packs use more memory, which matters for the save problem in [known issues](known-issues.md#saving) |
| Synchro's K1 Modern Driver Compatibility installed by hand | **Not needed, and refused**: Relight installs the same file | Remove the hand-installed copy (and the `dinput8.dll` that loaded it) first; two copies must not run together. `doctor` fails on `k1-modern-driver-compatibility.asi` in the game folder, and warns about a copy in `scripts\`, `plugins\` or `update\` |
| A replaced `dsound.dll` (DSOAL) | Not tried. Expected to work; `relight status` lists it | Sound only |
| dgVoodoo2, DXVK and other Direct3D wrappers | Not tried. Expected to do nothing for this game | KOTOR draws with OpenGL, not Direct3D or DirectDraw, which is what these replace |
| A replaced `opengl32.dll` in the game folder (ReShade's OpenGL build, ForceAlphaToCoverage and other OpenGL hook mods) | Not tried; unknown. `doctor` warns (and about `atioglxx.dll`, an old fix for ATI cards) | It sits under every draw call, as Synchro's graphics fix does. If graphics look wrong, try without it first |
| ReShade | Not tried; unknown | For KOTOR it is installed as `opengl32.dll` (row above) |
| Steam overlay | Not tried. Expected to work | KMRP has no report of a conflict |
| OBS and Windows Game Bar | Not tried; unknown | KMRP has an unfinished report about capture (issue 89) |
| GOG or disc copies of the game | **Not supported.** Relight refuses: it only changes the exe it can identify | The exe differs, and the addresses Relight patches are those of the Steam build |
| Steam Deck and Proton | Not supported in version 1 | Relight is a Windows program |

If you have tried one of these, a report is welcome: `relight report`, and whether the other mod was installed first
or second ([SUPPORT.md](../SUPPORT.md)).

## Relight and on-disk exe patches

Some KOTOR guides change `swkotor.exe` itself, on disk: a widescreen patch, the 4 GB patch, or a replaced exe. That
is a different approach with different strengths. The two cannot be combined, because Relight only works on Steam's
unchanged exe.

What on-disk patches can do that Relight cannot: the 4 GB patch (it needs an exe without Steam's wrapper), any
screen size (Relight offers seven), hand-made menus laid out for the new size, and the GOG and disc versions.

What Relight does that they do not:

- Crash guards against known crashes in the game's memory handling, and a guard that keeps Relight's changes out
  after a start that died.
- An exact undo. Every change is recorded: `relight uninstall` takes out what Relight changed, and `restore`
  also puts the settings file back byte for byte.
- Steam stays in charge. The exe on disk is Steam's own, so "Verify integrity of game files", updates and Steam Cloud
  work as before, and there is no modified exe to download or keep.

## Windows versions

Relight is made for Windows 11 (64-bit), where it has run on one PC, with Windows 11 26H2 (an enablement package on
top of 24H2 and 25H2, Microsoft's KB5121794). On 2026-12-14 nothing specific to 26H2 was found that affects Relight
or the game; this was not searched again since. Nothing in Relight needs Windows 11, so it is built to run on
Windows 10 (64-bit) as well, but it has not been tried there. Administrator protection and Smart App Control are
covered in [known issues](known-issues.md#windows-security-and-steam).
