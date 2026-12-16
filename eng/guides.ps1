#!/usr/bin/env pwsh
# Builds the three per-graphics-card guides in docs/guides/ from ONE source each, docs/guides/src/<card>.md:
#   docs/guides/<card>.md     plain GitHub Markdown
#   docs/guides/<card>.html   src/head.html (the style sheet) + the body made here + src/tail.html (the tick-box
#                             and copy-button script), with the page title, the accent colour (--brand) and the
#                             key the ticks are stored under set per guide. Self-contained: nothing is loaded
#                             from the network. eng/pack.ps1 copies the pages into the tool zip.
# The built files are committed. Change the source, never a built file.
#   pwsh eng/guides.ps1          writes the six files
#   pwsh eng/guides.ps1 -Check   writes nothing; exit 1 when a built file differs from what would be written
#                                (a source changed and the guides were not built again). Part of eng/docs-check.ps1.
#
# The source is Markdown, with a few conventions for what Markdown lacks (docs/guides/README.md, "For maintainers"):
#   # Title                      the page's tagline; in Markdown the title
#   {sub} text                   right after the title: the line under it, on the page only
#   {md} text / {foot} text      a paragraph for the Markdown only / the page's foot line (page only)
#   ## 3. Title {#id nav="3 Label"}   a section: its anchor on the page and its entry in the page's navigation;
#                                a leading "3." becomes the number badge. The Markdown keeps "## 3. Title"
#   a table whose first column is "#"   a step table: the page adds a tick box per row
#   ``command`` in a table cell  a command box (with a copy button); in Markdown, inline code
#   a fenced block               one command box per line
#   > [!NOTE] / [!WARN] / [!STOP]    first line of a quote: a note, warning or stop box; without it, a quotation
#   <!-- ... --> alone           a comment, kept in both (a placeholder to fill in later)
# Inline: `code`, **bold**, [text](url). Everything else is text; < > & are escaped on the page.
# -NoRun defines the functions and builds nothing (eng/guides-test.ps1 tests them).
param([switch]$Check, [switch]$NoRun)
. "$PSScriptRoot/lib.ps1"
Set-Location $RepoRoot

