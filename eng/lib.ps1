# Shared helpers for the gate scripts. Dot-source this file.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:RepoRoot = Split-Path -Parent $PSScriptRoot
$script:Failures = [System.Collections.Generic.List[string]]::new()
# What each step did, for artifacts/gates/<gate>/summary.json (read by agents instead of the scrollback).
# The names start with Relight on purpose: the gate scripts share this scope, and PowerShell names are
# not case-sensitive ($results in verify.ps1 once overwrote a list called Results).
$script:RelightStepResults = [System.Collections.Generic.List[object]]::new()
$script:RelightGateName = if ($MyInvocation.PSCommandPath) { [IO.Path]::GetFileNameWithoutExtension($MyInvocation.PSCommandPath) } else { 'gate' }
$script:RelightOnlySteps = @()
# A gate's own facts for summary.json (verify's coverage floor and what was measured): Set-GateFact.
$script:RelightGateFacts = [ordered]@{}

# PowerShell from Homebrew sets DOTNET_ROOT to its own .NET. Tools that load projects (the formatter's
# full check) then use that runtime instead of the one holding the SDK global.json pins, load no
# references and check whitespace only, while still reporting success. Point DOTNET_ROOT at the
# installation that holds the pinned SDK.
$pinnedSdk = (Get-Content -Raw (Join-Path $script:RepoRoot 'global.json') | ConvertFrom-Json).sdk.version
$sdkLine = @(Push-Location $script:RepoRoot; dotnet --list-sdks 2>$null; Pop-Location) | Where-Object { $_ -like "$pinnedSdk *" } | Select-Object -First 1
if ($sdkLine -match '\[(.+)\]$') { $env:DOTNET_ROOT = Split-Path -Parent $Matches[1] }

# A summary from an earlier run must never be read as this run's: it is removed when a gate starts.
Remove-Item -LiteralPath (Join-Path $script:RepoRoot "artifacts/gates/$($script:RelightGateName)/summary.json") -ErrorAction SilentlyContinue

# RELIGHT_ACCEPT_SNAPSHOTS=1 makes every snapshot test pass by writing the new output over the accepted
# one: a gate run with it set proves nothing (H-T4). The gates run this first and stop at once if it fails,
# before any test could overwrite an accepted snapshot.
function Assert-NoSnapshotAccepting {
    if ($env:RELIGHT_ACCEPT_SNAPSHOTS) {
        throw "RELIGHT_ACCEPT_SNAPSHOTS is set ('$($env:RELIGHT_ACCEPT_SNAPSHOTS)'): every snapshot test would accept whatever it gets. Unset it and run the gate again; accept reviewed snapshots with dotnet test only."
    }
}

# Runs only the named steps of this gate (for iterating on one failure). The last line then says so:
# a run of some steps is never a pass of the gate.
function Use-Only {
    param([string[]]$Names)
    $script:RelightOnlySteps = @($Names | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Get-GateFolder {
    $folder = Join-Path $script:RepoRoot "artifacts/gates/$($script:RelightGateName)"
    New-Item -ItemType Directory -Force $folder | Out-Null
    return $folder
}

# Records one fact of this gate for summary.json's "facts" (M5c/E7: the coverage floor used was only in a step's name).
function Set-GateFact {
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)]$Value)
    $script:RelightGateFacts[$Name] = $Value
}

# The test runner's summary in English, so its counts below can be read on a Windows in another language
# (a translated summary would hide skipped tests). Steps marked -Tests also fail when no count was read. It is set for
# the process: a gate started from an interactive pwsh leaves that session's dotnet in English (harmless).
$env:DOTNET_CLI_UI_LANGUAGE = 'en'

# No usage data leaves a gate: dotnet's own, the test platform's that xunit.v3 brings with it
# (Microsoft.Testing.Extensions.Telemetry, which sends through Application Insights unless switched off), and
# PowerShell's, which every pwsh a gate starts sends at its start (seen 2026-12-19: the pre-push tests' pwsh
# reached dc.services.visualstudio.com). Set for the process, like the language above, so every child inherits
# it; CI sets the same in its jobs. docs/dependencies.md.
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:TESTINGPLATFORM_TELEMETRY_OPTOUT = '1'
$env:POWERSHELL_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

