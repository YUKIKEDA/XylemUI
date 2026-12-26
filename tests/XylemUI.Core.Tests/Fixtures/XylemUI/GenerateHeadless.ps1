# Makes xylemui.xml, Chrome's results for the layout tests in html/ (design §3.2, rows L3 and Q36), without gentest's download:
# it opens each page in the headless shell of Chrome for Testing, reads the boxes with the getTestData() of Taffy's gentest
# (scripts/gentest/test_helper.js), and writes them as gentest's generate_test does (scripts/gentest/src/main.rs, 556-924). Only
# the border-box, left-to-right variant is kept, as Generate.ps1 keeps. The same engine gives the same numbers as gentest, and
# nobody has to fetch Chrome and ChromeDriver (about 500 MB) for it. Run with -Check to write nothing and compare what it makes
# with xylemui.xml, test by test.
#   ./tests/XylemUI.Core.Tests/Fixtures/XylemUI/GenerateHeadless.ps1 -Taffy <a checkout of https://github.com/DioxusLabs/taffy> `
#       -Chrome <chrome-headless-shell.exe of Chrome for Testing> -Work <an empty folder> [-Check]
# The work folder takes copies of the pages, of gentest's helper, and the shell's profile; delete it afterwards.
param(
    [Parameter(Mandatory = $true)][string]$Taffy,
    [Parameter(Mandatory = $true)][string]$Chrome,
    [Parameter(Mandatory = $true)][string]$Work,
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
$invariant = [System.Globalization.CultureInfo]::InvariantCulture

# The pages load ../../scripts/gentest/test_helper.js and test_base_style.css, as in Taffy's tree.
$gentest = Join-Path $Work 'scripts/gentest'
$pages = Join-Path $Work 'test_fixtures/xylemui'
New-Item -ItemType Directory -Force $gentest, $pages | Out-Null
foreach ($file in 'test_helper.js', 'test_base_style.css') {
    Copy-Item -Force (Join-Path $Taffy "scripts/gentest/$file") $gentest
}

# One run of the headless shell opens an index page with each page in a frame of 800 x 600 (the window gentest's ChromeDriver
# opens), reads getTestData() from each once all are loaded, and puts the results, as JSON text, in an element that --dump-dom
# prints. Frames of file: pages may read each other only with --allow-file-access-from-files. A start of the shell per page took
# about 20 s on a loaded PC. gentest's helper does not read contain-intrinsic-size (design §3.2, "containment"), so the reader adds
# each element's contain-intrinsic-width and -height to the border-box, left-to-right description, which mirrors the elements.
$reader = @'
<script>
function addIntrinsic(element, node) {
  for (const [name, key] of [['containIntrinsicWidth', 'containIntrinsicWidth'], ['containIntrinsicHeight', 'containIntrinsicHeight']]) {
    const value = element.style[name];
    if (value && value !== 'none') node.style[key] = value;
  }
  Array.from(element.children).forEach((child, i) => addIntrinsic(child, node.children[i]));
}
addEventListener('load', () => {
  const out = {};
  for (const frame of document.querySelectorAll('iframe')) {
    try {
      const data = JSON.parse(frame.contentWindow.getTestData());
      addIntrinsic(frame.contentDocument.getElementById('test-root'), data.borderBoxLtrData);
      out[frame.dataset.name] = JSON.stringify(data);
    } catch (e) { out[frame.dataset.name] = 'error: ' + e; }
  }
  const p = document.createElement('pre');
  p.id = 'gentest-data';
  p.textContent = JSON.stringify(out);
  document.body.appendChild(p);
});
</script>
'@

function Format-F64([double]$value) {
    # Rust's Display of an f64: the shortest digits that read back, never in exponent form.
    $text = $value.ToString('R', $invariant)
    if ($text -match 'E') { $text = [decimal]::Parse($text, [System.Globalization.NumberStyles]::Float, $invariant).ToString($invariant) }
    return $text
}

function Format-F32([double]$value) {
    $text = ([float]$value).ToString('R', $invariant)
    if ($text -match 'E') { $text = [decimal]::Parse($text, [System.Globalization.NumberStyles]::Float, $invariant).ToString($invariant) }
    return $text
}

function Get-Dimension($obj) {
    if ($null -eq $obj -or $obj -isnot [System.Collections.IDictionary]) { return $null }
    $value = $obj['value']
    switch ($obj['unit']) {
        'auto' { return 'auto' }
        'max-content' { return 'max-content' }
        'min-content' { return 'min-content' }
        'fit-content' { return 'fit-content' }
        'stretch' { return 'stretch' }
        'content' { return 'content' }
        'fit-content-px' { return "fit-content($(Format-F64 $value)px)" }
        'fit-content-percent' { return "fit-content($(Format-F64 ($value * 100.0))%)" }
        'px' { return "$(Format-F64 $value)px" }
        'percent' { return "$(Format-F64 ($value * 100.0))%" }
        'fraction' { return "$(Format-F64 $value)fr" }
        default { throw "Unknown unit $($obj['unit'])." }
    }
}

function Get-StrAttr($value, $elide) {
    if ($value -is [string] -and $value -cne $elide) { return $value }
    return $null
}

function Get-NumAttr($value, $elide) {
    if (($value -is [long] -or $value -is [int] -or $value -is [double] -or $value -is [decimal]) -and ($null -eq $elide -or [double]$value -ne $elide)) {
        return Format-F64 ([double]$value)
    }
    return $null
}

function Get-DimAttr($value, $elide) {
    $attr = Get-Dimension $value
    if ($null -ne $attr -and $attr -cne $elide) { return $attr }
    return $null
}

function Get-GridAutoFlow($obj) {
    if ($obj -isnot [System.Collections.IDictionary]) { return $null }
    $flow = "$($obj['direction']) $($obj['algorithm'])"
    switch ($flow) {
        'row sparse' { return 'row' }
        'column sparse' { return 'column' }
        'row dense' { return 'row dense' }
        'column dense' { return 'column dense' }
        default { throw "Unknown grid-auto-flow $flow." }
    }
}

function Get-GridPosition($obj) {
    if ($obj -isnot [System.Collections.IDictionary]) { return $null }
    switch ($obj['kind']) {
        'auto' { return $null }
        'span' { return "span $(Format-F32 ([double]$obj['value']))" }
        'line' { return ([int][Math]::Truncate([float][double]$obj['value'])).ToString($invariant) }
        'named' { return [string]$obj['value'] }
        default { throw "Unknown grid position $($obj['kind'])." }
    }
}

function Get-Track($obj) {
    if ($obj -isnot [System.Collections.IDictionary]) { return $null }
    if ($obj['kind'] -eq 'scalar') { return Get-Dimension $obj }
    $arguments = @($obj['arguments'])
    switch ($obj['name']) {
        'fit-content' { return "fit-content($(Get-Dimension $arguments[0]))" }
        'minmax' { return "minmax($(Get-Dimension $arguments[0]),$(Get-Dimension $arguments[1]))" }
        'repeat' {
            $repetition = switch ($arguments[0]['unit']) {
                'auto-fill' { 'auto-fill' }
                'auto-fit' { 'auto-fit' }
                'integer' { ([int]$arguments[0]['value']).ToString($invariant) }
                default { throw "Unknown repetition $($arguments[0]['unit'])." }
            }
            $tracks = @($arguments | Select-Object -Skip 1 | ForEach-Object { Get-Track $_ })
            return "repeat($repetition, $($tracks -join ' '))"
        }
        default { throw "Unknown track function $($obj['name'])." }
    }
}

function Get-TrackList($value) {
    if ($value -isnot [System.Collections.IList]) { return $null }
    $items = @($value | ForEach-Object { Get-Track $_ })
    if ($items -contains $null) { return $null }
    return $items -join ' '
}

# xmlwriter 0.1 (gentest's writer) with two spaces of indent: each element on its own line, attributes on the element's line, a
# text on its own line, indented one level deeper than its element, and the element closed on the next line.
$script:out = [System.Text.StringBuilder]::new()
$script:depth = 0
$script:open = $false

function Write-Escaped([string]$text, [bool]$attribute) {
    $text = $text.Replace('&', '&amp;').Replace('<', '&lt;')
    if ($attribute) { $text = $text.Replace('"', '&quot;') } else { $text = $text.Replace('>', '&gt;') }
    [void]$script:out.Append($text)
}

function Start-Element([string]$name) {
    if ($script:open) { [void]$script:out.Append('>') }
    if ($script:out.Length -gt 0) { [void]$script:out.Append("`n") }
    [void]$script:out.Append(' ' * (2 * $script:depth)).Append('<').Append($name)
    $script:stack.Push(@{ Name = $name; Content = $false })
    $script:depth++
    $script:open = $true
}

function Write-Attribute([string]$name, $value) {
    if ($null -eq $value) { return }
    [void]$script:out.Append(' ').Append($name).Append('="')
    Write-Escaped ([string]$value) $true
    [void]$script:out.Append('"')
}

function Write-Text([string]$text) {
    if ($script:open) { [void]$script:out.Append('>'); $script:open = $false }
    [void]$script:out.Append("`n").Append(' ' * (2 * $script:depth))
    Write-Escaped $text $false
    $script:stack.Peek().Content = $true
}

function End-Element {
    $element = $script:stack.Pop()
    $script:depth--
    if ($script:open) {
        [void]$script:out.Append(' />')
        $script:open = $false
    }
    else {
        [void]$script:out.Append("`n").Append(' ' * (2 * $script:depth)).Append('</').Append($element.Name).Append('>')
    }
    if ($script:stack.Count -gt 0) { $script:stack.Peek().Content = $true }
}

function Write-Node($node) {
    $style = $node['style']
    $text = $node['textContent']
    Start-Element ($(if ($text -is [string]) { 'text' } else { 'div' }))
    Write-Attribute 'display' (Get-StrAttr $style['display'] $null)
    Write-Attribute 'box-sizing' (Get-StrAttr $style['boxSizing'] 'border-box')
    Write-Attribute 'direction' (Get-StrAttr $style['direction'] $null)
    Write-Attribute 'writing-mode' (Get-StrAttr $style['writingMode'] $null)
    Write-Attribute 'position' (Get-StrAttr $style['position'] 'static')
    Write-Attribute 'float' (Get-StrAttr $style['cssFloat'] $null)
    Write-Attribute 'clear' (Get-StrAttr $style['clear'] $null)
    Write-Attribute 'flex-direction' (Get-StrAttr $style['flexDirection'] 'row')
    Write-Attribute 'flex-wrap' (Get-StrAttr $style['flexWrap'] 'nowrap')
    Write-Attribute 'flex-line-count' (Get-NumAttr $style['flexLineCount'] 1.0)
    $overflowX = Get-StrAttr $style['overflowX'] 'visible'
    $overflowY = Get-StrAttr $style['overflowY'] 'visible'
    Write-Attribute 'overflow-x' $overflowX
    Write-Attribute 'overflow-y' $overflowY
    if ($null -ne $overflowX -or $null -ne $overflowY) { Write-Attribute 'scrollbar-width' (Get-NumAttr $style['scrollbarWidth'] $null) }
    Write-Attribute 'contain' (Get-StrAttr $style['contain'] 'none')
    Write-Attribute 'contain-intrinsic-width' (Get-StrAttr $style['containIntrinsicWidth'] 'none')
    Write-Attribute 'contain-intrinsic-height' (Get-StrAttr $style['containIntrinsicHeight'] 'none')
    Write-Attribute 'text-align' (Get-StrAttr $style['textAlign'] $null)
    Write-Attribute 'align-items' (Get-StrAttr $style['alignItems'] $null)
    Write-Attribute 'align-self' (Get-StrAttr $style['alignSelf'] $null)
    Write-Attribute 'justify-items' (Get-StrAttr $style['justifyItems'] $null)
    Write-Attribute 'justify-self' (Get-StrAttr $style['justifySelf'] $null)
    Write-Attribute 'align-content' (Get-StrAttr $style['alignContent'] $null)
    Write-Attribute 'justify-content' (Get-StrAttr $style['justifyContent'] $null)
    Write-Attribute 'flex-grow' (Get-NumAttr $style['flexGrow'] 0.0)
    Write-Attribute 'flex-shrink' (Get-NumAttr $style['flexShrink'] 1.0)
    Write-Attribute 'flex-basis' (Get-DimAttr $style['flexBasis'] 'auto')
    foreach ($pair in @(@('width', 'size', 'width'), @('height', 'size', 'height'), @('min-width', 'minSize', 'width'), @('min-height', 'minSize', 'height'), @('max-width', 'maxSize', 'width'), @('max-height', 'maxSize', 'height'))) {
        $group = $style[$pair[1]]
        Write-Attribute $pair[0] (Get-DimAttr $(if ($group -is [System.Collections.IDictionary]) { $group[$pair[2]] }) 'auto')
    }
    Write-Attribute 'aspect-ratio' (Get-NumAttr $style['aspectRatio'] $null)
    foreach ($pair in @(@('row-gap', 'gap', 'row'), @('column-gap', 'gap', 'column'))) {
        $group = $style[$pair[1]]
        Write-Attribute $pair[0] (Get-DimAttr $(if ($group -is [System.Collections.IDictionary]) { $group[$pair[2]] }) $null)
    }
    foreach ($box in 'margin', 'padding', 'border') {
        foreach ($side in 'top', 'left', 'bottom', 'right') {
            $group = $style[$box]
            Write-Attribute "$box-$side" (Get-DimAttr $(if ($group -is [System.Collections.IDictionary]) { $group[$side] }) $null)
        }
    }
    foreach ($side in 'top', 'left', 'bottom', 'right') {
        $group = $style['inset']
        Write-Attribute $side (Get-DimAttr $(if ($group -is [System.Collections.IDictionary]) { $group[$side] }) $null)
    }
    Write-Attribute 'grid-auto-flow' (Get-GridAutoFlow $style['gridAutoFlow'])
    Write-Attribute 'grid-template-rows' (Get-StrAttr $style['gridTemplateRows'] $null)
    Write-Attribute 'grid-template-columns' (Get-StrAttr $style['gridTemplateColumns'] $null)
    Write-Attribute 'grid-auto-rows' (Get-TrackList $style['gridAutoRows'])
    Write-Attribute 'grid-auto-columns' (Get-TrackList $style['gridAutoColumns'])
    Write-Attribute 'grid-row-start' (Get-GridPosition $style['gridRowStart'])
    Write-Attribute 'grid-row-end' (Get-GridPosition $style['gridRowEnd'])
    Write-Attribute 'grid-column-start' (Get-GridPosition $style['gridColumnStart'])
    Write-Attribute 'grid-column-end' (Get-GridPosition $style['gridColumnEnd'])
    if ($node['children'] -is [System.Collections.IList]) {
        foreach ($child in $node['children']) { Write-Node $child }
    }
    if ($text -is [string]) { Write-Text $text.Trim() }
    End-Element
}

function Write-Assertions($node, [bool]$rounding) {
    $layout = if ($rounding) { $node['smartRoundedLayout'] } else { $node['unroundedLayout'] }
    $naive = $node['naivelyRoundedLayout']
    $scrollable = { param($v) $v -is [string] -and $v -in 'hidden', 'scroll', 'auto' }
    Start-Element 'node'
    foreach ($name in 'x', 'y', 'width', 'height') { Write-Attribute $name (Format-F32 ([double]$layout[$name])) }
    if ((& $scrollable $node['style']['overflowX']) -or (& $scrollable $node['style']['overflowY'])) {
        $scrollWidth = [Math]::Max([float]([float][double]$layout['scrollWidth'] - [float][double]$naive['clientWidth']), [float]0)
        $scrollHeight = [Math]::Max([float]([float][double]$layout['scrollHeight'] - [float][double]$naive['clientHeight']), [float]0)
        Write-Attribute 'scroll_width' (Format-F32 $scrollWidth)
        Write-Attribute 'scroll_height' (Format-F32 $scrollHeight)
    }
    Write-Attribute 'resolved-rows' (Get-StrAttr $node['resolvedGridTemplateRows'] $null)
    Write-Attribute 'resolved-columns' (Get-StrAttr $node['resolvedGridTemplateColumns'] $null)
    if ($node['children'] -is [System.Collections.IList]) {
        foreach ($child in $node['children']) { Write-Assertions $child $rounding }
    }
    End-Element
}

function Get-Test([string]$name, $description) {
    $script:out = [System.Text.StringBuilder]::new()
    $script:depth = 0
    $script:open = $false
    $script:stack = [System.Collections.Stack]::new()
    $rounding = [bool]$description['useRounding']
    Start-Element 'test'
    Write-Attribute 'name' $name
    Write-Attribute 'use-rounding' ($(if ($rounding) { 'true' } else { 'false' }))
    Start-Element 'viewport'
    Write-Attribute 'width' (Get-Dimension $description['viewport']['width'])
    Write-Attribute 'height' (Get-Dimension $description['viewport']['height'])
    End-Element
    Start-Element 'input'
    Write-Node $description
    End-Element
    Start-Element 'expectations'
    Write-Assertions $description $rounding
    End-Element
    End-Element
    return $script:out.ToString()
}

# The shell's file has no version resource, so the shell is asked for it.
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$version = ((& $Chrome --version 2>$null | Out-String).Trim() -replace '^[^0-9]*', '')
$profile = Join-Path $Work 'profile'
$names = @()
# In the order of Generate.ps1, which sorts gentest's files by the test's name (the page's name and __border_box_ltr).
$frames = foreach ($page in Get-ChildItem (Join-Path $PSScriptRoot 'html') -Filter '*.html' | Where-Object { -not $_.Name.StartsWith('x') } | Sort-Object { "$($_.BaseName)__border_box_ltr" }) {
    Copy-Item $page.FullName $pages
    $names += $page.BaseName
    "<iframe data-name=`"$($page.BaseName)`" src=`"$($page.Name)`" width=`"800`" height=`"600`" style=`"border: 0; display: block;`"></iframe>"
}
$index = Join-Path $pages '_index.html'
Set-Content -Path $index -Value ("<!DOCTYPE html>`n<html><body style=`"margin: 0;`">`n" + ($frames -join "`n") + "`n$reader</body></html>`n") -Encoding utf8NoBOM -NoNewline
$uri = ([System.Uri](Resolve-Path $index).Path).AbsoluteUri
# The shell writes UTF-8; read in the console's code page, a zero-width space came back as two other characters.
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$dom = & $Chrome --headless --no-sandbox --disable-gpu --no-first-run --allow-file-access-from-files "--user-data-dir=$profile" --virtual-time-budget=30000 --dump-dom $uri 2>$null | Out-String
$match = [regex]::Match($dom, '<pre id="gentest-data">(.*?)</pre>', 'Singleline')
if (-not $match.Success) { throw 'No data from the index page.' }
$all = [System.Net.WebUtility]::HtmlDecode($match.Groups[1].Value) | ConvertFrom-Json -AsHashtable
$tests = foreach ($name in $names) {
    $json = $all[$name]
    if ($json -isnot [string] -or $json.StartsWith('error: ')) { throw "No data from $name.html: $json" }
    $data = $json | ConvertFrom-Json -AsHashtable
    Get-Test "$($name)__border_box_ltr" $data['borderBoxLtrData']
}

$content = "<tests source=`"Chrome for Testing $version, through the getTestData of Taffy's gentest in the headless shell`">`n" + ($tests -join "`n") + "`n</tests>`n"
$target = Join-Path $PSScriptRoot 'xylemui.xml'
if ($Check) { $target = Join-Path $Work 'xylemui.xml' }
Set-Content -Path $target -Value $content -Encoding utf8NoBOM -NoNewline
# The gate checks the XML's format too: unformatted, every test shows as changed (PR #134).
# With the repository's settings also when the file is in the work folder, outside the repository.
dotnet csharpier format --config-path (Join-Path $PSScriptRoot '../../../../.csharpierrc.json') $target
if ($LASTEXITCODE -ne 0) { throw 'CSharpier failed.' }
if ($Check) {
    $made = [regex]::Matches((Get-Content $target -Raw -Encoding utf8), '(?s)<test name="([^"]+)".*?</test>')
    $kept = @{}
    foreach ($m in [regex]::Matches((Get-Content (Join-Path $PSScriptRoot 'xylemui.xml') -Raw -Encoding utf8), '(?s)<test name="([^"]+)".*?</test>')) { $kept[$m.Groups[1].Value] = $m.Value }
    $same = 0
    foreach ($m in $made) {
        if ($kept[$m.Groups[1].Value] -ceq $m.Value) { $same++ } else { Write-Host "differs: $($m.Groups[1].Value)" }
    }
    Write-Host "xylemui: $same of $($made.Count) tests equal to xylemui.xml ($($kept.Count) there), from Chrome for Testing $version"
}
else {
    Write-Host "xylemui: $($tests.Count) tests from Chrome for Testing $version"
}
