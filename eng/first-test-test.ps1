#!/usr/bin/env pwsh
# Tests for the parts of eng/first-test.ps1 that can run anywhere (the script itself runs on the tester's
# Windows PC, against a copy of the game). Dot-sourcing it with -Stage None defines its functions and runs
# nothing else.
#   pwsh -NoProfile -File eng/first-test-test.ps1     a step of eng/check.ps1
. "$PSScriptRoot/first-test.ps1" -Stage None
$bad = @()
function Expect { param([bool]$Ok, [string]$What) if (-not $Ok) { $script:bad += $What } }

# H-C18: the work folder is deleted after "yes", so it must never be a place that holds anything else.
$game = 'C:\Program Files (x86)\Steam\steamapps\common\swkotor'
$home_ = 'C:\Users\Jane'
foreach ($work in 'C:\', 'D:\', 'C:', 'C:\Users', 'C:\Users\Jane', 'C:\Users\Jane\', 'c:/users/jane', 'C:\Program Files (x86)\Steam',
                  'C:\Program Files (x86)\Steam\steamapps\common', "$game", "$game\RelightTest", '\\server\share\test', 'RelightTest', '') {
    Expect ((Test-WorkFolder -Work $work -Source $game -HomeFolder $home_) -ne '') "the work folder '$work' was accepted"
}
# Final safety review #7: compared as Windows resolves them ('.', '..', repeated and trailing separators, trailing dots).
foreach ($work in 'C:\RelightTest\..', 'C:\Users\Jane\Desktop\..', 'C:\Users\Jane\\', 'C:\Users\.\Jane', 'C:\Users\\Jane', 'C:\Users\Jane.',
                  'C:\RelightTest\..\Users\Jane', "$game\..\..", "$game\.\RelightTest", "$game\RelightTest\..\..", 'C:\..\..\Users\Jane') {
    Expect ((Test-WorkFolder -Work $work -Source $game -HomeFolder $home_) -ne '') "the work folder '$work' was accepted"
}
Expect ((Test-WorkFolder -Work "$game\RelightTest" -Source "$game\..\swkotor\" -HomeFolder $home_) -ne '') 'a game folder given with .. and a trailing separator was not recognised'
Expect ((Test-WorkFolder -Work 'C:\Users' -Source $game -HomeFolder 'C:\Users\Jane\Desktop\..\') -ne '') 'a home folder given with .. was not recognised'
# H-C46: a short (8.3) name is refused wherever it is given, since it cannot be compared as text.
Expect ((Test-WorkFolder -Work 'C:\PROGRA~2\Steam\steamapps\common\swkotor\RelightTest' -Source $game -HomeFolder $home_) -match 'short name') 'a work folder given by its short name was accepted'
Expect ((Test-WorkFolder -Work 'D:\RelightTest' -Source 'C:\PROGRA~2\Steam\steamapps\common\swkotor' -HomeFolder $home_) -match 'short name') 'a game folder given by its short name was accepted'
Expect ((Test-WorkFolder -Work 'C:\Users\JANE~1.DOE\Test' -Source $game -HomeFolder 'C:\Users\Jane.Doe') -match 'short name') 'a work folder under a short home name was accepted'
Expect ((Test-WorkFolder -Work 'D:\Tests~old\Relight' -Source $game -HomeFolder $home_) -eq '') 'a folder whose name holds a ~ without a digit was refused'
Expect ((Test-WorkFolder -Work 'D:\Backup~2024\Relight' -Source $game -HomeFolder $home_) -eq '') 'a long folder name ending in ~ and digits was refused as a short name'
Expect ((Test-WorkFolder -Work 'D:\RelightTest' -Source $game -HomeFolder 'C:\Users\JOHNSM~1') -match 'short name') 'a home folder given by its short name was accepted'
Expect ((Test-WorkFolder -Work 'D:\RELIGH~1.TST\x' -Source $game -HomeFolder $home_) -match 'short name') 'a short name with an extension was accepted'
foreach ($work in 'C:\RelightTest', 'D:\Tests\Relight', 'C:\Users\Jane\Desktop\RelightTest', 'C:\Program Files (x86)\Steam\steamapps\common\swkotor2',
                  'C:\Tests\..\RelightTest', 'C:\RelightTest\') {
    Expect ((Test-WorkFolder -Work $work -Source $game -HomeFolder $home_) -eq '') "the work folder '$work' was refused: $(Test-WorkFolder -Work $work -Source $game -HomeFolder $home_)"
}

# H-C46 (junction): a folder reached through a junction (mklink /J) is compared where it really is: as typed, each case
# below looks unrelated to the game folder. Windows only (a junction is Windows' own); elsewhere Resolve-Links keeps a
# path as given. Written on the Mac on 2026-12-16; first run in CI's Windows lane on 2026-12-17.
# Under artifacts/, not %TEMP%: CI's TEMP is spelled with a short name (RUNNER~1), which Test-WorkFolder refuses.
$junctionCase = 'skipped (Windows only)'
if ([IO.Path]::DirectorySeparatorChar -eq '\') {
    $scratch = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ('../artifacts/first-test-junction-' + [Guid]::NewGuid().ToString('N'))))
    $junction = Join-Path $scratch 'j'
    try {
        $steamapps = Join-Path $scratch 'real\steamapps'
        $realGame = Join-Path $steamapps 'common\swkotor'
        New-Item -ItemType Directory -Path $realGame -Force | Out-Null
        New-Item -ItemType Junction -Path $junction -Target $steamapps | Out-Null
        Expect ((Get-Item -LiteralPath $junction -Force).LinkType -eq 'Junction') "New-Item made no junction at $junction"
        $linkedGame = Join-Path $junction 'common\swkotor'
        Expect ((Resolve-Links "$linkedGame\RelightTest") -eq "$realGame\RelightTest") "Resolve-Links gave '$(Resolve-Links "$linkedGame\RelightTest")' for a folder under the junction"
        Expect ((Resolve-Links $realGame) -eq $realGame) "Resolve-Links changed a path without a link: '$(Resolve-Links $realGame)'"
        $cases = @(
            @("$linkedGame\RelightTest", $realGame, $home_, 'inside the game folder'),
            @((Join-Path $junction 'common'), $realGame, $home_, 'holds the game folder'),
            @($junction, $realGame, $home_, 'holds the game folder'),
            @("$realGame\RelightTest", $linkedGame, $home_, 'inside the game folder'),
            @((Join-Path $junction 'common'), (Join-Path $scratch 'another\swkotor'), $realGame, 'home folder')
        )
        foreach ($case in $cases) {
            Expect ((Test-WorkFolder -Work $case[0] -Source $case[1] -HomeFolder $case[2]) -eq '') "as typed, '$($case[0])' was already refused: the case is not about the junction"
            $said = Test-WorkFolderOnDisk -Work $case[0] -Source $case[1] -HomeFolder $case[2]
            Expect ($said -match [regex]::Escape($case[3]) -and $said -match 'junction') "through the junction, the work folder '$($case[0])' with the game folder '$($case[1])' gave: '$said'"
        }
        $elsewhere = Join-Path $scratch 'elsewhere\RelightTest'
        Expect ((Test-WorkFolderOnDisk -Work $elsewhere -Source $linkedGame -HomeFolder $home_) -eq '') "a work folder outside the game, with the game through a junction, was refused: $(Test-WorkFolderOnDisk -Work $elsewhere -Source $linkedGame -HomeFolder $home_)"
        $junctionCase = 'run'
    } finally {
        if (Test-Path -LiteralPath $junction) { [IO.Directory]::Delete($junction, $false) }   # the link only, never its target's files
        Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
    }
} else {
    Expect ((Resolve-Links 'C:\Users\Jane\RelightTest') -eq 'C:\Users\Jane\RelightTest') 'Resolve-Links changed a path off Windows'
    Expect ((Test-WorkFolderOnDisk -Work 'C:\RelightTest' -Source $game -HomeFolder $home_) -eq '') 'off Windows, Test-WorkFolderOnDisk refused what Test-WorkFolder accepts'
    Expect ((Test-WorkFolderOnDisk -Work "$game\RelightTest" -Source $game -HomeFolder $home_) -match 'inside the game folder') 'Test-WorkFolderOnDisk did not refuse a work folder inside the game as typed'
}

# H-C18: only a folder the script made itself (its marker inside) or an empty one is used.
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('relight-first-test-test-' + [Guid]::NewGuid().ToString('N'))
try {
    Expect ((Get-WorkFolderKind $scratch) -eq 'new') 'a folder that does not exist is not "new"'
    New-Item -ItemType Directory -Path $scratch | Out-Null
    Expect ((Get-WorkFolderKind $scratch) -eq 'empty') 'an empty folder is not "empty"'
    Set-Content -LiteralPath (Join-Path $scratch 'notes.txt') -Value 'mine'
    Expect ((Get-WorkFolderKind $scratch) -eq 'foreign') 'a folder with the user''s files is not "foreign"'
    Set-WorkFolderMarker $scratch
    Expect ((Get-WorkFolderKind $scratch) -eq 'ours') 'a folder with the marker is not "ours"'
} finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

# M5e audit L2: the work folder is deleted without following a junction or link inside it (Windows PowerShell 5.1's
# Remove-Item -Recurse empties a junction's target), and a work folder that is itself a link is refused.
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('relight-first-test-links-' + [Guid]::NewGuid().ToString('N'))
try {
    $work = Join-Path $scratch 'work'
    $outside = Join-Path $scratch 'outside'
    New-Item -ItemType Directory -Path (Join-Path $work 'swkotor\saves') -Force | Out-Null
    New-Item -ItemType Directory -Path $outside | Out-Null
    Set-Content -LiteralPath (Join-Path $outside 'precious.txt') -Value 'not the script''s'
    Set-Content -LiteralPath (Join-Path $work 'swkotor\saves\save.txt') -Value 'copy'
    (Get-Item -LiteralPath (Join-Path $work 'swkotor\saves\save.txt')).IsReadOnly = $true
    New-Item -ItemType SymbolicLink -Path (Join-Path $work 'swkotor\linked') -Target $outside | Out-Null
    New-Item -ItemType SymbolicLink -Path (Join-Path $work 'linked-file.txt') -Target (Join-Path $outside 'precious.txt') | Out-Null
    Remove-WorkFolder $work
    Expect (-not (Test-Path -LiteralPath $work)) 'the work folder is still there after Remove-WorkFolder'
    Expect (Test-Path -LiteralPath (Join-Path $outside 'precious.txt')) 'Remove-WorkFolder deleted a file through a link'
    $linkedWork = Join-Path $scratch 'linked-work'
    New-Item -ItemType SymbolicLink -Path $linkedWork -Target $outside | Out-Null
    $refused = try { Remove-WorkFolder $linkedWork; '' } catch { $_.Exception.Message }
    Expect ($refused -match 'junction or link') "a work folder that is a link was not refused: '$refused'"
    Expect (Test-Path -LiteralPath (Join-Path $outside 'precious.txt')) 'Remove-WorkFolder deleted through a work folder that is a link'
} finally {
    Get-ChildItem -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue | Where-Object { -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } | ForEach-Object { $_.Attributes = 'Normal' }
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}
Expect ((Get-Content -LiteralPath "$PSScriptRoot/first-test.ps1" -Raw) -notmatch 'Remove-Item -LiteralPath \$Work') 'first-test.ps1 still deletes the work folder with Remove-Item'

# The stages: no stage waits for a start of the copy (Steam's copy protection refuses it, error 5:0000065434).
$stages = ((Get-Command "$PSScriptRoot/first-test.ps1").Parameters['Stage'].Attributes | Where-Object { $_ -is [System.Management.Automation.ValidateSetAttribute] }).ValidValues -join ','
Expect ($stages -eq 'Prepare,Check,Finish,None') "the stages are $stages"
Expect ((Get-Content -LiteralPath "$PSScriptRoot/first-test.ps1" -Raw) -notmatch 'Start THIS file|NOW IT IS YOUR TURN') 'the script still asks to start the copy'

# The copy after install (-Stage Check): only what install puts in may differ; the copy is never started.
$install = @('changed: binkw32.dll', 'new: relight_bink.dll', 'new: relight\k1-modern-driver-compatibility.asi', 'new: relight\LICENSES.txt', 'new: relight\relight.cfg')
Expect ((Get-InstallProblems $install).Count -eq 0) ('a plain install was judged wrong: ' + ((Get-InstallProblems $install) -join '; '))
Expect ((Get-InstallProblems @($install + 'changed: swkotor.ini')).Count -eq 0) 'install''s settings in swkotor.ini were judged wrong'
Expect ((Get-InstallProblems @($install | ForEach-Object { $_.ToUpperInvariant() })).Count -eq 0) 'names in another letter case were judged wrong (Windows ignores case)'
foreach ($stray in 'new: relight\relight.log', 'new: logs\K1DriverCompat.log', 'changed: dialog.tlk', 'missing now: chitin.key', 'new: saves\000001 - Game1\savenfo.res', 'new: relight\sub\x.txt', 'new: K1DriverCompat.ini') {
    $found = Get-InstallProblems @($install + $stray)
    Expect (($found -join '|') -eq "not a change install makes: $stray") ("'$stray' after install gave: " + ($found -join '|'))
}
foreach ($drop in $install) {
    $found = Get-InstallProblems @($install | Where-Object { $_ -ne $drop })
    Expect (($found -join '|') -eq "install did not do this: $drop") ("an install without '$drop' gave: " + ($found -join '|'))
}
Expect ((Get-InstallProblems @()).Count -eq 5) 'a copy install did not touch did not miss all five changes'
foreach ($line in 'new: relight\relight.log', 'new: relight\relight.previous.log', 'new: relight\relight.previous2.log', 'new: relight\relight.died.log', 'new: logs\K1DriverCompat.log', 'new: K1DriverCompat.ini', 'new: K1DriverCompat.toml', 'new: K1DriverCompat Troubleshooting.toml', 'NEW: RELIGHT\RELIGHT.LOG') {
    Expect (Test-StartFile $line) "'$line' was not recognised as written by a game start"
}
foreach ($line in 'changed: binkw32.dll', 'new: relight\relight.cfg', 'changed: relight\relight.log', 'new: logs\other.log', 'new: swkotor.ini', 'missing now: K1DriverCompat.ini', 'new: relight\relight.previous3.log', 'new: relight\relight.died.log.old') {
    Expect (-not (Test-StartFile $line)) "'$line' was taken for a file a game start writes"
}

# H-C31: Finish counts what the earlier stages found; a stage not run to its end is a failure.
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('relight-first-test-test-' + [Guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $scratch | Out-Null
    $none = Get-EarlierStageProblems $scratch
    Expect ($none.Count -eq 2) ('two stages never run gave ' + $none.Count + ' problem(s)')
    Save-StageResult -Folder $scratch -Name 'Prepare' -Failed 0
    Save-StageResult -Folder $scratch -Name 'Check' -Failed 2
    $one = Get-EarlierStageProblems $scratch
    Expect (($one -join '|') -eq '-Stage Check had 2 failed check(s): send what it printed') ('a failed stage gave: ' + ($one -join '|'))
    Save-StageResult -Folder $scratch -Name 'Check' -Failed 0
    Expect ((Get-EarlierStageProblems $scratch).Count -eq 0) 'two passed stages still gave a problem'
} finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

# H-K1: Fault Tolerant Heap is a word in the compatibility value.
Expect (Test-FaultTolerantHeap '$ FaultTolerantHeap') 'FaultTolerantHeap was not seen'
Expect (Test-FaultTolerantHeap '~ HIGHDPIAWARE FaultTolerantHeap WINXPSP3') 'FaultTolerantHeap among other flags was not seen'
Expect (-not (Test-FaultTolerantHeap '~ HIGHDPIAWARE')) 'FaultTolerantHeap was seen where there is none'
Expect (-not (Test-FaultTolerantHeap $null)) 'an absent value was taken for FaultTolerantHeap'

# M5e A6: an application control policy can force PowerShell into ConstrainedLanguage mode, where this script
# cannot work. It says the mode first and stops with advice, before it touches anything.
Expect ((Get-LanguageModeProblem 'FullLanguage') -eq '') 'FullLanguage was refused'
foreach ($mode in 'ConstrainedLanguage', 'RestrictedLanguage', 'NoLanguage') {
    $problem = Get-LanguageModeProblem $mode
    Expect ($problem -match $mode -and $problem -match 'Nothing was changed' -and $problem -match 'testing\.md') "the mode $mode gave: '$problem'"
}
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('relight-first-test-clm-' + [Guid]::NewGuid().ToString('N'))
$script = Join-Path $PSScriptRoot 'first-test.ps1'
$said = & (Get-Process -Id $PID).Path -NoProfile -Command "`$ExecutionContext.SessionState.LanguageMode = 'ConstrainedLanguage'; & '$script' -Stage Prepare -Work '$scratch' -SteamGame '$scratch'" 2>&1 | Out-String
Expect ($LASTEXITCODE -eq 1) "in ConstrainedLanguage mode the script ended with exit code $LASTEXITCODE"
Expect ($said -match 'PowerShell language mode: ConstrainedLanguage') "in ConstrainedLanguage mode the script did not say the mode: $said"
Expect (-not (Test-Path -LiteralPath $scratch)) 'in ConstrainedLanguage mode the script made its work folder'

if ($bad.Count -gt 0) {
    $bad | ForEach-Object { Write-Output "FAIL $_" }
    throw "first-test.ps1: $($bad.Count) case(s) failed"
}
Write-Output "first-test checks: ok (the junction case: $junctionCase)"
