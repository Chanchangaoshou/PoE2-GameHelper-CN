param(
    [Parameter(Mandatory = $true)]
    [string]$GameHelperDir,
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\dist'),
    [string]$PackageVersion = 'local',
    [switch]$RunSimplifier,
    [switch]$CreateZip,
    [string]$LocalCecilDir = '',
    [string]$RestoreConfigFile = '',
    [string]$LocalizationReport = '',
    [switch]$SkipLocalization,
    [string[]]$RemovePaths = @(),
    [string]$UpstreamZipPath = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
# All CN-adapted / rewritten plugin projects shipped in this repository.
# NOTE: directory name "Autopot" builds assembly "AutoPot.dll" (see plugins\Autopot\Autopot.csproj).
$plugins = @(
    'EssenceDetector','RunecraftHelper','RitualHelper','StashValueByZx0','StashUtility',
    'Hiveblood','LootValue','WSCrafter','Autopot','SimpleBars','NearestEnemyHighlight'
)
$pluginAssembly = @{ 'Autopot' = 'AutoPot' }
if ([string]::IsNullOrWhiteSpace($LocalizationReport)) {
    $LocalizationReport = Join-Path $repoRoot 'localization-report.json'
}

if (-not (Test-Path (Join-Path $GameHelperDir 'GameHelper.dll'))) {
    throw "GameHelper.dll not found under $GameHelperDir"
}

foreach ($relRm in $RemovePaths) {
    if ([string]::IsNullOrWhiteSpace($relRm)) { continue }
    $rmFull = Join-Path $GameHelperDir $relRm
    if (Test-Path $rmFull) {
        Write-Host "Removing deprecated upstream path: $relRm"
        Remove-Item $rmFull -Recurse -Force
    }
}

New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$pluginsOut = Join-Path $OutputDir 'Plugins'
New-Item -ItemType Directory -Path $pluginsOut -Force | Out-Null

$extraRestore = @()
if (-not [string]::IsNullOrWhiteSpace($RestoreConfigFile)) {
    $extraRestore += "-p:RestoreConfigFile=$RestoreConfigFile"
}

foreach ($p in $plugins) {
    $csproj = Join-Path $repoRoot "plugins\$p\$p.csproj"
    Write-Host "=== Building plugin: $p ==="
    & dotnet build $csproj -c Release "-p:GameHelperDir=$GameHelperDir" "-p:DeployToGameHelper=false" @extraRestore --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed for $p (exit $LASTEXITCODE)"
    }

    $asmName = if ($pluginAssembly.ContainsKey($p)) { $pluginAssembly[$p] } else { $p }
    $binDir = Join-Path $repoRoot "plugins\$p\bin\Release"
    $dllFile = Get-ChildItem $binDir -Recurse -Filter "$asmName.dll" | Select-Object -First 1
    if (-not $dllFile) {
        throw "Built DLL not found for $p ($asmName.dll) under $binDir"
    }

    $dstPluginDir = Join-Path $pluginsOut $p
    New-Item -ItemType Directory -Path $dstPluginDir -Force | Out-Null
    Copy-Item $dllFile.FullName (Join-Path $dstPluginDir "$asmName.dll") -Force

    # Copy bundled localization & static data assets
    $srcLoc = Join-Path $repoRoot "plugins\$p\Localization"
    if (Test-Path $srcLoc) {
        $dstLoc = Join-Path $dstPluginDir 'Localization'
        New-Item -ItemType Directory -Path $dstLoc -Force | Out-Null
        Copy-Item "$srcLoc\*.json" $dstLoc -Force
    }
    foreach ($extraFile in @('beast_spirit.tsv', 'item_names.json')) {
        $efPath = Join-Path $repoRoot "plugins\$p\$extraFile"
        if (Test-Path $efPath) {
            Copy-Item $efPath (Join-Path $dstPluginDir $extraFile) -Force
        }
    }
}

