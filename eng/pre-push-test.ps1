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
foreach ($name in 'GIT_CONFIG_GLOBAL', 'GIT_CONFIG_NOSYSTEM', 'GIT_AUTHOR_NAME', 'GIT_AUTHOR_EMAIL', 'GIT_COMMITTER_NAME', 'GIT_COMMITTER_EMAIL') { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }
New-Item -ItemType Directory -Path $scratch | Out-Null
$env:GIT_CONFIG_GLOBAL = Join-Path $scratch 'empty.gitconfig'
Set-Content -LiteralPath $env:GIT_CONFIG_GLOBAL -Value ''
$env:GIT_CONFIG_NOSYSTEM = '1'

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
    $code, $said = Push $w 'main'
    Expect ($code -eq 0) "a clean push was refused: $said"
    git -C $w branch -q other HEAD
    $code, $said = Push $w 'other'
    Expect ($code -eq 0) "a new branch with nothing new on it was refused: $said"

    $w = New-Case 'internal'
    Add-Commit $w 'internal/notes.md'
    Add-Commit $w 'src/b.txt'
    $code, $said = Push $w 'main'
    Expect ($code -ne 0 -and $said -match 'internal paths' -and $said -match 'internal/notes\.md') "a push holding internal/notes.md was not refused: $said"
    Expect ((git -C (git -C $w remote get-url origin) log --format=%s main | Select-Object -First 1) -eq 'first') 'a refused push changed the remote'

    $w = New-Case 'listed'
    Add-Commit $w 'docs/plan.md'
    $code, $said = Push $w 'main:refs/heads/feature'
    Expect ($code -ne 0 -and $said -match 'docs/plan\.md') "a path on the repository's own list (new branch) was not refused: $said"

    $w = New-Case 'shortened'
    Set-Content -LiteralPath (Join-Path $w 'eng/internal-paths.txt') -Value 'nothing/**'
    Add-Commit $w 'plans/secret.md'
    $code, $said = Push $w 'main'
    Expect ($code -ne 0 -and $said -match 'plans/secret\.md') "a shortened list let plans/ through: $said"
    $w = New-Case 'agents'
    Add-Commit $w 'src/AGENTS.md'
    $code, $said = Push $w 'main'
    Expect ($code -ne 0 -and $said -match 'src/AGENTS\.md') "an AGENTS.md was not refused: $said"

    $w = New-Case 'author'
    Use-Identity -Author $private
    Add-Commit $w 'src/c.txt'
    $code, $said = Push $w 'main'
    Expect ($code -ne 0 -and $said -match [regex]::Escape($private)) "an author address that is not noreply was not refused: $said"

    $w = New-Case 'committer'
    Use-Identity -Committer $private
    Add-Commit $w 'src/d.txt'
    $code, $said = Push $w 'main'
    Expect ($code -ne 0 -and $said -match 'noreply') "a committer address that is not noreply was not refused: $said"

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
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

if ($bad.Count -gt 0) {
    $bad | ForEach-Object { Write-Output "FAIL $_" }
    throw "pre-push: $($bad.Count) case(s) failed"
}
Write-Output 'pre-push checks: ok'
