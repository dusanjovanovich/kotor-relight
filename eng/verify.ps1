#!/usr/bin/env pwsh
# The full gate, before a merge: everything in check, plus coverage, end-to-end tests,
# a dependency audit, the native build and fuzzing (when the toolchains are installed) and a docs check.
# Usage: pwsh eng/verify.ps1 [-Floor 80] [-Only 'docs,package age']
# Each step's output: artifacts/gates/verify/<step>.log; the overview: artifacts/gates/verify/summary.json.
param([int]$Floor = 80, [switch]$NoExit, [string[]]$Only = @())
# A lower floor is a weaker gate: -Floor may raise it, never lower it (raise the default here, with a reason).
if ($Floor -lt 80 -or $Floor -gt 100) {
    Write-Host "verify: -Floor $Floor refused. The coverage floor is 80% at least (and 100% at most); a lower one would weaken the gate."
    exit 2
}
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
Use-Only $Only

Step 'snapshots not being accepted' { Assert-NoSnapshotAccepting }
if ($Failures.Count -gt 0) { Complete 'verify' } # stop before a test could overwrite an accepted snapshot
$results = Join-Path $RepoRoot 'artifacts/coverage'

# The native build comes first: the .NET build embeds the loader it produces.
Step 'native build' { & "$PSScriptRoot/native.ps1" }
Step 'native fuzzing' { & "$PSScriptRoot/fuzz.ps1" -Seconds 25 }
Step 'loader run test' { & "$PSScriptRoot/loader-run.ps1" }
Step 'format' {
    # Right after a publish (eng/pack.ps1) the restore data can be the publish's: the formatter then
    # loads no references, checks whitespace only, and still says nothing is wrong. Restore and retry.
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
Step 'build' { dotnet build Relight.slnx --nologo -v q }
Step 'tests with coverage' {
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
            $lines = @($package.classes.class.lines.line)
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
    if ($percent -lt $Floor) { throw "Line coverage is $percent%, below the floor of $Floor%." }
}
Step 'end-to-end tests' { dotnet test --project tests/Relight.E2E --no-build }
Step 'no stray snapshots' {
    $received = Get-ChildItem -Recurse -Filter '*.received.txt' tests
    if ($received) { throw "Unreviewed snapshot output: $($received.Name -join ', ')" }
}
Step 'hook tests' { & "$PSScriptRoot/hooks-test.ps1" -Full }
Step 'dependency audit' {
    $report = dotnet list Relight.slnx package --vulnerable --include-transitive 2>&1 | Out-String
    if ($report -match 'has the following vulnerable packages') { throw $report }
}
Step 'docs' { & "$PSScriptRoot/docs-check.ps1" }
Step 'package age' { & "$PSScriptRoot/supply-chain.ps1" -Check age }
Step 'secret scan' { & "$PSScriptRoot/supply-chain.ps1" -Check secrets }
Step 'workflows' { & "$PSScriptRoot/supply-chain.ps1" -Check workflows }
if ($NoExit) { Write-Summary; if ($Failures.Count -gt 0) { exit 1 }; return }
Complete 'verify'
