#!/usr/bin/env pwsh
# Runs the loader for real: inside the stand-in game built by eng/native.ps1.
# On Windows the programs run directly; elsewhere they need Wine (a 32-bit capable build).
# Where neither is available the test says SKIPPED and succeeds, so it never hides as a pass.
# Only our own stand-ins run here: never the real game, never Synchro's file.
#   pwsh eng/wine-test.ps1            run every scenario
#   $env:RELIGHT_WINE = '/path/wine'  use this Wine
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
$self = Join-Path $RepoRoot 'native/build/selftest'
if (-not (Test-Path "$self/fakegame.exe")) { Write-Output 'wine-test: SKIPPED (no test folder; run eng/native.ps1 with LLVM installed first)'; exit 0 }

$wine = $null
if (-not $IsWindows) {
    $candidates = @($env:RELIGHT_WINE, 'wine', 'wine64', '/Applications/CrossOver.app/Contents/SharedSupport/CrossOver/bin/wine') | Where-Object { $_ }
    $wine = $candidates | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
    if (-not $wine) { Write-Output 'wine-test: SKIPPED (no Wine on this machine; the loader has NOT been run here)'; exit 0 }
}

$work = Join-Path $RepoRoot 'native/build/selftest-run'
function Scenario {
    param([string]$Name, [string]$Mode, [scriptblock]$Arrange, [string[]]$LogHas, [bool]$FixLoaded)
    Step $Name {
        Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
        Copy-Item -Recurse $self $work
        & $Arrange
        Push-Location $work
        try {
            if ($IsWindows) { $output = & ./fakegame.exe $Mode 2>&1 } else { $output = & $wine fakegame.exe $Mode 2>&1 }
            $code = $LASTEXITCODE
        } finally { Pop-Location }
        $global:LASTEXITCODE = 0
        $log = if (Test-Path "$work/relight/relight.log") { Get-Content "$work/relight/relight.log" -Raw } else { '' }
        Write-Output $output; Write-Output "--- relight.log"; Write-Output $log
        if ($code -ne 0) { throw "fakegame exit code $code" }
        foreach ($text in $LogHas) { if (-not $log.Contains($text)) { throw "relight.log lacks: $text" } }
        if ((Test-Path "$work/fake-asi-loaded.txt") -ne $FixLoaded) { throw "stand-in fix loaded = $(-not $FixLoaded), expected $FixLoaded" }
    }
}
$cfg = "$work/relight/relight.cfg"
$asi = "$work/relight/k1-modern-driver-compatibility.asi"

Scenario 'everything on: fix loaded, four guards in' 'patched' { } @('k1dc loaded', 'memfix applied 4/4', 'done') $true
Scenario 'switched off in the config: game untouched' 'vanilla' { Set-Content $cfg "enabled=0`r`nk1dc=1`r`nmemfix=1`r`n" -NoNewline } @('switched off') $false
Scenario 'no config file: game untouched' 'vanilla' { Remove-Item $cfg } @('relight.cfg is missing') $false
Scenario 'fix file changed by one byte: not loaded, guards still in' 'patched' { Add-Content $asi 'x' -NoNewline } @('fingerprint mismatch', 'memfix applied 4/4') $false
Scenario 'fix file missing: not loaded, guards still in' 'patched' { Remove-Item $asi } @('file missing', 'memfix applied 4/4') $false
Scenario 'guards off: fix loaded, game code untouched' 'vanilla' { Set-Content $cfg "enabled=1`r`nk1dc=1`r`nmemfix=0`r`n" -NoNewline } @('k1dc loaded', 'memfix off') $true
Scenario 'one site is one byte off: none of the four guards go in' 'corrupt' { } @('memfix not applied', '0x004A8380') $true
Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
Complete 'wine-test'
