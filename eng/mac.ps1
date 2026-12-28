#!/usr/bin/env pwsh
# What this Mac is missing for Relight, in one look (docs/contributing.md, Setup). Changes nothing.
#   - the Brewfile's entries, read from Homebrew's folders (install with `brew bundle`). Not `brew bundle check`:
#     it writes Homebrew's cache and asks the network, which a sandboxed editor session refuses (seen 2026-12-19)
#   - Homebrew's LLVM at the version native/LOADER.lock names: another one is a note, not a failure (the loader built
#     here may then be a developer build: eng/native.ps1 compares it; CI and the release build the shipped loader
#     with the locked LLVM: decided 2026-12-21)
#   - the .NET SDK version global.json pins (rollForward is off), through the `dotnet` on the PATH: Homebrew's dotnet
#     formula (which its powershell formula depends on) hides the cask's SDKs when it is linked (seen 2026-12-21)
#   - the pinned tools in artifacts/tools, each checked against its pin (pwsh eng/tools.ps1 -Name ...)
#   - the pre-push guard, installed in .git/hooks as the commit has it, with gitleaks at its pin
#     (pwsh eng/install-hooks.ps1)
#   - the two safety settings of docs/contributing.md: git's transfer.fsckObjects and HOMEBREW_VERIFY_ATTESTATIONS
# Exit 0 when nothing is missing (notes may be printed), 1 otherwise.
#   pwsh eng/mac.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/pinned-tools.ps1"
$root = Split-Path -Parent $PSScriptRoot
$missing = @()
$notes = @()

$brewPrefix = if (Get-Command brew -ErrorAction SilentlyContinue) { "$(brew --prefix 2>$null)".Trim() } else { '' }
if ($brewPrefix) {
    foreach ($entry in Get-Content (Join-Path $root 'Brewfile')) {
        if ($entry -notmatch '^\s*(brew|cask)\s+"([^"]+)"') { continue }
        $folder = if ($Matches[1] -eq 'cask') { 'Caskroom' } else { 'Cellar' }
        $name = $Matches[2] -replace '^.*/', ''
        if (-not (Test-Path -LiteralPath (Join-Path $brewPrefix "$folder/$name"))) { $missing += "Homebrew: $($Matches[1]) $name is not installed (brew bundle)" }
    }
    $lockLlvm = (Select-String -LiteralPath (Join-Path $root 'native/LOADER.lock') -Pattern '^llvm=(.+)$' | Select-Object -First 1).Matches.Groups[1].Value.Trim()
    $clang = Join-Path $brewPrefix 'opt/llvm/bin/clang'
    if (Test-Path -LiteralPath $clang) {
        $have = if ((& $clang --version | Select-Object -First 1) -match 'version (\d+\.\d+\.\d+)') { $Matches[1] } else { 'unknown' }
        if ($have -ne $lockLlvm) { $notes += "Homebrew's LLVM is $have, native/LOADER.lock is for ${lockLlvm}: the loader built here may be a developer build (eng/native.ps1 says so); CI and the release build the shipped one with $lockLlvm (docs/contributing.md, Setup)" }
    }
} else { $missing += 'Homebrew is not installed (https://brew.sh), then: brew bundle' }

$sdk = (Get-Content -Raw (Join-Path $root 'global.json') | ConvertFrom-Json).sdk.version
$dotnet = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
$sdks = if ($dotnet) { @(& $dotnet.Source --list-sdks 2>$null) } else { @() }
if (-not ($sdks | Where-Object { $_ -like "$sdk *" })) {
    # The cask installs into /usr/local/share/dotnet and links /usr/local/bin/dotnet.
    $cask = '/usr/local/share/dotnet'
    if (Test-Path -LiteralPath (Join-Path $cask "sdk/$sdk")) {
        $which = if ($dotnet) { "the dotnet on the PATH ($($dotnet.Source)) does not see it" } else { 'no dotnet is on the PATH' }
        $missing += ".NET SDK $sdk is installed in $cask, but ${which}: Homebrew's dotnet formula (it comes with the powershell formula) is linked ahead of the cask's. Run: brew unlink dotnet"
    } else {
        $missing += ".NET SDK $sdk (global.json) is not installed: brew install --cask dotnet-sdk@10 when the cask is at $sdk, otherwise Microsoft's installer for exactly $sdk (docs/contributing.md, Setup)"
    }
}

foreach ($tool in 'gitleaks', 'actionlint', 'zizmor') {
    try { $path = Resolve-PinnedTool -Tool $tool -Root $root -LocalOnly } catch { $path = $null; $missing += "$_" ; continue }
    if (-not $path) { $missing += "$tool is not in artifacts/tools (pwsh eng/tools.ps1 -Name $tool)" }
}

# The guard git runs is a copy in .git/hooks (eng/install-hooks.ps1 says why): it must be the one this commit has.
$install = 'pwsh eng/install-hooks.ps1'
$hooksPath = "$(git -C $root config --get core.hooksPath)".Trim()
$hooks = Join-Path "$(git -C $root rev-parse --path-format=absolute --git-common-dir)".Trim() 'hooks'
$guard = Join-Path $hooks 'pre-push'
$pinFile = Join-Path $hooks 'relight/gitleaks.pin'
$pin = Get-PinnedDownload -Tool gitleaks
if ($hooksPath) { $missing += "the pre-push guard is not on (core.hooksPath is '$hooksPath', so git looks there): $install" }
elseif (-not (Test-Path -LiteralPath $guard -PathType Leaf)) { $missing += "the pre-push guard is not installed: $install" }
elseif ("$(git -C $root hash-object --no-filters -- $guard)" -cne "$(git -C $root rev-parse HEAD:eng/hooks/pre-push)") { $missing += "the installed pre-push guard is not the one this commit has: $install" }
elseif (-not (Test-Path -LiteralPath $pinFile) -or "$(Get-Content -LiteralPath $pinFile)" -cne "$($pin.Version) $($pin.Sha256)") { $missing += "the pre-push guard's gitleaks is not at its pin ($($pin.Version)): $install" }

# The two safety settings of docs/contributing.md, "Setup".
if ("$(git config --global --get transfer.fsckObjects)".Trim() -ne 'true') { $missing += 'git does not check fetched objects: git config --global transfer.fsckObjects true' }
if ($env:HOMEBREW_VERIFY_ATTESTATIONS -ne '1') { $missing += 'Homebrew does not check bottle attestations: export HOMEBREW_VERIFY_ATTESTATIONS=1 in ~/.zprofile' }

$notes | ForEach-Object { Write-Output "note: $_" }
if ($missing) { $missing | ForEach-Object { Write-Output "missing: $_" }; exit 1 }
Write-Output "mac: everything Relight needs is here (Brewfile, .NET SDK $sdk, pinned tools, pre-push guard, git and Homebrew checks)"
exit 0
