#!/usr/bin/env pwsh
# Tests for eng/guides.ps1: the small converter that makes a guide's page (HTML) and its plain Markdown from one
# source (docs/guides/src/<card>.md). Each convention of the source is held to the exact text it becomes.
#   pwsh -NoProfile -File eng/guides-test.ps1
. "$PSScriptRoot/guides.ps1" -NoRun
$bad = @()
function Expect { param([bool]$Ok, [string]$What) if (-not $Ok) { $script:bad += $What } }
function Same { param([string]$Got, [string]$Want, [string]$What) if ($Got -cne $Want) { $script:bad += "${What}:`n      wanted: $Want`n      got:    $Got" } }
function Refused { param([scriptblock]$Action, [string]$Says, [string]$What)
    try { & $Action | Out-Null; $script:bad += "$What was not refused" } catch { if (-not "$_".Contains($Says)) { $script:bad += "$What was refused with other words: $_" } }
}

# Inline text: code, bold (also across code), links, and the three characters HTML needs escaped, in text and in code.
Same (ConvertTo-GuideInline 'Run `.\relight status` now') 'Run <code>.\relight status</code> now' 'inline code'
Same (ConvertTo-GuideInline 'a < b & c > d, `x<y>&z`') 'a &lt; b &amp; c &gt; d, <code>x&lt;y&gt;&amp;z</code>' 'escaping in text and in code'
Same (ConvertTo-GuideInline '**First, always:** run it **before `x` again**.') '<b>First, always:</b> run it <b>before <code>x</code> again</b>.' 'bold, also across code'
Same (ConvertTo-GuideInline 'See [the page](https://example.org/a?b=1&c=2) and `[not a link](x)`.') 'See <a href="https://example.org/a?b=1&amp;c=2">the page</a> and <code>[not a link](x)</code>.' 'a link; none inside code'
Same (ConvertTo-GuideInline 'Run: ``.\relight install --resolution 1920x1080`` Read the plan.') 'Run:<div class="cmd"><span>.\relight install --resolution 1920x1080</span></div>Read the plan.' 'a command box in a cell'
Same (ConvertTo-GuideInline '``Get-Item "a<b>"`` ``second``') '<div class="cmd"><span>Get-Item "a&lt;b&gt;"</span></div><div class="cmd"><span>second</span></div>' 'two command boxes, escaped'
Refused { ConvertTo-GuideInline 'an **open bold' } 'not closed' 'an unclosed **'
Refused { ConvertTo-GuideInline 'a lone ` backtick' } 'opens no code span' 'a lone backtick'
Refused { ConvertTo-GuideInline 'see [the page](' } 'not [text](target)' 'a link with no target'
Refused { ConvertTo-GuideInline 'see [the page](a b.md)' } 'not [text](target)' 'a link target with a space'

$source = @'
# The title of the guide

{sub} Under the title, on the page only, with `code`.

{md} Only in the Markdown: [other](other.md).

## What it does {#does nav="What it does"}

A paragraph over
two lines, with <angle> & ampersand.

- **One.** First item
  goes on.
- Two.

> [!NOTE]
> A note over
> two lines.

> [!WARN]
> A warning.

> [!STOP]
> **Stop.** Do not.

> A plain quotation.

## 1. Get the files {#files nav="1 Files"}

| # | Do | What you should see |
|---|---|---|
| 1.1 | Run: ``.\relight --version`` | A version, `1.0.0`. |
| 1.2 | Look. | Fine. |

<!-- ANTIVIRUS -->

### A smaller heading

| Command | What it does |
|---|---|
| `.\relight uninstall` | Removes it. |

```
New-Item -Path 'HKLM:\a<b>' -Force
Remove-Item x
```

{foot} The foot · `guides`.

{md} ---

{md} The Markdown's last line.
'@

$html = ConvertTo-GuideHtml $source 'A card'
$wantHtml = @'
<main>
<header>
  <div class="titlerow"><p class="title">RELIGHT</p><span class="badge">A card</span></div>
  <p class="tagline">The title of the guide</p>
  <p class="sub">Under the title, on the page only, with <code>code</code>.</p>
  <p class="progress">Progress: <b id="count">0</b> of <b id="total">0</b> steps ticked · <button class="reset" id="reset" type="button">Clear ticks</button></p>
</header>
<nav><a href="#does">What it does</a><a href="#files">1 Files</a></nav>

<h2 id="does">What it does</h2>
<p>A paragraph over two lines, with &lt;angle&gt; &amp; ampersand.</p>
<ul>
<li><b>One.</b> First item goes on.</li>
<li>Two.</li>
</ul>
<div class="note">A note over two lines.</div>
<div class="warn">A warning.</div>
<div class="stop"><b>Stop.</b> Do not.</div>
<blockquote>A plain quotation.</blockquote>

<h2 id="files"><span class="num">1</span>Get the files</h2>
<table class="steps"><thead><tr><th></th><th>#</th><th>Do</th><th>What you should see</th></tr></thead><tbody>
<tr><td><input type="checkbox" aria-label="Step 1.1 done"></td><td class="n">1.1</td><td>Run:<div class="cmd"><span>.\relight --version</span></div></td><td>A version, <code>1.0.0</code>.</td></tr>
<tr><td><input type="checkbox" aria-label="Step 1.2 done"></td><td class="n">1.2</td><td>Look.</td><td>Fine.</td></tr>
</tbody></table>
<!-- ANTIVIRUS -->
<h3>A smaller heading</h3>
<table class="ref"><thead><tr><th>Command</th><th>What it does</th></tr></thead><tbody>
<tr><td><code>.\relight uninstall</code></td><td>Removes it.</td></tr>
</tbody></table>
<div class="cmd"><span>New-Item -Path 'HKLM:\a&lt;b&gt;' -Force</span></div>
<div class="cmd"><span>Remove-Item x</span></div>

