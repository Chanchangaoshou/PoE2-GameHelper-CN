param(
    [Parameter(Mandatory = $true)]
    [string]$GameHelperDir,
    [string]$TargetTag = 'v3.1.0',
    [string]$ExpectedCommit = 'b49bf9b6944e3ca60b91e95ed4497a30899728f4',
    [string]$MinAssemblyVersion = '3.1.0.0',
    [string]$ProductVersion = '1.6.0',
    [string]$GordinSourceDir = '',
    [string]$WorkDir = '',
    [string]$RestoreConfigFile = ''
)

$ErrorActionPreference = 'Stop'

$ghDll = Join-Path $GameHelperDir 'GameHelper.dll'
if (-not (Test-Path -LiteralPath $ghDll)) {
    throw "GameHelper.dll not found under $GameHelperDir"
}

$curAsmVer = [System.Reflection.AssemblyName]::GetAssemblyName($ghDll).Version
$wantAsmVer = [Version]$MinAssemblyVersion
if ($curAsmVer -ge $wantAsmVer) {
    Write-Host "=== Gordin core already >= $wantAsmVer (found $curAsmVer); skipping upgrade ==="
    $global:LASTEXITCODE = 0
    return
}

Write-Host "=== Upgrading GH2 core in $GameHelperDir from $curAsmVer -> $TargetTag ($wantAsmVer) ==="

if ([string]::IsNullOrWhiteSpace($WorkDir)) {
    $WorkDir = Join-Path ([IO.Path]::GetTempPath()) ("gh2-core-upgrade-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
}
if (Test-Path -LiteralPath $WorkDir) {
    Remove-Item -LiteralPath $WorkDir -Recurse -Force
}
New-Item -ItemType Directory -Path $WorkDir -Force | Out-Null

$srcDir = Join-Path $WorkDir 'gordin'
if (-not [string]::IsNullOrWhiteSpace($GordinSourceDir) -and (Test-Path -LiteralPath $GordinSourceDir)) {
    $rev = (& git -C $GordinSourceDir rev-parse HEAD).Trim()
    if ($rev -ne $ExpectedCommit) {
        throw "GordinSourceDir commit mismatch: got $rev, expected $ExpectedCommit"
    }
    Write-Host "Copying pinned Gordin source ($TargetTag @ $rev) from $GordinSourceDir ..."
    & robocopy $GordinSourceDir $srcDir /E /XD .git bin obj publish .vs /NFL /NDL /NJH /NJS /nc /ns /np | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE)" }
    $global:LASTEXITCODE = 0
} else {
    Write-Host "Cloning Gordin/GameHelper2 ($TargetTag) ..."
    & git clone --depth 1 --branch $TargetTag https://github.com/Gordin/GameHelper2.git $srcDir
    if ($LASTEXITCODE -ne 0) { throw "git clone Gordin/GameHelper2 $TargetTag failed" }
    $rev = (& git -C $srcDir rev-parse HEAD).Trim()
    if ($rev -ne $ExpectedCommit) {
        throw "Cloned Gordin commit mismatch: got $rev, expected $ExpectedCommit"
    }
}

# 1) Preserve MordWraith ProductVersion/FileVersion while keeping Gordin 3.0.14.0 AssemblyVersion
$ghCsproj = Join-Path $srcDir 'GameHelper\GameHelper.csproj'
$csprojTxt = [IO.File]::ReadAllText($ghCsproj)
$csprojTxt = $csprojTxt -replace '<Version>3\.0\.14</Version>', "<Version>$ProductVersion</Version>"
$csprojTxt = $csprojTxt -replace '<FileVersion>3\.0\.14\.0</FileVersion>', "<FileVersion>$ProductVersion.0</FileVersion>"
[IO.File]::WriteAllText($ghCsproj, $csprojTxt, [Text.UTF8Encoding]::new($false))

