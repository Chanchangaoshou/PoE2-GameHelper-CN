param(
    [Parameter(Mandatory = $true)]
    [string]$GameHelperDir,
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\dist'),
    [string]$PackageVersion = 'local',
    [switch]$RunSimplifier,
    [switch]$CreateZip,
    [string]$LocalCecilDir = '',
    [string]$RestoreConfigFile = '',
    [string[]]$RemovePaths = @()
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$plugins = @('EssenceDetector','RunecraftHelper','RitualHelper','StashValueByZx0','StashUtility','Hiveblood','LootValue','WSCrafter')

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

    $binDir = Join-Path $repoRoot "plugins\$p\bin\Release"
    $dllFile = Get-ChildItem $binDir -Recurse -Filter "$p.dll" | Select-Object -First 1
    if (-not $dllFile) {
        throw "Built DLL not found for $p under $binDir"
    }

    $dstPluginDir = Join-Path $pluginsOut $p
    New-Item -ItemType Directory -Path $dstPluginDir -Force | Out-Null
    Copy-Item $dllFile.FullName (Join-Path $dstPluginDir "$p.dll") -Force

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
}

if ($CreateZip) {
    $pluginsZip = Join-Path $OutputDir "PoE2-GameHelper-CN-Plugins-$PackageVersion.zip"
    if (Test-Path $pluginsZip) { Remove-Item $pluginsZip -Force }
    Compress-Archive -Path $pluginsOut -DestinationPath $pluginsZip -CompressionLevel Optimal
    Write-Host "Created plugins archive (extract to GameHelper root): $pluginsZip"

    if ($RunSimplifier) {
        $fullZip = Join-Path $OutputDir "PoE2-GameHelper-CN-Full-$PackageVersion.zip"
        if (Test-Path $fullZip) { Remove-Item $fullZip -Force }
        Compress-Archive -Path "$GameHelperDir\*" -DestinationPath $fullZip -CompressionLevel Optimal
        Write-Host "Created full CN archive: $fullZip"
    }
}

Write-Host "=== Build & package completed cleanly ==="
