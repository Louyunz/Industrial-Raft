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
    (Join-Path $managed 'UnityEngine.dll'),
    (Join-Path $managed 'UnityEngine.CoreModule.dll'),
    (Join-Path $managed 'UnityEngine.PhysicsModule.dll'),
    (Join-Path $managed 'UnityEngine.AnimationModule.dll'),
    (Join-Path $managed 'UnityEngine.InputLegacyModule.dll'),
    (Join-Path $managed 'UnityEngine.UI.dll'),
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
