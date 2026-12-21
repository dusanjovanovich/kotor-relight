#!/usr/bin/env pwsh
# The fast gate, before each commit: the eng scripts' own tests (scripts-check, the gate helpers, the pinned tools'
# lookup, the guides), format, build with analyzers, unit and command-line tests, the local hook tests (SKIPPED in a
# clone without them), and the tests of the first-test, signing and pre-push guard scripts.
# Usage: pwsh eng/check.ps1        Read the last line and the exit code; nothing else matters.
#        pwsh eng/check.ps1 -Only 'core tests'   one step while fixing it (never a pass of the gate)
# Each step's output: artifacts/gates/check/<step>.log; the overview: artifacts/gates/check/summary.json.
param([string[]]$Only = @())
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
Use-Only $Only

Step 'snapshots not being accepted' { Assert-NoSnapshotAccepting }
# The scenario list of loader-run.ps1 runs only on Windows; its shape is checked everywhere (M6).
Step 'eng scripts' { Invoke-EngScriptTests }   # eng/lib.ps1; verify runs the same step
if ($Failures.Count -gt 0) { Complete 'check' } # stop before a test could overwrite an accepted snapshot

Step 'format' { Invoke-FormatCheck }
Step 'build' { dotnet build Relight.slnx --nologo -v q }
Step 'core tests' -Tests { dotnet test --project tests/Relight.Core.Tests --no-build }
Step 'cli tests' -Tests { dotnet test --project tests/Relight.Cli.Tests --no-build }
# The local editor set-up (.claude/ and its hook tests) is not in a public clone: there the step says so.
Step 'hook tests' {
    if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot '.claude/hooks')) -or -not (Test-Path -LiteralPath "$PSScriptRoot/hooks-test.ps1")) {
        Write-Output 'SKIPPED: no .claude/hooks or eng/hooks-test.ps1 here (the local editor set-up is not in a public clone)'
        return
    }
    & "$PSScriptRoot/hooks-test.ps1"
}
# A child process keeps the script's RELIGHT_HOME out of the gate.
Step 'first-test script' { pwsh -NoProfile -File "$PSScriptRoot/first-test-test.ps1" }
# No network. The signing script's tests take about 3 s and need only PowerShell; the push guard's take about 30 s
# (each push starts pwsh for the gitleaks check) and need git (the hook is a sh script, which git for Windows
# brings with it).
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