# Version-specific backport: keep the host's LootTracker DLL and personal configuration.
if ($PackageVersion -eq '1.5.20') {
    $atlasOut = Join-Path $pluginsOut 'Atlas'
    & dotnet build (Join-Path $repoRoot 'plugins/Atlas/Atlas.csproj') -c Release "-p:GameHelperDir=$GameHelperDir" @extraRestore --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Atlas backport build failed' }
    New-Item -ItemType Directory -Path $atlasOut -Force | Out-Null
    Copy-Item (Join-Path $repoRoot 'plugins/Atlas/bin/Release/net10.0-windows7.0/Atlas.dll') $atlasOut -Force
    Copy-Item (Join-Path $repoRoot 'plugins/Atlas/Localization') $atlasOut -Recurse -Force
    foreach ($name in @('Atlas','LootTracker')) {
        $dest = Join-Path $pluginsOut $name
        New-Item -ItemType Directory -Path $dest -Force | Out-Null
        Copy-Item (Join-Path $repoRoot "plugins/$name/plugin.json") $dest -Force
        if ($name -eq 'LootTracker') {
            Copy-Item (Join-Path $repoRoot 'plugins/LootTracker/metaArt.json') $dest -Force
            $loc = Join-Path $dest 'Localization'
            New-Item -ItemType Directory -Path $loc -Force | Out-Null
            # The 1.5.20 plugin ZIP is created from pluginsOut, not the localized host tree.
            $lt = Join-Path $repoRoot 'localization/overlays/LootTracker'
            $texts = Get-Content (Join-Path $lt 'zh-CN.json') -Raw | ConvertFrom-Json -AsHashtable
            $legacy = Get-Content (Join-Path $lt 'legacy.json') -Raw | ConvertFrom-Json -AsHashtable
            foreach ($key in $legacy.Keys) { $texts[$key] = $legacy[$key].zh }
            $texts | ConvertTo-Json | Set-Content (Join-Path $loc 'zh-CN.json') -Encoding utf8
        }
        if ($RunSimplifier) { Copy-Item "$dest/*" (Join-Path $GameHelperDir "Plugins/$name") -Recurse -Force }
    }
}

# Pre-fetch verified HTTP 200 chaos.png icon for RitualHelper
$ritualTex = Join-Path $pluginsOut 'RitualHelper\Textures'
New-Item -ItemType Directory -Path $ritualTex -Force | Out-Null
try {
    $wc = New-Object System.Net.Http.HttpClient
    $wc.DefaultRequestHeaders.Add('User-Agent', 'PoE2-GameHelper-CN-Builder')
    $chaosBytes = $wc.GetByteArrayAsync('https://web.poecdn.com//gen/image/WzI1LDE0LHsiZiI6IjJESXRlbXMvQ3VycmVuY3kvQ3VycmVuY3lSZXJvbGxSYXJlIiwic2NhbGUiOjEsInJlYWxtIjoicG9lMiJ9XQ/c0ca392a78/CurrencyRerollRare.png').GetAwaiter().GetResult()
    if ($chaosBytes.Length -gt 0) {
        [System.IO.File]::WriteAllBytes((Join-Path $ritualTex 'chaos.png'), $chaosBytes)
    }
} catch {
    Write-Warning "Could not pre-fetch chaos.png (plugin will auto-download at runtime): $($_.Exception.Message)"
}

