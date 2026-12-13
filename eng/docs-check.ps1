#!/usr/bin/env pwsh
# Checks the documentation: every relative link points at a file that exists, and every
# how-it-works chapter has a diagram and a "How we know" section.
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
$problems = @()
$files = Get-ChildItem -Recurse -Filter *.md -Path . | Where-Object { $_.FullName -notmatch '[\\/](bin|obj|artifacts|node_modules|build)[\\/]' }
foreach ($file in $files) {
    $text = Get-Content $file.FullName -Raw
    $text = [regex]::Replace($text, '(?s)```.*?```', '')
    foreach ($match in [regex]::Matches($text, '\[[^\]]*\]\(([^)\s]+)\)')) {
        $target = $match.Groups[1].Value
        if ($target -match '^(https?:|mailto:|#)') { continue }
        $path = Join-Path $file.DirectoryName ($target -replace '#.*$', '')
        if (-not (Test-Path $path)) { $problems += "$($file.FullName.Substring($RepoRoot.Length + 1)): broken link $target" }
    }
}
foreach ($chapter in Get-ChildItem docs/how-it-works -Filter '[0-9]*.md' -ErrorAction SilentlyContinue) {
    $text = Get-Content $chapter.FullName -Raw
    if ($text -notmatch '```') { $problems += "$($chapter.Name): no diagram" }
    if ($text -notmatch '(?m)^#+ How we know') { $problems += "$($chapter.Name): no 'How we know' section" }
}
if ($problems) { $problems | ForEach-Object { Write-Output $_ }; throw "$($problems.Count) documentation problem(s)." }
Write-Output "$($files.Count) markdown files checked."
