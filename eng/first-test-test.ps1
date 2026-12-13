#!/usr/bin/env pwsh
# Tests for the parts of eng/first-test.ps1 that can run anywhere (the script itself runs on the owner's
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
foreach ($work in 'C:\RelightTest', 'D:\Tests\Relight', 'C:\Users\Jane\Desktop\RelightTest', 'C:\Program Files (x86)\Steam\steamapps\common\swkotor2',
                  'C:\Tests\..\RelightTest', 'C:\RelightTest\') {
    Expect ((Test-WorkFolder -Work $work -Source $game -HomeFolder $home_) -eq '') "the work folder '$work' was refused: $(Test-WorkFolder -Work $work -Source $game -HomeFolder $home_)"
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

# H-C24: after restore, a difference in swkotor.ini is Relight's; only a new one (the game made it) is not.
$ours = Get-RelightDifferences @('changed: swkotor.ini', 'new: relight\relight.log', 'changed: binkw32.dll', 'new: saves\000001 - Game1\savenfo.res', 'new: swkotor.ini', 'changed: dialog.tlk', 'missing now: SWKOTOR.INI')
Expect (($ours -join '|') -eq 'changed: swkotor.ini|new: relight\relight.log|changed: binkw32.dll|missing now: SWKOTOR.INI') ("Relight's differences were judged as: " + ($ours -join '|'))
Expect ((Get-RelightDifferences @('new: saves\000001 - Game1\savenfo.res', 'new: swkotor.ini')).Count -eq 0) 'files the game wrote were counted as Relight''s'

# H-C31: what a good plain start must have written.
$good = @('relight-loader 5 strikes=0 ui=on', 'applying', 'k1dc loaded', 'memfix applied 4/4 waited=3 ms', 'savefix off', 'done', 'healthy', 'exit')
Expect ((Get-MissingLogLines $good).Count -eq 0) ('a good log was judged incomplete: ' + ((Get-MissingLogLines $good) -join '; '))
foreach ($drop in 'k1dc loaded', 'applying', 'exit') {
    Expect ((Get-MissingLogLines @($good | Where-Object { $_ -ne $drop })).Count -eq 1) "a log without '$drop' was not caught"
}
Expect ((Get-MissingLogLines @($good -replace '^memfix applied.*$', 'memfix not applied: after 10000 ms these places did not hold the expected code:')).Count -eq 1) 'memfix not applied was not caught'
Expect ((Get-MissingLogLines @($good -replace 'strikes=0', 'strikes=1')).Count -eq 1) 'a start after a strike was not caught'
Expect ((Get-MissingLogLines @()).Count -eq 5) 'an empty log did not miss all five lines'
Expect ((Get-MissingLogLines $good -Resolution '1920x1200').Count -eq 1) 'a widescreen start without "wide applied" was not caught'
Expect ((Get-MissingLogLines @($good + 'wide applied 1920x1200') -Resolution '1920x1200').Count -eq 0) 'a widescreen start with "wide applied" was judged incomplete'

# H-C31: Finish counts what the earlier stages found; a stage not run to its end is a failure.
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('relight-first-test-test-' + [Guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $scratch | Out-Null
    $none = Get-EarlierStageProblems $scratch
    Expect ($none.Count -eq 2) ('two stages never run gave ' + $none.Count + ' problem(s)')
    Save-StageResult -Folder $scratch -Name 'Prepare' -Failed 0
    Save-StageResult -Folder $scratch -Name 'AfterGame' -Failed 2
    $one = Get-EarlierStageProblems $scratch
    Expect (($one -join '|') -eq '-Stage AfterGame had 2 failed check(s): send what it printed') ('a failed stage gave: ' + ($one -join '|'))
    Save-StageResult -Folder $scratch -Name 'AfterGame' -Failed 0
    Expect ((Get-EarlierStageProblems $scratch).Count -eq 0) 'two passed stages still gave a problem'
} finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

# H-K1: Fault Tolerant Heap is a word in the compatibility value.
Expect (Test-FaultTolerantHeap '$ FaultTolerantHeap') 'FaultTolerantHeap was not seen'
Expect (Test-FaultTolerantHeap '~ HIGHDPIAWARE FaultTolerantHeap WINXPSP3') 'FaultTolerantHeap among other flags was not seen'
Expect (-not (Test-FaultTolerantHeap '~ HIGHDPIAWARE')) 'FaultTolerantHeap was seen where there is none'
Expect (-not (Test-FaultTolerantHeap $null)) 'an absent value was taken for FaultTolerantHeap'

if ($bad.Count -gt 0) {
    $bad | ForEach-Object { Write-Output "FAIL $_" }
    throw "first-test.ps1: $($bad.Count) case(s) failed"
}
Write-Output 'first-test checks: ok'