if ($RunSimplifier) {
    Write-Host "=== Building & running GhSimplifier on $GameHelperDir ==="
    $gsProj = Join-Path $repoRoot 'tools\GhSimplifier\GhSimplifier.csproj'
    $gsArgs = @('build', $gsProj, '-c', 'Release', '--nologo')
    if (-not [string]::IsNullOrWhiteSpace($LocalCecilDir)) { $gsArgs += "-p:LocalCecilDir=$LocalCecilDir" }
    $gsArgs += $extraRestore
    & dotnet @gsArgs
    if ($LASTEXITCODE -ne 0) { throw "GhSimplifier build failed (exit $LASTEXITCODE)" }

    $gsDll = Get-ChildItem (Join-Path $repoRoot 'tools\GhSimplifier\bin\Release') -Recurse -Filter 'GhSimplifier.dll' | Select-Object -First 1
    if (-not $gsDll) { throw 'GhSimplifier.dll not found after build' }

    # Simplify upstream GameHelper & other plugins FIRST so GhSimplifier never rewrites
    # intentional Traditional+Simplified client matchers inside our 8 custom/patched plugins.
    # Run via signed `dotnet` host to avoid Controlled Folder Access blocking unsigned apphost .exe.
    & dotnet $gsDll.FullName convert $GameHelperDir
    if ($LASTEXITCODE -ne 0) { throw "GhSimplifier convert failed (exit $LASTEXITCODE)" }
    & dotnet $gsDll.FullName cleanup $GameHelperDir
    if ($LASTEXITCODE -ne 0) { throw "GhSimplifier cleanup failed (exit $LASTEXITCODE)" }

    # Overlay freshly built CN plugins onto target GameHelperDir AFTER simplifying
    foreach ($p in $plugins) {
        $srcP = Join-Path $pluginsOut $p
        $dstP = Join-Path $GameHelperDir "Plugins\$p"
        New-Item -ItemType Directory -Path $dstP -Force | Out-Null
        Copy-Item "$srcP\*" $dstP -Recurse -Force
        foreach ($staleTrad in @('Localization\zh-TW.json', 'Localization\zh-Hant.json', 'price_cache.json')) {
            $stalePath = Join-Path $dstP $staleTrad
            if (Test-Path $stalePath) { Remove-Item $stalePath -Force }
        }
    }

    # Apply CN localization overlays + translation-memory auto-fill on top of the
    # simplified upstream tree and the freshly built CN plugins.
    if (-not $SkipLocalization) {
        $locScript = Join-Path $repoRoot 'scripts\localize_upstream.py'
        if (-not (Test-Path $locScript)) { throw "Localization script not found: $locScript" }
        Write-Host "=== Applying CN localization overlays & translation memory ==="
        $env:PYTHONUTF8 = '1'
        & python $locScript --upstream $GameHelperDir --repo $repoRoot --version $PackageVersion --report $LocalizationReport
        if ($LASTEXITCODE -ne 0) { throw "Localization step failed (exit $LASTEXITCODE)" }
    }

    # Write launcher update.state.json & update.package.json so MordWraith's launcher recognizes
    # this version as already installed and does NOT re-download raw upstream ZIP on first start
    # (which would wipe out patched GameHelper.dll, plugin display names, and CN plugins).
    $chHistPath = Join-Path $GameHelperDir 'changelog-history.json'
    if (Test-Path $chHistPath) {
        try {
            $chHist = Get-Content $chHistPath -Raw | ConvertFrom-Json
            $relEntry = $chHist.releases | Where-Object { $_.version -eq $PackageVersion } | Select-Object -First 1
            if (-not $relEntry) { $relEntry = $chHist.releases | Select-Object -First 1 }
            $published = ''
            if ($relEntry -and $null -ne $relEntry.published) {
                if ($relEntry.published -is [DateTime]) {
                    $published = $relEntry.published.ToUniversalTime().ToString('o')
                } else {
                    $published = [string]$relEntry.published
                }
            }
            $pkgHash = ''
            if (-not [string]::IsNullOrWhiteSpace($UpstreamZipPath) -and (Test-Path $UpstreamZipPath)) {
                $pkgHash = (Get-FileHash $UpstreamZipPath -Algorithm SHA256).Hash
            }
            if (-not [string]::IsNullOrWhiteSpace($published)) {
                $stateObj = [ordered]@{
                    lastPublished = $published
                    lastVersion   = $PackageVersion
                }
                if (-not [string]::IsNullOrWhiteSpace($pkgHash)) {
                    $stateObj['packageHash'] = $pkgHash
                    @{ packageHash = $pkgHash } | ConvertTo-Json | Set-Content (Join-Path $GameHelperDir 'update.package.json') -Encoding utf8
                }
                $stateObj | ConvertTo-Json | Set-Content (Join-Path $GameHelperDir 'update.state.json') -Encoding utf8
                Write-Host "Wrote update.state.json (v$PackageVersion, published=$published, hash=$pkgHash) to prevent launcher overwrite."
            }
        } catch {
            Write-Warning "Failed to write update.state.json: $($_.Exception.Message)"
        }
    }
}

if ($CreateZip) {
    # Never create empty plugin directories or overwrite CN forks for optional upstream installs.
    $optionalOut = Join-Path $OutputDir 'Optional-zh-CN'
    $languageFiles = @{
        Atlas           = 'localization/overlays/Atlas/zh-CN.json'
        LootTracker     = 'localization/overlays/LootTracker/zh-CN.json'
        RunecraftHelper = 'localization/standalone/RunecraftHelper/zh-CN.json'
        RitualHelper    = 'localization/standalone/RitualHelper/zh-CN.json'
    }
    foreach ($name in $languageFiles.Keys) {
        $loc = Join-Path $optionalOut "$name/Localization"
        New-Item -ItemType Directory -Path $loc -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $repoRoot $languageFiles[$name]) -Destination $loc -Force
    }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'localization/standalone/README.md') -Destination $optionalOut -Force

    $pluginsZip = Join-Path $OutputDir "PoE2-GameHelper-CN-Plugins-$PackageVersion.zip"
    if (Test-Path $pluginsZip) { Remove-Item $pluginsZip -Force }
    Compress-Archive -Path $pluginsOut, $optionalOut -DestinationPath $pluginsZip -CompressionLevel Optimal
    Write-Host "Created plugins archive (extract to GameHelper root): $pluginsZip"

    if ($RunSimplifier) {
        $fullZip = Join-Path $OutputDir "PoE2-GameHelper-CN-Full-$PackageVersion.zip"
        if (Test-Path $fullZip) { Remove-Item $fullZip -Force }
        Compress-Archive -Path "$GameHelperDir\*", $optionalOut -DestinationPath $fullZip -CompressionLevel Optimal
        Write-Host "Created full CN archive: $fullZip"
    }
}

Write-Host "=== Build & package completed cleanly ==="
