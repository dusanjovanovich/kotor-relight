# 0004: The game is described by data, and that data cannot be changed at run time

Status: accepted (2026-12-12)

## Context

The tool must recognise exe builds and other mods, and will later need lists of files, settings and patches. New builds or mods should not need code changes. But a list of 'trusted' fingerprints that a user or another program could extend would defeat the rule that Relight never changes a game it cannot identify.

## Decision

One embedded JSON profile (`Profiles/kotor1-steam.json`) lists builds, mod signatures and settings. It is read through `IGameProfileProvider`. The shipped program always uses the embedded profile: there is no option, file or environment variable that overrides it. Tests substitute a profile in-process. No run-time plugins.

## Consequences

Adding a build or signature is a data change plus a test. End-to-end tests, which run the real program, see the synthetic exe as Unknown; that is correct and is asserted. Plugins are ruled out, which also keeps ahead-of-time compilation possible and avoids behaviour that resembles malware.
