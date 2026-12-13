#!/usr/bin/env pwsh
# The fast gate, before each commit: format, build with analyzers, unit and command-line tests.
# Usage: pwsh eng/check.ps1        Read the last line and the exit code; nothing else matters.
#        pwsh eng/check.ps1 -Only 'core tests'   one step while fixing it (never a pass of the gate)
# Each step's output: artifacts/gates/check/<step>.log; the overview: artifacts/gates/check/summary.json.
param([string[]]$Only = @())
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
Use-Only $Only

Step 'format' { dotnet format Relight.slnx --verify-no-changes --no-restore }
Step 'build' { dotnet build Relight.slnx --nologo -v q }
Step 'core tests' { dotnet test --project tests/Relight.Core.Tests --no-build }
Step 'cli tests' { dotnet test --project tests/Relight.Cli.Tests --no-build }
Step 'hook tests' { & "$PSScriptRoot/hooks-test.ps1" }
Step 'no stray snapshots' {
    $received = Get-ChildItem -Recurse -Filter '*.received.txt' tests
    if ($received) { throw "Unreviewed snapshot output: $($received.Name -join ', ')" }
}
Complete 'check'
