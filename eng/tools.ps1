#!/usr/bin/env pwsh
# The tools the gates and the workflows download, each at a pinned version and refused unless its SHA-256 is the
# one in eng/pinned-tools.ps1. Nothing here is installed system-wide: each download is kept in
# artifacts/tools/<name>/ and the tool unpacked next to it. Every script that runs one checks that download against
# the pin again first (eng/pinned-tools.ps1).
#   pwsh eng/tools.ps1 -Name gitleaks,actionlint,zizmor   (Linux x64, Windows x64, macOS arm64)
#   pwsh eng/tools.ps1 -Name llvm                         (Windows x64 only: the loader's compiler, the
#                                                          version in native/LOADER.lock)
#   pwsh eng/tools.ps1 -Name gitleaks -Find [-Root <repository>] [-LocalOnly]
#        downloads nothing: prints the checked program's path (exit 0), or nothing when it is not installed
#        (exit 1); exit 2 when the copy there is not the pinned file. eng/hooks/pre-push uses it.
#   pwsh eng/tools.ps1 -Name gitleaks -PinnedVersion      prints the pinned version
# In GitHub Actions (GITHUB_PATH is set) each tool's folder is put on PATH for the later steps, and
# LLVM's folder is also written to RELIGHT_LLVM_BIN, which eng/native.ps1 reads.
param([Parameter(Mandatory)][string[]]$Name, [switch]$Find, [switch]$PinnedVersion, [switch]$LocalOnly, [string]$Root)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue' # the progress bar makes Invoke-WebRequest many times slower
. "$PSScriptRoot/pinned-tools.ps1"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$tools = @($Name | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

if ($PinnedVersion) {
    foreach ($tool in $tools) { Write-Output (Get-PinnedDownload -Tool $tool).Version }
    exit 0
}
if ($Find) {
    $where = if ($Root) { $Root } else { $RepoRoot }
    foreach ($tool in $tools) {
        try { $path = Resolve-PinnedTool -Tool $tool -Root $where -LocalOnly:$LocalOnly } catch { [Console]::Error.WriteLine("$_"); exit 2 }
        if (-not $path) { exit 1 }
        Write-Output $path
    }
    exit 0
}

function Install-Tool([string]$Tool) {
    $download = Get-PinnedDownload -Tool $Tool
    $home_ = Join-Path $RepoRoot "artifacts/tools/$Tool"
    $exe = if ($IsWindows) { '.exe' } else { '' }

    $binary = $null
    if ($download.FileName -match '\.(tar\.gz|zip)$') {
        # A copy that is there and still the pinned file is kept; anything else is downloaded again.
        try { $path = Get-PinnedCopy -Tool $Tool -Root $RepoRoot } catch { Write-Output "$_ Downloading it again."; $path = $null }
        if ($path) { $binary = Get-Item -LiteralPath $path }
    } else {
        # The LLVM installer is not kept (it is large): a marker records which pin was unpacked.
        $marker = Join-Path $home_ '.pinned'
        if ((Test-Path -LiteralPath $marker) -and (Get-Content -LiteralPath $marker -Raw).Trim() -ceq "$($download.Version) $($download.Sha256)") {
            $binary = Get-ChildItem -LiteralPath $home_ -Recurse -File -Filter "$($download.Binary)$exe" | Select-Object -First 1
        }
    }
    if (-not $binary) {
        $downloads = Join-Path $RepoRoot 'artifacts/tools/downloads'
        New-Item -ItemType Directory -Force $downloads | Out-Null
        $file = Join-Path $downloads $download.FileName
        Invoke-WebRequest -Uri $download.Url -OutFile $file -MaximumRetryCount 3 -RetryIntervalSec 5
        $actual = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -cne $download.Sha256) {
            Remove-Item -LiteralPath $file -Force
            throw "$Tool $($download.Version): the download's SHA-256 is $actual, the pinned one is $($download.Sha256). Refused and deleted."
        }
        $staging = "$home_.new"
        Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force $staging | Out-Null
        if ($file.EndsWith('.msi')) {
            $process = Start-Process msiexec.exe -ArgumentList '/a', "`"$file`"", '/qn', "TARGETDIR=`"$staging`"" -Wait -PassThru
            if ($process.ExitCode -ne 0) { throw "msiexec /a failed for $file (exit code $($process.ExitCode))." }
            Set-Content -LiteralPath (Join-Path $staging '.pinned') "$($download.Version) $($download.Sha256)"
            Remove-Item -LiteralPath $file -Force
        } else {
            # The download is kept beside the tool: every use hashes it again (eng/pinned-tools.ps1).
            Move-Item -LiteralPath $file (Join-Path $staging $download.FileName)
        }
        Remove-Item -LiteralPath $home_ -Recurse -Force -ErrorAction SilentlyContinue
        Move-Item -LiteralPath $staging $home_
        if ($download.FileName -match '\.(tar\.gz|zip)$') {
            $binary = Get-Item -LiteralPath (Get-PinnedCopy -Tool $Tool -Root $RepoRoot)
        } else {
            $binary = Get-ChildItem -LiteralPath $home_ -Recurse -File -Filter "$($download.Binary)$exe" | Select-Object -First 1
            if (-not $binary) { throw "$Tool $($download.Version): no $($download.Binary)$exe in what was unpacked." }
        }
    }
    $folder = $binary.DirectoryName
    if ($env:GITHUB_PATH) {
        Add-Content -LiteralPath $env:GITHUB_PATH $folder
        if ($Tool -eq 'llvm') { Add-Content -LiteralPath $env:GITHUB_ENV "RELIGHT_LLVM_BIN=$folder" }
    }
    Write-Output "$Tool $($download.Version) ($(Get-ToolPlatform)): $folder"
}

foreach ($tool in $tools) { Install-Tool $tool }
