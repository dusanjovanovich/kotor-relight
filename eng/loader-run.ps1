#!/usr/bin/env pwsh
# Runs the loader for real: inside the stand-in game built by eng/native.ps1.
# It runs on Windows only. (Wine on the development Mac was tried and dropped: docs/testing.md.)
# Where neither is available the test says SKIPPED and succeeds, so it never hides as a pass.
# Only our own stand-ins run here: never the real game, never Synchro's file.
# It has never run on the development Mac. It runs in CI on GitHub's Windows machine (first on 2026-12-15).
#   pwsh eng/loader-run.ps1            run every scenario
#   $env:RELIGHT_REQUIRE_NATIVE = '1'  on Windows: not being able to run is a failure
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot
$self = Join-Path $RepoRoot 'native/build/selftest'
if (-not (Test-Path "$self/fakegame.exe")) {
    Write-Output 'loader-run: SKIPPED (no test folder; run eng/native.ps1 with LLVM installed first)'
    if ($IsWindows -and $env:RELIGHT_REQUIRE_NATIVE -eq '1') { Write-Output 'loader-run: FAILED, because this run must execute the loader (RELIGHT_REQUIRE_NATIVE=1).'; exit 1 }
    exit 0
}

if (-not $IsWindows) { Write-Output 'loader-run: SKIPPED (this is not Windows; the loader has NOT been run here)'; exit 0 }

$work = Join-Path $RepoRoot 'native/build/selftest-run'
$global:RelightHeld = $null   # a file a scenario keeps open (six scenarios set it); set here, since strict mode refuses an unset variable
$global:RelightThen = $null   # a check of other files than the log, set by a scenario's arrange block and run after the game (the died-log scenarios)
function Scenario {
    param([string]$Name, [string]$Mode, [scriptblock]$Arrange, [string[]]$LogHas, [bool]$FixLoaded, [string[]]$LogLacks = @())
    Step $Name {
        Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
        Copy-Item -Recurse $self $work
        $global:RelightThen = $null
        & $Arrange
        Push-Location $work
        try {
            # At most two minutes: a stand-in game that crashes, and that Windows Error Reporting then holds, must
            # not keep the job running to its time limit (M15 design review).
            $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $work 'fakegame.exe'))
            foreach ($word in ($Mode -split ' ')) { $start.ArgumentList.Add($word) }
            $start.WorkingDirectory = $work
            $start.UseShellExecute = $false
            $start.RedirectStandardOutput = $true
            $start.RedirectStandardError = $true
            $game = [Diagnostics.Process]::Start($start)
            $stdout = $game.StandardOutput.ReadToEndAsync()
            $stderr = $game.StandardError.ReadToEndAsync()
            if (-not $game.WaitForExit(120000)) { $game.Kill($true); throw 'fakegame did not end within 120 s and was stopped' }
            $game.WaitForExit()
            $output = $stdout.Result + $stderr.Result
            $code = $game.ExitCode
        } finally {
            Pop-Location
            if ($global:RelightHeld) { $global:RelightHeld.Dispose(); $global:RelightHeld = $null }   # a file a scenario kept open
        }
        $global:LASTEXITCODE = 0
        $log = if (Test-Path "$work/relight/relight.log") { Get-Content "$work/relight/relight.log" -Raw } else { '' }
        Write-Output $output; Write-Output "--- relight.log"; Write-Output $log
        if ($code -ne 0) { throw "fakegame exit code $code" }
        foreach ($text in $LogHas) { if (-not $log.Contains($text)) { throw "relight.log lacks: $text" } }
        foreach ($text in $LogLacks) { if ($log.Contains($text)) { throw "relight.log should not have: $text" } }
        if ((Test-Path "$work/fake-asi-loaded.txt") -ne $FixLoaded) { throw "stand-in fix loaded = $(-not $FixLoaded), expected $FixLoaded" }
        if ($global:RelightThen) { $then = $global:RelightThen; $global:RelightThen = $null; & $then }
    }
}
# Loader 13 (M13): relight\relight.died.log holds exactly these bytes (the log of the start that died, or what a
# scenario put there before the start).
function Assert-DiedLog {
    param([string]$Expected)
    $path = "$work/relight/relight.died.log"
    if (-not (Test-Path $path)) { throw 'relight.died.log is missing' }
    $got = [IO.File]::ReadAllBytes($path)
    $want = [Text.Encoding]::ASCII.GetBytes($Expected)
    if ([Convert]::ToHexString($got) -ne [Convert]::ToHexString($want)) { throw "relight.died.log holds $($got.Length) bytes, not the $($want.Length) expected" }
}
$cfg = "$work/relight/relight.cfg"
# The loader's log format number, as loader.h has it: the first line of every log it writes.
$loaderVersion = [regex]::Match((Get-Content -Raw native/loader/loader.h), '#define RELIGHT_LOADER_VERSION "(\d+)"').Groups[1].Value
if (-not $loaderVersion) { throw 'RELIGHT_LOADER_VERSION not found in native/loader/loader.h' }
$asi = "$work/relight/k1-modern-driver-compatibility.asi"