<p class="foot">The foot · <code>guides</code>.</p>
</main>

'@
Same $html $wantHtml.Replace("`r`n", "`n") 'the page made from a source with every convention'

$markdown = ConvertTo-GuideMarkdown $source
$wantMarkdown = @'
# The title of the guide

Only in the Markdown: [other](other.md).

## What it does

A paragraph over
two lines, with <angle> & ampersand.

- **One.** First item
  goes on.
- Two.

> A note over
> two lines.

> A warning.

> **Stop.** Do not.

> A plain quotation.

## 1. Get the files

| # | Do | What you should see |
|---|---|---|
| 1.1 | Run: `.\relight --version` | A version, `1.0.0`. |
| 1.2 | Look. | Fine. |

<!-- ANTIVIRUS -->

### A smaller heading

| Command | What it does |
|---|---|
| `.\relight uninstall` | Removes it. |

```
New-Item -Path 'HKLM:\a<b>' -Force
Remove-Item x
```

---

The Markdown's last line.

'@
Same $markdown $wantMarkdown.Replace("`r`n", "`n") 'the Markdown made from the same source'
Expect (-not $markdown.Contains('{')) 'a mark of the source ({sub}, {#id ...}) is left in the Markdown'
Expect (-not $markdown.Contains('[!')) 'a box mark is left in the Markdown'

# Mistakes in a source are refused with a sentence, not built into a page.
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n## No anchor" 'x' } "must read '## [N. ]Title {#id" 'a section without its anchor'
Refused { ConvertTo-GuideHtml "No title`n`n{sub} s" 'x' } 'starts with "# Title"' 'a source without a title'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n> [!DANGER]`n> x" 'x' } '[!NOTE], [!WARN] or [!STOP]' 'an unknown box'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n| # | Do |`n|---|---|`n| one | x |" 'x' } 'numbered like 3.1' 'a step without its number'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n| A | B |`n|---|---|`n| only one |" 'x' } 'cells in a table of' 'a row with a cell missing'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n``````n never closed" 'x' } 'not closed' 'an unclosed fenced block'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n{html} x" 'x' } 'unknown mark' 'an unknown paragraph mark'
$fence = '```'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n$fence`n$fence" 'x' } 'at least one line' 'an empty fenced block'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n$fence`nrun it`n$fence`nText right after." 'x' } 'followed by an empty line' 'text right after a closing fence'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n> [!NOTE] on one line" 'x' } 'stands alone on its first line' 'a box marker with text on its line'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n> [!note]`n> x" 'x' } 'stands alone on its first line' 'a box marker in lower case'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n#### Too deep" 'x' } 'headings are # to ###' 'a #### heading'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n1. First" 'x' } 'lists start with' 'a numbered list'
Refused { ConvertTo-GuideHtml "# T`n`n{sub} s`n`n* Star" 'x' } 'lists start with' 'a star list'

# The real guides: the same sections in the same order in the page's navigation, the page and the Markdown; and
# every command of the page is in the Markdown (the two can no longer drift: they are built from one text).
foreach ($name in $guides.Keys) {
    $real = Read-Part "$name.md"
    $page = ConvertTo-GuideHtml $real $guides[$name].Badge
    $text = ConvertTo-GuideMarkdown $real
    $navCount = [regex]::Matches($page, '<a href="#[a-z0-9-]+">').Count
    $h2Page = [regex]::Matches($page, '<h2 id="').Count
    $h2Text = [regex]::Matches($text, '(?m)^## ').Count
    Expect ($navCount -eq $h2Page -and $h2Page -eq $h2Text -and $h2Page -ge 9) "${name}: $navCount navigation entries, $h2Page sections on the page, $h2Text in the Markdown"
    foreach ($m in [regex]::Matches($page, '<div class="cmd"><span>(.*?)</span></div>')) {
        $command = $m.Groups[1].Value.Replace('&lt;', '<').Replace('&gt;', '>').Replace('&amp;', '&')
        if (-not $text.Contains($command)) { $bad += "${name}: the command '$command' is on the page and not in the Markdown" }
    }
    $numbers = @([regex]::Matches($page, '<span class="num">(\d+)</span>') | ForEach-Object { [int]$_.Groups[1].Value })
    Expect (($numbers -join ',') -eq ((1..$numbers.Count) -join ',')) "${name}: the sections are numbered $($numbers -join ','), not 1 to $($numbers.Count)"
    foreach ($m in [regex]::Matches($page, '<h2 id="[a-z0-9-]+"><span class="num">(\d+)</span>.*?(?=<h2 |</main>)', 'Singleline')) {
        foreach ($step in [regex]::Matches($m.Value, 'aria-label="Step (\d+)\.\d+ done"')) {
            if ($step.Groups[1].Value -ne $m.Groups[1].Value) { $bad += "${name}: step $($step.Value) stands in section $($m.Groups[1].Value)" }
        }
    }
}

if ($bad.Count -gt 0) {
    Write-Output 'guides-test: FAILED'
    $bad | ForEach-Object { Write-Output "  $_" }
    exit 1
}
Write-Output 'guides-test: all passed'
exit 0
