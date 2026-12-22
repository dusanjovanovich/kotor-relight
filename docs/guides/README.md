# Guides for your graphics card

There are three guides for Relight 1.3.0, one for each family of graphics cards. Each takes you from the download
to a checked install in the same nine sections; only section 5, "Your card", and a few lines of the
troubleshooting differ.

| Your graphics card | Guide | As a page |
|---|---|---|
| Intel: Arc, and older Intel graphics (Iris Xe, UHD Graphics) | [intel.md](intel.md) | [intel.html](intel.html) |
| AMD Radeon | [amd.md](amd.md) | [amd.html](amd.html) |
| NVIDIA GeForce | [nvidia.md](nvidia.md) | [nvidia.html](nvidia.html) |

The Markdown and the HTML say the same. The HTML pages add tick boxes and copy buttons, load nothing from the
internet, and are in the release zip, `relight-1.3.0-win-x64.zip`, in the folder `guides`.

**Which card do I have?** Run `.\relight doctor`: its line "Graphics card" names every card in the PC, and it
changes nothing. On a laptop with two, follow the guide of the card the game runs on. To choose it: Settings,
System, Display, Graphics, add `swkotor.exe`, and pick "High performance" for the second chip.

**What has been tested.** Only Intel Arc, on one PC: the maintainer's laptop with Windows 11, where 1.3.0's
test build passed its check on 2026-12-22. Older Intel graphics, AMD, NVIDIA, Windows 10 and other mods next to Relight are not yet
tried, so a report from you helps even when everything works (section 8 of each guide). What ran where is in
[testing.md](../testing.md#what-was-tested-where); the known limits in
[known issues](../known-issues.md#known-limits-of-130); what antivirus scanners say in
[security.md](../security.md#what-antivirus-scanners-say-about-relight).

## For maintainers

Each guide has one source, `src/<card>.md`. `eng/guides.ps1` builds `<card>.md` and `<card>.html` from it; the
page is `src/head.html` (styles), the body and `src/tail.html` (script), with the title, accent colour and tick-box
key set per guide. The built files are committed and `eng/pack.ps1` copies the pages into the zip. **Change the
source, never a built file**: the check fails on a stale one.

```
pwsh eng/guides.ps1          build the six files
pwsh eng/guides.ps1 -Check   exit 1 when a built file is stale (part of eng/check.ps1 and eng/docs-check.ps1)
pwsh eng/guides-test.ps1     the converter's own tests (part of eng/check.ps1)
```

The source is Markdown with a few conventions for what Markdown lacks:

| In the source | On the page | In the Markdown |
|---|---|---|
| `# Title`, then a paragraph starting `{sub}` | The tagline and the line under it | The title; `{sub}` left out |
| A paragraph starting `{md}` | Left out | The paragraph, without the mark |
| A paragraph starting `{foot}` | The foot line | Left out |
| `## 3. Title {#id nav="3 Label"}` | A section with anchor `id`, badge 3 and `3 Label` in the navigation | `## 3. Title` |
| A table whose first column is `#` | A step table with a tick box per row (steps numbered like 3.1) | The table |
| Any other table | A reference table | The table |
| Double backticks around a command, in a table cell | A command box with a copy button | Inline code |
| A fenced block | One command box per line | The block |
| A quote whose first line is `> [!NOTE]`, `> [!WARN]` or `> [!STOP]` | A note, warning or stop box | A plain quote, without that line |
| A quote without such a line | A quotation | The same |
| A paragraph that is only an HTML comment | Kept | Kept |

Inline there is `code`, `**bold**` and Markdown links, written as seen from `docs/guides`. Everything else is text,
escaped on the page. A mistake in a source stops the build with a sentence saying what is wrong.

The three guides share their wording except where the card matters: change a shared step in all three.
`eng/guides-dump-test.ps1` checks that the crash-dump commands are the same in all three, and runs them on CI's
Windows machine.
