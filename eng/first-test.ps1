# Relight: the first test on a real PC, run against a COPY of the game.
#
# This script never changes your Steam install of the game. It copies the game folder somewhere
# else, points Relight at that copy with --game-dir, and keeps Relight's own data in a folder next
# to it. It proves that install, verify and restore do exactly what they say on that copy, and that
# the copy ends byte for byte what it was at the start.
#
# The copy is never started: Steam's copy protection runs the game only from the folder Steam
# installed it in ("Application load error 5:0000065434" for a copy). The first game start with
# Relight is the next stage of the walk (docs/testing.md, stage A), on the Steam install, with
# Relight's undo as the safety net.
#
# It works in three steps, so you can look at the copy in between:
#
#   1.  powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Prepare
#       (copies the game, installs Relight into the copy, checks the install)
#   2.  powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Check
#       (compares the copy with how it started: only what install puts in may differ; writes a report zip)
#   3.  powershell -ExecutionPolicy Bypass -File .\first-test.ps1 -Stage Finish
#       (takes everything out again and checks the copy is exactly as it started)
#
# Add  -Resolution 1920x1200  to step 1 to also install widescreen into the copy.
# It needs no administrator rights and uses no network. It runs on the Windows PowerShell that
# comes with Windows (5.1) as well as on PowerShell 7.
#
# On 2026-12-13 the first PC test ran -Stage Prepare with 1.0.0-rc.4: install refused the game's own
# binkw32.dll (fixed since) and starting the copy gave Steam's error above (so the copy is no longer
# started). The second PC test (1.0.0-rc.5, the same day) ran the three stages: install, verify and a
# byte-exact restore on the copy. It has run on that one PC only (Windows 11).
param(
    [ValidateSet('Prepare', 'Check', 'Finish', 'None')]
    [string]$Stage = 'Prepare',
    [string]$SteamGame = '',
    [string]$Work = 'C:\RelightTest',
    [string]$Resolution = ''
)
$ErrorActionPreference = 'Stop'
# An application control policy (Smart App Control, App Control for Business, AppLocker) can run PowerShell in
# ConstrainedLanguage mode, where this script cannot work (it calls .NET methods). Say the mode first, and stop
# with advice before anything is touched. Only plain commands here: they work in every mode.
function Get-LanguageModeProblem {
    param([string]$Mode)
    if ($Mode -eq 'FullLanguage') { return '' }
    return "PowerShell runs in $Mode mode on this PC (an application control policy such as Smart App Control, App Control for Business or AppLocker sets that), and this script needs full PowerShell. Nothing was changed. relight.exe itself is not affected: run the first test's steps by hand as docs/testing.md lists them, or ask whoever manages this PC."
}
if ($Stage -ne 'None') {
    $languageMode = "$($ExecutionContext.SessionState.LanguageMode)"
    Write-Host "PowerShell language mode: $languageMode"
    $languageProblem = Get-LanguageModeProblem $languageMode
    if ($languageProblem) {
        Write-Host "  FAIL  $languageProblem" -ForegroundColor Red
        exit 1
    }
}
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
    # H-C46: an 8.3 short name (C:\PROGRA~2) is another spelling of a folder that text cannot be compared with. Only a
    # part shaped as one counts: at most eight characters before the dot, ending in ~ and digits (D:\Backup~2024 is a name).
    foreach ($given in @($Work, $Source, $HomeFolder)) {
        $short = @(($given -replace '/', '\').Split('\') | Where-Object { $_ -match '^([^~.]+~[0-9]+)(\.[^.]{1,3})?$' -and $Matches[1].Length -le 8 })
        if ($given -and $short.Count -gt 0) {
            return "Write '$given' with its full folder names, not a short name such as PROGRA~2: short names cannot be compared safely."
        }
    }
    $s = Get-NormalPath $Source
    $h = Get-NormalPath $HomeFolder
    if (($w + '\').StartsWith($s + '\')) { return "The work folder ($Work) must not be inside the game folder." }
    if (($s + '\').StartsWith($w + '\')) { return "The work folder ($Work) holds the game folder: emptying it would delete the game. Give a new folder, for example 'D:\RelightTest'." }
    if ($h -and ($h + '\').StartsWith($w + '\')) { return "The work folder ($Work) is your home folder or holds it. Give a new folder, for example 'D:\RelightTest'." }
    return ''
}

# H-C46 (junction): a folder reached through a junction or a symbolic link (mklink /J, mklink /D) is a second name for
# another folder, which text cannot compare. On Windows each part of the path that exists is followed to where it
# points, as Windows does when it opens the path; the parts that do not exist yet stay as typed. Other reparse points
# (a OneDrive folder) are folders as they are. Throws, with why, when a part cannot be looked at, a link does not lead
# to a folder on a drive letter (a disk mounted in a folder, a network share) or links lead to links more than 32
# times. Not followed: a drive letter that is itself another folder's second name (subst, a mapped share). Elsewhere
# than Windows the path as given.
function Resolve-Links {
    param([string]$Path)
    if ([IO.Path]::DirectorySeparatorChar -ne '\' -or $Path -notmatch '^[a-zA-Z]:[\\/]') { return $Path }
    $p = $Path -replace '/', '\'
    for ($hop = 0; $hop -le 32; $hop++) {
        try { $p = [IO.Path]::GetFullPath($p) } catch { throw "Windows cannot read '$p' as a path ($($_.Exception.Message))." }
        $parts = @($p.Substring(3).Split('\') | Where-Object { $_ -ne '' })
        $at = $p.Substring(0, 3)
        $next = $null
        for ($i = 0; $i -lt $parts.Count; $i++) {
            $here = [IO.Path]::Combine($at, $parts[$i])
            # Only "not there" ends the walk; any other error (access denied) is said, not taken for a plain folder.
            $item = $null
            $missing = $false
            try { $item = Get-Item -LiteralPath $here -Force -ErrorAction Stop }
            catch {
                if ($_.CategoryInfo.Category -eq 'ObjectNotFound') { $missing = $true }
                else { throw "Windows did not let this script look at '$here' ($($_.Exception.Message))." }
            }
            if ($missing) { break }
            # The methods behind the LinkType and Target properties (5.1 and 7), called as methods: read as properties,
            # a refusal (access denied) would read as "no link" instead of failing.
            try {
                $kind = [string][Microsoft.PowerShell.Commands.InternalSymbolicLinkLinkCodeMethods]::GetLinkType($item)
                $target = if ($kind -eq 'Junction' -or $kind -eq 'SymbolicLink') { [string](@([Microsoft.PowerShell.Commands.InternalSymbolicLinkLinkCodeMethods]::GetTarget($item))[0]) } else { '' }
            } catch { throw "Windows did not let this script read whether '$here' is a junction or link ($($_.Exception.Message))." }
            if ($kind -eq 'Junction' -or $kind -eq 'SymbolicLink') {
                # A junction's target is absolute (\??\ dropped before a drive letter); only a symbolic link's may be relative.
                $target = $target -replace '^\\(\?\?|\\\?)\\(?=[a-zA-Z]:\\)', ''
                if (-not $target) { throw "'$here' is a junction or link whose target cannot be read." }
                if ($kind -eq 'SymbolicLink' -and -not [IO.Path]::IsPathRooted($target)) { $target = [IO.Path]::Combine($at, $target) }
                if ($target -notmatch '^[a-zA-Z]:\\') { throw "'$here' is a junction or link to '$target', which is not a folder on a drive letter (a disk mounted in a folder, or a network folder)." }
                $next = $target
                for ($j = $i + 1; $j -lt $parts.Count; $j++) { $next = [IO.Path]::Combine($next, $parts[$j]) }
                break
            }
            $at = $here
        }
        if ($null -eq $next) { return $p }
        $p = $next
    }
    throw "'$Path' leads through junctions or links more than 32 times (links in a loop)."
}

# H-C46 (junction): Test-WorkFolder on the names as typed, then on the folders the names lead to (Resolve-Links).
function Test-WorkFolderOnDisk {
    param([string]$Work, [string]$Source, [string]$HomeFolder)
    $typed = Test-WorkFolder -Work $Work -Source $Source -HomeFolder $HomeFolder
    if ($typed) { return $typed }
    $real = @()
    foreach ($given in @($Work, $Source, $HomeFolder)) {
        if (-not $given) { $real += $given; continue }
        try { $real += Resolve-Links $given }
        catch { return "$($_.Exception.Message) So this script cannot tell where '$given' really is, and it empties the work folder later. Give -Work and -SteamGame as plain folders on a drive letter (for example -Work 'D:\RelightTest'), or run the first test's steps by hand as docs/testing.md lists them." }
    }
    $linked = Test-WorkFolder -Work $real[0] -Source $real[1] -HomeFolder $real[2]
    if ($linked) { return "Through a junction or symbolic link, the work folder is really $($real[0]) and the game folder $($real[1]). $linked" }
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

# Deletes the work folder without ever following a junction or symbolic link inside it: Windows PowerShell 5.1's
# Remove-Item -Recurse empties a junction's target. A link is removed as a link; a work folder that is itself a
# link is refused (M5e audit L2).
function Remove-WorkFolder {
    param([string]$Path)
    $top = Get-Item -LiteralPath $Path -Force
    if ($top.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "The work folder $Path is itself a junction or link. Delete that link yourself (that removes only the link, not what it points to), or give another folder with -Work."
    }
    Remove-TreeWithoutLinks $top
}

function Remove-TreeWithoutLinks {
    param([IO.DirectoryInfo]$Folder)
    foreach ($entry in $Folder.GetFileSystemInfos()) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            if ($entry -is [IO.DirectoryInfo]) { [IO.Directory]::Delete($entry.FullName, $false) } else { [IO.File]::Delete($entry.FullName) }
        } elseif ($entry -is [IO.DirectoryInfo]) {
            Remove-TreeWithoutLinks $entry
        } else {
            if ($entry.Attributes -band [IO.FileAttributes]::ReadOnly) { $entry.Attributes = [IO.FileAttributes]::Normal }
            $entry.Delete()
        }
    }
    if ($Folder.Attributes -band [IO.FileAttributes]::ReadOnly) { $Folder.Attributes = [IO.FileAttributes]::Directory }
    $Folder.Delete()
}

# What is wrong with the copy after install, from its differences with how it started. Empty when
# install changed exactly what it says: binkw32.dll replaced by the loader, the game's own library
# kept as relight_bink.dll, Relight's three files in relight\, and perhaps settings in swkotor.ini.
# The copy is never started, so nothing else may differ (a loader log would mean it was).
function Get-InstallProblems {
    param([string[]]$Differences)
    $problems = @()
    foreach ($line in $Differences) {
        if ($line -notmatch '^(changed: binkw32\.dll|new: relight_bink\.dll|new: relight\\(relight\.cfg|k1-modern-driver-compatibility\.asi|LICENSES\.txt)|(changed|new): swkotor\.ini)$') { $problems += "not a change install makes: $line" }
    }
    foreach ($wanted in 'changed: binkw32.dll', 'new: relight_bink.dll', 'new: relight\relight.cfg', 'new: relight\k1-modern-driver-compatibility.asi', 'new: relight\LICENSES.txt') {
        if (-not ($Differences | Where-Object { $_ -eq $wanted })) { $problems += "install did not do this: $wanted" }
    }
    return ,@($problems)
}

# A difference that only a start of the game writes: the loader's and the graphics fix's logs and
# the fix's settings files (GameFiles.RuntimeFiles; uninstall removes those it did not find).
function Test-StartFile {
    param([string]$Difference)
    # relight.previous2.log: the second reset of the crash guard; relight.died.log: loader 13 keeps a dead start's log.
    return $Difference -match '^new: (relight\\relight(\.previous2?|\.died)?\.log|logs\\K1DriverCompat\.log|K1DriverCompat( Troubleshooting)?\.(ini|toml))$'
}

# H-C31: each stage is its own process; Finish reads what the earlier ones found.
function Save-StageResult {
    param([string]$Folder, [string]$Name, [int]$Failed)
    Set-Content -LiteralPath ([IO.Path]::Combine($Folder, "result-$Name.txt")) -Value ([string]$Failed)
}

function Get-EarlierStageProblems {
    param([string]$Folder)
    $problems = @()
    foreach ($name in 'Prepare', 'Check') {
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
    $refusal = Test-WorkFolderOnDisk -Work $Work -Source $source -HomeFolder $HOME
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
        Remove-WorkFolder $Work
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
    Say 'Relight is installed into the copy. Do NOT start the copy: Steam runs the game only from the'
    Say 'folder it installed it in, and says "Application load error 5:0000065434" for a copy. That is'
    Say 'expected and not a fault of Relight. Go on with  -Stage Check'
    Save-StageResult -Folder $Work -Name 'Prepare' -Failed $script:failed
}

if ($Stage -eq 'Check') {
    if (-not (Test-Path -LiteralPath $before)) { throw "There is no record at $before. Run -Stage Prepare first." }
    $record = Get-Content -LiteralPath $before -Raw | ConvertFrom-Json
    $then = @{}
    foreach ($entry in $record.files.PSObject.Properties) { $then[$entry.Name] = [string]$entry.Value }

    Say 'Comparing the copy with how it started (a few minutes)...'
    $now = Get-Fingerprints $copy
    $differences = Compare-Fingerprints $then $now
    # Files a start writes mean the copy was started anyway: Windows loads the loader before Steam
    # refuses the copy. Not install's doing and not a failure: a note (restore removes them).
    $started = @($differences | Where-Object { Test-StartFile $_ })
    $problems = Get-InstallProblems @($differences | Where-Object { -not (Test-StartFile $_) })
    foreach ($problem in $problems) { Bad $problem }
    if ($problems.Count -eq 0) { Ok 'the copy differs from how it started only by what install puts in:' }
    $differences | ForEach-Object { Say ('        ' + $_) }
    # The game's own library is kept byte for byte: restore and the loader's forwards depend on it.
    if ($now['relight_bink.dll'] -and $now['relight_bink.dll'] -eq $then['binkw32.dll']) { Ok 'relight_bink.dll is the game''s own binkw32.dll, byte for byte' }
    else { Bad 'relight_bink.dll is not the game''s own binkw32.dll as it was before install' }
    $json = & $relight status --json --game-dir $copy | Out-String
    try { $kind = [string]($json | ConvertFrom-Json).result.bink.kind } catch { $kind = '' }
    if ($kind -eq 'RelightProxy') { Ok 'binkw32.dll in the copy is Relight''s loader (relight status)' } else { Bad "relight status says binkw32.dll is '$kind', not Relight's loader" }
    if ($started.Count -gt 0) {
        Say ('  NOTE  the copy has files a game start writes (' + ($started -join '; ') + '), so it was started after all. Not a failure: write down that it happened and send this line with the report.')
    } else {
        Ok 'no file a game start writes in the copy: it was not started, as intended'
    }
    Relight -Expect 0 -Arguments @('verify')
    $zip = Join-Path $Work ('relight-report-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.zip')
    Relight -Expect 0 -Arguments @('report', '--output', $zip)
    Say ''
    Say "Keep this file:  $zip   (look inside first; names of user and PC are replaced)"
    Say 'Then run  -Stage Finish  to take everything out again.'
    Save-StageResult -Folder $Work -Name 'Check' -Failed $script:failed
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
    # The copy was never started, so nothing but Relight could have changed it: every difference counts.
    if ($differences.Count -eq 0) { Ok 'every file of the copy is exactly as it was' }
    else {
        Bad 'the copy is not as it was:'
        $differences | ForEach-Object { Say ('        ' + $_) }
    }
    $value = Get-LayersValue
    if ($value -eq $record.layers) { Ok 'the compatibility setting for the copy is as it was' } else { Bad "the compatibility setting is '$value', it was '$($record.layers)'" }
    if (Test-Path -LiteralPath $env:RELIGHT_HOME) { Bad "Relight's data folder is still there: $env:RELIGHT_HOME" } else { Ok "Relight's data folder is gone" }
    $earlier = Get-EarlierStageProblems $Work
    foreach ($problem in $earlier) { Bad $problem }
    if ($earlier.Count -eq 0) { Ok 'the earlier stages (Prepare, Check) passed their checks' }
    Say ''
    if ($script:failed -eq 0) {
        Say 'RESULT: PASS. Relight went into the copy and came out again, byte for byte.'
        Say "You can delete $Work now (keep the report zip). Next: stage A, the first game start, on the Steam install."
    } else {
        Say "RESULT: $script:failed check(s) FAILED. Keep $Work as it is and send the lines above."
    }
}
if ($script:failed -gt 0) { exit 1 }
exit 0
