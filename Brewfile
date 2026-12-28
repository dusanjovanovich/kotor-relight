# What a Mac installs for Relight: `brew bundle` from the repository's root; `pwsh eng/mac.ps1` says what is
# missing. docs/dependencies.md says why each is here. Only what the work stands on comes from Homebrew; each
# gate's own tool (gitleaks, actionlint, zizmor) is a pinned download checked at every use
# (pwsh eng/tools.ps1 -Name gitleaks,actionlint,zizmor), never an entry here.

# runs every script in eng/. It depends on Homebrew's dotnet formula, which links /opt/homebrew/bin/dotnet ahead of
# the cask's and sees only its own SDK: run `brew unlink dotnet` after `brew bundle` (pwsh does not need the link;
# eng/mac.ps1 says when it is back). The owner kept this formula on 2026-12-21; Homebrew has no PowerShell cask.
brew "powershell"
# the loader's cross-build and libFuzzer: LLVM publishes no macOS build, so Homebrew's is used. Only its version in
# native/LOADER.lock is sure to build the release loader (eng/native.ps1 compares); another one may give a developer
# build, which is fine: CI and the release build the shipped loader with the locked LLVM. llvm brings z3 as a dependency
brew "llvm"
brew "lld"
# pull requests; Homebrew's bottle check (HOMEBREW_VERIFY_ATTESTATIONS=1) uses it too
brew "gh"

# the .NET SDK by its major, never the unversioned cask: global.json pins the exact version (rollForward off)
cask "dotnet-sdk@10"

# Not here, on purpose:
#   cmake           CI's msvc-compiles job only, from GitHub's Windows image
#   vhs (+ ffmpeg)  a screenshot session only: brew install vhs, pwsh eng/screens.ps1, brew uninstall vhs ffmpeg
