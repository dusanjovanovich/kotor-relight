# Security policy

[docs/security.md](docs/security.md) explains how Relight protects your PC, its threat model, where the guards
are in the code and how to check a download. The full safety rules and the tests behind them are in
[docs/safety.md](docs/safety.md). The reviews made before 1.0.0, with each finding and what became of it, are in
[docs/security.md](docs/security.md#reviews-before-100-and-what-they-found).

## Scope

**In scope:** anything in this repository and in its release files that could harm a player's PC, game, saves or
privacy. For example:

- a way to make Relight write or delete outside the game folder and its own data folder;
- a change to a game it should have refused;
- an undo that does not put things back;
- a report that gives a person's name away;
- a way to make the loader load a file other than the pinned one;
- a weakness in the workflows or the release process that could let a tampered file be published.

**Out of scope:**

- the game itself, and Steam;
- the internals of Synchro's graphics fix (report those upstream:
  https://codeberg.org/Synchro/kotor-modern-driver-compatibility );
- attacks that need a Windows account that is already compromised;
- an antivirus detection of a genuine release file. That is a false positive: see
  [docs/security.md](docs/security.md#what-antivirus-scanners-say-about-relight) and open an ordinary issue.

Bugs that cannot harm anything are ordinary issues too.

## Reporting a problem

Use GitHub's private vulnerability reporting: the repository's Security tab > "Report a vulnerability", or
directly https://github.com/dusanjovanovich/kotor-relight/security/advisories/new . Only the maintainer sees the
report. Please don't open a public issue for something that could harm other players' PCs.

It helps to include the Relight version (`relight about`), what you did and what happened. If you can, add a
`relight report` zip (look inside it first) or a short way to reproduce the problem.

## What to expect

Relight is maintained by one person in their spare time. A first answer comes on a best-effort basis, usually
within a few days. A confirmed problem is fixed in a new release as soon as reasonably possible, and you are kept
informed in the advisory.

## Disclosure and credit

Please give the maintainer the chance to publish a fix before you disclose. Once a fixed release is out, the
advisory is published on GitHub with what was wrong, who was affected and which release fixes it. Reporters are
credited by name or handle in the advisory and the changelog, unless they ask not to be.

## Supported versions

Only the latest release. A fix is made there and published as a new release; older releases are not patched.
Relight carries its own .NET runtime, so a .NET security fix also reaches users only through a new release
([docs/security.md](docs/security.md#the-self-contained-net-runtime)).
