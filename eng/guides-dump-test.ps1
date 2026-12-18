#!/usr/bin/env pwsh
# The guides' optional crash-dump steps (docs/guides/src/{intel,amd,nvidia}.md, "Optional: a full Windows crash
# dump"), run as written. The three guides must carry the same commands. On Windows, as an administrator (CI's
# Windows runner is one), the commands are taken from the guide, run, and checked: the key and its three values
# are there after step 2, and the key is gone after step 4. Elsewhere only the text is checked.
#   pwsh -NoProfile -File eng/guides-dump-test.ps1          a step of the Windows CI job
# RELIGHT_REQUIRE_ADMIN=1 turns "not Windows or not an administrator" into a failure instead of a skip.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$key = 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\swkotor.exe'
$blocks = @{}
foreach ($card in 'intel', 'amd', 'nvidia') {
    $text = Get-Content -Raw (Join-Path $PSScriptRoot "../docs/guides/src/$card.md")
    $section = [regex]::Match($text, '(?s)### Optional: a full Windows crash dump\r?\n(.*?)\r?\n## ')
    if (-not $section.Success) { throw "$card.md: no section 'Optional: a full Windows crash dump'." }
    $found = @([regex]::Matches($section.Groups[1].Value, '(?s)```\r?\n(.*?)\r?\n```') | ForEach-Object { $_.Groups[1].Value })
    if ($found.Count -ne 3) { throw "$card.md: the crash-dump section has $($found.Count) command blocks, expected 3 (folder, switch on, switch off)." }
    $blocks[$card] = $found
}
foreach ($card in 'amd', 'nvidia') {
    for ($i = 0; $i -lt 3; $i++) {
        if ($blocks[$card][$i] -cne $blocks['intel'][$i]) { throw "$card.md: crash-dump command block $($i + 1) differs from intel.md's." }
    }
}
$folderStep, $onStep, $offStep = $blocks['intel']
if ($onStep -notmatch [regex]::Escape($key) -or $offStep -notmatch [regex]::Escape($key)) { throw 'The crash-dump steps do not name the LocalDumps key for swkotor.exe.' }
Write-Output 'The three guides carry the same crash-dump steps.'

$isAdmin = $false
if ($IsWindows -or $env:OS -eq 'Windows_NT') {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $isAdmin = ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}
if (-not $isAdmin) {
    if ($env:RELIGHT_REQUIRE_ADMIN -eq '1') { throw 'The crash-dump steps need Windows and an administrator here (RELIGHT_REQUIRE_ADMIN=1).' }
    Write-Output 'SKIPPED: running the steps needs Windows and an administrator.'
    exit 0
}
# Never touch a key someone set up on their own: run only where it does not exist yet.
if (Test-Path $key) { throw "$key already exists on this machine; the steps are not run over it." }
$dumps = Join-Path $env:LOCALAPPDATA 'RelightDumps'
$hadDumps = Test-Path $dumps
try {
    & ([scriptblock]::Create($folderStep)) | Out-Null
    if (-not (Test-Path $dumps -PathType Container)) { throw "Step 1 made no folder $dumps." }
    & ([scriptblock]::Create($onStep)) | Out-Null
    $values = Get-Item $key
    $want = @{ DumpFolder = @('ExpandString', '%LOCALAPPDATA%\RelightDumps'); DumpType = @('DWord', 2); DumpCount = @('DWord', 3) }
    foreach ($name in $want.Keys) {
        $kind = $values.GetValueKind($name).ToString()
        $value = $values.GetValue($name, $null, 'DoNotExpandEnvironmentNames')
        if ($kind -ne $want[$name][0] -or "$value" -ne "$($want[$name][1])") { throw "After step 2, $name is $kind '$value', expected $($want[$name][0]) '$($want[$name][1])'." }
    }
    Write-Output 'Step 2 set the key and its three values as the guide says.'
    & ([scriptblock]::Create($offStep)) | Out-Null
    if (Test-Path $key) { throw 'Step 4 left the key in place.' }
    Write-Output 'Step 4 removed the key.'
} finally {
    if (Test-Path $key) { Remove-Item -Path $key -Recurse -Force }
    if (-not $hadDumps -and (Test-Path $dumps)) { Remove-Item -Path $dumps -Recurse -Force }
}
Write-Output 'guides-dump-test: passed'
