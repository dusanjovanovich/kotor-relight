#!/usr/bin/env pwsh
# The leak gate: fails when a file git tracks would publish something private. Part of verify.
#   - no tracked file is on the internal list (eng/internal-paths.txt: local working notes, editor set-up)
#   - no tracked file holds this machine's user name, home folder or host name. They are read at
#     run time and never written down; text and programs alike (one byte per character and UTF-16)
#   - no address other than a GitHub noreply one, the Co-Authored-By trailer's and the one known
#     third-party line below, in any text file
#   - no mention of the local copy of KMRP's source (the folder name a downloaded zip unpacks to)
#   - PNG and ICO files carry no text or metadata chunks (tEXt, iTXt, zTXt, eXIf, tIME): a screenshot
#     tool can write the user name, the software or the time into them
#   pwsh eng/leak-check.ps1              check this repository's tracked files
#   pwsh eng/leak-check.ps1 -Root <repo> check another git repository's tracked files
#   pwsh eng/leak-check.ps1 -SelfTest    prove the gate fails on a planted name, address, internal
#                                        file and PNG text chunk (a temporary repository; nothing kept)
param([string]$Root, [switch]$SelfTest)
. "$PSScriptRoot/lib.ps1"

# The local KMRP folder and the third-party address are built from pieces, so this file does not
# hold what it looks for.
$kmrpFolder = 'KMRP-KOTOR-Modern-Restoration-Patch' + '-master'
$kmrpPatterns = @([regex]::Escape($kmrpFolder), ('Desktop[\\/]' + 'KMRP'))
$knownThirdParty = @{ ('dma_2012' + '@' + 'hotmail.com') = 'third_party/k1dc/THIRD-PARTY-NOTICES' }
$allowedAddress = '^(noreply@anthropic\.com|[A-Za-z0-9._+-]+@users\.noreply\.github\.com)$'
$addressPattern = '[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}'
$metadataChunks = @('tEXt', 'iTXt', 'zTXt', 'eXIf', 'tIME')
$pngSignature = [byte[]](0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)

function Get-MachineNeedle {
    $values = @([Environment]::UserName, $env:USER, $env:USERNAME, $HOME, $env:USERPROFILE, [Environment]::MachineName)
    if ($IsMacOS) { $values += @(scutil --get ComputerName 2>$null) + @(scutil --get LocalHostName 2>$null) }
    $values += @(hostname 2>$null)
    $needles = [System.Collections.Generic.List[string]]::new()
    foreach ($value in $values) {
        foreach ($v in @("$value".Trim(), ("$value".Trim() -replace '\..*$', ''))) {
            if ($v.Length -ge 3 -and -not $needles.Contains($v)) { $needles.Add($v) }
        }
    }
    return , $needles
}

# The names of the chunks of a PNG image starting at $Offset, or $null when it is not a PNG there.
function Get-PngChunk([byte[]]$Bytes, [int]$Offset = 0) {
    if ($Bytes.Length -lt $Offset + 8) { return $null }
    for ($i = 0; $i -lt 8; $i++) { if ($Bytes[$Offset + $i] -ne $pngSignature[$i]) { return $null } }
    $names = [System.Collections.Generic.List[string]]::new()
    $at = $Offset + 8
    while ($at + 8 -le $Bytes.Length) {
        $length = ([int64]$Bytes[$at] -shl 24) -bor ([int64]$Bytes[$at + 1] -shl 16) -bor ([int64]$Bytes[$at + 2] -shl 8) -bor [int64]$Bytes[$at + 3]
        $name = [Text.Encoding]::ASCII.GetString($Bytes, $at + 4, 4)
        $names.Add($name)
        if ($name -eq 'IEND') { break }
        $at += 12 + $length
    }
    return , $names
}

# The PNG images inside an ICO file (each directory entry whose data is a PNG).
function Get-IcoPngOffset([byte[]]$Bytes) {
    if ($Bytes.Length -lt 6 -or $Bytes[0] -ne 0 -or $Bytes[1] -ne 0 -or $Bytes[2] -ne 1 -or $Bytes[3] -ne 0) { return , @() }
    $count = [int]$Bytes[4] -bor ([int]$Bytes[5] -shl 8)
    $offsets = @(for ($i = 0; $i -lt $count; $i++) {
            $entry = 6 + 16 * $i
            if ($entry + 16 -gt $Bytes.Length) { break }
            [int]([BitConverter]::ToUInt32($Bytes, $entry + 12))
        })
    return , $offsets
}