$folder = Join-Path $RepoRoot 'docs/guides'
$guides = [ordered]@{
    intel  = @{ Title = 'Relight 1.0.0: guide for Intel graphics'; Brand = '#3d9be9'; Badge = 'Intel graphics' }
    amd    = @{ Title = 'Relight 1.0.0: guide for AMD Radeon'; Brand = '#f0575c'; Badge = 'AMD Radeon' }
    nvidia = @{ Title = 'Relight 1.0.0: guide for NVIDIA GeForce'; Brand = '#8ccf1e'; Badge = 'NVIDIA GeForce' }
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

function ConvertTo-GuideText([string]$Text) { return $Text.Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;') }

# One paragraph or table cell of the source as HTML: code, command boxes, bold and links; the rest escaped.
function ConvertTo-GuideInline([string]$Text) {
    $html = [Text.StringBuilder]::new()
    $bold = $false
    $pieces = [regex]::Split($Text, '(``.+?``|`[^`]+`)')
    for ($i = 0; $i -lt $pieces.Count; $i++) {
        $piece = $pieces[$i]
        if ($piece.StartsWith('``') -and $piece.Length -gt 4) {
            # A command box stands on its own line on the page: the spaces around it in the source go.
            while ($html.Length -gt 0 -and $html[$html.Length - 1] -eq ' ') { [void]$html.Remove($html.Length - 1, 1) }
            [void]$html.Append('<div class="cmd"><span>').Append((ConvertTo-GuideText $piece.Substring(2, $piece.Length - 4))).Append('</span></div>')
            if ($i + 1 -lt $pieces.Count) { $pieces[$i + 1] = $pieces[$i + 1].TrimStart(' ') }
        } elseif ($piece.StartsWith('`')) {
            [void]$html.Append('<code>').Append((ConvertTo-GuideText $piece.Trim('`'))).Append('</code>')
        } else {
            # What the source would show as literal marks is refused, not passed through (M8/T-NITS).
            if ($piece.Contains('`')) { throw "guides: a backtick that opens no code span: $Text" }
            $piece = ConvertTo-GuideText $piece
            # A link's target goes into an attribute: only https, an anchor or a relative path, and no quote.
            foreach ($target in [regex]::Matches($piece, '\[[^\]]+\]\(([^)\s]+)\)') | ForEach-Object { $_.Groups[1].Value }) {
                if ($target -match '["''<>]' -or ($target -match '^[A-Za-z][A-Za-z0-9+.-]*:' -and $target -notmatch '^https://')) { throw "guides: a link target that is not https, an anchor or a relative path: $target" }
            }
            $piece = [regex]::Replace($piece, '\[([^\]]+)\]\(([^)\s]+)\)', '<a href="$2">$1</a>')
            if ($piece.Contains('](')) { throw "guides: a link that is not [text](target) with no space in the target: $Text" }
            # Bold may reach across a code span ("**`passed` must be 0.**"): each ** switches it on or off.
            $parts = $piece.Split('**')
            for ($j = 0; $j -lt $parts.Count; $j++) {
                if ($j -gt 0) { [void]$html.Append($(if ($bold) { '</b>' } else { '<b>' })); $bold = -not $bold }
                [void]$html.Append($parts[$j])
            }
        }
    }
    if ($bold) { throw "guides: a ** is not closed in: $Text" }
    return $html.ToString()
}

# The source as blocks: runs of lines between empty lines; a fenced block is one block whatever it holds.
function Split-GuideBlocks([string]$Source) {
    $blocks = [Collections.Generic.List[string[]]]::new()
    $now = [Collections.Generic.List[string]]::new()
    $fenced = $false
    foreach ($line in $Source.Replace("`r`n", "`n").Split("`n")) {
        if ($line.StartsWith('```')) { $fenced = -not $fenced }
        if ($line.Trim().Length -eq 0 -and -not $fenced) {
            if ($now.Count -gt 0) { $blocks.Add($now.ToArray()); $now.Clear() }
            continue
        }
        $now.Add($line)
    }
    if ($fenced) { throw 'guides: a fenced block (```) is not closed.' }
    if ($now.Count -gt 0) { $blocks.Add($now.ToArray()) }
    return , $blocks
}

function Split-GuideRow([string]$Line) {
    $inner = $Line.Trim()
    if (-not ($inner.StartsWith('|') -and $inner.EndsWith('|'))) { throw "guides: a table row must start and end with |: $Line" }
    return @($inner.Substring(1, $inner.Length - 2).Split('|') | ForEach-Object { $_.Trim() })
}

# "## 3. Title {#id nav="3 Label"}" -> its parts. A section without an anchor cannot be linked from the navigation.
function Read-GuideHeading([string]$Line) {
    $m = [regex]::Match($Line, '^## (?:(\d+)\. )?(.+?) \{#([a-z][a-z0-9-]*) nav="([^"]+)"\}$')
    if (-not $m.Success) { throw "guides: a section must read '## [N. ]Title {#id nav=""Label""}': $Line" }
    return @{ Number = $m.Groups[1].Value; Title = $m.Groups[2].Value; Id = $m.Groups[3].Value; Nav = $m.Groups[4].Value }
}

# The body of a page (<main> ... </main>) from a guide's source.
function ConvertTo-GuideHtml([string]$Source, [string]$Badge) {
    $blocks = Split-GuideBlocks $Source
    if ($blocks.Count -lt 2 -or -not $blocks[0][0].StartsWith('# ') -or -not $blocks[1][0].StartsWith('{sub} ')) {
        throw 'guides: a source starts with "# Title" and, after an empty line, a "{sub} ..." paragraph.'
    }
    $out = [Collections.Generic.List[string]]::new()
    $nav = @($blocks | Where-Object { $_[0].StartsWith('## ') } | ForEach-Object { $h = Read-GuideHeading $_[0]; '<a href="#{0}">{1}</a>' -f $h.Id, (ConvertTo-GuideText $h.Nav) }) -join ''
    $out.Add('<main>')
    $out.Add('<header>')
    $out.Add('  <div class="titlerow"><p class="title">RELIGHT</p><span class="badge">' + (ConvertTo-GuideText $Badge) + '</span></div>')
    $out.Add('  <p class="tagline">' + (ConvertTo-GuideInline $blocks[0][0].Substring(2)) + '</p>')
    $out.Add('  <p class="sub">' + (ConvertTo-GuideInline (($blocks[1] -join ' ').Substring(6))) + '</p>')
    $out.Add('  <p class="progress">Progress: <b id="count">0</b> of <b id="total">0</b> steps ticked · <button class="reset" id="reset" type="button">Clear ticks</button></p>')
    $out.Add('</header>')
    $out.Add("<nav>$nav</nav>")
    for ($b = 2; $b -lt $blocks.Count; $b++) {
        $lines = $blocks[$b]
        $first = $lines[0]
        if ($first.StartsWith('{md} ')) { continue }
        if ($first.StartsWith('# ')) { throw "guides: only one '# Title': $first" }
        if ($first.StartsWith('## ')) {
            $h = Read-GuideHeading $first
            $number = if ($h.Number) { '<span class="num">' + $h.Number + '</span>' } else { '' }
            $out.Add('')
            $out.Add('<h2 id="' + $h.Id + '">' + $number + (ConvertTo-GuideInline $h.Title) + '</h2>')
        } elseif ($first.StartsWith('### ')) {
            $out.Add('<h3>' + (ConvertTo-GuideInline $first.Substring(4)) + '</h3>')
        } elseif ($first.StartsWith('```')) {
            # A fenced block is a paragraph of its own: opened, at least one line, closed, then an empty line.
            if ($lines.Count -lt 3 -or $lines[-1] -ne '```' -or @($lines[1..($lines.Count - 2)] | Where-Object { $_.StartsWith('```') }).Count -gt 0) {
                throw "guides: a fenced block holds at least one line and is followed by an empty line: $first"
            }
            foreach ($line in $lines[1..($lines.Count - 2)]) {
                if ($line.Trim().Length -gt 0) { $out.Add('<div class="cmd"><span>' + (ConvertTo-GuideText $line) + '</span></div>') }
            }
        } elseif ($first.StartsWith('|')) {
            $heads = @(Split-GuideRow $first)
            if ($lines.Count -lt 3 -or $lines[1] -notmatch '^\|(\s*:?-+:?\s*\|)+$') { throw "guides: a table needs its |---| line and a row: $first" }
            $steps = $heads[0] -eq '#'
            $class = if ($steps) { 'steps' } else { 'ref' }
            $tick = if ($steps) { '<th></th>' } else { '' }
            $out.Add('<table class="' + $class + '"><thead><tr>' + $tick + (($heads | ForEach-Object { '<th>' + (ConvertTo-GuideInline $_) + '</th>' }) -join '') + '</tr></thead><tbody>')
            foreach ($line in $lines[2..($lines.Count - 1)]) {
                $cells = @(Split-GuideRow $line)
                if ($cells.Count -ne $heads.Count) { throw "guides: a row with $($cells.Count) cells in a table of $($heads.Count) columns: $line" }
                if ($steps) {
                    if ($cells[0] -notmatch '^\d+\.\d+$') { throw "guides: a step is numbered like 3.1, not '$($cells[0])': $line" }
                    $row = '<td><input type="checkbox" aria-label="Step ' + $cells[0] + ' done"></td><td class="n">' + $cells[0] + '</td>'
                    $row += ($cells[1..($cells.Count - 1)] | ForEach-Object { '<td>' + (ConvertTo-GuideInline $_) + '</td>' }) -join ''
                } else {
                    $row = ($cells | ForEach-Object { '<td>' + (ConvertTo-GuideInline $_) + '</td>' }) -join ''
                }
                $out.Add("<tr>$row</tr>")
            }
            $out.Add('</tbody></table>')
        } elseif ($first.StartsWith('>')) {
            $text = @($lines | ForEach-Object { if (-not $_.StartsWith('>')) { throw "guides: every line of a quote starts with >: $_" }; $_.Substring(1).Trim() })
            $kind = [regex]::Match($text[0], '^\[!([A-Z]+)\]$')
            if (-not $kind.Success -and $text[0].StartsWith('[!')) { throw "guides: a box's [!NOTE], [!WARN] or [!STOP] stands alone on its first line, in capitals: $($text[0])" }
            if ($kind.Success) {
                $class = @{ NOTE = 'note'; WARN = 'warn'; STOP = 'stop' }[$kind.Groups[1].Value]
                if (-not $class) { throw "guides: a box is [!NOTE], [!WARN] or [!STOP], not $($text[0])" }
                $out.Add('<div class="' + $class + '">' + (ConvertTo-GuideInline (($text | Select-Object -Skip 1) -join ' ')) + '</div>')
            } else {
                $out.Add('<blockquote>' + (ConvertTo-GuideInline ($text -join ' ')) + '</blockquote>')
            }
        } elseif ($first.StartsWith('- ')) {
            $items = [Collections.Generic.List[string]]::new()
            foreach ($line in $lines) {
                if ($line.StartsWith('- ')) { $items.Add($line.Substring(2).Trim()) }
                elseif ($line.StartsWith('  ')) { $items[$items.Count - 1] += ' ' + $line.Trim() }
                else { throw "guides: a list item goes on with two spaces: $line" }
            }
            $out.Add('<ul>')
            foreach ($item in $items) { $out.Add('<li>' + (ConvertTo-GuideInline $item) + '</li>') }
            $out.Add('</ul>')
        } elseif ($first.StartsWith('<!--')) {
            if (-not $lines[-1].TrimEnd().EndsWith('-->')) { throw "guides: a comment paragraph ends with -->: $first" }
            $whole = ($lines -join "`n").TrimEnd()
            if ($whole.IndexOf('-->', [StringComparison]::Ordinal) -ne $whole.Length - 3) { throw "guides: a comment paragraph is one comment and nothing else: $first" }
            $out.Add($lines -join "`n")
        } elseif ($first.StartsWith('{foot} ')) {
            $out.Add('')
            $out.Add('<p class="foot">' + (ConvertTo-GuideInline (($lines -join ' ').Substring(7))) + '</p>')
        } elseif ($first -match '^\{[a-z]+\}') {
            throw "guides: unknown mark at the start of a paragraph: $first"
        } elseif ($first -match '^(#|\d+\. |\* |\+ )') {
            throw "guides: headings are # to ###, lists start with '- ', steps go in a table: $first"
        } else {
            $out.Add('<p>' + (ConvertTo-GuideInline (($lines | ForEach-Object { $_.Trim() }) -join ' ')) + '</p>')
        }
    }
    $out.Add('</main>')
    return ($out -join "`n") + "`n"
}

# The plain Markdown of a guide: the source without what only the page needs.
function ConvertTo-GuideMarkdown([string]$Source) {
    $out = [Collections.Generic.List[string]]::new()
    foreach ($lines in (Split-GuideBlocks $Source)) {
        $first = $lines[0]
        if ($first.StartsWith('{sub} ') -or $first.StartsWith('{foot} ')) { continue }
        if ($first.StartsWith('```')) { $out.Add($lines -join "`n"); continue }
        $block = @($lines)
        if ($first.StartsWith('{md} ')) { $block[0] = $first.Substring(5) }
        elseif ($first.StartsWith('## ')) { $h = Read-GuideHeading $first; $block[0] = '## ' + $(if ($h.Number) { $h.Number + '. ' } else { '' }) + $h.Title }
        elseif ($first -match '^>\s*\[![A-Z]+\]\s*$') { $block = @($block | Select-Object -Skip 1) }
        # A command box is inline code in Markdown.
        $out.Add((($block | ForEach-Object { [regex]::Replace($_, '``(.+?)``', '`$1`') }) -join "`n"))
    }
    return ($out -join "`n`n") + "`n"
}

if ($NoRun) { return }

$head = Read-Part 'head.html'
$tail = Read-Part 'tail.html'
$stale = @()
foreach ($name in $guides.Keys) {
    $guide = $guides[$name]
    $pageHead = Set-Placeholder $head '{{title}}' $guide.Title 'head.html'
    $pageHead = Set-Placeholder $pageHead '{{brand}}' $guide.Brand 'head.html'
    $pageTail = Set-Placeholder $tail '{{key}}' "relight-guide-1.0.0-$name" 'tail.html'
    $source = Read-Part "$name.md"
    try {
        $body = ConvertTo-GuideHtml $source $guide.Badge
        $markdown = ConvertTo-GuideMarkdown $source
    } catch { throw "guides: docs/guides/src/$name.md: $_" }
    # A page that loads anything from the network is not a page for offline use.
    foreach ($banned in '<script src', '<link ', '@import', 'url(', '<img ', '<iframe') {
        if (($pageHead + $body + $pageTail).Contains($banned, [StringComparison]::OrdinalIgnoreCase)) { throw "guides: $name.html would hold '$banned': the pages must be self-contained." }
    }
    $built = [ordered]@{ "$name.html" = $pageHead + $body + $pageTail; "$name.md" = $markdown }
    foreach ($file in $built.Keys) {
        $target = Join-Path $folder $file
        if ($Check) {
            $now = if (Test-Path -LiteralPath $target) { [IO.File]::ReadAllText($target, $utf8).Replace("`r`n", "`n") } else { $null }
            if (-not [string]::Equals($now, $built[$file], [StringComparison]::Ordinal)) { $stale += "docs/guides/$file" }   # ordinal: -cne ignores invisible characters
        } else {
            [IO.File]::WriteAllText($target, $built[$file], $utf8)
            Write-Output ("docs/guides/{0}  {1} bytes" -f $file, $utf8.GetByteCount($built[$file]))
        }
    }
}
if ($Check) {
    if ($stale.Count -gt 0) {
        $stale | ForEach-Object { Write-Output "$_ is not what docs/guides/src builds. Run: pwsh eng/guides.ps1 (and change the source, not the built file)" }
        exit 1
    }
    Write-Output "$($guides.Count) guides (a page and a Markdown file each) are what their sources build."
}
exit 0
