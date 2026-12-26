# Builds the user guide: docs/manual/guide.md -> release/ScoreShaper-Guide.html, one self-contained page (styles,
# table of contents and screenshots inside), opened by Help -> User guide and shipped in the zip.
# Run from the repository folder:  pwsh release/make-manual.ps1   (uses PowerShell 7's built-in Markdown reader)
# A file that cannot be read or written stops the script, so a release never packs an old or incomplete guide.
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$source = Join-Path $repository 'docs\manual\guide.md'
$target = Join-Path $PSScriptRoot 'ScoreShaper-Guide.html'
$images = Join-Path $PSScriptRoot 'images'

$body = (ConvertFrom-Markdown -Path $source).Html

$version = ([xml](Get-Content (Join-Path $repository 'Directory.Build.props'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1

# Screenshots become data addresses, so the page needs no other files. A picture must carry the guide's version in
# its file name (for example guide-1.2.2-start.png) and an alt text, so an old picture fails the build.
$body = [regex]::Replace($body, '<img src="images/([^"]+)"([^>]*?)alt="([^"]*)"', {
    param($match)
    $name = $match.Groups[1].Value
    if (-not $name.Contains("-$version")) {
        throw "Picture '$name' does not carry version $version in its name: take it again from this version."
    }
    if ([string]::IsNullOrWhiteSpace($match.Groups[3].Value)) {
        throw "Picture '$name' has no alt text."
    }
    $bytes = [IO.File]::ReadAllBytes((Join-Path $images $name))
    '<img src="data:image/png;base64,' + [Convert]::ToBase64String($bytes) + '"' + $match.Groups[2].Value + 'alt="' + $match.Groups[3].Value + '"'
})
if ($body -match 'src="images/') {
    throw 'A picture in the guide is missing its alt text.'
}

# Every chapter gets a line in the table of contents and a link back to it; the headings under a chapter are a second level.
$contents = [Text.StringBuilder]::new()
$script:chapterOpen = $false
$script:sectionsOpen = $false
$body = [regex]::Replace($body, '<h([23]) id="([^"]*)">(.+?)</h\1>', {
    param($match)
    $level = $match.Groups[1].Value
    $id = $match.Groups[2].Value
    $title = $match.Groups[3].Value
    if ($level -eq '3') {
        if (-not $script:sectionsOpen) { [void]$contents.Append('<ul>'); $script:sectionsOpen = $true }
        [void]$contents.Append("<li><a href=`"#$id`">$title</a></li>")
        return $match.Value
    }
    if ($script:sectionsOpen) { [void]$contents.Append('</ul>'); $script:sectionsOpen = $false }
    if ($script:chapterOpen) { [void]$contents.Append('</li>') }
    [void]$contents.Append("<li><a href=`"#$id`">$title</a>")
    $script:chapterOpen = $true
    "<h2 id=`"$id`">$title <a class=`"top`" href=`"#contents`">Contents</a></h2>"
})
if ($script:sectionsOpen) { [void]$contents.Append('</ul>') }
if ($script:chapterOpen) { [void]$contents.Append('</li>') }
if ($contents.Length -eq 0) {
    $index = 0
    $body = [regex]::Replace($body, '<h2>(.+?)</h2>', {
        param($match)
        $script:index++
        [void]$contents.Append("<li><a href=`"#chapter-$script:index`">$($match.Groups[1].Value)</a></li>")
        "<h2 id=`"chapter-$script:index`">$($match.Groups[1].Value)</h2>"
    })
}

$page = @"
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>ScoreShaper user guide</title>
<style>
:root { --text: #1b1b1f; --muted: #5d5d66; --line: #d9d9e0; --accent: #0067c0; --note: #eef5fc; --page: #ffffff; }
@media (prefers-color-scheme: dark) {
  :root { --text: #ececf1; --muted: #a9a9b3; --line: #3a3a42; --accent: #60a5fa; --note: #1c2a3a; --page: #17171b; }
}
body { margin: 0; background: var(--page); color: var(--text); font: 16px/1.6 "Segoe UI", system-ui, sans-serif; }
main { max-width: 860px; margin: 0 auto; padding: 32px 24px 64px; }
h1 { font-size: 2.1em; margin: 0 0 4px; }
h2 { margin-top: 2.2em; padding-top: 0.6em; border-top: 1px solid var(--line); }
h3 { margin-top: 1.6em; }
a { color: var(--accent); }
img { max-width: 100%; border: 1px solid var(--line); border-radius: 8px; }
code { background: var(--note); padding: 1px 5px; border-radius: 4px; font-family: "Cascadia Mono", Consolas, monospace; font-size: 0.9em; }
blockquote { margin: 1em 0; padding: 10px 16px; background: var(--note); border-left: 4px solid var(--accent); border-radius: 4px; }
.version { color: var(--muted); margin-bottom: 1.5em; }
nav { background: var(--note); border-radius: 8px; padding: 12px 20px; margin: 1.5em 0; }
nav ol { margin: 6px 0 0; padding-left: 22px; columns: 2; }
nav ul { margin: 2px 0 6px; padding-left: 18px; font-size: 0.92em; }
.top { float: right; font-size: 0.45em; font-weight: normal; }
@media (max-width: 640px) { nav ol { columns: 1; } }
@media print { nav, .top { display: none; } h2 { break-before: page; border-top: none; } body { font-size: 11pt; } }
</style>
</head>
<body>
<main>
<div class="version">Version $version</div>
<nav id="contents"><strong>Contents</strong><ol>$($contents.ToString())</ol></nav>
$body
</main>
</body>
</html>
"@
# The heading of the guide comes first, above the version and contents.
$page = [regex]::Replace($page, '(<main>\s*)(<div class="version">.*?</div>\s*<nav[^>]*>.*?</nav>\s*)(<h1[^>]*>.*?</h1>)', '$1$3$2', 'Singleline')
[IO.File]::WriteAllText($target, $page.Replace("`r`n", "`n").Replace("`n", "`r`n"), (New-Object Text.UTF8Encoding $false))
"made $target ($([math]::Round((Get-Item $target).Length / 1KB)) KB)"
