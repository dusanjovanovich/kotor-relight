# Contributing to Relight

Thank you for wanting to help. Relight changes a program on someone's own PC, so it is careful
before it is clever, and so is this page. The full guide is [docs/contributing.md](docs/contributing.md);
this is the short version.

## Before you write code

- A fault: open an issue with the "Something does not work" form. It asks for the zip made by
  `relight report`.
- An idea: open an issue with the "Idea" form first, so nobody builds something that will not be merged.
- A question: use Discussions (see [SUPPORT.md](SUPPORT.md)).
- A security problem: never a public issue. See [SECURITY.md](SECURITY.md).

## The gates

| Command | When |
|---|---|
| `pwsh eng/check.ps1` | before each commit: format, build (warnings are errors), unit and command-line tests |
| `pwsh eng/verify.ps1` | before a pull request: all of the above, the native build, coverage, end-to-end tests, audit, docs |

The scripts are quiet when things pass. Read the last line and the exit code. A pull request is
merged only when `verify` passes on GitHub's Windows and macOS machines as well.

You need the .NET SDK named in `global.json`, PowerShell 7, and LLVM (clang and lld) for the part
that runs inside the game. Nothing here needs the game itself, and no game file may ever be added.

## The rules that are not negotiable

They are listed in [AGENTS.md](AGENTS.md) and explained, with what enforces each, in
[docs/safety.md](docs/safety.md). The ones that surprise people most:

- No network code of any kind.
- A fingerprint check, an original-byte check or a refusal is never weakened to make something pass.
- Every change the tool makes on a PC goes through the journal and can be undone exactly.
- No administrator rights. The game's exe is never written on disk.
- No game files or real game bytes in the repository. Test data is synthetic.
- Nothing under `third_party/` is edited.

New behaviour needs tests at the lowest level that can prove it, and docs change in the same
commit as the behaviour. Commits follow Conventional Commits with a scope
(`feat(cli): ...`, `fix(native): ...`); the body says why.

## Licence of contributions

Relight is licensed under the GNU General Public License, version 3 only
([LICENSE](LICENSE)). By opening a pull request you agree that your contribution is under the
same licence: what comes in is licensed as what goes out. There is no contributor licence
agreement and no sign-off line is required. Only send work that is yours to give, or that
already carries a licence compatible with GPL-3.0; say where it came from, and add it to
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [CREDITS.md](CREDITS.md).

## Behaviour

Everyone taking part follows the [code of conduct](CODE_OF_CONDUCT.md).