function Test-Leak([string]$Repo) {
    $problems = [System.Collections.Generic.List[string]]::new()
    $listFile = Join-Path $Repo 'eng/internal-paths.txt'
    if (Test-Path -LiteralPath $listFile) {
        $specs = @(Get-Content -LiteralPath $listFile | ForEach-Object { ($_ -replace '#.*$', '').Trim() } | Where-Object { $_ } | ForEach-Object { ":(glob)$_" })
        if ($specs.Count -gt 0) {
            foreach ($path in @(git -C $Repo ls-files -- @specs)) { $problems.Add("${path}: on the internal list (eng/internal-paths.txt) but tracked; untrack it (git rm --cached)") }
        }
    } else {
        $problems.Add('eng/internal-paths.txt is missing: the internal list must be in the repository')
    }
    $needles = Get-MachineNeedle
    $latin = [Text.Encoding]::Latin1
    $tracked = @(git -C $Repo -c core.quotePath=false ls-files)
    if ($LASTEXITCODE -ne 0) { throw "git ls-files failed in $Repo." }
    $count = 0
    foreach ($path in $tracked) {
        $full = Join-Path $Repo $path
        if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { continue }
        $count++
        $bytes = [IO.File]::ReadAllBytes($full)
        $isText = [Array]::IndexOf($bytes, [byte]0, 0, [Math]::Min($bytes.Length, 8000)) -lt 0
        $texts = @($latin.GetString($bytes), [Text.Encoding]::UTF8.GetString($bytes))
        if (-not $isText) {
            $texts += [Text.Encoding]::Unicode.GetString($bytes)
            if ($bytes.Length -gt 1) { $texts += [Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1) }
        }
        foreach ($needle in $needles) {
            if (@($texts | Where-Object { $_.Contains($needle, [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0) {
                $problems.Add("${path}: holds this machine's user name, home folder or host name"); break
            }
        }
        $extension = [IO.Path]::GetExtension($path).ToLowerInvariant()
        if ($extension -in '.png', '.ico') {
            $offsets = if ($extension -eq '.png') { @(0) } else { Get-IcoPngOffset $bytes }
            foreach ($offset in $offsets) {
                $chunks = Get-PngChunk $bytes $offset
                if ($null -eq $chunks) { continue }
                $bad = @($chunks | Where-Object { $_ -cin $metadataChunks } | Sort-Object -Unique)
                if ($bad.Count -gt 0) { $problems.Add("${path}: image metadata chunk(s) $($bad -join ', ') (strip them, for example with oxipng --strip all)") }
            }
        }
        if (-not $isText) { continue }
        $text = $texts[1]
        foreach ($pattern in $kmrpPatterns) {
            if ($text -match $pattern) { $problems.Add("${path}: names the local copy of KMRP's source"); break }
        }
        foreach ($m in [regex]::Matches($text, $addressPattern)) {
            $address = $m.Value
            if ($address -match $allowedAddress) { continue }
            if ($knownThirdParty[$address] -eq $path) { continue }
            $problems.Add("${path}: an address that is not a GitHub noreply one ($address)")
        }
    }
    return [pscustomobject]@{ Problems = @($problems | Sort-Object -Unique); Files = $count; Needles = $needles.Count }
}

if ($SelfTest) {
    # A throwaway repository with one planted leak of each kind, then a clean one: each plant must be
    # found, and the clean repository must pass.
    $work = Join-Path ([IO.Path]::GetTempPath()) ('relight-leak-' + [Guid]::NewGuid().ToString('N').Substring(0, 12))
    try {
        New-Item -ItemType Directory -Force (Join-Path $work 'eng'), (Join-Path $work 'docs') | Out-Null
        git -C $work init -q
        Set-Content -LiteralPath (Join-Path $work 'eng/internal-paths.txt') -Value "internal/**`n**/AGENTS.md"
        Set-Content -LiteralPath (Join-Path $work 'docs/ok.md') -Value 'Co-Authored-By: x <noreply@anthropic.com>, 1+a@users.noreply.github.com'
        git -C $work add -A
        $clean = Test-Leak $work
        if ($clean.Problems.Count -gt 0) { throw "self-test: a clean repository failed:`n$($clean.Problems -join "`n")" }

        $plants = [ordered]@{
            'docs/name.md'       = @("built on $([Environment]::UserName)'s machine", "this machine's user name")
            'docs/home.txt'      = @("see $HOME/notes", "this machine's user name")
            'docs/mail.md'       = @(('write to someone' + '@' + 'example.org'), 'not a GitHub noreply')
            'docs/kmrp.md'       = @("read ~/Desktop/$kmrpFolder/README.md", 'local copy of KMRP')
            'internal/notes.md'  = @('a working note', 'on the internal list')
            'src/AGENTS.md'      = @('agent rules', 'on the internal list')
        }
        foreach ($plant in $plants.GetEnumerator()) {
            $file = Join-Path $work $plant.Key
            New-Item -ItemType Directory -Force (Split-Path -Parent $file) | Out-Null
            Set-Content -LiteralPath $file -Value $plant.Value[0]
        }
        # A 1x1 PNG with a tEXt chunk, and an ICO holding a PNG with a tIME chunk.
        function New-Chunk([string]$Name, [byte[]]$Data) {
            $n = $Data.Length
            $length = [byte[]]@((($n -shr 24) -band 255), (($n -shr 16) -band 255), (($n -shr 8) -band 255), ($n -band 255))
            return [byte[]]($length + [Text.Encoding]::ASCII.GetBytes($Name) + $Data + [byte[]](0, 0, 0, 0))
        }
        $ihdr = New-Chunk 'IHDR' ([byte[]](0, 0, 0, 1, 0, 0, 0, 1, 8, 0, 0, 0, 0))
        $png = [byte[]]($pngSignature + $ihdr + (New-Chunk 'tEXt' ([Text.Encoding]::ASCII.GetBytes("Author`0someone"))) + (New-Chunk 'IEND' ([byte[]]@())))
        [IO.File]::WriteAllBytes((Join-Path $work 'docs/shot.png'), $png)
        $inner = [byte[]]($pngSignature + $ihdr + (New-Chunk 'tIME' ([byte[]](7, 234, 12, 14, 0, 0, 0))) + (New-Chunk 'IEND' ([byte[]]@())))
        $header = [byte[]](0, 0, 1, 0, 1, 0, 1, 1, 0, 0, 1, 0, 32, 0) + [BitConverter]::GetBytes([uint32]$inner.Length) + [BitConverter]::GetBytes([uint32]22)
        [IO.File]::WriteAllBytes((Join-Path $work 'docs/icon.ico'), [byte[]]($header + $inner))
        git -C $work add -A -f
        $result = Test-Leak $work
        $expected = @($plants.GetEnumerator() | ForEach-Object { @{ Path = $_.Key; Says = $_.Value[1] } }) +
            @(@{ Path = 'docs/shot.png'; Says = 'tEXt' }, @{ Path = 'docs/icon.ico'; Says = 'tIME' })
        $missed = @($expected | Where-Object { $e = $_; -not ($result.Problems | Where-Object { $_.StartsWith("$($e.Path):") -and $_.Contains($e.Says) }) } | ForEach-Object { "$($_.Path) ($($_.Says))" })
        if ($missed.Count -gt 0) { throw "self-test: the gate missed planted leaks: $($missed -join ', ')`nit said:`n$($result.Problems -join "`n")" }
        Write-Output "leak-check self-test: all $($expected.Count) planted leaks found; a clean repository passes"
    } finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
    exit 0
}

if (-not $Root) { $Root = $RepoRoot }
$result = Test-Leak $Root
if ($result.Problems.Count -gt 0) {
    $result.Problems | ForEach-Object { Write-Output $_ }
    throw "$($result.Problems.Count) leak(s) in tracked files."
}
Write-Output "leak-check: $($result.Files) tracked files clean ($($result.Needles) machine name(s) read now, never written down)"
exit 0
