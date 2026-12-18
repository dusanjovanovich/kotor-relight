#!/usr/bin/env pwsh
# Tests for eng/pinned-tools.ps1, the lookup every script uses to run a pinned tool, with a made-up tool and pin
# in a temporary folder (no network, nothing outside the folder touched):
#   - no copy: not installed;
#   - the pinned copy: its program, unpacked from the kept download; a program swapped in the folder is replaced
#     by the download's own at the next use;
#   - a download with one byte flipped: refused (a throw), never run, and not passed over for a copy on PATH;
#   - a copy on PATH: used only with CI=true and only when it reports the pinned version.
#   pwsh -NoProfile -File eng/tools-test.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'pinned-tools.ps1')
$bad = @()
function Expect { param([bool]$Ok, [string]$What) if (-not $Ok) { $script:bad += $What } }
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('relight-tools-test-' + [Guid]::NewGuid().ToString('N'))
$savedPath = $env:PATH
$savedCi = $env:CI
$sep = [IO.Path]::PathSeparator
$exe = if ($IsWindows) { '.exe' } else { '' }
try {
    # The made-up release: one program in a .tar.gz (tar reads and writes these on every platform).
    $content = Join-Path $scratch 'content'
    New-Item -ItemType Directory -Path $content | Out-Null
    Set-Content -LiteralPath (Join-Path $content "faketool$exe") -Value 'the released program' -NoNewline
    $archive = Join-Path $scratch 'faketool-1.2.3.tar.gz'
    tar -czf $archive -C $content "faketool$exe"
    if ($LASTEXITCODE -ne 0) { throw 'tar could not make the test archive' }
    $sha = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    $pins = [ordered]@{
        faketool = @{ Version = '1.2.3'; Binary = 'faketool'; VersionArgs = @('--version'); Files = @{ (Get-ToolPlatform) = 'https://example.invalid/faketool-1.2.3.tar.gz', $sha } }
    }
    $root = Join-Path $scratch 'repo'
    $folder = Join-Path $root 'artifacts/tools/faketool'
    New-Item -ItemType Directory -Path $folder | Out-Null
    $env:CI = $null

    Expect ($null -eq (Resolve-PinnedTool -Tool faketool -Root $root -Pins $pins)) 'with no copy, something was found'

    Copy-Item -LiteralPath $archive -Destination (Join-Path $folder 'faketool-1.2.3.tar.gz')
    $found = Resolve-PinnedTool -Tool faketool -Root $root -Pins $pins
    Expect ($found -and (Get-Content -LiteralPath $found -Raw) -ceq 'the released program') "the pinned copy was not found and unpacked: '$found'"

    Set-Content -LiteralPath $found -Value 'something else' -NoNewline
    $found = Resolve-PinnedTool -Tool faketool -Root $root -Pins $pins
    Expect ($found -and (Get-Content -LiteralPath $found -Raw) -ceq 'the released program') 'a program swapped in the folder was not replaced by the download''s own'

    # One byte of the kept download flipped: refused, also in CI with a good copy on PATH.
    $kept = Join-Path $folder 'faketool-1.2.3.tar.gz'
    $bytes = [IO.File]::ReadAllBytes($kept)
    $bytes[$bytes.Length - 5] = $bytes[$bytes.Length - 5] -bxor 0x01
    [IO.File]::WriteAllBytes($kept, $bytes)
    $onPath = Join-Path $scratch 'bin'
    New-Item -ItemType Directory -Path $onPath | Out-Null
    function Set-PathTool([string]$Version) {
        if ($IsWindows) { Set-Content -LiteralPath (Join-Path $onPath 'faketool.cmd') -Value "@echo faketool $Version" }
        else {
            Set-Content -LiteralPath (Join-Path $onPath 'faketool') -Value "#!/bin/sh`necho 'faketool $Version'`n" -NoNewline
            chmod +x (Join-Path $onPath 'faketool')
        }
    }
    Set-PathTool '1.2.3'
    $env:PATH = $onPath + $sep + $savedPath
    $env:CI = 'true'
    $refused = $null
    try { $null = Resolve-PinnedTool -Tool faketool -Root $root -Pins $pins } catch { $refused = "$_" }
    Expect ($refused -match 'not the pinned file') "a download with a flipped byte was not refused: '$refused'"

    # A copy on PATH: in CI at the pinned version only; never outside CI.
    Remove-Item -LiteralPath $root -Recurse -Force
    $found = Resolve-PinnedTool -Tool faketool -Root $root -Pins $pins
    Expect ($found -and (Split-Path -Parent $found) -eq $onPath) "in CI, the copy on PATH at the pinned version was not used: '$found'"
    Expect ($null -eq (Resolve-PinnedTool -Tool faketool -Root $root -Pins $pins -LocalOnly)) '-LocalOnly took the copy on PATH'
    $env:CI = $null
    Expect ($null -eq (Resolve-PinnedTool -Tool faketool -Root $root -Pins $pins)) 'outside CI, the copy on PATH was used'
    $env:CI = 'true'
    Set-PathTool '1.2.4'
    Expect ($null -eq (Resolve-PinnedTool -Tool faketool -Root $root -Pins $pins)) 'in CI, a copy on PATH at another version was used'
    Set-PathTool '11.2.3'
    Expect ($null -eq (Resolve-PinnedTool -Tool faketool -Root $root -Pins $pins)) 'in CI, a copy on PATH whose version only ends in the pinned one was used'
} finally {
    $env:PATH = $savedPath
    $env:CI = $savedCi
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

if ($bad.Count -gt 0) {
    $bad | ForEach-Object { Write-Output "FAIL $_" }
    throw "tools-test: $($bad.Count) case(s) failed"
}
Write-Output 'pinned tools checks: ok'
