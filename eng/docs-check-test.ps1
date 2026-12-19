#!/usr/bin/env pwsh
# Tests for the release-version part of eng/docs-check.ps1 (Test-ReleaseVersion): on a copy of the pages it reads,
# in a temporary folder, each case changes one thing and expects the check to see it, or to let it be.
#   pwsh -NoProfile -File eng/docs-check-test.ps1
. "$PSScriptRoot/docs-check.ps1" -NoRun
$bad = @()
$real = Split-Path -Parent $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) "relight-docs-check-test-$PID"

# A fresh copy of CHANGELOG.md and every file the check reads, then the edit of the case; returns the problems.
function Invoke-Case {
    param([scriptblock]$Edit)
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    foreach ($name in @('CHANGELOG.md') + @($script:ReleasePlaces | ForEach-Object File) | Sort-Object -Unique) {
        $to = Join-Path $work $name
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $to) | Out-Null
        Copy-Item -LiteralPath (Join-Path $real $name) -Destination $to
    }
    if ($Edit) { & $Edit }
    $md = @(Get-ChildItem -LiteralPath $work -Recurse -Filter *.md | ForEach-Object FullName)
    @(Test-ReleaseVersion $work $md)
}
# Replaces the first occurrence of $Old in a copied file; the case fails loudly when the text is not there.
function Edit-Copy {
    param([string]$Name, [string]$Old, [string]$New)
    $path = Join-Path $work $Name
    $text = Get-Content -Raw -LiteralPath $path
    $at = $text.IndexOf($Old, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "the test's text '$Old' is not in $Name" }
    Set-Content -NoNewline -LiteralPath $path -Value ($text.Substring(0, $at) + $New + $text.Substring($at + $Old.Length))
}
function Expect {
    param([string]$What, [object[]]$Problems, [string[]]$Want)
    $Problems = @($Problems | Where-Object { $_ })
    $text = $Problems -join "`n"
    if (-not $Want) { if ($Problems.Count) { $script:bad += "${What}: wanted no problem, got:`n      $($text -replace "`n", "`n      ")" } return }
    foreach ($w in $Want) { if (-not $text.Contains($w)) { $script:bad += "${What}: wanted a problem with '$w', got:`n      $($text -replace "`n", "`n      ")" } }
}

try {
    $latest = Get-LatestRelease $real
    $old = '0.9.0'
    Expect 'the real pages' (Invoke-Case $null) @()
    Expect "README's release line names an older version" (Invoke-Case { Edit-Copy 'README.md' "**Latest release: $latest.**" "**Latest release: $old.**" }) @("README.md: the latest release line names $old, not $latest")
    Expect 'a dated history line naming an older version is history' (Invoke-Case { Edit-Copy 'README.md' "**Latest release: $latest.**" "**Latest release: $latest.** Version $old was released on 2026-12-01." }) @()
    Expect 'the known limits heading names an older version' (Invoke-Case { Edit-Copy 'docs/known-issues.md' "## Known limits of $latest" "## Known limits of $old" }) @("docs/known-issues.md: the known limits heading names $old")
    $anchor = 'known-limits-of-' + $latest.Replace('.', '')
    Expect "SUPPORT.md links to an older version's known limits" (Invoke-Case { Edit-Copy 'SUPPORT.md' "#$anchor)" '#known-limits-of-090)' }) @('SUPPORT.md: links to #known-limits-of-090')
    Expect 'a guide title in eng/guides.ps1 names an older version' (Invoke-Case { Edit-Copy 'eng/guides.ps1' "Title = 'Relight ${latest}: guide for AMD" "Title = 'Relight ${old}: guide for AMD" }) @("eng/guides.ps1: the guide titles names $old")
    Expect "a guide's source names an older version in its title" (Invoke-Case { Edit-Copy 'docs/guides/src/nvidia.md' "# Relight $latest with" "# Relight $old with" }) @("docs/guides/src/nvidia.md: the title names $old")
    Expect "the README's release line was reworded" (Invoke-Case { Edit-Copy 'README.md' "**Latest release: $latest.**" "**Newest: $latest.**" }) @('README.md: the latest release line was found 0 time(s)')
    Expect 'a new release in the changelog, the pages not yet updated' (Invoke-Case { Edit-Copy 'CHANGELOG.md' '## [Unreleased]' "## [Unreleased]`n`n## [9.9.9] - 2027-01-01" }) @(
        "README.md: the latest release line names $latest, not 9.9.9", "ARCHITECTURE.md: the State line names $latest, not 9.9.9",
        "docs/guides/src/intel.md: the title names $latest, not 9.9.9", 'SUPPORT.md: links to #known-limits-of-')
    Expect "the internals' State line names an older version" (Invoke-Case { Edit-Copy 'docs/internals.md' "State: version $latest " "State: version $old " }) @("docs/internals.md: the State line names $old")
    Expect "the security page's latest scan names an older version" (Invoke-Case { Edit-Copy 'docs/security.md' "The latest scan is of $latest," "The latest scan is of $old," }) @("docs/security.md: the latest scan line names $old")
    Expect "a release candidate's own section is not a release" (Invoke-Case { Edit-Copy 'CHANGELOG.md' '## [Unreleased]' "## [Unreleased]`n`n## [9.9.9-rc.1] - 2027-01-01" }) @()
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

if ($bad.Count -gt 0) {
    Write-Output 'docs-check-test: FAILED'
    $bad | ForEach-Object { Write-Output "  $_" }
    exit 1
}
Write-Output 'docs-check-test: all passed'
exit 0
