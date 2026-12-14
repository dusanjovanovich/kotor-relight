#!/usr/bin/env pwsh
# Code signing, as one switch (docs/adr/0015-signing.md). Version 1 is unsigned, so by default
# this does nothing and says so. To sign, set RELIGHT_SIGN_COMMAND to a JSON array: the signing
# program first, then its arguments, one element each. The program is started once per file with
# the file's full path added as the last argument, for example:
#   $env:RELIGHT_SIGN_COMMAND = '["signtool", "sign", "/fd", "SHA256", "/tr", "http://time.certum.pl", "/td", "SHA256", "/a"]'
# The value is never evaluated as PowerShell (M5e audit L9): the program must be an executable file
# (not a cmdlet, function, alias or script), and every element reaches it as one argument, as written.
# On Windows each file must then carry a signature that Windows accepts, or this fails.
# No signing command has ever been run through this script.
# Usage, from PowerShell (eng/pack.ps1 calls it): & eng/sign.ps1 -Path <file>, <file>
#   pwsh -NoProfile -File eng/sign-test.ps1     its tests
param([Parameter(Mandatory)][string[]]$Path)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$value = "$env:RELIGHT_SIGN_COMMAND".Trim()
if (-not $value) { Write-Output 'signing: not configured (unsigned build)'; exit 0 }

$format = 'RELIGHT_SIGN_COMMAND must be a JSON array of strings: the signing program, then its arguments, for example ["signtool", "sign", "/fd", "SHA256", "/a"].'
try { $parts = ConvertFrom-Json -InputObject $value -NoEnumerate } catch { throw "signing: $format" }
if ($parts -isnot [array] -or $parts.Count -lt 1 -or @($parts | Where-Object { $_ -isnot [string] -or $_ -eq '' }).Count -gt 0) {
    throw "signing: $format"
}
$program = Get-Command -Name $parts[0] -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $program) { throw "signing: RELIGHT_SIGN_COMMAND names '$($parts[0])', which is not an executable file on PATH or a path to one. $format" }
$arguments = @($parts | Select-Object -Skip 1)

foreach ($item in $Path) {
    if (-not (Test-Path -LiteralPath $item -PathType Leaf)) { throw "signing: no such file: $item" }
    $file = (Resolve-Path -LiteralPath $item).Path
    $global:LASTEXITCODE = 0
    & $program.Source @arguments $file
    if ($LASTEXITCODE -ne 0) { throw "signing: the command failed ($LASTEXITCODE) for $file" }
    if ($IsWindows) {
        $status = (Get-AuthenticodeSignature -LiteralPath $file).Status
        if ($status -ne 'Valid') { throw "signing: Windows says the signature of $file is '$status', not Valid" }
    }
    Write-Output "signing: signed $file"
}
exit 0