# Runs one named step. Quiet on success; on failure prints the step's output and remembers it.
# Every step's full output goes to artifacts/gates/<gate>/<step>.log. -Tests: the step runs the test
# runner, whose summary ("total: N") must be found, or the step fails instead of counting nothing.
function Step {
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][scriptblock]$Action, [switch]$Tests)
    if ($script:RelightOnlySteps.Count -gt 0 -and $Name -notin $script:RelightOnlySteps) {
        $script:RelightStepResults.Add([ordered]@{ name = $Name; status = 'not-run'; seconds = 0; log = $null; firstLines = $null; skippedTests = 0 })
        return
    }
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $global:LASTEXITCODE = 0
    $ok = $true
    # Output is collected line by line, so what a step printed before it threw is kept in its log.
    $lines = [System.Collections.Generic.List[string]]::new()
    try { & $Action 2>&1 | ForEach-Object { $lines.Add("$_") } } catch { $lines.Add("$_"); $lines.Add($_.ScriptStackTrace); $ok = $false }
    # The summary is read without colour codes: on GitHub's Windows machines the runner writes "ESC[m  total: N".
    $plain = @($lines -replace '\x1b\[[0-9;]*[A-Za-z]', '')
    if ($Tests -and $ok -and -not ($plain -match '^\s*total:\s*\d+\s*$')) {
        $lines.Add("The test runner's summary was not found (no 'total: N' line), so skipped tests could not be counted.")
        $lines.Add('Is its output in another language? lib.ps1 sets DOTNET_CLI_UI_LANGUAGE=en for it.')
        $ok = $false
    }
    $output = ($lines -join "`n") + "`n"
    if ($LASTEXITCODE -ne 0) { $ok = $false }
    $seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1)
    $log = Join-Path (Get-GateFolder) (($Name -replace '[^A-Za-z0-9]+', '-').Trim('-') + '.log')
    Set-Content -LiteralPath $log -Value $output
    $status = 'ok'
    # The test runner's own count ("  skipped: 4" in its summary, once per test project): the step is still ok, but
    # its line and the summary say so, so tests that did not run are never read as tests that passed (M6/T12).
    $skippedTests = 0
    foreach ($m in [regex]::Matches(($plain -join "`n"), '(?m)^\s*skipped:\s*(\d+)\s*$')) { $skippedTests += [int]$m.Groups[1].Value }
    if ($ok -and $output -cmatch '(?m)^.*SKIPPED.*$') {
        # A step that could not run says so here, so it is never mistaken for a pass.
        $status = 'skip'
        Write-Host ("  skip  {0}: {1}" -f $Name, $Matches[0].Trim())
    } elseif ($ok -and $skippedTests -gt 0) {
        Write-Host ("  ok    {0} ({1}s; {2} test(s) skipped: see {3})" -f $Name, $seconds, $skippedTests, [IO.Path]::GetRelativePath($script:RepoRoot, $log))
    } elseif ($ok) {
        Write-Host ("  ok    {0} ({1}s)" -f $Name, $seconds)
    } else {
        $status = 'fail'
        Write-Host ("  FAIL  {0} ({1}s)" -f $Name, $seconds)
        Write-Host $output
        $script:Failures.Add($Name)
    }
    $first = @(($output -split "`r?`n") | Where-Object { $_.Trim() } | Select-Object -First 12) -join "`n"
    $script:RelightStepResults.Add([ordered]@{ name = $Name; status = $status; seconds = $seconds; log = [IO.Path]::GetRelativePath($script:RepoRoot, $log); firstLines = $(if ($status -eq 'ok') { $null } else { $first }); skippedTests = $skippedTests })
}

# Writes artifacts/gates/<gate>/summary.json: the gate, whether it passed, and each step.
function Write-Summary {
    $summary = [ordered]@{
        gate = $script:RelightGateName
        passed = $script:Failures.Count -eq 0 -and $script:RelightOnlySteps.Count -eq 0
        only = $(if ($script:RelightOnlySteps.Count -gt 0) { $script:RelightOnlySteps } else { $null })
        failed = @($script:Failures)
        facts = $script:RelightGateFacts
        steps = @($script:RelightStepResults)
    }
    $summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path (Get-GateFolder) 'summary.json')
}

# Ends the script with the real result: exit 1 if any step failed.
function Complete {
    param([Parameter(Mandatory)][string]$Gate)
    # A step name given to -Only that this gate does not have is a mistake, not a pass.
    $known = @($script:RelightStepResults | ForEach-Object { $_.name })
    foreach ($name in $script:RelightOnlySteps) {
        if ($name -notin $known) { $script:Failures.Add("no step called '$name' (steps: $($known -join ', '))") }
    }
    Write-Summary
    if ($script:Failures.Count -gt 0) {
        Write-Host ("{0}: FAILED ({1})" -f $Gate, ($script:Failures -join ', '))
        exit 1
    }
    if ($script:RelightOnlySteps.Count -gt 0) {
        Write-Host ("{0}: the selected steps passed ({1}); this is not a pass of the whole gate" -f $Gate, ($script:RelightOnlySteps -join ', '))
        exit 0
    }
    Write-Host ("{0}: passed" -f $Gate)
    exit 0
}

