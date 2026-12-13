# Relight: the first test on a real PC, run against a COPY of the game.
#
# This script never changes your Steam install of the game. It copies the game folder somewhere
# else, points Relight at that copy with --game-dir, and keeps Relight's own data in a folder next
# to it. At the end it checks that the copy is byte for byte what it was at the start.
#
# It works in three steps, because in the middle you have to start the game yourself:
#
#   1.  powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Prepare
#       (copies the game, installs Relight into the copy, tells you what to start)
#   2.  ...you start the copy of the game, reach the main menu, quit...
#       powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage AfterGame
#       (shows what the loader did and writes a report zip)
#   3.  powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Finish
#       (takes everything out again and compares the copy with how it started)
#
# Add  -Resolution 1920x1200  to step 1 to also try widescreen (do the plain run first).
# It needs no administrator rights and uses no network. It runs on the Windows PowerShell that
# comes with Windows (5.1) as well as on PowerShell 7.
#
# As of this writing none of this has been run on a real PC: this script is how that first happens.
param(
    [ValidateSet('Prepare', 'AfterGame', 'Finish', 'None')]
    [string]$Stage = 'Prepare',
    [string]$SteamGame = '',
    [string]$Work = 'C:\RelightTest',
    [string]$Resolution = ''
)
$ErrorActionPreference = 'Stop'
$relight = Join-Path $PSScriptRoot 'relight.exe'
$copy = Join-Path $Work 'swkotor'
$before = Join-Path $Work 'before.json'
$env:RELIGHT_HOME = Join-Path $Work 'relight-data'
$layers = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers'
$script:failed = 0

function Say { param([string]$Text) Write-Host $Text }
function Ok { param([string]$Text) Write-Host ("  ok    " + $Text) -ForegroundColor Green }
function Bad { param([string]$Text) $script:failed++; Write-Host ("  FAIL  " + $Text) -ForegroundColor Red }

# Runs relight against the copy, shows what it prints, and checks the exit code.
function Relight {
    param([int[]]$Expect, [string[]]$Arguments)
    $all = @($Arguments) + @('--game-dir', $copy)
    Say ("> relight " + ($Arguments -join ' '))
    & $relight @all
    $code = $LASTEXITCODE
    if ($Expect -contains $code) { Ok ("exit code $code") } else { Bad ("exit code $code, expected " + ($Expect -join ' or ')) }
    return
}

