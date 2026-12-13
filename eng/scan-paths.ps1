#!/usr/bin/env pwsh
# Fails when files about to be published carry a local path or this machine's user name.
# Run by eng/pack.ps1 on the release zips. The user name and home folder are read at run time and
# never written down. The documented placeholders (<user>, <home>, you) are fine.
#   pwsh eng/scan-paths.ps1 -Path <folder or zip> [...]
param([Parameter(Mandatory)][string[]]$Path)
. "$PSScriptRoot/lib.ps1"
$latin = [Text.Encoding]::Latin1
$needles = [System.Collections.Generic.List[string]]::new()
foreach ($value in @($HOME, $env:USERPROFILE, $env:USER, $env:USERNAME)) {
    if ($value -and $value.Length -ge 3 -and -not $needles.Contains($value)) { $needles.Add($value) }
}
$patterns = @('/Users/(?!<user>|you\b|x\b)[A-Za-z0-9._-]+', '[A-Za-z]:\\Users\\(?!<user>|you\b)[A-Za-z0-9._ -]+', '/home/(?!<user>|x\b)[A-Za-z0-9._-]+/')
$found = @()
$work = Join-Path ([IO.Path]::GetTempPath()) ('relight-scan-' + [Guid]::NewGuid().ToString('N'))
try {
    foreach ($item in $Path) {
        $root = $item
        if ($item -like '*.zip') { $root = Join-Path $work ([IO.Path]::GetFileNameWithoutExtension($item)); Expand-Archive -LiteralPath $item -DestinationPath $root }
        foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -File) {
            $bytes = [IO.File]::ReadAllBytes($file.FullName)
            # Text as one byte per character, and UTF-16 (strings inside Windows programs) as well.
            $texts = @($latin.GetString($bytes), [Text.Encoding]::UTF8.GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes))
            if ($bytes.Length -gt 1) { $texts += [Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1) }
            # Programs carry build paths of Microsoft's own build machines (the .NET runtime was built on
            # theirs): only this machine's own name and home folder count there. Text files are checked
            # for any user folder at all.
            $isText = $file.Extension -in '.txt', '.md', '.cmd', '.ps1', '.json', '.cfg', '.ini', '.xml', '.toml', '.yml', ''
            foreach ($text in $texts) {
                foreach ($needle in $needles) { if ($text.Contains($needle, [StringComparison]::OrdinalIgnoreCase)) { $found += "$($file.Name): contains this machine's user name or home folder" } }
                if (-not $isText) { continue }
                foreach ($pattern in $patterns) { $m = [regex]::Match($text, $pattern); if ($m.Success) { $found += "$($file.Name): a local path ($($m.Value))" } }
            }
        }
    }
} finally { Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue }
if ($found) { $found | Sort-Object -Unique | ForEach-Object { Write-Output $_ }; throw 'Files to be published carry local paths or names.' }
Write-Output "scan: no local paths or names in $($Path.Count) item(s)"
exit 0
