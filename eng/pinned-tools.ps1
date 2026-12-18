# The tools the gates download, each pinned by version and SHA-256, and how a script finds one. Dot-source this
# file: eng/tools.ps1 installs the tools, eng/supply-chain.ps1 and eng/clean-history.ps1 run them, and
# eng/hooks/pre-push asks `pwsh eng/tools.ps1 -Name gitleaks -Find` for its gitleaks. Tested by eng/tools-test.ps1.
#
# Where a tool comes from (Resolve-PinnedTool):
#   1. The pinned copy in artifacts/tools/<name>/. eng/tools.ps1 keeps the download there; at every use its SHA-256
#      is computed again and must equal the pin below, and the program is unpacked from it afresh over whatever is
#      in the folder. A changed or swapped file there is refused, never run.
#   2. Only in CI (CI=true, as GitHub sets it): a copy on PATH that reports the pinned version, put there by a
#      setup step. A copy on PATH on a developer's machine (Homebrew's, say) is never used: its version can differ
#      from the pin, and the gate's result with it.
#   Else the tool is not installed, and the caller says SKIPPED or fails (RELIGHT_REQUIRE_TOOLS).
#
# Updating a pin: take the new SHA-256 from the project's own release (its checksums file, or the digest GitHub
# shows next to each release file), never from a download made for the purpose. llvm must stay the version in
# native/LOADER.lock; the workflows check it after installing.
Set-StrictMode -Version Latest
$script:RelightToolsRoot = Split-Path -Parent $PSScriptRoot

$relightGh = 'https://github.com'
$script:RelightToolPins = [ordered]@{
    gitleaks   = @{
        Version = '8.30.1'; Binary = 'gitleaks'; VersionArgs = @('version')
        Files   = @{
            'linux-x64'    = "$relightGh/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_linux_x64.tar.gz", '551f6fc83ea457d62a0d98237cbad105af8d557003051f41f3e7ca7b3f2470eb'
            'windows-x64'  = "$relightGh/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_windows_x64.zip", 'd29144deff3a68aa93ced33dddf84b7fdc26070add4aa0f4513094c8332afc4e'
            'darwin-arm64' = "$relightGh/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_darwin_arm64.tar.gz", 'b40ab0ae55c505963e365f271a8d3846efbc170aa17f2607f13df610a9aeb6a5'
        }
    }
    actionlint = @{
        Version = '1.7.12'; Binary = 'actionlint'; VersionArgs = @('-version')
        Files   = @{
            'linux-x64'    = "$relightGh/rhysd/actionlint/releases/download/v1.7.12/actionlint_1.7.12_linux_amd64.tar.gz", '8aca8db96f1b94770f1b0d72b6dddcb1ebb8123cb3712530b08cc387b349a3d8'
            'windows-x64'  = "$relightGh/rhysd/actionlint/releases/download/v1.7.12/actionlint_1.7.12_windows_amd64.zip", '6e7241b51e6817ea6a047693d8e6fed13b31819c9a0dd6c5a726e1592d22f6e9'
            'darwin-arm64' = "$relightGh/rhysd/actionlint/releases/download/v1.7.12/actionlint_1.7.12_darwin_arm64.tar.gz", 'aba9ced2dee8d27fecca3dc7feb1a7f9a52caefa1eb46f3271ea66b6e0e6953f'
        }
    }
    zizmor     = @{
        Version = '1.33.1'; Binary = 'zizmor'; VersionArgs = @('--version')
        Files   = @{
            'linux-x64'    = "$relightGh/zizmorcore/zizmor/releases/download/v1.33.1/zizmor-x86_64-unknown-linux-gnu.tar.gz", '3e6a301c7a820a2501915f5a9de8c0486da82bdec7965f068477538a98743d43'
            'windows-x64'  = "$relightGh/zizmorcore/zizmor/releases/download/v1.33.1/zizmor-x86_64-pc-windows-msvc.zip", 'f02ebeedf651da468b4de19d31f0609050af74e11be41dc46d82e355cf44f68b'
            'darwin-arm64' = "$relightGh/zizmorcore/zizmor/releases/download/v1.33.1/zizmor-aarch64-apple-darwin.tar.gz", '68516d45723aac36e9c87c47d56e8418009fcb919c6ceb44514d85b9d0c1c011'
        }
    }
    # LLVM's Windows installer, unpacked with an administrative install (msiexec /a): nothing is registered and the
    # LLVM the runner image already has is left alone. CI and the release build use it right after its download on
    # a fresh machine (through RELIGHT_LLVM_BIN), so it is not looked up through Resolve-PinnedTool.
    llvm       = @{
        Version = '23.1.7'; Binary = 'clang'; VersionArgs = @('--version')
        Files   = @{
            'windows-x64' = "$relightGh/llvm/llvm-project/releases/download/llvmorg-23.1.7/LLVM-23.1.7-win64.msi", 'cd0b22824b56c238f1049d87d62e849469b1cc8e8101b594e1d96d66d12ddbac'
        }
    }
}

