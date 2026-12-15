#!/usr/bin/env pwsh
# Checks the documentation: every relative link points at a file that exists; every script in eng/
# the docs name exists, and every skill and agent when the local AI set-up (.claude/) is there; and
# every how-it-works chapter has a diagram and a "How we know" section.
. "$PSScriptRoot/lib.ps1"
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
        # A link into a gitignored file (internal/, AGENTS.md, ...) works here and is broken in every public clone.
        else {
            git check-ignore -q --no-index -- $path 2>$null
            if ($LASTEXITCODE -eq 0) { $problems += "$($file.FullName.Substring($RepoRoot.Length + 1)): links to $target, which is local only (gitignored)" }
        }
    }
}
# Names that must exist: scripts in eng/, and skills and agents in .claude/. The changelog describes
# the past and may name what no longer exists.
$past = '[\\/]CHANGELOG\.md$'
# The AI set-up (.claude/) is local only: a public clone has none, and then skill and agent names are not
# checked. Names that are not this repository's but may be written about: Claude Code's own agents and
# the third-party skills the local AI notes recommend.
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
if ($problems) { $problems | ForEach-Object { Write-Output $_ }; throw "$($problems.Count) documentation problem(s)." }
Write-Output "$($files.Count) markdown files checked."
exit 0
