param(
    [string]$RaftDir = 'D:\Program Files (x86)\Steam\steamapps\common\Raft',
    [switch]$NoDeploy,
    [switch]$EmbedAssets,
    [switch]$SkipAssetSync,
    [switch]$ExportIcons
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $repoRoot 'src\IndustrialRaft'
$buildRoot = Join-Path $repoRoot 'build'
$pkgDir = Join-Path $buildRoot 'IndustrialRaft'
$pkgAssetsDir = Join-Path $pkgDir 'Assets'
$outDll = Join-Path $pkgDir 'IndustrialRaft.dll'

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
    (Join-Path $managed 'UnityEngine.AssetBundleModule.dll'),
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

function Collect-RuntimeAssets {
    $result = New-Object 'System.Collections.Generic.List[object]'
    $seenNames = @{}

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

        foreach ($asset in $discoveredAssets) {
            if ($seenNames.ContainsKey($asset.Name)) {
                continue
            }
            $seenNames[$asset.Name] = $true

            $category = 'models'
            if ($asset.Extension -ieq '.png') {
                $category = 'textures'
            } elseif ($asset.Name -like '*_instruments.txt') {
                $category = 'manifests'
            }

            $result.Add([PSCustomObject]@{
                SourcePath   = $asset.FullName
                TargetName   = $asset.Name
                ResourceName = "IndustrialRaft.Assets.$($asset.Name)"
                Category     = $category
            })
        }
    }

    $iconsRoot = Join-Path $repoRoot 'assets\textures\icons'
    if (Test-Path -LiteralPath $iconsRoot) {
        $discoveredIcons = Get-ChildItem -LiteralPath $iconsRoot -Filter 'icon_*.png' -File | Sort-Object FullName
        foreach ($iconFile in $discoveredIcons) {
            if ($seenNames.ContainsKey($iconFile.Name)) {
                continue
            }
            $seenNames[$iconFile.Name] = $true

            $result.Add([PSCustomObject]@{
                SourcePath   = $iconFile.FullName
                TargetName   = $iconFile.Name
                ResourceName = "IndustrialRaft.Assets.$($iconFile.Name)"
                Category     = 'icons'
            })
        }
    }

    $shadersRoot = Join-Path $repoRoot 'assets\shaders'
    if (Test-Path -LiteralPath $shadersRoot) {
        $discoveredBundles = Get-ChildItem -LiteralPath $shadersRoot -Filter '*.bundle' -File | Sort-Object FullName
        foreach ($bundleFile in $discoveredBundles) {
            if ($seenNames.ContainsKey($bundleFile.Name)) {
                continue
            }
            $seenNames[$bundleFile.Name] = $true

            $result.Add([PSCustomObject]@{
                SourcePath   = $bundleFile.FullName
                TargetName   = $bundleFile.Name
                ResourceName = "IndustrialRaft.Assets.$($bundleFile.Name)"
                Category     = 'shaders'
            })
        }
    }

    $audioGenDir = Join-Path $repoRoot 'assets\audio\generated'
    $audioMap = [ordered]@{
        'A_start_nautical.wav'   = 'electric_engine_start.wav'
        'A_loop_nautical.wav'    = 'electric_engine_loop.wav'
        'A_stop_nautical.wav'    = 'electric_engine_stop.wav'
        'cation_fire.wav'        = 'cation_fire.wav'
        'cation_impact_tear.wav' = 'cation_impact_tear.wav'
        'cation_explosion.wav'   = 'cation_explosion.wav'
        'terminal_btn_click.wav'   = 'terminal_btn_click.wav'
        'terminal_dial_click.wav'  = 'terminal_dial_click.wav'
        'terminal_fire_btn.wav'    = 'terminal_fire_btn.wav'
        'terminal_btn_denied.wav'  = 'terminal_btn_denied.wav'
        'terminal_guard_open.wav'  = 'terminal_guard_open.wav'
        'terminal_guard_close.wav' = 'terminal_guard_close.wav'
        'terminal_arm_alarm.wav'   = 'terminal_arm_alarm.wav'
        'terminal_arm_loop.wav'    = 'terminal_arm_loop.wav'
        'supercomputer_tech_unlock.wav' = 'supercomputer_tech_unlock.wav'
        'supercomputer_fan_loop.wav'    = 'supercomputer_fan_loop.wav'
        # Batch 1: 共享面板/高压断路器 + 原型电机 + 四大矿石加工机
        'batch1\shared_breaker_close.wav'    = 'shared_breaker_close.wav'
        'batch1\shared_breaker_open.wav'     = 'shared_breaker_open.wav'
        'batch1\shared_rotary_click.wav'     = 'shared_rotary_click.wav'
        'batch1\shared_estop_press.wav'      = 'shared_estop_press.wav'
        'batch1\shared_estop_reset.wav'      = 'shared_estop_reset.wav'
        'batch1\gen_loop.wav'                = 'gen_loop.wav'
        'batch1\gen_start.wav'               = 'gen_start.wav'
        'batch1\gen_stop.wav'                = 'gen_stop.wav'
        'batch1\gen_refuel.wav'              = 'gen_refuel.wav'
        'batch1\crusher_loop_bed.wav'        = 'crusher_loop_bed.wav'
        'batch1\crusher_crack_01.wav'        = 'crusher_crack_01.wav'
        'batch1\crusher_crack_02.wav'        = 'crusher_crack_02.wav'
        'batch1\crusher_crack_03.wav'        = 'crusher_crack_03.wav'
        'batch1\eaf_loop_bed.wav'            = 'eaf_loop_bed.wav'
        'batch1\eaf_arc_snap_01.wav'         = 'eaf_arc_snap_01.wav'
        'batch1\eaf_arc_snap_02.wav'         = 'eaf_arc_snap_02.wav'
        'batch1\eaf_arc_snap_03.wav'         = 'eaf_arc_snap_03.wav'
        'batch1\eaf_overload_explosion.wav'  = 'eaf_overload_explosion.wav'
        'batch1\washer_loop_bed.wav'         = 'washer_loop_bed.wav'
        'batch1\washer_splash_01.wav'        = 'washer_splash_01.wav'
        'batch1\electrolyzer_loop_bed.wav'   = 'electrolyzer_loop_bed.wav'
        'batch1\electrolyzer_start.wav'      = 'electrolyzer_start.wav'
        # Batch 2: 电磁炉 + 小型洒水器 + 相控阵雷达塔 + 工具充电站
        'batch2\induction_install.wav'       = 'induction_install.wav'
        'batch2\induction_uninstall.wav'     = 'induction_uninstall.wav'
        'batch2\induction_loop_heating.wav'  = 'induction_loop_heating.wav'
        'batch2\induction_relay_tick.wav'    = 'induction_relay_tick.wav'
        'batch2\sprinkler_spray_loop.wav'    = 'sprinkler_spray_loop.wav'
        'batch2\sprinkler_valve_on.wav'      = 'sprinkler_valve_on.wav'
        'batch2\sprinkler_valve_off.wav'     = 'sprinkler_valve_off.wav'
        'batch2\sprinkler_pour_water.wav'    = 'sprinkler_pour_water.wav'
        'batch2\radar_tower_power_on.wav'    = 'radar_tower_power_on.wav'
        'batch2\radar_tower_loop_active.wav' = 'radar_tower_loop_active.wav'
        'batch2\radar_tower_power_off.wav'   = 'radar_tower_power_off.wav'
        'batch2\charger_dock.wav'            = 'charger_dock.wav'
        'batch2\charger_undock.wav'          = 'charger_undock.wav'
        'batch2\charger_loop_charging.wav'   = 'charger_loop_charging.wav'
        'batch2\charger_complete.wav'        = 'charger_complete.wav'
        # Batch 3: 储电模块 + 电容模块 + 工业电灯 + 电缆连接头（注：Batch 4 物流不接入以防工厂过吵）
        'batch3\battery_mode_switch.wav'     = 'battery_mode_switch.wav'
        'batch3\battery_loop_active.wav'     = 'battery_loop_active.wav'
        'batch3\capacitor_mode_switch.wav'   = 'capacitor_mode_switch.wav'
        'batch3\capacitor_loop_whine.wav'    = 'capacitor_loop_whine.wav'
        'batch3\capacitor_surge_discharge.wav' = 'capacitor_surge_discharge.wav'
        'batch3\lamp_toggle_on.wav'          = 'lamp_toggle_on.wav'
        'batch3\lamp_toggle_off.wav'         = 'lamp_toggle_off.wav'
        'batch3\lamp_ballast_hum.wav'        = 'lamp_ballast_hum.wav'
        'batch3\cable_plug_connect.wav'      = 'cable_plug_connect.wav'
        'batch3\cable_plug_disconnect.wav'   = 'cable_plug_disconnect.wav'
        # Power Expansion Pack: 工业风力发电机 + 工业太阳能光伏板 + 高功率生物燃料涡轮发电机
        'power_expansion\wind_turbine_loop.wav'    = 'wind_turbine_loop.wav'
        'power_expansion\solar_panel_loop.wav'     = 'solar_panel_loop.wav'
        'power_expansion\biofuel_turbine_start.wav'= 'biofuel_turbine_start.wav'
        'power_expansion\biofuel_turbine_loop.wav' = 'biofuel_turbine_loop.wav'
        'power_expansion\biofuel_turbine_stop.wav' = 'biofuel_turbine_stop.wav'
        # Water Loop Pack: 工业反渗透净水机水泵低频循环音效
        'water_loop\desalinator_pump_loop.wav'     = 'desalinator_pump_loop.wav'
        # Biofuel Factory: 工业生物燃料工厂发酵搅拌与精馏循环音效
        'biofuel_factory\biofuel_factory_loop.wav' = 'biofuel_factory_loop.wav'
    }
    foreach ($kv in $audioMap.GetEnumerator()) {
        $wavPath = Join-Path $audioGenDir $kv.Key
        if (Test-Path -LiteralPath $wavPath) {
            $result.Add([PSCustomObject]@{
                SourcePath   = $wavPath
                TargetName   = $kv.Value
                ResourceName = "IndustrialRaft.Assets.$($kv.Value)"
                Category     = 'audio'
            })
        }
    }

    $locRoot = Join-Path $repoRoot 'assets\localization'
    if (Test-Path -LiteralPath $locRoot) {
        $locFiles = Get-ChildItem -LiteralPath $locRoot -File | Where-Object {
            $_.Extension -ieq '.txt' -or $_.Extension -ieq '.bin'
        } | Sort-Object FullName
        foreach ($lf in $locFiles) {
            if ($seenNames.ContainsKey($lf.Name)) {
                continue
            }
            $seenNames[$lf.Name] = $true

            $result.Add([PSCustomObject]@{
                SourcePath   = $lf.FullName
                TargetName   = $lf.Name
                ResourceName = "IndustrialRaft.Assets.$($lf.Name)"
                Category     = 'localization'
            })
        }
    }

    $cfgRoot = Join-Path $repoRoot 'assets\config'
    if (Test-Path -LiteralPath $cfgRoot) {
        $cfgFiles = Get-ChildItem -LiteralPath $cfgRoot -Filter '*.json' -File | Sort-Object FullName
        foreach ($cf in $cfgFiles) {
            if ($seenNames.ContainsKey($cf.Name)) {
                continue
            }
            $seenNames[$cf.Name] = $true

            $result.Add([PSCustomObject]@{
                SourcePath   = $cf.FullName
                TargetName   = $cf.Name
                ResourceName = "IndustrialRaft.Assets.$($cf.Name)"
                Category     = 'config'
            })
        }
    }

    return $result
}

