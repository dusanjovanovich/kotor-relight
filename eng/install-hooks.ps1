#!/usr/bin/env pwsh
# Installs the pre-push guard into this clone's own .git/hooks: the guard (eng/hooks/pre-push) and, beside it in
# relight/, the pinned gitleaks it runs. Run it once per clone, before the first push, and again when either changes
# (eng/mac.ps1 says when). The guard refuses a push that would send a path on the internal list
# (eng/internal-paths.txt), an address that is not a GitHub noreply one, a tag that is not a release tag vX.Y.Z or
# vX.Y.Z-rc.N, the branch main, any tag from an automated tool's shell (CLAUDECODE set), or a secret gitleaks finds.
#
# Why a copy: a push runs with its user's full rights, while a coding tool's sandbox can write the working tree but
# not .git/hooks. Until 2026-12-28 git ran the guard, and through it two scripts and gitleaks, straight from the
# working tree (core.hooksPath eng/hooks), so whatever a sandboxed command left there would have run at the next push.
# What is installed is what the commit has: the files used here are compared with HEAD, and the bytes of gitleaks'
# download that are hashed are the bytes unpacked, both inside .git/hooks.
#   pwsh eng/tools.ps1 -Name gitleaks     fetches the pinned download, first
#   pwsh eng/install-hooks.ps1
#   pwsh eng/pre-push-test.ps1            the guard's and this script's tests (temporary repositories; nothing kept)
# To turn the guard off again: delete .git/hooks/pre-push and .git/hooks/relight.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = "$(git -C $PSScriptRoot rev-parse --show-toplevel)".Trim()
if ($LASTEXITCODE -ne 0 -or -not $root) { throw 'install-hooks: not inside a git clone.' }

# The blob a file has in the commit, and the one its bytes make.
function Get-CommitBlob([string]$Path) { return "$(git -C $root rev-parse -q --verify "HEAD:$Path")".Trim() }
function Get-FileBlob([string]$File) { return "$(git -C $root hash-object --no-filters -- $File)".Trim() }
foreach ($path in 'eng/install-hooks.ps1', 'eng/pinned-tools.ps1', 'eng/hooks/pre-push') {
    $file = Join-Path $root $path
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "install-hooks: $path is missing." }
    if ((Get-FileBlob $file) -cne (Get-CommitBlob $path)) { throw "install-hooks: $path is not what the commit has. Look at git diff $path; commit the change or undo it, then run this again. Nothing was installed." }
}
. "$PSScriptRoot/pinned-tools.ps1"

$hooks = Join-Path "$(git -C $root rev-parse --path-format=absolute --git-common-dir)".Trim() 'hooks'
$guard = Join-Path $hooks 'pre-push'
if ((Test-Path -LiteralPath $guard) -and -not (Select-String -LiteralPath $guard -SimpleMatch "Relight's pre-push guard" -Quiet)) {
    throw "install-hooks: $guard is another hook, not Relight's. Move it away first. Nothing was installed."
}
$pin = Get-PinnedDownload -Tool gitleaks
$kept = Join-Path $root "artifacts/tools/gitleaks/$($pin.FileName)"
if (-not (Test-Path -LiteralPath $kept -PathType Leaf)) { throw 'install-hooks: the pinned gitleaks is not here yet: pwsh eng/tools.ps1 -Name gitleaks, then run this again. Nothing was installed.' }

$staging = Join-Path $hooks 'relight.new'
$folder = Join-Path $hooks 'relight'
Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path (Join-Path $staging 'unpacked') | Out-Null
try {
    # Copied first, judged after: what is judged is what stays.
    $stagedGuard = Join-Path $staging 'pre-push'
    Copy-Item -LiteralPath (Join-Path $root 'eng/hooks/pre-push') -Destination $stagedGuard
    if ((Get-FileBlob $stagedGuard) -cne (Get-CommitBlob 'eng/hooks/pre-push')) { throw 'install-hooks: eng/hooks/pre-push changed while it was copied. Nothing was installed.' }

    $archive = Join-Path $staging $pin.FileName
    Copy-Item -LiteralPath $kept -Destination $archive
    $actual = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -cne $pin.Sha256) { throw "install-hooks: $kept is not the pinned file (its SHA-256 is $actual, the pin is $($pin.Sha256)). Delete artifacts/tools/gitleaks and run: pwsh eng/tools.ps1 -Name gitleaks. Nothing was installed." }
    Expand-PinnedArchive $archive (Join-Path $staging 'unpacked')
    $exe = if ($IsWindows) { '.exe' } else { '' }
    $program = Join-Path $staging "unpacked/$($pin.Binary)$exe"
    if (-not (Test-Path -LiteralPath $program -PathType Leaf)) { throw "install-hooks: no $($pin.Binary)$exe in $($pin.FileName). Nothing was installed." }
    Move-Item -LiteralPath $program -Destination (Join-Path $staging "gitleaks$exe")
    Set-Content -LiteralPath (Join-Path $staging 'gitleaks.pin') -Value "$($pin.Version) $($pin.Sha256)"
    Remove-Item -LiteralPath (Join-Path $staging 'unpacked'), $archive -Recurse -Force
    if (-not $IsWindows) {
        foreach ($name in 'pre-push', 'gitleaks') {
            $item = Get-Item -LiteralPath (Join-Path $staging $name)
            $item.UnixFileMode = $item.UnixFileMode -bor [IO.UnixFileMode]::UserExecute
        }
    }

    # A stop between these leaves a guard without its gitleaks, which refuses every push.
    Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
    Move-Item -LiteralPath $staging -Destination $folder
    Move-Item -LiteralPath (Join-Path $folder 'pre-push') -Destination $guard -Force
} finally { Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue }

# git runs .git/hooks only when core.hooksPath names no other folder.
if (git -C $root config --local --get core.hooksPath) {
    git -C $root config --local --unset-all core.hooksPath
    if ($LASTEXITCODE -ne 0) { throw 'install-hooks: the guard is installed, but core.hooksPath could not be unset, so git does not run it: git config --local --unset-all core.hooksPath' }
}
$other = "$(git -C $root config --get core.hooksPath)".Trim()
if ($other) { throw "install-hooks: the guard is installed, but your own git settings set core.hooksPath to '$other', so git does not run it here." }
Write-Output "install-hooks: the pre-push guard is in $hooks, with gitleaks $($pin.Version)"
exit 0