# Every file under a folder with its SHA-256, as a table name -> fingerprint.
function Get-Fingerprints {
    param([string]$Folder)
    $table = @{}
    $root = (Resolve-Path -LiteralPath $Folder).Path.TrimEnd('\')
    foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -File -Force) {
        $name = $file.FullName.Substring($root.Length + 1)
        $table[$name] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    return $table
}

# What differs between two fingerprint tables, in words. Empty when they are the same.
function Compare-Fingerprints {
    param([hashtable]$Then, [hashtable]$Now)
    $lines = @()
    foreach ($name in $Then.Keys) {
        if (-not $Now.ContainsKey($name)) { $lines += "missing now: $name" }
        elseif ($Now[$name] -ne $Then[$name]) { $lines += "changed: $name" }
    }
    foreach ($name in $Now.Keys) {
        if (-not $Then.ContainsKey($name)) { $lines += "new: $name" }
    }
    return ,@($lines | Sort-Object)
}

function Get-LayersValue {
    $exe = Join-Path $copy 'swkotor.exe'
    $item = Get-ItemProperty -Path $layers -Name $exe -ErrorAction SilentlyContinue
    if ($null -eq $item) { return $null }
    return [string]$item.$exe
}

function Find-SteamGame {
    if ($SteamGame) { return $SteamGame }
    # Ask Relight itself where Steam has the game (this only reads). Its own log of that question
    # goes to a scratch folder, not into the work folder, which must not exist yet.
    $keep = $env:RELIGHT_HOME
    $env:RELIGHT_HOME = Join-Path ([IO.Path]::GetTempPath()) ('relight-first-test-' + [Guid]::NewGuid().ToString('N'))
    try { $json = & $relight status --json | Out-String }
    finally {
        Remove-Item -LiteralPath $env:RELIGHT_HOME -Recurse -Force -ErrorAction SilentlyContinue
        $env:RELIGHT_HOME = $keep
    }
    try { $state = $json | ConvertFrom-Json } catch { return '' }
    if ($state.result.location.found) { return [string]$state.result.location.path }
    return ''
}

if ($Stage -eq 'None') { return }   # the functions only, for testing this script
if (-not (Test-Path -LiteralPath $relight)) { throw "relight.exe is not next to this script ($relight). Unzip the whole Relight zip into one folder and run the script from there." }

if ($Stage -eq 'Prepare') {
    $source = Find-SteamGame
    if (-not $source -or -not (Test-Path -LiteralPath (Join-Path $source 'swkotor.exe'))) {
        throw "The game was not found. Give its folder: -SteamGame 'C:\Program Files (x86)\Steam\steamapps\common\swkotor'"
    }
    $source = (Resolve-Path -LiteralPath $source).Path.TrimEnd('\')
    if ($Work.TrimEnd('\').ToLowerInvariant().StartsWith($source.ToLowerInvariant())) { throw "The work folder ($Work) must not be inside the game folder." }
    if (Get-Process -Name swkotor -ErrorAction SilentlyContinue) { throw 'The game is running. Close it first.' }
    if ($Work.StartsWith('\\') -or -not [IO.Path]::IsPathRooted($Work) -or [IO.Path]::GetPathRoot($Work).Length -lt 2) { throw "Give a folder on a local drive with -Work, for example 'D:\RelightTest' (not a network path)." }
    $size = (Get-ChildItem -LiteralPath $source -Recurse -File -Force | Measure-Object -Property Length -Sum).Sum
    $drive = Get-PSDrive -Name ([IO.Path]::GetPathRoot($Work).Substring(0, 1))
    Say ("The game:      $source  (" + [math]::Round($size / 1GB, 1) + ' GB)')
    Say ("The copy:      $copy")
    Say ("Relight data:  $env:RELIGHT_HOME")
    if ($drive.Free -lt ($size * 1.1 + 500MB)) { throw ('Not enough room on that drive: ' + [math]::Round($drive.Free / 1GB, 1) + ' GB free. Choose another folder with -Work.') }
    if (Test-Path -LiteralPath $Work) {
        $answer = Read-Host "The folder $Work exists. Everything in it will be replaced. Type yes to go on"
        if ($answer -ne 'yes') { Say 'Stopped. Nothing was changed.'; return }
        Remove-Item -LiteralPath $Work -Recurse -Force
    } else {
        $answer = Read-Host 'Copy the game there now? Your Steam install is only read. Type yes to go on'
        if ($answer -ne 'yes') { Say 'Stopped. Nothing was changed.'; return }
    }
    New-Item -ItemType Directory -Force -Path $Work | Out-Null
    Say 'Copying (a few minutes)...'
    robocopy $source $copy /E /COPY:DAT /R:1 /W:1 /NFL /NDL /NJH /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE)." }
    $global:LASTEXITCODE = 0

    Say 'Taking fingerprints of the copy (a few minutes)...'
    $table = Get-Fingerprints $copy
    $record = @{ files = $table; layers = (Get-LayersValue); source = $source }
    $record | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $before -Encoding UTF8
    Ok ("$($table.Count) files recorded")

    Relight -Expect 0, 1 -Arguments @('doctor')
    Relight -Expect 0 -Arguments @('install', '--yes')
    if ($Resolution) { Relight -Expect 0 -Arguments @('install', '--yes', '--resolution', $Resolution) }
    Relight -Expect 0, 1 -Arguments @('verify')

    Say ''
    Say 'NOW IT IS YOUR TURN'
    Say "  1. Make sure Steam is running."
    Say "  2. Start THIS file by double-click:  $copy\swkotor.exe"
    Say '  3. Wait for the main menu, look around if you like, then quit the game normally.'
    Say "  4. Look for this file:  $copy\relight\relight.log"
    Say '     - It is there: the copy ran with Relight. Go on with  -Stage AfterGame'
    Say '     - It is NOT there: Steam started its own install instead of the copy. That is a'
    Say '       finding, not a failure of yours: note it and run  -Stage Finish  to clean up.'
}

if ($Stage -eq 'AfterGame') {
    if (-not (Test-Path -LiteralPath $copy)) { throw "There is no copy at $copy. Run -Stage Prepare first." }
    $log = Join-Path $copy 'relight\relight.log'
    if (Test-Path -LiteralPath $log) {
        Ok 'the loader left a log in the copy:'
        Get-Content -LiteralPath $log | Select-Object -First 40 | ForEach-Object { Say ('        ' + $_) }
    } else {
        Bad 'no relight\relight.log in the copy: the copy did not run with Relight (did Steam start its own install?)'
    }
    Relight -Expect 0, 1 -Arguments @('verify')
    $zip = Join-Path $Work ('relight-report-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.zip')
    Relight -Expect 0 -Arguments @('report', '--output', $zip)
    Say ''
    Say "Send this file back:  $zip   (look inside first; names of user and PC are replaced)"
    Say 'Then run  -Stage Finish  to take everything out again.'
}

if ($Stage -eq 'Finish') {
    if (-not (Test-Path -LiteralPath $before)) { throw "There is no record at $before. Run -Stage Prepare first." }
    if (Get-Process -Name swkotor -ErrorAction SilentlyContinue) { throw 'The game is running. Close it first.' }
    $record = Get-Content -LiteralPath $before -Raw | ConvertFrom-Json
    $then = @{}
    foreach ($entry in $record.files.PSObject.Properties) { $then[$entry.Name] = [string]$entry.Value }

    Relight -Expect 0 -Arguments @('restore', '--purge', '--delete-saves-backup', '--yes')

    Say 'Comparing the copy with how it started (a few minutes)...'
    $differences = Compare-Fingerprints $then (Get-Fingerprints $copy)
    # Files the game itself writes when it runs are not Relight's doing: name them apart.
    $ours = @($differences | Where-Object { $_ -match 'binkw32\.dll|relight' })
    if ($differences.Count -eq 0) { Ok 'every file of the copy is exactly as it was' }
    elseif ($ours.Count -eq 0) {
        Ok 'nothing of Relight is left; these differences are files the game wrote or changed by itself when it ran:'
        $differences | ForEach-Object { Say ('        ' + $_) }
    } else {
        Bad 'the copy is not as it was:'
        $differences | ForEach-Object { Say ('        ' + $_) }
    }
    $value = Get-LayersValue
    if ($value -eq $record.layers) { Ok 'the compatibility setting for the copy is as it was' } else { Bad "the compatibility setting is '$value', it was '$($record.layers)'" }
    if (Test-Path -LiteralPath $env:RELIGHT_HOME) { Bad "Relight's data folder is still there: $env:RELIGHT_HOME" } else { Ok "Relight's data folder is gone" }
    Say ''
    if ($script:failed -eq 0) {
        Say 'RESULT: PASS. Relight went in and came out of the copy without leaving anything.'
        Say "You can delete $Work now (keep the report zip if you have not sent it)."
    } else {
        Say "RESULT: $script:failed check(s) FAILED. Keep $Work as it is and send the lines above."
    }
}
if ($script:failed -gt 0) { exit 1 }
exit 0