function Sync-RuntimeAssets {
    param(
        [Parameter(Mandatory = $true)] $Assets,
        [Parameter(Mandatory = $true)] [string]$DestAssetsRoot
    )

    New-Item -ItemType Directory -Force -Path $DestAssetsRoot | Out-Null

    $expectedPaths = @{}
    $copied = 0
    $skipped = 0

    foreach ($item in $Assets) {
        $subDir = Join-Path $DestAssetsRoot $item.Category
        if (-not (Test-Path -LiteralPath $subDir)) {
            New-Item -ItemType Directory -Force -Path $subDir | Out-Null
        }

        $destFile = Join-Path $subDir $item.TargetName
        $expectedPaths[$destFile.ToLowerInvariant()] = $true

        $needCopy = $true
        if (Test-Path -LiteralPath $destFile) {
            $srcInfo = Get-Item -LiteralPath $item.SourcePath
            $dstInfo = Get-Item -LiteralPath $destFile
            if ($srcInfo.Length -eq $dstInfo.Length -and $srcInfo.LastWriteTimeUtc -eq $dstInfo.LastWriteTimeUtc) {
                $needCopy = $false
            }
        }

        if ($needCopy) {
            Copy-Item -LiteralPath $item.SourcePath -Destination $destFile -Force
            $copied++
        } else {
            $skipped++
        }
    }

    $removed = 0
    Get-ChildItem -LiteralPath $DestAssetsRoot -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
        if (-not $expectedPaths.ContainsKey($_.FullName.ToLowerInvariant())) {
            Remove-Item -LiteralPath $_.FullName -Force
            $removed++
        }
    }

    return [PSCustomObject]@{
        Copied  = $copied
        Skipped = $skipped
        Removed = $removed
    }
}

