# Contributing to Relight

Thank you for wanting to help. Relight changes a program on someone's own PC, so it is careful before it is
clever, and so is this page. This is the short version; the full guide is
[docs/contributing.md](docs/contributing.md).

## Before you write code

- A fault: open an issue with the "Something does not work" form. It asks for the zip made by
  `relight report`.
- An idea: open an issue with the "Idea" form first, so nobody builds something that will not be merged.
- A question: use Discussions (see [SUPPORT.md](SUPPORT.md)).
- A security problem: never a public issue. See [SECURITY.md](SECURITY.md).

## After cloning

Run these once in each clone, before your first push:

```bash
pwsh eng/tools.ps1 -Name gitleaks   # the pinned download, SHA-256 checked
pwsh eng/install-hooks.ps1          # the pre-push guard, with that gitleaks beside it
```

The second copies `eng/hooks/pre-push` into the clone's `.git/hooks`. Run it again when the guard or the gitleaks pin
changes. The guard refuses a push that would send any of these:

- a path on the internal list (`eng/internal-paths.txt`, plus a minimum list kept in the hook),
- an author, committer or tagger address that is not a GitHub noreply one (set
  `git config user.email <id>+<login>@users.noreply.github.com` first),
- a tag other than a release tag `vX.Y.Z` or a release-candidate tag `vX.Y.Z-rc.N` (X and N from
  1, no other suffix),
- the branch `main`: changes reach it only through a pull request,
- any tag from an automated session (release tags are pushed by hand),
- a secret that gitleaks finds in the commits, merges included. The guard uses only the gitleaks installed beside
  it, and refuses every push without it. It needs git 2.35 or newer.

`git push --no-verify` skips the guard, so please don't use it. The guard's own tests are
`pwsh eng/pre-push-test.ps1`, part of `check`.

## The gates

| Command | When |
|---|---|
| `pwsh eng/check.ps1` | before each commit: format, build (warnings are errors), unit and command-line tests, the eng scripts' tests |
| `pwsh eng/verify.ps1` | before a pull request: all of the above, the native build, coverage, end-to-end tests, audit, docs |

The scripts are quiet when things pass, so read the last line and the exit code. Open a pull request as a draft
and mark it ready once `verify` passes locally. It is merged only when `ci passed` is green on GitHub
([docs/contributing.md](docs/contributing.md#branches-pull-requests-and-commits)).

You need the .NET SDK named in `global.json`, PowerShell 7, and LLVM (clang and lld) for the part that runs
inside the game. Nothing here needs the game itself, and no game file may ever be added.

## The rules that are not negotiable

[docs/safety.md](docs/safety.md) explains each rule and what enforces it. These surprise people most:

- No network code of any kind.
- A fingerprint check, an original-byte check or a refusal is never weakened to make something pass.
- Every change the tool makes on a PC goes through the journal and can be undone exactly.
- No administrator rights. The game's exe is never written on disk.
- No game files or real game bytes in the repository. Test data is synthetic.
- Nothing under `third_party/` is edited.

New behaviour needs tests at the lowest level that can prove it, and the docs change in the same commit as the
behaviour. Commits on a branch follow Conventional Commits with a scope (`feat(cli): ...`, `fix(native): ...`), and the
body says why; a pull request's title, which becomes the squash commit on `main`, is a plain sentence that
describes the result.

## Licence of contributions

Relight is licensed under the GNU General Public License, version 3 only ([LICENSE](LICENSE)). By opening a pull
request you agree that your contribution is under the same licence: what comes in is licensed as what goes out.
There is no contributor licence agreement, and no sign-off line is required. Only send work that is yours to give,
or that already carries a licence compatible with GPL-3.0. In that second case, say where it came from and add it
to [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [CREDITS.md](CREDITS.md).

## Behaviour

Everyone taking part follows the [code of conduct](CODE_OF_CONDUCT.md).
