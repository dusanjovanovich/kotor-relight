#!/usr/bin/env pwsh
# Fuzzes the loader's portable parts that read data Relight did not write, with libFuzzer, for a
# fixed time per target (native/fuzz/*.c, one program each):
#   cfg      rl_cfg_parse: the result is always one the loader may act on
#   ini      rl_ini_size: never reads outside swkotor.ini's bytes
#   imports  rl_find_import: never reads outside the image, a slot it finds lies inside it; with pages
#            of the image unreadable (as the loader asks about the game's own) none of them is read;
#            the game's headers never give a code section outside the image
#   guard    the crash guard: the log read in pieces by the loader's own loop says what it says whole;
#            and the copy of the log of a start that died (loader 13) is its first bytes, up to the limit
#   ui       the hooks on the game's thread (HUD pinning and layout names) over a
#            pretend memory with a moving unreadable window: no access that was not asked about, no
#            control with a negative size, every note's name ends in a zero byte
#   glwrap   the Intel workaround's wrappers: the text's byte at [len] is never read, the driver gets
#            a copy that ends exactly there, every block is given back
#   savefix  the save fix's handler over a pretend heap with a moving unreadable window, and the
#            count of callers over code with unreadable pages
# Each runs with the address and undefined-behaviour checkers, every report fatal. Seeds come from
# tests/contract/cfg and a few lines written here; what the fuzzer learns and anything it finds go
# to artifacts/fuzz/<target>/ (crash-* files: run the target's program on one to see it again).
# This runs on 64-bit hosts (the arm64 Mac; x86-64 Linux in CI's native-host job): it says nothing about the 32-bit
# build in itself, only about the C, which is the same. Needs an LLVM clang with libFuzzer (Homebrew's on the Mac, or
# RELIGHT_FUZZ_CLANG; Apple's compiler has none); without it the step says SKIPPED and why, or fails with
# RELIGHT_REQUIRE_FUZZ=1.
#   pwsh eng/fuzz.ps1 [-Seconds 25] [-Target cfg,guard]
param([int]$Seconds = 25, [string[]]$Target = @('cfg', 'ini', 'imports', 'guard', 'ui', 'glwrap', 'savefix'))
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
# "pwsh -File eng/fuzz.ps1 -Target cfg,guard" passes one string: split it as the comment above promises.
$Target = @($Target | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($Target.Count -eq 0) { Write-Output 'fuzz: FAILED, because no target was given (-Target cfg,guard, or leave it out for all).'; exit 1 }

# RELIGHT_REQUIRE_FUZZ=1 (CI's Linux job): a skip is a failure. RELIGHT_FUZZ_CLANG names the clang (Linux: clang-18).
$requireFuzz = $env:RELIGHT_REQUIRE_FUZZ -eq '1'
function Skip([string]$Why) {
    if ($requireFuzz) { Write-Output "fuzz: FAILED, because this run must fuzz (RELIGHT_REQUIRE_FUZZ=1): $Why"; exit 1 }
    Write-Output "fuzz: SKIPPED ($Why)"; exit 0
}
$clang = @($env:RELIGHT_FUZZ_CLANG, '/opt/homebrew/opt/llvm/bin/clang', '/usr/local/opt/llvm/bin/clang') | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if ($IsWindows) { Skip 'runs on the Mac and in CI''s Linux job only' }
if (-not $clang) { Skip 'no LLVM clang with libFuzzer; install with: brew install llvm' }
$resourceDir = (& $clang -print-resource-dir).Trim()
# macOS: libclang_rt.fuzzer_osx.a; Linux: libclang_rt.fuzzer-x86_64.a or <triple>/libclang_rt.fuzzer.a.
$fuzzLib = Get-ChildItem -Recurse -Path (Join-Path $resourceDir 'lib') -Filter 'libclang_rt.fuzzer*.a' -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^libclang_rt\.fuzzer(_osx|-x86_64|-aarch64)?\.a$' } | Select-Object -First 1
if (-not $fuzzLib) { Skip "$clang has no libFuzzer runtime" }

$loader = Join-Path $RepoRoot 'native/loader'
$sources = @{
    cfg     = @("$loader/cfg.c")
    ini     = @("$loader/cfg.c")
    imports = @("$loader/imports.c")
    guard   = @("$loader/guard.c")
    ui      = @("$loader/ui.c")
    glwrap  = @("$loader/glwrap.c", "$loader/imports.c", "$loader/patches.c", "$loader/cfg.c")
    savefix = @("$loader/savefix.c")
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
Seed 'guard' 'loader13.log' ("`u{30}`u{5}relight-loader 13 strikes=0 ui=on`r`napplying t=31`r`nk1dc loaded`r`nk1dc t=412`r`ngate reached`r`ngate t=1460`r`ndone`r`nalive t=5031`r`nalive t=10047`r`n")
Seed 'guard' 'timed.log' ("`u{20}`u{8}relight-loader 6 strikes=1 ui=on`r`napplying t=4294967290`r`nhealthy`r`nexit t=0000020031`r`n")
# The game-thread handlers: a few starts each (the first bytes are switches, see each target's header).
function SeedBytes { param([string]$Name, [string]$File, [byte[]]$Bytes) $dir = "$out/seeds/$Name"; New-Item -ItemType Directory -Force $dir | Out-Null; [IO.File]::WriteAllBytes("$dir/$File", $Bytes) }
SeedBytes 'ui' 'hud.bin' ([byte[]](1, 3, 6, 0, 0, 0x20, 0, 0, 0, 0, 0, 0, 0, 0, 0))
SeedBytes 'ui' 'hud-part.bin' ([byte[]](1, 3, 40, 0x82, 2, 0x31, 0x40, 0x10, 8, 0, 0, 0, 0, 1, 0, 0x10, 4, 1, 0, 2))
SeedBytes 'ui' 'not-hud.bin' ([byte[]](3, 2, 12, 0, 0, 0x30, 0, 0, 0, 0, 0, 0, 0, 3, 2, 3))
SeedBytes 'ui' 'ring-full.bin' ([byte[]](@(1, 3, 6, 0, 0, 0xF0, 0, 0, 0, 0, 0, 0) + @(0x81) * 15 + @(0)))
SeedBytes 'glwrap' 'fragment.bin' ([byte[]](@(7, 0, 0, 0) + [Text.Encoding]::ASCII.GetBytes('!!ARBfp1.0 MOV result.color, fragment.color; END')))
SeedBytes 'glwrap' 'export-nested.bin' ([byte[]](@(22, 0, 0, 0) + [Text.Encoding]::ASCII.GetBytes('!!ARBfp1.0 END')))
SeedBytes 'glwrap' 'vertex.bin' ([byte[]](1, 0, 0, 0, 65, 66))
SeedBytes 'glwrap' 'edge-32767.bin' ([byte[]](7, 0x83, 0, 0, 65))
SeedBytes 'glwrap' 'edge-32768-nomem.bin' ([byte[]](15, 0x80 + 4, 0, 0, 65))
SeedBytes 'savefix' 'observe.bin' ([byte[]](0, 4, 1, 0x00, 0x01, 0, 0, 1, 1, 0x00, 0x02, 0, 0, 1, 1, 0x00, 0x01, 0, 0, 90))
SeedBytes 'savefix' 'on.bin' ([byte[]](6, 4, 1, 0x00, 0x01, 0, 0, 1, 1, 0x00, 0x02, 0, 0, 1, 9, 0x08, 0x01, 0x00, 0x02, 16))
SeedBytes 'savefix' 'not-free.bin' ([byte[]](2, 8, 1, 0x00, 0x01, 0, 0, 1, 1, 0x00, 0x02, 0, 0, 1))
SeedBytes 'savefix' 'callers.bin' ([byte[]](1, 0, 0, 0, 0xFF, 0x2F, 0xE8, 1, 0, 0, 0, 0x90, 0x90, 0xE8, 3))
SeedBytes 'savefix' 'callers-unreadable.bin' ([byte[]](5, 0, 0, 0, 0xFF, 0x2F, 0x90, 0xE8, 1, 0, 0, 0, 0x90))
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
