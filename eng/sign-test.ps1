#!/usr/bin/env pwsh
# Tests for eng/sign.ps1 (M5e audit L9): the signing command comes from RELIGHT_SIGN_COMMAND as a JSON array
# (program, then its arguments) and is started as a program with an argument array, never evaluated as code.
#   pwsh -NoProfile -File eng/sign-test.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$bad = @()
function Expect { param([bool]$Ok, [string]$What) if (-not $Ok) { $script:bad += $What } }
$sign = Join-Path $PSScriptRoot 'sign.ps1'
$pwsh = (Get-Process -Id $PID).Path
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('relight-sign-test-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$keep = $env:RELIGHT_SIGN_COMMAND
try {
    # On Windows sign.ps1 then asks Windows for the signature, and the recorder signs nothing: an unsigned file must be
    # refused. A script is a file type Windows reads signatures of, so an unsigned one is reliably 'NotSigned'
    # (a text file named .exe gives 'UnknownError'); hence .ps1 there. Elsewhere there is no such check.
    $file = Join-Path $scratch ("it's a file; with spaces" + $(if ($IsWindows) { '.ps1' } else { '.exe' }))
    Set-Content -LiteralPath $file -Value 'not really an exe'
    $recorder = Join-Path $scratch 'recorder.ps1'
    $record = Join-Path $scratch 'args.json'
    Set-Content -LiteralPath $recorder -Value ('ConvertTo-Json -InputObject @($args) | Set-Content -LiteralPath ''' + $record + '''')
    $pwned = Join-Path $scratch 'pwned'

    function Sign { param([string]$Command) $env:RELIGHT_SIGN_COMMAND = $Command; $said = & $pwsh -NoProfile -File $sign -Path $file 2>&1 | Out-String; return @($LASTEXITCODE, $said) }

    $code, $said = Sign ''
    Expect ($code -eq 0 -and $said -match 'not configured') "without a command: exit $code, '$said'"

    $value = ConvertTo-Json -Compress @($pwsh, '-NoProfile', '-File', $recorder, 'sign', '/fd', 'SHA256', "x; New-Item '$pwned'", '$(New-Item pwned)')
    $code, $said = Sign $value
    if ($IsWindows) {
        Expect ($code -ne 0 -and $said -match "is 'NotSigned', not Valid" -and $said -notmatch 'signing: signed') "an unsigned file was not refused on Windows: exit $code, '$said'"
    } else {
        Expect ($code -eq 0 -and $said -match 'signing: signed') "a JSON array command did not run: exit $code, '$said'"
    }
    $got = if (Test-Path -LiteralPath $record) { @(Get-Content -LiteralPath $record -Raw | ConvertFrom-Json) } else { @() }
    Expect (($got -join '|') -eq ("sign|/fd|SHA256|x; New-Item '$pwned'|`$(New-Item pwned)|" + (Resolve-Path -LiteralPath $file).Path)) "the program got the arguments: $($got -join '|')"
    Expect (-not (Test-Path -LiteralPath $pwned)) 'a part of the command was run as code'

    foreach ($refused in 'signtool sign /fd SHA256 /a', '[]', '["Invoke-Expression", "New-Item x"]', '{"a": 1}', '[1, 2]') {
        $code, $said = Sign $refused
        Expect ($code -ne 0 -and $said -match 'RELIGHT_SIGN_COMMAND') "the command '$refused' was not refused: exit $code, '$said'"
    }
} finally {
    $env:RELIGHT_SIGN_COMMAND = $keep
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

if ($bad.Count -gt 0) {
    $bad | ForEach-Object { Write-Output "FAIL $_" }
    throw "sign.ps1: $($bad.Count) case(s) failed"
}
Write-Output 'sign checks: ok'
