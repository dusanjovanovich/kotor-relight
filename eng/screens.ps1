#!/usr/bin/env pwsh
# Renders the documentation screenshots in docs/screens/ from the real command line.
# Each *.tape file is a script for VHS (brew install vhs for the session; docs/contributing.md): it types a command into a terminal and
# saves a PNG. The commands run tests/Relight.Screens, which is the shipped drawing code pointed
# at a fake PC. Look at every PNG before committing it.
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
if (-not (Get-Command vhs -ErrorAction SilentlyContinue)) { Write-Output 'screens: SKIPPED (vhs is not installed: brew install vhs for this session, brew uninstall vhs after; docs/contributing.md)'; exit 0 }
dotnet build tests/Relight.Screens --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The screenshot driver did not build.' }
$failed = $false
foreach ($tape in Get-ChildItem docs/screens -Filter *.tape) {
    vhs $tape.FullName 2>&1 | Out-Null
    $png = [IO.Path]::ChangeExtension($tape.FullName, '.png')
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $png)) { Write-Output "  FAIL $($tape.Name)"; $failed = $true } else { Write-Output "  ok   $($tape.BaseName).png" }
}
Remove-Item docs/screens/*.gif -ErrorAction SilentlyContinue
if ($failed) { exit 1 }
exit 0
