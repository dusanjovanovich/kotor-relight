#!/usr/bin/env pwsh
# The fast gate, before each commit: format, build with analyzers, unit and command-line tests, and the
# tests of the eng scripts (first test, signing, pre-push guard).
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
# Each about 3 s, no network. The signing script needs only PowerShell; the push guard's tests need git
# (the hook is a sh script, which git for Windows brings with it).
Step 'sign script' { pwsh -NoProfile -File "$PSScriptRoot/sign-test.ps1" }
Step 'pre-push guard' {
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        Write-Output 'SKIPPED: git is not installed (the pre-push guard tests run git in temporary repositories)'
        return
    }
    pwsh -NoProfile -File "$PSScriptRoot/pre-push-test.ps1"
}
Step 'no stray snapshots' {
    $received = Get-ChildItem -Recurse -Filter '*.received.txt' tests
    if ($received) { throw "Unreviewed snapshot output: $($received.Name -join ', ')" }
}
Complete 'check'