# The format step of check and verify. `dotnet format --no-restore` needs every project's restore data
# (obj/project.assets.json): on a fresh clone there is none, and the formatter then reports ~1400
# CS0246 errors instead of formatting problems. Restore first when any project has none.
# Right after a publish (eng/pack.ps1) the restore data can be the publish's: the formatter then
# loads no references, checks whitespace only, and still says nothing is wrong. Restore and retry.
function Invoke-FormatCheck {
    $projects = @(Select-Xml -LiteralPath (Join-Path $script:RepoRoot 'Relight.slnx') -XPath '//Project' | ForEach-Object { $_.Node.Path })
    $missing = @($projects | Where-Object { -not (Test-Path -LiteralPath (Join-Path $script:RepoRoot (Join-Path (Split-Path -Parent $_) 'obj/project.assets.json'))) })
    if ($projects.Count -eq 0 -or $missing.Count -gt 0) {
        Write-Output "restoring first: no restore data for $($missing.Count) of $($projects.Count) project(s) (a fresh clone?)"
        dotnet restore Relight.slnx -v q --nologo | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'dotnet restore failed.' }
    }
    $out = dotnet format Relight.slnx --verify-no-changes --no-restore 2>&1 | Out-String
    $code = $LASTEXITCODE
    if ($out -match 'Required references did not load') {
        dotnet restore Relight.slnx -v q --nologo | Out-Null
        $out = dotnet format Relight.slnx --verify-no-changes --no-restore 2>&1 | Out-String
        $code = $LASTEXITCODE
        if ($out -match 'Required references did not load') { throw "The formatter could not load the projects' references even after a restore:`n$out" }
    }
    Write-Output $out
    $global:LASTEXITCODE = $code
}

# The tests of the eng scripts, one step of check and of verify. Verify had no such step until 2026-12-19, so CI
# (which runs verify only) never ran them: scripts-check, lib-test, tools-test, guides-test, the guides' freshness
# and docs-check-test.
function Invoke-EngScriptTests {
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
    # The gates' own helpers (this file): skipped tests are shown, a gate's facts reach summary.json.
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

# Problems with a `dotnet list package --vulnerable --format json` report, one line each; nothing when every one of
# $Projects projects was checked and none has a vulnerable package. Until 2026-12-19 the audit only looked for the
# words "has the following vulnerable packages", so a run that could not reach nuget.org passed (seen: "Unable to
# load the service index", exit 1, and the step said ok).
function Test-VulnerabilityReport {
    param([string]$Json, [int]$ExitCode, [int]$Projects)
    # A property of a JSON object, or nothing when it is absent (strict mode refuses a missing one).
    function Get-JsonValue { param($Object, [string]$Name) if ($null -ne $Object) { $p = $Object.PSObject.Properties[$Name]; if ($p) { $p.Value } } }
    $problems = @()
    try { $report = $Json | ConvertFrom-Json -ErrorAction Stop } catch { return @("the report is not JSON (exit $ExitCode): $($Json.Trim())") }
    if ($ExitCode -ne 0) { $problems += "dotnet list package exited with $ExitCode" }
    foreach ($item in @(Get-JsonValue $report 'problems')) { $problems += "$($item.level): $($item.text)" }
    $listed = @(Get-JsonValue $report 'projects')
    if ($listed.Count -ne $Projects) { $problems += "$($listed.Count) project(s) were checked, not the solution's $Projects" }
    foreach ($project in $listed) {
        foreach ($framework in @(Get-JsonValue $project 'frameworks')) {
            foreach ($kind in 'topLevelPackages', 'transitivePackages') {
                foreach ($package in @(Get-JsonValue $framework $kind)) {
                    $found = @(Get-JsonValue $package 'vulnerabilities')
                    if ($found.Count -gt 0) {
                        $problems += "$(Split-Path -Leaf (Get-JsonValue $project 'path')): $(Get-JsonValue $package 'id') $(Get-JsonValue $package 'resolvedVersion') is vulnerable ($(($found | ForEach-Object { Get-JsonValue $_ 'severity' }) -join ', '))"
                    }
                }
            }
        }
    }
    $problems
}
