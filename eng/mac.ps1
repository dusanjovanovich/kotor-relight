#!/usr/bin/env pwsh
# What this Mac is missing for Relight, in one look (docs/contributing.md, Setup). Changes nothing.
#   - the Brewfile's entries, read from Homebrew's folders (install with `brew bundle`). Not `brew bundle check`:
#     it writes Homebrew's cache and asks the network, which Claude Code's sandbox refuses (seen 2026-12-19)
#   - Homebrew's LLVM at the version native/LOADER.lock names (a `brew upgrade` to another one gives a developer
#     build, which eng/native.ps1 can only mark SKIPPED)
#   - the .NET SDK version global.json pins (rollForward is off)
#   - the pinned tools in artifacts/tools, each checked against its pin (pwsh eng/tools.ps1 -Name ...)
#   - the pre-push guard (core.hooksPath eng/hooks; pwsh eng/install-hooks.ps1), unchanged from the commit
#   - csharp-ls, the editor's C# language server, at its pin when it is installed (optional: no gate uses it)
#   - the two safety settings of docs/contributing.md: git's transfer.fsckObjects and HOMEBREW_VERIFY_ATTESTATIONS
# Exit 0 when nothing is missing, 1 otherwise.
#   pwsh eng/mac.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/pinned-tools.ps1"
$root = Split-Path -Parent $PSScriptRoot
$missing = @()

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
        if ($have -ne $lockLlvm) { $missing += "Homebrew's LLVM is $have, native/LOADER.lock is for ${lockLlvm}: the loader built here is a developer build (docs/dependencies.md, LLVM)" }
    }
} else { $missing += 'Homebrew is not installed (https://brew.sh), then: brew bundle' }

$sdk = (Get-Content -Raw (Join-Path $root 'global.json') | ConvertFrom-Json).sdk.version
$sdks = if (Get-Command dotnet -ErrorAction SilentlyContinue) { @(dotnet --list-sdks 2>$null) } else { @() }
if (-not ($sdks | Where-Object { $_ -like "$sdk *" })) { $missing += ".NET SDK $sdk (global.json) is not installed (brew install --cask dotnet-sdk@10, at that version)" }

foreach ($tool in 'gitleaks', 'actionlint', 'zizmor') {
    try { $path = Resolve-PinnedTool -Tool $tool -Root $root -LocalOnly } catch { $path = $null; $missing += "$_" ; continue }
    if (-not $path) { $missing += "$tool is not in artifacts/tools (pwsh eng/tools.ps1 -Name $tool)" }
}

$hooks = "$(git -C $root config --get core.hooksPath)".Trim()
if ($hooks -ne 'eng/hooks') { $missing += "the pre-push guard is not on (core.hooksPath is '$hooks'): pwsh eng/install-hooks.ps1" }
# The hooks run straight from the tracked files: one changed here (an `exit 0` added, say) is not the guard the
# repository has. The hook tests in check and CI fail on such a change too (seen 2026-12-18: 26 cases).
$changed = @(git -C $root status --porcelain -- eng/hooks)
if ($changed) { $missing += "eng/hooks differs from the commit ($(($changed | ForEach-Object { $_.Substring(3) }) -join ', ')): look at git diff eng/hooks" }

# The editor's C# language server: optional, but when installed it must be the pinned version (a dotnet global tool
# runs with the developer's rights at every session start).
$csharpLs = '0.29.0'
$tools = if (Get-Command dotnet -ErrorAction SilentlyContinue) { @(dotnet tool list --global 2>$null) } else { @() }
$line = $tools | Where-Object { $_ -match '^csharp-ls\s' } | Select-Object -First 1
if ($line -and $line -notmatch "^csharp-ls\s+$([regex]::Escape($csharpLs))\s") {
    $missing += "csharp-ls is not at $csharpLs ($($line -replace '\s+', ' ')): dotnet tool update --global csharp-ls --version $csharpLs"
}

# The two safety settings of docs/contributing.md, "Setup".
if ("$(git config --global --get transfer.fsckObjects)".Trim() -ne 'true') { $missing += 'git does not check fetched objects: git config --global transfer.fsckObjects true' }
if ($env:HOMEBREW_VERIFY_ATTESTATIONS -ne '1') { $missing += 'Homebrew does not check bottle attestations: export HOMEBREW_VERIFY_ATTESTATIONS=1 in ~/.zprofile' }

if ($missing) { $missing | ForEach-Object { Write-Output "missing: $_" }; exit 1 }
Write-Output "mac: everything Relight needs is here (Brewfile, LLVM $lockLlvm, .NET SDK $sdk, pinned tools, pre-push guard, git and Homebrew checks)"
exit 0
