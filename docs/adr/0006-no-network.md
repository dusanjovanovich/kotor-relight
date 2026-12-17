# 0006: No network code, enforced at build time

Status: accepted (2026-12-12)

## Context

A tool that modifies a game and also talks to the network is harder to trust and looks worse to security software. Nothing Relight does needs the network.

## Decision

No downloads, update checks, telemetry or crash uploads. Bundled third-party binaries ship inside the zip and are verified by fingerprint.

## Consequences

Enforced by a banned-API list applied to every shipped project and by an architecture test on assembly references. Users update by downloading a new zip. If a network feature is ever wanted it needs a new ADR and the maintainer's decision.
