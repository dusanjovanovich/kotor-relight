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

# The tapes type "relight ...": this wrapper, made fresh each time under artifacts/ (never kept in the repository),
# runs the driver with the scene the tape exports. Until 2026-12-16 it lived in an ignored folder and was lost with
# a clean clone, so every screenshot showed "relight: command not found" and nothing noticed.
$driver = Join-Path $RepoRoot 'tests/Relight.Screens/bin/Debug/net10.0/relight-screens'
if (-not (Test-Path $driver)) { throw "The screenshot driver is not where the wrapper expects it: $driver" }
$bin = Join-Path $RepoRoot 'artifacts/screens/bin'
New-Item -ItemType Directory -Force $bin | Out-Null
$wrapper = Join-Path $bin 'relight'
Set-Content -LiteralPath $wrapper -NoNewline -Value "#!/bin/sh`nexec `"$driver`" `"`${SCENE:-clean}`" `"`$@`"`n"
chmod +x $wrapper
$env:SCENE = 'clean'
$about = & $wrapper about 2>&1 | Out-String
if ($LASTEXITCODE -ne 0 -or $about -notmatch 'Relight') { throw "The wrapper does not run the driver (exit $LASTEXITCODE): $about" }

# A published screenshot carries pixels only: no text, EXIF or time chunk that could hold a name, a path or a date.
function Get-MetadataChunks([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $found = @()
    $at = 8
    while ($at + 8 -le $bytes.Length) {
        $length = ([int]$bytes[$at] -shl 24) -bor ([int]$bytes[$at + 1] -shl 16) -bor ([int]$bytes[$at + 2] -shl 8) -bor [int]$bytes[$at + 3]
        $type = [Text.Encoding]::ASCII.GetString($bytes, $at + 4, 4)
        if ($type -in 'tEXt', 'zTXt', 'iTXt', 'tIME', 'eXIf') { $found += $type }
        if ($type -eq 'IEND' -or $length -lt 0) { break }
        $at += 12 + $length
    }
    return $found
}

# The last frame must still show the command at its top: output longer than the tape's rows scrolls it away, and the
# picture starts in the middle (uninstall.png shipped so in 1.2.0, after the kept logs made its output longer).
function Test-CommandShown([string]$Text) {
    $last = @($Text -split '(?m)^\u2500{20,}\r?$' | Where-Object { $_.Trim() })[-1]
    return "$last".TrimStart() -match '^> relight'
}

$failed = $false
foreach ($tape in Get-ChildItem docs/screens -Filter *.tape) {
    $text = Join-Path $RepoRoot "artifacts/screens/$($tape.BaseName).txt"
    Remove-Item -LiteralPath $text -ErrorAction SilentlyContinue
    vhs $tape.FullName 2>&1 | Out-Null
    $png = [IO.Path]::ChangeExtension($tape.FullName, '.png')
    # A screenshot is only good if the terminal showed the tool: a shell error means the command never ran.
    $shown = if (Test-Path -LiteralPath $text) { Get-Content -Raw -LiteralPath $text } else { '' }
    $wrong = $shown -match 'command not found|No such file or directory|not recognized'
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $png) -or -not $shown -or $wrong) {
        Write-Output "  FAIL $($tape.Name)$(if ($wrong) { ': the terminal shows a shell error, not the tool' } elseif (-not $shown) { ': no text output to check' })"
        $failed = $true
    } elseif (-not (Test-CommandShown $shown)) {
        Write-Output "  FAIL $($tape.Name): the command has scrolled off the top; give the tape more rows (Set Rows)"
        $failed = $true
    } elseif (($chunks = @(Get-MetadataChunks $png)).Count -gt 0) {
        Write-Output "  FAIL $($tape.BaseName).png: metadata chunks $($chunks -join ', ')"
        $failed = $true
    } else { Write-Output "  ok   $($tape.BaseName).png" }
}
Remove-Item docs/screens/*.gif -ErrorAction SilentlyContinue
if ($failed) { exit 1 }
exit 0
