# Collects every Q-SYS Designer installer link from QSC's public download and archive pages.
param([Parameter(Mandatory)][string]$OutJson, [string]$OutMarkdown, [string]$CacheDir)

$base = 'https://www.qsys.com/resources/software-and-firmware/q-sys-designer-software/'
$pages = @($base, "${base}archives/", "${base}archives/long-term-support-archive/")
$pages += 8..1 | ForEach-Object { "${base}archives/version-$_-archive/" }

Add-Type -AssemblyName System.Web
$found = New-Object System.Collections.Generic.List[object]
$pageReport = @()

foreach ($page in $pages) {
    try {
        $html = (Invoke-WebRequest $page -UseBasicParsing -UserAgent 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)' -ErrorAction Stop).Content
    } catch {
        $pageReport += "FAILED  $page  ($($_.Exception.Message))"
        continue
    }
    if ($CacheDir) {
        $name = ($page.Substring($base.Length).Trim('/') -replace '[^a-z0-9]+', '_'); if (-not $name) { $name = 'index' }
        [IO.File]::WriteAllText((Join-Path $CacheDir "$name.html"), $html)
    }

    $links = [regex]::Matches($html, 'href="([^"]*downloadfile\?[^"]*)"', 'IgnoreCase')
    $count = 0
    foreach ($m in $links) {
        $url = [System.Web.HttpUtility]::HtmlDecode($m.Groups[1].Value).Trim()
        $decoded = [Uri]::UnescapeDataString($url)
        # Only Designer installers, named "Q-SYS Designer Installer <version>.zip" (older: "Q-Sys_Designer_v<version>.zip")
        $file = [regex]::Match($decoded, 'Q-?SYS[ _]?Designer[ _]?(?:Installer[ _]?)?v?(\d+(?:\.\d+)+)\.(zip|exe)', 'IgnoreCase')
        if (-not $file.Success) { continue }

        # The text just before the link names the version and release date
        $start = [Math]::Max(0, $m.Index - 1500)
        $before = [System.Web.HttpUtility]::HtmlDecode(($html.Substring($start, $m.Index - $start) -replace '<[^>]+>', ' ')) -replace '\s+', ' '
        $dates = [regex]::Matches($before, '(January|February|March|April|May|June|July|August|September|October|November|December)\s+\d{1,2},\s+\d{4}')
        $date = if ($dates.Count) { $dates[$dates.Count - 1].Value } else { $null }
        $released = $null
        if ($date) { try { $released = ([datetime]::Parse($date, [Globalization.CultureInfo]::InvariantCulture)).ToString('yyyy-MM-dd') } catch {} }

        $found.Add([pscustomobject]@{
            version  = $file.Groups[1].Value
            lts      = ($decoded -match 'LTS') -or ($page -match 'long-term-support')
            released = $released
            url      = $url
            page     = $page
        })
        $count++
    }
    $pageReport += "$count links  $page"
}

# One entry per installer URL; the first page it was seen on wins
$unique = $found | Group-Object url | ForEach-Object { $_.Group[0] }
$sorted = $unique | Sort-Object @{ Expression = { [version]$(if ($_.version -match '^\d+$') { "$($_.version).0" } else { $_.version }) }; Descending = $true }, url

if (@($sorted).Count -lt 20) { throw "Only $(@($sorted).Count) installers found; QSC's pages may have changed. Nothing was written." }

# Leave the files alone when the list of installers has not changed
$newList = @($sorted) | Select-Object version, lts, released, url, page | ConvertTo-Json -Depth 4
if (Test-Path $OutJson) {
    $old = (Get-Content $OutJson -Raw | ConvertFrom-Json).installers | Select-Object version, lts, released, url, page | ConvertTo-Json -Depth 4
    if ($old -eq $newList) { $pageReport; "unchanged: $(@($sorted).Count) installers"; return }
}

$out = [ordered]@{
    source     = $base
    collected  = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')
    installers = @($sorted)
}
[IO.File]::WriteAllText($OutJson, ($out | ConvertTo-Json -Depth 4))

if ($OutMarkdown) {
    $md = @(
        '# Q-SYS Designer installer download links', '',
        "A backup of every Q-SYS Designer installer link published on QSC's public download and",
        "archive pages, collected on $($out.collected) from <$base>.", '',
        'The files are hosted by QSC, not in this repository, so a link stops working if QSC removes',
        'the file, and QSC asks you to sign in before a download starts. Versions 1 to 3 (and most of',
        'version 4) are no longer offered by QSC. The same list is in',
        '[designer-downloads.json](designer-downloads.json), which the launcher reads. To refresh both',
        'files, run `tools/collect-designer-downloads.ps1`.', '',
        "$(@($sorted).Count) installers.", '',
        '| Version | Released | Download |', '|---|---|---|')
    foreach ($i in $sorted) {
        $label = $i.version + $(if ($i.lts) { ' LTS' } else { '' })
        $md += "| $label | $($i.released) | [zip]($($i.url -replace ' ', '%20')) |"
    }
    [IO.File]::WriteAllLines($OutMarkdown, $md)
}

$pageReport
"total: $($found.Count) links, $(@($sorted).Count) unique"