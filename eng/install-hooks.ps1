#!/usr/bin/env pwsh
# Turns on the repository's tracked git hooks: sets core.hooksPath to eng/hooks in this clone's
# local git config. Today that is one hook, eng/hooks/pre-push (M5e audit M4): it refuses a push
# that would send a path on the internal list (eng/internal-paths.txt), an address that is not a
# GitHub noreply one, a tag that is not a release tag vX.Y.Z or vX.Y.Z-rc.N, the branch main, any tag
# from an automated tool's shell (CLAUDECODE set), or a secret gitleaks finds (gitleaks is required). Run it once per
# clone, before the first push. It changes nothing else; `git config --unset core.hooksPath` turns it off again.
#   pwsh eng/install-hooks.ps1
#   pwsh eng/pre-push-test.ps1     the hook's tests (temporary repositories; nothing kept)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = (git -C $PSScriptRoot rev-parse --show-toplevel).Trim()
if ($LASTEXITCODE -ne 0 -or -not $root) { throw 'install-hooks: not inside a git clone.' }
$hook = Join-Path $root 'eng/hooks/pre-push'
if (-not (Test-Path -LiteralPath $hook -PathType Leaf)) { throw "install-hooks: $hook is missing." }
if (-not $IsWindows) {
    $mode = (Get-Item -LiteralPath $hook).UnixFileMode
    if (-not ($mode -band [IO.UnixFileMode]::UserExecute)) { throw "install-hooks: $hook is not executable (git update-index --chmod=+x eng/hooks/pre-push, then check it out again)." }
}
$before = "$(git -C $root config --local --get core.hooksPath)".Trim()
git -C $root config --local core.hooksPath eng/hooks
if ($LASTEXITCODE -ne 0) { throw 'install-hooks: git config failed.' }
if ($before -and $before -ne 'eng/hooks') { Write-Output "install-hooks: core.hooksPath was '$before'; hooks there no longer run." }
Write-Output 'install-hooks: core.hooksPath = eng/hooks (pre-push guard on)'
exit 0
