#!/usr/bin/env pwsh
# The fast gate, before each commit: format, build with analyzers, unit and command-line tests.
# Usage: pwsh eng/check.ps1        Read the last line and the exit code; nothing else matters.
#        pwsh eng/check.ps1 -Only 'core tests'   one step while fixing it (never a pass of the gate)
# Each step's output: artifacts/gates/check/<step>.log; the overview: artifacts/gates/check/summary.json.
param([string[]]$Only = @())
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
Use-Only $Only

Step 'snapshots not being accepted' { Assert-NoSnapshotAccepting }
if ($Failures.Count -gt 0) { Complete 'check' } # stop before a test could overwrite an accepted snapshot

Step 'format' { Invoke-FormatCheck }
Step 'build' { dotnet build Relight.slnx --nologo -v q }
Step 'core tests' { dotnet test --project tests/Relight.Core.Tests --no-build }
Step 'cli tests' { dotnet test --project tests/Relight.Cli.Tests --no-build }
# The AI set-up (.claude/ and its hook tests) is local only: a public clone has neither, and says so.
Step 'hook tests' {
    if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot '.claude/hooks')) -or -not (Test-Path -LiteralPath "$PSScriptRoot/hooks-test.ps1")) {
        Write-Output 'SKIPPED: no .claude/hooks or eng/hooks-test.ps1 here (the AI set-up is local only, not in a public clone)'
        return
    }
    & "$PSScriptRoot/hooks-test.ps1"
}
# A child process keeps the script's RELIGHT_HOME out of the gate.
Step 'first-test script' { pwsh -NoProfile -File "$PSScriptRoot/first-test-test.ps1" }
Step 'no stray snapshots' {
    $received = Get-ChildItem -Recurse -Filter '*.received.txt' tests
    if ($received) { throw "Unreviewed snapshot output: $($received.Name -join ', ')" }
}
Complete 'check'
