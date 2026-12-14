#!/usr/bin/env pwsh
# Checks the eng scripts themselves, on any machine:
#   1. every eng/*.ps1 parses without a syntax error;
#   2. every scenario of eng/loader-run.ps1 has the shape the Scenario function takes.
# Why 2: loader-run.ps1 runs only on Windows, so on the development Mac nothing executes its
# scenario list. Twice an apostrophe inside a single-quoted scenario name ("the game's ...") ended
# the name early; PowerShell then read the rest of that line and the next lines as more arguments
# of the same call, which is valid syntax, so the mistake stayed hidden until the script would
# first run on Windows and stop there (M5h, M6). The shape check sees it at once.
# Usage: pwsh eng/scripts-check.ps1 [-Path <a loader-run script>]   (the path is for this script's own test)
param([string]$Path = '')
$ErrorActionPreference = 'Stop'
$eng = $PSScriptRoot
$problems = [System.Collections.Generic.List[string]]::new()

foreach ($file in Get-ChildItem $eng -Filter '*.ps1') {
    $tokens = $null; $errors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$tokens, [ref]$errors)
    foreach ($e in $errors) { $problems.Add("$($file.Name):$($e.Extent.StartLineNumber): $($e.Message)") }
}

$run = if ($Path) { $Path } else { Join-Path $eng 'loader-run.ps1' }
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($run, [ref]$tokens, [ref]$errors)
foreach ($e in $errors) { $problems.Add("$(Split-Path -Leaf $run):$($e.Extent.StartLineNumber): $($e.Message)") }
$calls = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.CommandAst] -and $n.GetCommandName() -eq 'Scenario' }, $true))
$names = @{}
foreach ($call in $calls) {
    $at = "$(Split-Path -Leaf $run):$($call.Extent.StartLineNumber)"
    $e = $call.CommandElements
    # Scenario <name> <mode> { arrange } @(log has) $true|$false [-LogLacks @(...)]
    $shape = ($e.Count -eq 6 -or $e.Count -eq 8) `
        -and $e[1] -is [System.Management.Automation.Language.StringConstantExpressionAst] `
        -and $e[2] -is [System.Management.Automation.Language.StringConstantExpressionAst] `
        -and $e[3] -is [System.Management.Automation.Language.ScriptBlockExpressionAst] `
        -and $e[4] -is [System.Management.Automation.Language.ArrayExpressionAst] `
        -and $e[5] -is [System.Management.Automation.Language.VariableExpressionAst] -and $e[5].VariablePath.UserPath -in 'true', 'false'
    if ($shape -and $e.Count -eq 8) {
        $shape = $e[6] -is [System.Management.Automation.Language.CommandParameterAst] -and $e[6].ParameterName -eq 'LogLacks' `
            -and $e[7] -is [System.Management.Automation.Language.ArrayExpressionAst]
    }
    if (-not $shape) {
        $problems.Add("${at}: this Scenario call does not have the shape 'Scenario <name> <mode> { arrange } @(log has) `$true|`$false [-LogLacks @(...)]' ($($e.Count - 1) arguments). An apostrophe inside a single-quoted text must be doubled ('').")
        continue
    }
    if ($call.Extent.StartLineNumber -ne $call.Extent.EndLineNumber) { $problems.Add("${at}: a Scenario call runs over more than one line") }
    $name = $e[1].Value
    if ($names.ContainsKey($name)) { $problems.Add("${at}: a second scenario named '$name'") } else { $names[$name] = $true }
}
# Every line that starts with "Scenario " must be one of the calls found (none swallowed by another).
$lines = @(Get-Content $run | Where-Object { $_ -match '^\s*Scenario\s' })
if ($lines.Count -ne $calls.Count) { $problems.Add("$(Split-Path -Leaf $run): $($lines.Count) lines start with 'Scenario' but $($calls.Count) Scenario calls were parsed") }

if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Output "  $_" }
    Write-Output "scripts-check: FAILED ($($problems.Count))"
    exit 1
}
Write-Output "scripts-check: passed ($($calls.Count) scenarios in $(Split-Path -Leaf $run))"
