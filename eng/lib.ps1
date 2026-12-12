# Shared helpers for the gate scripts. Dot-source this file.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:RepoRoot = Split-Path -Parent $PSScriptRoot
$script:Failures = [System.Collections.Generic.List[string]]::new()

# Runs one named step. Quiet on success; on failure prints the step's output and remembers it.
function Step {
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][scriptblock]$Action)
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $global:LASTEXITCODE = 0
    $ok = $true
    try { $output = & $Action 2>&1 | Out-String } catch { $output = "$_`n$($_.ScriptStackTrace)"; $ok = $false }
    if ($LASTEXITCODE -ne 0) { $ok = $false }
    $seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1)
    if ($ok -and $output -cmatch '(?m)^.*SKIPPED.*$') {
        # A step that could not run says so here, so it is never mistaken for a pass.
        Write-Host ("  skip  {0}: {1}" -f $Name, $Matches[0].Trim())
    } elseif ($ok) {
        Write-Host ("  ok    {0} ({1}s)" -f $Name, $seconds)
    } else {
        Write-Host ("  FAIL  {0} ({1}s)" -f $Name, $seconds)
        Write-Host $output
        $script:Failures.Add($Name)
    }
}

# Ends the script with the real result: exit 1 if any step failed.
function Complete {
    param([Parameter(Mandatory)][string]$Gate)
    if ($script:Failures.Count -gt 0) {
        Write-Host ("{0}: FAILED ({1})" -f $Gate, ($script:Failures -join ', '))
        exit 1
    }
    Write-Host ("{0}: passed" -f $Gate)
    exit 0
}
