param(
    [string]$RaftDir = 'D:\Program Files (x86)\Steam\steamapps\common\Raft',
    [switch]$NoDeploy
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $repoRoot 'src\IndustrialRaft'
$buildDir = Join-Path $repoRoot 'build'
$outDll = Join-Path $buildDir 'IndustrialRaft.dll'

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "C# compiler not found: $csc"
}

$managed = Join-Path $RaftDir 'Raft_Data\Managed'
$bepCore = Join-Path $RaftDir 'BepInEx\core'
$pluginsDir = Join-Path $RaftDir 'BepInEx\plugins'

$refs = @(
    (Join-Path $managed 'mscorlib.dll'),
    (Join-Path $managed 'netstandard.dll'),
    (Join-Path $managed 'System.dll'),
    (Join-Path $managed 'System.Core.dll'),
    (Join-Path $managed 'Assembly-CSharp.dll'),
    (Join-Path $managed 'com.rlabrecque.steamworks.net.dll'),
    (Join-Path $managed 'UnityEngine.dll'),
    (Join-Path $managed 'UnityEngine.CoreModule.dll'),
    (Join-Path $managed 'UnityEngine.ImageConversionModule.dll'),
    (Join-Path $managed 'UnityEngine.PhysicsModule.dll'),
    (Join-Path $managed 'UnityEngine.ParticleSystemModule.dll'),
    (Join-Path $managed 'UnityEngine.AnimationModule.dll'),
    (Join-Path $managed 'UnityEngine.InputLegacyModule.dll'),
    (Join-Path $managed 'UnityEngine.IMGUIModule.dll'),
    (Join-Path $managed 'UnityEngine.TextRenderingModule.dll'),
    (Join-Path $managed 'UnityEngine.UI.dll'),
    (Join-Path $managed 'UnityEngine.AudioModule.dll'),
    (Join-Path $managed 'FMODUnity.dll'),
    (Join-Path $bepCore 'BepInEx.dll'),
    (Join-Path $bepCore '0Harmony.dll')
)

foreach ($r in $refs) {
    if (-not (Test-Path -LiteralPath $r)) {
        throw "Missing reference assembly: $r"
    }
}

$sourceFiles = Get-ChildItem -Path $srcDir -Filter '*.cs' -Recurse | Select-Object -ExpandProperty FullName
if (-not $sourceFiles -or $sourceFiles.Count -eq 0) {
    throw "No C# source files found under: $srcDir"
}

New-Item -ItemType Directory -Force -Path $buildDir | Out-Null

$argsList = @(
    '/nologo',
    '/noconfig',
    '/target:library',
    '/optimize+',
    '/nostdlib+',
    '/utf8output',
    "/out:$outDll"
)

foreach ($r in $refs) {
    $argsList += "/reference:$r"
}

# Auto-discover model assets (.obj, baked PBR .png maps, and *_instruments.txt manifests)
# Excludes common_parts/ template library so only assembled machines/items/tools are embedded
$modelsRoot = Join-Path $repoRoot 'assets\models'
if (Test-Path -LiteralPath $modelsRoot) {
    $commonPartsDir = Join-Path $modelsRoot 'common_parts'
    $discoveredAssets = Get-ChildItem -LiteralPath $modelsRoot -Recurse -File | Where-Object {
        -not $_.FullName.StartsWith($commonPartsDir, [System.StringComparison]::OrdinalIgnoreCase) -and (
            $_.Extension -ieq '.obj' -or
            $_.Name -like '*_instruments.txt' -or
            $_.Name -like '*_albedo.png' -or
            $_.Name -like '*_normal.png' -or
            $_.Name -like '*_metgloss.png' -or
            $_.Name -like '*_ao.png'
        )
    } | Sort-Object FullName

    $seenResNames = @{}
    foreach ($asset in $discoveredAssets) {
        $resName = "IndustrialRaft.Assets.$($asset.Name)"
        if (-not $seenResNames.ContainsKey($resName)) {
            $seenResNames[$resName] = $true
            $argsList += "/resource:$($asset.FullName),$resName"
        }
    }
}

$audioGenDir = Join-Path $repoRoot 'assets\audio\generated'
$engineWavMap = @{
    'A_start_nautical.wav'   = 'IndustrialRaft.Assets.electric_engine_start.wav'
    'A_loop_nautical.wav'    = 'IndustrialRaft.Assets.electric_engine_loop.wav'
    'A_stop_nautical.wav'    = 'IndustrialRaft.Assets.electric_engine_stop.wav'
    'cation_fire.wav'        = 'IndustrialRaft.Assets.cation_fire.wav'
    'cation_impact_tear.wav' = 'IndustrialRaft.Assets.cation_impact_tear.wav'
    'cation_explosion.wav'   = 'IndustrialRaft.Assets.cation_explosion.wav'
}
foreach ($kv in $engineWavMap.GetEnumerator()) {
    $wavPath = Join-Path $audioGenDir $kv.Key
    if (Test-Path -LiteralPath $wavPath) {
        $argsList += "/resource:$wavPath,$($kv.Value)"
    }
}

$argsList += $sourceFiles

Write-Host "Compiling $($sourceFiles.Count) source files..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $outDll"

if (-not $NoDeploy) {
    if (-not (Test-Path -LiteralPath $pluginsDir)) {
        throw "BepInEx plugins directory not found: $pluginsDir"
    }
    $destDll = Join-Path $pluginsDir 'IndustrialRaft.dll'
    Copy-Item -LiteralPath $outDll -Destination $destDll -Force
    Write-Host "Deployed to: $destDll"
}
