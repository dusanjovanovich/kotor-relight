#!/usr/bin/env pwsh
# Used once, on 2026-12-17, to make the history published when the repository went public
# (docs/releasing.md); kept as the record of how that history was made, and for a check of a copy if it is
# ever needed again. It is not part of any gate.
#
# Makes a copy of this repository whose history can be published: every internal path (the list in
# eng/internal-paths.txt) removed from every commit and tag, and every author, committer and tagger
# address set to one GitHub noreply address. Then it checks the copy and says whether it is clean.
#
# It never changes the source repository: it clones it (git clone --no-local, every branch and tag)
# into a new folder and rewrites only the clone, with git filter-branch (no extra tool needed).
#
#   pwsh eng/clean-history.ps1 -Email <id>+<login>@users.noreply.github.com
#        A dry run (the default): the clean clone is made in a temporary folder, checked, summarised
#        and deleted. Add -Keep to keep it and look around.
#   pwsh eng/clean-history.ps1 -Email <id>+<login>@users.noreply.github.com -DryRun:$false -Target <new folder>
#        The real thing: the clean clone is left in -Target (which must not exist yet).
#
#   -Source  the repository to read (default: the one this script is in)
#   -Name    also set every author, committer and tagger name (default: names are kept)
#   -Ref     the branch checked out in the clean clone and built by eng/check.ps1 (default: main)
#   -SkipCheck  leave out eng/check.ps1, for a quick look; such a run never counts as a pass
#
# What the checks of the clean clone are (each failure is a FAIL line; any FAIL means exit code 1):
#   - no commit of any branch or tag holds a path of the list (this script's list and, if it has one,
#     the list at -Ref of the clean clone, which is what the publishing step reads), matched by git
#     itself as ":(glob)<line>" pathspecs, both in every commit's tree and in `git log --all`
#   - every author and committer address, and every annotated tag's tagger address, is -Email
#     (and every name is -Name, when given). Trailers such as "Co-Authored-By: ... <noreply@anthropic.com>"
#     are part of the commit message, not an identity: they are kept as they are. Any other address in
#     a commit or tag message that is not -Email, another noreply address or that trailer address fails
#   - no file of any commit, no commit or tag message and no name contains this machine's user name,
#     home folder or host name (read at run time, never written down) or a key-like string
#   - gitleaks finds nothing in the history (the pinned copy from `pwsh eng/tools.ps1 -Name gitleaks`
#     in artifacts/tools, checked against its pin at use; a gitleaks on PATH only in CI; when there is
#     none the run says SKIPPED and is not a pass, since the publishing step requires it)
#   - every tag survived the rewrite and points at a commit; release tags vX.Y.Z are on main
#   - the files at -Ref are byte for byte what they were before the rewrite (the same git tree), unless
#     -Ref itself still tracked an internal path: the rewrite changes history, never today's code
#   - `pwsh eng/check.ps1` passes in the clean clone's working tree at -Ref
[CmdletBinding()]
param(
    [string]$Source,
    [string]$Target,
    [Parameter(Mandatory)][string]$Email,
    [string]$Name,
    [switch]$DryRun = $true,
    [switch]$Keep,
    [string]$Ref = 'main',
    [switch]$SkipCheck
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$utf8 = [Text.UTF8Encoding]::new($false)
[Console]::OutputEncoding = $utf8
$OutputEncoding = $utf8

$listName = 'eng/internal-paths.txt'
$claudeTrailerAddress = 'noreply@anthropic.com'

# --- arguments -------------------------------------------------------------------------------------

# The form with the account's number: GitHub links that one to the account for certain (the older form without a
# number depends on the login, which can change).
if ($Email -cnotmatch '^\d+\+[A-Za-z0-9-]+@users\.noreply\.github\.com$') {
    throw "-Email must be a GitHub noreply address with the account's number (<id>+<login>@users.noreply.github.com; GitHub: Settings > Emails, or 'gh api user --jq .id'), not '$Email'."
}
if ($PSBoundParameters.ContainsKey('Name') -and ($Name -notmatch '\S' -or $Name -match "[<>'`r`n]")) {
    throw "-Name must be a plain name, without <, >, ' or line breaks."
}
if (-not $Source) { $Source = git -C $PSScriptRoot rev-parse --show-toplevel }
if (-not $Source -or -not (Test-Path -LiteralPath $Source -PathType Container)) { throw "-Source '$Source' is not a folder." }
$Source = (Resolve-Path -LiteralPath $Source).Path
$sourceTop = git -C $Source rev-parse --show-toplevel 2>$null
if ($LASTEXITCODE -ne 0 -or -not $sourceTop) { throw "-Source '$Source' is not a git repository." }
if ($Ref -notmatch '^[A-Za-z0-9._/-]+$') { throw "-Ref '$Ref' is not a plain branch name." }

if ($DryRun) {
    $work = Join-Path ([IO.Path]::GetTempPath()) ('relight-clean-' + [Guid]::NewGuid().ToString('N').Substring(0, 12))
} else {
    if (-not $Target) { throw '-DryRun:$false needs -Target, a new folder for the clean clone.' }
    $work = [IO.Path]::GetFullPath($Target)
    if (Test-Path -LiteralPath $work) { throw "-Target '$work' already exists: give a new folder." }
    $sourceFull = [IO.Path]::GetFullPath($sourceTop).TrimEnd('/', '\')
    if ($work.StartsWith($sourceFull + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or $work -eq $sourceFull) {
        throw "-Target '$work' is inside -Source: give a folder outside the repository."
    }
}

# The path list: one git glob pathspec per line, "#" starts a comment. Only characters that are safe
# inside the single-quoted shell words of the index filter are accepted.
function Read-PathList([string[]]$Lines, [string]$Where) {
    $entries = @(foreach ($line in $Lines) {
            $entry = ($line -replace '#.*$', '').Trim()
            if (-not $entry) { continue }
            if ($entry -notmatch '^[A-Za-z0-9._/*?-]+$') { throw "$Where has an entry this script cannot use safely: '$entry'." }
            $entry
        })
    return , $entries
}
$listFile = Join-Path $PSScriptRoot 'internal-paths.txt'
if (-not (Test-Path -LiteralPath $listFile)) { throw "No path list next to this script ($listFile)." }
$paths = Read-PathList (Get-Content -LiteralPath $listFile) $listFile
if ($paths.Count -eq 0) { throw "$listFile lists no paths: refusing to call anything clean." }
$specs = @($paths | ForEach-Object { ":(glob)$_" })

# --- helpers ---------------------------------------------------------------------------------------

function WorkGit {
    $out = & git -C $work @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed (exit code $LASTEXITCODE)." }
    $out
}
$failures = [Collections.Generic.List[string]]::new()
$skipped = [Collections.Generic.List[string]]::new()
function Pass([string]$What) { Write-Host "  ok    $What" }
function Fail([string]$What, [string[]]$Detail = @()) {
    Write-Host "  FAIL  $What"
    $Detail | Select-Object -First 20 | ForEach-Object { Write-Host "          $_" }
    if ($Detail.Count -gt 20) { Write-Host "          ... and $($Detail.Count - 20) more" }
    $failures.Add($What)
}
function Skip([string]$What) { Write-Host "  SKIP  $What"; $skipped.Add($What) }
function Get-PackKiB { $line = WorkGit count-objects -v | Where-Object { $_ -like 'size-pack:*' }; [int]($line -replace '\D', '') }
function Get-Commits { @(WorkGit rev-list --all) }

$passed = $false
try {
    # --- clone -------------------------------------------------------------------------------------
    Write-Host "clean-history: $Source -> $work$(if ($DryRun) { ' (dry run)' })"
    & git clone --quiet --no-local $Source $work
    if ($LASTEXITCODE -ne 0) { throw 'git clone failed.' }
    $current = WorkGit branch --show-current
    foreach ($branch in @(WorkGit for-each-ref --format='%(refname:strip=3)' refs/remotes/origin/)) {
        if ($branch -eq 'HEAD' -or $branch -eq $current) { continue }
        WorkGit branch --quiet --no-track $branch "refs/remotes/origin/$branch"
    }
    WorkGit remote remove origin
    $tagsBefore = @(WorkGit tag --list)
    $branchesBefore = @(WorkGit for-each-ref --format='%(refname:strip=2)' refs/heads/)
    $commitsBefore = (Get-Commits).Count
    WorkGit gc --quiet
    $kibBefore = Get-PackKiB
    $tagCommitBefore = @{}
    foreach ($tag in $tagsBefore) { $tagCommitBefore[$tag] = WorkGit log -1 --format='%s' "refs/tags/$tag^{commit}" }

    # What -Ref holds today, to compare after the rewrite: a tree's name is a hash of every file in it.
    $treeBefore = WorkGit rev-parse --verify --quiet "refs/heads/$Ref^{tree}"
    $internalAtRef = @(WorkGit diff --name-only 4b825dc642cb6eb9a060e54bf8d69288fbee4904 "refs/heads/$Ref" '--' @specs)   # against the empty tree

    # --- rewrite -----------------------------------------------------------------------------------
    $quoted = ($specs | ForEach-Object { "'$_'" }) -join ' '
    $indexFilter = "git rm -r --cached --ignore-unmatch -q -- $quoted"
    $envFilter = "GIT_AUTHOR_EMAIL='$Email'; GIT_COMMITTER_EMAIL='$Email'; export GIT_AUTHOR_EMAIL GIT_COMMITTER_EMAIL"
    if ($PSBoundParameters.ContainsKey('Name')) {
        $envFilter += "; GIT_AUTHOR_NAME='$Name'; GIT_COMMITTER_NAME='$Name'; export GIT_AUTHOR_NAME GIT_COMMITTER_NAME"
    }
    Write-Host "rewriting $commitsBefore commit(s) on $($branchesBefore.Count) branch(es) and $($tagsBefore.Count) tag(s) ..."
    $env:FILTER_BRANCH_SQUELCH_WARNING = '1'
    $log = & git -C $work filter-branch --index-filter $indexFilter --env-filter $envFilter --tag-name-filter cat --prune-empty '--' --all 2>&1
    if ($LASTEXITCODE -ne 0) { $log | Select-Object -Last 20 | ForEach-Object { Write-Host "  $_" }; throw 'git filter-branch failed.' }

    # filter-branch keeps each annotated tag's tagger: rewrite the tag objects with the new identity
    # (a tag signature could no longer be valid, so it is dropped).
    foreach ($tag in $tagsBefore) {
        if ((WorkGit cat-file -t "refs/tags/$tag") -ne 'tag') { continue }
        $lines = @(WorkGit cat-file tag "refs/tags/$tag")
        $new = [Collections.Generic.List[string]]::new()
        $inHeader = $true
        foreach ($line in $lines) {
            if ($inHeader -and $line -eq '') { $inHeader = $false }
            if ($inHeader -and $line -match '^tagger (.*) <[^>]*> (\d+ [+-]\d{4})$') {
                $who = if ($PSBoundParameters.ContainsKey('Name')) { $Name } else { $Matches[1] }
                $line = "tagger $who <$Email> $($Matches[2])"
            }
            if (-not $inHeader -and $line -match '^-----BEGIN (PGP|SSH) SIGNATURE-----$') { break }
            $new.Add($line)
        }
        $file = Join-Path $work '.git/relight-tag.tmp'
        [IO.File]::WriteAllText($file, (($new -join "`n") + "`n"), $utf8)
        $id = WorkGit hash-object -t tag -w $file
        Remove-Item -LiteralPath $file
        WorkGit update-ref "refs/tags/$tag" $id
    }

    # forget the old history: the backup refs, the reflog, the unreachable objects
    foreach ($backup in @(WorkGit for-each-ref --format='%(refname)' refs/original/)) { WorkGit update-ref -d $backup }
    Remove-Item -LiteralPath (Join-Path $work '.git/refs/original') -Recurse -Force -ErrorAction SilentlyContinue
    WorkGit reflog expire --expire=now --all
    WorkGit gc --quiet --prune=now
    if (@(WorkGit branch --list $Ref).Count -eq 0) { throw "The clean clone has no branch '$Ref' (-Ref)." }
    WorkGit checkout --quiet $Ref
    WorkGit reset --quiet --hard

    # --- checks ------------------------------------------------------------------------------------
    Write-Host 'checks:'
    $commits = Get-Commits
    $tagsAfter = @(WorkGit tag --list)

    # the list at -Ref too: the publishing step reads that one, and a list shortened by mistake here is caught
    $refList = & git -C $work show "${Ref}:$listName" 2>$null
    if ($LASTEXITCODE -eq 0) {
        $refPaths = Read-PathList $refList "$listName at $Ref"
        $extra = @($refPaths | Where-Object { $_ -notin $paths })
        if ($extra.Count -gt 0) { Write-Host "  note  $listName at $Ref lists $($extra.Count) more: $($extra -join ', ')" }
        $checkSpecs = @(($paths + $extra) | ForEach-Object { ":(glob)$_" })
    } else {
        $checkSpecs = $specs
        Fail "no $listName at ${Ref}: the publishing step reads it there and refuses a history without it"
    }

    $hits = [Collections.Generic.List[string]]::new()
    $index = Join-Path $work '.git/relight-check.index'
    foreach ($commit in $commits) {
        $env:GIT_INDEX_FILE = $index
        try {
            WorkGit read-tree $commit
            foreach ($path in @(WorkGit ls-files '--' @checkSpecs)) { $hits.Add("$($commit.Substring(0, 12)) $path") }
        } finally { Remove-Item Env:GIT_INDEX_FILE; Remove-Item -LiteralPath $index -ErrorAction SilentlyContinue }
    }
    $logged = @(WorkGit log --all -m --name-only --format= '--' @checkSpecs | Where-Object { $_ } | Sort-Object -Unique)
    if ($hits.Count -gt 0 -or $logged.Count -gt 0) {
        Fail "internal paths are still in the history ($($hits.Count) in commit trees, $($logged.Count) in git log)" @(@($hits | Sort-Object { $_.Substring(13) } -Unique) + @($logged | ForEach-Object { "git log: $_" }))
    } else {
        Pass "none of the $($checkSpecs.Count) internal path patterns in any of the $($commits.Count) commits (trees and git log --all)"
    }

    $identities = @(WorkGit log --all --format='%ae%x09%ce%x09%an%x09%cn')
    $taggers = @(WorkGit for-each-ref --format='%(taggeremail)%09%(taggername)' refs/tags/ | Where-Object { $_ -match '\S' })
    $badAddresses = @(@($identities | ForEach-Object { ($_ -split "`t")[0, 1] }) + @($taggers | ForEach-Object { (($_ -split "`t")[0]).Trim('<', '>') }) |
        Where-Object { $_ -cne $Email } | Sort-Object -Unique)
    if ($badAddresses.Count -gt 0) { Fail 'addresses other than -Email' $badAddresses } else { Pass "every author, committer and tagger address is -Email ($($identities.Count) commits, $($taggers.Count) annotated tags)" }
    if ($PSBoundParameters.ContainsKey('Name')) {
        $badNames = @(@($identities | ForEach-Object { ($_ -split "`t")[2, 3] }) + @($taggers | ForEach-Object { ($_ -split "`t")[1] }) | Where-Object { $_ -cne $Name } | Sort-Object -Unique)
        if ($badNames.Count -gt 0) { Fail 'names other than -Name' $badNames } else { Pass 'every author, committer and tagger name is -Name' }
    }

    $messages = @(WorkGit log --all --format='%B') + @(WorkGit for-each-ref --format='%(contents)' refs/tags/)
    $addresses = @($messages | ForEach-Object { [regex]::Matches($_, '[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}') } | ForEach-Object { $_.Value } | Sort-Object -Unique)
    $otherAddresses = @($addresses | Where-Object { $_ -ne $Email -and $_ -ne $claudeTrailerAddress -and $_ -notmatch '@users\.noreply\.github\.com$' })
    $trailers = @($messages | ForEach-Object { $_ -split "`n" } | Where-Object { $_ -match '^Co-Authored-By:' }).Count
    if ($otherAddresses.Count -gt 0) { Fail 'other addresses in commit or tag messages' $otherAddresses }
    else { Pass "no private address in any message ($trailers Co-Authored-By trailer line(s) kept as message text)" }

    # this machine's names, read now and never written down; and the key-like strings the publishing step looks for
    $needles = [Collections.Generic.List[string]]::new()
    $hostNames = @([Environment]::MachineName, [Environment]::UserName, $env:USER, $env:USERNAME, $HOME, $env:USERPROFILE)
    if ($IsMacOS) { $hostNames += @(scutil --get ComputerName 2>$null) + @(scutil --get LocalHostName 2>$null) }
    foreach ($value in $hostNames) {
        foreach ($v in @("$value".Trim(), ("$value".Trim() -replace '\..*$', ''))) {
            if ($v.Length -ge 3 -and -not $needles.Contains($v)) { $needles.Add($v) }
        }
    }
    $keyLike = 'AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{35}|sk_(live|test)_[0-9A-Za-z]{10,}|SG\.[A-Za-z0-9_-]{16,}\.|ghp_[A-Za-z0-9]{30,}|-----BEGIN [A-Z ]*PRIVATE KEY'
    $grepNeedles = @($needles | ForEach-Object { '-e'; $_ })
    $found = [Collections.Generic.List[string]]::new()
    for ($i = 0; $i -lt $commits.Count; $i += 50) {
        $batch = $commits[$i..([Math]::Min($i + 49, $commits.Count - 1))]
        foreach ($out in @(& git -C $work grep -nIiF @grepNeedles @batch 2>$null) + @(& git -C $work grep -nIiE $keyLike @batch 2>$null)) {
            $found.Add(($out -replace '^([0-9a-f]{12})[0-9a-f]+:', '$1 '))
        }
    }
    $texts = @($messages) + @($identities) + @($taggers)
    foreach ($text in $texts) {
        foreach ($line in "$text" -split "`n") {
            if ($line -match $keyLike -or @($needles | Where-Object { $line.Contains($_, [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0) { $found.Add("message or name: $line") }
        }
    }
    $foundUnique = @($found | Sort-Object { $_ -replace '^[0-9a-f]{12} ', '' } -Unique)
    if ($foundUnique.Count -gt 0) { Fail "this machine's user name, home folder or host name, or a key-like string, in the history" $foundUnique }
    else { Pass "no user name, home folder, host name ($($needles.Count) value(s) read now) or key-like string in any commit's files, message or name" }

    # The pinned copy, its download checked against the pin now; a copy on PATH only in CI (eng/pinned-tools.ps1).
    . "$PSScriptRoot/pinned-tools.ps1"
    $gitleaks = Resolve-PinnedTool -Tool gitleaks -Root (Split-Path -Parent $PSScriptRoot)
    if (-not $gitleaks) {
        Skip 'gitleaks is not installed (pwsh eng/tools.ps1 -Name gitleaks); the publishing step requires it'
    } else {
        $report = & $gitleaks git $work --log-opts='--all' --redact --no-banner --exit-code 1 2>&1 | Out-String
        if ($LASTEXITCODE -ne 0) { Fail 'gitleaks found something (shown redacted)' @($report -split "`n" | Where-Object { $_ -match '\S' }) }
        else { Pass "gitleaks over the whole history ($(& $gitleaks version 2>&1))" }
    }

    $lostTags = @($tagsBefore | Where-Object { $_ -notin $tagsAfter })
    $badTags = @($tagsAfter | Where-Object { (& git -C $work rev-parse -q --verify "refs/tags/$_^{commit}" 2>$null) -eq $null })
    $offMain = @($tagsAfter | Where-Object { $_ -match '^v[1-9][0-9]*\.[0-9]+\.[0-9]+$' } | Where-Object {
            & git -C $work merge-base --is-ancestor "refs/tags/$_^{commit}" main 2>$null; $LASTEXITCODE -ne 0 })
    if ($lostTags.Count -gt 0) { Fail 'tags lost in the rewrite' $lostTags }
    if ($badTags.Count -gt 0) { Fail 'tags that do not point at a commit' $badTags }
    if ($offMain.Count -gt 0) { Fail 'release tags that are not on main (the publishing step refuses them)' $offMain }
    if ($lostTags.Count + $badTags.Count + $offMain.Count -eq 0) { Pass "all $($tagsAfter.Count) tags kept, each on a commit; release tags on main" }
    foreach ($tag in $tagsAfter) {
        $subject = WorkGit log -1 --format='%s' "refs/tags/$tag^{commit}"
        if ($tagCommitBefore.ContainsKey($tag) -and $subject -cne $tagCommitBefore[$tag]) {
            Write-Host "  note  $tag now on ""$subject"" (its own commit held only internal files)"
        }
    }
    if (@(WorkGit remote).Count -gt 0) { Fail 'the clean clone has a remote' } else { Pass 'no remote' }

    $treeAfter = WorkGit rev-parse --verify --quiet "refs/heads/$Ref^{tree}"
    if ($treeBefore -and $treeAfter -ceq $treeBefore) {
        Pass "the files at $Ref are byte for byte what they were (tree $($treeAfter.Substring(0, 12))): only the history changed"
    } elseif ($internalAtRef.Count -gt 0) {
        Write-Host "  note  the files at $Ref differ from before by the $($internalAtRef.Count) internal file(s) it still tracked"
    } else {
        Fail "the files at $Ref are not what they were before the rewrite (tree $treeBefore before, $treeAfter after)"
    }
    if (-not $DryRun) {
        # Commits made in the clean clone from now on carry the published address, not this machine's.
        WorkGit config user.email $Email
        if ($PSBoundParameters.ContainsKey('Name')) { WorkGit config user.name $Name }
    }

    if ($SkipCheck) {
        Skip 'eng/check.ps1 (-SkipCheck)'
    } elseif (-not (Test-Path -LiteralPath (Join-Path $work 'eng/check.ps1'))) {
        Fail "no eng/check.ps1 at $Ref"
    } else {
        Write-Host "  ...   pwsh eng/check.ps1 in the clean clone at $Ref (some minutes)"
        $checkOut = & pwsh -NoProfile -File (Join-Path $work 'eng/check.ps1') 2>&1 | Out-String
        $checkCode = $LASTEXITCODE
        $last = @($checkOut -split "`n" | Where-Object { $_ -match '\S' })[-1]
        if ($checkCode -eq 0 -and $last -match 'check: passed') {
            Pass "eng/check.ps1 passes in the clean clone at $Ref"
        } else {
            $detail = @($last)
            $summary = Join-Path $work 'artifacts/gates/check/summary.json'
            if (Test-Path -LiteralPath $summary) {
                foreach ($step in @((Get-Content -LiteralPath $summary -Raw | ConvertFrom-Json).steps | Where-Object { $_.status -ne 'ok' })) {
                    $detail += "step '$($step.name)': $($step.status)"
                    $stepLog = if ($step.log) { Join-Path $work $step.log } else { '' }
                    if ($stepLog -and (Test-Path -LiteralPath $stepLog)) {
                        $detail += @(Get-Content -LiteralPath $stepLog | Where-Object { $_ -match '\S' } | Select-Object -Last 8 | ForEach-Object { "    $_" })
                    }
                }
            }
            Fail "eng/check.ps1 fails in the clean clone at $Ref (an internal file the build or a test still needs?)" $detail
        }
    }

    # --- summary -----------------------------------------------------------------------------------
    $kibAfter = Get-PackKiB
    $branchesAfter = @(WorkGit for-each-ref --format='%(refname:strip=2)' refs/heads/)
    Write-Host ''
    Write-Host 'summary:'
    Write-Host "  commits   $commitsBefore before, $($commits.Count) after ($($commitsBefore - $commits.Count) held only internal files)"
    Write-Host "  branches  $($branchesAfter -join ', ')"
    Write-Host "  tags      $($tagsAfter.Count) kept: $($tagsAfter -join ', ')"
    $release = @($tagsAfter | Where-Object { $_ -match '^v[1-9][0-9]*\.[0-9]+\.[0-9]+$' })
    Write-Host "            published later: main and $(if ($release) { $release -join ', ' } else { 'no release tag yet' }) (only vX.Y.Z from v1.0.0 up)"
    Write-Host ("  size      packed {0:N1} MB before, {1:N1} MB after" -f ($kibBefore / 1024), ($kibAfter / 1024))
    Write-Host '  next steps (real run, -DryRun:$false -Target <folder>):'
    Write-Host '    1. back up the repository folder; put the clean clone in its place, moving the internal'
    Write-Host '       folders and files (the list above; now untracked) across from the old folder; then'
    Write-Host '       pwsh eng/install-hooks.ps1 in it (the clone already commits with the address given here)'
    Write-Host '    2. make sure no local tag vX.Y.Z exists yet (the first push sends main and every such tag: a release'
    Write-Host '       tag must reach GitHub only after the repository is set up, step 4)'
    Write-Host '    3. publish the cleaned clone: a dry run first (it must list main and no release tag), then'
    Write-Host '       the push, then check what reached GitHub'
    Write-Host '    4. pwsh eng/setup-repo.ps1 [-Visibility private], read the dry run, then the same with -Apply'
    Write-Host '       (docs/releasing.md); only then tag the release and push the tag'
    $passed = $failures.Count -eq 0 -and $skipped.Count -eq 0
} finally {
    Remove-Item Env:FILTER_BRANCH_SQUELCH_WARNING -ErrorAction SilentlyContinue
    if ($DryRun -and -not $Keep) {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    } elseif (Test-Path -LiteralPath $work) {
        Write-Host "the clean clone: $work$(if (-not $passed) { ' (NOT clean: do not publish it)' })"
    }
}

Write-Host ''
if ($failures.Count -gt 0) {
    Write-Host "clean-history: FAILED ($($failures -join '; '))"
    exit 1
}
if ($skipped.Count -gt 0) {
    Write-Host "clean-history: no failure, but not a pass: skipped $($skipped -join '; ')"
    exit 1
}
Write-Host 'clean-history: passed'
exit 0