New-Item -ItemType Directory -Force -Path $pkgDir | Out-Null

# Remove stale legacy flat build/IndustrialRaft.dll if present
$legacyBuildDll = Join-Path $buildRoot 'IndustrialRaft.dll'
if (Test-Path -LiteralPath $legacyBuildDll) {
    Remove-Item -LiteralPath $legacyBuildDll -Force
}

if ($ExportIcons) {
    $exportScript = Join-Path $PSScriptRoot 'export-icons.ps1'
    if (-not (Test-Path -LiteralPath $exportScript)) {
        throw "Icon export script not found: $exportScript"
    }
    Write-Host "Exporting item icons via $exportScript..."
    & $exportScript
    if ($LASTEXITCODE -ne 0) {
        throw "export-icons.ps1 failed with exit code $LASTEXITCODE"
    }
}

$runtimeAssets = Collect-RuntimeAssets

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

if ($EmbedAssets) {
    foreach ($asset in $runtimeAssets) {
        $argsList += "/resource:$($asset.SourcePath),$($asset.ResourceName)"
    }
}

$argsList += $sourceFiles

$rspPath = Join-Path $repoRoot 'build\csc.rsp'
$rspArgs = $argsList | Where-Object { $_ -ne '/noconfig' }
$rspLines = foreach ($a in $rspArgs) {
    if ($a -match '\s' -and -not ($a.StartsWith('"') -and $a.EndsWith('"'))) {
        "`"$a`""
    } else {
        $a
    }
}
[System.IO.File]::WriteAllLines($rspPath, $rspLines, (New-Object System.Text.UTF8Encoding($false)))

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$modeLabel = if ($EmbedAssets) { 'embedded-assets' } else { 'external-assets' }
Write-Host "Compiling $($sourceFiles.Count) source files ($modeLabel)..."
& $csc /noconfig "@$rspPath"
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}
$sw.Stop()

$dllSizeKB = [math]::Round((Get-Item -LiteralPath $outDll).Length / 1KB, 1)
Write-Host ("Build succeeded in {0:F2}s: {1} ({2} KB)" -f $sw.Elapsed.TotalSeconds, $outDll, $dllSizeKB)

if (-not $EmbedAssets -and -not $SkipAssetSync) {
    $syncStats = Sync-RuntimeAssets -Assets $runtimeAssets -DestAssetsRoot $pkgAssetsDir
    Write-Host ("Staged runtime assets -> {0} (copied: {1}, up-to-date: {2}, removed: {3})" -f $pkgAssetsDir, $syncStats.Copied, $syncStats.Skipped, $syncStats.Removed)
} elseif ($EmbedAssets -and (Test-Path -LiteralPath $pkgAssetsDir)) {
    Remove-Item -LiteralPath $pkgAssetsDir -Recurse -Force
}

if (-not $NoDeploy) {
    if (-not (Test-Path -LiteralPath $pluginsDir)) {
        throw "BepInEx plugins directory not found: $pluginsDir"
    }

    # Remove legacy flat plugin DLL so BepInEx never loads two copies
    $legacyPluginDll = Join-Path $pluginsDir 'IndustrialRaft.dll'
    if (Test-Path -LiteralPath $legacyPluginDll) {
        Remove-Item -LiteralPath $legacyPluginDll -Force
        Write-Host "Removed legacy flat plugin: $legacyPluginDll"
    }

    $destModDir = Join-Path $pluginsDir 'IndustrialRaft'
    New-Item -ItemType Directory -Force -Path $destModDir | Out-Null

    $destDll = Join-Path $destModDir 'IndustrialRaft.dll'
    Copy-Item -LiteralPath $outDll -Destination $destDll -Force
    Write-Host "Deployed DLL -> $destDll"

    if (-not $EmbedAssets -and -not $SkipAssetSync) {
        $destAssetsDir = Join-Path $destModDir 'Assets'
        $deployStats = Sync-RuntimeAssets -Assets $runtimeAssets -DestAssetsRoot $destAssetsDir
        Write-Host ("Deployed assets -> {0} (copied: {1}, up-to-date: {2}, removed: {3})" -f $destAssetsDir, $deployStats.Copied, $deployStats.Skipped, $deployStats.Removed)
    }
}
