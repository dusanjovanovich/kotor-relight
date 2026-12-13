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
# [IO.Path]::Combine, not Join-Path: Join-Path wants the drive to exist, and the tests of this script run on macOS.
$relight = [IO.Path]::Combine($PSScriptRoot, 'relight.exe')
$copy = [IO.Path]::Combine($Work, 'swkotor')
$before = [IO.Path]::Combine($Work, 'before.json')
$env:RELIGHT_HOME = [IO.Path]::Combine($Work, 'relight-data')
$layers = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers'
$machineLayers = 'HKLM:\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers'
$markerName = 'relight-first-test.marker'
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
    param([string]$Key = $layers, [string]$Exe = (Join-Path $copy 'swkotor.exe'))
    $item = Get-ItemProperty -Path $Key -Name $Exe -ErrorAction SilentlyContinue
    if ($null -eq $item) { return $null }
    return [string]$item.$Exe
}

# H-K1: Windows' Fault Tolerant Heap hides some memory errors from a program that crashed a few times.
# A save-fix observe run under it proves nothing, so it is recorded and said.
function Test-FaultTolerantHeap {
    param([string]$Value)
    if (-not $Value) { return $false }
    return @($Value -split '\s+') -contains 'FaultTolerantHeap'
}

# Where Fault Tolerant Heap is on for these exes, as "HKCU <exe>" / "HKLM <exe>". Empty where none (or no registry).
function Get-FaultTolerantHeap {
    param([string[]]$Exes)
    $found = @()
    foreach ($exe in $Exes) {
        foreach ($pair in @(@('HKCU', $layers), @('HKLM', $machineLayers))) {
            if (Test-FaultTolerantHeap (Get-LayersValue -Key $pair[1] -Exe $exe)) { $found += ($pair[0] + ' ' + $exe) }
        }
    }
    return ,@($found)
}

