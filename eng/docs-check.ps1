#!/usr/bin/env pwsh
# Checks the documentation: every relative link points at a file that exists; every script in eng/
# the docs name exists, and every skill and agent when the local editor set-up (.claude/) is there; and
# every how-it-works chapter has a diagram and a "How we know" section; and the user-facing pages name the latest
# release (Test-ReleaseVersion below); and the built guides in docs/guides are what their sources build
# (eng/guides.ps1 -Check).
# -NoRun defines the functions and checks nothing (eng/docs-check-test.ps1 tests them).
param([switch]$NoRun)
. "$PSScriptRoot/lib.ps1"

# The user-facing pages name the latest release: the version of CHANGELOG.md's newest numbered section. Its
# `## [Unreleased]` and a release candidate's own section (`## [X.Y.Z-rc.N]`, docs/releasing.md) are skipped.
# When 1.1.0 was prepared every guide still named 1.0.0 and nothing noticed; docs/releasing.md ("A patch release")
# lists the places a release updates, and these are they. Only anchored places are read (a heading, the README's
# release line, a guide's title), never every version on a page: "1.0.0 was released on ..." is history and stays.
# Each place must be found at least Min times (a reworded page fails here too, and the pattern is updated with it),
# and every match must name the latest version. {v} stands for the version.
$script:ReleasePlaces = @(
    @{ File = 'README.md'; What = 'the latest release line'; Pattern = '\*\*Latest release: {v}\.\*\*' }
    @{ File = 'README.md'; What = 'the known limits line'; Pattern = 'The complete list for {v}, with what to do about each' }
    @{ File = 'SUPPORT.md'; What = 'the known limits line'; Pattern = 'What {v} does not do is listed in' }
    @{ File = 'ARCHITECTURE.md'; What = 'the State line'; Pattern = '(?m)^State: version {v}\.' }
    @{ File = 'docs/known-issues.md'; What = 'the status line'; Pattern = 'This page covers version {v}, the latest release' }
    @{ File = 'docs/known-issues.md'; What = 'the known limits heading'; Pattern = '(?m)^## Known limits of {v}\s*$' }
    @{ File = 'docs/known-issues.md'; What = 'the link to the known limits'; Pattern = '\[the known limits of {v}\]' }
    @{ File = 'docs/known-issues.md'; What = 'the "does not do" heading'; Pattern = '(?m)^### What {v} does not do\s*$' }
    @{ File = 'docs/user-guide.md'; What = 'the status line'; Pattern = 'This guide describes version {v}, the latest release' }
    @{ File = 'docs/security.md'; What = 'the status line'; Pattern = '\*\*Status\.\*\* Version {v} is the latest release' }
    @{ File = 'docs/guides/README.md'; What = 'the zip name'; Pattern = 'relight-{v}-win-x64\.zip' }
    # Added 2026-12-19: 1.2.0 shipped with these still naming 1.1.0, and nothing noticed.
    @{ File = 'docs/guides/README.md'; What = 'the opening line'; Pattern = 'There are three guides for Relight {v},' }
    @{ File = 'docs/known-issues.md'; What = 'the known limits opening line'; Pattern = '(?m)^What version {v} does not do' }
    @{ File = 'docs/user-guide.md'; What = 'the known limits line'; Pattern = '(?m)^What {v} does not do' }
    @{ File = 'docs/internals.md'; What = 'the State line'; Pattern = '(?m)^State: version {v} ' }
    @{ File = 'ARCHITECTURE.md'; What = 'the loader line'; Pattern = '(?m)^The loader of {v} is version' }
    @{ File = 'docs/security.md'; What = 'the latest scan line'; Pattern = 'The latest scan is of {v}, the latest release' }
    @{ File = 'eng/guides.ps1'; What = 'the guide titles'; Pattern = "Title = 'Relight {v}:"; Min = 3 }
    @{ File = 'eng/guides.ps1'; What = 'the tick-box key'; Pattern = 'relight-guide-{v}-' }
    foreach ($card in 'intel', 'amd', 'nvidia') {
        @{ File = "docs/guides/src/$card.md"; What = 'the title'; Pattern = '\A# Relight {v} with ' }
        @{ File = "docs/guides/src/$card.md"; What = 'the zip and folder names'; Pattern = 'relight-{v}-win-x64'; Min = 4 }
        @{ File = "docs/guides/src/$card.md"; What = 'the version check step'; Pattern = 'A version that starts with `{v}`' }
        @{ File = "docs/guides/src/$card.md"; What = 'the loader version lines'; Pattern = 'Relight {v} has loader version'; Min = 2 }
        @{ File = "docs/guides/src/$card.md"; What = 'the foot line'; Pattern = '(?m)^\{foot\} Relight {v} ' }
        @{ File = "docs/guides/src/$card.md"; What = 'the Markdown foot line'; Pattern = '(?m)^\{md\} Relight {v}\.' }
    }
)

