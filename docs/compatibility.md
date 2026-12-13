# Compatibility with other mods and tools

What is known about Relight next to other mods. As of 2026-12-13 **nothing in this table has been
tried on a real PC**: every entry says what follows from how the two are built, and is marked as
such. `relight doctor` recognises the ones in the first group and says so before anything is
installed.

| Mod or tool | Status | Why |
|---|---|---|
| KMRP (KOTOR Modern Restoration Patch) | **Do not combine.** Relight refuses to install next to it | Both replace `binkw32.dll` and patch the same places; KMRP does far more of the same. Use one or the other |
| KotOR Patch Manager (KPM) and its patches | **Do not combine.** Relight refuses while KPM's runtime (`KotorPatcher.dll`) is in the game folder | KPM also patches the game at start. Relight already contains KPM's two memory-safety patches |
| Another mod's `binkw32.dll` | **Do not combine.** Relight refuses: it will not replace a library it does not recognise | Only one program can be `binkw32.dll` |
| An ASI loader as `dinput8.dll` (Ultimate ASI Loader and others) | Not tried; `relight doctor` warns, install goes ahead | It loads other mods into the game; whether those clash depends on what they are |
| UniWS | **Not supported.** It patches the exe on disk, so Relight no longer recognises the exe and refuses; its leftovers are named | Restore the original exe (Steam's "Verify integrity of game files") and use Relight's widescreen |
| Flawless Widescreen, "KotOR High Resolution Menus" | Not tried; expected to clash with Relight's widescreen | They change the same size check or the same menus. Use Relight's widescreen, or theirs, not both |
| The 4 GB patch (Large Address Aware) | Not tried; it does not apply to Steam's exe | Steam's wrapper blocks it (KMRP issue 159) |
| KOTOR 1 Community Patch (K1CP) | Not tried; expected to work | It changes game data (scripts, models, dialogue), not the exe or `binkw32.dll`. KMRP lists it as tested with KMRP |
| Content mods in `Override` (textures, models, restorations) | Not tried; expected to work, with one caution | Relight does not touch `Override`. Large texture packs use more memory, which matters for the save problem in [known issues](known-issues.md) |
| Synchro's K1 Modern Driver Compatibility installed by hand | **Not needed, and refused**: Relight installs the same file | Remove the hand-installed copy (and the `dinput8.dll` that loaded it) first; two copies must not run together |
| A replaced `dsound.dll` (DSOAL) | Not tried; expected to work; `relight doctor` mentions it | Sound only |
| dgVoodoo2, DXVK and other graphics wrappers | Not tried; unknown | They replace the game's graphics libraries; Relight's graphics fix was written for the game's own OpenGL path |
| ReShade | Not tried; unknown | It hooks the graphics output, as the graphics fix does |
| Steam overlay | Not tried; expected to work | KMRP has no report of a conflict |
| OBS and Windows Game Bar | Not tried; unknown | KMRP has an unfinished report about capture (issue 89) |
| GOG or disc copies of the game | **Not supported.** Relight refuses: it only changes the exe it can identify | The exe differs; the addresses Relight patches are those of the Steam build |
| Steam Deck and Proton | Not supported in version 1 | Relight is a Windows program; KMRP has notes for Proton if you want to look |

If you have tried one of these, a report with what happened (`relight report`, and whether the
other mod was installed first or second) is welcome: see [SUPPORT.md](../SUPPORT.md).
