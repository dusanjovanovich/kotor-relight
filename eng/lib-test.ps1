#!/usr/bin/env pwsh
# Tests for eng/lib.ps1, the helpers of the gates (check, verify):
#   - a step whose test runner printed "skipped: N" is still "ok", but says so on its line and in summary.json
#     (M6/T12: four tests skip when the loader is not built, and the gate showed a plain "ok");
#   - a step that could not run ("SKIPPED: why") is a skip, as before;
#   - a gate's own facts (verify's coverage floor, M5c/E7) are written to summary.json;
#   - a step marked -Tests whose output has no "total: N" (a summary in another language) fails, so skipped tests
#     are never counted as none; colour codes in front of the summary's lines (the runner on GitHub's Windows
#     machines writes "ESC[m  total: N") do not hide it.
#   - a gate switches telemetry off (dotnet's, and the test platform's that xunit.v3 brings), whatever the shell set.
#   pwsh -NoProfile -File eng/lib-test.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$bad = @()
function Expect { param([bool]$Ok, [string]$What) if (-not $Ok) { $script:bad += $What } }
$pwsh = (Get-Process -Id $PID).Path
$name = 'lib-test-gate-' + $PID
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('relight-lib-test-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$gateFolder = Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts/gates/$name"
try {
    # A gate of three steps, as check.ps1 and verify.ps1 are written; its folder is named after the script.
    $gate = Join-Path $scratch "$name.ps1"
    Set-Content -LiteralPath $gate -Value @"
. '$($PSScriptRoot -replace "'", "''")/lib.ps1'
Set-GateFact 'coverageFloor' 85
Step 'some tests' -Tests { Write-Output 'Test run summary: Passed!'; Write-Output "``e[m  total: 10"; Write-Output "``e[m  skipped: 3"; Write-Output 'Test run summary: Passed!'; Write-Output '  skipped: 1' }
Step 'all tests' { Write-Output 'Test run summary: Passed!'; Write-Output '  total: 10'; Write-Output '  skipped: 0' }
Step 'not here' { Write-Output 'SKIPPED: the tool is not installed' }
Set-GateFact 'coveragePercent' 91.5
Complete 'lib-test'
"@
    $said = & $pwsh -NoProfile -File $gate 2>&1 | Out-String
    $code = $LASTEXITCODE
    Expect ($code -eq 0 -and $said -match 'lib-test: passed') "the gate did not pass: exit $code, '$said'"
    Expect ($said -match '(?m)^  ok    some tests \(.*4 test\(s\) skipped.*\)\s*$') "a step with skipped tests does not say so on its line: '$said'"
    Expect ($said -match '(?m)^  ok    all tests \([0-9.]+s\)\s*$') "a step without skipped tests does not read as before: '$said'"
    Expect ($said -match '(?m)^  skip  not here: SKIPPED: the tool is not installed\s*$') "a step that could not run is not shown as a skip: '$said'"

    $summaryPath = Join-Path $gateFolder 'summary.json'
    Expect (Test-Path -LiteralPath $summaryPath) 'no summary.json was written'
    if (Test-Path -LiteralPath $summaryPath) {
        $summary = Get-Content -Raw -LiteralPath $summaryPath | ConvertFrom-Json
        $steps = @{}; foreach ($s in $summary.steps) { $steps[$s.name] = $s }
        Expect ($summary.passed -eq $true) 'summary.json does not say the gate passed'
        Expect ($steps['some tests'].status -eq 'ok' -and $steps['some tests'].skippedTests -eq 4) "summary.json: 'some tests' should be ok with skippedTests 4: $($steps['some tests'] | ConvertTo-Json -Compress)"
        Expect ($steps['all tests'].skippedTests -eq 0) "summary.json: 'all tests' should have skippedTests 0"
        Expect ($steps['not here'].status -eq 'skip') "summary.json: 'not here' should be a skip"
        Expect ($summary.PSObject.Properties.Name -contains 'facts' -and $summary.facts.coverageFloor -eq 85 -and $summary.facts.coveragePercent -eq 91.5) "summary.json does not carry the gate's facts: $($summary | ConvertTo-Json -Compress -Depth 3)"
    }

    # A summary in another language: the step must fail, not pass with nothing skipped.
    $german = Join-Path $scratch "$name.ps1"
    Set-Content -LiteralPath $german -Value @"
. '$($PSScriptRoot -replace "'", "''")/lib.ps1'
Step 'deutsche tests' -Tests { Write-Output 'Zusammenfassung des Testlaufs: Erfolgreich!'; Write-Output '  gesamt: 10'; Write-Output '  übersprungen: 3' }
Step 'no tests here' { Write-Output 'nothing to count' }
Complete 'lib-test'
"@
    $said = & $pwsh -NoProfile -File $german 2>&1 | Out-String
    $code = $LASTEXITCODE
    Expect ($code -ne 0 -and $said -match '(?m)^  FAIL  deutsche tests' -and $said -match "summary was not found") "a test step without a readable summary did not fail: exit $code, '$said'"
    Expect ($said -match '(?m)^  ok    no tests here') "a step not marked -Tests must not need a summary: '$said'"

    # Telemetry off: every gate switches off the usage data dotnet and the test platform (through xunit.v3) would send,
    # also on a machine whose shell does not (CI). The variables are cleared here so the shell's own cannot hide a gap.
    $names = 'DOTNET_CLI_TELEMETRY_OPTOUT', 'TESTINGPLATFORM_TELEMETRY_OPTOUT', 'POWERSHELL_TELEMETRY_OPTOUT', 'DOTNET_NOLOGO'
    $saved = @{}; foreach ($n in $names) { $saved[$n] = [Environment]::GetEnvironmentVariable($n); [Environment]::SetEnvironmentVariable($n, $null) }
    try {
        $quiet = Join-Path $scratch "$name.ps1"
        Set-Content -LiteralPath $quiet -Value @"
. '$($PSScriptRoot -replace "'", "''")/lib.ps1'
Write-Output "telemetry: `$env:DOTNET_CLI_TELEMETRY_OPTOUT `$env:TESTINGPLATFORM_TELEMETRY_OPTOUT `$env:POWERSHELL_TELEMETRY_OPTOUT `$env:DOTNET_NOLOGO"
"@
        $said = & $pwsh -NoProfile -File $quiet 2>&1 | Out-String
        Expect ($said -match '(?m)^telemetry: 1 1 1 1\s*$') "a gate does not switch telemetry off (DOTNET_CLI_TELEMETRY_OPTOUT, TESTINGPLATFORM_TELEMETRY_OPTOUT, POWERSHELL_TELEMETRY_OPTOUT, DOTNET_NOLOGO): '$said'"
    } finally {
        foreach ($n in $names) { [Environment]::SetEnvironmentVariable($n, $saved[$n]) }
    }

    # The dependency audit (Test-VulnerabilityReport): it passes only when every project was checked and none is
    # vulnerable. Until 2026-12-19 an unreachable nuget.org passed (the old check looked for one sentence only).
    . "$PSScriptRoot/lib.ps1"
    $clean = '{"version":1,"projects":[{"path":"/r/a.csproj"},{"path":"/r/b.csproj"}]}'
    Expect (@(Test-VulnerabilityReport -Json $clean -ExitCode 0 -Projects 2).Count -eq 0) 'the audit: a clean report of both projects was not a pass'
    $offline = '{"version":1,"problems":[{"project":"/r/a.csproj","level":"error","text":"Unable to load the service index for source https://api.nuget.org/v3/index.json."}]}'
    $said = @(Test-VulnerabilityReport -Json $offline -ExitCode 1 -Projects 2) -join "`n"
    Expect ($said -match 'Unable to load the service index' -and $said -match 'exited with 1') "the audit: an unreachable source was not a failure: '$said'"
    Expect (@(Test-VulnerabilityReport -Json $clean -ExitCode 0 -Projects 3).Count -gt 0) 'the audit: a project left out was not a failure'
    $vulnerable = '{"version":1,"projects":[{"path":"/r/a.csproj","frameworks":[{"framework":"net10.0","transitivePackages":[{"id":"Some.Package","resolvedVersion":"1.0.0","vulnerabilities":[{"severity":"High","advisoryurl":"https://example.invalid"}]}]}]},{"path":"/r/b.csproj"}]}'
    $said = @(Test-VulnerabilityReport -Json $vulnerable -ExitCode 0 -Projects 2) -join "`n"
    Expect ($said -match 'Some\.Package 1\.0\.0 is vulnerable \(High\)') "the audit: a vulnerable transitive package was not named: '$said'"
    Expect (@(Test-VulnerabilityReport -Json 'error: not json' -ExitCode 1 -Projects 2).Count -gt 0) 'the audit: output that is not JSON was not a failure'
} finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $gateFolder -Recurse -Force -ErrorAction SilentlyContinue
}
if ($bad.Count -gt 0) {
    Write-Output 'lib-test: FAILED'
    $bad | ForEach-Object { Write-Output "  $_" }
    exit 1
}
Write-Output 'lib-test: all passed'
exit 0
