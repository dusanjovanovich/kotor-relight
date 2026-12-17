# 0002: The tool is C# on .NET 10 with System.CommandLine and Spectre.Console

Status: accepted (2026-12-12)

## Context

The maintainer asked for a portable, good-looking console tool in C#, in the style of current .NET command-line tools, many of which are built on net10.0, System.CommandLine and Spectre.Console. .NET 10 is the long-term-support release; .NET 11 ends support on the same date and has less library support.

## Decision

Target `net10.0`, pin the SDK in global.json. Parse with System.CommandLine 3.x (first-party, no reflection, plain deterministic help). Draw with Spectre.Console, confined to `src/Relight.Cli/Terminal`. Wire services by hand with Microsoft.Extensions.DependencyInjection; no Generic Host. Tests use xUnit v3 on Microsoft.Testing.Platform.

## Consequences

Same stack as the model tool, so its conventions transfer. No `-windows` target framework, so everything builds on macOS. Ahead-of-time compilation stays possible (JSON is source-generated, no reflection-based parsing).
