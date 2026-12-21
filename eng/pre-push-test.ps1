#!/usr/bin/env pwsh
# Tests for eng/hooks/pre-push (M5e audit M4), in temporary repositories: a bare "remote" and a clone
# whose core.hooksPath is this repository's eng/hooks. Nothing outside the temporary folder is touched.
#   pwsh -NoProfile -File eng/pre-push-test.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$bad = @()
function Expect { param([bool]$Ok, [string]$What) if (-not $Ok) { $script:bad += $What } }

$hooks = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'hooks')).Path
$good = '1+someone@users.noreply.github.com'
$private = 'someone' + '@' + 'example.org' # built from pieces: the leak gate reads this file
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('relight-pre-push-test-' + [Guid]::NewGuid().ToString('N'))
$saved = @{}
foreach ($name in 'GIT_CONFIG_GLOBAL', 'GIT_CONFIG_NOSYSTEM', 'GIT_AUTHOR_NAME', 'GIT_AUTHOR_EMAIL', 'GIT_COMMITTER_NAME', 'GIT_COMMITTER_EMAIL', 'CLAUDECODE', 'PATH', 'CI', 'GITHUB_ACTIONS') { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }
New-Item -ItemType Directory -Path $scratch | Out-Null
$env:GIT_CONFIG_GLOBAL = Join-Path $scratch 'empty.gitconfig'
Set-Content -LiteralPath $env:GIT_CONFIG_GLOBAL -Value ''
$env:GIT_CONFIG_NOSYSTEM = '1'
$env:CLAUDECODE = $null # this may run inside an automated tool's shell; the cases below set it themselves

# The real, pinned gitleaks, when this repository has it (pwsh eng/tools.ps1 -Name gitleaks), for two cases: its
# download is copied into those cases' clones. Every other case uses a stand-in on PATH that reports the pinned
# version and a secret when a commit holds the marker below, so the cases run the same on every machine. A
# gitleaks on PATH counts only in CI, so those cases set CI=true; the hook's lookup is eng/pinned-tools.ps1.
. (Join-Path $PSScriptRoot 'pinned-tools.ps1')
$pin = Get-PinnedDownload -Tool gitleaks
$realArchive = Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts/tools/gitleaks/$($pin.FileName)"
if (-not (Test-Path -LiteralPath $realArchive) -or (Get-FileHash -LiteralPath $realArchive -Algorithm SHA256).Hash.ToLowerInvariant() -cne $pin.Sha256) { $realArchive = $null }
$marker = 'PLANTED' + '-SECRET-' + 'MARKER' # built from pieces, so this file itself holds no marker
function New-Stub([string]$Folder, [string]$Version) {
    New-Item -ItemType Directory -Path $Folder | Out-Null
    $file = Join-Path $Folder 'gitleaks'
    Set-Content -LiteralPath $file -NoNewline -Value "#!/bin/sh`nif [ `"`$1`" = version ]; then echo '$Version'; exit 0; fi`nif git log -p --all | grep -q '$marker'; then echo 'leak: $marker'; exit 1; fi`nexit 0`n"
    if (-not $IsWindows) { chmod +x $file }
}
$stubs = Join-Path $scratch 'bin'
New-Stub $stubs $pin.Version
$otherStubs = Join-Path $scratch 'bin-other'
New-Stub $otherStubs '8.0.0'
$env:CI = 'true'
$env:GITHUB_ACTIONS = 'true' # with CI=true: what GitHub's runner sets; the cases below take either away
$sep = [IO.Path]::PathSeparator
# PATH without any folder that holds a gitleaks, for the stand-in and for the "missing" case.
$bare = (($saved['PATH'] -split [regex]::Escape($sep)) | Where-Object { $_ -and -not (Test-Path -LiteralPath (Join-Path $_ 'gitleaks')) -and -not (Test-Path -LiteralPath (Join-Path $_ 'gitleaks.exe')) }) -join $sep
# The hook needs pwsh, which may share a folder with a gitleaks (Homebrew's): a folder of its own keeps it on PATH.
if (-not $IsWindows) {
    $pwshOnly = Join-Path $scratch 'pwsh-bin'
    New-Item -ItemType Directory -Path $pwshOnly | Out-Null
    New-Item -ItemType SymbolicLink -Path (Join-Path $pwshOnly 'pwsh') -Target (Get-Process -Id $PID).Path | Out-Null
    $bare = $bare + $sep + $pwshOnly
}
$env:PATH = $stubs + $sep + $bare

function Use-Identity([string]$Author = $good, [string]$Committer = $good) {
    $env:GIT_AUTHOR_NAME = 'Someone'; $env:GIT_AUTHOR_EMAIL = $Author
    $env:GIT_COMMITTER_NAME = 'Someone'; $env:GIT_COMMITTER_EMAIL = $Committer
}