Scenario 'everything on: fix loaded, four guards in' 'patched' { } @('k1dc loaded', 'k1dc nul guard in', 'memfix applied 4/4', 'done') $true
# "applying" comes before the graphics fix is loaded: a crash inside it, or while the game runs with it, is a strike (H-N1).
Scenario 'applying is written before the graphics fix is loaded' 'patched' { } @("strikes=0 ui=on`r`napplying t=", "`r`nk1dc loaded", 'memfix applied 4/4') $true
Scenario 'a settings file with a byte-order mark is read as without' 'patched' { [IO.File]::WriteAllBytes($cfg, [byte[]](@(0xEF, 0xBB, 0xBF) + [Text.Encoding]::ASCII.GetBytes("enabled=1`r`nk1dc=1`r`nmemfix=1`r`n"))) } @('k1dc loaded', 'memfix applied 4/4') $true
# The settings file open in an editor (another program holds it for writing) is still read (H-N6).
Scenario 'a settings file held open for writing by another program is still read' 'patched' { $global:RelightHeld = [IO.File]::Open($cfg, 'Open', 'ReadWrite', 'ReadWrite') } @('k1dc loaded', 'memfix applied 4/4') $true -LogLacks @('relight.cfg is missing')
# A log that cannot be written: nothing is applied, and the old log stays as it was (the next start still judges it).
# Held shut by a program that shares no reading (a holder that shares reading lets the loader in, above): error 32, nothing applied.
Scenario 'a settings file held shut by another program: stopped, said why, nothing applied' 'vanilla' { $global:RelightHeld = [IO.File]::Open($cfg, 'Open', 'ReadWrite', 'None') } @('stopped: relight\relight.cfg cannot be read (error 32)') $false -LogLacks @('applying')
Scenario 'a read-only log: nothing applied, the old log left as it was' 'vanilla' { Set-Content "$work/relight/relight.log" "relight-loader 4 strikes=0 ui=on`r`napplying`r`nhealthy`r`nexit`r`n" -NoNewline; Set-ItemProperty "$work/relight/relight.log" -Name IsReadOnly -Value $true } @('relight-loader 4 strikes=0 ui=on', 'healthy') $false -LogLacks @("relight-loader $loaderVersion")
# The last start's log exists but cannot be read: the guard cannot judge that start, so nothing is applied this time.
# Held by a program that shares writing only: the guard's read is refused (32), the loader's new log is not.
Scenario 'the last start''s log held by another program: stopped, said why, nothing applied' 'vanilla' { Set-Content "$work/relight/relight.log" "relight-loader 9 strikes=0 ui=on`r`napplying t=16`r`nhealthy`r`n`r`nexit t=60000`r`n" -NoNewline; $global:RelightHeld = [IO.File]::Open("$work/relight/relight.log", 'Open', 'Read', 'Write') } @("relight-loader $loaderVersion ", 'stopped: the last start''s log could not be read (error 32); nothing is applied this time') $false -LogLacks @('applying', 'healthy')
# Opened, but a range of it locked by another program: the read fails part-way (33). The lock lies past what the new log writes.
Scenario 'the last start''s log cannot be read through (a locked range): stopped, said why, nothing applied' 'vanilla' { Set-Content "$work/relight/relight.log" ("relight-loader 9 strikes=0 ui=on`r`napplying t=16`r`n" + ("layout 0x00000000 x`r`n" * 2000) + "healthy`r`n") -NoNewline; $global:RelightHeld = [IO.File]::Open("$work/relight/relight.log", 'Open', 'Read', 'ReadWrite'); $global:RelightHeld.Lock(32768, 1) } @('stopped: the last start''s log could not be read (error 33); nothing is applied this time') $false -LogLacks @('applying t=')
# CR-LOW 2 (M11): the log breaks after its first line (the test loaders' fault file, native/loader/log.c; every later write
# still reaches the file but counts as failed). "applying" is written, the loader asks log_broken again, and then neither
# loads the fix nor touches the game: no gate line, no "done", no "healthy". The game's own "exit" still arrives.
Scenario 'the log breaks after its first line: applying is written, then nothing is loaded or changed' 'vanilla' { New-Item -ItemType File "$work/relight/test-log-fault" | Out-Null } @("strikes=0 ui=on`r`napplying t=", "`r`nexit t=") $false -LogLacks @('k1dc', 'gate', 'memfix', 'done', 'healthy')
# An exe that is not the Steam build, for four of the loader's reasons. Headers that cannot be read: a test loader whose
# question about memory says so for the game's first page (native/testgame/noheaders.c; the page itself is not changed,
# Windows reads it too). The other three (rl_game_headers, native/loader/imports.c): the stand-in changes one field of
# its own headers in memory while the process starts, before the loader's thread looks (a TLS callback in
# native/testgame/fakegame.c), and puts them back afterwards.
Scenario 'the game''s headers cannot be read: not the Steam game, nothing applied' 'vanilla' { Copy-Item (Join-Path $RepoRoot 'native/build/x86-clang/binkw32-test-noheaders.dll') "$work/binkw32.dll" -Force } @('stopped: this is not the Steam game Relight knows (headers not readable)') $false -LogLacks @('applying')
Scenario 'headers that put the section table past the first page: not the Steam game, nothing applied' 'vanilla oddopt' { } @('stopped: this is not the Steam game Relight knows (odd optional header size)') $false -LogLacks @('applying')
Scenario 'a code section without a size: not the Steam game, nothing applied' 'vanilla oddcode' { } @('stopped: this is not the Steam game Relight knows (odd code section)') $false -LogLacks @('applying')
Scenario 'no section called .bind: not the Steam game, nothing applied' 'vanilla nobind' { } @('stopped: this is not the Steam game Relight knows (no .bind section)') $false -LogLacks @('applying')
Scenario 'switched off in the config: game untouched' 'vanilla' { Set-Content $cfg "enabled=0`r`nk1dc=1`r`nmemfix=1`r`n" -NoNewline } @('switched off') $false
Scenario 'no config file: game untouched' 'vanilla' { Remove-Item $cfg } @('relight.cfg is missing') $false
Scenario 'fix file changed by one byte: not loaded, guards still in' 'patched' { Add-Content $asi 'x' -NoNewline } @('fingerprint mismatch', 'memfix applied 4/4') $false
# The size limit is checked while the file is read, before its fingerprint: at most 64 MiB and one piece are read.
Scenario 'a fix file over 64 MiB: refused for its size, guards still in' 'patched' { $f = [IO.File]::Open($asi, 'Open', 'ReadWrite'); $f.SetLength(64MB + 1); $f.Dispose() } @('applying t=', 'k1dc refused: file too large', 'memfix applied 4/4') $false -LogLacks @('k1dc loaded', 'fingerprint mismatch')
Scenario 'a fix file of exactly 64 MiB: read whole and refused by its fingerprint' 'patched' { $f = [IO.File]::Open($asi, 'Open', 'ReadWrite'); $f.SetLength(64MB); $f.Dispose() } @('fingerprint mismatch', 'memfix applied 4/4') $false -LogLacks @('file too large', 'k1dc loaded')
Scenario 'fix file missing: not loaded, guards still in' 'patched' { Remove-Item $asi } @('file missing', 'memfix applied 4/4') $false
Scenario 'guards off: fix loaded, game code untouched, the gate still marks the game''s first call' 'vanilla' { Set-Content $cfg "enabled=1`r`nk1dc=1`r`nmemfix=0`r`n" -NoNewline } @('k1dc loaded', 'gate reached', 'memfix off', 'gate released') $true
Scenario 'one site is one byte off: none of the four guards go in' 'corrupt' { } @('memfix not applied', '0x004A8380') $true
# M5f crash 1: Steam's last pass still writes over code that already looks right; the guards wait for the gate.
Scenario 'crash guards without widescreen wait for Steam to finish unwrapping' 'patched steamrw' { } @('gate reached', 'memfix applied 4/4', 'gate released') $true
# Widescreen and the start gate.
$wideCfg = "enabled=1`r`nk1dc=1`r`nmemfix=1`r`nwidth=1920`r`nheight=1200`r`n"
Scenario 'widescreen on: gate reached, size check changed, guards in' 'patched wide' { Set-Content $cfg $wideCfg -NoNewline } @('gate reached', 'memfix applied 4/4', 'wide applied 1920x1200', 'gate released') $true
Scenario 'widescreen on but the game was already running: guards in, size check untouched, said plainly' 'patched late' { Set-Content $cfg $wideCfg -NoNewline } @('gate missed', 'memfix applied 4/4', 'wide not applied: too late') $true
# Only widescreen gives up early on the gate; without it the guards wait for a late game, up to the wait limit.
Scenario 'without widescreen the guards wait for a late game: gate reached' 'patched late' { } @('gate reached', 'memfix applied 4/4', 'wide off', 'gate released') $true
Scenario 'a game later than the wait limit: gate missed without widescreen, guards still in' 'patched verylate' { } @('gate missed', 'memfix applied 4/4', 'wide off') $true -LogLacks @('gate reached', 'gate released')
Scenario 'a size that is not on the list is ignored' 'patched' { Set-Content $cfg "enabled=1`r`nk1dc=1`r`nmemfix=1`r`nwidth=1366`r`nheight=768`r`n" -NoNewline } @('memfix applied 4/4', 'wide off') $true
Scenario 'the last start died: nothing applied this time' 'vanilla' { Set-Content "$work/relight/relight.log" "relight-loader 2 strikes=0`r`napplying`r`n" -NoNewline } @('strikes=1', 'the last start did not finish') $false
# Loader 6 (M5f): the game's C runtime turns a crash into an orderly close, so an "exit" less than ten seconds after
# "applying", past the gate, is a start that died; one after twenty seconds is a close.
Scenario 'an exit three seconds after applying is a start that died' 'vanilla' { Set-Content "$work/relight/relight.log" "relight-loader 6 strikes=0 ui=on`r`napplying t=31`r`ngate reached`r`ndone`r`n`r`nexit t=3412`r`n" -NoNewline } @('strikes=1', 'the last start did not finish') $false
# Without "gate reached" the game's own code never ran: Steam's wrapper handed the start on to Steam. No strike.
Scenario 'a quick exit before the gate (a Steam relaunch) is no strike' 'patched' { Set-Content "$work/relight/relight.log" "relight-loader 6 strikes=1 ui=on`r`napplying t=40`r`nk1dc loaded`r`n`r`nexit t=600`r`n" -NoNewline } @('strikes=0', 'memfix applied 4/4') $true
# M5g: the workaround for Intel's driver. The stand-in GL driver reads programs like Intel's (to the first zero byte).
Scenario 'the stand-in fix''s programs reach an Intel-like driver terminated, in each context' 'patched gl' { } @('k1dc nul guard in', 'k1dc nul guard handed=2 calls=30 terminated=30 passed=0 nomem=0 missing=0 declined=0') $true
Scenario 'with wglGetProcAddress answering nothing, the fallback export is wrapped too' 'patched glfallback' { } @('k1dc nul guard in', 'k1dc nul guard handed=2 calls=30 terminated=30') $true
Scenario 'without the workaround the same programs are misread (the stand-in can tell)' 'patched glbug' { Copy-Item (Join-Path $RepoRoot 'native/build/x86-clang/binkw32-test-nowrap.dll') "$work/binkw32.dll" -Force } @('k1dc nul guard off (test build)') $true -LogLacks @('k1dc nul guard in')
# A page that cannot be given its protection back after an import slot was written (the test loader
# binkw32-test-failprotect.dll, native/testgame/failprotect.c): each slot is in and its page stays writable; the log says
# so for the gate's slots and for the fix's slot, and everything goes in all the same (H-N3, M6/FR ERR-001, LOGIC-003).
Scenario 'import pages that cannot be put back: said in the log, the gate and the fix''s guard work all the same' 'patched' { Copy-Item (Join-Path $RepoRoot 'native/build/x86-clang/binkw32-test-failprotect.dll') "$work/binkw32.dll" -Force } @('k1dc loaded', "k1dc nul guard in`r`nk1dc nul guard: the protection of the fix's import page could not be put back", 'gate reached', 'gate: the protection of ', ' import slot(s) could not be put back', 'memfix applied 4/4', 'gate released') $true
# Loader 14 (M15): a piece of game code whose protection cannot be put back after a patch (the test loader
# binkw32-test-failcode.dll, native/testgame/failprotect.c). The loader says so for each page and leaves it as it was
# while being written (execute, read and write), never with less than it had: the stand-in writes to those pages
# afterwards (M14/N1, N2; open item 1.5). Loader 13 made them "read and execute", and the stand-in crashed there.
$stays = '(memfix): the protection could not be put back; it stays writable (error 87)'
Scenario 'code pages that cannot be given their protection back: said in the log, left writable, the guards work' 'patched' { Copy-Item (Join-Path $RepoRoot 'native/build/x86-clang/binkw32-test-failcode.dll') "$work/binkw32.dll" -Force } @("code page 0x0041F000 $stays", "code page 0x0046B000 $stays", "code page 0x004A8000 $stays", 'memfix applied 4/4') $true -LogLacks @('read and execute now')
# A write that fails at the third crash guard (binkw32-test-failwrite.dll): the two already written are put back, so
# the stand-in finds its code as it was (M14/N2). The first guard's page is refused its protection back during that
# rollback: it stays writable, and the stand-in writes there afterwards (native review, M15).
Scenario 'a write that fails at the third crash guard: the two before it are put back, a page refused its protection stays writable, the game is untouched' 'vanilla' { Copy-Item (Join-Path $RepoRoot 'native/build/x86-clang/binkw32-test-failwrite.dll') "$work/binkw32.dll" -Force } @("putting back memfix after a failed write at 0x004A847C`r`ncode page 0x0041F000 $stays`r`nmemfix not applied: write failed at 0x004A847C; original code put back") $true -LogLacks @('memfix applied', 'read and execute now')
# A log whose very first line fails (the test loaders' fault file relight\test-log-fault-first, native/loader/log.c):
# the loader's first question to log_broken. Nothing is loaded or changed (open item 1.4).
Scenario 'a log whose very first line fails: nothing is loaded or changed' 'vanilla' { New-Item -ItemType File "$work/relight/test-log-fault-first" | Out-Null } @("relight-loader $loaderVersion strikes=0 ui=on") $false -LogLacks @('applying', 'k1dc', 'gate', 'memfix', 'done', 'healthy')
Scenario 'an exit twenty seconds after applying is a close' 'patched' { Set-Content "$work/relight/relight.log" "relight-loader 6 strikes=1 ui=on`r`napplying t=31`r`ndone`r`n`r`nexit t=20031`r`n" -NoNewline } @('strikes=0', 'memfix applied 4/4') $true
# Loader 13 (M13): the log of a start that died is kept as relight\relight.died.log, by the start that is skipped for
# it, before its own log replaces it; at most its first MiB. Only then: not on the start switched off after a start
# that applied nothing (an earlier copy stays), and not when the last log could not be read (nothing is known of it).
$diedLog = "relight-loader 12 strikes=0 ui=on`r`napplying t=31`r`nk1dc loaded`r`nk1dc nul guard in`r`ngate reached`r`nmemfix applied 4/4 waited=3 ms`r`ndone`r`n"
$earlierDied = "relight-loader 12 strikes=1 ui=on`r`napplying t=40`r`ngate reached`r`ndone`r`n"
$longDied = "relight-loader 12 strikes=0 ui=on`r`napplying t=16`r`ngate reached`r`ndone`r`n" + ("layout 0x00000000 x`r`n" * 60000)
Scenario 'the last start died: its log is kept byte for byte as relight.died.log, then nothing is applied' 'vanilla' { Set-Content "$work/relight/relight.log" $diedLog -NoNewline; $global:RelightThen = { Assert-DiedLog $diedLog } } @("strikes=1 ui=on`r`ndied log kept: $($diedLog.Length) bytes`r`nstopped: the last start did not finish") $false
Scenario 'a died log longer than one MiB: its first MiB is kept' 'vanilla' { Set-Content "$work/relight/relight.log" $longDied -NoNewline; $global:RelightThen = { Assert-DiedLog ($longDied.Substring(0, 1048576)) } } @('died log kept: 1048576 bytes, the start of a longer log', 'the last start did not finish') $false
Scenario 'switched off after a start that applied nothing: an earlier relight.died.log is left as it was' 'vanilla' { Set-Content "$work/relight/relight.log" "relight-loader 13 strikes=2 ui=on`r`nstopped: two starts in a row did not finish; switched off until 'relight install' is run`r`ndone`r`n`r`nexit t=8000`r`n" -NoNewline; Set-Content "$work/relight/relight.died.log" $earlierDied -NoNewline; $global:RelightThen = { Assert-DiedLog $earlierDied } } @('strikes=2', 'switched off until') $false -LogLacks @('died log')
# The last log is a start that died, but a range of it past its first 64 KiB is locked: the crash guard's read fails
# there (33). Nothing is copied: a copy would have taken the first 64 KiB and replaced the earlier relight.died.log.
Scenario 'the last start''s log cannot be read through: nothing is copied, an earlier relight.died.log is left as it was' 'vanilla' { Set-Content "$work/relight/relight.log" ("relight-loader 12 strikes=0 ui=on`r`napplying t=16`r`n" + ("layout 0x00000000 x`r`n" * 6000)) -NoNewline; Set-Content "$work/relight/relight.died.log" $earlierDied -NoNewline; $global:RelightHeld = [IO.File]::Open("$work/relight/relight.log", 'Open', 'Read', 'ReadWrite'); $global:RelightHeld.Lock(100000, 1); $global:RelightThen = { Assert-DiedLog $earlierDied } } @('stopped: the last start''s log could not be read (error 33); nothing is applied this time') $false -LogLacks @('died log')
# Loader 13's copy that fails (M14/N3): the copy cannot be created (a read-only relight.died.log: error 5), or a
# later write fails (another program holds relight.died.log, sharing it, and has locked a range past its first
# 64 KiB piece: error 33). Either way the start goes on, applies nothing, and its log says what became of the copy.
$bigDied = "relight-loader 12 strikes=0 ui=on`r`napplying t=16`r`ngate reached`r`ndone`r`n" + ("layout 0x00000000 x`r`n" * 9000)
Scenario 'the died log cannot be copied (a read-only relight.died.log): said why, the earlier copy left, nothing applied' 'vanilla' { Set-Content "$work/relight/relight.log" $diedLog -NoNewline; Set-Content "$work/relight/relight.died.log" $earlierDied -NoNewline; Set-ItemProperty "$work/relight/relight.died.log" -Name IsReadOnly -Value $true; $global:RelightThen = { Assert-DiedLog $earlierDied } } @("strikes=1 ui=on`r`ndied log not kept whole: 0 bytes (error 5)`r`nstopped: the last start did not finish") $false
Scenario 'the died log''s copy fails part-way (a locked range): its first piece kept, said why, nothing applied' 'vanilla' { Set-Content "$work/relight/relight.log" $bigDied -NoNewline; Set-Content "$work/relight/relight.died.log" $earlierDied -NoNewline; $global:RelightHeld = [IO.File]::Open("$work/relight/relight.died.log", 'Open', 'Read', 'ReadWrite'); $global:RelightHeld.Lock(100000, 1); $global:RelightThen = { Assert-DiedLog ($bigDied.Substring(0, 65536)) } } @("strikes=1 ui=on`r`ndied log not kept whole: 65536 bytes (error 33)`r`nstopped: the last start did not finish") $false
Scenario 'two starts in a row died: stays off' 'vanilla' { Set-Content "$work/relight/relight.log" "relight-loader 2 strikes=1`r`napplying`r`n" -NoNewline } @('strikes=2', 'switched off until') $false
Scenario 'the crash guard also keeps the gate away' 'vanilla' { Set-Content $cfg $wideCfg -NoNewline; Set-Content "$work/relight/relight.log" "relight-loader 2 strikes=1`r`napplying`r`n" -NoNewline } @('strikes=2', 'switched off until') $false
Scenario 'a start that ended well clears the count' 'patched' { Set-Content "$work/relight/relight.log" "relight-loader 2 strikes=1`r`napplying`r`nhealthy`r`nexit`r`n" -NoNewline } @('strikes=0', 'memfix applied 4/4', "`r`nexit t=") $true
# The HUD pinning. Loader 12 has no interface scaler (removed in M11): the ui, uifonts and uirows lines
# of an older relight.cfg are ignored.
# The relight.cfg 1.1.0-rc.1 wrote, with the scaler at x2 at 2560x1440; the game's settings ask for that size.
$rc1Cfg = "enabled=1`r`nk1dc=1`r`nmemfix=1`r`nwidth=2560`r`nheight=1440`r`nhud=1`r`nui=2`r`nuifonts=1`r`nuirows=1`r`n"
$qhdIni = "[Graphics Options]`r`nWidth=2560`r`nHeight=1440`r`n"
$hudCfg = "enabled=1`r`nk1dc=1`r`nmemfix=1`r`nwidth=1920`r`nheight=1200`r`nhud=1`r`n"
# Loader 13 (M13): the times go on lines of their own ("k1dc loaded" and "gate reached" stay whole lines), and the
# loader's thread writes "alive t=" every five seconds until "healthy" (the stand-in game runs about nine seconds here).
Scenario 'times on lines of their own: k1dc t=, gate t=, and alive t= every five seconds until healthy' 'patched wide hud' { Set-Content $cfg $hudCfg -NoNewline } @("`r`nk1dc loaded`r`nk1dc t=", "`r`ngate reached`r`ngate t=", "`r`nalive t=", 'hud held') $true -LogLacks @('healthy')
Scenario 'a relight.cfg of 1.1.0-rc.1 (ui=2 uifonts=1 uirows=1): those lines are ignored, the HUD is pinned at 2560x1440' 'patched wide qhd hud' { Set-Content $cfg $rc1Cfg -NoNewline; Set-Content "$work/swkotor.ini" $qhdIni -NoNewline } @('wide applied 2560x1440', 'hud hooks in', 'hud applied', 'applying hud t=', 'hud pinned mipc28x6 800x600 to 2560x1440: moved=3 kept=1 stretched=1', 'hud held') $true -LogLacks @('applying ui', 'ui applied', 'uifonts applied', 'uirows applied', 'ui off', ' scaled')
Scenario 'a start of loader 11 that died with the scaler in: the guard says ui=off, the HUD stays off, the rest goes in' 'patched wide' { Set-Content $cfg $hudCfg -NoNewline; Set-Content "$work/relight/relight.log" "relight-loader 11 strikes=0 ui=on`r`napplying t=16`r`ngate reached`r`nhud hooks in`r`napplying ui`r`nhud applied`r`nui applied s=2`r`ndone`r`n" -NoNewline } @('ui=off', 'memfix applied 4/4', 'wide applied 1920x1200', 'hud skipped: a start or session with the HUD or the interface changed did not end normally') $true -LogLacks @('hud applied', 'applying hud')
Scenario 'the HUD is pinned: a pretend 800x600 HUD spread to 1920x1200' 'patched wide hud' { Set-Content $cfg $hudCfg -NoNewline } @("relight-loader $loaderVersion strikes=0 ui=on", 'wide applied 1920x1200', 'hud hooks in', 'hud applied', 'applying hud t=', 'layout 0x', ' mipc28x6', 'hud control 700,10 -> 1820,10', 'hud control 700,500 -> 1820,1100', 'hud control 418,521 -> 978,1121', 'hud stretch 3,129 -> 3,129 1914x933', 'hud pinned mipc28x6 800x600 to 1920x1200: moved=3 kept=1 stretched=1', 'hud held') $true
Scenario 'widescreen without hud=1: the HUD keeps its layout' 'patched wide' { Set-Content $cfg $wideCfg -NoNewline } @('wide applied 1920x1200', 'hud off in relight.cfg') $true -LogLacks @('applying hud')
Scenario 'the HUD asked for but the gate was missed: not pinned' 'patched late' { Set-Content $cfg $hudCfg -NoNewline } @('gate missed', 'hud not pinned: widescreen is not in') $true
Scenario 'the settings file asks for another size: the HUD is not pinned' 'patched wide' { Set-Content $cfg $hudCfg -NoNewline; Set-Content "$work/swkotor.ini" "[Graphics Options]`r`nWidth=1024`r`nHeight=768`r`n" -NoNewline } @('wide applied 1920x1200', 'hud not pinned: swkotor.ini does not ask for 1920x1200') $true
Scenario 'a start that died after the HUD was pinned: the guard says ui=off, the HUD is left alone, the rest goes in' 'patched wide' { Set-Content $cfg $hudCfg -NoNewline; Set-Content "$work/relight/relight.log" "relight-loader 10 strikes=0 ui=on`r`napplying t=16`r`ngate reached`r`nhud hooks in`r`nhud applied`r`ndone`r`napplying hud t=21000`r`n" -NoNewline } @('ui=off', 'memfix applied 4/4', 'wide applied 1920x1200', 'hud skipped: a start or session with the HUD or the interface changed did not end normally') $true -LogLacks @('hud applied', 'applying hud')
Scenario 'the game ended within five seconds of the HUD''s first change, long after healthy: only the HUD is left alone' 'patched wide' { Set-Content $cfg $hudCfg -NoNewline; Set-Content "$work/relight/relight.log" "relight-loader 10 strikes=0 ui=on`r`napplying t=16`r`ngate reached`r`nhud hooks in`r`nhud applied`r`ndone`r`nhealthy`r`napplying hud t=45000`r`nhud pinned mipc28x6 800x600 to 1920x1200: moved=3 kept=1 stretched=1`r`n`r`nexit t=46800`r`n" -NoNewline } @('strikes=0 ui=off', 'memfix applied 4/4', 'wide applied 1920x1200', 'hud skipped: ') $true -LogLacks @('hud applied')
Scenario 'the HUD held and the game closed later: the HUD is pinned again' 'patched wide hud' { Set-Content $cfg $hudCfg -NoNewline; Set-Content "$work/relight/relight.log" "relight-loader 10 strikes=0 ui=on`r`napplying t=16`r`ngate reached`r`nhud hooks in`r`nhud applied`r`ndone`r`nhealthy`r`napplying hud t=45000`r`nhud pinned mipc28x6 800x600 to 1920x1200: moved=3 kept=1 stretched=1`r`nhud held`r`n`r`nexit t=3600000`r`n" -NoNewline } @('strikes=0 ui=on', 'hud applied', 'hud pinned mipc28x6') $true
Scenario 'a start that died with the old scaler in (a log of loader 3): the same' 'patched wide' { Set-Content $cfg $hudCfg -NoNewline; Set-Content "$work/relight/relight.log" "relight-loader 3 strikes=0 ui=on`r`napplying`r`napplying ui`r`n" -NoNewline } @('ui=off', 'wide applied 1920x1200', 'hud skipped: ') $true -LogLacks @('hud applied')
# The save fix (docs/adr/0016).
Scenario 'save fix observing: counts what it sees, frees nothing' 'patched observe' { Set-Content $cfg "enabled=1`r`nk1dc=1`r`nmemfix=1`r`nsavefix=2`r`n" -NoNewline } @('savefix code after the site 0x005DDE32', 'savefix function 0x006FB7B2 callers=60', 'savefix applied mode=observe', 'savefix observed saves=1 hits=3 distinct=3 repeats=0 changed=0 refused=0') $true
Scenario 'save fix on: frees each buffer once, leaves what is not a buffer' 'patched savefix' { Set-Content $cfg "enabled=1`r`nk1dc=1`r`nmemfix=1`r`nsavefix=1`r`n" -NoNewline } @('savefix applied mode=on', 'savefix freed=3 saves=1 hits=5 refused=2 disarmed=0') $true
Scenario 'save fix not asked for: the site is untouched' 'patched' { } @('savefix off') $true
Scenario 'the save fix place is one byte off: the fix stays out, nothing freed' 'patched savefix badsave' { Set-Content $cfg "enabled=1`r`nk1dc=1`r`nmemfix=1`r`nsavefix=1`r`n" -NoNewline } @('savefix not applied: these places do not hold the expected code', '0x005DDE32 holds 8B 8A C0 00 00 00', 'memfix applied 4/4') $true -LogLacks @('savefix applied')
Scenario 'the free function has 49 callers, not 50: the fix stays out' 'patched savefix fewcallers' { Set-Content $cfg "enabled=1`r`nk1dc=1`r`nmemfix=1`r`nsavefix=1`r`n" -NoNewline } @('savefix function 0x006FB7B2 callers=49', "savefix not applied: 0x006FB7B2 does not look like the game's free()") $true -LogLacks @('savefix applied')
Scenario 'a save-fix value that is not a mode is ignored' 'patched' { Set-Content $cfg "enabled=1`r`nk1dc=1`r`nmemfix=1`r`nsavefix=7`r`n" -NoNewline } @('savefix off') $true
Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
Complete 'loader-run'
