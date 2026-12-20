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
    (Join-Path $managed 'UnityEngine.UI.dll'),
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

$lampObj = Join-Path $repoRoot 'assets\models\industrial_lamp\industrial_lamp.obj'
if (Test-Path -LiteralPath $lampObj) {
    $argsList += "/resource:$lampObj,IndustrialRaft.Assets.industrial_lamp.obj"
}

$engineObj = Join-Path $repoRoot 'assets\models\electric_engine\electric_engine.obj'
if (Test-Path -LiteralPath $engineObj) {
    $argsList += "/resource:$engineObj,IndustrialRaft.Assets.electric_engine.obj"
}

$stationObj = Join-Path $repoRoot 'assets\models\charging_station\charging_station.obj'
if (Test-Path -LiteralPath $stationObj) {
    $argsList += "/resource:$stationObj,IndustrialRaft.Assets.charging_station.obj"
}

$furnaceObj = Join-Path $repoRoot 'assets\models\electric_arc_furnace\electric_arc_furnace.obj'
if (Test-Path -LiteralPath $furnaceObj) {
    $argsList += "/resource:$furnaceObj,IndustrialRaft.Assets.electric_arc_furnace.obj"
}

$washerObj = Join-Path $repoRoot 'assets\models\ore_washer\ore_washer.obj'
if (Test-Path -LiteralPath $washerObj) {
    $argsList += "/resource:$washerObj,IndustrialRaft.Assets.ore_washer.obj"
}

$electrolyzerObj = Join-Path $repoRoot 'assets\models\chemical_electrolyzer\chemical_electrolyzer.obj'
if (Test-Path -LiteralPath $electrolyzerObj) {
    $argsList += "/resource:$electrolyzerObj,IndustrialRaft.Assets.chemical_electrolyzer.obj"
}

$crusherObj = Join-Path $repoRoot 'assets\models\ore_crusher\ore_crusher.obj'
if (Test-Path -LiteralPath $crusherObj) {
    $argsList += "/resource:$crusherObj,IndustrialRaft.Assets.ore_crusher.obj"
}

$crusherRig = Join-Path $repoRoot 'assets\models\ore_crusher\ore_crusher_instruments.txt'
if (Test-Path -LiteralPath $crusherRig) {
    $argsList += "/resource:$crusherRig,IndustrialRaft.Assets.ore_crusher_instruments.txt"
}

$crusherTexDir = Join-Path $repoRoot 'assets\models\ore_crusher'
$crusherTexMap = @{
    'ore_crusher_albedo.png'   = 'IndustrialRaft.Assets.ore_crusher_albedo.png'
    'ore_crusher_normal.png'   = 'IndustrialRaft.Assets.ore_crusher_normal.png'
    'ore_crusher_metgloss.png' = 'IndustrialRaft.Assets.ore_crusher_metgloss.png'
    'ore_crusher_ao.png'       = 'IndustrialRaft.Assets.ore_crusher_ao.png'
}
foreach ($kv in $crusherTexMap.GetEnumerator()) {
    $texPath = Join-Path $crusherTexDir $kv.Key
    if (Test-Path -LiteralPath $texPath) {
        $argsList += "/resource:$texPath,$($kv.Value)"
    }
}

$itemsObjDir = Join-Path $repoRoot 'assets\models\items'
$itemObjMap = @{
    'item_ingot.obj'   = 'IndustrialRaft.Assets.item_ingot.obj'
    'item_glass.obj'   = 'IndustrialRaft.Assets.item_glass.obj'
    'item_ore.obj'     = 'IndustrialRaft.Assets.item_ore.obj'
    'item_dust.obj'    = 'IndustrialRaft.Assets.item_dust.obj'
    'item_slurry.obj'  = 'IndustrialRaft.Assets.item_slurry.obj'
    'item_crystal.obj' = 'IndustrialRaft.Assets.item_crystal.obj'
}
foreach ($kv in $itemObjMap.GetEnumerator()) {
    $objPath = Join-Path $itemsObjDir $kv.Key
    if (Test-Path -LiteralPath $objPath) {
        $argsList += "/resource:$objPath,$($kv.Value)"
    }
}

$toolsObjDir = Join-Path $repoRoot 'assets\models\electric_tools'
$toolObjMap = @{
    'electric_knife.obj'  = 'IndustrialRaft.Assets.electric_knife.obj'
    'electric_axe.obj'    = 'IndustrialRaft.Assets.electric_axe.obj'
    'electric_shovel.obj' = 'IndustrialRaft.Assets.electric_shovel.obj'
    'electric_bow.obj'    = 'IndustrialRaft.Assets.electric_bow.obj'
}
foreach ($kv in $toolObjMap.GetEnumerator()) {
    $objPath = Join-Path $toolsObjDir $kv.Key
    if (Test-Path -LiteralPath $objPath) {
        $argsList += "/resource:$objPath,$($kv.Value)"
    }
}

$audioGenDir = Join-Path $repoRoot 'assets\audio\generated'
$engineWavMap = @{
    'A_start_nautical.wav' = 'IndustrialRaft.Assets.electric_engine_start.wav'
    'A_loop_nautical.wav'  = 'IndustrialRaft.Assets.electric_engine_loop.wav'
    'A_stop_nautical.wav'  = 'IndustrialRaft.Assets.electric_engine_stop.wav'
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
