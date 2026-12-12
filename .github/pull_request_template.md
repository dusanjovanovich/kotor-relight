## What this changes

## Checklist

- [ ] `pwsh eng/verify.ps1` passes (real exit code read)
- [ ] New behaviour has tests at the right level (docs/testing.md)
- [ ] Docs changed with the behaviour: ARCHITECTURE.md, docs/, the how-it-works chapter it touches
- [ ] A decision that is expensive to reverse has an ADR; a small one has a line in docs/history.md

## Safety (tick or explain)

- [ ] No hash, original-byte check or refusal was weakened or removed
- [ ] No network code, no administrator rights, nothing outside the game folder / HKCU / Relight's data folder
- [ ] No game files or real game bytes added to the repository
- [ ] Every change the tool makes on a PC is journalled and undone by restore
