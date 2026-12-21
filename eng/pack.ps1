#!/usr/bin/env pwsh
# Builds what a release consists of, into artifacts/release/:
#   relight-<version>-win-x64.zip             the tool: one self-contained exe plus licence files
#   SHA256SUMS.txt                            the fingerprint of each zip
# The exe carries the loader built by eng/native.ps1. If the loader cannot be built and checked,
# nothing is packed: a release never falls back to an older loader.
# No trimming, no compression, no self-extraction, no packer: the plainest possible exe gives
# antivirus heuristics the least to object to (docs/adr/0005).
# Signing is one switch (docs/adr/0015): see eng/sign.ps1.
param([string]$Runtime = 'win-x64', [string]$Output = 'artifacts/release', [switch]$SelfTest)
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
# The output folder is deleted and made again: it must be a folder inside artifacts/, never any path.
$artifacts = [IO.Path]::GetFullPath((Join-Path $RepoRoot 'artifacts')) + [IO.Path]::DirectorySeparatorChar
if (-not [IO.Path]::GetFullPath($Output, $RepoRoot).StartsWith($artifacts, [StringComparison]::OrdinalIgnoreCase)) {
    Write-Host "pack: -Output must be a folder inside artifacts/ (it is deleted first); '$Output' is not."
    exit 2
}
$stage = Join-Path $Output 'stage'
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }

Step 'loader' {
    # Always built here, from the sources as they are now. native.ps1 removes any earlier
    # payload first, so a failure cannot leave an old loader behind for the next step.
    pwsh -NoProfile -File "$PSScriptRoot/native.ps1"
    if ($LASTEXITCODE -ne 0) { throw 'The loader could not be built and checked.' }
    if (-not (Test-Path 'artifacts/payload/binkw32.dll')) { throw 'There is no loader (artifacts/payload/binkw32.dll). Install LLVM (brew install llvm lld).' }
    $lock = (Get-Content native/LOADER.lock | Where-Object { $_ -like 'sha256=*' }) -replace '^sha256=', ''
    $built = (Get-FileHash artifacts/payload/binkw32.dll -Algorithm SHA256).Hash
    if ($built -ne $lock) { throw "The loader built here ($built) is not the one in native/LOADER.lock ($lock). A release needs the locked compiler version." }
    $global:LASTEXITCODE = 0
}
function StopIfFailed { if ($Failures.Count -gt 0) { Remove-Item (Join-Path $Output '*.zip') -ErrorAction SilentlyContinue; Complete 'pack' } }
StopIfFailed

