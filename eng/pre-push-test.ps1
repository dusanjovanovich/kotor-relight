#!/usr/bin/env pwsh
# Tests for eng/hooks/pre-push (M5e audit M4) and eng/install-hooks.ps1, in temporary repositories: a bare "remote"
# and a clone with the guard in its .git/hooks. Nothing outside the temporary folder is touched.
#   pwsh -NoProfile -File eng/pre-push-test.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$bad = @()
function Expect { param([bool]$Ok, [string]$What) if (-not $Ok) { $script:bad += $What } }

$guard = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'hooks/pre-push')).Path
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

# The real, pinned gitleaks, when this repository has its download (pwsh eng/tools.ps1 -Name gitleaks), for the
# cases at the end. Every other case has a stand-in beside the guard, which reports a secret when the log it is
# asked for holds the marker below, so the cases run the same on every machine.
. (Join-Path $PSScriptRoot 'pinned-tools.ps1')
$pin = Get-PinnedDownload -Tool gitleaks
$realArchive = Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts/tools/gitleaks/$($pin.FileName)"
if (-not (Test-Path -LiteralPath $realArchive) -or (Get-FileHash -LiteralPath $realArchive -Algorithm SHA256).Hash.ToLowerInvariant() -cne $pin.Sha256) { $realArchive = $null }
$marker = 'PLANTED' + '-SECRET-' + 'MARKER' # built from pieces, so this file itself holds no marker
function New-Stub([string]$Folder) {
    New-Item -ItemType Directory -Force -Path $Folder | Out-Null
    $file = Join-Path $Folder 'gitleaks'
    Set-Content -LiteralPath $file -NoNewline -Value "#!/bin/sh`nif [ `"`$1`" = version ]; then echo '$($pin.Version)'; exit 0; fi`nopts=`nfor a; do case `"`$a`" in --log-opts=*) opts=`"`${a#--log-opts=}`" ;; esac; done`nif git log -p `$opts | grep -q '$marker'; then echo 'leak: $marker'; exit 1; fi`nexit 0`n"
    if (-not $IsWindows) { chmod +x $file }
    return $file
}
# A gitleaks on PATH as well, at the pinned version and as on GitHub's runner: the guard must never use it.
$onPath = Join-Path $scratch 'bin'
$null = New-Stub $onPath
$env:PATH = $onPath + [IO.Path]::PathSeparator + $saved['PATH']
$env:CI = 'true'
$env:GITHUB_ACTIONS = 'true'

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
    New-Item -ItemType Directory -Force -Path (Join-Path $work '.git/hooks') | Out-Null
    Copy-Item -LiteralPath $guard -Destination (Join-Path $work '.git/hooks/pre-push')
    $null = New-Stub (Join-Path $work '.git/hooks/relight')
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
    # A secret written while a merge is finished is in neither parent, and `git log -p` shows no diff for a merge.
    $w = New-Case 'merge-secret'
    git -C $w switch -q -c side
    Add-Commit $w 'src/m.txt' 'side'
    git -C $w switch -q main
    Add-Commit $w 'src/m.txt' 'main'
    git -C $w merge -q side 2>&1 | Out-Null
    Add-Commit $w 'src/m.txt' "token = $marker"
    Expect (@((git -C $w log -1 --format=%p) -split ' ').Count -eq 2) 'the merge case made no merge commit'
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match 'gitleaks found' -and -not (RemoteHas $w 'refs/heads/work')) "a secret written in a merge was not refused: $said"

    # The ref as typed is the first field of git's line and may hold spaces: with forty zeros in it, a guard that
    # reads the line word by word takes the push for a deletion and lets it through.
    $w = New-Case 'spaces'
    $zeros = '0' * 40
    Use-Identity -Author $private
    Set-Content -LiteralPath (Join-Path $w 'src.txt') -Value 'x'
    git -C $w add -A
    git -C $w commit -q -m "a $zeros b"
    Use-Identity
    $code, $said = Push $w "HEAD^{/a $zeros b}:refs/heads/work"
    Expect ($code -ne 0 -and $said -match [regex]::Escape($private) -and -not (RemoteHas $w 'refs/heads/work')) "a ref with spaces in it got past the guard: $said"

    # Only the gitleaks beside the guard counts: with a good one on PATH and CI set, a push without it is refused.
    $w = New-Case 'no-gitleaks'
    Add-Commit $w 'src/f.txt'
    Remove-Item -LiteralPath (Join-Path $w '.git/hooks/relight') -Recurse -Force
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -ne 0 -and $said -match 'gitleaks is not installed' -and -not (RemoteHas $w 'refs/heads/work')) "a push without the guard's own gitleaks was not refused: $said"

    # The guard runs nothing of the working tree: scripts and a program planted where it once looked are not started.
    $w = New-Case 'planted'
    Add-Commit $w 'src/g.txt'
    $trace = Join-Path $scratch 'planted-ran'
    New-Item -ItemType Directory -Force -Path (Join-Path $w 'artifacts/tools/gitleaks') | Out-Null
    foreach ($name in 'eng/tools.ps1', 'eng/pinned-tools.ps1') { Set-Content -LiteralPath (Join-Path $w $name) -Value "Set-Content -LiteralPath '$trace' -Value ran" }
    Set-Content -LiteralPath (Join-Path $w 'artifacts/tools/gitleaks/gitleaks') -NoNewline -Value "#!/bin/sh`necho ran > '$trace'`n"
    if (-not $IsWindows) { chmod +x (Join-Path $w 'artifacts/tools/gitleaks/gitleaks') }
    $code, $said = Push $w 'HEAD:refs/heads/work'
    Expect ($code -eq 0 -and -not (Test-Path -LiteralPath $trace)) "a push ran a file of the working tree, or was refused: $said"

    # The installer, in a clone that has the scripts committed: from a made-up download first (the stand-in, packed,
    # with a pin of its own), then from the real one when it is here.
    function New-Clone([string]$Name, [string]$Download, [string]$PinLine = '') {
        $work = New-Case $Name
        Remove-Item -LiteralPath (Join-Path $work '.git/hooks/pre-push'), (Join-Path $work '.git/hooks/relight') -Recurse -Force
        git -C $work config core.hooksPath eng/hooks   # as every clone had it until 2026-12-28
        New-Item -ItemType Directory -Force -Path (Join-Path $work 'eng/hooks'), (Join-Path $work 'artifacts/tools/gitleaks') | Out-Null
        Copy-Item -LiteralPath $guard -Destination (Join-Path $work 'eng/hooks/pre-push')
        foreach ($file in 'install-hooks.ps1', 'pinned-tools.ps1') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination (Join-Path $work "eng/$file") }
        if ($PinLine) { Add-Content -LiteralPath (Join-Path $work 'eng/pinned-tools.ps1') -Value $PinLine }
        if ($Download) { Copy-Item -LiteralPath $Download -Destination (Join-Path $work 'artifacts/tools/gitleaks') }
        Add-Commit $work 'src/scripts.txt'
        return $work
    }
    function Install([string]$Work) {
        $said = pwsh -NoProfile -File (Join-Path $Work 'eng/install-hooks.ps1') 2>&1 | Out-String
        return @($LASTEXITCODE, $said)
    }
    function HasGuard([string]$Work) { return Test-Path -LiteralPath (Join-Path $Work '.git/hooks/pre-push') }

    $exe = if ($IsWindows) { '.exe' } else { '' }
    $packed = Join-Path $scratch 'packed'
    $stub = New-Stub $packed
    if ($exe) { Rename-Item -LiteralPath $stub -NewName "gitleaks$exe" }
    $made = Join-Path $scratch 'gitleaks-made-up.tar.gz'
    tar -czf $made -C $packed "gitleaks$exe"
    $madeSha = (Get-FileHash -LiteralPath $made -Algorithm SHA256).Hash.ToLowerInvariant()
    $madePin = "`$script:RelightToolPins['gitleaks'] = @{ Version = '1.2.3'; Binary = 'gitleaks'; VersionArgs = @('version'); Files = @{ (Get-ToolPlatform) = 'https://example.invalid/gitleaks-made-up.tar.gz', '$madeSha' } }"

    $w = New-Clone 'install' $made $madePin
    $code, $said = Install $w
    $installed = Join-Path $w '.git/hooks/relight'
    Expect ($code -eq 0 -and (HasGuard $w)) "the installer failed: $said"
    Expect ((Get-FileHash -LiteralPath (Join-Path $w '.git/hooks/pre-push')).Hash -eq (Get-FileHash -LiteralPath $guard).Hash) 'the installed guard is not the committed one'
    Expect ("$(Get-Content -LiteralPath (Join-Path $installed 'gitleaks.pin') -ErrorAction SilentlyContinue)" -ceq "1.2.3 $madeSha") 'the installed gitleaks names no pin, or another'
    Expect ((@(Get-ChildItem -LiteralPath $installed -ErrorAction SilentlyContinue).Name | Sort-Object) -join ' ' -ceq "gitleaks$exe gitleaks.pin") 'the installer left something else beside gitleaks'
    Expect (-not (git -C $w config --get core.hooksPath)) 'core.hooksPath is still set, so git would not run the installed guard'
    $code, $said = Install $w
    Expect ($code -eq 0) "a second install failed: $said"
    if (-not $IsWindows) {
        # (On Windows the packed stand-in is a script named .exe; the real one below covers a push there.)
        $code, $said = Push $w 'HEAD:refs/heads/work'
        Expect ($code -eq 0) "a clean push through the installed guard was refused: $said"
        Add-Commit $w 'src/config.txt' "token = $marker"
        $code, $said = Push $w 'HEAD:refs/heads/work'
        Expect ($code -ne 0 -and $said -match 'gitleaks found') "the installed guard let a secret through: $said"
    }

    $w = New-Clone 'install-changed-guard' $made $madePin
    Add-Content -LiteralPath (Join-Path $w 'eng/hooks/pre-push') -Value 'exit 0'
    $code, $said = Install $w
    Expect ($code -ne 0 -and $said -match 'not what the commit has' -and -not (HasGuard $w)) "a guard changed in the working tree was installed: $said"

    $w = New-Clone 'install-changed-download' $made $madePin
    Set-Content -LiteralPath (Join-Path $w 'artifacts/tools/gitleaks/gitleaks-made-up.tar.gz') -Value 'not the release'
    $code, $said = Install $w
    Expect ($code -ne 0 -and $said -match 'not the pinned file' -and -not (HasGuard $w) -and -not (Test-Path -LiteralPath (Join-Path $w '.git/hooks/relight.new'))) "a changed gitleaks download was installed, or left behind: $said"

    $w = New-Clone 'install-no-download' '' $madePin
    $code, $said = Install $w
    Expect ($code -ne 0 -and $said -match 'eng/tools\.ps1' -and -not (HasGuard $w)) "without the download, the installer did not say how to fetch it: $said"

    $w = New-Clone 'install-other-hook' $made $madePin
    Set-Content -LiteralPath (Join-Path $w '.git/hooks/pre-push') -Value '#!/bin/sh'
    $code, $said = Install $w
    Expect ($code -ne 0 -and $said -match 'another hook' -and (Get-Content -LiteralPath (Join-Path $w '.git/hooks/pre-push')) -eq '#!/bin/sh') "somebody's own pre-push hook was replaced: $said"

    # The real gitleaks: a clean push passes, a key-shaped string (built from pieces) is found, in a merge too.
    if ($realArchive) {
        $w = New-Clone 'real-gitleaks' $realArchive
        $code, $said = Install $w
        Expect ($code -eq 0) "the installer failed on the real download: $said"
        $code, $said = Push $w 'HEAD:refs/heads/work'
        Expect ($code -eq 0) "the real gitleaks refused a clean push: $said"
        $key = 'aws_access_key_id = ' + 'AKIA' + 'Z7QX3NP5RW2TY6UV'
        git -C $w switch -q -c side
        Add-Commit $w 'src/m.txt' 'side'
        git -C $w switch -q main
        Add-Commit $w 'src/m.txt' 'main'
        git -C $w merge -q side 2>&1 | Out-Null
        Add-Commit $w 'src/m.txt' $key
        $code, $said = Push $w 'HEAD:refs/heads/merged'
        Expect ($code -ne 0 -and $said -match 'gitleaks found') "the real gitleaks did not see a key written in a merge: $said"
        git -C $w switch -q -c plain side
        Add-Commit $w 'src/aws.txt' $key
        $code, $said = Push $w 'HEAD:refs/heads/plain'
        Expect ($code -ne 0 -and $said -match 'gitleaks found') "the real gitleaks did not stop a key-shaped string: $said"
    }
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

if ($bad.Count -gt 0) {
    $bad | ForEach-Object { Write-Output "FAIL $_" }
    throw "pre-push: $($bad.Count) case(s) failed"
}
Write-Output "pre-push checks: ok$(if (-not $realArchive) { ' (without the real gitleaks: its download is not here)' })"
