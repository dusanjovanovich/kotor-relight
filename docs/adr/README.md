# Decisions

One page each, for decisions that are expensive to reverse. To change one, write a new ADR and set
the old one's status to `superseded by NNNN`; do not rewrite it. Small calls go in
[../history.md](../history.md) instead. Template: [template.md](template.md).

| ADR | Decision |
|---|---|
| [0001](0001-gpl3-derivative-of-kmrp.md) | Relight is a GPL-3.0 derivative of KMRP with its own name; everyone is credited |
| [0002](0002-dotnet-10-system-commandline-spectre.md) | C# on .NET 10, System.CommandLine, Spectre.Console |
| [0003](0003-layers-and-ports.md) | Layers with ports; Core has no OS or console code |
| [0004](0004-game-profile-as-fixed-data.md) | The game is described by data that cannot be changed at run time |
| [0005](0005-plain-self-contained-exe.md) | One plain self-contained exe in a zip; no installer |
| [0006](0006-no-network.md) | No network code, enforced at build time |
| [0007](0007-native-toolchain.md) | Native code: clang on macOS, MSVC in CI |
| [0008](0008-three-gates.md) | Three local gates; CI runs the same scripts |