# A remote with one clean commit on main, and a clone of it with the hook on.
function New-Case([string]$Name) {
    Use-Identity
    $remote = Join-Path $scratch "$Name.git"
    $work = Join-Path $scratch $Name
    git init -q --bare -b main $remote
    git init -q -b main $work
    New-Item -ItemType Directory -Path (Join-Path $work 'eng') | Out-Null
    Set-Content -LiteralPath (Join-Path $work 'eng/internal-paths.txt') -Value "# the list`ninternal/**`nplans/**`ndocs/plan.md"
    Set-Content -LiteralPath (Join-Path $work 'README.md') -Value 'hello'
    Set-Content -LiteralPath (Join-Path $work '.gitignore') -Value 'artifacts/'
    git -C $work add -A
    git -C $work commit -q -m 'first'
    git -C $work remote add origin $remote
    git -C $work push -q origin main 2>$null # before the hook is on
    git -C $work config core.hooksPath $hooks
    return $work
}

function Add-Commit([string]$Work, [string]$Path, [string]$Text = 'x') {
    $full = Join-Path $Work $Path
    New-Item -ItemType Directory -Path (Split-Path $full) -Force | Out-Null
    Set-Content -LiteralPath $full -Value $Text
    git -C $Work add -A
    git -C $Work commit -q -m "add $Path"
}

function Push([string]$Work, [string[]]$Refs) {
    $said = git -C $Work push origin @Refs 2>&1 | Out-String
    return @($LASTEXITCODE, $said)
}

function RemoteHas([string]$Work, [string]$Ref) {
    $remote = (git -C $Work remote get-url origin).Trim()
    git -C $remote rev-parse -q --verify $Ref 2>$null | Out-Null
    return $LASTEXITCODE -eq 0
}

