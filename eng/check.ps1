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
# The scenario list of loader-run.ps1 runs only on Windows; its shape is checked everywhere (M6).
Step 'eng scripts' {
    pwsh -NoProfile -File "$PSScriptRoot/scripts-check.ps1"
    if ($LASTEXITCODE -ne 0) { throw 'scripts-check failed' }
    # ... and the check itself still sees the mistake it exists for: an apostrophe that ends a name early.
    $bad = Join-Path ([IO.Path]::GetTempPath()) "relight-scripts-check-$PID.ps1"
    Set-Content $bad "Scenario 'the game's first call' 'vanilla' { } @('a') `$true`nScenario 'another' 'vanilla' { } @('b') `$true`n"
    try {
        $out = pwsh -NoProfile -File "$PSScriptRoot/scripts-check.ps1" -Path $bad
        if ($LASTEXITCODE -eq 0) { throw "scripts-check passed a scenario list with an unescaped apostrophe: $out" }
        $global:LASTEXITCODE = 0    # the failure was the expected one
    } finally { Remove-Item $bad -ErrorAction SilentlyContinue }
    # The gates' own helpers (eng/lib.ps1): skipped tests are shown, a gate's facts reach summary.json.
    pwsh -NoProfile -File "$PSScriptRoot/lib-test.ps1"
    if ($LASTEXITCODE -ne 0) { throw 'lib-test failed' }
    # The pinned tools' lookup (eng/pinned-tools.ps1): a changed download refused, PATH only in CI at the pin.
    pwsh -NoProfile -File "$PSScriptRoot/tools-test.ps1"
    if ($LASTEXITCODE -ne 0) { throw 'tools-test failed' }
    # The converter that builds the guides (page and Markdown from one source), and that the built guides are current.
    pwsh -NoProfile -File "$PSScriptRoot/guides-test.ps1"
    if ($LASTEXITCODE -ne 0) { throw 'guides-test failed' }
    pwsh -NoProfile -File "$PSScriptRoot/guides.ps1" -Check
    if ($LASTEXITCODE -ne 0) { throw 'the guides are not what their sources build' }
    # The docs check's release-version part (the pages name CHANGELOG.md's newest release) still sees an old version.
    pwsh -NoProfile -File "$PSScriptRoot/docs-check-test.ps1"
    if ($LASTEXITCODE -ne 0) { throw 'docs-check-test failed' }
}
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