Step 'publish' {
    Remove-Item -Recurse -Force $Output -ErrorAction SilentlyContinue
    # Restored in locked mode first, for this runtime: every package is held to the content hash in the
    # committed lock files, the SDK's ILLink tasks included (the CLI project names them in every build;
    # M5e audit L1). The publish then restores nothing. The .NET runtime and apphost packs are SDK
    # downloads that NuGet does not record in lock files; their version is the SDK's own (global.json),
    # and the licence step below reads them from the restore data.
    $locks = @{}
    Get-ChildItem src -Recurse -Filter packages.lock.json | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | ForEach-Object { $locks[$_.FullName] = [IO.File]::ReadAllBytes($_.FullName) }
    dotnet restore src/Relight.Cli --locked-mode -p:RuntimeIdentifier=$Runtime -p:SelfContained=true -p:RelightSingleFile=true --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "The locked restore failed ($LASTEXITCODE): a package differs from the lock files. Run dotnet restore Relight.slnx and review the lock-file diff." }
    # What a release exe is (one self-contained file, not trimmed, not compressed) is in the CLI project,
    # switched on by RelightSingleFile; only the runtime stays here (Relight.Cli.csproj says why).
    dotnet publish src/Relight.Cli -c Release -r $Runtime --no-restore `
        -p:RelightSingleFile=true -p:DebugType=embedded -p:ContinuousIntegrationBuild=true `
        -o $stage --nologo -v q
    $code = $LASTEXITCODE
    foreach ($entry in $locks.GetEnumerator()) {
        if (-not [Linq.Enumerable]::SequenceEqual([IO.File]::ReadAllBytes($entry.Key), $entry.Value)) { throw "The release build changed $($entry.Key): a locked restore must not." }
    }
    # The restore data back to the build's, so the next format or build sees all references.
    dotnet restore Relight.slnx -v q --nologo | Out-Null
    if ($code -ne 0) { throw "dotnet publish failed ($code)." }
    $global:LASTEXITCODE = 0
}
StopIfFailed
Step 'the exe carries the locked loader' {
    $exe = [IO.File]::ReadAllBytes((Join-Path $stage 'relight.exe'))
    $dll = [IO.File]::ReadAllBytes('artifacts/payload/binkw32.dll')
    $latin = [Text.Encoding]::Latin1   # one character per byte, so a text search is a byte search
    if ($latin.GetString($exe).IndexOf($latin.GetString($dll), [StringComparison]::Ordinal) -lt 0) { throw 'relight.exe does not contain the loader that was just built.' }
}
StopIfFailed
# The released program itself, started once: every other gate runs the Debug build's dll (test
# review B1). Only Windows can start it.
Step 'the exe starts' {
    if (-not $IsWindows) { Write-Output 'SKIPPED: relight.exe is a Windows program; it is started only when packing on Windows'; return }
    $exe = Join-Path $stage 'relight.exe'
    $said = (& $exe --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { throw "relight.exe --version ended with $LASTEXITCODE" }
    if ($said -notmatch '^\d+\.\d+\.\d+') { throw "relight.exe --version said '$said', not a version." }
    $about = (& $exe about | Out-String)
    if ($LASTEXITCODE -ne 0) { throw "relight.exe about ended with $LASTEXITCODE" }
    if ($about -notmatch [regex]::Escape(($said -split '\+')[0])) { throw "'relight about' does not name the version --version gave ($said)." }
    Write-Output "relight.exe --version: $said"
    $global:LASTEXITCODE = 0
}
StopIfFailed
Step 'licence texts' {
    $licences = Join-Path $stage 'licenses'
    New-Item -ItemType Directory -Force $licences | Out-Null
    foreach ($doc in 'LICENSE', 'NOTICE.md', 'THIRD_PARTY_NOTICES.md', 'CREDITS.md', 'README.md') { Copy-Item $doc $stage }
    # The script for a first run against a copy of the game (docs/testing.md).
    Copy-Item eng/first-test.ps1 $stage
    # The per-graphics-card guides, as pages for offline use (built by eng/guides.ps1; docs/guides).
    New-Item -ItemType Directory -Force (Join-Path $stage 'guides') | Out-Null
    Copy-Item docs/guides/*.html (Join-Path $stage 'guides')
    Copy-Item third_party/k1dc/LICENSE (Join-Path $licences 'K1-Modern-Driver-Compatibility-MPL-2.0.txt')
    Copy-Item third_party/k1dc/THIRD-PARTY-NOTICES (Join-Path $licences 'K1-Modern-Driver-Compatibility-THIRD-PARTY-NOTICES.txt')
    Copy-Item third_party/kpm-patches/LICENSE (Join-Path $licences 'KotOR-Patch-Manager-MIT.txt')

    # The .NET runtime inside the exe: its licence and notices, from the very runtime pack that was used.
    $assets = Get-Content "src/Relight.Cli/obj/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable
    $pack = $assets['project']['frameworks']['net10.0']['downloadDependencies'] | Where-Object { $_['name'] -eq "Microsoft.NETCore.App.Runtime.$Runtime" } | Select-Object -First 1
    if (-not $pack) { throw "The build does not name its runtime pack (Microsoft.NETCore.App.Runtime.$Runtime)." }
    $packVersion = ($pack['version'] -replace '[\[\]\s]', '' -split ',')[0]
    $folder = Join-Path $packages "microsoft.netcore.app.runtime.$Runtime/$packVersion".ToLowerInvariant()
    if (-not (Test-Path $folder) -or -not (Test-Path (Join-Path $folder 'LICENSE.TXT'))) { throw 'The .NET runtime pack with its licence files was not found.' }
    Copy-Item (Join-Path $folder 'LICENSE.TXT') (Join-Path $licences 'dotnet-runtime-LICENSE.txt')
    Copy-Item (Join-Path $folder 'THIRD-PARTY-NOTICES.TXT') (Join-Path $licences 'dotnet-runtime-THIRD-PARTY-NOTICES.txt')

    # The NuGet packages inside the exe: name, version, authors and copyright as each package
    # declares them, read from the package itself. All must be MIT; anything else stops the pack.
    $notShipped = 'MinVer', 'Microsoft.CodeAnalysis.BannedApiAnalyzers', 'Microsoft.NET.ILLink.Tasks'   # build-only: MinVer sets the version, the other two analyze (the exe is not trimmed)
    $lockFile = Get-Content 'src/Relight.Cli/packages.lock.json' -Raw | ConvertFrom-Json -AsHashtable
    $text = [Text.StringBuilder]::new()
    [void]$text.AppendLine("Packages compiled into relight.exe`n==================================`n")
    [void]$text.AppendLine("Each of these is under the MIT License, whose text is at the end of this file.`n")
    foreach ($name in ($lockFile['dependencies']['net10.0'].Keys | Sort-Object)) {
        $entry = $lockFile['dependencies']['net10.0'][$name]
        if ($entry['type'] -eq 'Project' -or $name -in $notShipped) { continue }
        $nuspec = Join-Path $packages "$($name.ToLowerInvariant())/$($entry['resolved'])/$($name.ToLowerInvariant()).nuspec"
        if (-not (Test-Path $nuspec)) { throw "No package description for $name $($entry['resolved'])." }
        $meta = ([xml](Get-Content $nuspec -Raw)).package.metadata
        $licence = if ($meta.license.'#text') { $meta.license.'#text' } else { "$($meta.license)" }
        if ($licence -ne 'MIT') { throw "$name declares the licence '$licence', not MIT: update THIRD_PARTY_NOTICES.md and this script." }
        [void]$text.AppendLine("$name $($entry['resolved'])")
        [void]$text.AppendLine("  Authors:   $($meta.authors)")
        if ($meta['copyright']) { [void]$text.AppendLine("  Copyright: $($meta['copyright'].InnerText)") }
        if ($meta['projectUrl']) { [void]$text.AppendLine("  Source:    $($meta['projectUrl'].InnerText)") }
        [void]$text.AppendLine()
    }
    [void]$text.AppendLine((Get-Content 'third_party/licenses/MIT.txt' -Raw))
    Set-Content (Join-Path $licences 'NuGet-packages-MIT.txt') $text.ToString()
}
StopIfFailed
Step 'zip and checksums' {
    $exe = Join-Path $stage 'relight.exe'
    if (-not (Test-Path $exe)) { throw 'relight.exe was not produced.' }
    $minver = @(dotnet msbuild src/Relight.Cli -t:MinVer -getProperty:MinVerVersion -p:Configuration=Release)
    if ($LASTEXITCODE -ne 0) { throw "MinVer failed (exit code $LASTEXITCODE): $($minver -join ' ')" }
    $version = ($minver | Select-Object -Last 1).Trim()
    if ($version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?$') { throw "MinVer gave '$version', which is not a version." }
    $commit = (git rev-parse HEAD).Trim()
    # SOURCE.txt names a commit as the source of this build. That is only true for a clean tree.
    $dirty = @(git status --porcelain)
    if ($dirty.Count -gt 0) {
        if ($env:RELIGHT_REQUIRE_NATIVE -eq '1') { throw "There are uncommitted changes ($($dirty.Count) files): a release is built from a commit." }
        $commit += '  (plus uncommitted changes: a developer build, not a release)'
    }
    # The GPL asks that whoever gets the program can get its source. Say exactly which source.
    Set-Content (Join-Path $stage 'SOURCE.txt') @"
Relight $version is free software under the GNU General Public License, version 3 (see LICENSE).

The complete source code of this exact build, including the loader (binkw32.dll) that
relight.exe installs into the game folder, is commit
  $commit
of the Relight repository:
  https://github.com/dusanjovanovich/kotor-relight
(tag v$version once that version is published there). If you received this program before the
repository was public: whoever gave it to you offers, for at least three years and at no
charge, to give you that complete source on request, as the licence requires.

Third-party parts and their licences: THIRD_PARTY_NOTICES.md and the licenses folder.
"@
    Get-ChildItem $stage -Filter *.pdb | Remove-Item
    # Signing, when it is configured (docs/adr/0015). Unsigned otherwise, and it says so.
    if (Test-Path "$PSScriptRoot/sign.ps1") {
        pwsh -NoProfile -File "$PSScriptRoot/sign.ps1" -Path $exe
        if ($LASTEXITCODE -ne 0) { throw 'Signing failed.' }
    }
    $zip = Join-Path $Output "relight-$version-$Runtime.zip"
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip

    # The loader self-test kit (native/build/selftest: a stand-in game and stand-in libraries) is built and run by
    # the gates, and no longer zipped into a release (M8): antivirus heuristics take the stand-in game, which
    # imitates the Steam game's layout, for a packed program (16 of 69 engines on VirusTotal, 2026-12-15).
    if (-not (Test-Path 'native/build/selftest/fakegame.exe')) { throw 'The self-test folder was not built.' }
    if ($SelfTest) {
        # For a developer's own test on a Windows PC: pwsh eng/pack.ps1 -SelfTest writes the kit beside the release
        # folder, never into it (nothing in artifacts/selftest is published).
        $kit = Join-Path $RepoRoot 'artifacts/selftest'
        Remove-Item -Recurse -Force $kit -ErrorAction SilentlyContinue
        $self = Join-Path $kit 'kit'
        New-Item -ItemType Directory -Force $kit | Out-Null
        Copy-Item -Recurse native/build/selftest $self
        Copy-Item native/testgame/run-all.cmd, native/testgame/run-selftest.cmd, native/testgame/run-selftest-wide.cmd, native/testgame/run-selftest-hud.cmd, native/testgame/run-selftest-save.cmd, native/testgame/run-selftest-gl.cmd, native/testgame/SELFTEST-README.txt $self
        Compress-Archive -Path (Join-Path $self '*') -DestinationPath (Join-Path $kit "relight-selftest-$version-win-x86.zip")
        Remove-Item -Recurse -Force $self
    }

    # The diagnostic loader (native/diag) is built and checked by eng/native.ps1 but no longer
    # shipped (M6): the save fix's "observe" mode answers what it was made for.

    # Nothing from this machine (paths, the user name) may travel in what is published.
    & "$PSScriptRoot/scan-paths.ps1" -Path @(Get-ChildItem $Output -Filter *.zip | ForEach-Object FullName)
    if ($LASTEXITCODE -ne 0) { throw 'The release files carry local paths or names.' }
    $lines = Get-ChildItem $Output -Filter *.zip | Sort-Object Name | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name }
    # Unix line ends on every build machine, so 'sha256sum -c' accepts the file anywhere.
    [IO.File]::WriteAllText((Join-Path (Resolve-Path $Output) 'SHA256SUMS.txt'), (($lines -join "`n") + "`n"))
    Write-Output $lines
}
StopIfFailed
Complete 'pack'