# The version of CHANGELOG.md's newest numbered section, or $null when it has none.
function Get-LatestRelease {
    param([string]$Root)
    $m = [regex]::Match((Get-Content -Raw -LiteralPath (Join-Path $Root 'CHANGELOG.md')), '(?m)^## \[(\d+\.\d+\.\d+)\]')
    if ($m.Success) { $m.Groups[1].Value } else { $null }
}

# Problems, one line each; nothing when every place names the latest release. $Files are the Markdown files whose
# links to the known limits are checked too (all of them name the latest heading's anchor; the changelog's links
# to an older tag's page are history and are not read).
function Test-ReleaseVersion {
    param([string]$Root, [string[]]$Files)
    $latest = Get-LatestRelease $Root
    if (-not $latest) { return @('CHANGELOG.md: no numbered section (## [X.Y.Z] - date); the latest release is unknown') }
    $problems = @()
    foreach ($place in $script:ReleasePlaces) {
        $path = Join-Path $Root $place.File
        if (-not (Test-Path -LiteralPath $path)) { $problems += "$($place.File): missing (it should name $latest in $($place.What))"; continue }
        $min = if ($place.ContainsKey('Min')) { $place.Min } else { 1 }
        $found = [regex]::Matches((Get-Content -Raw -LiteralPath $path), $place.Pattern.Replace('{v}', '(?<v>\d+\.\d+\.\d+)'))
        if ($found.Count -lt $min) {
            $problems += "$($place.File): $($place.What) was found $($found.Count) time(s), not at least $min; if the page was reworded, update the pattern in eng/docs-check.ps1 ($($place.Pattern))"
        }
        foreach ($v in @($found | ForEach-Object { $_.Groups['v'].Value } | Where-Object { $_ -ne $latest } | Sort-Object -Unique)) {
            $problems += "$($place.File): $($place.What) names $v, not $latest (CHANGELOG.md's newest release)"
        }
    }
    $anchor = 'known-limits-of-' + $latest.Replace('.', '')
    foreach ($file in $Files) {
        if ($file -match '[\\/]CHANGELOG\.md$') { continue }
        $links = [regex]::Matches((Get-Content -Raw -LiteralPath $file), '\]\((?!https?:)(?:[^)\s#]*known-issues\.md)?#(known-limits-of-[0-9]+)\)')
        foreach ($name in @($links | ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -ne $anchor } | Sort-Object -Unique)) {
            $problems += "$([IO.Path]::GetRelativePath($Root, $file)): links to #$name, not #$anchor (the known limits of $latest)"
        }
    }
    $problems
}
if ($NoRun) { return }

