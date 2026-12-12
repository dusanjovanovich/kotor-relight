#!/usr/bin/env pwsh
# Builds the portable Windows zip: one self-contained exe plus the licence files.
# No trimming, no compression, no self-extraction, no packer: the plainest possible exe gives
# antivirus heuristics the least to object to (docs/adr/0005).
# Built on macOS the exe has no icon or version resource; release builds come from Windows CI.
param([string]$Runtime = 'win-x64', [string]$Output = 'artifacts/release')
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
$stage = Join-Path $Output 'stage'

Step 'publish' {
    Remove-Item -Recurse -Force $Output -ErrorAction SilentlyContinue
    dotnet publish src/Relight.Cli -c Release -r $Runtime --self-contained true `
        -p:PublishSingleFile=true -p:PublishTrimmed=false -p:EnableCompressionInSingleFile=false `
        -p:IncludeNativeLibrariesForSelfExtract=false -p:DebugType=embedded -p:RestorePackagesWithLockFile=false -o $stage --nologo -v q
}
Step 'zip and checksums' {
    $exe = Join-Path $stage 'relight.exe'
    if (-not (Test-Path $exe)) { throw 'relight.exe was not produced.' }
    $version = (dotnet msbuild src/Relight.Cli -t:MinVer -getProperty:MinVerVersion -p:Configuration=Release | Select-Object -Last 1).Trim()
    foreach ($doc in 'LICENSE', 'NOTICE.md', 'THIRD_PARTY_NOTICES.md', 'CREDITS.md', 'README.md') { Copy-Item $doc $stage }
    Get-ChildItem $stage -Filter *.pdb | Remove-Item
    $zip = Join-Path $Output "relight-$version-$Runtime.zip"
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
    $lines = Get-ChildItem $Output -Filter *.zip | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name }
    Set-Content (Join-Path $Output 'SHA256SUMS') $lines
    Write-Output $lines
}
Complete 'pack'
