#!/usr/bin/env pwsh
# Writes the GitHub account name into the repository. The owner is dusanjovanovich and the repository
# kotor-relight; this was run on 2026-12-13. It stays for a file that still carries the old placeholder
# (a branch made before that day, a draft written from an old copy), in exactly three forms:
#   github.com/OWNER/kotor-relight      OWNER/kotor-relight      @OWNER
# Nothing else is touched, and nothing is committed: read `git diff` afterwards, then commit.
# Running it again changes nothing and says so (exit 0): it is safe to run after every merge.
# Usage: pwsh eng/set-owner.ps1 [-Owner <github-login>] [-DryRun] [-Exclude <path prefix>,...]
param([string]$Owner = 'dusanjovanovich', [switch]$DryRun, [string[]]$Exclude = @())
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)

# GitHub's rule for a login: letters, digits and single hyphens, 1 to 39 long, no hyphen at either end.
if ($Owner -cnotmatch '^[A-Za-z0-9](?:[A-Za-z0-9]|-(?=[A-Za-z0-9])){0,38}$' -or $Owner -ceq 'OWNER') {
    Write-Output "set-owner: '$Owner' is not a GitHub login (letters, digits, single hyphens, at most 39; not the placeholder itself)."
    exit 1
}

# Where the placeholder may live. Files git ignores are left alone; so is this script.
$globs = ':(glob).github/**', ':(glob)*.md', ':(glob)docs/**', ':(glob)native/**/*.md', 'eng/pack.ps1', ':(glob)src/**/*.cs', ':(glob)src/**/*.csproj', 'Directory.Build.props'
$text = '.md', '.yml', '.yaml', '.cs', '.csproj', '.props', '.ps1', '.json', '.txt', ''
$files = @(git ls-files --cached --others --exclude-standard -- @globs | Sort-Object -Unique)
if ($LASTEXITCODE -ne 0) { Write-Output 'set-owner: git ls-files failed.'; exit 1 }
$prefixes = @($Exclude | ForEach-Object { $_ -split ',' } | Where-Object { $_ } | ForEach-Object { $_.Trim().TrimEnd('/') })
$files = @($files | Where-Object { $file = $_; -not @($prefixes | Where-Object { $file -ceq $_ -or $file.StartsWith("$_/", [StringComparison]::Ordinal) }) })

$slug = [regex]'(?<![A-Za-z0-9_.-])OWNER/kotor-relight(?![A-Za-z0-9_-])'
$mention = [regex]'(?<![A-Za-z0-9_.-])@OWNER(?![A-Za-z0-9_-])'
$plain = [Text.UTF8Encoding]::new($false)
$changed = @()
foreach ($file in $files) {
    if ([IO.Path]::GetExtension($file) -notin $text -or -not (Test-Path -LiteralPath $file -PathType Leaf)) { continue }
    $bytes = [IO.File]::ReadAllBytes($file)
    $head = [byte[]]@()
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $head = [byte[]](0xEF, 0xBB, 0xBF) }
    $old = $plain.GetString($bytes, $head.Length, $bytes.Length - $head.Length)
    $new = $mention.Replace($slug.Replace($old, "$Owner/kotor-relight"), "@$Owner")
    if ($new -ceq $old) { continue }
    $count = $slug.Matches($old).Count + $mention.Matches($old).Count
    if (-not $DryRun) { [IO.File]::WriteAllBytes($file, [byte[]]($head + $plain.GetBytes($new))) }
    $changed += "  $file ($count)"
}
if ($changed.Count -eq 0) {
    Write-Output 'set-owner: no placeholder left; nothing was changed.'
    exit 0
}
$changed | ForEach-Object { Write-Output $_ }
Write-Output ("set-owner: {0} {1} file(s) for '{2}'. Nothing was committed." -f $(if ($DryRun) { 'would change' } else { 'changed' }), $changed.Count, $Owner)
exit 0
