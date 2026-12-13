#!/usr/bin/env pwsh
# The tools the gates and the workflows download, each at a pinned version and refused unless its SHA-256
# is the one written below. Nothing here is installed system-wide: each tool is unpacked into
# artifacts/tools/<name>/, where eng/supply-chain.ps1 looks first.
#   pwsh eng/tools.ps1 -Name gitleaks,actionlint,zizmor   (Linux x64, Windows x64, macOS arm64)
#   pwsh eng/tools.ps1 -Name llvm                         (Windows x64 only: the loader's compiler, the
#                                                          version in native/LOADER.lock)
# In GitHub Actions (GITHUB_PATH is set) each tool's folder is put on PATH for the later steps, and
# LLVM's folder is also written to RELIGHT_LLVM_BIN, which eng/native.ps1 reads.
#
# Updating a pin: take the new SHA-256 from the project's own release (its checksums file, or the
# digest GitHub shows next to each release file), never from a download made for the purpose.
# llvm must stay the version in native/LOADER.lock; the workflows check it after installing.
param([Parameter(Mandatory)][string[]]$Name)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue' # the progress bar makes Invoke-WebRequest many times slower
$RepoRoot = Split-Path -Parent $PSScriptRoot

$gh = 'https://github.com'
$pins = [ordered]@{
    gitleaks   = @{
        Version = '8.30.1'; Binary = 'gitleaks'
        Files   = @{
            'linux-x64'    = "$gh/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_linux_x64.tar.gz", '551f6fc83ea457d62a0d98237cbad105af8d557003051f41f3e7ca7b3f2470eb'
            'windows-x64'  = "$gh/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_windows_x64.zip", 'd29144deff3a68aa93ced33dddf84b7fdc26070add4aa0f4513094c8332afc4e'
            'darwin-arm64' = "$gh/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_darwin_arm64.tar.gz", 'b40ab0ae55c505963e365f271a8d3846efbc170aa17f2607f13df610a9aeb6a5'
        }
    }
    actionlint = @{
        Version = '1.7.12'; Binary = 'actionlint'
        Files   = @{
            'linux-x64'    = "$gh/rhysd/actionlint/releases/download/v1.7.12/actionlint_1.7.12_linux_amd64.tar.gz", '8aca8db96f1b94770f1b0d72b6dddcb1ebb8123cb3712530b08cc387b349a3d8'
            'windows-x64'  = "$gh/rhysd/actionlint/releases/download/v1.7.12/actionlint_1.7.12_windows_amd64.zip", '6e7241b51e6817ea6a047693d8e6fed13b31819c9a0dd6c5a726e1592d22f6e9'
            'darwin-arm64' = "$gh/rhysd/actionlint/releases/download/v1.7.12/actionlint_1.7.12_darwin_arm64.tar.gz", 'aba9ced2dee8d27fecca3dc7feb1a7f9a52caefa1eb46f3271ea66b6e0e6953f'
        }
    }
    zizmor     = @{
        Version = '1.33.1'; Binary = 'zizmor'
        Files   = @{
            'linux-x64'    = "$gh/zizmorcore/zizmor/releases/download/v1.33.1/zizmor-x86_64-unknown-linux-gnu.tar.gz", '3e6a301c7a820a2501915f5a9de8c0486da82bdec7965f068477538a98743d43'
            'windows-x64'  = "$gh/zizmorcore/zizmor/releases/download/v1.33.1/zizmor-x86_64-pc-windows-msvc.zip", 'f02ebeedf651da468b4de19d31f0609050af74e11be41dc46d82e355cf44f68b'
            'darwin-arm64' = "$gh/zizmorcore/zizmor/releases/download/v1.33.1/zizmor-aarch64-apple-darwin.tar.gz", '68516d45723aac36e9c87c47d56e8418009fcb919c6ceb44514d85b9d0c1c011'
        }
    }
    # LLVM's Windows installer, unpacked with an administrative install (msiexec /a): nothing is
    # registered and the LLVM the runner image already has is left alone.
    llvm       = @{
        Version = '23.1.7'; Binary = 'clang'
        Files   = @{
            'windows-x64' = "$gh/llvm/llvm-project/releases/download/llvmorg-23.1.7/LLVM-23.1.7-win64.msi", 'cd0b22824b56c238f1049d87d62e849469b1cc8e8101b594e1d96d66d12ddbac'
        }
    }
}

