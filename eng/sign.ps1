#!/usr/bin/env pwsh
# Code signing, as one switch (docs/adr/0015-signing.md). Version 1 is unsigned, so by default
# this does nothing and says so. To sign, set RELIGHT_SIGN_COMMAND to a PowerShell command line;
# it is run once per file with the quoted file path added at the end, for example:
#   $env:RELIGHT_SIGN_COMMAND = 'signtool sign /fd SHA256 /tr http://time.certum.pl /td SHA256 /a'
# On Windows each file must then carry a signature that Windows accepts, or this fails.
# No signing command has ever been run through this script.
# Usage, from PowerShell (eng/pack.ps1 calls it): & eng/sign.ps1 -Path <file>, <file>
param([Parameter(Mandatory)][string[]]$Path)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$command = "$env:RELIGHT_SIGN_COMMAND".Trim()
if (-not $command) { Write-Output 'signing: not configured (unsigned build)'; exit 0 }

foreach ($item in $Path) {
    if (-not (Test-Path -LiteralPath $item -PathType Leaf)) { throw "signing: no such file: $item" }
    $file = (Resolve-Path -LiteralPath $item).Path
    $global:LASTEXITCODE = 0
    Invoke-Expression ("{0} '{1}'" -f $command, $file.Replace("'", "''"))
    if ($LASTEXITCODE -ne 0) { throw "signing: the command failed ($LASTEXITCODE) for $file" }
    if ($IsWindows) {
        $status = (Get-AuthenticodeSignature -LiteralPath $file).Status
        if ($status -ne 'Valid') { throw "signing: Windows says the signature of $file is '$status', not Valid" }
    }
    Write-Output "signing: signed $file"
}
exit 0
