# Collects every Q-SYS Designer installer link from QSC's public download and archive pages.
param([Parameter(Mandatory)][string]$OutJson, [string]$CacheDir)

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

$out = [ordered]@{
    source    = $base
    collected = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')
    installers = @($sorted)
}
[IO.File]::WriteAllText($OutJson, ($out | ConvertTo-Json -Depth 4))

$pageReport
"total: $($found.Count) links, $(@($sorted).Count) unique"