Set-Location $RepoRoot
$problems = @()
# Only what is (or is about to be) committed: tracked files and new files git does not ignore. Working notes in
# ignored folders (plans/, artifacts/) may name things that do not exist yet.
$files = @(git ls-files --cached --others --exclude-standard -- '*.md' | Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { Get-Item -LiteralPath $_ })
foreach ($file in $files) {
    # A guide's source (docs/guides/src/<card>.md) is not read where it lies: its links are those of the two files
    # built from it one folder up, and are checked there (eng/guides.ps1; the built files are checked below).
    if ($file.FullName.Replace('\', '/') -match '/docs/guides/src/[^/]+\.md$') { continue }
    $text = Get-Content $file.FullName -Raw
    $text = [regex]::Replace($text, '(?s)```.*?```', '')
    foreach ($match in [regex]::Matches($text, '\[[^\]]*\]\(([^)\s]+)\)')) {
        $target = $match.Groups[1].Value
        if ($target -match '^(https?:|mailto:|#)') { continue }
        $path = Join-Path $file.DirectoryName ($target -replace '#.*$', '')
        if (-not (Test-Path $path)) { $problems += "$($file.FullName.Substring($RepoRoot.Length + 1)): broken link $target" }
        # A link into a gitignored file (a local note, ...) works here and is broken in every public clone.
        else {
            git check-ignore -q --no-index -- $path 2>$null
            if ($LASTEXITCODE -eq 0) { $problems += "$($file.FullName.Substring($RepoRoot.Length + 1)): links to $target, which is local only (gitignored)" }
        }
    }
}
# Names that must exist: scripts in eng/, and skills and agents in .claude/. The changelog describes
# the past and may name what no longer exists.
$past = '[\\/]CHANGELOG\.md$'
# The local editor set-up (.claude/) is not in a public clone: there skill and agent names are not
# checked. Names that are not this repository's but may be written about: the editor's built-in agents
# and third-party skills.
$aiSetup = Test-Path -LiteralPath (Join-Path $RepoRoot '.claude') -PathType Container
$skills = @(Get-ChildItem .claude/skills -Directory -ErrorAction SilentlyContinue | ForEach-Object Name) + @(
    'improve', 'c-review', 'differential-review', 'dotnet', 'dotnet-test', 'dotnet-msbuild', 'csharp-lsp', 'clangd-lsp',
    'superpowers', 'security-guidance', 'code-review', 'security-review', 'skill-creator', 'pr-review-toolkit')
$agents = @(Get-ChildItem .claude/agents -Filter *.md -ErrorAction SilentlyContinue | ForEach-Object BaseName) + @(
    'Explore', 'general-purpose', 'Plan', 'claude-code-guide', 'statusline-setup')
foreach ($file in $files) {
    if ($file.FullName -match $past) { continue }
    $name = $file.FullName.Substring($RepoRoot.Length + 1)
    $text = Get-Content $file.FullName -Raw
    foreach ($m in [regex]::Matches($text, '\beng/([A-Za-z0-9-]+\.ps1)\b')) {
        if (-not (Test-Path (Join-Path $RepoRoot "eng/$($m.Groups[1].Value)"))) { $problems += "${name}: names eng/$($m.Groups[1].Value), which does not exist" }
    }
    if (-not $aiSetup) { continue }
    foreach ($m in [regex]::Matches($text, '(?<![~\w/])\.claude/skills/([a-z0-9-]+)')) {
        if (-not (Test-Path (Join-Path $RepoRoot ".claude/skills/$($m.Groups[1].Value)"))) { $problems += "${name}: names the skill $($m.Groups[1].Value), which does not exist" }
    }
    foreach ($m in [regex]::Matches($text, '(?i)`([a-z][a-z0-9-]+)`\s+skill\b|\bskill\s+`([a-z][a-z0-9-]+)`')) {
        $skill = if ($m.Groups[1].Success) { $m.Groups[1].Value } else { $m.Groups[2].Value }
        if ($skill -notin $skills) { $problems += "${name}: names the skill $skill, which does not exist" }
    }
    foreach ($m in [regex]::Matches($text, '(?i)`([a-z][a-z0-9-]+)`\s+(sub)?agent\b|(?<![~\w/])\.claude/agents/([a-z0-9-]+)\.md')) {
        $agent = if ($m.Groups[1].Success) { $m.Groups[1].Value } else { $m.Groups[3].Value }
        if ($agent -notin $agents) { $problems += "${name}: names the agent $agent, which does not exist" }
    }
}
foreach ($chapter in Get-ChildItem docs/how-it-works -Filter '[0-9]*.md' -ErrorAction SilentlyContinue) {
    $text = Get-Content $chapter.FullName -Raw
    if ($text -notmatch '```') { $problems += "$($chapter.Name): no diagram" }
    if ($text -notmatch '(?m)^#+ How we know') { $problems += "$($chapter.Name): no 'How we know' section" }
}
# The guides in docs/guides (a page and a Markdown file each) are built files: one not built again after its
# source changed, or changed by hand, is a problem.
$guides = @(pwsh -NoProfile -File "$PSScriptRoot/guides.ps1" -Check)
if ($LASTEXITCODE -ne 0) { $problems += $guides; $problems += 'docs/guides: eng/guides.ps1 -Check failed (a guide is stale, or its source could not be converted)' }
# The latest release is named where a release changes the version (above).
$problems += @(Test-ReleaseVersion $RepoRoot @($files | ForEach-Object FullName))
if ($problems) { $problems | ForEach-Object { Write-Output $_ }; throw "$($problems.Count) documentation problem(s)." }
Write-Output "$($files.Count) markdown files checked."
exit 0
