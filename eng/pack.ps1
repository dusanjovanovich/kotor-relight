#!/usr/bin/env pwsh
# Builds the portable Windows zip: one self-contained exe plus the licence files, and a second
# small zip with the loader self-test (a stand-in game; see docs/testing.md).
# The exe carries the loader built by eng/native.ps1; without it there is nothing to release.
# No trimming, no compression, no self-extraction, no packer: the plainest possible exe gives
# antivirus heuristics the least to object to (docs/adr/0005).
# Built on macOS the exe has no icon or version resource; release builds come from Windows CI.
param([string]$Runtime = 'win-x64', [string]$Output = 'artifacts/release')
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
$stage = Join-Path $Output 'stage'

Step 'payload' {
    & "$PSScriptRoot/native.ps1" | Out-Null
    if (-not (Test-Path 'artifacts/payload/binkw32.dll')) { throw 'The loader has not been built (artifacts/payload/binkw32.dll). Install LLVM (brew install llvm lld) and run eng/native.ps1.' }
    $global:LASTEXITCODE = 0
}
Step 'publish' {
    Remove-Item -Recurse -Force $Output -ErrorAction SilentlyContinue
    dotnet publish src/Relight.Cli -c Release -r $Runtime --self-contained true `
        -p:PublishSingleFile=true -p:PublishTrimmed=false -p:EnableCompressionInSingleFile=false `
        -p:IncludeNativeLibrariesForSelfExtract=false -p:DebugType=embedded -o $stage --nologo -v q
    if ($LASTEXITCODE -ne 0) { return }
    # Publishing adds publish-only entries to the lock files; put them back to the build state.
    dotnet restore Relight.slnx -v q --nologo | Out-Null
}
Step 'zip and checksums' {
    $exe = Join-Path $stage 'relight.exe'
    if (-not (Test-Path $exe)) { throw 'relight.exe was not produced.' }
    $version = (dotnet msbuild src/Relight.Cli -t:MinVer -getProperty:MinVerVersion -p:Configuration=Release | Select-Object -Last 1).Trim()
    foreach ($doc in 'LICENSE', 'NOTICE.md', 'THIRD_PARTY_NOTICES.md', 'CREDITS.md', 'README.md') { Copy-Item $doc $stage }
    New-Item -ItemType Directory -Force (Join-Path $stage 'licenses') | Out-Null
    Copy-Item third_party/k1dc/LICENSE (Join-Path $stage 'licenses/K1-Modern-Driver-Compatibility-MPL-2.0.txt')
    Copy-Item third_party/k1dc/THIRD-PARTY-NOTICES (Join-Path $stage 'licenses/K1-Modern-Driver-Compatibility-THIRD-PARTY-NOTICES.txt')
    Copy-Item third_party/kpm-patches/LICENSE (Join-Path $stage 'licenses/KotOR-Patch-Manager-MIT.txt')
    Get-ChildItem $stage -Filter *.pdb | Remove-Item
    $zip = Join-Path $Output "relight-$version-$Runtime.zip"
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
    if (Test-Path 'native/build/selftest/fakegame.exe') {
        $self = Join-Path $Output 'selftest'
        Copy-Item -Recurse native/build/selftest $self
        Copy-Item native/testgame/run-selftest.cmd, native/testgame/run-selftest-wide.cmd, native/testgame/run-selftest-ui.cmd, native/testgame/SELFTEST-README.txt $self
        Compress-Archive -Path (Join-Path $self '*') -DestinationPath (Join-Path $Output "relight-selftest-$version-win-x86.zip")
        Remove-Item -Recurse -Force $self
    }
    if (Test-Path 'native/build/x86-clang/diag/binkw32.dll') {
        $diag = Join-Path $Output 'diag'
        New-Item -ItemType Directory -Force $diag | Out-Null
        Copy-Item native/build/x86-clang/diag/binkw32.dll $diag
        Copy-Item native/diag/README.md (Join-Path $diag 'README.txt')
        Compress-Archive -Path (Join-Path $diag '*') -DestinationPath (Join-Path $Output "relight-diag-saveleak-$version-win-x86.zip")
        Remove-Item -Recurse -Force $diag
    }
    $lines = Get-ChildItem $Output -Filter *.zip | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name }
    Set-Content (Join-Path $Output 'SHA256SUMS') $lines
    Write-Output $lines
}
Complete 'pack'