# 2) Preserve MordWraith launcher redirect in GameHelper/Program.cs so launching GameHelper.exe redirects to GameHelper.App.exe
$progPath = Join-Path $srcDir 'GameHelper\Program.cs'
$progTxt = [IO.File]::ReadAllText($progPath)
$needle = 'return RunOverlayAsync();'
if (-not $progTxt.Contains($needle)) {
    throw 'Expected Program.cs entry block not found'
}
$launcherRedirect = @'
var myExe = Path.GetFileName(Environment.ProcessPath ?? string.Empty);
            if (string.Equals(myExe, "GameHelper.exe", StringComparison.OrdinalIgnoreCase))
            {
                var launcherPath = Path.Combine(AppContext.BaseDirectory, "GameHelper.App.exe");
                if (File.Exists(launcherPath))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = launcherPath,
                        WorkingDirectory = AppContext.BaseDirectory,
                        UseShellExecute = true,
                    });
                    return Task.CompletedTask;
                }
            }

            return RunOverlayAsync();
'@
$progTxt = $progTxt.Replace($needle, $launcherRedirect)
[IO.File]::WriteAllText($progPath, $progTxt, [Text.UTF8Encoding]::new($false))

# 3) Apply MordWraith 03-show-gordin-version display line in SettingsWindow.cs
$swPath = Join-Path $srcDir 'GameHelper\Settings\SettingsWindow.cs'
$swTxt = [IO.File]::ReadAllText($swPath)
$swOld = 'ImGui.Text($"GameHelper {Core.GetVersion()}");'
$swNew = 'ImGui.Text($"GameHelper {Core.GetVersion()} (Gordin {typeof(Core).Assembly.GetName().Version?.ToString(3)})");'
if (-not $swTxt.Contains($swOld)) {
    throw 'Expected SettingsWindow.cs version line not found'
}
$swTxt = $swTxt.Replace($swOld, $swNew)
[IO.File]::WriteAllText($swPath, $swTxt, [Text.UTF8Encoding]::new($false))

# 4) Fix upstream JsonHelper list-duplication bug (ObjectCreationHandling.Replace)
#    Without this, Newtonsoft.Json appends SpecialMiscObjPaths & MonstersPathsToIgnore onto defaults on every launch.
$jhPath = Join-Path $srcDir 'GameHelper\Utils\JsonHelper.cs'
$jhTxt = [IO.File]::ReadAllText($jhPath)
$jhOld = 'var loaded = JsonConvert.DeserializeObject<T>(content);'
$jhNew = 'var loaded = JsonConvert.DeserializeObject<T>(content, new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace });'
if (-not $jhTxt.Contains($jhOld)) {
    throw 'Expected JsonHelper.cs DeserializeObject line not found'
}
$jhTxt = $jhTxt.Replace($jhOld, $jhNew)
[IO.File]::WriteAllText($jhPath, $jhTxt, [Text.UTF8Encoding]::new($false))

$extraRestore = @()
if (-not [string]::IsNullOrWhiteSpace($RestoreConfigFile)) {
    $extraRestore += "-p:RestoreConfigFile=$RestoreConfigFile"
}

# Build GameHelper (+ GameOffsets + ClickableTransparentOverlay) and the 3 core-updated plugins
$buildProjects = @(
    'GameHelper\GameHelper.csproj',
    'Plugins\Radar\Radar.csproj',
    'Plugins\PlayerBuffBar\PlayerBuffBar.csproj',
    'Plugins\AutoHotKeyTrigger\AutoHotKeyTrigger.csproj'
)
foreach ($relProj in $buildProjects) {
    $proj = Join-Path $srcDir $relProj
    Write-Host "  Building $relProj ..."
    & dotnet build $proj -c Release -p:Platform=AnyCPU @extraRestore --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed for $relProj (exit $LASTEXITCODE)"
    }
}

