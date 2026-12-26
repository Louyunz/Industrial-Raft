$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "C# compiler not found: $csc"
}

$outDir = Join-Path $repoRoot 'build\tests'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outExe = Join-Path $outDir 'IndustrialRaft.Tests.exe'

$sources = @(
    (Join-Path $repoRoot 'src\IndustrialRaft\Core\RuntimeRole.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Utils\MiniJson.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Utils\LocalizationStore.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Config\GameConfigModels.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Config\GameConfigStore.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Power\PowerBalanceSolver.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Logistics\AutomationPortTypes.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Logistics\MachineItemBuffer.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Logistics\ConveyorPathMath.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Logistics\ConveyorLaneSimulator.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Logistics\StorageHopperLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Fluids\WaterPipeNetworkSolver.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Fluids\FluidTankLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Processors\BatchDischargeStepper.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\SmallSprinklerLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\InductionCookerLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\PowerExpansionLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\IndustrialDesalinatorLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\IndustrialWaterTankLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\EjectionSeat\EjectionSeatLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Genetics\PlantGeneCatalog.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\Genetics\GeneEditorLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\TechTree\TechTreeCatalog.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\TechTree\TechTreeState.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\TechTree\SupercomputerLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\DroneTrading\TrashCompactorLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\DroneTrading\DroneTradingStationLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Assembler\AutoAssemblerLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Logistics\NetExtractorLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Farming\FarmFenceGeometry.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Farming\FarmBotPathfinder.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Farming\FarmBotStationLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Mining\ShallowMiningLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Mining\DeepMiningLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Biofuel\BiofuelFactoryLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\Architecture\SlopedRoofDoorLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Client\Presenters\RadarScopeLut.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\CationCannon\CationCannonTraverseLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Machines\CationCannon\CationCannonHullDamageLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\ShipSnapshotRemapper.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\DigitalStorage\StorageDiskCodec.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\DigitalStorage\StorageDiskData.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\DigitalStorage\DigitalStorageDriveLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\DigitalStorage\DigitalStorageNetworkLogic.cs'),
    (Join-Path $repoRoot 'src\IndustrialRaft\Systems\DigitalStorage\DigitalDataNetworkGraphLogic.cs'),
    (Join-Path $repoRoot 'tests\IndustrialRaft.Tests\Program.cs')
)

& $csc /nologo /optimize+ /utf8output "/out:$outExe" @sources
if ($LASTEXITCODE -ne 0) {
    throw "Test compilation failed with exit code $LASTEXITCODE"
}

& $outExe
if ($LASTEXITCODE -ne 0) {
    throw "Unit tests failed with exit code $LASTEXITCODE"
}
