#!/usr/bin/env pwsh
# Builds and checks the native side:
#   1. unit tests of the loader's portable parts and of its log writer, on this machine;
#   2. the loader (binkw32.dll) for 32-bit Windows with clang + lld-link, no Windows SDK, no C runtime;
#   3. a stand-in game, video library and graphics fix for testing the loader (eng/loader-run.ps1);
#   4. inspection: exactly the exports and imports we wrote, its version information, and nothing else.
# The finished loader is copied to artifacts/payload/, where the .NET build picks it up.
# On a machine without LLVM steps 2-4 are skipped with a message, and the tool is then a
# developer build that cannot install anything.
#   pwsh eng/native.ps1               build, inspect, compare with native/LOADER.lock
#   pwsh eng/native.ps1 -UpdateLock   the loader was changed on purpose: record its new fingerprint
#   $env:RELIGHT_LLVM_BIN = 'dir'     where clang, lld-link and the llvm tools are
#   pwsh eng/native.ps1 -HostOnly     step 1 only (CI's Linux job, native-host)
#   $env:RELIGHT_REQUIRE_NATIVE = '1' no skipping: a missing tool or a loader that is not the lock's fails (CI, releases)
#   $env:RELIGHT_HOST_CC = 'clang-18' the C compiler for step 1 (default cc; it must be clang: -fdeclspec)
param([switch]$UpdateLock, [switch]$HostOnly)
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
$required = $env:RELIGHT_REQUIRE_NATIVE -eq '1'
# Whatever happens below, an old loader must never be left where the .NET build would pick it up.
Remove-Item -Recurse -Force (Join-Path $RepoRoot 'artifacts/payload') -ErrorAction SilentlyContinue
foreach ($prefix in '/opt/homebrew/opt/llvm/bin', '/opt/homebrew/opt/lld/bin', '/usr/local/opt/llvm/bin', '/usr/local/opt/lld/bin') {
    if (Test-Path $prefix) { $env:PATH = "$prefix$([IO.Path]::PathSeparator)$env:PATH" }
}
# Last, so it goes in front of Homebrew's: the folder named on purpose wins (finding H-B6).
if ($env:RELIGHT_LLVM_BIN) { $env:PATH = "$env:RELIGHT_LLVM_BIN$([IO.Path]::PathSeparator)$env:PATH" }
function Run { param([string]$Tool, [string[]]$Arguments) & $Tool @Arguments; if ($LASTEXITCODE -ne 0) { throw "$Tool failed ($LASTEXITCODE)" } }
function Sha { param([string]$Path) (Get-FileHash $Path -Algorithm SHA256).Hash }

$loader = Join-Path $RepoRoot 'native/loader'
$testgame = Join-Path $RepoRoot 'native/testgame'
$pinned = Join-Path $RepoRoot 'third_party/k1dc/k1-modern-driver-compatibility.asi'
# The loader's units besides loader.c (and diag.c, which only the diagnostic build has).
$units = 'sha256', 'cfg', 'patches', 'imports', 'guard', 'ui', 'crt', 'log', 'gate', 'apply', 'interface', 'save', 'savefix', 'glwrap', 'k1dc'