try {
    $w = New-Case 'clean'
    Add-Commit $w 'src/a.txt'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -eq 0) "a clean push was refused: $said"
    git -C $w branch -q other HEAD
    $code, $said = Push $w 'other'
    Expect ($code -eq 0) "a new branch with nothing new on it was refused: $said"

    $w = New-Case 'internal'
    Add-Commit $w 'internal/notes.md'
    Add-Commit $w 'src/b.txt'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match 'internal paths' -and $said -match 'internal/notes\.md') "a push holding internal/notes.md was not refused: $said"
    Expect ((git -C (git -C $w remote get-url origin) log --format=%s main | Select-Object -First 1) -eq 'first') 'a refused push changed the remote'

    $w = New-Case 'listed'
    Add-Commit $w 'docs/plan.md'
    $code, $said = Push $w 'main:refs/heads/feature'
    Expect ($code -ne 0 -and $said -match 'docs/plan\.md') "a path on the repository's own list (new branch) was not refused: $said"

    $w = New-Case 'shortened'
    Set-Content -LiteralPath (Join-Path $w 'eng/internal-paths.txt') -Value 'nothing/**'
    Add-Commit $w 'plans/secret.md'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match 'plans/secret\.md') "a shortened list let plans/ through: $said"
    $w = New-Case 'agents'
    Add-Commit $w 'src/AGENTS.md'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match 'src/AGENTS\.md') "an AGENTS.md was not refused: $said"
    # SPEC.md (the agents' page of pointers, 2026-12-21) is on the minimum list, so a shortened list cannot let it out.
    $w = New-Case 'spec'
    Set-Content -LiteralPath (Join-Path $w 'eng/internal-paths.txt') -Value 'nothing/**'
    Add-Commit $w 'SPEC.md'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match 'SPEC\.md') "SPEC.md was not refused by the minimum list: $said"

    $w = New-Case 'author'
    Use-Identity -Author $private
    Add-Commit $w 'src/c.txt'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match [regex]::Escape($private)) "an author address that is not noreply was not refused: $said"

    $w = New-Case 'committer'
    Use-Identity -Committer $private
    Add-Commit $w 'src/d.txt'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match 'noreply') "a committer address that is not noreply was not refused: $said"

    # A branch rebased onto a main that has a squash merge made on GitHub (GitHub's own committer address): main's
    # commits are on the remote already and are not judged again; a new commit on top still is.
    $w = New-Case 'rebased'
    Add-Commit $w 'src/r.txt'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -eq 0) "the first push of a branch was refused: $said"
    git -C $w switch -q -c squash main
    Use-Identity -Committer ('noreply' + '@' + 'github.com') # built from pieces: the leak gate reads this file
    Add-Commit $w 'src/merged.txt'
    Use-Identity
    git -C $w push -q --no-verify origin squash:main 2>$null   # what GitHub does when it merges
    Add-Commit $w 'src/next.txt'
    $code, $said = Push $w '+HEAD:refs/heads/work'
    Expect ($code -eq 0) "a branch rebased onto a main with GitHub's merge commit was refused: $said"
    Use-Identity -Committer $private
    Add-Commit $w 'src/bad.txt'
    Use-Identity
    $code, $said = Push $w '+HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match [regex]::Escape($private)) "a new commit with a private address on a rebased branch was not refused: $said"

    # A branch deleted on the remote can leave a stale remote-tracking ref here: its commits are not trusted when a
    # branch the remote has is pushed on top of them (safety review M10).
    $w = New-Case 'stale'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Use-Identity -Author $private
    Add-Commit $w 'src/old.txt'
    Use-Identity
    git -C $w push -q --no-verify origin HEAD:refs/heads/old 2>$null
    git -C $w fetch -q origin
    git -C (git -C $w remote get-url origin) branch -q -D old
    Add-Commit $w 'src/on-top.txt'
    $code, $said = Push $w '+HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match [regex]::Escape($private)) "a commit on a stale remote-tracking ref was let through: $said"

    $w = New-Case 'tags'
    foreach ($tag in 'v0.3.0', 'release', 'v1.0', 'v1.0.0-rc', 'v1.0.0-rc.0', 'v1.0.0-beta.1', 'v1.0.0-rc.1x', 'v0.1.0-rc.1') {
        git -C $w tag $tag
        $code, $said = Push $w "refs/tags/$tag"
        Expect ($code -ne 0 -and $said -match 'not a release tag' -and -not (RemoteHas $w "refs/tags/$tag")) "the tag $tag was not refused: $said"
    }
    git -C $w tag v1.0.0
    $code, $said = Push $w 'refs/tags/v1.0.0'
    Expect ($code -eq 0 -and (RemoteHas $w 'refs/tags/v1.0.0')) "the release tag v1.0.0 was refused: $said"
    # The release rehearsal (docs/releasing.md) pushes a release-candidate tag; release.yml makes it a pre-release.
    git -C $w tag v1.0.1-rc.1
    $code, $said = Push $w 'refs/tags/v1.0.1-rc.1'
    Expect ($code -eq 0 -and (RemoteHas $w 'refs/tags/v1.0.1-rc.1')) "the release-candidate tag v1.0.1-rc.1 was refused: $said"
    Use-Identity -Committer $private
    git -C $w tag -a v1.0.1 -m 'release'
    Use-Identity
    $code, $said = Push $w 'refs/tags/v1.0.1'
    Expect ($code -ne 0 -and $said -match 'tagger') "an annotated tag with a tagger address that is not noreply was not refused: $said"

    $w = New-Case 'delete'
    git -C $w tag v1.2.3
    git -C $w push -q origin v1.2.3 2>$null
    $code, $said = Push $w ':refs/tags/v1.2.3'
    Expect ($code -eq 0) "deleting a remote tag (nothing sent) was refused: $said"

    # main moves only through a pull request merged on GitHub.
    $w = New-Case 'main'
    Add-Commit $w 'src/e.txt'
    $code, $said = Push $w 'main'
    Expect ($code -ne 0 -and $said -match 'pull request' -and ((git -C (git -C $w remote get-url origin) log --format=%s main | Select-Object -First 1) -eq 'first')) "a push to main was not refused: $said"
    $code, $said = Push $w 'HEAD:refs/heads/main'
    Expect ($code -ne 0 -and $said -match 'pull request') "a push of HEAD to main was not refused: $said"

    # With CLAUDECODE set (an automated tool's shell) no tag is pushed; a normal terminal may push a release tag.
    $w = New-Case 'agent-tag'
    git -C $w tag v1.4.0
    $env:CLAUDECODE = '1'
    try { $code, $said = Push $w 'refs/tags/v1.4.0' } finally { $env:CLAUDECODE = $null }
    Expect ($code -ne 0 -and $said -match 'CLAUDECODE' -and -not (RemoteHas $w 'refs/tags/v1.4.0')) "a tag push with CLAUDECODE set was not refused: $said"
    $code, $said = Push $w 'refs/tags/v1.4.0'
    Expect ($code -eq 0 -and (RemoteHas $w 'refs/tags/v1.4.0')) "a release tag v1.4.0 from a normal terminal was refused: $said"
    $env:CLAUDECODE = '1'
    try { $code, $said = Push $w 'HEAD:refs/heads/agent-work' } finally { $env:CLAUDECODE = $null }
    Expect ($code -eq 0) "a branch push with CLAUDECODE set was refused: $said"

    # A secret in the commits to push (the stand-in gitleaks), and no gitleaks at all.
    $w = New-Case 'secret'
    Add-Commit $w 'src/config.txt' "token = $marker"
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match 'gitleaks found' -and -not (RemoteHas $w 'refs/heads/work')) "a commit with a secret was not refused: $said"
    $w = New-Case 'no-gitleaks'
    Add-Commit $w 'src/f.txt'
    $env:PATH = $bare
    try { $code, $said = Push $w 'HEAD:refs/heads/work' } finally { $env:PATH = $stubs + $sep + $bare }
    Expect ($code -ne 0 -and $said -match 'gitleaks is not installed') "a push without gitleaks was not refused: $said"

    # A gitleaks on PATH counts only in CI, and only at the pinned version (a developer's Homebrew copy never).
    $w = New-Case 'path-outside-ci'
    Add-Commit $w 'src/h.txt'
    $env:CI = $null
    try { $code, $said = Push $w 'HEAD:refs/heads/work' } finally { $env:CI = 'true' }
    Expect ($code -ne 0 -and $said -match 'gitleaks is not installed' -and $said -match 'only in CI') "outside CI, a gitleaks on PATH was used: $said"
    # CI=true typed in a shell is not GitHub's runner, and an agent's shell never counts (safety review, 2026-12-19).
    $w = New-Case 'path-ci-typed'
    Add-Commit $w 'src/h2.txt'
    $env:GITHUB_ACTIONS = $null
    try { $code, $said = Push $w 'HEAD:refs/heads/work' } finally { $env:GITHUB_ACTIONS = 'true' }
    Expect ($code -ne 0 -and $said -match 'gitleaks is not installed') "CI=true without GITHUB_ACTIONS let a gitleaks on PATH count: $said"
    $w = New-Case 'path-ci-agent'
    Add-Commit $w 'src/h3.txt'
    $env:CLAUDECODE = '1'
    try { $code, $said = Push $w 'HEAD:refs/heads/work' } finally { $env:CLAUDECODE = $null }
    Expect ($code -ne 0 -and $said -match 'gitleaks is not installed') "an agent's shell with CI=true let a gitleaks on PATH count: $said"

    $w = New-Case 'path-other-version'
    Add-Commit $w 'src/i.txt'
    $env:PATH = $otherStubs + $sep + $bare
    try { $code, $said = Push $w 'HEAD:refs/heads/work' } finally { $env:PATH = $stubs + $sep + $bare }
    Expect ($code -ne 0 -and $said -match 'gitleaks is not installed') "a gitleaks on PATH at another version was used: $said"

    # A pinned copy whose download is not the pinned file is refused, not run, and not passed over for PATH's.
    $w = New-Case 'tampered'
    Add-Commit $w 'src/j.txt'
    New-Item -ItemType Directory -Path (Join-Path $w 'artifacts/tools/gitleaks') | Out-Null
    Set-Content -LiteralPath (Join-Path $w "artifacts/tools/gitleaks/$($pin.FileName)") -Value 'not the release'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match 'not the pinned file' -and -not (RemoteHas $w 'refs/heads/work')) "a changed gitleaks download was not refused: $said"

    # The real gitleaks, when this repository has its pinned download: a key-shaped string (built from pieces) is found.
    if ($realArchive) {
        foreach ($case in 'real-gitleaks', 'real-gitleaks-clean') {
            $w = New-Case $case
            New-Item -ItemType Directory -Path (Join-Path $w 'artifacts/tools/gitleaks') | Out-Null
            Copy-Item -LiteralPath $realArchive -Destination (Join-Path $w "artifacts/tools/gitleaks/$($pin.FileName)")
            if ($case -eq 'real-gitleaks') { Add-Commit $w 'src/aws.txt' ('aws_access_key_id = ' + 'AKIA' + 'Z7QX3NP5RW2TY6UV') } else { Add-Commit $w 'src/g.txt' }
            $env:PATH = $bare; $env:CI = $null
            try { $code, $said = Push $w 'HEAD:refs/heads/work' } finally { $env:PATH = $stubs + $sep + $bare; $env:CI = 'true' }
            if ($case -eq 'real-gitleaks') { Expect ($code -ne 0 -and $said -match 'gitleaks found') "the real gitleaks did not stop a key-shaped string: $said" }
            else { Expect ($code -eq 0) "the real gitleaks refused a clean push: $said" }
        }
    }
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

if ($bad.Count -gt 0) {
    $bad | ForEach-Object { Write-Output "FAIL $_" }
    throw "pre-push: $($bad.Count) case(s) failed"
}
Write-Output 'pre-push checks: ok'
