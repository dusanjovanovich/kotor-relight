#!/usr/bin/env pwsh
# Builds the native toolchain proof for 32-bit Windows with clang + lld-link (no Windows SDK, no C
# runtime), then inspects the results. On a machine without LLVM it says so and succeeds: CI's
# Windows job builds the same sources with Microsoft's compiler.
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
foreach ($prefix in '/opt/homebrew/opt/llvm/bin', '/opt/homebrew/opt/lld/bin', '/usr/local/opt/llvm/bin', '/usr/local/opt/lld/bin') {
    if (Test-Path $prefix) { $env:PATH = "$prefix$([IO.Path]::PathSeparator)$env:PATH" }
}
$tools = 'clang', 'lld-link', 'llvm-dlltool', 'llvm-readobj'
$missing = $tools | Where-Object { -not (Get-Command $_ -ErrorAction SilentlyContinue) }
if ($missing) { Write-Output "native: skipped (not installed: $($missing -join ', ')). Install with: brew install llvm lld"; exit 0 }

$out = Join-Path $RepoRoot 'native/build/x86-clang'
Remove-Item -Recurse -Force $out -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $out | Out-Null
$src = Join-Path $RepoRoot 'native/proof'
$cflags = '--target=i686-pc-windows-msvc', '-ffreestanding', '-fno-stack-protector', '-O2', '-Wall', '-Wextra', '-Werror', '-c'

function Run { param([string]$Tool, [string[]]$Arguments) & $Tool @Arguments; if ($LASTEXITCODE -ne 0) { throw "$Tool failed ($LASTEXITCODE)" } }

Run llvm-dlltool @('-m', 'i386', '-k', '-d', "$src/kernel32.def", '-l', "$out/kernel32.lib")
Run clang ($cflags + @("$src/hello_proxy.c", '-o', "$out/hello_proxy.obj"))
Run clang ($cflags + @("$src/fakegame.c", '-o', "$out/fakegame.obj"))
Run lld-link @('/nologo', '/machine:x86', '/dll', '/nodefaultlib', '/entry:DllEntry', '/Brepro', "/def:$src/hello_proxy.def", "/out:$out/hello-proxy.dll", "/implib:$out/hello-proxy.lib", "$out/hello_proxy.obj", "$out/kernel32.lib")
Run lld-link @('/nologo', '/machine:x86', '/nodefaultlib', '/entry:Entry', '/subsystem:console', '/Brepro', "/out:$out/fakegame.exe", "$out/fakegame.obj", "$out/hello-proxy.lib", "$out/kernel32.lib")

# Inspect: both must be 32-bit x86 Windows files with exactly the imports and exports we wrote.
$dll = (llvm-readobj --file-headers --coff-exports "$out/hello-proxy.dll") -join "`n"
$exe = (llvm-readobj --file-headers --coff-imports "$out/fakegame.exe") -join "`n"
$checks = [ordered]@{
    'dll is 32-bit x86'             = $dll -match 'IMAGE_FILE_MACHINE_I386'
    'dll exports RelightProofAnswer' = $dll -match 'Name: RelightProofAnswer'
    'dll forwards RelightProofTick'  = $dll -match 'ForwardedTo: kernel32\.GetTickCount'
    'exe is 32-bit x86'             = $exe -match 'IMAGE_FILE_MACHINE_I386'
    'exe imports hello-proxy.dll'   = $exe -match 'Name: hello-proxy\.dll'
    'exe imports only two DLLs'     = ([regex]::Matches($exe, '(?m)^Import \{')).Count -eq 2
}
$failed = $checks.GetEnumerator() | Where-Object { -not $_.Value }
$checks.GetEnumerator() | ForEach-Object { Write-Output ("  {0} {1}" -f $(if ($_.Value) { 'ok  ' } else { 'FAIL' }), $_.Key) }
if ($failed) { Write-Output $dll; Write-Output $exe; exit 1 }
Write-Output "native: built and inspected in native/build/x86-clang"
exit 0
