#!/usr/bin/env pwsh
# Supply-chain checks, run by verify. Both need what the dependency audit already needs (the network,
# or gitleaks installed); what cannot be checked says SKIPPED, never passes silently.
#   -Check age      every NuGet package in the committed lock files was published at least
#                   3 days ago (a fresh, possibly hijacked release gets time to be noticed)
#   -Check secrets  gitleaks over the whole git history (brew install gitleaks)
#   $env:RELIGHT_PACKAGE_MIN_DAYS   another minimum, for proving the check fails
param([Parameter(Mandatory)][ValidateSet('age', 'secrets')][string]$Check)
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot

if ($Check -eq 'secrets') {
    if (-not (Get-Command gitleaks -ErrorAction SilentlyContinue)) { Write-Output 'secret scan: SKIPPED (gitleaks is not installed: brew install gitleaks)'; exit 0 }
    gitleaks git --help *> $null
    if ($LASTEXITCODE -ne 0) { Write-Output 'secret scan: SKIPPED (this gitleaks has no "git" command: brew upgrade gitleaks)'; exit 0 }
    $output = gitleaks git . --redact --no-banner --exit-code 1 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { Write-Output $output; throw 'gitleaks found something that looks like a secret (shown redacted above).' }
    Write-Output 'secret scan: no leaks in the history'
    exit 0
}

$minimum = if ($env:RELIGHT_PACKAGE_MIN_DAYS) { [int]$env:RELIGHT_PACKAGE_MIN_DAYS } else { 3 }
$packages = @{}
foreach ($lock in git ls-files '*packages.lock.json') {
    $json = Get-Content $lock -Raw | ConvertFrom-Json -AsHashtable
    foreach ($framework in $json['dependencies'].Values) {
        foreach ($entry in $framework.GetEnumerator()) {
            if ($entry.Value['type'] -ne 'Project' -and $entry.Value['resolved']) { $packages["$($entry.Key)/$($entry.Value['resolved'])"] = $true }
        }
    }
}
# Publication dates never change: remember them between runs.
$cacheFile = Join-Path $RepoRoot 'artifacts/gates/nuget-published.json'
$cache = if (Test-Path $cacheFile) { Get-Content $cacheFile -Raw | ConvertFrom-Json -AsHashtable } else { @{} }
$young = @()
foreach ($key in ($packages.Keys | Sort-Object)) {
    if (-not $cache.ContainsKey($key)) {
        $id, $version = $key -split '/'
        try {
            $leaf = Invoke-RestMethod -TimeoutSec 20 "https://api.nuget.org/v3/registration5-gz-semver2/$($id.ToLowerInvariant())/$($version.ToLowerInvariant()).json"
            $cache[$key] = ([datetimeoffset]$leaf.published).ToString('o')
        } catch {
            New-Item -ItemType Directory -Force (Split-Path $cacheFile) | Out-Null
            $cache | ConvertTo-Json | Set-Content $cacheFile
            Write-Output "package age: SKIPPED (nuget.org could not be asked about ${key}: $($_.Exception.Message))"
            exit 0
        }
    }
    $age = ([datetimeoffset]::UtcNow - [datetimeoffset]::Parse($cache[$key], [Globalization.CultureInfo]::InvariantCulture)).TotalDays
    if ($age -lt $minimum) { $young += "$key was published $([math]::Round($age, 1)) days ago" }
}
New-Item -ItemType Directory -Force (Split-Path $cacheFile) | Out-Null
$cache | ConvertTo-Json | Set-Content $cacheFile
if ($young) { $young | ForEach-Object { Write-Output $_ }; throw "Packages younger than $minimum days. Wait, or pin the previous version in Directory.Packages.props." }
Write-Output "package age: all $($packages.Count) packages are at least $minimum days old"
exit 0
