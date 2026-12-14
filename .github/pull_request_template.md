## What this changes, and why

## Checklist

- [ ] `pwsh eng/verify.ps1` passed on my machine, judged by its exit code and last line
- [ ] New behaviour has tests at the lowest level that can prove it (docs/testing.md)
- [ ] Docs changed with the behaviour: ARCHITECTURE.md, docs/, the how-it-works chapter it touches
- [ ] A decision that is expensive to reverse has an ADR; a small one is explained in the commit message
- [ ] A new package has a reason and a line in THIRD_PARTY_NOTICES.md

## Safety (tick, or explain below)

- [ ] No fingerprint check, original-byte check or refusal was weakened or removed
- [ ] No network code; no administrator rights; nothing written outside the game folder, HKCU and Relight's data folder
- [ ] Every change the tool makes on a PC goes through the journal and is undone by uninstall
- [ ] No game files or real game bytes added; nothing under `third_party/` edited
- [ ] The loader's imports are unchanged, or `eng/native.ps1`, docs/security.md and docs/safety.md changed with them

## Not verified

What you could not check (for example: anything on a real PC with the real game).
