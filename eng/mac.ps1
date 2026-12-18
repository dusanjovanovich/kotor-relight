#!/usr/bin/env pwsh
# What this Mac is missing for Relight, in one look (docs/contributing.md, Setup). Changes nothing.
#   - the Brewfile's entries (`brew bundle check --no-upgrade`; install with `brew bundle`)
#   - the .NET SDK version global.json pins (rollForward is off)
#   - the pinned tools in artifacts/tools, each checked against its pin (pwsh eng/tools.ps1 -Name ...)
#   - the pre-push guard (core.hooksPath eng/hooks; pwsh eng/install-hooks.ps1), unchanged from the commit
#   - csharp-ls, the editor's C# language server, at its pin when it is installed (optional: no gate uses it)
# Exit 0 when nothing is missing, 1 otherwise.
#   pwsh eng/mac.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/pinned-tools.ps1"
$root = Split-Path -Parent $PSScriptRoot
$missing = @()

if (Get-Command brew -ErrorAction SilentlyContinue) {
    $out = brew bundle check --no-upgrade --verbose --file (Join-Path $root 'Brewfile') 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { $missing += "Homebrew: $(($out -split "`n" | Where-Object { $_ -match '\S' -and $_ -notmatch 'Satisfy missing' }) -join '; ') (brew bundle)" }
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

if ($missing) { $missing | ForEach-Object { Write-Output "missing: $_" }; exit 1 }
Write-Output "mac: everything Relight needs is here (Brewfile, .NET SDK $sdk, pinned tools, pre-push guard)"
exit 0