# 0. The file lists are written twice, here and in native/CMakeLists.txt (Microsoft's compiler, in
#    CI): a C file in native/loader that either leaves out would go unbuilt there (finding H-B4).
$onDisk = @(Get-ChildItem "$loader/*.c" | ForEach-Object BaseName | Sort-Object)
$here = @(($units + 'loader', 'diag') | Sort-Object)
$cmake = @([regex]::Matches((Get-Content (Join-Path $RepoRoot 'native/CMakeLists.txt') -Raw), 'loader/(\w+)\.c\b') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
if (Compare-Object $onDisk $here) { Write-Output "native: FAILED, native/loader has $($onDisk -join ', ') but eng/native.ps1 builds $($here -join ', ')"; exit 1 }
if (Compare-Object $onDisk $cmake) { Write-Output "native: FAILED, native/loader has $($onDisk -join ', ') but native/CMakeLists.txt builds $($cmake -join ', ')"; exit 1 }

# 1. Unit tests on the build machine (address and undefined-behaviour checks on). Any report of
#    either stops the run with a failing exit code: by default the undefined-behaviour checker only
#    prints and carries on, which a gate never notices (finding H-T2).
$hostCc = if ($env:RELIGHT_HOST_CC) { $env:RELIGHT_HOST_CC } else { 'cc' }
$hostRan = -not $IsWindows -and [bool](Get-Command $hostCc -ErrorAction SilentlyContinue)
if ($hostRan) {
    $hostOut = Join-Path $RepoRoot 'native/build/host'
    New-Item -ItemType Directory -Force $hostOut | Out-Null
    Run $hostCc @('-std=c11', '-Wall', '-Wextra', '-Werror', '-O1', '-g', '-fno-omit-frame-pointer', '-fsanitize=address,undefined', '-fno-sanitize-recover=all',
        "$loader/sha256.c", "$loader/cfg.c", "$loader/patches.c", "$loader/imports.c", "$loader/guard.c", "$loader/ui.c", "$loader/savefix.c", "$loader/glwrap.c", "$RepoRoot/native/tests/host_tests.c", '-o', "$hostOut/host_tests")
    Run "$hostOut/host_tests" @($pinned, (Join-Path $RepoRoot 'tests/contract/cfg'))
    # The log writer (log.c) is one of the loader's Windows files. It is compiled here as it is, against a
    # pretend WriteFile, for its size budget (finding H-T27): __declspec and __stdcall mean nothing on
    # this machine and are let through.
    Run $hostCc @('-std=c11', '-Wall', '-Wextra', '-Werror', '-fdeclspec', '-Wno-ignored-attributes', '-O1', '-g', '-fno-omit-frame-pointer', '-fsanitize=address,undefined', '-fno-sanitize-recover=all',
        "$loader/log.c", "$RepoRoot/native/tests/host_log_tests.c", '-o', "$hostOut/host_log_tests")
    Run "$hostOut/host_log_tests" @()
    # The same file as the test loaders compile it (RELIGHT_TEST_PIN): their log fault, run with each
    # fault file there and with neither (the fault is asked about once per process).
    Run $hostCc @('-std=c11', '-Wall', '-Wextra', '-Werror', '-fdeclspec', '-Wno-ignored-attributes', '-O1', '-g', '-fno-omit-frame-pointer', '-fsanitize=address,undefined', '-fno-sanitize-recover=all', '-DRELIGHT_TEST_PIN',
        "$loader/log.c", "$RepoRoot/native/tests/host_log_fault_tests.c", '-o', "$hostOut/host_log_fault_tests")
    Run "$hostOut/host_log_fault_tests" @('present')
    Run "$hostOut/host_log_fault_tests" @('first')
    Run "$hostOut/host_log_fault_tests" @('absent')
} else {
    Write-Output "native: host tests $(if ($IsWindows) { 'are not run on Windows (CI runs them in its Linux job, native-host, and the local verify on the Mac)' } else { "SKIPPED (no C compiler '$hostCc')" })"
    if ($required -and -not $IsWindows) { Write-Output 'native: FAILED, because this run must run the host tests (RELIGHT_REQUIRE_NATIVE=1).'; exit 1 }
}
if ($HostOnly) {
    if ($IsWindows) { Write-Output 'native: -HostOnly has nothing to run on Windows.'; exit 1 }
    # Never "passed" after a skip: this line used to follow the SKIPPED one (native review of 1.3.0).
    if ($hostRan) { Write-Output "native: host tests passed ($hostCc)" }
    exit 0
}

$tools = 'clang', 'lld-link', 'llvm-dlltool', 'llvm-readobj', 'llvm-objdump', 'llvm-rc'
$missing = $tools | Where-Object { -not (Get-Command $_ -ErrorAction SilentlyContinue) }
if ($missing) {
    Write-Output "native: cross-build SKIPPED (not installed: $($missing -join ', ')). Install with: brew install llvm lld"
    if ($required) { Write-Output 'native: FAILED, because this run must build the loader (RELIGHT_REQUIRE_NATIVE=1).'; exit 1 }
    exit 0
}

$out = Join-Path $RepoRoot 'native/build/x86-clang'
Remove-Item -Recurse -Force $out -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $out | Out-Null
# No SSE, MMX or x87 code of our own: parts of the loader run in the middle of the game's functions.
$cflags = '--target=i686-pc-windows-msvc', '-ffreestanding', '-fno-stack-protector', '-mno-sse', '-mno-mmx', '-msoft-float', '-O2', '-Wall', '-Wextra', '-Werror', '-c'
$dll = '/nologo', '/machine:x86', '/dll', '/nodefaultlib', '/entry:DllEntry', '/Brepro', '/nxcompat'

function Compile { param([string]$Source, [string]$Object, [string[]]$Extra = @()) Run clang ($cflags + $Extra + @($Source, '-o', "$out/$Object")) }
# -Swap puts a test build of a unit in its place (e.g. @{ 'log.obj' = 'log-test.obj' }). The order of
# the objects is the shipped loader's, whatever is swapped: it shapes the file (native/LOADER.lock).
function LinkLoader { param([string]$Name, [string]$LoaderObject, [string[]]$More = @(), [hashtable]$Swap = @{})
    New-Item -ItemType Directory -Force (Split-Path "$out/$Name") | Out-Null
    $order = 'log', 'gate', 'apply', 'interface', 'save', 'savefix', 'glwrap', 'k1dc', 'sha256', 'cfg', 'patches', 'imports', 'guard', 'ui', 'crt'
    foreach ($key in $Swap.Keys) { if ($key -notin @($order | ForEach-Object { "$_.obj" })) { throw "LinkLoader: $key is not one of the loader's units" } }
    $objects = $order | ForEach-Object {
        $object = "$_.obj"; if ($Swap.ContainsKey($object)) { "$out/$($Swap[$object])" } else { "$out/$object" } }
    Run lld-link ($dll + @('/dynamicbase', "/def:$loader/proxy.def", "/out:$out/$Name", "$out/$LoaderObject") + $objects + @("$out/kernel32.lib", "$out/version.res") + $More)
}

# 2. The loader.
Run llvm-dlltool @('-m', 'i386', '-k', '-d', "$loader/kernel32.def", '-l', "$out/kernel32.lib")
foreach ($unit in $units) { Compile "$loader/$unit.c" "$unit.obj" }
# The version information Windows shows for the file (native/loader/version.rc): fixed text, no date,
# so the loader still links the same twice. Linked into every loader built here. ("--": llvm-rc
# would read a path that starts with a slash as an option.)
Run llvm-rc @('-no-preprocess', '-fo', "$out/version.res", '--', "$loader/version.rc")
Compile "$loader/loader.c" 'loader.obj'
LinkLoader 'binkw32.dll' 'loader.obj'
$first = Sha "$out/binkw32.dll"
LinkLoader 'again/binkw32.dll' 'loader.obj'

# 3. The stand-ins. The test loader is the same source, pinned to the stand-in fix instead of Synchro's.
Compile "$testgame/fakeasi.c" 'fakeasi.obj'
Run lld-link ($dll + @("/out:$out/fakeasi.dll", "$out/fakeasi.obj", "$out/kernel32.lib"))
$fakePin = (Sha "$out/fakeasi.dll") -replace '(..)', '0x$1, '
Set-Content "$out/test_pin.h" "static const unsigned char rl_k1dc_sha256[32] = { $fakePin };"
Compile "$loader/loader.c" 'loader-test.obj' @('-DRELIGHT_TEST_PIN', "-I$out")
# The test loaders' log also has a fault to switch on (a file relight\test-log-fault): the scenario
# for the second log_broken question (CR-LOW 2). Not in the shipped loader (a check below).
Compile "$loader/log.c" 'log-test.obj' @('-DRELIGHT_TEST_PIN')
LinkLoader 'binkw32-test.dll' 'loader-test.obj' -Swap @{ 'log.obj' = 'log-test.obj' }
# The same test loader without the workaround for Intel's driver: the stand-in scenario that must
# fail without it (eng/loader-run.ps1, "glbug") proves the stand-in can tell the difference.
Compile "$loader/k1dc.c" 'k1dc-nowrap.obj' @('-DRELIGHT_TEST_NO_GLWRAP')
LinkLoader 'binkw32-test-nowrap.dll' 'loader-test.obj' -Swap @{ 'log.obj' = 'log-test.obj'; 'k1dc.obj' = 'k1dc-nowrap.obj' }
# The same test loader where putting an import slot's page back fails (native/testgame/failprotect.c):
# apply.c compiled again with its VirtualProtect renamed to the stand-in's; native/loader is unchanged.
Compile "$loader/apply.c" 'apply-failprotect.obj' @('-DVirtualProtect=rl_test_VirtualProtect')
Compile "$testgame/failprotect.c" 'failprotect.obj'
LinkLoader 'binkw32-test-failprotect.dll' 'loader-test.obj' @("$out/failprotect.obj") -Swap @{ 'log.obj' = 'log-test.obj'; 'apply.obj' = 'apply-failprotect.obj' }
# Two more from the same stand-in, compiled with a mode (native/testgame/failprotect.c): a piece of game code
# whose protection cannot be put back after a patch (RL_FAIL_CODE), and a write that fails at the third crash
# guard, so the two before it are put back (RL_FAIL_WRITE).
Compile "$testgame/failprotect.c" 'failcode.obj' @('-DRL_FAIL_CODE')
LinkLoader 'binkw32-test-failcode.dll' 'loader-test.obj' @("$out/failcode.obj") -Swap @{ 'log.obj' = 'log-test.obj'; 'apply.obj' = 'apply-failprotect.obj' }
Compile "$testgame/failprotect.c" 'failwrite.obj' @('-DRL_FAIL_WRITE')
LinkLoader 'binkw32-test-failwrite.dll' 'loader-test.obj' @("$out/failwrite.obj") -Swap @{ 'log.obj' = 'log-test.obj'; 'apply.obj' = 'apply-failprotect.obj' }
# The same test loader where the game's headers read as "no access" (native/testgame/noheaders.c): apply.c
# compiled again with its VirtualQuery renamed to the stand-in's. The page itself is never changed.
Compile "$loader/apply.c" 'apply-noheaders.obj' @('-DVirtualQuery=rl_test_VirtualQuery')
Compile "$testgame/noheaders.c" 'noheaders.obj'
LinkLoader 'binkw32-test-noheaders.dll' 'loader-test.obj' @("$out/noheaders.obj") -Swap @{ 'log.obj' = 'log-test.obj'; 'apply.obj' = 'apply-noheaders.obj' }
# The diagnostic variant (native/diag/README.md): the same source with one extra step. Never shipped inside relight.exe.
Compile "$loader/loader.c" 'loader-diag.obj' @('-DRELIGHT_DIAG')
Compile "$loader/diag.c" 'diag.obj' @('-DRELIGHT_DIAG')
LinkLoader 'diag/binkw32.dll' 'loader-diag.obj' @("$out/diag.obj")
# The stand-in GL driver for the workaround for Intel's driver: it reads programs like Intel's.
Compile "$testgame/fakegl.c" 'fakegl.obj'
Run lld-link ($dll + @("/def:$testgame/fakegl.def", "/out:$out/fakegl.dll", "$out/fakegl.obj"))
Compile "$testgame/fakebink.c" 'fakebink.obj'
Run lld-link ($dll + @("/def:$testgame/fakebink.def", "/out:$out/relight_bink.dll", "$out/fakebink.obj"))
Run llvm-dlltool @('-m', 'i386', '-d', "$testgame/binkw32-import.def", '-l', "$out/binkw32-import.lib")
Compile "$testgame/fakegame.c" 'fakegame.obj'
Run lld-link @('/nologo', '/machine:x86', '/nodefaultlib', '/entry:Entry', '/subsystem:console', '/Brepro', '/fixed', '/base:0x400000', '/section:.game,ERW', '/section:.bind,ER',
    "/out:$out/fakegame.exe", "$out/fakegame.obj", "$out/patches.obj", "$out/cfg.obj", "$out/crt.obj", "$out/binkw32-import.lib", "$out/kernel32.lib")

# 4. Inspect.
$headers = (llvm-readobj --file-headers "$out/binkw32.dll") -join "`n"
$imports = (llvm-readobj --coff-imports "$out/binkw32.dll") -join "`n"
$exports = (llvm-readobj --coff-exports "$out/binkw32.dll") -join "`n"
$game = (llvm-readobj --file-headers --sections --coff-imports "$out/fakegame.exe") -join "`n"
# The version resource: one RT_VERSION (type 16) entry, US English, in the shipped loader and in the
# test and diagnostic loaders; its numbers are the loader's format number (loader.h), nothing else.
function HasVersion { param([string]$File) $r = (llvm-readobj --coff-resources $File) -join "`n"; $LASTEXITCODE -eq 0 -and $r -match 'Total Number of Resources: 1\b' -and $r -match 'Type: VERSIONINFO \(ID 16\)' -and $r -match 'Language: \(ID 1033\)' }
$format = if ((Get-Content "$loader/loader.h" -Raw) -match '#define RELIGHT_LOADER_VERSION "(\d+)"') { $Matches[1] } else { '?' }
$rc = Get-Content "$loader/version.rc" -Raw
$rcNumbers = $rc -match "(?m)^FILEVERSION $format, 0, 0, 0\r?$" -and $rc -match "(?m)^PRODUCTVERSION $format, 0, 0, 0\r?$" -and $rc.Contains("VALUE `"FileVersion`", `"$format.0.0.0`"") -and $rc.Contains("VALUE `"ProductVersion`", `"$format.0.0.0`"")
function Wide { param([string]$Text) [BitConverter]::ToString([Text.Encoding]::Unicode.GetBytes($Text)) }

$allowed = 'CloseHandle', 'CreateFileW', 'CreateThread', 'FlushInstructionCache', 'GetCurrentProcess', 'GetLastError',
    'GetCurrentThreadId', 'GetModuleFileNameW', 'GetModuleHandleW', 'GetTickCount', 'LoadLibraryW', 'ReadFile', 'SetLastError', 'Sleep', 'VirtualAlloc', 'VirtualFree',
    'VirtualProtect', 'VirtualQuery', 'WriteFile'
$importedDlls = @([regex]::Matches($imports, '(?m)^  Name: (.+)$') | ForEach-Object { $_.Groups[1].Value })
$importedSymbols = @([regex]::Matches($imports, 'Symbol: (\S+)') | ForEach-Object { $_.Groups[1].Value })
# The game's own video library's exports (ordinal name), read from the Steam build's file: the
# loader forwards each with the same ordinal, and the stand-in library exports the same set.
$contract = @(Get-Content (Join-Path $RepoRoot 'tests/contract/binkw32-exports.txt') | Where-Object { $_ -and -not $_.StartsWith('#') })
$wanted = @($contract | ForEach-Object { $ordinal, $name = $_ -split ' '; "$ordinal $name -> relight_bink.$name" })
$got = @([regex]::Matches($exports, 'Ordinal: (\d+)\s+Name: (\S+)\s+ForwardedTo: (\S+)') | ForEach-Object { "$($_.Groups[1].Value) $($_.Groups[2].Value) -> $($_.Groups[3].Value)" })
$exportNames = @([regex]::Matches($exports, '(?m)^\s+Name: (\S+)') | ForEach-Object { $_.Groups[1].Value })
# Every export has an Ordinal: line, named or not: an ordinal-only (NONAME) export has no Name: line, so names alone miss it.
$exportOrdinals = @([regex]::Matches($exports, '(?m)^\s+Ordinal: (\d+)') | ForEach-Object { $_.Groups[1].Value })
$marker = [regex]::Match($exports, 'Ordinal: (\d+)\s+Name: RelightLoader\s+RVA:')
$fakeExports = (llvm-readobj --coff-exports "$out/relight_bink.dll") -join "`n"
$fakeGot = @([regex]::Matches($fakeExports, 'Ordinal: (\d+)\s+Name: (\S+)\s+RVA:') | ForEach-Object { "$($_.Groups[1].Value) $($_.Groups[2].Value)" })
$fakeNames = @([regex]::Matches($fakeExports, '(?m)^\s+Name: (\S+)') | ForEach-Object { $_.Groups[1].Value })
$fakeOrdinals = @([regex]::Matches($fakeExports, '(?m)^\s+Ordinal: (\d+)') | ForEach-Object { $_.Groups[1].Value })
$pinText = [BitConverter]::ToString([Convert]::FromHexString((Sha $pinned))) # bytes as they sit in the file
$dllText = [BitConverter]::ToString([IO.File]::ReadAllBytes("$out/binkw32.dll"))
# The symbols of log.c as the shipped loader links it, and as the test loaders do (their log fault).
function Symbols { param([string]$Object) @([regex]::Matches(((llvm-readobj --symbols $Object) -join "`n"), '(?m)^\s+Name: (\S+)$') | ForEach-Object { $_.Groups[1].Value }) }
$logSymbols = Symbols "$out/log.obj"
$logTestSymbols = Symbols "$out/log-test.obj"
# Where the fake game starts: the entry point must lie in its ".bind" section, as on Steam.
$entry = [Convert]::ToUInt32(([regex]::Match($game, 'AddressOfEntryPoint: (0x[0-9A-Fa-f]+)')).Groups[1].Value, 16)
$sections = @([regex]::Matches($game, 'Name: (\.\w+)[^\n]*\n\s+VirtualSize: (0x[0-9A-Fa-f]+)\n\s+VirtualAddress: (0x[0-9A-Fa-f]+)') | ForEach-Object {
    [pscustomobject]@{ Name = $_.Groups[1].Value; Size = [Convert]::ToUInt32($_.Groups[2].Value, 16); Start = [Convert]::ToUInt32($_.Groups[3].Value, 16) } })
$firstSection = if ($sections.Count -gt 0) { $sections[0].Name } else { '' }
$bind = $sections | Where-Object Name -eq '.bind'
$entryInBind = $bind -and $entry -ge $bind.Start -and $entry -lt ($bind.Start + $bind.Size)
$manifest = Get-Content (Join-Path $RepoRoot 'third_party/k1dc/MANIFEST.json') -Raw | ConvertFrom-Json
# The disassembly the no-SSE check searches: a failed or empty run proves nothing, so it fails the check.
$disassembly = @(llvm-objdump -d "$out/binkw32.dll")
$disassembled = $LASTEXITCODE -eq 0 -and @($disassembly | Where-Object { $_ -cmatch '^\s*[0-9a-f]{8}:\s' }).Count -gt 100
# Instruction lines only: objdump prints an i386 address as 8 lowercase hex digits, a colon and a space.
# Case-sensitive (-cmatch), or the Windows header line "D:\...\binkw32.dll:<TAB>file format coff-i386"
# passes as an address with an "f..." instruction (the first CI run's false alarm).
$fpPattern = '^\s*[0-9a-f]{8}:\s.*(\b(xmm\d|mm\d|st\(\d\))|\tf[a-z0-9]+\b|\temms\b)'
# The pattern's own self-test, every run: it must ignore that header and still catch x87 and SSE.
$fpProbes = [ordered]@{
    "D:\a\x\native\build\x86-clang/binkw32.dll:`tfile format coff-i386" = $false
    "10001000: ff 15 88 dd 00 10            `tcalll`t*0x1000dd88" = $false
    "  10001000: d9 e8                      `tfld1" = $true
    "10001000: 0f 57 c0                     `txorps`t%xmm0, %xmm0" = $true
}
$fpBad = @($fpProbes.GetEnumerator() | Where-Object { ($_.Key -cmatch $fpPattern) -ne $_.Value })
if ($fpBad) { Write-Output 'native: FAILED, the floating-point check''s pattern misreads its probes:'; $fpBad | ForEach-Object { Write-Output "  expected $($_.Value): $($_.Key)" }; exit 1 }
$fpFound = @($disassembly -cmatch $fpPattern)

$checks = [ordered]@{
    'loader is a 32-bit x86 DLL'                         = $headers -match 'IMAGE_FILE_MACHINE_I386' -and $headers -match 'IMAGE_FILE_DLL'
    # A 32-bit module without SafeSEH must say NO_SEH, or its code can serve as an exception handler (C review, M10).
    'loader asks for ASLR and DEP and has no SEH handlers' = $headers -match 'IMAGE_DLL_CHARACTERISTICS_DYNAMIC_BASE' -and $headers -match 'IMAGE_DLL_CHARACTERISTICS_NX_COMPAT' -and $headers -match 'IMAGE_DLL_CHARACTERISTICS_NO_SEH'
    'loader links the same twice (reproducible)'         = $first -eq (Sha "$out/again/binkw32.dll")
    'loader imports kernel32.dll and nothing else'       = $importedDlls.Count -eq 1 -and $importedDlls[0] -eq 'kernel32.dll'
    'loader imports only the listed functions'           = $importedSymbols.Count -gt 0 -and -not ($importedSymbols | Where-Object { $_ -notin $allowed })
    'loader has a version resource (RT_VERSION, US English)' = (HasVersion "$out/binkw32.dll")
    'the version resource says what the file is, in Unicode' = $dllText.Contains((Wide 'Relight loader for Star Wars: Knights of the Old Republic')) -and $dllText.Contains((Wide 'OriginalFilename')) -and $dllText.Contains((Wide 'binkw32.dll')) -and $dllText.Contains((Wide "$format.0.0.0"))
    'the version resource carries the loader''s format number' = $format -ne '?' -and $rcNumbers
    'the test and diagnostic loaders have the version resource too' = (HasVersion "$out/binkw32-test.dll") -and (HasVersion "$out/binkw32-test-nowrap.dll") -and (HasVersion "$out/binkw32-test-failprotect.dll") -and (HasVersion "$out/binkw32-test-failcode.dll") -and (HasVersion "$out/binkw32-test-failwrite.dll") -and (HasVersion "$out/binkw32-test-noheaders.dll") -and (HasVersion "$out/diag/binkw32.dll")
    'loader forwards the 85 exports of the game library, same ordinals' = $wanted.Count -eq 85 -and $got.Count -eq 85 -and -not (Compare-Object $wanted $got -SyncWindow 0)
    'loader exports nothing else but RelightLoader (ordinal 86)' = $exportNames.Count -eq 86 -and $exportOrdinals.Count -eq 86 -and $marker.Success -and $marker.Groups[1].Value -eq '86'
    'stand-in video library exports the same 85 names and ordinals' = $fakeNames.Count -eq 85 -and $fakeOrdinals.Count -eq 85 -and -not (Compare-Object @($contract) $fakeGot -SyncWindow 0)
    'loader carries the pinned fingerprint'              = $dllText.Contains($pinText)
    'pin matches third_party/k1dc/MANIFEST.json'         = (Sha $pinned) -eq $manifest.sha256 -and (Get-Item $pinned).Length -eq $manifest.size
    'no floating-point or SSE instruction in the loader'  = $disassembled -and $fpFound.Count -eq 0
    'the shipped loader has no diagnostic code'          = -not $dllText.Contains([BitConverter]::ToString([Text.Encoding]::ASCII.GetBytes('diag-saveleak')))
    'the diagnostic build is a separate file with it'    = [BitConverter]::ToString([IO.File]::ReadAllBytes("$out/diag/binkw32.dll")).Contains([BitConverter]::ToString([Text.Encoding]::ASCII.GetBytes('relight diagnostic 1')))
    'test loader does not carry the real pin'            = -not [BitConverter]::ToString([IO.File]::ReadAllBytes("$out/binkw32-test.dll")).Contains($pinText)
    # By the objects: the compiler writes the fault file's name as instructions, not as text in the file.
    'the log fault is in the test build of log.c only'   = $logSymbols.Count -gt 5 -and '_log_fault' -notin $logSymbols -and '__imp__CreateFileW@28' -notin $logSymbols -and '_log_fault' -in $logTestSymbols
    'the shipped loader has the Intel driver workaround'  = $dllText.Contains([BitConverter]::ToString([Text.Encoding]::ASCII.GetBytes('k1dc nul guard in'))) -and -not $dllText.Contains([BitConverter]::ToString([Text.Encoding]::ASCII.GetBytes('nul guard off (test build)')))
    'fake game sits at 0x400000'                         = $game -match 'ImageBase: 0x400000'
    'fake game has five sections, one named .bind'       = $game -match 'SectionCount: 5' -and $game -match 'Name: \.bind'
    'fake game image size is 0x4C3000'                   = $game -match 'SizeOfImage: 4993024'
    'fake game arena starts by 0x40A000 (covers 0x40A680)' = $game -match '(?s)Name: \.game .*?VirtualAddress: 0x([0-9A-F]+)' -and [Convert]::ToUInt32($Matches[1], 16) -le 0xA000
    'fake game imports the decorated Bink name'          = $game -match 'Symbol: _BinkGetError@0'
    'fake game imports the calls the start gate watches' = $game -match 'Symbol: GetCommandLineA' -and $game -match 'Symbol: GetVersion'
    'fake game starts in .bind, its code is section one' = $entryInBind -and $firstSection -eq '.text'
    'the fake wrapper in .bind is small (game code not inlined into it)' = $bind -and $bind.Size -lt 0x1000
}
$failed = $checks.GetEnumerator() | Where-Object { -not $_.Value }
$checks.GetEnumerator() | ForEach-Object { Write-Output ("  {0} {1}" -f $(if ($_.Value) { 'ok  ' } else { 'FAIL' }), $_.Key) }
if ($failed) { if ($fpFound) { Write-Output "  floating-point or SSE lines ($($fpFound.Count), first 20):"; Write-Output ($fpFound | Select-Object -First 20) }; Write-Output ($imports -split "`n" | Select-Object -First 40); Write-Output ($exports -split "`n" | Select-Object -First 30); exit 1 }

# A ready-to-run test folder, laid out like an installed game.
$self = Join-Path $RepoRoot 'native/build/selftest'
Remove-Item -Recurse -Force $self -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$self/relight" | Out-Null
Copy-Item "$out/fakegame.exe" $self
Copy-Item "$out/binkw32-test.dll" "$self/binkw32.dll"
Copy-Item "$out/relight_bink.dll" $self
Copy-Item "$out/fakeasi.dll" "$self/relight/k1-modern-driver-compatibility.asi"
Copy-Item "$out/fakegl.dll" $self
Set-Content "$self/relight/relight.cfg" "enabled=1`r`nk1dc=1`r`nmemfix=1`r`n" -NoNewline
Set-Content "$self/swkotor.ini" "[Graphics Options]`r`nWidth=1920`r`nHeight=1200`r`n" -NoNewline

# The loader's identity. A release carries exactly the loader that was reviewed and tested, so its
# fingerprint is written down (native/LOADER.lock) together with the compiler version that
# produces it. A different fingerprint from the same compiler means the source changed: that
# must be a decision (-UpdateLock), never an accident.
$lockFile = Join-Path $RepoRoot 'native/LOADER.lock'
$llvm = if ((clang --version | Select-Object -First 1) -match 'version (\d+\.\d+\.\d+)') { $Matches[1] } else { 'unknown' }
# The linker shapes the file as much as the compiler: both must come from the one LLVM release the
# lock names, or CI could not reproduce it (finding H-B6).
$lld = if ((lld-link --version | Select-Object -First 1) -match 'LLD (\d+\.\d+\.\d+)') { $Matches[1] } else { 'unknown' }
Write-Output "native: clang $llvm ($((Get-Command clang).Source)), lld-link $lld ($((Get-Command lld-link).Source))"
if ($lld -ne $llvm) {
    Write-Output "native: clang is LLVM $llvm but lld-link is $lld; the release loader needs both from one LLVM release."
    if ($UpdateLock) { Write-Output 'native: FAILED, the lock is not updated from a mixed toolchain.'; exit 1 }
    $llvm = "$llvm with lld $lld"
}
if ($UpdateLock) {
    Set-Content $lockFile "sha256=$first`nllvm=$llvm"
    Write-Output "native: native/LOADER.lock updated ($first, LLVM $llvm)"
}
$lock = @{}
if (Test-Path $lockFile) { Get-Content $lockFile | ForEach-Object { if ($_ -match '^(\w+)=(.+)$') { $lock[$Matches[1]] = $Matches[2].Trim() } } }
$official = $lock['sha256'] -eq $first
if (-not $official) {
    if ($lock['llvm'] -eq $llvm) {
        Write-Output "  FAIL the loader is the one in native/LOADER.lock"
        Write-Output "native: built $first, the lock says $($lock['sha256']). If the loader was changed on purpose, run: pwsh eng/native.ps1 -UpdateLock"
        exit 1
    }
    # SKIPPED, not ok: the lock comparison did not happen, and the step must show it (until 2026-12-19 it said ok).
    Write-Output "native: lock comparison SKIPPED: this loader was built with LLVM $llvm; the lock is for LLVM $($lock['llvm']). It is a developer build, not the release loader (install LLVM $($lock['llvm']), or see eng/mac.ps1)."
    if ($required) { Write-Output 'native: FAILED, because this run must produce the release loader (RELIGHT_REQUIRE_NATIVE=1).'; exit 1 }
} else {
    Write-Output '  ok   the loader is the one in native/LOADER.lock'
}

# The payload for the .NET build.
$payload = Join-Path $RepoRoot 'artifacts/payload'
New-Item -ItemType Directory -Force $payload | Out-Null
Copy-Item "$out/binkw32.dll" $payload -Force
Write-Output "native: loader built and inspected ($first); payload in artifacts/payload, test folder in native/build/selftest"
exit 0