$ghOut = Join-Path $srcDir 'GameHelper\bin\Release\net10.0-windows\win-x64'
if (-not (Test-Path -LiteralPath (Join-Path $ghOut 'GameHelper.dll'))) {
    $ghOut = (Get-ChildItem (Join-Path $srcDir 'GameHelper\bin\Release') -Recurse -Filter 'GameHelper.dll' | Select-Object -First 1).Directory.FullName
}
if (-not $ghOut -or -not (Test-Path -LiteralPath (Join-Path $ghOut 'GameHelper.dll'))) {
    throw 'Built GameHelper.dll output not found'
}

# Overlay core binaries (preserving GameHelper.App.exe / GameHelper.App.dll launcher & existing configs)
foreach ($coreFile in @('GameOffsets.dll', 'GameHelper.dll', 'GameHelper.exe', 'GameHelper.deps.json', 'ClickableTransparentOverlay.dll')) {
    $srcFile = Join-Path $ghOut $coreFile
    if (Test-Path -LiteralPath $srcFile) {
        Copy-Item -LiteralPath $srcFile -Destination (Join-Path $GameHelperDir $coreFile) -Force
    }
}

# Overlay updated core plugins (Radar, PlayerBuffBar, AutoHotKeyTrigger)
foreach ($pname in @('Radar', 'PlayerBuffBar', 'AutoHotKeyTrigger')) {
    $builtDll = Get-ChildItem (Join-Path $srcDir "Plugins\$pname\bin\Release") -Recurse -Filter "$pname.dll" | Select-Object -First 1
    if (-not $builtDll) { throw "Built $pname.dll not found" }
    $dstPlugin = Join-Path $GameHelperDir "Plugins\$pname"
    New-Item -ItemType Directory -Path $dstPlugin -Force | Out-Null
    Copy-Item -LiteralPath $builtDll.FullName -Destination (Join-Path $dstPlugin "$pname.dll") -Force

    $enLoc = Join-Path $srcDir "Plugins\$pname\Localization\en-US.json"
    if (Test-Path -LiteralPath $enLoc) {
        $dstLoc = Join-Path $dstPlugin 'Localization'
        New-Item -ItemType Directory -Path $dstLoc -Force | Out-Null
        Copy-Item -LiteralPath $enLoc -Destination (Join-Path $dstLoc 'en-US.json') -Force
    }
    if ($pname -eq 'PlayerBuffBar') {
        $skillPng = Join-Path $srcDir 'Plugins\PlayerBuffBar\SkillIcons.png'
        if (Test-Path -LiteralPath $skillPng) {
            Copy-Item -LiteralPath $skillPng -Destination (Join-Path $dstPlugin 'SkillIcons.png') -Force
        }
        $staleJson = Join-Path $dstPlugin 'SkillIcons.json'
        if (Test-Path -LiteralPath $staleJson) {
            Remove-Item -LiteralPath $staleJson -Force
        }
    }
}

# Sync updated LootValue en-US.json (adds War Spoils keys) for CN LootValue build + localization report
$lvEnSrc = Join-Path $srcDir 'Plugins\LootValue\Localization\en-US.json'
if (Test-Path -LiteralPath $lvEnSrc) {
    $lvLocDst = Join-Path $GameHelperDir 'Plugins\LootValue\Localization'
    New-Item -ItemType Directory -Path $lvLocDst -Force | Out-Null
    Copy-Item -LiteralPath $lvEnSrc -Destination (Join-Path $lvLocDst 'en-US.json') -Force
}

$newAsmVer = [System.Reflection.AssemblyName]::GetAssemblyName($ghDll).Version
if ($newAsmVer -lt $wantAsmVer) {
    throw "Post-upgrade GameHelper.dll AssemblyVersion check failed: $newAsmVer < $wantAsmVer"
}
Write-Host "=== Gordin core upgrade complete: GameHelper.dll AssemblyVersion=$newAsmVer (Product $ProductVersion) ==="
