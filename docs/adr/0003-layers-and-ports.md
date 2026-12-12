# 0003: Layers with ports; Core has no OS or console code

Status: accepted (2026-12-12)

## Context

The tool must be developed and tested on macOS but acts on Windows things: the registry, the process list, a game folder. It must also stay easy to extend with new commands, checks and components.

## Decision

Four projects: Cli -> Core <- Infrastructure, Infrastructure.Windows. Core holds all logic and defines ports (`IRegistryStore`, `IProcessInspector`, `IEnvironment`, `IGameProfileProvider`, and `IFileSystem` from System.IO.Abstractions). Adapters implement them; on other systems clearly labelled simulations stand in. Every command works from one immutable `GameState` snapshot. Use cases are plain classes; results are data, exceptions are for bugs; exit codes come from one enum.

## Consequences

Enforced three ways: banned-API lists (`eng/banned/`) make direct file, registry, clock or console use a build error in Core; an architecture test checks assembly references; the TestKit provides a fake for every port. Cost: a little ceremony for each new outside dependency.
