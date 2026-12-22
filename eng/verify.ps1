#!/usr/bin/env pwsh
# The full gate, on the pushed commit before a pull request is marked ready: everything in check, plus coverage, end-to-end tests,
# a dependency audit, the native build and the loader run (when the toolchain and Windows are there), a docs check, the
# leak gate and the supply-chain steps (package age, secret scan, workflow lint). The fuzzing
# runs in verify-full and in CI's native-host job on every pull request that changes code (since 2026-12-19).
# Usage: pwsh eng/verify.ps1 [-Floor 80] [-Only 'docs,package age']
# Each step's output: artifacts/gates/verify/<step>.log; the overview: artifacts/gates/verify/summary.json.
# The floor counts hand-written code only (generated files under obj/ are left out): 88 since 2026-12-16,
# when that measure was 89.2% on the Mac. Before, generated code was most of what was counted and the floor was 80.
param([int]$Floor = 88, [switch]$NoExit, [string[]]$Only = @())
# A lower floor is a weaker gate: -Floor may raise it, never lower it (raise the default here, with a reason).
if ($Floor -lt 88 -or $Floor -gt 100) {
    Write-Host "verify: -Floor $Floor refused. The coverage floor is 88% at least (and 100% at most); a lower one would weaken the gate."
    exit 2
}
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
Use-Only $Only
# The floor this run holds the coverage to, in summary.json for whoever reads it to decide a merge (M5c/E7).
Set-GateFact 'coverageFloor' $Floor

Step 'snapshots not being accepted' { Assert-NoSnapshotAccepting }
# The eng scripts' own tests, as in check (CI runs only verify: until 2026-12-19 they never ran there).
Step 'eng scripts' { Invoke-EngScriptTests }
if ($Failures.Count -gt 0) { Complete 'verify' } # stop before a test could overwrite an accepted snapshot
$results = Join-Path $RepoRoot 'artifacts/coverage'

# The native build comes first: the .NET build embeds the loader it produces.
Step 'native build' { & "$PSScriptRoot/native.ps1" }
Step 'loader run test' { & "$PSScriptRoot/loader-run.ps1" }
Step 'format' { Invoke-FormatCheck }
Step 'build' { dotnet build Relight.slnx --nologo -v q }
Step 'tests with coverage' -Tests {
    Remove-Item -Recurse -Force $results -ErrorAction SilentlyContinue
    foreach ($project in 'Relight.Core.Tests', 'Relight.Cli.Tests') {
        dotnet test --project "tests/$project" --no-build --coverage --coverage-output-format cobertura --coverage-output "$results/$project.xml"
        if ($LASTEXITCODE -ne 0) { return }
    }
}
Step "coverage floor ($Floor%)" {
    $covered = 0; $valid = 0; $seen = @{}
    foreach ($file in Get-ChildItem $results -Filter *.xml) {
        foreach ($package in ([xml](Get-Content $file.FullName)).coverage.packages.package) {
            # Shipped code only (the exact assembly names, case counts: Relight.TestKit is not shipped), and
            # each assembly once (take the report that covers it best).
            if ($package.name -cnotmatch '^(relight|Relight\.Core|Relight\.Infrastructure|Relight\.Infrastructure\.Windows)$') { continue }
            # Hand-written code only: the source generators' output (regex, JSON, LibraryImport) lives under obj/.
            # The paths are absolute and Windows writes backslashes, so both separators count.
            $lines = @($package.classes.class | Where-Object { $_.filename -notmatch '[\\/]obj[\\/](Debug|Release)[\\/]' } | ForEach-Object { $_.lines.line } | Where-Object { $_ })
            $hit = @($lines | Where-Object { [int]$_.hits -gt 0 }).Count
            if (-not $seen.ContainsKey($package.name) -or $seen[$package.name].Hit -lt $hit) {
                $seen[$package.name] = @{ Hit = $hit; All = $lines.Count }
            }
        }
    }
    foreach ($entry in $seen.GetEnumerator()) {
        $covered += $entry.Value.Hit; $valid += $entry.Value.All
        Write-Output ("{0}: {1}/{2}" -f $entry.Key, $entry.Value.Hit, $entry.Value.All)
    }
    if ($valid -eq 0) { throw 'No coverage data was produced.' }
    $percent = [math]::Round(100 * $covered / $valid, 1)
    Set-Content (Join-Path $results 'summary.txt') "$percent"
    Set-GateFact 'coveragePercent' $percent
    if ($percent -lt $Floor) { throw "Line coverage is $percent%, below the floor of $Floor%." }
}
Step 'end-to-end tests' -Tests { dotnet test --project tests/Relight.E2E --no-build }
Step 'no stray snapshots' {
    $received = Get-ChildItem -Recurse -Filter '*.received.txt' tests
    if ($received) { throw "Unreviewed snapshot output: $($received.Name -join ', ')" }
}
# The local editor set-up (.claude/ and its hook tests) is not in a public clone: there the step says so.
Step 'hook tests' {
    if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot '.claude/hooks')) -or -not (Test-Path -LiteralPath "$PSScriptRoot/hooks-test.ps1")) {
        Write-Output 'SKIPPED: no .claude/hooks or eng/hooks-test.ps1 here (the local editor set-up is not in a public clone)'
        return
    }
    & "$PSScriptRoot/hooks-test.ps1" -Full
}
# The eng scripts' own tests, as in check.
Step 'first-test script' { pwsh -NoProfile -File "$PSScriptRoot/first-test-test.ps1" }
Step 'sign script' { pwsh -NoProfile -File "$PSScriptRoot/sign-test.ps1" }
Step 'pre-push guard' {
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        Write-Output 'SKIPPED: git is not installed (the pre-push guard tests run git in temporary repositories)'
        return
    }
    pwsh -NoProfile -File "$PSScriptRoot/pre-push-test.ps1"
}
Step 'dependency audit' {
    # Every project checked against nuget.org and none vulnerable; an unreachable source fails (eng/lib.ps1).
    $json = dotnet list Relight.slnx package --vulnerable --include-transitive --format json 2>&1 | Out-String
    $code = $LASTEXITCODE
    $projects = @(Select-Xml -LiteralPath (Join-Path $RepoRoot 'Relight.slnx') -XPath '//Project').Count
    $problems = @(Test-VulnerabilityReport -Json $json -ExitCode $code -Projects $projects)
    if ($problems.Count -gt 0) { throw "dependency audit:`n  $($problems -join "`n  ")" }
    Write-Output "dependency audit: $projects project(s) checked, none vulnerable"
}
Step 'docs' { & "$PSScriptRoot/docs-check.ps1" }
# Nothing private in a tracked file (internal paths, this machine's names, addresses, image metadata),
# and the gate itself still catches a planted leak of each kind.
Step 'leak check' {
    & "$PSScriptRoot/leak-check.ps1"
    if ($LASTEXITCODE -eq 0) { & "$PSScriptRoot/leak-check.ps1" -SelfTest }
}
Step 'package age' { & "$PSScriptRoot/supply-chain.ps1" -Check age }
Step 'secret scan' { & "$PSScriptRoot/supply-chain.ps1" -Check secrets }
Step 'workflows' { & "$PSScriptRoot/supply-chain.ps1" -Check workflows }
if ($NoExit) { Write-Summary; if ($Failures.Count -gt 0) { exit 1 }; return }
Complete 'verify'
