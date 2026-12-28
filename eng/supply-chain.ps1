#!/usr/bin/env pwsh
# Supply-chain checks, run by verify. They need the network or a tool; what cannot be checked says
# SKIPPED, never passes silently.
#   -Check age        every NuGet package in the committed lock files was published at least
#                     3 days ago (a fresh, possibly hijacked release gets time to be noticed)
#   -Check secrets    gitleaks over the whole git history
#   -Check workflows  actionlint and zizmor over .github (zizmor's online audits too when GH_TOKEN is set)
# Each tool is the pinned copy in artifacts/tools/<name>/ (`pwsh eng/tools.ps1 -Name gitleaks,actionlint,zizmor`),
# its download hashed against the pin again before each use; a copy on PATH only in CI, at the pinned version
# (eng/pinned-tools.ps1).
#   $env:RELIGHT_REQUIRE_TOOLS      tools that must be found (comma-separated, e.g. gitleaks): a missing
#                                   one fails instead of SKIPPED. CI sets it.
#   $env:RELIGHT_REQUIRE_NUGET_AGE  1: the age check fails when nuget.org cannot be asked, instead of SKIPPED.
#                                   CI and the release build set it.
#   $env:RELIGHT_PACKAGE_MIN_DAYS   another minimum, for proving the age check fails
param([Parameter(Mandatory)][ValidateSet('age', 'secrets', 'workflows')][string]$Check)
. "$PSScriptRoot/lib.ps1"
. "$PSScriptRoot/pinned-tools.ps1"
Set-Location $RepoRoot

# The checked pinned copy, else in CI a PATH copy at the pinned version, else $null. A copy that is not the
# pinned file throws: the step fails, whatever RELIGHT_REQUIRE_TOOLS says.
function Find-Tool([string]$Tool) { return Resolve-PinnedTool -Tool $Tool -Root $RepoRoot }

# A tool that is not there: SKIPPED, unless RELIGHT_REQUIRE_TOOLS names it.
function Skip-Missing([string]$Tool, [string]$What) {
    $required = @("$env:RELIGHT_REQUIRE_TOOLS" -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if ($Tool -in $required) { throw "${What}: $Tool is required here (RELIGHT_REQUIRE_TOOLS) and was not found. Run: pwsh eng/tools.ps1 -Name $Tool" }
    Write-Output "${What}: SKIPPED ($Tool is not installed: pwsh eng/tools.ps1 -Name $Tool; a copy on PATH counts only in CI)"
}

if ($Check -eq 'secrets') {
    $gitleaks = Find-Tool 'gitleaks'
    if (-not $gitleaks) { Skip-Missing 'gitleaks' 'secret scan'; exit 0 }
    & $gitleaks git --help *> $null
    if ($LASTEXITCODE -ne 0) { throw "secret scan: $gitleaks has no ""git"" command; use the pinned one: pwsh eng/tools.ps1 -Name gitleaks" }
    Write-Output "secret scan: $gitleaks ($((& $gitleaks version 2>&1 | Out-String).Trim()))"
    # gitleaks' own log options, and what a merge itself changed: plain `git log -p` shows nothing for a merge.
    $output = & $gitleaks git . '--log-opts=--full-history --all --diff-merges=remerge' --redact --no-banner --exit-code 1 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { Write-Output $output; throw 'gitleaks found something that looks like a secret (shown redacted above).' }
    Write-Output 'secret scan: no leaks in the history'
    exit 0
}

if ($Check -eq 'workflows') {
    $failed = @()
    $actionlint = Find-Tool 'actionlint'
    if ($actionlint) {
        Write-Output "actionlint: $actionlint ($((& $actionlint -version 2>&1 | Select-Object -First 1)))"
        & $actionlint -no-color 2>&1 | ForEach-Object { Write-Output "$_" }
        if ($LASTEXITCODE -ne 0) { $failed += 'actionlint' } else { Write-Output 'actionlint: no problems' }
    } else { Skip-Missing 'actionlint' 'actionlint' }
    $zizmor = Find-Tool 'zizmor'
    if ($zizmor) {
        # Online (known-vulnerable actions, impostor commits) only with a token: CI passes github.token.
        [string[]]$mode = @()
        if (-not $env:GH_TOKEN) { $mode = @('--offline') }
        Write-Output "zizmor: $zizmor ($((& $zizmor --version 2>&1 | Out-String).Trim()), $(if ($mode) { 'offline' } else { 'online' }))"
        & $zizmor @mode --no-progress --color never .github 2>&1 | ForEach-Object { Write-Output "$_" }
        if ($LASTEXITCODE -ne 0) { $failed += 'zizmor' }
    } else { Skip-Missing 'zizmor' 'zizmor' }
    if ($failed) { throw "Workflow problems found by $($failed -join ' and ') (above)." }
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
            $why = "nuget.org could not be asked about ${key}: $($_.Exception.Message)"
            if ($env:RELIGHT_REQUIRE_NUGET_AGE -eq '1') { throw "package age: $why. It is required here (RELIGHT_REQUIRE_NUGET_AGE=1)." }
            Write-Output "package age: SKIPPED ($why)"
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
