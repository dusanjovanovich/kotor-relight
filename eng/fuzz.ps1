#!/usr/bin/env pwsh
# Fuzzes the loader's portable parts that read data Relight did not write, with libFuzzer, for a
# fixed time per target (native/fuzz/*.c, one program each):
#   cfg      rl_cfg_parse: the result is always one the loader may act on
#   ini      rl_ini_size: never reads outside swkotor.ini's bytes
#   imports  rl_find_import: never reads outside the image, a slot it finds lies inside it
#   guard    the crash guard: the log read in pieces, as the loader does, says what it says whole
# Each runs with the address and undefined-behaviour checkers, every report fatal. Seeds come from
# tests/contract/cfg and a few lines written here; what the fuzzer learns and anything it finds go
# to artifacts/fuzz/<target>/ (crash-* files: run the target's program on one to see it again).
# This runs on the build machine (arm64 macOS): it says nothing about the 32-bit build in itself,
# only about the C, which is the same. Needs Homebrew's LLVM (Apple's compiler has no libFuzzer);
# without it the step says SKIPPED and why.
#   pwsh eng/fuzz.ps1 [-Seconds 25] [-Target cfg,guard]
param([int]$Seconds = 25, [string[]]$Target = @('cfg', 'ini', 'imports', 'guard'))
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot

$clang = @($env:RELIGHT_FUZZ_CLANG, '/opt/homebrew/opt/llvm/bin/clang', '/usr/local/opt/llvm/bin/clang') | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if ($IsWindows) { Write-Output 'fuzz: SKIPPED (runs on the macOS build machine only)'; exit 0 }
if (-not $clang) { Write-Output 'fuzz: SKIPPED (no Homebrew LLVM clang with libFuzzer; install with: brew install llvm)'; exit 0 }
$resourceDir = (& $clang -print-resource-dir).Trim()
$fuzzLib = Get-ChildItem -Recurse -Path (Join-Path $resourceDir 'lib') -Filter 'libclang_rt.fuzzer_osx.a' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $fuzzLib) { Write-Output "fuzz: SKIPPED ($clang has no libFuzzer runtime)"; exit 0 }

$loader = Join-Path $RepoRoot 'native/loader'
$sources = @{
    cfg     = @("$loader/cfg.c")
    ini     = @("$loader/cfg.c")
    imports = @("$loader/imports.c")
    guard   = @("$loader/guard.c")
}
$sdk = if (Get-Command xcrun -ErrorAction SilentlyContinue) { (xcrun --show-sdk-path).Trim() } else { $null }
$out = Join-Path $RepoRoot 'artifacts/fuzz'
New-Item -ItemType Directory -Force "$out/bin" | Out-Null

# Seeds: what each reader really meets.
function Seed { param([string]$Name, [string]$File, [string]$Text) $dir = "$out/seeds/$Name"; New-Item -ItemType Directory -Force $dir | Out-Null; [IO.File]::WriteAllText("$dir/$File", $Text) }
New-Item -ItemType Directory -Force "$out/seeds/cfg" | Out-Null
Copy-Item (Join-Path $RepoRoot 'tests/contract/cfg/*.cfg') "$out/seeds/cfg" -Force
Seed 'ini' 'plain.ini' "[Graphics Options]`r`nWidth=1920`r`nHeight=1200`r`n[Sound Options]`r`nWidth=5`r`n"
Seed 'ini' 'spaces.ini' "`u{FEFF}[ graphics options ]`nwidth = 3840`nHEIGHT`t=`t2160  `n"
Seed 'imports' 'base.bin' "`u{1}"
Seed 'guard' 'healthy.log' ("`u{0}`u{0}relight-loader 5 strikes=1 ui=on`r`napplying`r`napplying ui`r`nui applied s=2`r`nhealthy`r`nexit`r`n")
Seed 'guard' 'died.log' ("`u{40}`u{1d}relight-loader 5 strikes=0 ui=off`r`nk1dc loaded`r`napplying`r`nmemfix applied 4/4`r`n")
Seed 'guard' 'quick-exit.log' ("`u{0}`u{0}relight-loader 6 strikes=0 ui=on`r`napplying t=31`r`ngate reached`r`ndone`r`n`r`nexit t=3412`r`n")
Seed 'guard' 'relaunch.log' ("`u{0}`u{0}relight-loader 6 strikes=1 ui=on`r`napplying t=40`r`nk1dc loaded`r`n`r`nexit t=600`r`n")
Seed 'guard' 'gate-quick.log' ("`u{0}`u{0}relight-loader 6 strikes=0 ui=on`r`ngate reached`r`napplying t=31`r`ngate missed`r`ngate reached`r`napplying t=40`r`nexit t=900`r`ngate reached`r`n")
Seed 'guard' 'timed.log' ("`u{20}`u{8}relight-loader 6 strikes=1 ui=on`r`napplying t=4294967290`r`nhealthy`r`nexit t=0000020031`r`n")
# The guard's contract cases (tests/contract/guard), each behind two bytes that pick the buffer and the reads.
foreach ($case in Get-ChildItem (Join-Path $RepoRoot 'tests/contract/guard/*.log')) {
    New-Item -ItemType Directory -Force "$out/seeds/guard" | Out-Null
    [IO.File]::WriteAllBytes("$out/seeds/guard/contract-$($case.Name)", [byte[]](0, 0) + [IO.File]::ReadAllBytes($case.FullName))
}

$failed = @()
foreach ($name in $Target) {
    if (-not $sources.ContainsKey($name)) { throw "fuzz: no target called '$name' (targets: $($sources.Keys -join ', '))" }
    $bin = "$out/bin/fuzz_$name"
    $flags = @('-std=c11', '-g', '-O1', '-fno-omit-frame-pointer', '-fsanitize=fuzzer,address,undefined', '-fno-sanitize-recover=all', '-Wall', '-Wextra', '-Werror')
    if ($sdk) { $flags += @('-isysroot', $sdk) }
    & $clang @flags (Join-Path $RepoRoot "native/fuzz/fuzz_$name.c") @($sources[$name]) -o $bin
    if ($LASTEXITCODE -ne 0) { throw "fuzz: building $name failed" }
    $work = "$out/$name"
    New-Item -ItemType Directory -Force "$work/corpus" | Out-Null
    $log = "$work/run.log"
    & $bin "-max_total_time=$Seconds" '-max_len=8192' '-timeout=10' '-print_final_stats=1' "-artifact_prefix=$work/" "$work/corpus" "$out/seeds/$name" *> $log
    $code = $LASTEXITCODE
    $stats = (Get-Content $log | Select-String -Pattern 'stat::number_of_executed_units|stat::peak_rss_mb' | ForEach-Object { $_.Line.Trim() }) -join ', '
    if ($code -ne 0) {
        $failed += $name
        Write-Output "fuzz: $name FOUND A PROBLEM (exit $code); input and report in $work"
        Get-Content $log | Select-String -Pattern 'ERROR|SUMMARY|runtime error|deadly signal|Test unit written' | Select-Object -First 8 | ForEach-Object { Write-Output "  $($_.Line)" }
    } else {
        Write-Output "fuzz: $name ran $Seconds s, nothing found ($stats)"
    }
}
if ($failed) { Write-Output "fuzz: FAILED ($($failed -join ', '))"; exit 1 }
Write-Output "fuzz: passed ($($Target -join ', '), $Seconds s each)"
exit 0