# A path in one spelling for comparing, as Windows resolves it (final safety review #7): a drive path goes
# through GetFullPath on Windows; then, on any system (so the tests mean the same here), backslashes, '.' and
# '..' resolved (never above the drive), repeated and trailing separators and the trailing dots and spaces of
# each name dropped, lower case. A relative path is only respelled: Test-WorkFolder refuses it.
function Get-NormalPath {
    param([string]$Path)
    $p = $Path -replace '/', '\'
    if ($p -notmatch '^[a-zA-Z]:\\') { return $p.TrimEnd('\').ToLowerInvariant() }
    if ([IO.Path]::DirectorySeparatorChar -eq '\') {
        try { $p = [IO.Path]::GetFullPath($p) } catch { Write-Verbose "GetFullPath refused '$p'; resolved as text only" }
    }
    $names = New-Object System.Collections.Generic.List[string]
    foreach ($part in $p.Substring(3).Split('\')) {
        if ($part -eq '..') {
            if ($names.Count -gt 0) { $names.RemoveAt($names.Count - 1) }
            continue
        }
        $name = $part.TrimEnd('.', ' ')
        if ($name -ne '') { $names.Add($name) }
    }
    return ($p.Substring(0, 2) + ($(if ($names.Count) { '\' + ($names -join '\') } else { '' }))).ToLowerInvariant()
}

# H-C18: why a folder must not be the work folder (it is emptied after "yes"), or '' when it may.
# Compared as Get-NormalPath spells them, so it can be tested anywhere; prefixes with a trailing separator.
function Test-WorkFolder {
    param([string]$Work, [string]$Source, [string]$HomeFolder)
    $w = Get-NormalPath $Work
    if ($Work.StartsWith('\\') -or $Work.StartsWith('//') -or $w -notmatch '^[a-z]:\\.') {
        return "Give a folder on a local drive with -Work, for example 'D:\RelightTest' (not a drive, a network path or a relative path)."
    }
    $s = Get-NormalPath $Source
    $h = Get-NormalPath $HomeFolder
    if (($w + '\').StartsWith($s + '\')) { return "The work folder ($Work) must not be inside the game folder." }
    if (($s + '\').StartsWith($w + '\')) { return "The work folder ($Work) holds the game folder: emptying it would delete the game. Give a new folder, for example 'D:\RelightTest'." }
    if ($h -and ($h + '\').StartsWith($w + '\')) { return "The work folder ($Work) is your home folder or holds it. Give a new folder, for example 'D:\RelightTest'." }
    return ''
}

# H-C18: 'new' (does not exist), 'empty', 'ours' (holds this script's marker) or 'foreign' (anything else).
function Get-WorkFolderKind {
    param([string]$Folder)
    if (-not (Test-Path -LiteralPath $Folder)) { return 'new' }
    if (Test-Path -LiteralPath ([IO.Path]::Combine($Folder, $markerName))) { return 'ours' }
    if (@(Get-ChildItem -LiteralPath $Folder -Force).Count -eq 0) { return 'empty' }
    return 'foreign'
}

function Set-WorkFolderMarker {
    param([string]$Folder)
    Set-Content -LiteralPath ([IO.Path]::Combine($Folder, $markerName)) -Value 'Made by Relight''s first-test.ps1. The script empties this folder when it is run again.'
}

# H-C24: the differences that are Relight's doing. After 'restore' swkotor.ini must be as it was;
# only an ini that did not exist before (the game made it) is the game's.
function Get-RelightDifferences {
    param([string[]]$Differences)
    return ,@($Differences | Where-Object { $_ -match 'binkw32\.dll|relight' -or ($_ -match 'swkotor\.ini$' -and $_ -notmatch '^new: ') })
}

# H-C31: what a loader log of a good start must say and does not. Empty when it says it all.
function Get-MissingLogLines {
    param([string[]]$Lines, [string]$Resolution = '')
    $Lines = @($Lines | ForEach-Object { $_.Trim() })
    $missing = @()
    if (-not ($Lines | Where-Object { $_ -match '^relight-loader \d+ strikes=0\b' })) { $missing += 'relight-loader <version> strikes=0 (first line)' }
    foreach ($line in 'applying', 'k1dc loaded', 'exit') {
        if ($Lines -notcontains $line) { $missing += $line }
    }
    if (-not ($Lines | Where-Object { $_ -match '^memfix applied \d+/\d+' })) { $missing += 'memfix applied N/N' }
    if ($Resolution -and $Lines -notcontains "wide applied $Resolution") { $missing += "wide applied $Resolution" }
    return ,@($missing)
}

# H-C31: each stage is its own process; Finish reads what the earlier ones found.
function Save-StageResult {
    param([string]$Folder, [string]$Name, [int]$Failed)
    Set-Content -LiteralPath ([IO.Path]::Combine($Folder, "result-$Name.txt")) -Value ([string]$Failed)
}

function Get-EarlierStageProblems {
    param([string]$Folder)
    $problems = @()
    foreach ($name in 'Prepare', 'AfterGame') {
        $file = [IO.Path]::Combine($Folder, "result-$name.txt")
        if (-not (Test-Path -LiteralPath $file)) { $problems += "-Stage $name was not run to its end, so this is not a full pass" }
        else {
            $count = [int](Get-Content -LiteralPath $file -Raw).Trim()
            if ($count -gt 0) { $problems += "-Stage $name had $count failed check(s): send what it printed" }
        }
    }
    return ,@($problems)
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
    $refusal = Test-WorkFolder -Work $Work -Source $source -HomeFolder $HOME
    if ($refusal) { throw $refusal }
    if (Get-Process -Name swkotor -ErrorAction SilentlyContinue) { throw 'The game is running. Close it first.' }
    $kind = Get-WorkFolderKind $Work
    if ($kind -eq 'foreign') { throw "The folder $Work exists and was not made by this script (there is no $markerName in it). Give an empty or a new folder with -Work." }
    $size = (Get-ChildItem -LiteralPath $source -Recurse -File -Force | Measure-Object -Property Length -Sum).Sum
    $drive = Get-PSDrive -Name ([IO.Path]::GetPathRoot($Work).Substring(0, 1))
    Say ("The game:      $source  (" + [math]::Round($size / 1GB, 1) + ' GB)')
    Say ("The copy:      $copy")
    Say ("Relight data:  $env:RELIGHT_HOME")
    if ($drive.Free -lt ($size * 1.1 + 500MB)) { throw ('Not enough room on that drive: ' + [math]::Round($drive.Free / 1GB, 1) + ' GB free. Choose another folder with -Work.') }
    if ($kind -eq 'ours') {
        $answer = Read-Host "The folder $Work holds an earlier first test. Everything in it will be replaced. Type yes to go on"
        if ($answer -ne 'yes') { Say 'Stopped. Nothing was changed.'; return }
        Remove-Item -LiteralPath $Work -Recurse -Force
    } else {
        $answer = Read-Host 'Copy the game there now? Your Steam install is only read. Type yes to go on'
        if ($answer -ne 'yes') { Say 'Stopped. Nothing was changed.'; return }
    }
    New-Item -ItemType Directory -Force -Path $Work | Out-Null
    Set-WorkFolderMarker $Work
    Say 'Copying (a few minutes)...'
    robocopy $source $copy /E /COPY:DAT /R:1 /W:1 /NFL /NDL /NJH /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE)." }
    $global:LASTEXITCODE = 0

    Say 'Taking fingerprints of the copy (a few minutes)...'
    $table = Get-Fingerprints $copy
    $heap = Get-FaultTolerantHeap @((Join-Path $source 'swkotor.exe'), (Join-Path $copy 'swkotor.exe'))
    $record = @{ files = $table; layers = (Get-LayersValue); source = $source; resolution = $Resolution; faultTolerantHeap = $heap }
    $record | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $before -Encoding UTF8
    Ok ("$($table.Count) files recorded")
    if ($heap.Count -gt 0) {
        Say ('  NOTE  Windows'' Fault Tolerant Heap is on for: ' + ($heap -join '; ') + '. It hides some memory errors, so a save-fix observe run proves nothing while it is on. Send this line with the results.')
    } else {
        Ok 'no Fault Tolerant Heap on the game''s exe'
    }

    Relight -Expect 0, 1 -Arguments @('doctor')
    Relight -Expect 0 -Arguments @('install', '--yes')
    if ($Resolution) { Relight -Expect 0 -Arguments @('install', '--yes', '--resolution', $Resolution) }
    Relight -Expect 0 -Arguments @('verify')

    Say ''
    Say 'NOW IT IS YOUR TURN'
    Say "  1. Make sure Steam is running."
    Say "  2. Start THIS file by double-click:  $copy\swkotor.exe"
    Say '  3. Wait for the main menu, look around if you like, then quit the game normally.'
    Say "  4. Look for this file:  $copy\relight\relight.log"
    Say '     - It is there: the copy ran with Relight. Go on with  -Stage AfterGame'
    Say '     - It is NOT there: Steam started its own install instead of the copy. That is a'
    Say '       finding, not a failure of yours: note it and run  -Stage Finish  to clean up.'
    Save-StageResult -Folder $Work -Name 'Prepare' -Failed $script:failed
}

if ($Stage -eq 'AfterGame') {
    if (-not (Test-Path -LiteralPath $copy)) { throw "There is no copy at $copy. Run -Stage Prepare first." }
    $log = Join-Path $copy 'relight\relight.log'
    if (Test-Path -LiteralPath $log) {
        Ok 'the loader left a log in the copy:'
        Get-Content -LiteralPath $log | Select-Object -First 40 | ForEach-Object { Say ('        ' + $_) }
        $wanted = ''
        if (Test-Path -LiteralPath $before) { $wanted = [string](Get-Content -LiteralPath $before -Raw | ConvertFrom-Json).resolution }
        $missing = Get-MissingLogLines -Lines (Get-Content -LiteralPath $log) -Resolution $wanted
        foreach ($line in $missing) { Bad "the loader's log has no line '$line'" }
        if ($missing.Count -eq 0) { Ok "the loader's log has every line a good start writes" }
    } else {
        Bad 'no relight\relight.log in the copy: the copy did not run with Relight (did Steam start its own install?)'
    }
    $heap = Get-FaultTolerantHeap @(Join-Path $copy 'swkotor.exe')
    if ($heap.Count -gt 0) { Say ('  NOTE  Fault Tolerant Heap is on for the copy now: ' + ($heap -join '; ') + '. Windows switched it on after crashes; send this line.') }
    Relight -Expect 0 -Arguments @('verify')
    $zip = Join-Path $Work ('relight-report-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.zip')
    Relight -Expect 0 -Arguments @('report', '--output', $zip)
    Say ''
    Say "Send this file back:  $zip   (look inside first; names of user and PC are replaced)"
    Say 'Then run  -Stage Finish  to take everything out again.'
    Save-StageResult -Folder $Work -Name 'AfterGame' -Failed $script:failed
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
    $ours = Get-RelightDifferences $differences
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
    $earlier = Get-EarlierStageProblems $Work
    foreach ($problem in $earlier) { Bad $problem }
    if ($earlier.Count -eq 0) { Ok 'the earlier stages (Prepare, AfterGame) passed their checks' }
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
