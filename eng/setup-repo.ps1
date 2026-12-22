#!/usr/bin/env pwsh
# The GitHub repository's settings, applied through `gh api` once the repository exists and holds its
# first push (docs/releasing.md). Every call sets a value and none appends, so it can run again.
#
#   pwsh eng/setup-repo.ps1            print every call and its body, change nothing (the default)
#   pwsh eng/setup-repo.ps1 -Apply     apply them, signed in with gh as the repository's owner
#
# The repository is public (since 2026-12-17); -Apply refuses a private one. The private repository's
# settings (-Visibility private, settings that waited until public) were removed on 2026-12-19.
#
# What it sets: the description, homepage and topics; wiki and projects off, discussions on; squash
# merges only; secret scanning with push protection (generic patterns and validity checks are asked for too, and read
# back: GitHub left both off here on 2026-12-19), private vulnerability reporting, Dependabot alerts
# and security updates, immutable releases; Actions with a read-only token by default, SHA-pinned
# actions from a short list only, approval for outside contributors' runs; the rulesets for main and for
# version tags; the "release" environment with the maintainer as its required reviewer, for v* tags only;
# the labels in .github/labels.yml. What GitHub refuses is reported at the end (exit code 1); the rest
# is still applied.
param(
    [switch]$Apply,
    [string]$Owner = 'dusanjovanovich',
    [string]$Repo = 'kotor-relight'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path -Parent $PSScriptRoot

if ($Owner -cnotmatch '^[A-Za-z0-9](?:[A-Za-z0-9]|-(?=[A-Za-z0-9])){0,38}$' -or $Repo -cnotmatch '^[A-Za-z0-9._-]{1,100}$') {
    Write-Output "setup-repo: '$Owner/$Repo' is not a GitHub login and repository name."
    exit 2
}
$slug = "$Owner/$Repo"

$description = 'Star Wars: Knights of the Old Republic (KOTOR 1) for Windows 10 and 11: widescreen, crash fixes, Intel/AMD graphics fix, fully reversible. Steam version; no installer, no network.'
$homepage = "https://github.com/$slug/releases/latest"
# GitHub allows 20 topics; these are the search words people use for this game's fixes.
$topics = @('kotor', 'kotor1', 'knights-of-the-old-republic', 'star-wars', 'swkotor', 'game-mod', 'modding', 'widescreen', 'widescreen-fix', 'crash-fix', 'intel-graphics', 'amd', 'opengl', 'windows-11', 'windows-10', 'steam', 'pc-gaming', 'reverse-engineering', 'dotnet', 'gplv3')
# The one check the main ruleset requires: the last job of .github/workflows/ci.yml, which needs every
# other job. 15368 is GitHub Actions, so no other app can report it.
$requiredCheck = 'ci passed'
$actionsApp = 15368
# Actions from outside GitHub that the workflows use (every one pinned by its commit SHA).
$thirdPartyActions = @('anchore/sbom-action@*', 'ossf/scorecard-action@*', 'step-security/harden-runner@*')

$refused = [System.Collections.Generic.List[string]]::new()
# Settings GitHub accepted without an error but left off, as read back afterwards (2026-12-19: the generic patterns
# and validity checks of secret scanning, on this public repository of a personal account).
$leftOff = [System.Collections.Generic.List[string]]::new()
$mustBeOn = [System.Collections.Generic.List[string]]::new()   # settings that must read back as on, or the script fails

# Every change goes through here, so the dry run prints the whole plan, bodies included.
function Invoke-Api {
    param([string]$Method, [string]$Path, $Body = $null, [string]$What, [switch]$Optional)
    $json = if ($null -ne $Body) { $Body | ConvertTo-Json -Depth 10 } else { $null }
    if (-not $Apply) {
        Write-Output "gh api -X $Method $Path$(if ($json) { ' --input -' })"
        if ($json) { $json -split "`n" | ForEach-Object { Write-Output "    $_" } }
        return
    }
    $arguments = @('api', '-X', $Method, $Path, '-H', 'Accept: application/vnd.github+json', '-H', 'X-GitHub-Api-Version: 2022-11-28')
    $output = if ($json) { $json | & gh @arguments --input - 2>&1 } else { & gh @arguments 2>&1 }
    if ($LASTEXITCODE -ne 0) {
        $message = (($output | Out-String) -replace '\s+', ' ').Trim()
        if ($message.Length -gt 240) { $message = $message.Substring(0, 240) + '...' }
        $refused.Add("${What}: $message")
        Write-Output "   refused: $What$(if ($Optional) { ' (not every account or plan has it)' })"
        return
    }
    Write-Output "   set: $What"
}

# A read that the dry run cannot make: in a dry run it returns $null.
function Read-Api([string]$Path, [string]$Jq) {
    if (-not $Apply) { return $null }
    $value = & gh api $Path --jq $Jq 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return (($value | Out-String).Trim())
}

if ($Apply) {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { Write-Output 'setup-repo: gh is not installed (brew install gh).'; exit 2 }
    & gh auth status *> $null
    if ($LASTEXITCODE -ne 0) { Write-Output 'setup-repo: gh is not signed in (gh auth login).'; exit 2 }
    $login = Read-Api 'user' '.login'
    if ($login -cne $Owner) { Write-Output "setup-repo: gh is signed in as '$login', not '$Owner' (gh auth switch)."; exit 2 }
    $actual = Read-Api "repos/$slug" '.visibility'
    if (-not $actual) { Write-Output "setup-repo: $slug does not exist (or gh may not see it). Publish it first."; exit 2 }
    if ($actual -ne 'public') {
        Write-Output "setup-repo: $slug is $actual; this script is for the public repository."
        exit 2
    }
    $userId = [long](Read-Api 'user' '.id')
} else {
    Write-Output "Dry run for ${slug}: nothing is sent. Run with -Apply to apply."
    $userId = '<the maintainer''s user id>'
}

Write-Output '== the repository: description, homepage, features, merging (squash only)'
Invoke-Api PATCH "repos/$slug" -What 'repository settings' -Body ([ordered]@{
        description                 = $description
        homepage                    = $homepage
        has_wiki                    = $false
        has_projects                = $false
        has_discussions             = $true
        allow_squash_merge          = $true
        allow_merge_commit          = $false
        allow_rebase_merge          = $false
        allow_auto_merge            = $false
        allow_update_branch         = $true
        delete_branch_on_merge      = $true
        squash_merge_commit_title   = 'PR_TITLE'
        squash_merge_commit_message = 'PR_BODY'
        web_commit_signoff_required = $false
    })
Invoke-Api PUT "repos/$slug/topics" -What 'topics' -Body ([ordered]@{ names = $topics })

Write-Output '== security: secret scanning and push protection, private reporting, Dependabot, immutable releases'
# Since 2026-12-18 also the generic patterns (private keys, passwords in URLs: "non-provider patterns") and a
# check with the provider whether a found secret is still valid ("validity checks").
Invoke-Api PATCH "repos/$slug" -What 'secret scanning and push protection' -Body ([ordered]@{
        security_and_analysis = [ordered]@{
            secret_scanning                       = @{ status = 'enabled' }
            secret_scanning_push_protection       = @{ status = 'enabled' }
            secret_scanning_non_provider_patterns = @{ status = 'enabled' }
            secret_scanning_validity_checks       = @{ status = 'enabled' }
        }
    })
# GitHub answers this request with success even for the parts it does not offer here: read each one back. The jq
# text is in single quotes: in double quotes PowerShell ended the string at \" and gh got a broken expression, so
# nothing was ever read back (safety review M15/M1, 2026-12-22). Secret scanning and push protection are free for a
# public repository: either one off, or unreadable, is a failure; the other two are notes.
foreach ($feature in 'secret_scanning', 'secret_scanning_push_protection', 'secret_scanning_non_provider_patterns', 'secret_scanning_validity_checks') {
    $status = Read-Api "repos/$slug" ('.security_and_analysis.' + $feature + '.status // "missing"')
    if ($Apply -and $status -ne 'enabled') {
        $said = if ($status) { $status } else { 'could not be read back' }
        if ($feature -in 'secret_scanning', 'secret_scanning_push_protection') { $mustBeOn.Add("$feature is $said") }
        else { $leftOff.Add("$feature is $said") }
        Write-Output "   left off by GitHub: $feature ($said)"
    }
}
Invoke-Api PUT "repos/$slug/private-vulnerability-reporting" -What 'private vulnerability reporting'
Invoke-Api PUT "repos/$slug/vulnerability-alerts" -What 'Dependabot alerts'
Invoke-Api PUT "repos/$slug/automated-security-fixes" -What 'Dependabot security updates'
Invoke-Api PUT "repos/$slug/immutable-releases" -What 'immutable releases' -Optional
# CodeQL runs from .github/workflows/security.yml; GitHub's default setup cannot be on at the same time.
Invoke-Api PATCH "repos/$slug/code-scanning/default-setup" -What 'code scanning default setup off' -Optional -Body ([ordered]@{ state = 'not-configured' })

Write-Output '== Actions: a read-only token, SHA-pinned actions from a list, approval for outside contributors'
Invoke-Api PUT "repos/$slug/actions/permissions/workflow" -What 'read-only workflow token' -Body ([ordered]@{
        default_workflow_permissions     = 'read'
        can_approve_pull_request_reviews = $false
    })
Invoke-Api PUT "repos/$slug/actions/permissions" -What 'selected actions, pinned by SHA' -Body ([ordered]@{
        enabled              = $true
        allowed_actions      = 'selected'
        sha_pinning_required = $true
    })
Invoke-Api PUT "repos/$slug/actions/permissions/selected-actions" -What 'the allowed actions' -Body ([ordered]@{
        github_owned_allowed = $true
        verified_allowed     = $false
        patterns_allowed     = $thirdPartyActions
    })
Invoke-Api PUT "repos/$slug/actions/permissions/fork-pr-contributor-approval" -What 'approval for all outside contributors' -Optional -Body ([ordered]@{
        approval_policy = 'all_external_contributors'
    })

# A ruleset by name: replaced when it exists, else created.
function Set-Ruleset([hashtable]$Body) {
    $id = Read-Api "repos/$slug/rulesets" ".[] | select(.name == `"$($Body.name)`") | .id"
    if ($id) { Invoke-Api PUT "repos/$slug/rulesets/$id" -What "ruleset '$($Body.name)'" -Body $Body }
    else { Invoke-Api POST "repos/$slug/rulesets" -What "ruleset '$($Body.name)'" -Body $Body }
}

# One maintainer: a pull request is required, but with no approvals (GitHub never lets an author
# approve their own); "ci passed" must be green on the latest main; no force push, no deletion. Nobody
# bypasses it, the maintainer included.
Write-Output "== ruleset 'main': a pull request (no approvals), '$requiredCheck', linear history, no force push or deletion"
Set-Ruleset ([ordered]@{
        name          = 'main'
        target        = 'branch'
        enforcement   = 'active'
        conditions    = @{ ref_name = @{ include = @('~DEFAULT_BRANCH'); exclude = @() } }
        bypass_actors = @()
        rules         = @(
            @{ type = 'deletion' }
            @{ type = 'non_fast_forward' }
            @{ type = 'required_linear_history' }
            [ordered]@{
                type       = 'pull_request'
                parameters = [ordered]@{
                    required_approving_review_count   = 0
                    dismiss_stale_reviews_on_push     = $false
                    require_code_owner_review         = $false
                    require_last_push_approval        = $false
                    required_review_thread_resolution = $true
                    allowed_merge_methods             = @('squash')
                }
            }
            [ordered]@{
                type       = 'required_status_checks'
                parameters = [ordered]@{
                    strict_required_status_checks_policy = $true
                    do_not_enforce_on_create             = $false
                    required_status_checks               = @(@{ context = $requiredCheck; integration_id = $actionsApp })
                }
            }
        )
    })

# A pushed version tag starts the release workflow: it can be created, but never moved or deleted.
Write-Output "== ruleset 'version tags': v* tags are never moved or deleted"
Set-Ruleset ([ordered]@{
        name          = 'version tags'
        target        = 'tag'
        enforcement   = 'active'
        conditions    = @{ ref_name = @{ include = @('refs/tags/v*'); exclude = @() } }
        bypass_actors = @()
        rules         = @(@{ type = 'deletion' }, @{ type = 'update' }, @{ type = 'non_fast_forward' })
    })

# The publish job of .github/workflows/release.yml waits here for the maintainer; only v* tags may use it.
# "Prevent self-review" stays off, or nobody could approve. No secrets and no variables.
Write-Output "== environment 'release': the maintainer approves each publish; v* tags only"
Invoke-Api PUT "repos/$slug/environments/release" -What "environment 'release' with the maintainer as required reviewer" -Body ([ordered]@{
        prevent_self_review      = $false
        reviewers                = @([ordered]@{ type = 'User'; id = $userId })
        deployment_branch_policy = [ordered]@{ protected_branches = $false; custom_branch_policies = $true }
    })
$policy = Read-Api "repos/$slug/environments/release/deployment-branch-policies" '.branch_policies[] | select(.name == "v*" and .type == "tag") | .id'
if (-not $policy) {
    Invoke-Api POST "repos/$slug/environments/release/deployment-branch-policies" -What "environment 'release': tag rule v*" -Body ([ordered]@{ name = 'v*'; type = 'tag' })
}

Write-Output '== labels from .github/labels.yml'
$labels = [System.Collections.Generic.List[object]]::new()
foreach ($line in Get-Content (Join-Path $RepoRoot '.github/labels.yml')) {
    if ($line -match '^- name: (.+)$') { $labels.Add([ordered]@{ name = $Matches[1].Trim(); color = ''; description = '' }) }
    elseif ($line -match '^  (color|description): (.+)$' -and $labels.Count -gt 0) { $labels[-1][$Matches[1]] = $Matches[2].Trim() }
}
if ($labels.Count -eq 0) { throw '.github/labels.yml has no labels.' }
$existing = @(Read-Api "repos/$slug/labels?per_page=100" '.[].name' | ForEach-Object { $_ -split "`n" } | Where-Object { $_ })
foreach ($label in $labels) {
    if ($label.color -cnotmatch '^[0-9a-f]{6}$') { throw "Label '$($label.name)': the colour must be six lowercase hex digits." }
    if ($label.name -in $existing) {
        Invoke-Api PATCH "repos/$slug/labels/$([Uri]::EscapeDataString($label.name))" -What "label '$($label.name)'" -Body ([ordered]@{ color = $label.color; description = $label.description })
    } else {
        Invoke-Api POST "repos/$slug/labels" -What "label '$($label.name)'" -Body $label
    }
}
$extra = @($existing | Where-Object { $_ -notin $labels.name })
if ($extra) { Write-Output "   also on GitHub, not in labels.yml (left alone): $($extra -join ', ')" }

Write-Output ''
if (-not $Apply) { Write-Output 'Dry run: nothing was sent.'; exit 0 }
if ($refused.Count -gt 0) {
    Write-Output "GitHub refused $($refused.Count) setting(s); everything else is set:"
    $refused | ForEach-Object { Write-Output "  - $_" }
    exit 1
}
if ($mustBeOn.Count -gt 0) {
    Write-Output "setup-repo: FAILED, $($mustBeOn.Count) setting(s) that must be on did not read back as on:"
    $mustBeOn | ForEach-Object { Write-Output "  - $_" }
    exit 1
}
if ($leftOff.Count -gt 0) {
    Write-Output "Done, but GitHub left $($leftOff.Count) setting(s) off that it accepted (not offered for this repository or account):"
    $leftOff | ForEach-Object { Write-Output "  - $_" }
    exit 0
}
Write-Output "Done: every setting is applied to $slug."
exit 0
