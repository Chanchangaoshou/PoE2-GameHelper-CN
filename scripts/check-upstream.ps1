param(
    [string]$ManifestPath = (Join-Path $PSScriptRoot '..\upstream-sources.json'),
    [switch]$AsJson
)

$ErrorActionPreference = 'Stop'
$manifest = Get-Content $ManifestPath -Raw | ConvertFrom-Json

$http = New-Object System.Net.Http.HttpClient
$http.DefaultRequestHeaders.Add('User-Agent', 'PoE2-GameHelper-CN-UpstreamChecker')
$http.Timeout = [TimeSpan]::FromSeconds(20)

$results = [System.Collections.Generic.List[object]]::new()

# 1. Check MordWraith latest release manifest
$latestDist = $null
try {
    $mRaw = $http.GetStringAsync($manifest.baseDistribution.releaseAssetUrl).GetAwaiter().GetResult()
    $latestDist = $mRaw | ConvertFrom-Json
} catch {
    Write-Warning "Failed to fetch base distribution manifest: $($_.Exception.Message)"
}

# 2. Check each watched upstream repo via Atom feed (no GitHub API rate limit)
foreach ($u in $manifest.watchedUpstreams) {
    $remoteSha = ''
    $remoteDate = ''
    $remoteTitle = ''
    $status = 'unknown'
    try {
        $atomUrl = "https://github.com/$($u.name)/commits/$($u.branch).atom"
        $xmlStr = $http.GetStringAsync($atomUrl).GetAwaiter().GetResult()
        [xml]$xml = $xmlStr
        $ns = New-Object System.Xml.XmlNamespaceManager($xml.NameTable)
        $ns.AddNamespace('a', 'http://www.w3.org/2005/Atom')
        $entry = $xml.SelectNodes('//a:entry', $ns) | Select-Object -First 1
        if ($entry) {
            $remoteSha = (($entry.link.href -split '/')[-1]).Substring(0, 10)
            $remoteDate = [string]$entry.updated
            $rawTitle = if ($entry.title -is [string]) { $entry.title } else { $entry.title.'#text' }
            $remoteTitle = ($rawTitle.Trim() -replace '\s+', ' ')
            $trackedPrefix = ([string]$u.lastSyncedCommit).Substring(0, [Math]::Min(10, ([string]$u.lastSyncedCommit).Length))
            $status = if ($remoteSha -ieq $trackedPrefix) { 'up-to-date' } else { 'UPDATE_AVAILABLE' }
        }
    } catch {
        $status = "error: $($_.Exception.Message)"
    }

    $results.Add([PSCustomObject]@{
        Repo          = $u.name
        TrackedCommit = ([string]$u.lastSyncedCommit).Substring(0, [Math]::Min(10, ([string]$u.lastSyncedCommit).Length))
        LatestCommit  = $remoteSha
        LatestDate    = $remoteDate
        Status        = $status
        LatestMessage = $remoteTitle
    })
}

$output = [PSCustomObject]@{
    CheckedUtc        = (Get-Date).ToUniversalTime().ToString('o')
    TrackedVersion    = $manifest.baseDistribution.trackedVersion
    LatestDistVersion = if ($latestDist) { $latestDist.version } else { 'unknown' }
    LatestDistUrl     = if ($latestDist) { "https://github.com/$($manifest.baseDistribution.repo)/releases/download/v$($latestDist.version)/$($latestDist.package.name)" } else { '' }
    RemovePaths       = if ($latestDist -and $latestDist.remove) { @($latestDist.remove) } else { @() }
    DistUpdateNeeded  = ($latestDist -and $latestDist.version -ne $manifest.baseDistribution.trackedVersion)
    Upstreams         = $results
}

if ($AsJson) {
    $output | ConvertTo-Json -Depth 6
} else {
    Write-Host "Base Distribution ($($manifest.baseDistribution.repo)): tracked=$($output.TrackedVersion), latest=$($output.LatestDistVersion), updateNeeded=$($output.DistUpdateNeeded)"
    $results | Format-Table Repo, TrackedCommit, LatestCommit, Status, LatestDate, LatestMessage -AutoSize
}