$arch = switch ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture) { 'X64' { 'x64' } 'Arm64' { 'arm64' } default { "$_" } }
$os = if ($IsWindows) { 'windows' } elseif ($IsMacOS) { 'darwin' } elseif ($IsLinux) { 'linux' } else { 'unknown' }
$platform = "$os-$arch"
$exe = if ($IsWindows) { '.exe' } else { '' }

function Install-Tool([string]$Tool) {
    if (-not $pins.Contains($Tool)) { throw "No pinned tool called '$Tool'. Known: $($pins.Keys -join ', ')." }
    $pin = $pins[$Tool]
    if (-not $pin.Files.ContainsKey($platform)) { throw "$Tool has no pinned download for $platform." }
    $url, $sha = $pin.Files[$platform]
    $home_ = Join-Path $RepoRoot "artifacts/tools/$Tool"
    $marker = Join-Path $home_ '.pinned'
    $stamp = "$($pin.Version) $sha"

    $binary = $null
    if ((Test-Path -LiteralPath $marker) -and (Get-Content -LiteralPath $marker -Raw).Trim() -ceq $stamp) {
        $binary = Get-ChildItem -LiteralPath $home_ -Recurse -File -Filter "$($pin.Binary)$exe" | Select-Object -First 1
    }
    if (-not $binary) {
        $downloads = Join-Path $RepoRoot 'artifacts/tools/downloads'
        New-Item -ItemType Directory -Force $downloads | Out-Null
        $file = Join-Path $downloads ([Uri]::UnescapeDataString(([Uri]$url).Segments[-1]))
        Invoke-WebRequest -Uri $url -OutFile $file -MaximumRetryCount 3 -RetryIntervalSec 5
        $actual = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -cne $sha) {
            Remove-Item -LiteralPath $file -Force
            throw "$Tool $($pin.Version): the download's SHA-256 is $actual, the pinned one is $sha. Refused and deleted."
        }
        $staging = "$home_.new"
        Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force $staging | Out-Null
        if ($file.EndsWith('.tar.gz')) {
            tar -xzf $file -C $staging
            if ($LASTEXITCODE -ne 0) { throw "tar could not unpack $file." }
        } elseif ($file.EndsWith('.zip')) {
            Expand-Archive -LiteralPath $file -DestinationPath $staging
        } elseif ($file.EndsWith('.msi')) {
            $process = Start-Process msiexec.exe -ArgumentList '/a', "`"$file`"", '/qn', "TARGETDIR=`"$staging`"" -Wait -PassThru
            if ($process.ExitCode -ne 0) { throw "msiexec /a failed for $file (exit code $($process.ExitCode))." }
        } else {
            throw "Do not know how to unpack $file."
        }
        Set-Content -LiteralPath (Join-Path $staging '.pinned') $stamp
        Remove-Item -LiteralPath $home_ -Recurse -Force -ErrorAction SilentlyContinue
        Move-Item -LiteralPath $staging $home_
        Remove-Item -LiteralPath $file -Force
        $binary = Get-ChildItem -LiteralPath $home_ -Recurse -File -Filter "$($pin.Binary)$exe" | Select-Object -First 1
        if (-not $binary) { throw "$Tool $($pin.Version): no $($pin.Binary)$exe in what was unpacked." }
    }
    $folder = $binary.DirectoryName
    if ($env:GITHUB_PATH) {
        Add-Content -LiteralPath $env:GITHUB_PATH $folder
        if ($Tool -eq 'llvm') { Add-Content -LiteralPath $env:GITHUB_ENV "RELIGHT_LLVM_BIN=$folder" }
    }
    Write-Output "$Tool $($pin.Version) ($platform): $folder"
}

foreach ($tool in @($Name | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })) { Install-Tool $tool }