# This machine, as the pins name it: linux-x64, windows-x64, darwin-arm64.
function Get-ToolPlatform {
    $arch = switch ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture) { 'X64' { 'x64' } 'Arm64' { 'arm64' } default { "$_" } }
    $os = if ($IsWindows) { 'windows' } elseif ($IsMacOS) { 'darwin' } elseif ($IsLinux) { 'linux' } else { 'unknown' }
    return "$os-$arch"
}

# One tool's pin for this machine: version, program name, download URL, SHA-256 and the download's file name.
function Get-PinnedDownload {
    param([Parameter(Mandatory)][string]$Tool, [System.Collections.IDictionary]$Pins = $script:RelightToolPins)
    if (-not $Pins.Contains($Tool)) { throw "No pinned tool called '$Tool'. Known: $($Pins.Keys -join ', ')." }
    $pin = $Pins[$Tool]
    $platform = Get-ToolPlatform
    if (-not $pin.Files.ContainsKey($platform)) { throw "$Tool has no pinned download for $platform." }
    $url, $sha = $pin.Files[$platform]
    return [pscustomobject]@{
        Tool = $Tool; Version = $pin.Version; Binary = $pin.Binary; VersionArgs = @($pin.VersionArgs)
        Url = $url; Sha256 = $sha; FileName = [Uri]::UnescapeDataString(([Uri]$url).Segments[-1])
    }
}

function Expand-PinnedArchive([string]$Archive, [string]$Destination) {
    if ($Archive.EndsWith('.tar.gz')) {
        tar -xzf $Archive -C $Destination
        if ($LASTEXITCODE -ne 0) { throw "tar could not unpack $Archive." }
    } elseif ($Archive.EndsWith('.zip')) {
        Expand-Archive -LiteralPath $Archive -DestinationPath $Destination -Force
    } else {
        throw "Do not know how to unpack $Archive."
    }
}

# The pinned copy under <Root>/artifacts/tools/<Tool>/: the download kept there is hashed now and must equal the
# pin, then the program is unpacked from it again. $null when there is no download there; a throw when it is not
# the pinned file.
function Get-PinnedCopy {
    param([Parameter(Mandatory)][string]$Tool, [string]$Root = $script:RelightToolsRoot, [System.Collections.IDictionary]$Pins = $script:RelightToolPins)
    $download = Get-PinnedDownload -Tool $Tool -Pins $Pins
    $folder = Join-Path $Root "artifacts/tools/$Tool"
    $archive = Join-Path $folder $download.FileName
    if (-not (Test-Path -LiteralPath $archive -PathType Leaf)) { return $null }
    $actual = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -cne $download.Sha256) {
        throw "${Tool}: $archive is not the pinned file (its SHA-256 is $actual, the pin is $($download.Sha256)). Refused. Delete artifacts/tools/$Tool and run: pwsh eng/tools.ps1 -Name $Tool"
    }
    Expand-PinnedArchive $archive $folder
    $exe = if ($IsWindows) { '.exe' } else { '' }
    $binary = Get-ChildItem -LiteralPath $folder -Recurse -File -Filter "$($download.Binary)$exe" | Select-Object -First 1
    if (-not $binary) { throw "${Tool}: no $($download.Binary)$exe in $archive." }
    return $binary.FullName
}

# Whether a program reports the pinned version (its own version command, e.g. `gitleaks version`).
function Test-ToolVersion([string]$Path, $Download) {
    $said = & $Path @($Download.VersionArgs) 2>&1 | Out-String
    return $said -match ('(?<![0-9.])v?' + [regex]::Escape($Download.Version) + '(?![0-9.])')
}

# What a script runs: the pinned copy (checked now), else in CI a copy on PATH at the pinned version, else $null.
# -LocalOnly: the pinned copy or $null (eng/hooks/pre-push looks on PATH itself, where a shell script counts).
function Resolve-PinnedTool {
    param([Parameter(Mandatory)][string]$Tool, [string]$Root = $script:RelightToolsRoot, [System.Collections.IDictionary]$Pins = $script:RelightToolPins, [switch]$LocalOnly)
    $copy = Get-PinnedCopy -Tool $Tool -Root $Root -Pins $Pins
    if ($copy) { return $copy }
    if ($LocalOnly -or $env:CI -ne 'true') { return $null }
    $download = Get-PinnedDownload -Tool $Tool -Pins $Pins
    $command = Get-Command $download.Binary -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command -and (Test-ToolVersion $command.Source $download)) { return $command.Source }
    return $null
}
