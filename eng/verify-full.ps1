#!/usr/bin/env pwsh
# The release gate: verify, then the Windows zip and fresh documentation screenshots.
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
& "$PSScriptRoot/verify.ps1" -NoExit
if ($LASTEXITCODE -ne 0) { $script:Failures.Add('verify'); Complete 'verify-full' }
Step 'pack' { pwsh -NoProfile -File "$PSScriptRoot/pack.ps1" }
Step 'screenshots' { pwsh -NoProfile -File "$PSScriptRoot/screens.ps1" }
Complete 'verify-full'
