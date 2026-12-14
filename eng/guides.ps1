#!/usr/bin/env pwsh
# Builds the three per-graphics-card guides in docs/guides/: intel.html, amd.html and nvidia.html.
# Each page is src/head.html (the style sheet) + src/<card>.html (the body) + src/tail.html (the tick-box
# and copy-button script), with three things set per guide: the page title, the accent colour (--brand)
# and the key the ticks are stored under in the browser. The pages are self-contained: nothing is loaded
# from the network. The built files are committed, and eng/pack.ps1 copies them into the tool zip.
#   pwsh eng/guides.ps1          writes the three pages
#   pwsh eng/guides.ps1 -Check   writes nothing; exit 1 when a built page differs from what would be written
#                                (a source changed and the page was not built again). Part of eng/docs-check.ps1.
# The Markdown twins (docs/guides/<card>.md) are kept by hand beside the bodies: change both together.
param([switch]$Check)
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot

$folder = Join-Path $RepoRoot 'docs/guides'
$guides = [ordered]@{
    intel  = @{ Title = 'Relight 1.0.0: guide for Intel graphics'; Brand = '#3d9be9' }
    amd    = @{ Title = 'Relight 1.0.0: guide for AMD Radeon'; Brand = '#f0575c' }
    nvidia = @{ Title = 'Relight 1.0.0: guide for NVIDIA GeForce'; Brand = '#8ccf1e' }
}
$utf8 = [Text.UTF8Encoding]::new($false)

function Read-Part([string]$Name) {
    $path = Join-Path $folder "src/$Name"
    if (-not (Test-Path -LiteralPath $path)) { throw "guides: docs/guides/src/$Name is missing." }
    return [IO.File]::ReadAllText($path, $utf8).Replace("`r`n", "`n")
}

# Puts $Value where $Placeholder stands. A placeholder that is missing, or there twice, is a mistake in the part.
function Set-Placeholder([string]$Text, [string]$Placeholder, [string]$Value, [string]$Part) {
    $count = ($Text.Length - $Text.Replace($Placeholder, '').Length) / $Placeholder.Length
    if ($count -ne 1) { throw "guides: docs/guides/src/$Part must hold $Placeholder exactly once (found $count)." }
    return $Text.Replace($Placeholder, $Value)
}

$head = Read-Part 'head.html'
$tail = Read-Part 'tail.html'
$stale = @()
foreach ($name in $guides.Keys) {
    $guide = $guides[$name]
    $pageHead = Set-Placeholder $head '{{title}}' $guide.Title 'head.html'
    $pageHead = Set-Placeholder $pageHead '{{brand}}' $guide.Brand 'head.html'
    $pageTail = Set-Placeholder $tail '{{key}}' "relight-guide-1.0.0-$name" 'tail.html'
    $body = Read-Part "$name.html"
    # A page that loads anything from the network is not a page for offline use.
    foreach ($banned in '<script src', '<link ', '@import', 'url(') {
        if (($pageHead + $body + $pageTail).Contains($banned, [StringComparison]::OrdinalIgnoreCase)) { throw "guides: $name.html would hold '$banned': the pages must be self-contained." }
    }
    $page = $pageHead + $body + $pageTail
    $target = Join-Path $folder "$name.html"
    if ($Check) {
        $now = if (Test-Path -LiteralPath $target) { [IO.File]::ReadAllText($target, $utf8).Replace("`r`n", "`n") } else { $null }
        if ($now -cne $page) { $stale += "docs/guides/$name.html" }
    } else {
        [IO.File]::WriteAllText($target, $page, $utf8)
        Write-Output ("docs/guides/{0}.html  {1} bytes" -f $name, $utf8.GetByteCount($page))
    }
}
if ($Check) {
    if ($stale.Count -gt 0) {
        $stale | ForEach-Object { Write-Output "$_ is not what its sources build. Run: pwsh eng/guides.ps1" }
        exit 1
    }
    Write-Output "$($guides.Count) guides are what their sources build."
}
exit 0
