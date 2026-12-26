using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Machines.Architecture;
using IndustrialRaft.Machines.Assembler;
using IndustrialRaft.Machines.Biofuel;
using IndustrialRaft.Machines.DroneTrading;
using IndustrialRaft.Machines.Farming;
using IndustrialRaft.Machines.Logistics;
using IndustrialRaft.Machines.Mining;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Systems.Genetics;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Systems.TechTree;
using IndustrialRaft.Utils;

namespace IndustrialRaft.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Console.WriteLine("=== Industrial Raft Pure Logic Unit Tests ===");

            LoadRealConfigForTests();

            Run("Config_RealJsonFilesLoadCleanlyWithZeroErrors", TestRealJsonFilesLoadCleanlyWithZeroErrors);
            Run("Config_MissingFilesLeaveEmptyAndLogErrors", TestMissingFilesLeaveEmptyAndLogErrors);
            Run("Config_MalformedJsonLeavesEmptyAndLogsSyntaxErrors", TestMalformedJsonLeavesEmptyAndLogsSyntaxErrors);
            Run("Config_PartialMissingFieldsLeaveEmptyAndLogErrors", TestPartialMissingFieldsLeaveEmptyAndLogErrors);
            Run("Config_RuntimeMissingQueryLogsOnceAndReturnsNull", TestRuntimeMissingQueryLogsOnceAndReturnsNull);
            Run("Localization_MissingFileReturnsRawKeyAndLogsErrors", TestLocalizationMissingFileReturnsRawKeyAndLogsErrors);
            Run("Localization_MissingEntryAndFormatErrorReturnRawKeyAndLogOnce", TestLocalizationMissingEntryAndFormatErrorReturnRawKeyAndLogOnce);
            Run("Fluid_AnyWaterAndFreshWaterTankLogic", TestFluidTankLogicAndConfigs);
            Run("FluidPipe_ItemNameAllowListStrictness", TestWaterPipeItemNameAllowList);
            Run("FluidPipe_GridSnapAndOrthogonalNeighbors", TestWaterPipeGridSnapAndNeighbors);
            Run("FluidPipe_InletDirectionAndOcclusion", TestWaterPipeInletDirectionAndOcclusion);
            Run("FluidPipe_MultiHop3DBfsAndSourcePorts", TestWaterPipeMultiHop3DBfsAndSourcePorts);
            Run("FluidPipe_CationCannonAndWetProcessorInletCoords", TestCationCannonAndWetProcessorInletCoords);
            Run("FluidPipe_VisualBitmaskBendingAndRestore", TestWaterPipeVisualBitmaskBendingAndRestore);
            Run("SmallSprinkler_CoverageSquareCornersSixthTileAndVertical", TestSmallSprinklerCoverageSquareAndVerticalFilter);
            Run("SmallSprinkler_InletGeometryPowerAndConfig", TestSmallSprinklerInletGeometryAndPowerDemand);
            Run("InductionCooker_InfiniteFuelPowerAndConfig", TestInductionCookerInfiniteFuelPowerAndConfig);
            Run("EjectionSeat_BallisticsParamsImpactAndConfig", TestEjectionSeatBallisticsParamsImpactAndConfig);
            Run("Genetics_CatalogPayloadCodecAndEditorWorkflow", TestGeneticsCatalogPayloadAndEditorWorkflow);
            Run("TechTree_CatalogPrereqsSupercomputerComputeAndWaterCooling", TestTechTreeAndSupercomputerWorkflow);
            Run("PowerExpansion_WindTurbineOutputCurveHeightSpeedGust", TestPowerExpansionWindTurbine);
            Run("PowerExpansion_SolarPanelDayNightCurveAndNightZero", TestPowerExpansionSolarPanel);
            Run("PowerExpansion_BiofuelTurbineGearsFuelBurnAndRefuel", TestPowerExpansionBiofuelTurbine);
            Run("WaterLoop_IndustrialDesalinatorProductionPowerAndOutlet", TestWaterLoopIndustrialDesalinator);
            Run("WaterLoop_IndustrialWaterTankBufferEqualizationAndPriority", TestWaterLoopIndustrialWaterTankAndPipePriority);
            Run("WaterLoop_PrioritySupplyToConsumersAndVanillaBuffers", TestWaterLoopPrioritySupplyToConsumersAndVanillaBuffers);
            Run("DroneTrading_TrashCompactorPointsCyclePowerAndPersist", TestTrashCompactorLogicAndConfig);
            Run("DroneTrading_StationFlightDeliveryHitTestAndPersist", TestDroneTradingStationLogicAndConfig);
            Run("DroneTrading_ExternalOffersRegisterMergeAndUnregister", TestDroneTradingExternalOffersApi);
            Run("AutoAssembler_FourIngredientRecipesModesScreenHitAndPersist", TestAutoAssemblerLogicAndConfig);
            Run("NetExtractor_CoverageFilterBarrelBackpressureAndPersist", TestNetExtractorLogicAndConfig);
            Run("Logistics_MetadataExclusiveStringPassthroughAndRoundTrip", TestLogisticsMetadataExclusiveStringPassthrough);
            Run("Farming_FenceGeometryAabbConvexHullAndMargin", TestFarmFenceGeometry);
            Run("Farming_BotPathfinderAStarAvoidsObstaclesAndFindsApproach", TestFarmBotPathfinder);
            Run("Farming_StationLogicNoFenceStandbyTransgenicSelfLoopAndPersist", TestFarmBotStationLogicAndConfig);
            Run("Mining_ShallowFilterMaskTerminalHitTestHarvestAndPersist", TestShallowMiningLogic);
            Run("Mining_DeepVeinLedgerCoolantDrillBitTitaniumAndPersist", TestDeepMiningLogicAndVeins);
            Run("BiofuelFactory_DualIngredientIntakePipeReserveAndBottling", TestBiofuelFactoryLogicAndConfig);
            Run("SlopedRoofDoor_SlopeKinematicsClearanceAndStateCodec", TestSlopedRoofDoorLogic);
            Run("CationCannon_HitboxSpecsObbCollisionAndTraverseArcLimits", TestCationCannonTraverseLogic);
            Run("CationCannon_HullDamageRayObbFalloffReinforcedAndMultiRaftShipRules", TestCationCannonHullDamageLogic);
            Run("ShipSnapshotRemapper_RemapsIndicesAndStripsTech", TestShipSnapshotRemapper);
            Run("DigitalStorage_ConfigAndCodecRoundTripAndSummary", TestDigitalStorageConfigAndCodec);
            Run("DigitalStorage_DiskCapsMetadataAndAntiNesting", TestDigitalStorageDiskCapsAndAntiNesting);
            Run("DigitalStorage_DriveBaysPowerAndStateDictRoundTrip", TestDigitalStorageDriveLogic);
            Run("DigitalStorage_NetworkPoolingConsolidationExtractAndHopper", TestDigitalStorageNetworkLogic);
            Run("DigitalStorage_MultiShipWirelessAnchorIsolation", TestDigitalStorageMultiShipWirelessAnchorIsolation);
            Run("DigitalStorage_ShipSnapshotRemapperMedrvMebusRoundTrip", TestDigitalStorageShipSnapshotRemapper);
            Run("DigitalStorage_DataGraphIsolationAndAdjacency", TestDigitalDataGraphIsolationAndAdjacency);
            Run("DigitalStorage_PooledPowerAndNoFlickerTrip", TestDigitalDataGraphPooledPowerAndTrip);
            Run("DigitalStorage_ShipSnapshotRemapperMeLink", TestDigitalStorageMeLinkRemapper);
            Run("RadarScopeLut_MaskGridAndQuantizedAngle", TestRadarScopeLut);

            LoadRealConfigForTests();

            Run("Solver_SurplusChargesStorage", TestSurplusChargesStorage);
            Run("Solver_SurplusClampedByMaxCharge", TestSurplusClampedByMaxCharge);
            Run("Solver_DeficitCoveredByStorageDischarge", TestDeficitCoveredByStorageDischarge);
            Run("Solver_PureStorageIslandPowersLoad", TestPureStorageIslandPowersLoad);
            Run("Solver_OverloadTripsBreaker", TestOverloadTripsBreaker);
            Run("Solver_AlreadyTrippedStaysTripped", TestAlreadyTrippedStaysTripped);
            Run("Solver_HighLoadWarningAt85Percent", TestHighLoadWarningAt85Percent);
            Run("Solver_UnpoweredIdleGridDoesNotTrip", TestUnpoweredIdleGridDoesNotTrip);
            Run("Solver_SuppressTripPreventsFalseLatchDuringRestore", TestSuppressTripPreventsFalseLatchDuringRestore);
            Run("Solver_ClientSyncedTripHonoredAndNonTrippedSuppressed", TestClientSyncedTripHonoredAndNonTrippedSuppressed);
            Run("Topology_HorizontalDeckGridNeighbors", TestHorizontalDeckGridNeighbors);
            Run("Topology_VerticalCrossFloorNeighbors", TestVerticalCrossFloorNeighbors);
            Run("Topology_WallCornerCableVsGenerator", TestWallCornerCableVsGenerator);
            Run("Topology_RejectsDiagonalAndFarNodes", TestRejectsDiagonalAndFarNodes);
            Run("Logistics_BufferInputCapacityAndFilter", TestLogisticsBufferInputCapacityAndFilter);
            Run("Logistics_BufferAlternatingMainAndByproductPull", TestLogisticsBufferAlternatingMainAndByproductPull);
            Run("Logistics_BufferExtractGateAndItemFilter", TestLogisticsBufferExtractGateAndItemFilter);
            Run("Logistics_DefaultDenyAndScopedPortHandlerKeepsOutOfScopeOnBelt", TestDefaultDenyAndScopedPortHandlerKeepsOutOfScopeOnBelt);
            Run("Splitter_CanRouteToAnyConnectedOutputRejectsUnroutable", TestSplitterCanRouteToAnyConnectedOutputRejectsUnroutable);
            Run("Machines_AllLogicsRejectOutOfScopeWithoutStoring", TestAllMachineLogicsRejectOutOfScopeWithoutStoring);
            Run("Processor_BatchDischargeStepperEvenAndRemainder", TestBatchDischargeStepperEvenAndRemainder);
            Run("Processor_BatchDischargeStepperSmallBatch", TestBatchDischargeStepperSmallBatch);
            Run("Conveyor_LaneSpacingAndBackpressure", TestConveyorLaneSpacingAndBackpressure);
            Run("Conveyor_OutletHandoffAndManualInsert", TestConveyorOutletHandoffAndManualInsert);
            Run("Conveyor_CompactSerializationRoundTrip", TestConveyorCompactSerializationRoundTrip);
            Run("Conveyor_PathShortestVsStraightFirst", TestConveyorPathShortestVsStraightFirst);
            Run("Conveyor_PathElevationRampAndArcEval", TestConveyorPathElevationRampAndArcEval);
            Run("Conveyor_PathAvoidsObstacleStraightAndShortest", TestConveyorPathAvoidsObstacleStraightAndShortest);
            Run("Splitter_UnfilteredRoundRobinAndOverflow", TestSplitterUnfilteredRoundRobinAndOverflow);
            Run("Splitter_SideFilterStrictRouting", TestSplitterSideFilterStrictRouting);
            Run("Splitter_DualSameFilterAlternation", TestSplitterDualSameFilterAlternation);
            Run("Hopper_ExtractWithFilterAndDownstream", TestHopperExtractWithFilterAndDownstream);
            Run("Hopper_InsertBackpressureAndModeSwitch", TestHopperInsertBackpressureAndModeSwitch);
            Run("Hopper_InsertPullsFromUpstreamPort", TestHopperInsertPullsFromUpstreamPort);
            Run("Hopper_IdleDoesNotPullAndReturnsOrphanedItem", TestHopperIdleDoesNotPullAndReturnsOrphanedItem);
            Run("Hopper_FilterChangeMidExtractReturnsUnmatchedAndBlocksPull", TestHopperFilterChangeMidExtractReturnsUnmatchedAndBlocksPull);
            Run("Hopper_FilterChangeWhenChestFullHoldsSafelyWithoutLeak", TestHopperFilterChangeWhenChestFullHoldsSafelyWithoutLeak);
            Run("Hopper_InsertFilterStrictOnExternalAndUpstream", TestHopperInsertFilterStrictOnExternalAndUpstream);
            Run("RuntimeRole_ExplicitConfigOverridesEnvironment", TestRuntimeRoleExplicitConfigOverridesEnvironment);
            Run("RuntimeRole_AutoDetectsRaftDedicatedAndHeadlessSignals", TestRuntimeRoleAutoDetectsRaftDedicatedAndHeadlessSignals);

            Console.WriteLine(string.Format("=== Results: {0} passed, {1} failed ===", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static void AssertTrue(bool cond, string msg)
        {
            if (!cond) throw new Exception("Expected true: " + msg);
        }

        private static void AssertFalse(bool cond, string msg)
        {
            if (cond) throw new Exception("Expected false: " + msg);
        }

        private static void AssertNear(float actual, float expected, float eps, string label)
        {
            if (Math.Abs(actual - expected) > eps)
            {
                throw new Exception(string.Format("{0}: expected {1}, got {2}", label, expected, actual));
            }
        }

        private static void TestSurplusChargesStorage()
        {
            PowerBalanceInput input = new PowerBalanceInput();
            input.GenerationW = 360f;
            input.DemandW = 180f;
            input.MaxStorageChargeW = 240f;
            input.HasAnyGenerator = true;

            PowerBalanceResult r = PowerBalanceSolver.Solve(input);
            AssertTrue(r.IsPowered, "IsPowered");
            AssertFalse(r.IsTripped, "IsTripped");
            AssertNear(r.ConsumedW, 180f, 0.01f, "ConsumedW");
            AssertNear(r.StorageChargeW, 180f, 0.01f, "StorageChargeW");
            AssertNear(r.StorageDischargeW, 0f, 0.01f, "StorageDischargeW");
            AssertNear(r.GeneratorLoadRatio, 1.0f, 0.001f, "GeneratorLoadRatio");
            AssertTrue(r.IsHighLoad, "IsHighLoad at 100% gen output");
        }

        private static void TestSurplusClampedByMaxCharge()
        {
            PowerBalanceInput input = new PowerBalanceInput();
            input.GenerationW = 360f;
            input.DemandW = 60f;
            input.MaxStorageChargeW = 120f;
            input.HasAnyGenerator = true;

            PowerBalanceResult r = PowerBalanceSolver.Solve(input);
            AssertTrue(r.IsPowered, "IsPowered");
            AssertNear(r.StorageChargeW, 120f, 0.01f, "StorageChargeW");
            AssertNear(r.GeneratorLoadRatio, 0.5f, 0.001f, "GeneratorLoadRatio");
            AssertFalse(r.IsHighLoad, "IsHighLoad at 50%");
        }

        private static void TestDeficitCoveredByStorageDischarge()
        {
            PowerBalanceInput input = new PowerBalanceInput();
            input.GenerationW = 120f;
            input.DemandW = 300f;
            input.MaxStorageDischargeW = 360f;
            input.HasAnyGenerator = true;

            PowerBalanceResult r = PowerBalanceSolver.Solve(input);
            AssertTrue(r.IsPowered, "IsPowered");
            AssertFalse(r.IsTripped, "IsTripped");
            AssertNear(r.ConsumedW, 300f, 0.01f, "ConsumedW");
            AssertNear(r.StorageDischargeW, 180f, 0.01f, "StorageDischargeW");
            AssertNear(r.GeneratorLoadRatio, 1.0f, 0.001f, "GeneratorLoadRatio");
            AssertNear(r.LoadRatio, 300f / 120f, 0.001f, "LoadRatio (pure generation)");
            AssertNear(r.SupplyCapacityRatio, 300f / 480f, 0.001f, "SupplyCapacityRatio");
            AssertTrue(r.IsHighLoad, "IsHighLoad when generation is in deficit");
        }

        private static void TestPureStorageIslandPowersLoad()
        {
            PowerBalanceInput input = new PowerBalanceInput();
            input.GenerationW = 0f;
            input.DemandW = 150f;
            input.MaxStorageDischargeW = 360f;
            input.HasAnyGenerator = false;

            PowerBalanceResult r = PowerBalanceSolver.Solve(input);
            AssertTrue(r.IsPowered, "IsPowered");
            AssertFalse(r.IsTripped, "IsTripped");
            AssertNear(r.StorageDischargeW, 150f, 0.01f, "StorageDischargeW");
            AssertNear(r.GeneratorLoadRatio, 0f, 0.001f, "GeneratorLoadRatio");
            AssertNear(r.LoadRatio, 1.0f, 0.001f, "LoadRatio (pure storage)");
            AssertNear(r.SupplyCapacityRatio, 150f / 360f, 0.001f, "SupplyCapacityRatio");
        }

        private static void TestOverloadTripsBreaker()
        {
            PowerBalanceInput input = new PowerBalanceInput();
            input.GenerationW = 240f;
            input.DemandW = 400f;
            input.MaxStorageDischargeW = 100f;
            input.HasAnyGenerator = true;

            PowerBalanceResult r = PowerBalanceSolver.Solve(input);
            AssertTrue(r.IsTripped, "IsTripped");
            AssertTrue(r.NewlyTripped, "NewlyTripped");
            AssertFalse(r.IsPowered, "IsPowered");
            AssertNear(r.ConsumedW, 0f, 0.01f, "ConsumedW");
            AssertNear(r.LoadRatio, 400f / 240f, 0.001f, "LoadRatio (pure generation)");
            AssertNear(r.SupplyCapacityRatio, 400f / 340f, 0.001f, "SupplyCapacityRatio");
        }

        private static void TestAlreadyTrippedStaysTripped()
        {
            PowerBalanceInput input = new PowerBalanceInput();
            input.GenerationW = 360f;
            input.DemandW = 15f;
            input.HasAnyGenerator = true;
            input.WasTripped = true;

            PowerBalanceResult r = PowerBalanceSolver.Solve(input);
            AssertTrue(r.IsTripped, "IsTripped");
            AssertFalse(r.NewlyTripped, "NewlyTripped");
            AssertFalse(r.IsPowered, "IsPowered");
            AssertNear(r.ConsumedW, 0f, 0.01f, "ConsumedW");
        }

        private static void TestHighLoadWarningAt85Percent()
        {
            PowerBalanceInput input = new PowerBalanceInput();
            input.GenerationW = 200f;
            input.DemandW = 170f; // 85.0%
            input.HasAnyGenerator = true;

            PowerBalanceResult r = PowerBalanceSolver.Solve(input);
            AssertTrue(r.IsPowered, "IsPowered");
            AssertTrue(r.IsHighLoad, "IsHighLoad at exactly 85%");
        }

        private static void TestUnpoweredIdleGridDoesNotTrip()
        {
            PowerBalanceInput input = new PowerBalanceInput();
            input.GenerationW = 0f;
            input.DemandW = 80f;
            input.MaxStorageDischargeW = 0f;
            input.HasAnyGenerator = false;

            PowerBalanceResult r = PowerBalanceSolver.Solve(input);
            AssertFalse(r.IsTripped, "IsTripped");
            AssertFalse(r.IsPowered, "IsPowered");
            AssertNear(r.ConsumedW, 0f, 0.01f, "ConsumedW");
        }

        private static void TestSuppressTripPreventsFalseLatchDuringRestore()
        {
            PowerBalanceInput loading = new PowerBalanceInput();
            loading.GenerationW = 100f;
            loading.DemandW = 220f;
            loading.MaxStorageDischargeW = 0f;
            loading.HasAnyGenerator = true;
            loading.SuppressTrip = true;

            PowerBalanceResult r1 = PowerBalanceSolver.Solve(loading);
            AssertFalse(r1.IsTripped, "Should not trip during restore");
            AssertFalse(r1.NewlyTripped, "Should not newly trip during restore");
            AssertFalse(r1.IsPowered, "Should not power overloaded grid during restore");

            PowerBalanceInput restored = new PowerBalanceInput();
            restored.GenerationW = 100f;
            restored.DemandW = 220f;
            restored.MaxStorageDischargeW = 300f;
            restored.HasAnyGenerator = true;
            restored.WasTripped = r1.IsTripped;
            restored.SuppressTrip = false;

            PowerBalanceResult r2 = PowerBalanceSolver.Solve(restored);
            AssertFalse(r2.IsTripped, "Should remain untripped after storage restored");
            AssertTrue(r2.IsPowered, "Should be powered by gen + battery");
            AssertNear(r2.StorageDischargeW, 120f, 0.01f, "StorageDischargeW");
        }

        private static void TestHorizontalDeckGridNeighbors()
        {
            AssertTrue(PowerTopologyMath.AreRaftNeighbors(1.5f, 0f, 0f, false), "+X 1.5m deck");
            AssertTrue(PowerTopologyMath.AreRaftNeighbors(0f, 0.05f, -1.5f, false), "-Z 1.5m deck");
            AssertFalse(PowerTopologyMath.AreRaftNeighbors(0.3f, 0f, 0f, false), "too close on same tile");
        }

        private static void TestVerticalCrossFloorNeighbors()
        {
            AssertTrue(PowerTopologyMath.AreRaftNeighbors(0.1f, 1.21f, 0.1f, false), "half-floor vertical");
            AssertTrue(PowerTopologyMath.AreRaftNeighbors(0f, 2.42f, 0f, false), "full-floor vertical");
            AssertFalse(PowerTopologyMath.AreRaftNeighbors(0f, 3.63f, 0f, false), "1.5-floor too far");
        }

        private static void TestWallCornerCableVsGenerator()
        {
            AssertTrue(PowerTopologyMath.AreRaftNeighbors(0.75f, 0.75f, 0f, false), "cable wall-floor corner");
            AssertFalse(PowerTopologyMath.AreRaftNeighbors(0.75f, 0.75f, 0f, true), "generator excludes wall corner");
        }

        private static void TestRejectsDiagonalAndFarNodes()
        {
            AssertFalse(PowerTopologyMath.AreRaftNeighbors(1.5f, 0f, 1.5f, false), "diagonal tile");
            AssertFalse(PowerTopologyMath.AreRaftNeighbors(3.0f, 0f, 0f, false), "two tiles apart");
        }

        private static void TestLogisticsBufferInputCapacityAndFilter()
        {
            int changes = 0;
            MachineItemBuffer buf = new MachineItemBuffer(
                maxInputCapacity: 5,
                maxOutputCapacity: 10,
                maxByproductCapacity: 5,
                inputFilter: delegate(int idx) { return idx == 101 || idx == 102; },
                canExtractGate: null,
                onChanged: delegate { changes++; });

            IItemPortHandler input = buf.CreateInputHandler();
            AssertFalse(input.CanAccept(999), "rejects unfiltered item");
            AssertTrue(input.CanAccept(101), "accepts allowed item");
            AssertTrue(input.TryPush(101, 3) == 3, "pushes 3 items");
            AssertFalse(input.CanAccept(102), "rejects different item while non-empty");
            AssertTrue(input.TryPush(101, 5) == 2, "clamps partial push to remaining capacity");
            AssertFalse(input.CanAccept(101), "rejects when full");
            AssertTrue(changes == 2, "fires onChanged twice");
        }

        private static void TestLogisticsBufferAlternatingMainAndByproductPull()
        {
            MachineItemBuffer buf = new MachineItemBuffer(10, 10, 10);
            AssertTrue(buf.TryAddOutput(201, 2) == 2, "adds main output");
            AssertTrue(buf.TryAddByproduct(301, 2) == 2, "adds byproduct");

            IItemPortHandler output = buf.CreateOutputHandler();
            int firstItem, count;
            AssertTrue(output.TryPull(0, out firstItem, out count) && firstItem == 201 && count == 1, "pulls main first");
            int secondItem;
            AssertTrue(output.TryPull(0, out secondItem, out count) && secondItem == 301 && count == 1, "alternates to byproduct");
            int thirdItem;
            AssertTrue(output.TryPull(0, out thirdItem, out count) && thirdItem == 201 && count == 1, "alternates back to main");
            int fourthItem;
            AssertTrue(output.TryPull(0, out fourthItem, out count) && fourthItem == 301 && count == 1, "drains remaining byproduct");
            AssertTrue(output.PeekAvailableItem(0) == 0, "empty after draining both");
        }

        private static void TestLogisticsBufferExtractGateAndItemFilter()
        {
            bool gateOpen = false;
            MachineItemBuffer buf = new MachineItemBuffer(
                10,
                10,
                10,
                null,
                delegate { return gateOpen; },
                null);
            buf.TryAddOutput(201, 3);
            buf.TryAddByproduct(301, 2);

            IItemPortHandler output = buf.CreateOutputHandler();
            int item, count;
            AssertTrue(output.PeekAvailableItem(0) == 0, "blocked when gate closed");
            AssertFalse(output.TryPull(0, out item, out count), "cannot pull when gate closed");

            gateOpen = true;
            AssertTrue(output.PeekAvailableItem(301) == 301, "peeks filtered byproduct");
            AssertTrue(output.TryPull(301, out item, out count) && item == 301 && count == 1, "pulls first filtered byproduct");
            AssertTrue(output.TryPull(301, out item, out count) && item == 301 && count == 1, "pulls second filtered byproduct");
            AssertTrue(output.PeekAvailableItem(301) == 0, "filtered byproduct drained");
            AssertTrue(output.PeekAvailableItem(0) == 201, "main output still available");
        }

        private static void TestBatchDischargeStepperEvenAndRemainder()
        {
            BatchDischargeStepper stepper = new BatchDischargeStepper();
            int remaining = 17;
            int transferred = 0;
            stepper.Start(remaining, 6);
            AssertTrue(stepper.VisualSteps == 6, "clamps visual steps to max 6");
            AssertTrue(stepper.IsActive, "stepper active after start");

            int loops = 0;
            while (stepper.IsActive && loops < 10)
            {
                int delta = stepper.TriggerCurrentStep(remaining);
                AssertTrue(delta > 0, "each step transfers at least 1 item");
                AssertTrue(stepper.TriggerCurrentStep(remaining) == 0, "double trigger in same step returns 0");
                remaining -= delta;
                transferred += delta;
                bool done = stepper.CompleteCurrentStep(remaining);
                loops++;
                if (done) break;
            }

            AssertTrue(loops == 6, "completes in exactly 6 steps");
            AssertTrue(remaining == 0 && transferred == 17, "transfers exact total without remainder loss");
        }

        private static void TestBatchDischargeStepperSmallBatch()
        {
            BatchDischargeStepper stepper = new BatchDischargeStepper();
            int remaining = 2;
            int transferred = 0;
            stepper.Start(remaining, 6);
            AssertTrue(stepper.VisualSteps == 2, "uses total count when smaller than max steps");

            int d1 = stepper.TriggerCurrentStep(remaining);
            remaining -= d1;
            transferred += d1;
            AssertFalse(stepper.CompleteCurrentStep(remaining), "not done after step 1 of 2");

            int d2 = stepper.TriggerCurrentStep(remaining);
            remaining -= d2;
            transferred += d2;
            AssertTrue(stepper.CompleteCurrentStep(remaining), "done after step 2 of 2");
            AssertTrue(remaining == 0 && transferred == 2, "exact transfer for small batch");
        }

        private static void TestConveyorLaneSpacingAndBackpressure()
        {
            ConveyorLane lane = new ConveyorLane(10.0f);
            AssertTrue(lane.MaxSlots == 20, "10m belt holds 20 items at 0.50m spacing");
            AssertTrue(lane.TryInsertAtStart(101, 0f), "inserts first item at start");
            AssertFalse(lane.CanAcceptAtStart(), "blocks start insert before first moves past 0.50m");

            lane.Advance(0.55f);
            AssertTrue(lane.CanAcceptAtStart(), "accepts second item after 0.50m spacing cleared");
            AssertTrue(lane.TryInsertAtStart(102, 0f), "inserts second item");

            lane.Advance(0.55f);
            AssertTrue(lane.TryInsertAtStart(103, 0f), "inserts third item");

            // Push all items hard against blocked end and verify exact 0.50m backpressure spacing
            lane.Advance(20.0f);
            AssertNear(lane.GetItem(0).DistanceMeters, 10.0f, 0.005f, "frontmost clamped at 10.0m");
            AssertNear(lane.GetItem(1).DistanceMeters, 9.50f, 0.005f, "second backs up at 9.50m");
            AssertNear(lane.GetItem(2).DistanceMeters, 9.00f, 0.005f, "third backs up at 9.00m");
        }

        private static void TestConveyorOutletHandoffAndManualInsert()
        {
            ConveyorLane lane = new ConveyorLane(2.0f);
            AssertTrue(lane.MaxSlots == 4, "2m belt holds 4 items");
            AssertTrue(lane.TryInsertAtDistance(201, 0.60f), "manual insert at 0.60m");
            AssertTrue(lane.PeekReadyAtEnd() == 0, "not ready before reaching end");

            lane.Advance(1.50f);
            AssertTrue(lane.PeekReadyAtEnd() == 201, "peeks 201 at end");
            int taken;
            AssertTrue(lane.TryConsumeAtEnd(out taken) && taken == 201, "consumes 201 at end");
            AssertTrue(lane.IsEmpty, "empty after outlet handoff");

            AssertTrue(lane.TryInsertAtStart(301, 1.80f), "inserts near end");
            AssertTrue(lane.TryInsertAtStart(302, 0.10f), "inserts near start");
            AssertTrue(lane.TryInsertAtDistance(303, 0.95f), "manual insert finds middle gap");
            AssertTrue(lane.Count == 3, "holds 3 items");
            System.Collections.Generic.List<int> refunded = new System.Collections.Generic.List<int>();
            AssertTrue(lane.TakeAll(refunded) == 3 && refunded.Count == 3, "refunds all 3 items on destroy");
            AssertTrue(lane.IsEmpty, "empty after TakeAll");
        }

        private static void TestConveyorCompactSerializationRoundTrip()
        {
            ConveyorLane a = new ConveyorLane(6.0f);
            a.TryInsertAtStart(29013, 4.82f);
            a.TryInsertAtStart(14, 1.41f);
            string encoded = a.SerializeCompact();

            ConveyorLane b = new ConveyorLane(6.0f);
            b.DeserializeCompact(encoded);
            AssertTrue(b.Count == 2, "restored 2 items");
            AssertTrue(b.GetItem(0).ItemIndex == 29013, "front item index preserved");
            AssertNear(b.GetItem(0).DistanceMeters, 4.82f, 0.005f, "front distance preserved");
            AssertTrue(b.GetItem(1).ItemIndex == 14, "rear item index preserved");
            AssertNear(b.GetItem(1).DistanceMeters, 1.41f, 0.005f, "rear distance preserved");
        }

        private static void TestConveyorPathShortestVsStraightFirst()
        {
            Vec3f p0 = new Vec3f(0f, 0.65f, 0f);
            Vec3f d0 = new Vec3f(1f, 0f, 0f);
            Vec3f p1 = new Vec3f(4f, 0.65f, 4f);
            Vec3f d1 = new Vec3f(0f, 0f, 1f);

            ConveyorPathResult shortest = ConveyorPathMath.BuildPath(p0, d0, p1, d1, ConveyorRouteMode.ShortestPath);
            ConveyorPathResult straight = ConveyorPathMath.BuildPath(p0, d0, p1, d1, ConveyorRouteMode.StraightFirst);

            AssertTrue(shortest.Samples.Count >= 10, "shortest has enough samples");
            AssertTrue(straight.Samples.Count >= 10, "straight has enough samples");
            AssertTrue(shortest.TotalLength < straight.TotalLength, "ShortestPath is strictly shorter than orthogonal StraightFirst");
            AssertTrue(straight.TotalLength <= ConveyorPathMath.MaxSingleItemLengthMeters, "L-route fits within 10m single item limit");

            Vec3f endPos, endTan;
            straight.EvaluateAtDistance(straight.TotalLength, out endPos, out endTan);
            AssertNear(endPos.X, p1.X, 0.02f, "endPos.X matches target");
            AssertNear(endPos.Z, p1.Z, 0.02f, "endPos.Z matches target");
        }

        private static void TestConveyorPathElevationRampAndArcEval()
        {
            // 模拟粉碎机出口 (0.65m) -> 电弧炉高位进料口 (1.78m)
            Vec3f p0 = new Vec3f(0f, 0.65f, 0f);
            Vec3f d0 = new Vec3f(1f, 0f, 0f);
            Vec3f p1 = new Vec3f(5f, 1.78f, 0f);
            Vec3f d1 = new Vec3f(1f, 0f, 0f);

            ConveyorPathResult path = ConveyorPathMath.BuildPath(p0, d0, p1, d1, ConveyorRouteMode.StraightFirst);
            AssertTrue(path.TotalLength > 5.0f && path.TotalLength < 6.0f, "elevated straight ramp length reasonable");

            Vec3f startEval, midEval, endEval, tan;
            path.EvaluateAtDistance(0f, out startEval, out tan);
            path.EvaluateAtDistance(path.TotalLength * 0.5f, out midEval, out tan);
            path.EvaluateAtDistance(path.TotalLength, out endEval, out tan);
            AssertNear(startEval.Y, 0.65f, 0.01f, "starts level at 0.65m");
            AssertNear(midEval.Y, (0.65f + 1.78f) * 0.5f, 0.08f, "smooth midpoint elevation");
            AssertNear(endEval.Y, 1.78f, 0.01f, "arrives level at 1.78m");
        }

        private static void TestConveyorPathAvoidsObstacleStraightAndShortest()
        {
            List<ConveyorObstacleRect> obstacles = new List<ConveyorObstacleRect>
            {
                new ConveyorObstacleRect(1.5f, 3.5f, 0.0f, 1.8f, -1.0f, 1.0f)
            };

            Vec3f p0 = new Vec3f(0f, 0.65f, 0f);
            Vec3f d0 = new Vec3f(1f, 0f, 0f);
            Vec3f p1 = new Vec3f(5f, 0.65f, 0f);
            Vec3f d1 = new Vec3f(1f, 0f, 0f);

            ConveyorPathResult straight = ConveyorPathMath.BuildPath(p0, d0, p1, d1, ConveyorRouteMode.StraightFirst, obstacles);
            ConveyorPathResult shortest = ConveyorPathMath.BuildPath(p0, d0, p1, d1, ConveyorRouteMode.ShortestPath, obstacles);

            AssertFalse(ConveyorPathMath.HasPathCollision(straight, obstacles, 0.30f, 0.16f, 0.48f), "StraightFirst A* routes around obstacle");
            AssertFalse(ConveyorPathMath.HasPathCollision(shortest, obstacles, 0.30f, 0.16f, 0.48f), "ShortestPath A* routes around obstacle");
            AssertTrue(straight.TotalLength > 5.0f, "StraightFirst detours around obstacle");
            AssertTrue(shortest.TotalLength <= straight.TotalLength + 0.25f, "ShortestPath is not significantly longer than StraightFirst");
            AssertTrue(straight.TotalLength <= ConveyorPathMath.MaxSingleItemLengthMeters, "detour fits within 10m limit");
        }

        private static void TestSplitterUnfilteredRoundRobinAndOverflow()
        {
            ConveyorSplitterRouter router = new ConveyorSplitterRouter();
            AssertTrue(router.ChooseOutput(100, true, true, true) == SplitterOutputChannel.Straight, "rr 1 -> Straight");
            AssertTrue(router.ChooseOutput(100, true, true, true) == SplitterOutputChannel.Left, "rr 2 -> Left");
            AssertTrue(router.ChooseOutput(100, true, true, true) == SplitterOutputChannel.Right, "rr 3 -> Right");
            AssertTrue(router.ChooseOutput(100, true, true, true) == SplitterOutputChannel.Straight, "rr 4 -> wraps to Straight");

            // Overflow when Left is blocked
            AssertTrue(router.ChooseOutput(100, true, false, true) == SplitterOutputChannel.Right, "skips blocked Left to Right");
        }

        private static void TestSplitterSideFilterStrictRouting()
        {
            ConveyorSplitterRouter router = new ConveyorSplitterRouter();
            router.LeftFilterItemIndex = 50; // e.g., Sand byproduct

            // Sand strictly routes Left; if Left is blocked, waits (never contaminates Straight!)
            AssertTrue(router.ChooseOutput(50, true, true, true) == SplitterOutputChannel.Left, "Sand routes Left");
            AssertTrue(router.ChooseOutput(50, true, false, true) == SplitterOutputChannel.None, "Sand waits if Left blocked");

            // Metal Dust (29013) never enters Left filter chute; balances between Straight & unfiltered Right
            AssertTrue(router.ChooseOutput(29013, true, true, false) == SplitterOutputChannel.Straight, "Dust goes Straight when Right unconnected");
            AssertTrue(router.ChooseOutput(29013, false, true, false) == SplitterOutputChannel.None, "Dust never leaks into filtered Left");
        }

        private static void TestSplitterDualSameFilterAlternation()
        {
            ConveyorSplitterRouter router = new ConveyorSplitterRouter();
            router.LeftFilterItemIndex = 77;
            router.RightFilterItemIndex = 77;

            AssertTrue(router.ChooseOutput(77, true, true, true) == SplitterOutputChannel.Left, "dual filter 1 -> Left");
            AssertTrue(router.ChooseOutput(77, true, true, true) == SplitterOutputChannel.Right, "dual filter 2 -> Right");
            AssertTrue(router.ChooseOutput(77, true, true, false) == SplitterOutputChannel.Left, "dual filter falls back to available Left");
        }

        private static void TestHopperExtractWithFilterAndDownstream()
        {
            System.Collections.Generic.List<int> chest = new System.Collections.Generic.List<int>(new int[] { 10, 20, 10 });
            IItemPortHandler chestHandler = new DelegateItemPortHandler(
                canAccept: delegate(int idx) { return chest.Count < 4; },
                tryPush: delegate(int idx, int max) { if (chest.Count >= 4) return 0; chest.Add(idx); return 1; },
                peekAvailable: delegate(int filter)
                {
                    for (int i = 0; i < chest.Count; i++)
                    {
                        if (filter == 0 || chest[i] == filter) return chest[i];
                    }
                    return 0;
                },
                tryPull: delegate(int filter, out int outIdx, out int outCnt)
                {
                    outIdx = 0; outCnt = 0;
                    for (int i = 0; i < chest.Count; i++)
                    {
                        if (filter == 0 || chest[i] == filter)
                        {
                            outIdx = chest[i];
                            outCnt = 1;
                            chest.RemoveAt(i);
                            return true;
                        }
                    }
                    return false;
                });

            StorageHopperLogic hopper = new StorageHopperLogic();
            hopper.Mode = HopperTransferMode.Extract;
            hopper.FilterItemIndex = 20;

            System.Collections.Generic.List<int> delivered = new System.Collections.Generic.List<int>();
            bool chestMod;

            // Step 1: pulls filtered item 20 from chest into buffer
            AssertTrue(hopper.Step(0.05f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod), "pulled filtered item");
            AssertTrue(chestMod, "chest modified on pull");
            AssertTrue(hopper.BufferedItemIndex == 20, "buffered item is 20");
            AssertTrue(chest.Count == 2, "chest has 2 items left");

            // Step 2: advance transit to completion -> pushes downstream
            AssertTrue(hopper.Step(0.60f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod), "delivered downstream");
            AssertTrue(delivered.Count == 1 && delivered[0] == 20, "downstream received item 20");
            AssertTrue(hopper.BufferedItemIndex == 0, "buffer emptied");

            // Step 3: no more item 20 in chest (only 10s left) -> must not pull 10
            hopper.Step(0.20f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod);
            AssertTrue(hopper.BufferedItemIndex == 0, "filter blocks non-matching item 10");
            AssertTrue(chest.Count == 2, "non-matching items remain untouched in chest");
        }

        private static void TestHopperInsertBackpressureAndModeSwitch()
        {
            System.Collections.Generic.List<int> chest = new System.Collections.Generic.List<int>();
            int capacity = 1;
            IItemPortHandler chestHandler = new DelegateItemPortHandler(
                canAccept: delegate(int idx) { return chest.Count < capacity; },
                tryPush: delegate(int idx, int max) { if (chest.Count >= capacity) return 0; chest.Add(idx); return 1; });

            StorageHopperLogic hopper = new StorageHopperLogic();
            hopper.Mode = HopperTransferMode.Insert;
            hopper.FilterItemIndex = 55;

            // Wrong filter rejected
            AssertFalse(hopper.CanAcceptExternalInput(99, chestHandler), "rejects non-matching item");
            AssertTrue(hopper.CanAcceptExternalInput(55, chestHandler), "accepts matching item");
            AssertTrue(hopper.TryAcceptExternalInput(55, 1, chestHandler) == 1, "buffered item 55");

            // Second item rejected while buffer occupied
            AssertFalse(hopper.CanAcceptExternalInput(55, chestHandler), "buffer full rejects second item");

            // Advance transit -> deposits into chest
            bool chestMod;
            AssertTrue(hopper.Step(0.60f, true, chestHandler, null, null, out chestMod), "deposited into chest");
            AssertTrue(chestMod, "chest modified on insert");
            AssertTrue(chest.Count == 1 && chest[0] == 55, "chest now contains 55");

            // Chest is now full (cap=1) -> backpressure rejects next insert cleanly
            AssertFalse(hopper.CanAcceptExternalInput(55, chestHandler), "full chest applies backpressure");

            // Expand capacity, insert item, then flip mode smoothly to Extract -> progress reverses cleanly
            capacity = 2;
            AssertTrue(hopper.TryAcceptExternalInput(55, 1, chestHandler) == 1, "accepted second item");
            hopper.TransferProgress = 0.25f;
            hopper.SetModeSmooth(HopperTransferMode.Extract);
            AssertTrue(hopper.Mode == HopperTransferMode.Extract, "mode switched to Extract");
            AssertNear(hopper.TransferProgress, 0.75f, 0.01f, "progress inverted cleanly on mode flip");
        }

        private static void TestHopperInsertPullsFromUpstreamPort()
        {
            System.Collections.Generic.List<int> chest = new System.Collections.Generic.List<int>();
            int upstreamItem = 88;
            IItemPortHandler chestHandler = new DelegateItemPortHandler(
                canAccept: delegate(int idx) { return true; },
                tryPush: delegate(int idx, int max) { chest.Add(idx); return 1; });
            IItemPortHandler upstream = new DelegateItemPortHandler(
                peekAvailable: delegate(int filter) { return (filter == 0 || filter == upstreamItem) ? upstreamItem : 0; },
                tryPull: delegate(int filter, out int idx, out int cnt)
                {
                    if (upstreamItem != 0 && (filter == 0 || filter == upstreamItem))
                    {
                        idx = upstreamItem; cnt = 1; upstreamItem = 0; return true;
                    }
                    idx = 0; cnt = 0; return false;
                });

            StorageHopperLogic hopper = new StorageHopperLogic();
            hopper.Mode = HopperTransferMode.Insert;
            hopper.SpeedTier = 2;

            bool chestMod;
            AssertTrue(hopper.Step(0.05f, true, chestHandler, null, upstream, out chestMod), "pulled from upstream port");
            AssertTrue(hopper.BufferedItemIndex == 88 && upstreamItem == 0, "item moved into hopper buffer");
            AssertTrue(hopper.Step(0.32f, true, chestHandler, null, upstream, out chestMod), "2x speed deposited into chest");
            AssertTrue(chestMod && chest.Count == 1 && chest[0] == 88, "item deposited into chest at 2x speed");
        }

        private static void TestHopperIdleDoesNotPullAndReturnsOrphanedItem()
        {
            System.Collections.Generic.List<int> chest = new System.Collections.Generic.List<int>(new int[] { 42 });
            IItemPortHandler chestHandler = new DelegateItemPortHandler(
                canAccept: delegate(int idx) { return chest.Count < 4; },
                tryPush: delegate(int idx, int max) { if (chest.Count >= 4) return 0; chest.Add(idx); return 1; },
                peekAvailable: delegate(int filter) { return chest.Count > 0 ? chest[0] : 0; },
                tryPull: delegate(int filter, out int idx, out int cnt)
                {
                    if (chest.Count > 0) { idx = chest[0]; cnt = 1; chest.RemoveAt(0); return true; }
                    idx = 0; cnt = 0; return false;
                });

            StorageHopperLogic hopper = new StorageHopperLogic();
            AssertTrue(hopper.Mode == HopperTransferMode.Idle, "defaults to Idle when disconnected");

            bool chestMod;
            AssertFalse(hopper.Step(0.5f, true, chestHandler, null, null, out chestMod), "Idle does not pull from chest");
            AssertTrue(chest.Count == 1 && hopper.BufferedItemIndex == 0, "chest untouched in Idle");

            // Simulate belt removed while an item was mid-transit -> Idle cleanly returns item into chest
            hopper.BufferedItemIndex = 99;
            AssertTrue(hopper.Step(0.1f, true, chestHandler, null, null, out chestMod), "Idle returns orphaned item to chest");
            AssertTrue(chestMod && hopper.BufferedItemIndex == 0 && chest.Count == 2 && chest[1] == 99, "orphaned item safely returned to chest");
        }

        private static void TestHopperFilterChangeMidExtractReturnsUnmatchedAndBlocksPull()
        {
            List<int> chest = new List<int>(new int[] { 10, 20 });
            IItemPortHandler chestHandler = new DelegateItemPortHandler(
                canAccept: delegate(int idx) { return chest.Count < 8; },
                tryPush: delegate(int idx, int max) { if (chest.Count >= 8) return 0; chest.Add(idx); return 1; },
                peekAvailable: delegate(int filter)
                {
                    for (int i = 0; i < chest.Count; i++)
                    {
                        if (filter == 0 || chest[i] == filter) return chest[i];
                    }
                    return 0;
                },
                tryPull: delegate(int filter, out int idx, out int cnt)
                {
                    for (int i = 0; i < chest.Count; i++)
                    {
                        if (filter == 0 || chest[i] == filter)
                        {
                            idx = chest[i]; cnt = 1; chest.RemoveAt(i); return true;
                        }
                    }
                    idx = 0; cnt = 0; return false;
                });

            StorageHopperLogic hopper = new StorageHopperLogic();
            hopper.Mode = HopperTransferMode.Extract;

            List<int> delivered = new List<int>();
            bool chestMod;

            // Pull unfiltered item 10 and advance almost to ready
            AssertTrue(hopper.Step(0.05f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod), "pulled unfiltered item 10");
            AssertTrue(hopper.BufferedItemIndex == 10, "buffered item 10");
            hopper.TransferProgress = 0.98f;
            AssertTrue(hopper.PeekExternalOutput(0) == 10, "ready for pull before filter change");

            // Change filter to 20 while 10 is buffered and ready!
            hopper.FilterItemIndex = 20;

            // External pull MUST immediately reject unmatched buffered item 10
            AssertTrue(hopper.PeekExternalOutput(0) == 0, "PeekExternalOutput blocks unmatched buffered item");
            int pulledItem, pulledCount;
            AssertFalse(hopper.TryPullExternalOutput(0, out pulledItem, out pulledCount), "TryPullExternalOutput refuses unmatched buffered item");

            // Step MUST NOT push 10 downstream; instead returns 10 safely back into chest
            AssertTrue(hopper.Step(0.05f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod), "Step returned unmatched item to chest");
            AssertTrue(chestMod, "chest modified on return");
            AssertTrue(delivered.Count == 0, "unmatched item 10 never leaked downstream");
            AssertTrue(hopper.BufferedItemIndex == 0, "buffer cleared after return");
            AssertTrue(chest.Count == 2 && chest.Contains(10) && chest.Contains(20), "both items intact in chest");

            // Next step extracts ONLY filtered item 20 and delivers it downstream
            AssertTrue(hopper.Step(0.05f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod), "extracted newly filtered item 20");
            AssertTrue(hopper.BufferedItemIndex == 20, "buffered item is now 20");
            AssertTrue(hopper.Step(0.60f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod), "delivered filtered item 20");
            AssertTrue(delivered.Count == 1 && delivered[0] == 20, "downstream received only item 20");
        }

        private static void TestHopperFilterChangeWhenChestFullHoldsSafelyWithoutLeak()
        {
            List<int> chest = new List<int>(new int[] { 10, 20 });
            int capacity = 1; // chest currently full once 1 item remains
            IItemPortHandler chestHandler = new DelegateItemPortHandler(
                canAccept: delegate(int idx) { return chest.Count < capacity; },
                tryPush: delegate(int idx, int max) { if (chest.Count >= capacity) return 0; chest.Add(idx); return 1; },
                peekAvailable: delegate(int filter)
                {
                    for (int i = 0; i < chest.Count; i++)
                    {
                        if (filter == 0 || chest[i] == filter) return chest[i];
                    }
                    return 0;
                },
                tryPull: delegate(int filter, out int idx, out int cnt)
                {
                    for (int i = 0; i < chest.Count; i++)
                    {
                        if (filter == 0 || chest[i] == filter)
                        {
                            idx = chest[i]; cnt = 1; chest.RemoveAt(i); return true;
                        }
                    }
                    idx = 0; cnt = 0; return false;
                });

            StorageHopperLogic hopper = new StorageHopperLogic();
            hopper.Mode = HopperTransferMode.Extract;

            List<int> delivered = new List<int>();
            bool chestMod;

            // Pull item 10 while chest has [10, 20] -> chest now has [20] (at capacity=1)
            AssertTrue(hopper.Step(0.05f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod), "pulled 10");
            hopper.TransferProgress = 0.99f;
            hopper.FilterItemIndex = 20;

            // Chest is full -> TryReturnUnmatchedBufferedItem returns false, Step does NOT leak 10 downstream
            AssertFalse(hopper.TryReturnUnmatchedBufferedItem(chestHandler), "cannot return to full chest");
            AssertFalse(hopper.Step(0.10f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod), "Step holds item while chest full");
            AssertTrue(delivered.Count == 0, "no leak when chest full");
            AssertTrue(hopper.BufferedItemIndex == 10, "item 10 safely retained (no item loss)");

            // Free chest space -> after cooldown, Step safely returns item 10 to chest
            capacity = 4;
            AssertTrue(hopper.Step(0.30f, true, chestHandler, delegate(int idx) { delivered.Add(idx); return true; }, null, out chestMod), "returned item once chest has space");
            AssertTrue(chestMod && hopper.BufferedItemIndex == 0 && chest.Contains(10), "item 10 returned intact to chest");
            AssertTrue(delivered.Count == 0, "still zero leaks");
        }

        private static void TestHopperInsertFilterStrictOnExternalAndUpstream()
        {
            List<int> chest = new List<int>();
            List<int> upstream = new List<int>(new int[] { 10, 20 });
            IItemPortHandler chestHandler = new DelegateItemPortHandler(
                canAccept: delegate(int idx) { return chest.Count < 8; },
                tryPush: delegate(int idx, int max) { chest.Add(idx); return 1; });
            IItemPortHandler upstreamHandler = new DelegateItemPortHandler(
                peekAvailable: delegate(int filter)
                {
                    for (int i = 0; i < upstream.Count; i++)
                    {
                        if (filter == 0 || upstream[i] == filter) return upstream[i];
                    }
                    return 0;
                },
                tryPull: delegate(int filter, out int idx, out int cnt)
                {
                    for (int i = 0; i < upstream.Count; i++)
                    {
                        if (filter == 0 || upstream[i] == filter)
                        {
                            idx = upstream[i]; cnt = 1; upstream.RemoveAt(i); return true;
                        }
                    }
                    idx = 0; cnt = 0; return false;
                });

            StorageHopperLogic hopper = new StorageHopperLogic();
            hopper.Mode = HopperTransferMode.Insert;
            hopper.FilterItemIndex = 20;

            AssertFalse(hopper.CanAcceptExternalInput(10, chestHandler), "Insert external rejects unmatched 10");
            AssertTrue(hopper.TryAcceptExternalInput(10, 1, chestHandler) == 0, "TryAcceptExternalInput returns 0 for unmatched 10");

            bool chestMod;
            AssertTrue(hopper.Step(0.05f, true, chestHandler, null, upstreamHandler, out chestMod), "Insert pulled only matching 20 from upstream");
            AssertTrue(hopper.BufferedItemIndex == 20, "buffered 20");
            AssertTrue(upstream.Count == 1 && upstream[0] == 10, "unmatched 10 left in upstream");
            AssertTrue(hopper.Step(0.60f, true, chestHandler, null, upstreamHandler, out chestMod), "deposited 20 into chest");
            AssertTrue(chest.Count == 1 && chest[0] == 20, "chest has only 20");

            // Subsequent step must NOT pull remaining unmatched 10
            hopper.Step(0.30f, true, chestHandler, null, upstreamHandler, out chestMod);
            AssertTrue(hopper.BufferedItemIndex == 0 && upstream.Count == 1 && upstream[0] == 10, "unmatched 10 still untouched");
        }

        private static string ResolveConfigDir()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string repoRoot = Path.GetFullPath(Path.Combine(exeDir, "..\\.."));
            return Path.Combine(repoRoot, "assets\\config");
        }

        private static List<string> LoadRealConfigForTests()
        {
            string cfgDir = ResolveConfigDir();
            List<string> errors = new List<string>();
            GameConfigStore.ConfigureProviders(
                delegate(string resourceName)
                {
                    string fileName = resourceName;
                    const string prefix = "IndustrialRaft.Assets.";
                    if (fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        fileName = fileName.Substring(prefix.Length);
                    }
                    string path = Path.Combine(cfgDir, fileName);
                    return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
                },
                delegate(string err) { errors.Add(err); },
                null);
            GameConfigStore.ReloadAll();
            return errors;
        }

        private static void TestRealJsonFilesLoadCleanlyWithZeroErrors()
        {
            List<string> errors = LoadRealConfigForTests();
            AssertTrue(errors.Count == 0, "expected 0 config errors, got " + errors.Count + (errors.Count > 0 ? ": " + errors[0] : ""));
            AssertTrue(GameConfigStore.Items.IsLoaded, "items.json loaded");
            AssertTrue(GameConfigStore.Machines.IsLoaded, "machines.json loaded");
            AssertTrue(GameConfigStore.Recipes.IsLoaded, "recipes.json loaded");
            AssertTrue(GameConfigStore.TechTree.IsLoaded, "tech_tree.json loaded");
            AssertTrue(GameConfigStore.TechTree.Nodes.Count == 23, "expected 23 tech nodes, got " + GameConfigStore.TechTree.Nodes.Count);
            AssertTrue(GameConfigStore.TrashCompactor.IsLoaded, "trash_compactor.json loaded");
            AssertTrue(GameConfigStore.TrashCompactor.Rules.Count >= 25, "trash_compactor.json rules loaded");
            AssertTrue(GameConfigStore.DroneTrading.IsLoaded, "drone_trading.json loaded");
            AssertTrue(GameConfigStore.DroneTrading.Offers.Count >= 12, "drone_trading.json offers loaded");
            AssertTrue(GameConfigStore.AutoAssembler.IsLoaded, "assembler_recipes.json loaded");
            AssertTrue(GameConfigStore.AutoAssembler.Recipes.Count >= 9, "assembler_recipes.json recipes loaded");
            AssertTrue(GameConfigStore.Mining.IsLoaded, "mining.json loaded");
            AssertTrue(GameConfigStore.Mining.CellSizeMeters > 0f, "mining.json cellSizeMeters > 0");
            AssertTrue(GameConfigStore.Mining.Veins.Count == 4, "mining.json defines 4 vein rules");
            AssertTrue(GameConfigStore.GetShallowMiningPlatformConfig() != null, "machines.json -> shallowMiningPlatform loaded");
            AssertTrue(GameConfigStore.GetDeepMiningPlatformConfig() != null, "machines.json -> deepMiningPlatform loaded");
            AssertTrue(GameConfigStore.GetNetExtractorConfig() != null, "machines.json -> netExtractor loaded");

            AssertTrue(GameConfigStore.Items.Items.Count == 67, "expected 67 items, got " + GameConfigStore.Items.Items.Count);
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Block_SlopedRoofDoor"), "IR_Block_SlopedRoofDoor config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Block_SlopedRoofDoorTall"), "IR_Block_SlopedRoofDoorTall config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_FarmBotStation"), "IR_Placeable_FarmBotStation config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_ShallowMiningPlatform"), "IR_Placeable_ShallowMiningPlatform config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_DeepMiningPlatform"), "IR_Placeable_DeepMiningPlatform config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Item_MiningDrillBit"), "IR_Item_MiningDrillBit config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_FarmFenceBeacon"), "IR_Placeable_FarmFenceBeacon config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_AutoAssembler"), "IR_Placeable_AutoAssembler config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_NetExtractor"), "IR_Placeable_NetExtractor config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_TrashCompactor"), "IR_Placeable_TrashCompactor config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_DroneTradingStation"), "IR_Placeable_DroneTradingStation config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Item_AdvancedChip"), "IR_Item_AdvancedChip config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_WindTurbine"), "IR_Placeable_WindTurbine config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_SolarPanel"), "IR_Placeable_SolarPanel config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_BiofuelTurbine"), "IR_Placeable_BiofuelTurbine config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Multimeter"), "IR_Multimeter config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_CapacitorBank"), "IR_Placeable_CapacitorBank config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_GeneEditor"), "IR_Placeable_GeneEditor config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Item_GeneDataDisk"), "IR_Item_GeneDataDisk config exists");
            AssertTrue(GameConfigStore.Items.Items.ContainsKey("IR_Placeable_EjectionSeat"), "IR_Placeable_EjectionSeat config exists");
            AssertTrue(GameConfigStore.Recipes.Recipes.Count == 26, "expected 26 recipes, got " + GameConfigStore.Recipes.Recipes.Count);

            BatteryBankConfig batteryCfg = GameConfigStore.GetBatteryBankConfig();
            AssertTrue(batteryCfg != null, "BatteryBank config exists");
            AssertNear(batteryCfg.CapacityWh, 36.0f, 0.01f, "BatteryBank capacityWh");

            CapacitorBankConfig capCfg = GameConfigStore.GetCapacitorBankConfig();
            AssertTrue(capCfg != null, "CapacitorBank config exists");
            AssertNear(capCfg.CapacityWh, 6.0f, 0.01f, "CapacitorBank capacityWh");
            AssertNear(capCfg.MaxChargeW, 720.0f, 0.01f, "CapacitorBank maxChargeW");
            AssertNear(capCfg.MaxDischargeW, 1200.0f, 0.01f, "CapacitorBank maxDischargeW");
            AssertNear(capCfg.BaseSelfDischargeW, 1.5f, 0.01f, "CapacitorBank baseSelfDischargeW");

            AssertNear(PowerBalanceSolver.HighLoadThreshold, 0.85f, 0.001f, "HighLoadThreshold");
            AssertNear(ConveyorPathMath.MaxSingleItemLengthMeters, 10.0f, 0.001f, "MaxSingleItemLengthMeters");
            AssertNear(ConveyorLane.MinItemSpacingMeters, 0.50f, 0.001f, "MinItemSpacingMeters");
            AssertNear(StorageHopperLogic.TransitDuration1xSec, 0.55f, 0.001f, "TransitDuration1xSec");

            ProcessorMachineConfig crusher = GameConfigStore.GetProcessorMachineConfig("OreCrusher");
            AssertTrue(crusher != null, "OreCrusher config exists");
            AssertNear(crusher.RatedPowerW, 150f, 0.01f, "OreCrusher ratedPowerW");
            AssertTrue(crusher.MaxInputQueue >= 1, "OreCrusher maxInputQueue");
            AssertNear(crusher.FeedDurationSeconds, 1.65f, 0.01f, "OreCrusher feedDurationSeconds");

            ItemConfigEntry cannon = GameConfigStore.GetItemConfig("IR_Placeable_CationCannon");
            AssertTrue(cannon != null && cannon.Crafting != null && cannon.Crafting.Craftable, "CationCannon craftable");
            AssertTrue(cannon.Crafting.Costs.Count >= 5, "CationCannon has at least 5 ingredients");

            AssertTrue(errors.Count == 0, "still 0 errors after queries");
        }

        private static void TestMissingFilesLeaveEmptyAndLogErrors()
        {
            List<string> errors = new List<string>();
            GameConfigStore.ConfigureProviders(
                delegate(string res) { return null; },
                delegate(string err) { errors.Add(err); },
                null);
            GameConfigStore.ReloadAll();

            AssertFalse(GameConfigStore.Items.IsLoaded, "items not loaded when missing");
            AssertFalse(GameConfigStore.Machines.IsLoaded, "machines not loaded when missing");
            AssertFalse(GameConfigStore.Recipes.IsLoaded, "recipes not loaded when missing");
            AssertFalse(GameConfigStore.TechTree.IsLoaded, "tech_tree not loaded when missing");
            AssertTrue(GameConfigStore.Items.Items.Count == 0, "items dictionary empty");
            AssertTrue(GameConfigStore.Recipes.Recipes.Count == 0, "recipes list empty");
            AssertTrue(TechTreeCatalog.Count == 0, "tech tree catalog empty when config missing");
            AssertTrue(errors.Count >= 4, "logged explicit errors for all 4 missing files, got " + errors.Count);

            // Verify no silent hardcoded fallback values are returned!
            AssertNear(PowerBalanceSolver.HighLoadThreshold, 0f, 0.0001f, "HighLoadThreshold left empty (0)");
            AssertNear(ConveyorPathMath.MaxSingleItemLengthMeters, 0f, 0.0001f, "MaxSingleItemLengthMeters left empty (0)");
            AssertNear(ConveyorLane.MinItemSpacingMeters, 0f, 0.0001f, "MinItemSpacingMeters left empty (0)");
            AssertNear(StorageHopperLogic.TransitDuration1xSec, 0f, 0.0001f, "TransitDuration1xSec left empty (0)");
            AssertNear(SmallSprinklerLogic.ActivePowerW, 0f, 0.0001f, "SmallSprinklerLogic.ActivePowerW left empty (0)");
            AssertNear(SmallSprinklerLogic.StandbyPowerW, 0f, 0.0001f, "SmallSprinklerLogic.StandbyPowerW left empty (0)");
            AssertNear(SmallSprinklerLogic.FreshWaterCapacity, 0f, 0.0001f, "SmallSprinklerLogic.FreshWaterCapacity left empty (0)");
            AssertNear(SmallSprinklerLogic.FreshWaterPerPlot, 0f, 0.0001f, "SmallSprinklerLogic.FreshWaterPerPlot left empty (0)");
            AssertNear(SmallSprinklerLogic.CoverageHalfExtentMeters, 0f, 0.0001f, "SmallSprinklerLogic.CoverageHalfExtentMeters left empty (0)");

            // Verify ConveyorLane safely sets MaxSlots=0 when spacing is 0 (no divide-by-zero!)
            ConveyorLane emptyLane = new ConveyorLane(3.0f);
            AssertTrue(emptyLane.MaxSlots == 0, "MaxSlots is 0 when spacing config missing");
        }

        private static void TestMalformedJsonLeavesEmptyAndLogsSyntaxErrors()
        {
            List<string> errors = new List<string>();
            GameConfigStore.ConfigureProviders(
                delegate(string res) { return "{ \"broken\": [1, 2, }"; },
                delegate(string err) { errors.Add(err); },
                null);
            GameConfigStore.ReloadAll();

            AssertFalse(GameConfigStore.Items.IsLoaded, "malformed items.json not loaded");
            AssertFalse(GameConfigStore.Machines.IsLoaded, "malformed machines.json not loaded");
            AssertFalse(GameConfigStore.Recipes.IsLoaded, "malformed recipes.json not loaded");
            AssertFalse(GameConfigStore.TechTree.IsLoaded, "malformed tech_tree.json not loaded");
            AssertFalse(GameConfigStore.AutoAssembler.IsLoaded, "malformed assembler_recipes.json not loaded");
            AssertFalse(GameConfigStore.Mining.IsLoaded, "malformed mining.json not loaded");
            AssertTrue(errors.Count == 8, "logged 8 syntax errors, got " + errors.Count);
            AssertTrue(errors[0].IndexOf("line 1", StringComparison.OrdinalIgnoreCase) >= 0, "error includes line info");
        }

        private static void TestPartialMissingFieldsLeaveEmptyAndLogErrors()
        {
            List<string> errors = new List<string>();
            GameConfigStore.ConfigureProviders(
                null,
                delegate(string err) { errors.Add(err); },
                null);

            string partialItems = "{ \"electricToolRecharge\": { \"fullChargeEnergyWh\": 15.0 }, \"items\": { \"IR_Test\": { \"stackSize\": 5 } } }";
            string partialMachines = "{ \"cationCannon\": { \"standbyPowerW\": 20.0 } }";
            string partialRecipes = "{ \"recipes\": [ { \"machine\": \"OreCrusher\", \"inputItem\": \"MetalOre\", \"inputCount\": 0, \"outputItem\": \"IR_Item_MetalDust\", \"outputCount\": 2, \"durationSeconds\": 6.0 } ] }";

            GameConfigStore.LoadFromRawJson(partialItems, partialMachines, partialRecipes);

            AssertTrue(errors.Count > 0, "missing fields produced explicit errors");
            AssertTrue(GameConfigStore.Recipes.Recipes.Count == 0, "invalid recipe with inputCount=0 rejected (left empty)");
            AssertTrue(GameConfigStore.Machines.CationCannon != null, "cationCannon section parsed partially");
            AssertNear(GameConfigStore.Machines.CationCannon.ChargingPowerW, 0f, 0.0001f, "missing chargingPowerW left empty (0)");
            AssertNear(GameConfigStore.Machines.CationCannon.StandbyPowerW, 20f, 0.0001f, "present standbyPowerW preserved");
            AssertTrue(GameConfigStore.Machines.BatteryBank == null, "missing batteryBank section left null");
        }

        private static void TestRuntimeMissingQueryLogsOnceAndReturnsNull()
        {
            List<string> errors = new List<string>();
            GameConfigStore.ConfigureProviders(
                null,
                delegate(string err) { errors.Add(err); },
                null);
            GameConfigStore.LoadFromRawJson("{\"electricToolRecharge\":{\"fullChargeEnergyWh\":15,\"inventoryBatteryItem\":\"Battery\",\"toolChargePerBatteryUse\":3},\"items\":{}}", "{}", "{\"recipes\":[]}");
            errors.Clear();

            ItemConfigEntry a = GameConfigStore.GetItemConfig("NonExistent_Item");
            ItemConfigEntry b = GameConfigStore.GetItemConfig("NonExistent_Item");
            AssertTrue(a == null && b == null, "missing item returns null");
            AssertTrue(errors.Count == 1, "missing query logged once (deduped), got " + errors.Count);
        }

        private static void TestLocalizationMissingFileReturnsRawKeyAndLogsErrors()
        {
            List<string> errors = new List<string>();
            LocalizationStore.ConfigureProviders(
                delegate(string resName) { return null; },
                delegate(string err) { errors.Add(err); },
                null);

            string val1 = LocalizationStore.T("hud.missing.file_key");
            string val2 = LocalizationStore.T("hud.missing.file_key");
            string val3 = LocalizationStore.Get("hud.missing.legacy_key", "should_not_use_fallback");

            AssertTrue(LocalizationStore.IsFileMissing, "marks localization file as missing");
            AssertTrue(val1 == "hud.missing.file_key", "returns raw key when file missing");
            AssertTrue(val2 == "hud.missing.file_key", "repeated call still returns raw key");
            AssertTrue(val3 == "hud.missing.legacy_key", "Get ignores fallback and returns raw key");
            // 1 error for missing file + 1 deduped error for hud.missing.file_key + 1 error for hud.missing.legacy_key
            AssertTrue(errors.Count == 3, "logs missing file + deduped missing keys, got " + errors.Count);
        }

        private static void TestLocalizationMissingEntryAndFormatErrorReturnRawKeyAndLogOnce()
        {
            List<string> errors = new List<string>();
            LocalizationStore.ConfigureProviders(
                delegate(string resName)
                {
                    return "sample.ok=Hello {0}\nsample.bad_fmt=Broken {0} {2}\n";
                },
                delegate(string err) { errors.Add(err); },
                null);

            AssertTrue(LocalizationStore.T("sample.ok", "World") == "Hello World", "valid format works");
            AssertTrue(LocalizationStore.T("sample.unknown") == "sample.unknown", "missing entry returns raw key");
            AssertTrue(LocalizationStore.T("sample.unknown") == "sample.unknown", "repeated missing entry returns raw key");
            AssertTrue(LocalizationStore.Format("sample.unknown", "fallback {0}", 1) == "sample.unknown", "Format ignores fallback on missing key");
            AssertTrue(LocalizationStore.T("sample.bad_fmt", "only_one") == "sample.bad_fmt", "format error returns raw key");
            AssertTrue(LocalizationStore.T("sample.bad_fmt", "only_one") == "sample.bad_fmt", "repeated format error returns raw key");
            // 1 deduped missing key + 1 deduped format error
            AssertTrue(errors.Count == 2, "expected 2 deduped errors, got " + errors.Count);
        }

        private static void TestFluidTankLogicAndConfigs()
        {
            FluidTankLogic anyTank = new FluidTankLogic(FluidRequirementKind.AnyWater, 100f);
            AssertTrue(anyTank.IsEnabled, "AnyWater tank enabled");
            AssertTrue(anyTank.Accepts(FluidKind.SaltWater), "AnyWater accepts salt water");
            AssertTrue(anyTank.Accepts(FluidKind.FreshWater), "AnyWater accepts fresh water");
            AssertFalse(anyTank.HasEnough(10f), "empty tank lacks 10 units");
            AssertNear(anyTank.TryAdd(FluidKind.SaltWater, 60f), 60f, 0.001f, "adds 60 salt water");
            AssertNear(anyTank.TryAdd(FluidKind.FreshWater, 80f), 40f, 0.001f, "clamps at 100 capacity");
            AssertTrue(anyTank.IsFull, "tank is full");
            AssertTrue(anyTank.TryConsume(15f), "consumes 15");
            AssertNear(anyTank.CurrentAmount, 85f, 0.001f, "85 remaining");

            FluidTankLogic freshTank = new FluidTankLogic(FluidRequirementKind.FreshWater, 120f);
            AssertFalse(freshTank.Accepts(FluidKind.SaltWater), "FreshWater rejects salt water");
            AssertNear(freshTank.TryAdd(FluidKind.SaltWater, 20f), 0f, 0.001f, "salt water adds 0");
            AssertTrue(freshTank.Accepts(FluidKind.FreshWater), "FreshWater accepts fresh water");
            AssertNear(freshTank.TryAdd(FluidKind.FreshWater, 30f), 30f, 0.001f, "adds 30 fresh water");
            AssertTrue(freshTank.HasEnough(30f), "enough for 1 shot");
            AssertTrue(freshTank.TryConsume(30f), "consumes 1 shot");
            AssertFalse(freshTank.HasEnough(30f), "empty after shot");

            FluidContainerSpec cupFresh;
            AssertTrue(FluidContainerCatalog.TryGetSpec("PlasticCup_Water", out cupFresh) && cupFresh.Kind == FluidKind.FreshWater, "cup fresh spec");
            FluidContainerSpec canteenSalt;
            AssertTrue(FluidContainerCatalog.TryGetSpec("Canteen_SaltWater", out canteenSalt) && canteenSalt.Kind == FluidKind.SaltWater, "canteen salt spec");

            LoadRealConfigForTests();
            ProcessorMachineConfig washer = GameConfigStore.GetProcessorMachineConfig("OreWasher");
            ProcessorMachineConfig elec = GameConfigStore.GetProcessorMachineConfig("ChemicalElectrolyzer");
            CationCannonConfig cannon = GameConfigStore.GetCationCannonConfig();
            AssertTrue(washer != null && FluidContainerCatalog.ParseRequirement(washer.FluidRequirement) == FluidRequirementKind.AnyWater && washer.FluidPerBatch > 0f, "OreWasher fluid config");
            AssertTrue(elec != null && FluidContainerCatalog.ParseRequirement(elec.FluidRequirement) == FluidRequirementKind.AnyWater && elec.FluidPerBatch > 0f, "ChemicalElectrolyzer fluid config");
            AssertTrue(cannon != null && cannon.FreshWaterCapacity > 0f && cannon.FreshWaterPerShot > 0f, "CationCannon fresh water config");

            // 偶数格大建筑吸附到 n * 1.5m 地基缝隙交点（连续地基中心逐格一一映射，不跳格、不偏移半格）
            AssertNear(WaterInletGeometry.SnapEvenFootprintCoord(0.10f), 0.0f, 0.001f, "snap near 0 -> 0.0");
            AssertNear(WaterInletGeometry.SnapEvenFootprintCoord(1.40f), 1.5f, 0.001f, "snap near 1.5 -> 1.5");
            AssertNear(WaterInletGeometry.SnapEvenFootprintCoord(-2.25f), -1.5f, 0.001f, "foundation -2.25 -> -1.5");
            AssertNear(WaterInletGeometry.SnapEvenFootprintCoord(-0.75f), 0.0f, 0.001f, "foundation -0.75 -> 0.0");
            AssertNear(WaterInletGeometry.SnapEvenFootprintCoord(0.75f), 1.5f, 0.001f, "foundation 0.75 -> 1.5");
            AssertNear(WaterInletGeometry.SnapEvenFootprintCoord(2.25f), 3.0f, 0.001f, "foundation 2.25 -> 3.0");
            AssertNear(WaterInletGeometry.SnapEvenFootprintCoord(3.75f), 4.5f, 0.001f, "foundation 3.75 -> 4.5");
            AssertNear(WaterInletGeometry.SnapEvenFootprintCoord(5.25f), 6.0f, 0.001f, "foundation 5.25 -> 6.0");

            // 奇数格建筑（如 3×3 电动引擎）锚点对齐地基中心 (n + 0.5) * 1.5m
            AssertNear(WaterInletGeometry.SnapFoundationCenterCoord(0.10f), 0.75f, 0.001f, "center snap 0.10 -> 0.75");
            AssertNear(WaterInletGeometry.SnapFoundationCenterCoord(-0.10f), -0.75f, 0.001f, "center snap -0.10 -> -0.75");
            AssertNear(WaterInletGeometry.SnapFoundationCenterCoord(-3.75f), -3.75f, 0.001f, "center snap -3.75 -> -3.75");

            // 阳离子炮后方单口入水口直连判定：仅接受后方右中侧格 (+0.75, 0.14, -5.25)，拒绝左侧/中央/角落/侧边/前侧/远端/二楼
            AssertTrue(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 0.14f, -5.25f), "accepts rear right coaxial inlet tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(-0.75f, 0.14f, -5.25f), "rejects rear left tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(0.0f, 0.14f, -5.25f), "rejects rear center seam");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(2.25f, 0.14f, -5.25f), "rejects rear corner tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(3.75f, 0.14f, -2.25f), "rejects side deck tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 0.14f, 5.25f), "rejects front deck tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 0.14f, -6.75f), "rejects far rear tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 2.42f, -5.25f), "rejects upper floor pipe");
        }

        private static void TestWaterPipeItemNameAllowList()
        {
            AssertTrue(WaterPipeNetworkSolver.IsVanillaWaterPipeItemName("Placeable_Pipe_Water"), "accepts exact vanilla water pipe");
            AssertTrue(WaterPipeNetworkSolver.IsVanillaWaterPipeItemName("placeable_pipe_water"), "accepts case-insensitive vanilla water pipe");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaWaterPipeItemName("Placeable_Pipe_Fuel"), "rejects vanilla fuel pipe");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaWaterPipeItemName("Custom_Water_Pipe"), "rejects custom pipe containing Water");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaWaterPipeItemName("IR_WaterPipe"), "rejects modded water pipe");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaWaterPipeItemName(""), "rejects empty name");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaWaterPipeItemName(null), "rejects null name");

            AssertTrue(WaterPipeNetworkSolver.IsVanillaWaterTankItemName("Placeable_WaterTank"), "accepts vanilla water tank");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaWaterTankItemName("Placeable_FuelTank"), "rejects fuel tank");
            AssertTrue(WaterPipeNetworkSolver.IsVanillaElectricPurifierItemName("Placeable_Electric_Purifier"), "accepts vanilla electric purifier");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaElectricPurifierItemName("Placeable_Purifier"), "rejects non-electric purifier");
            AssertTrue(WaterPipeNetworkSolver.IsVanillaSprinklerItemName("Placeable_Sprinkler"), "accepts vanilla sprinkler");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaSprinklerItemName("Placeable_Pipe_Water"), "rejects water pipe as sprinkler");
        }

        private static void TestWaterPipeGridSnapAndNeighbors()
        {
            GridVec3 groundPipe = GridVec3.SnapToRaftPipeGrid(0.74f, 0.14f, -5.26f);
            AssertNear(groundPipe.X, 0.75f, 0.001f, "ground pipe X snaps to 0.75");
            AssertNear(groundPipe.Y, 0.0f, 0.001f, "ground pipe Y=0.14 snaps to 0.0");
            AssertNear(groundPipe.Z, -5.25f, 0.001f, "ground pipe Z snaps to -5.25");

            GridVec3 upperPipe = GridVec3.SnapToRaftPipeGrid(0.75f, 1.35f, -5.25f);
            AssertNear(upperPipe.Y, 1.2f, 0.001f, "upper pipe Y=1.35 snaps to 1.2");

            GridVec3 secondFloor = GridVec3.SnapToRaftPipeGrid(0.75f, 2.56f, -5.25f);
            AssertNear(secondFloor.Y, 2.4f, 0.001f, "second floor Y=2.56 snaps to 2.4");

            // 6 cardinal neighbors accepted
            GridVec3 center = GridVec3.SnapToRaftPipeGrid(0.75f, 0.14f, -5.25f);
            AssertTrue(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, GridVec3.SnapToRaftPipeGrid(2.25f, 0.14f, -5.25f)), "+X 1.5m neighbor");
            AssertTrue(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, GridVec3.SnapToRaftPipeGrid(-0.75f, 0.14f, -5.25f)), "-X 1.5m neighbor");
            AssertTrue(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, GridVec3.SnapToRaftPipeGrid(0.75f, 0.14f, -3.75f)), "+Z 1.5m neighbor");
            AssertTrue(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, GridVec3.SnapToRaftPipeGrid(0.75f, 0.14f, -6.75f)), "-Z 1.5m neighbor");
            AssertTrue(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, GridVec3.SnapToRaftPipeGrid(0.75f, 1.35f, -5.25f)), "+Y 1.21m neighbor");
            AssertTrue(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(upperPipe, secondFloor), "1.2 -> 2.4 vertical neighbor");
            AssertTrue(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(
                GridVec3.SnapToRaftPipeGrid(0.75f, 6.05f, 0f),
                GridVec3.SnapToRaftPipeGrid(0.75f, 7.26f, 0f)), "6.0 -> 7.3 vertical neighbor within 0.12 tolerance");

            // Non-neighbors rejected
            AssertFalse(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, center), "same tile is not neighbor");
            AssertFalse(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, GridVec3.SnapToRaftPipeGrid(2.25f, 0.14f, -3.75f)), "diagonal XZ rejected");
            AssertFalse(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, GridVec3.SnapToRaftPipeGrid(3.75f, 0.14f, -5.25f)), "3.0m jump rejected");
            AssertFalse(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, GridVec3.SnapToRaftPipeGrid(1.50f, 0.14f, -5.25f)), "0.75m half-step rejected");
            AssertFalse(WaterPipeNetworkSolver.AreOrthogonalPipeNeighbors(center, secondFloor), "2.42m vertical skip rejected");
        }

        private static void TestWaterPipeInletDirectionAndOcclusion()
        {
            MachineWaterInletSpec inlet = new MachineWaterInletSpec(
                GridVec3.SnapToRaftPipeGrid(0.75f, 0f, -3.75f), 0, -1);

            // Wrong side (+Z), wrong X (-0.75), wrong floor (1.35) must all fail to connect
            List<WaterPipeNode> wrongPipes = new List<WaterPipeNode>();
            wrongPipes.Add(new WaterPipeNode(1, GridVec3.SnapToRaftPipeGrid(0.75f, 0.14f, -2.25f)));   // +Z wrong side
            wrongPipes.Add(new WaterPipeNode(2, GridVec3.SnapToRaftPipeGrid(-0.75f, 0.14f, -5.25f)));  // wrong X column
            wrongPipes.Add(new WaterPipeNode(3, GridVec3.SnapToRaftPipeGrid(0.75f, 1.35f, -5.25f)));   // wrong floor

            WaterPipeTopologyResult miss = WaterPipeNetworkSolver.SolveInlet(inlet, wrongPipes, null, null, null, null);
            AssertFalse(miss.IsPipeConnected, "rejects pipes on wrong side, wrong X, or wrong floor");
            AssertTrue(miss.EntryPipeId == -1, "EntryPipeId is -1 when disconnected");

            // Exact entry pipe connected + downstream pipe + source
            List<WaterPipeNode> chain = new List<WaterPipeNode>();
            chain.Add(new WaterPipeNode(10, GridVec3.SnapToRaftPipeGrid(0.75f, 0.14f, -5.25f))); // idx 0 (entry)
            chain.Add(new WaterPipeNode(11, GridVec3.SnapToRaftPipeGrid(0.75f, 0.14f, -6.75f))); // idx 1

            List<WaterSourcePort> sources = new List<WaterSourcePort>();
            // Electric purifier sitting at (2.25, 0, -6.75) facing -X -> connects to pipe idx 1 at (0.75, 0, -6.75)
            sources.Add(new WaterSourcePort(100, GridVec3.SnapToRaftPipeGrid(2.25f, 0f, -6.75f), -1, 0));

            // 1) Wall blocks inlet -> entry pipe
            WaterPipeTopologyResult blockedAtInlet = WaterPipeNetworkSolver.SolveInlet(
                inlet,
                chain,
                sources,
                null,
                delegate(int pipeIdx) { return false; },
                null);
            AssertFalse(blockedAtInlet.IsPipeConnected, "wall at inlet blocks connection");
            AssertTrue(blockedAtInlet.ReachableSourceIds.Count == 0, "no source reachable when inlet blocked");

            // 2) Wall blocks pipe 0 -> pipe 1
            WaterPipeTopologyResult blockedMidPipe = WaterPipeNetworkSolver.SolveInlet(
                inlet,
                chain,
                sources,
                delegate(int a, int b) { return false; },
                delegate(int pipeIdx) { return true; },
                null);
            AssertTrue(blockedMidPipe.IsPipeConnected, "entry pipe still connected when wall is downstream");
            AssertTrue(blockedMidPipe.EntryPipeId == 10, "entry pipe id is 10");
            AssertTrue(blockedMidPipe.VisitedPipeCount == 1, "BFS stops at wall between pipe 0 and pipe 1");
            AssertTrue(blockedMidPipe.ReachableSourceIds.Count == 0, "downstream source blocked by wall");

            // 3) Wall blocks pipe 1 -> source
            WaterPipeTopologyResult blockedAtSource = WaterPipeNetworkSolver.SolveInlet(
                inlet,
                chain,
                sources,
                delegate(int a, int b) { return true; },
                delegate(int pipeIdx) { return true; },
                delegate(int pipeIdx, int portIdx) { return false; });
            AssertTrue(blockedAtSource.IsPipeConnected && blockedAtSource.VisitedPipeCount == 2, "both pipes visited");
            AssertTrue(blockedAtSource.ReachableSourceIds.Count == 0, "wall between pipe and source blocks water supply");
        }

        private static void TestWaterPipeMultiHop3DBfsAndSourcePorts()
        {
            // Machine inlet at (0, 0, -1.5) facing -Z -> entry pipe at (0, 0.14, -3.0)
            MachineWaterInletSpec inlet = new MachineWaterInletSpec(
                GridVec3.SnapToRaftPipeGrid(0f, 0f, -1.5f), 0, -1);

            // Build a 3D pipe route:
            // (0, 0.14, -3.0) -> (0, 1.35, -3.0) -> (0, 2.56, -3.0) -> (1.5, 2.56, -3.0) -> (3.0, 2.56, -3.0)
            List<WaterPipeNode> pipes = new List<WaterPipeNode>();
            pipes.Add(new WaterPipeNode(1, GridVec3.SnapToRaftPipeGrid(0f, 0.14f, -3.0f)));
            pipes.Add(new WaterPipeNode(2, GridVec3.SnapToRaftPipeGrid(0f, 1.35f, -3.0f)));
            pipes.Add(new WaterPipeNode(3, GridVec3.SnapToRaftPipeGrid(0f, 2.56f, -3.0f)));
            pipes.Add(new WaterPipeNode(4, GridVec3.SnapToRaftPipeGrid(1.5f, 2.56f, -3.0f)));
            pipes.Add(new WaterPipeNode(5, GridVec3.SnapToRaftPipeGrid(3.0f, 2.56f, -3.0f)));
            // Disconnected island pipe
            pipes.Add(new WaterPipeNode(99, GridVec3.SnapToRaftPipeGrid(9.0f, 0.14f, 0f)));

            // Source 1: Electric_Purifier on upper floor at (4.5, 2.42, -3.0), output dir -X -> expects pipe at (3.0, 2.4, -3.0)
            // Source 2: WaterTank A on upper floor with origin (3.0, 2.42, -4.5) facing +Z:
            //   Output port at (1.5, 2.42, -4.5) dir +Z -> connects to pipe (1.5, 2.4, -3.0)
            //   Input  port at (3.0, 2.42, -4.5) dir +Z -> connects to pipe (3.0, 2.4, -3.0)
            //   (Both ports touch the network -> SourceId 2 must be deduplicated!)
            // Source 3: WaterTank B connected ONLY via its Input port at (0.0, 2.42, -4.5) dir +Z -> connects to pipe (0.0, 2.4, -3.0)
            // Source 4 (INVALID): WaterTank C sitting at (1.5, 2.42, -1.5) facing +Z (pipe is behind it at -Z!) -> MUST BE REJECTED!
            // Source 5 (INVALID): Electric_Purifier sitting at (-1.5, 2.42, -3.0) facing -X (pipe is on +X side!) -> MUST BE REJECTED!
            List<WaterSourcePort> ports = new List<WaterSourcePort>();
            ports.Add(new WaterSourcePort(1, GridVec3.SnapToRaftPipeGrid(4.5f, 2.42f, -3.0f), -1, 0));
            ports.Add(new WaterSourcePort(2, GridVec3.SnapToRaftPipeGrid(1.5f, 2.42f, -4.5f), 0, 1));
            ports.Add(new WaterSourcePort(2, GridVec3.SnapToRaftPipeGrid(3.0f, 2.42f, -4.5f), 0, 1));
            ports.Add(new WaterSourcePort(3, GridVec3.SnapToRaftPipeGrid(-1.5f, 2.42f, -4.5f), 0, 1)); // Tank B output unconnected
            ports.Add(new WaterSourcePort(3, GridVec3.SnapToRaftPipeGrid(0.0f, 2.42f, -4.5f), 0, 1));  // Tank B input connected!
            ports.Add(new WaterSourcePort(4, GridVec3.SnapToRaftPipeGrid(1.5f, 2.42f, -1.5f), 0, 1));  // Tank C facing away (+Z)
            ports.Add(new WaterSourcePort(5, GridVec3.SnapToRaftPipeGrid(-1.5f, 2.42f, -3.0f), -1, 0)); // Purifier facing away (-X)

            WaterPipeTopologyResult res = WaterPipeNetworkSolver.SolveInlet(inlet, pipes, ports, null, null, null);
            AssertTrue(res.IsPipeConnected, "3D multi-hop network connected");
            AssertTrue(res.VisitedPipeCount == 5, "visited exactly 5 connected pipes (excluding island), got " + res.VisitedPipeCount);
            AssertTrue(res.ReachableSourceIds.Count == 3, "expected 3 unique reachable sources, got " + res.ReachableSourceIds.Count);
            AssertTrue(res.ReachableSourceIds.Contains(1), "reached Electric_Purifier (-X port)");
            AssertTrue(res.ReachableSourceIds.Contains(2), "reached WaterTank A (deduped across Output+Input ports)");
            AssertTrue(res.ReachableSourceIds.Contains(3), "reached WaterTank B via Input port");
            AssertFalse(res.ReachableSourceIds.Contains(4), "rejected WaterTank C approached from back (-Z)");
            AssertFalse(res.ReachableSourceIds.Contains(5), "rejected Electric_Purifier approached from +X side");
        }

        private static void TestCationCannonAndWetProcessorInletCoords()
        {
            // CationCannon: anchor (+0.75, 0, -3.75), outDir (0, -1) -> exact neighbor (+0.75, 0.14, -5.25)
            AssertTrue(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 0.14f, -5.25f), "CationCannon accepts (+0.75, 0.14, -5.25)");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(-0.75f, 0.14f, -5.25f), "CationCannon rejects (-0.75, 0.14, -5.25)");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(0f, 0.14f, -5.25f), "CationCannon rejects (0, 0.14, -5.25)");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 1.35f, -5.25f), "CationCannon rejects upper floor");

            // WetProcessor: anchor (0, 0, -1.50), outDir (0, -1) -> exact neighbor (0, 0.14, -3.00)
            AssertNear(WaterInletGeometry.WetProcessorInletFlangeZ, -2.25f, 0.001f, "WetProcessorInletFlangeZ aligns with 3x3 boundary -2.25");
            AssertTrue(WaterInletGeometry.IsPipeAtWetProcessorInlet(0f, 0.14f, -3.00f), "WetProcessor accepts (0, 0.14, -3.00)");
            AssertFalse(WaterInletGeometry.IsPipeAtWetProcessorInlet(1.5f, 0.14f, -3.00f), "WetProcessor rejects (+1.5, 0.14, -3.00)");
            AssertFalse(WaterInletGeometry.IsPipeAtWetProcessorInlet(-1.5f, 0.14f, -3.00f), "WetProcessor rejects (-1.5, 0.14, -3.00)");
            AssertFalse(WaterInletGeometry.IsPipeAtWetProcessorInlet(0f, 1.35f, -3.00f), "WetProcessor rejects upper floor");
            AssertFalse(WaterInletGeometry.IsPipeAtWetProcessorInlet(0f, 0.14f, -1.50f), "WetProcessor rejects anchor tile itself");
            AssertFalse(WaterInletGeometry.IsPipeAtWetProcessorInlet(0f, 0.14f, -4.50f), "WetProcessor rejects 2 tiles behind");
        }

        private static void TestWaterPipeVisualBitmaskBendingAndRestore()
        {
            GridVec3 center = GridVec3.SnapToRaftPipeGrid(0f, 0.14f, -3.00f);

            // Verify 6-bit cardinal delta mapping directly
            AssertTrue(WaterPipeNetworkSolver.GetCardinalBitFromDelta(center, GridVec3.SnapToRaftPipeGrid(0f, 0.14f, -1.50f)) == WaterPipeNetworkSolver.BitPosZ, "+Z -> BitPosZ (1)");
            AssertTrue(WaterPipeNetworkSolver.GetCardinalBitFromDelta(center, GridVec3.SnapToRaftPipeGrid(-1.50f, 0.14f, -3.00f)) == WaterPipeNetworkSolver.BitNegX, "-X -> BitNegX (2)");
            AssertTrue(WaterPipeNetworkSolver.GetCardinalBitFromDelta(center, GridVec3.SnapToRaftPipeGrid(1.50f, 0.14f, -3.00f)) == WaterPipeNetworkSolver.BitPosX, "+X -> BitPosX (4)");
            AssertTrue(WaterPipeNetworkSolver.GetCardinalBitFromDelta(center, GridVec3.SnapToRaftPipeGrid(0f, 0.14f, -4.50f)) == WaterPipeNetworkSolver.BitNegZ, "-Z -> BitNegZ (8)");
            AssertTrue(WaterPipeNetworkSolver.GetCardinalBitFromDelta(center, GridVec3.SnapToRaftPipeGrid(0f, 1.35f, -3.00f)) == WaterPipeNetworkSolver.BitPosY, "+Y -> BitPosY (16)");
            AssertTrue(WaterPipeNetworkSolver.GetCardinalBitFromDelta(GridVec3.SnapToRaftPipeGrid(0f, 1.35f, -3.00f), center) == WaterPipeNetworkSolver.BitNegY, "-Y -> BitNegY (32)");
            AssertTrue(WaterPipeNetworkSolver.GetCardinalBitFromDelta(center, GridVec3.SnapToRaftPipeGrid(1.50f, 0.14f, -1.50f)) == 0, "diagonal -> 0");

            // Machine inlet at (0, 0, -1.50) facing -Z -> from pipe (0, 0, -3.00), machine flange is toward +Z (BitPosZ = 1)
            WaterSourcePort machineInletPosZ = new WaterSourcePort(-1, GridVec3.SnapToRaftPipeGrid(0f, 0f, -1.50f), 0, -1);

            // 1) Single pipe connected only to +Z machine inlet -> mask == BitPosZ (1)
            List<WaterPipeNode> singlePipe = new List<WaterPipeNode>();
            singlePipe.Add(new WaterPipeNode(0, center));
            List<WaterSourcePort> portsOnlyMachine = new List<WaterSourcePort>();
            portsOnlyMachine.Add(machineInletPosZ);

            int maskSingle = WaterPipeNetworkSolver.ComputePipeVisualBitmask(0, singlePipe, portsOnlyMachine, null, null);
            AssertTrue(maskSingle == WaterPipeNetworkSolver.BitPosZ && maskSingle == 1, "single pipe +Z inlet -> BitPosZ (1), got " + maskSingle);

            // 2) Pipe from -X turning 90 degrees into +Z inlet -> mask == BitPosZ | BitNegX (3)
            List<WaterPipeNode> elbowPipes = new List<WaterPipeNode>();
            elbowPipes.Add(new WaterPipeNode(0, center));
            elbowPipes.Add(new WaterPipeNode(1, GridVec3.SnapToRaftPipeGrid(-1.50f, 0.14f, -3.00f)));

            int maskElbow = WaterPipeNetworkSolver.ComputePipeVisualBitmask(0, elbowPipes, portsOnlyMachine, null, null);
            AssertTrue(maskElbow == (WaterPipeNetworkSolver.BitPosZ | WaterPipeNetworkSolver.BitNegX) && maskElbow == 3,
                "elbow -X into +Z inlet -> BitPosZ|BitNegX (3), got " + maskElbow);

            // 3) Pipe trunk -X + +X forming T-junction into +Z inlet -> mask == BitPosZ | BitNegX | BitPosX (7)
            List<WaterPipeNode> teePipes = new List<WaterPipeNode>();
            teePipes.Add(new WaterPipeNode(0, center));
            teePipes.Add(new WaterPipeNode(1, GridVec3.SnapToRaftPipeGrid(-1.50f, 0.14f, -3.00f)));
            teePipes.Add(new WaterPipeNode(2, GridVec3.SnapToRaftPipeGrid(1.50f, 0.14f, -3.00f)));

            int maskTee = WaterPipeNetworkSolver.ComputePipeVisualBitmask(0, teePipes, portsOnlyMachine, null, null);
            AssertTrue(maskTee == (WaterPipeNetworkSolver.BitPosZ | WaterPipeNetworkSolver.BitNegX | WaterPipeNetworkSolver.BitPosX) && maskTee == 7,
                "T-junction -X/+X into +Z inlet -> 7, got " + maskTee);

            // 4) Vertical riser from +Y bending into -Z inlet -> mask == BitPosY | BitNegZ (24)
            List<WaterPipeNode> riserPipes = new List<WaterPipeNode>();
            riserPipes.Add(new WaterPipeNode(0, center));
            riserPipes.Add(new WaterPipeNode(1, GridVec3.SnapToRaftPipeGrid(0f, 1.35f, -3.00f)));
            // Machine at (0, 0, -4.50) facing +Z -> from pipe (0, 0, -3.00), inlet is toward -Z (BitNegZ = 8)
            List<WaterSourcePort> portsNegZ = new List<WaterSourcePort>();
            portsNegZ.Add(new WaterSourcePort(-1, GridVec3.SnapToRaftPipeGrid(0f, 0f, -4.50f), 0, 1));

            int maskRiser = WaterPipeNetworkSolver.ComputePipeVisualBitmask(0, riserPipes, portsNegZ, null, null);
            AssertTrue(maskRiser == (WaterPipeNetworkSolver.BitPosY | WaterPipeNetworkSolver.BitNegZ) && maskRiser == 24,
                "vertical riser +Y into -Z inlet -> BitPosY|BitNegZ (24), got " + maskRiser);

            // 5) Wall occlusion blocking the inlet removes the inlet's bit cleanly (leaves -X | +X = 6)
            int maskOccluded = WaterPipeNetworkSolver.ComputePipeVisualBitmask(
                0,
                teePipes,
                portsOnlyMachine,
                delegate(int a, int b) { return true; },
                delegate(int pIdx, int portIdx) { return false; });
            AssertTrue(maskOccluded == (WaterPipeNetworkSolver.BitNegX | WaterPipeNetworkSolver.BitPosX) && maskOccluded == 6,
                "wall blocking inlet removes +Z bit -> 6, got " + maskOccluded);

            // 6) Removing the machine inlet restores the exact neighbor-only bitmask (BitNegX | BitPosX = 6)
            int maskRestored = WaterPipeNetworkSolver.ComputePipeVisualBitmask(0, teePipes, new List<WaterSourcePort>(), null, null);
            AssertTrue(maskRestored == (WaterPipeNetworkSolver.BitNegX | WaterPipeNetworkSolver.BitPosX) && maskRestored == 6,
                "removing machine inlet restores neighbor-only mask 6, got " + maskRestored);

            // 7) Pipe simultaneously adjacent to a Placeable_Sprinkler (-Z side, facing +Z) and a machine inlet (+Z side, facing -Z) keeps both bits
            // Sprinkler at (0, 0, -4.50) with outward -forward = (0, +1) connects to pipe (0, 0, -3.00) -> from pipe, sprinkler is at -Z (BitNegZ = 8)
            // Machine inlet at (0, 0, -1.50) with outward = (0, -1) connects to pipe (0, 0, -3.00) -> from pipe, machine is at +Z (BitPosZ = 1)
            List<WaterSourcePort> portsBoth = new List<WaterSourcePort>();
            portsBoth.Add(new WaterSourcePort(-1, GridVec3.SnapToRaftPipeGrid(0f, 0f, -4.50f), 0, 1));
            portsBoth.Add(machineInletPosZ);

            int maskBoth = WaterPipeNetworkSolver.ComputePipeVisualBitmask(0, singlePipe, portsBoth, null, null);
            AssertTrue(maskBoth == (WaterPipeNetworkSolver.BitPosZ | WaterPipeNetworkSolver.BitNegZ) && maskBoth == 9,
                "pipe between sprinkler (-Z) and machine (+Z) keeps both bits -> 9, got " + maskBoth);
        }

        private static void TestSmallSprinklerCoverageSquareAndVerticalFilter()
        {
            LoadRealConfigForTests();
            float half = SmallSprinklerLogic.CoverageHalfExtentMeters;
            float vTol = SmallSprinklerLogic.VerticalToleranceMeters;
            float sx = 1.5f;
            float sy = 0.0f;
            float sz = -3.0f;

            // Center & all 25 foundation tile centers in 5x5 grid (±2 tiles => ±3.0m) must be included
            for (int gx = -2; gx <= 2; gx++)
            {
                for (int gz = -2; gz <= 2; gz++)
                {
                    float px = sx + gx * 1.5f;
                    float pz = sz + gz * 1.5f;
                    AssertTrue(
                        SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, px, sy, pz, half, vTol),
                        string.Format("5x5 tile ({0},{1}) center must be covered", gx, gz));
                }
            }

            // All 4 far corners of edge plots (±3.75m, ±3.75m) must still be covered (square, NOT circle!)
            AssertTrue(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx + 3.75f, sy, sz + 3.75f, half, vTol), "NE edge plot (+3.75,+3.75) covered");
            AssertTrue(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx - 3.75f, sy, sz + 3.75f, half, vTol), "NW edge plot (-3.75,+3.75) covered");
            AssertTrue(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx + 3.75f, sy, sz - 3.75f, half, vTol), "SE edge plot (+3.75,-3.75) covered");
            AssertTrue(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx - 3.75f, sy, sz - 3.75f, half, vTol), "SW edge plot (-3.75,-3.75) covered");

            // 6th tile centers (±4.5m) on cardinal axes & diagonals must be strictly excluded
            AssertFalse(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx + 4.5f, sy, sz, half, vTol), "6th tile +X (+4.5, 0) excluded");
            AssertFalse(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx - 4.5f, sy, sz, half, vTol), "6th tile -X (-4.5, 0) excluded");
            AssertFalse(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx, sy, sz + 4.5f, half, vTol), "6th tile +Z (0, +4.5) excluded");
            AssertFalse(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx, sy, sz - 4.5f, half, vTol), "6th tile -Z (0, -4.5) excluded");
            AssertFalse(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx + 4.5f, sy, sz + 4.5f, half, vTol), "6th tile corner (+4.5, +4.5) excluded");

            // Vertical tolerance (±1.21m matches vanilla Sprinkler half-floor step, excludes full upper/lower floor ±2.42m)
            AssertTrue(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx + 3.0f, sy + 1.20f, sz - 3.0f, half, vTol), "within +1.21m vertical tolerance");
            AssertTrue(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx + 3.0f, sy - 1.20f, sz - 3.0f, half, vTol), "within -1.21m vertical tolerance");
            AssertFalse(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx, sy + 2.42f, sz, half, vTol), "upper floor +2.42m excluded");
            AssertFalse(SmallSprinklerLogic.IsPlotInCoverageSquare(sx, sy, sz, sx, sy - 2.42f, sz, half, vTol), "lower floor -2.42m excluded");
        }

        private static void TestSmallSprinklerInletGeometryAndPowerDemand()
        {
            // 1x1 rear -Z inlet geometry: anchor (0, 0, 0), flange (0, 0.14, -0.75) -> exact vanilla pipe (0, 0.14, -1.50)
            AssertNear(WaterInletGeometry.SmallSprinklerInletFlangeY, 0.14f, 0.001f, "SmallSprinklerInletFlangeY == 0.14");
            AssertNear(WaterInletGeometry.SmallSprinklerInletFlangeZ, -0.75f, 0.001f, "SmallSprinklerInletFlangeZ == -0.75");
            AssertTrue(SmallSprinklerLogic.IsPipeAtSmallSprinklerInlet(0f, 0.14f, -1.50f), "accepts rear pipe at (0, 0.14, -1.50)");
            AssertFalse(SmallSprinklerLogic.IsPipeAtSmallSprinklerInlet(1.50f, 0.14f, 0f), "rejects +X side pipe");
            AssertFalse(SmallSprinklerLogic.IsPipeAtSmallSprinklerInlet(-1.50f, 0.14f, 0f), "rejects -X side pipe");
            AssertFalse(SmallSprinklerLogic.IsPipeAtSmallSprinklerInlet(0f, 0.14f, 1.50f), "rejects +Z front pipe");
            AssertFalse(SmallSprinklerLogic.IsPipeAtSmallSprinklerInlet(0f, 1.35f, -1.50f), "rejects upper floor rear pipe");
            AssertFalse(SmallSprinklerLogic.IsPipeAtSmallSprinklerInlet(0f, 0.14f, -3.00f), "rejects 2 tiles behind");
            AssertFalse(SmallSprinklerLogic.IsPipeAtSmallSprinklerInlet(0f, 0.14f, 0f), "rejects anchor tile itself");

            // Power demand: off -> 0W, standby -> 10W, active spraying -> 60W
            AssertNear(SmallSprinklerLogic.ComputeDemandPowerW(false, false, 60f, 10f), 0f, 0.001f, "off power == 0W");
            AssertNear(SmallSprinklerLogic.ComputeDemandPowerW(false, true, 60f, 10f), 0f, 0.001f, "off while burst flag == 0W");
            AssertNear(SmallSprinklerLogic.ComputeDemandPowerW(true, false, 60f, 10f), 10f, 0.001f, "standby power == 10W");
            AssertNear(SmallSprinklerLogic.ComputeDemandPowerW(true, true, 60f, 10f), 60f, 0.001f, "active watering power == 60W");

            // Config sanity check from real machines.json
            SmallSprinklerConfig cfg = GameConfigStore.GetSmallSprinklerConfig();
            AssertTrue(cfg != null, "machines.json -> smallSprinkler config loaded");
            AssertNear(cfg.ActivePowerW, 60f, 0.001f, "smallSprinkler.activePowerW == 60");
            AssertNear(cfg.StandbyPowerW, 10f, 0.001f, "smallSprinkler.standbyPowerW == 10");
            AssertNear(cfg.FreshWaterCapacity, 120f, 0.001f, "smallSprinkler.freshWaterCapacity == 120");
            AssertNear(cfg.FreshWaterPerPlot, 6f, 0.001f, "smallSprinkler.freshWaterPerPlot == 6");
            AssertNear(cfg.CoverageHalfExtentMeters, 3.85f, 0.001f, "smallSprinkler.coverageHalfExtentMeters == 3.85");
        }

        private static void TestRuntimeRoleExplicitConfigOverridesEnvironment()
        {
            string[] dedicatedArgs = new string[] { "Raft.exe", "-dedicated", "-batchmode" };

            RuntimeRoleResolution forceClient = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.ClientOnly, "1", "1", dedicatedArgs, true, true);
            AssertTrue(forceClient.Role == RuntimeRole.ClientOnly, "explicit ClientOnly overrides headless signals");

            RuntimeRoleResolution forceListen = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.ListenHost, "1", "1", dedicatedArgs, true, true);
            AssertTrue(forceListen.Role == RuntimeRole.ListenHost, "explicit ListenHost overrides headless signals");

            RuntimeRoleResolution forceServer = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.ServerOnly, null, null, new string[] { "Raft.exe" }, false, false);
            AssertTrue(forceServer.Role == RuntimeRole.ServerOnly, "explicit ServerOnly overrides desktop default");
        }

        private static void TestRuntimeRoleAutoDetectsRaftDedicatedAndHeadlessSignals()
        {
            string[] emptyArgs = new string[] { "Raft.exe" };

            // Priority 1: RAFT_DEDICATED=1 / -dedicated
            RuntimeRoleResolution byRaftEnv = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.Auto, "1", null, emptyArgs, false, false);
            AssertTrue(byRaftEnv.Role == RuntimeRole.ServerOnly, "RAFT_DEDICATED=1 -> ServerOnly");

            RuntimeRoleResolution byRaftArg = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.Auto, null, null, new string[] { "Raft.exe", "-dedicated" }, false, false);
            AssertTrue(byRaftArg.Role == RuntimeRole.ServerOnly, "-dedicated -> ServerOnly");

            // Priority 2: Generic headless signals
            RuntimeRoleResolution byGenericEnv = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.Auto, null, "1", emptyArgs, false, false);
            AssertTrue(byGenericEnv.Role == RuntimeRole.ServerOnly, "INDUSTRIAL_RAFT_SERVER_ONLY=1 -> ServerOnly");

            RuntimeRoleResolution byBatchArg = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.Auto, null, null, new string[] { "Raft.exe", "-batchmode" }, false, false);
            AssertTrue(byBatchArg.Role == RuntimeRole.ServerOnly, "-batchmode -> ServerOnly");

            RuntimeRoleResolution byNoGfxArg = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.Auto, null, null, new string[] { "Raft.exe", "-nographics" }, false, false);
            AssertTrue(byNoGfxArg.Role == RuntimeRole.ServerOnly, "-nographics -> ServerOnly");

            RuntimeRoleResolution byHeadlessArg = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.Auto, null, null, new string[] { "Raft.exe", "-headless" }, false, false);
            AssertTrue(byHeadlessArg.Role == RuntimeRole.ServerOnly, "-headless -> ServerOnly");

            RuntimeRoleResolution byUnityBatch = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.Auto, null, null, emptyArgs, true, false);
            AssertTrue(byUnityBatch.Role == RuntimeRole.ServerOnly, "Application.isBatchMode -> ServerOnly");

            RuntimeRoleResolution byNullGfx = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.Auto, null, null, emptyArgs, false, true);
            AssertTrue(byNullGfx.Role == RuntimeRole.ServerOnly, "GraphicsDeviceType.Null -> ServerOnly");

            // Priority 3: Desktop fallback -> ListenHost
            RuntimeRoleResolution desktop = RuntimeRoleResolver.Resolve(
                RuntimeRoleConfig.Auto, "0", "false", emptyArgs, false, false);
            AssertTrue(desktop.Role == RuntimeRole.ListenHost, "Desktop default -> ListenHost");
        }

        private static void TestInductionCookerInfiniteFuelPowerAndConfig()
        {
            // Infinite fuel gate: requires installed && powered && !tripped
            AssertTrue(InductionCookerLogic.IsInfiniteFuelActive(true, true, false), "installed + powered + !tripped -> infinite fuel");
            AssertFalse(InductionCookerLogic.IsInfiniteFuelActive(false, true, false), "not installed -> no infinite fuel");
            AssertFalse(InductionCookerLogic.IsInfiniteFuelActive(true, false, false), "unpowered -> no infinite fuel");
            AssertFalse(InductionCookerLogic.IsInfiniteFuelActive(true, true, true), "tripped -> no infinite fuel");

            // Actively heating gate
            AssertTrue(InductionCookerLogic.IsActivelyHeating(true, true, false, true), "powered + cooking -> actively heating");
            AssertFalse(InductionCookerLogic.IsActivelyHeating(true, true, false, false), "powered + idle -> standby, not heating");
            AssertFalse(InductionCookerLogic.IsActivelyHeating(true, false, false, true), "unpowered + cooking -> not heating");

            // Power demand: uninstalled -> 0W, standby -> 10W, cooking -> 120W
            AssertNear(InductionCookerLogic.ComputeDemandPowerW(false, false, 120f, 10f), 0f, 0.001f, "uninstalled idle -> 0W");
            AssertNear(InductionCookerLogic.ComputeDemandPowerW(false, true, 120f, 10f), 0f, 0.001f, "uninstalled cooking -> 0W");
            AssertNear(InductionCookerLogic.ComputeDemandPowerW(true, false, 120f, 10f), 10f, 0.001f, "installed standby -> 10W");
            AssertNear(InductionCookerLogic.ComputeDemandPowerW(true, true, 120f, 10f), 120f, 0.001f, "installed cooking -> 120W");

            // Persisted fuel count: installed cooker must never leak virtual fuel 1 into vanilla RGD_Fuel saves
            AssertTrue(InductionCookerLogic.ComputePersistedFuelCount(true, 1) == 0, "installed -> persisted fuelCount == 0");
            AssertTrue(InductionCookerLogic.ComputePersistedFuelCount(true, 3) == 0, "installed with stale fuel -> persisted fuelCount == 0");
            AssertTrue(InductionCookerLogic.ComputePersistedFuelCount(false, 2) == 2, "uninstalled -> preserves real fuelCount");
            AssertTrue(InductionCookerLogic.ComputePersistedFuelCount(false, -1) == 0, "uninstalled negative -> clamped to 0");

            // Config sanity check from real machines.json
            LoadRealConfigForTests();
            InductionCookerConfig cfg = GameConfigStore.GetInductionCookerConfig();
            AssertTrue(cfg != null, "machines.json -> inductionCooker config loaded");
            AssertNear(cfg.ActivePowerW, 120f, 0.001f, "inductionCooker.activePowerW == 120");
            AssertNear(cfg.StandbyPowerW, 10f, 0.001f, "inductionCooker.standbyPowerW == 10");
        }

        private static void TestEjectionSeatBallisticsParamsImpactAndConfig()
        {
            // Pitch clamping & stepping
            AssertNear(EjectionSeatLogic.StepPitch(45f, 1, false, 15f, 80f), 50f, 0.001f, "pitch normal +5");
            AssertNear(EjectionSeatLogic.StepPitch(75f, 1, true, 15f, 80f), 80f, 0.001f, "pitch fast clamped at max 80");
            AssertNear(EjectionSeatLogic.StepPitch(20f, -1, true, 15f, 80f), 15f, 0.001f, "pitch fast clamped at min 15");

            // Yaw wraparound
            AssertNear(EjectionSeatLogic.StepYaw(0f, -1, false), 345f, 0.001f, "yaw 0 - 15 wraps to 345");
            AssertNear(EjectionSeatLogic.StepYaw(330f, 1, true), 15f, 0.001f, "yaw 330 + 45 wraps to 15");
            AssertNear(EjectionSeatLogic.NormalizeYaw(360f), 0f, 0.001f, "yaw 360 normalizes to 0");

            // Speed & countdown clamping
            AssertNear(EjectionSeatLogic.StepSpeed(35f, 1, true, 15f, 75f), 50f, 0.001f, "speed fast +15");
            AssertNear(EjectionSeatLogic.StepSpeed(70f, 1, true, 15f, 75f), 75f, 0.001f, "speed clamped at 75");
            AssertTrue(EjectionSeatLogic.StepCountdown(1, -1, true, 0, 10) == 0, "countdown clamped at 0");
            AssertTrue(EjectionSeatLogic.StepCountdown(8, 1, true, 0, 10) == 10, "countdown clamped at 10");

            // Ballistics for g = 20 m/s^2: v = 40 m/s at 30 deg -> vy = 20, vx = 34.641
            // Apex H = vy^2 / (2g) = 400 / 40 = 10 m; T = 2*vy/g = 2 s; R = vx * T = 69.282 m
            AssertNear(EjectionSeatLogic.ComputeApexHeightMeters(40f, 30f), 10f, 0.02f, "apex height 40m/s @ 30deg == 10m");
            AssertNear(EjectionSeatLogic.ComputeFlightTimeSeconds(40f, 30f), 2f, 0.01f, "flight time 40m/s @ 30deg == 2s");
            AssertNear(EjectionSeatLogic.ComputeHorizontalRangeMeters(40f, 30f), 69.282f, 0.1f, "range 40m/s @ 30deg ~= 69.3m");

            // Impact damage curve: water always 0; hard ground < 24 m/s == 0; >= 45 m/s lethal (> 90 extra)
            AssertNear(EjectionSeatLogic.ComputeImpactExtraDamage(70f, true), 0f, 0.001f, "water splashdown extra damage == 0");
            AssertNear(EjectionSeatLogic.ComputeImpactExtraDamage(20f, false), 0f, 0.001f, "low speed hard landing == 0");
            AssertTrue(EjectionSeatLogic.ComputeImpactExtraDamage(34f, false) > 40f, "medium-high speed hard landing deals extra damage");
            AssertTrue(EjectionSeatLogic.ComputeImpactExtraDamage(55f, false) >= 120f, "extreme speed hard landing hits lethal cap");

            // Config sanity check from real machines.json
            LoadRealConfigForTests();
            EjectionSeatConfig cfg = GameConfigStore.GetEjectionSeatConfig();
            AssertTrue(cfg != null, "machines.json -> ejectionSeat config loaded");
            AssertNear(cfg.ChargingPowerW, 280f, 0.001f, "ejectionSeat.chargingPowerW == 280");
            AssertNear(cfg.StandbyPowerW, 25f, 0.001f, "ejectionSeat.standbyPowerW == 25");
            AssertNear(cfg.ChargeDurationSeconds, 4f, 0.001f, "ejectionSeat.chargeDurationSeconds == 4");
            AssertNear(cfg.DefaultPitchDeg, 45f, 0.001f, "ejectionSeat.defaultPitchDeg == 45");
            AssertNear(cfg.DefaultSpeedMps, 35f, 0.001f, "ejectionSeat.defaultSpeedMps == 35");
            AssertTrue(cfg.DefaultCountdownSec == 3, "ejectionSeat.defaultCountdownSec == 3");
        }

        private static void TestGeneticsCatalogPayloadAndEditorWorkflow()
        {
            // 1. All 15 vanilla cropplot plants are registered with multiple native genes (including negative genes)
            IList<PlantGeneProfile> plants = PlantGeneCatalog.GetAllPlants();
            AssertTrue(plants.Count == 15, "15 vanilla cropplot plants registered");
            for (int i = 0; i < plants.Count; i++)
            {
                AssertTrue(plants[i].NativeTraits != null && plants[i].NativeTraits.Length >= 2,
                    "plant " + plants[i].UniqueName + " has >= 2 native traits");
            }
            AssertFalse(PlantGeneCatalog.IsSupportedPlant("Plank"), "Plank is not a supported plant");

            // 2. Disk holds strictly 1 gene (MaxTraitsPerDisk == 1, DiskMaxUses == 1 without durability bar)
            AssertTrue(PlantGeneCatalog.MaxTraitsPerDisk == 1, "disk holds strictly 1 gene");
            AssertTrue(GeneEditorLogic.DiskMaxUses == 1, "disk maxUses == 1 (no durability bar)");
            GenePayload disk = new GenePayload();
            AssertTrue(GeneEditorLogic.CanStartExtract("Seed_Watermelon", null, true, disk), "can randomly extract gene from Seed_Watermelon");
            GeneEntry extracted0;
            AssertTrue(GeneEditorLogic.ExecuteRandomExtract("Seed_Watermelon", null, 0.0f, ref disk, out extracted0), "random extract roll 0.0 picks 1st trait (DroughtResist)");
            AssertTrue(disk.Count == 1 && disk.ContainsTrait(GeneTraitId.DroughtResist) && extracted0.TraitId == GeneTraitId.DroughtResist, "disk holds DroughtResist");
            AssertTrue(GeneEditorLogic.DiskUsesForTraitCount(disk.Count) == 1, "1 gene -> Uses == 1 (no durability bar)");
            AssertFalse(GeneEditorLogic.CanStartExtract("Seed_Palm", null, true, disk), "loaded disk blocks second extraction");

            // Random roll in upper third picks negative gene SlowGrowth (index 2 of 3 on Seed_Watermelon)
            GenePayload negDisk = new GenePayload();
            GeneEntry extractedNeg;
            AssertTrue(GeneEditorLogic.ExecuteRandomExtract("Seed_Watermelon", null, 0.9f, ref negDisk, out extractedNeg), "random extract roll 0.9 picks SlowGrowth negative gene");
            AssertTrue(negDisk.ContainsTrait(GeneTraitId.SlowGrowth) && extractedNeg.TraitId == GeneTraitId.SlowGrowth, "negative disk holds SlowGrowth");
            AssertTrue(PlantGeneCatalog.GetTraitDefinition(GeneTraitId.SlowGrowth).IsNegative, "SlowGrowth is negative");

            // 3. Infinite gene stacking + V2 ASCII codec round-trip (with Instability)
            GenePayload seed = new GenePayload();
            for (int i = 0; i < 6; i++)
            {
                AssertTrue(seed.AddOrStackEntry(GeneTraitId.FastGrowth, "Raw_Beet", 1, 0), "infinite stack FastGrowth #" + (i + 1));
            }
            AssertTrue(seed.AddOrStackEntry(GeneTraitId.YieldBoost, "Raw_Potato", 2, 0), "add YieldBoost x2");
            AssertTrue(seed.AddOrStackEntry(GeneTraitId.WoodFiber, "Seed_Palm", 3, 0), "add WoodFiber x3");
            seed.Instability = 40;
            AssertTrue(seed.TotalStacks == 11, "seed supports unlimited stacking (11 total stacks)");
            AssertNear(seed.ComputeGrowthSpeedMultiplier(), 2.50f, 0.001f, "FastGrowth x6 -> 1 + 6*0.25 = 2.50x");

            string encoded = seed.Encode();
            AssertTrue(encoded.StartsWith(PlantGeneCatalog.PayloadPrefix), "encoded starts with IRG2|");
            GenePayload decoded;
            AssertTrue(GenePayload.TryParse(encoded, out decoded), "TryParse V2 succeeds");
            AssertTrue(decoded.TotalStacks == 11, "decoded total stacks == 11");
            AssertTrue(decoded.GetTraitStacks(GeneTraitId.FastGrowth) == 6, "decoded FastGrowth x6");
            AssertTrue(decoded.Instability == 40, "decoded Instability == 40");

            // 4. Complexity (positive + negative) & Instability determine success rate; offspring clears Instability to 0
            GenePayload host = new GenePayload();
            GenePayload fastDisk = new GenePayload();
            fastDisk.AddOrStackEntry(GeneTraitId.FastGrowth, "Raw_Beet", 1, 1);

            float rateBefore;
            AssertTrue(GeneEditorLogic.ExecuteSpliceAttempt("Raw_Potato", ref host, fastDisk, 0.01f, out rateBefore), "first splice succeeds");
            AssertNear(rateBefore, 0.94f, 0.001f, "1st FastGrowth (+2 complexity, 0 instability) -> 94%");
            AssertTrue(host.Instability == GeneEditorLogic.InstabilityGainPerSplice, "instability increases by 20 after splice");
            AssertTrue(fastDisk.Count == 1, "disk preserved (non-destructive)");

            // Second splice has lower success rate due to higher complexity & instability
            float rateSecond = GeneEditorLogic.ComputeSpliceSuccessRate(host, fastDisk.Entries[0]);
            AssertTrue(rateSecond < rateBefore, "higher complexity + instability lowers success rate");

            // Splicing a negative gene reduces net complexity and increases success rate vs positive-only
            float rateWithNeg = GeneEditorLogic.ComputeSpliceSuccessRate(host, negDisk.Entries[0]);
            AssertTrue(rateWithNeg > rateSecond, "negative gene reduces net complexity -> higher splice success rate");

            // Failure roll returns false (caller destroys specimen seed)
            float failRate;
            AssertFalse(GeneEditorLogic.ExecuteSpliceAttempt("Raw_Potato", ref host, fastDisk, 0.99f, out failRate), "roll >= rate fails splice");

            // Harvesting offspring seed clones genes and resets Instability to 0
            GenePayload offspring = host.CloneClearedForOffspring();
            AssertTrue(offspring.Instability == 0, "offspring Instability cleared to 0");
            AssertTrue(offspring.GetTraitStacks(GeneTraitId.FastGrowth) == host.GetTraitStacks(GeneTraitId.FastGrowth), "offspring inherits all genes");
            AssertTrue(GeneEditorLogic.ComputeSpliceSuccessRate(offspring, fastDisk.Entries[0]) > rateSecond, "cleared instability restores success rate");

            // 5. Bonus drops calculation (WoodFiber x3 -> Plank x6; YieldBoost x2 -> primary +2; SeedReturn x4 -> 140% -> guaranteed >=1 + roll)
            GenePayload dropHost = new GenePayload();
            dropHost.AddOrStackEntry(GeneTraitId.WoodFiber, "Seed_Palm", 3, 0);
            dropHost.AddOrStackEntry(GeneTraitId.YieldBoost, "Raw_Potato", 2, 0);
            dropHost.AddOrStackEntry(GeneTraitId.SeedReturn, "Seed_Strawberry", 4, 0);
            List<GeneDropSpec> drops = dropHost.ComputeBonusDrops("Raw_Potato", 0.2f);
            bool hasPlank6 = false;
            bool hasPotato2 = false;
            bool hasSeed2 = false;
            for (int i = 0; i < drops.Count; i++)
            {
                if (drops[i].ItemUniqueName == "Plank" && drops[i].Amount == 6) hasPlank6 = true;
                if (drops[i].ItemUniqueName == "Raw_Potato" && !drops[i].CarryHostGenes && drops[i].Amount == 2) hasPotato2 = true;
                if (drops[i].ItemUniqueName == "Raw_Potato" && drops[i].CarryHostGenes && drops[i].Amount == 2) hasSeed2 = true;
            }
            AssertTrue(hasPlank6, "WoodFiber x3 grants Plank x6");
            AssertTrue(hasPotato2, "YieldBoost x2 grants primary Raw_Potato x2");
            AssertTrue(hasSeed2, "SeedReturn x4 (140%) with roll 0.2 grants 2 inherited seeds");

            // 5b. Stacking isolation rules (transgenic crops never stack with normal or differently-engineered crops)
            AssertTrue(GeneEditorLogic.CanStackItems("", ""), "normal + normal can stack");
            AssertFalse(GeneEditorLogic.CanStackItems(encoded, ""), "transgenic + normal cannot stack");
            AssertFalse(GeneEditorLogic.CanStackItems("", encoded), "normal + transgenic cannot stack");
            AssertTrue(GeneEditorLogic.CanStackItems(encoded, encoded), "identical transgenic payload can stack");
            AssertFalse(GeneEditorLogic.CanStackItems(encoded, offspring.Encode()), "different transgenic payload/instability cannot stack");

            // 6. Power demand & machines.json config check
            AssertNear(GeneEditorLogic.ComputePowerDemandW(false, true, true, 240f, 20f), 0f, 0.001f, "unplaced -> 0W");
            AssertNear(GeneEditorLogic.ComputePowerDemandW(true, false, true, 240f, 20f), 0f, 0.001f, "switch off -> 0W");
            AssertNear(GeneEditorLogic.ComputePowerDemandW(true, true, false, 240f, 20f), 20f, 0.001f, "standby -> 20W");
            AssertNear(GeneEditorLogic.ComputePowerDemandW(true, true, true, 240f, 20f), 240f, 0.001f, "working -> 240W");

            LoadRealConfigForTests();
            GeneEditorConfig cfg = GameConfigStore.GetGeneEditorConfig();
            AssertTrue(cfg != null, "machines.json -> geneEditor config loaded");
            AssertNear(cfg.ActivePowerW, 240f, 0.001f, "geneEditor.activePowerW == 240");
            AssertNear(cfg.StandbyPowerW, 20f, 0.001f, "geneEditor.standbyPowerW == 20");
            AssertNear(cfg.ExtractDurationSeconds, 4f, 0.001f, "geneEditor.extractDurationSeconds == 4");
            AssertNear(cfg.SpliceDurationSeconds, 4f, 0.001f, "geneEditor.spliceDurationSeconds == 4");
        }

        private static void TestTechTreeAndSupercomputerWorkflow()
        {
            List<string> cfgErrors = LoadRealConfigForTests();
            AssertTrue(cfgErrors.Count == 0, "tech_tree.json loads with 0 errors");

            // 1. Catalog integrity: 16 nodes loaded from tech_tree.json (including T2 tech_solar_power & T2-T3 transition tech_advanced_chip)
            TechNodeDefinition[] nodes = TechTreeCatalog.GetAllNodes();
            AssertTrue(nodes.Length == 23, "23 tech nodes in catalog");
            AssertTrue(string.Equals(TechTreeCatalog.AdvancedChipItemName, "IR_Item_AdvancedChip", StringComparison.OrdinalIgnoreCase),
                "advancedChipItem == IR_Item_AdvancedChip");
            HashSet<string> allUnlockedItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < nodes.Length; i++)
            {
                TechNodeDefinition n = nodes[i];
                AssertTrue(n.CircuitBoardsRequired > 0, n.Id + " requires >0 chips");
                AssertTrue(n.HashBlocksRequired > 0, n.Id + " requires >0 hash blocks");
                if (n.Tier <= 2)
                {
                    AssertFalse(n.RequiresWaterCooling, n.Id + " T1/T2 does not require water cooling");
                    AssertFalse(n.RequiresAdvancedChip, n.Id + " T1/T2 uses basic CircuitBoard");
                    AssertTrue(string.Equals(n.RequiredChipItemName, "CircuitBoard", StringComparison.OrdinalIgnoreCase),
                        n.Id + " RequiredChipItemName == CircuitBoard");
                }
                else
                {
                    AssertTrue(n.RequiresWaterCooling && n.WaterRequired > 0f, n.Id + " T3/T4 requires water cooling");
                    AssertTrue(n.RequiresAdvancedChip, n.Id + " T3/T4 requires AdvancedChip");
                    AssertTrue(string.Equals(n.RequiredChipItemName, "IR_Item_AdvancedChip", StringComparison.OrdinalIgnoreCase),
                        n.Id + " RequiredChipItemName == IR_Item_AdvancedChip");
                }
                for (int p = 0; p < n.Prerequisites.Length; p++)
                {
                    TechNodeDefinition prereq;
                    AssertTrue(TechTreeCatalog.TryGetNode(n.Prerequisites[p], out prereq), n.Id + " prereq exists: " + n.Prerequisites[p]);
                }
                for (int k = 0; k < n.UnlockedItemNames.Length; k++)
                {
                    AssertTrue(allUnlockedItems.Add(n.UnlockedItemNames[k]), "no duplicate unlocked item: " + n.UnlockedItemNames[k]);
                }
            }
            AssertTrue(allUnlockedItems.Count == 53, "53 locked craftable items covered by tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_ShallowMiningPlatform"), "ShallowMiningPlatform unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_DeepMiningPlatform"), "DeepMiningPlatform unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Item_MiningDrillBit"), "MiningDrillBit unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_FarmBotStation"), "FarmBotStation unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_FarmFenceBeacon"), "FarmFenceBeacon unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_AutoAssembler"), "AutoAssembler unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_NetExtractor"), "NetExtractor unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_TrashCompactor"), "TrashCompactor unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_DroneTradingStation"), "DroneTradingStation unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Item_AdvancedChip"), "AdvancedChip unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_WindTurbine"), "WindTurbine unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_SolarPanel"), "SolarPanel unlocked via tech tree");
            AssertTrue(allUnlockedItems.Contains("IR_Placeable_BiofuelTurbine"), "BiofuelTurbine unlocked via tech tree");
            AssertFalse(allUnlockedItems.Contains("IR_Placeable_PowerCable"), "PowerCable is initially unlocked");
            AssertFalse(allUnlockedItems.Contains("IR_CableConnector"), "CableConnector is initially unlocked");
            AssertFalse(allUnlockedItems.Contains("IR_Placeable_Supercomputer"), "Supercomputer is initially unlocked");

            // 2. Prerequisite gating & state progression (including lock/unlock toggle)
            TechTreeState state = new TechTreeState();
            AssertTrue(state.CanStartResearch("tech_grid_basics"), "T1 root tech_grid_basics is immediately available");
            AssertFalse(state.CanStartResearch("tech_energy_storage"), "tech_energy_storage requires tech_grid_basics");
            AssertFalse(state.CanStartResearch("tech_cation_cannon"), "T4 cation cannon locked initially");
            AssertTrue(state.Unlock("tech_grid_basics"), "manual unlock tech_grid_basics");
            AssertTrue(state.IsUnlocked("tech_grid_basics"), "tech_grid_basics unlocked");
            AssertFalse(state.LoadUnlocked(new[] { "tech_grid_basics" }), "identical snapshot LoadUnlocked returns false");
            AssertTrue(state.LoadUnlocked(new[] { "tech_grid_basics", "tech_energy_storage" }), "changed snapshot LoadUnlocked returns true");
            AssertTrue(state.Lock("tech_energy_storage"), "manual lock tech_energy_storage");
            AssertTrue(state.Lock("tech_grid_basics"), "manual lock tech_grid_basics");
            AssertFalse(state.IsUnlocked("tech_grid_basics"), "tech_grid_basics locked again");

            // 3. Supercomputer T1 research: consumes circuit boards + constant hash rate without water
            SupercomputerConfig scCfg = GameConfigStore.GetSupercomputerConfig();
            AssertTrue(scCfg != null, "machines.json -> supercomputer config loaded");
            AssertNear(scCfg.ActivePowerW, 320f, 0.01f, "supercomputer constant activePowerW == 320");
            AssertNear(scCfg.HashBlocksPerSecond, 10f, 0.01f, "supercomputer constant hashBlocksPerSecond == 10");

            SupercomputerLogic comp = new SupercomputerLogic(scCfg.WaterCapacity, scCfg.MaxBoardBuffer);
            AssertTrue(comp.SelectNode("tech_grid_basics"), "select tech_grid_basics");
            AssertTrue(comp.TryStartResearch("tech_grid_basics", state), "start tech_grid_basics");
            AssertTrue(comp.HasActiveResearch, "has active research");

            // Without boards, stalls on NoBoards
            SupercomputerTickResult tickRes = comp.TickCompute(5f, scCfg.HashBlocksPerSecond, true, true, false, state);
            AssertFalse(tickRes.CompletedTech, "stalls without boards");
            AssertTrue(comp.LastStallReason == SupercomputerStallReason.NoBoards, "stall reason is NoBoards");

            // Reject non-CircuitBoard items; accept CircuitBoard
            AssertFalse(comp.CanAcceptBoardItem("Plank", 1), "rejects Plank");
            AssertTrue(comp.TryPushBoards("CircuitBoard", 2), "inserts 2 CircuitBoards");

            // Unpowered stalls on NoPower
            tickRes = comp.TickCompute(5f, scCfg.HashBlocksPerSecond, true, false, false, state);
            AssertFalse(tickRes.CompletedTech, "stalls without power");
            AssertTrue(comp.LastStallReason == SupercomputerStallReason.NoPower, "stall reason is NoPower");

            // Powered completes 180 hash blocks at 10 H/s in 18s (2 steps of 9s) without any water
            tickRes = comp.TickCompute(9f, scCfg.HashBlocksPerSecond, true, true, false, state);
            AssertFalse(tickRes.CompletedTech, "halfway at 90/180 hash blocks");
            AssertNear(comp.ComputedHashBlocks, 90f, 0.1f, "computed 90 hash blocks in 9s at 10 H/s");
            AssertTrue(comp.BoardsConsumed >= 1, "consumes boards progressively");
            tickRes = comp.TickCompute(9.5f, scCfg.HashBlocksPerSecond, true, true, false, state);
            AssertTrue(tickRes.CompletedTech, "completes at 180 hash blocks");
            AssertTrue(tickRes.CompletedTechId == "tech_grid_basics", "completed tech_grid_basics");
            AssertTrue(state.IsUnlocked("tech_grid_basics"), "tech_grid_basics unlocked in state");
            AssertTrue(comp.BufferedBoards == 0, "all 2 circuit boards consumed");
            AssertFalse(comp.HasActiveResearch, "active research cleared on completion");

            // 4. T2-T3 transition gating & T3/T4 water-cooled + AdvancedChip research
            state.Unlock("tech_energy_storage");
            state.Unlock("tech_ore_2x");
            AssertTrue(state.CanStartResearch("tech_advanced_chip"), "T2-T3 transition tech_advanced_chip available after tech_ore_2x");
            AssertFalse(state.CanStartResearch("tech_ore_4x"), "T3 tech_ore_4x gated behind tech_advanced_chip");
            state.Unlock("tech_advanced_chip");
            AssertTrue(state.CanStartResearch("tech_ore_4x"), "T3 tech_ore_4x now available after tech_advanced_chip");
            AssertTrue(comp.TryStartResearch("tech_ore_4x", state), "start T3 tech_ore_4x");

            // Basic CircuitBoard does not satisfy T3 research; AdvancedChip buffer is separate
            AssertTrue(comp.CanAcceptBoardItem("IR_Item_AdvancedChip", 1), "accepts IR_Item_AdvancedChip");
            AssertTrue(comp.TryPushBoards("CircuitBoard", 2), "insert 2 basic CircuitBoards");
            AssertTrue(comp.WaterTank.TryAdd(FluidKind.SaltWater, 100f) > 99f, "accepts AnyWater (SaltWater)");
            tickRes = comp.TickCompute(10f, scCfg.HashBlocksPerSecond, true, true, false, state);
            AssertFalse(tickRes.CompletedTech, "basic CircuitBoard cannot advance T3 tech");
            AssertTrue(tickRes.StallReason == SupercomputerStallReason.NoBoards, "T3 stalls on NoBoards without AdvancedChip");
            AssertTrue(comp.BufferedBoards == 2, "basic CircuitBoard buffer untouched by T3 stall");

            // Drain water to verify NoWater stall even when AdvancedChip is present
            AssertTrue(comp.WaterTank.TryConsume(comp.WaterTank.CurrentAmount), "drain water tank");
            AssertTrue(comp.TryPushBoards("IR_Item_AdvancedChip", 1), "insert only 1 AdvancedChip for T3 stall check");
            tickRes = comp.TickCompute(10f, scCfg.HashBlocksPerSecond, true, true, false, state);
            AssertFalse(tickRes.CompletedTech, "T3 stalls without water");
            AssertFalse(tickRes.IsComputing, "NoWater stall sets IsComputing == false");
            AssertTrue(comp.LastStallReason == SupercomputerStallReason.NoWater, "stall reason is NoWater");

            // Add 100 water (tech_ore_4x requires 60 water, 600 hash blocks & 6 AdvancedChips):
            // With only 1 AdvancedChip and large dt=60s, must advance only 100 hash blocks (10s), consume only ~10 water, and stall with IsComputing == false
            AssertTrue(comp.WaterTank.TryAdd(FluidKind.SaltWater, 100f) > 99f, "refill 100 SaltWater");
            float waterBeforePartial = comp.WaterTank.CurrentAmount;
            tickRes = comp.TickCompute(60f, scCfg.HashBlocksPerSecond, true, true, false, state);
            AssertFalse(tickRes.CompletedTech, "1 AdvancedChip cannot complete 6-chip T3 tech");
            AssertTrue(tickRes.StallReason == SupercomputerStallReason.NoBoards, "large dt with 1 AdvancedChip stalls on NoBoards");
            AssertFalse(tickRes.IsComputing, "NoBoards stall after partial advance sets IsComputing == false");
            AssertNear(comp.ComputedHashBlocks, 100f, 0.2f, "1/6 AdvancedChip caps progress at 100/600 hash blocks");
            AssertNear(waterBeforePartial - comp.WaterTank.CurrentAmount, 10f, 0.25f, "consumes only ~10 water for 100/600 hash blocks");
            AssertTrue(comp.BufferedBoards == 2, "basic CircuitBoard buffer remains untouched while consuming AdvancedChip");

            // Supply remaining 5 AdvancedChips and finish with large dt=61s -> total water consumed across full research is ~60
            AssertTrue(comp.TryPushBoards("IR_Item_AdvancedChip", 5), "insert remaining 5 AdvancedChips for T3");
            tickRes = comp.TickCompute(61f, scCfg.HashBlocksPerSecond, true, true, false, state);
            AssertTrue(tickRes.CompletedTech, "T3 completes with cooling water and AdvancedChips");
            AssertFalse(tickRes.IsComputing, "completed tech sets IsComputing == false");
            AssertTrue(tickRes.CompletedTechId == "tech_ore_4x", "completed tech_ore_4x");
            AssertTrue(comp.BufferedAdvancedChips == 0, "all 6 AdvancedChips consumed");
            AssertTrue(comp.BufferedBoards == 2, "unused basic CircuitBoards preserved");
            AssertNear(waterBeforePartial - comp.WaterTank.CurrentAmount, 60f, 0.25f, "total water consumed matches 60 without overshoot");

            // Dual-buffer pop & persistence check
            AssertTrue(comp.TryPopBoards("CircuitBoard", 1) == 1 && comp.BufferedBoards == 1, "pop 1 CircuitBoard");
            AssertTrue(comp.TryPushBoards("IR_Item_AdvancedChip", 3), "push 3 AdvancedChips");
            AssertTrue(comp.TryPopBoards("IR_Item_AdvancedChip", 2) == 2 && comp.BufferedAdvancedChips == 1, "pop 2 AdvancedChips");
            comp.LoadPersistedState(null, null, 0f, 0, 4, 50f, SupercomputerStallReason.None, 7);
            AssertTrue(comp.BufferedBoards == 4 && comp.BufferedAdvancedChips == 7, "persisted dual-chip buffers restored");

            // 5. Constant power demand: 0W when off/unplaced, standby when idle, constant activePowerW when researching any tier
            AssertNear(comp.ComputeDemandPowerW(false, true, scCfg.ActivePowerW, scCfg.StandbyPowerW), 0f, 0.001f, "unplaced -> 0W");
            AssertNear(comp.ComputeDemandPowerW(true, false, scCfg.ActivePowerW, scCfg.StandbyPowerW), 0f, 0.001f, "switch off -> 0W");
            AssertNear(comp.ComputeDemandPowerW(true, true, scCfg.ActivePowerW, scCfg.StandbyPowerW), 40f, 0.001f, "idle -> standby 40W");
            state.Unlock("tech_logistics");
            state.Unlock("tech_biofuel_factory");
            AssertTrue(comp.TryStartResearch("tech_high_power", state), "start T3 tech_high_power");
            AssertNear(comp.ComputeDemandPowerW(true, true, scCfg.ActivePowerW, scCfg.StandbyPowerW), 320f, 0.001f, "T3 research -> constant 320W");
            comp.CancelResearch();
            state.Unlock("tech_high_power");
            AssertTrue(comp.TryStartResearch("tech_radar", state), "start T4 tech_radar");
            AssertNear(comp.ComputeDemandPowerW(true, true, scCfg.ActivePowerW, scCfg.StandbyPowerW), 320f, 0.001f, "T4 research -> same constant 320W");

            // 6. Auto-layout collision check, panning (up/down/left/right) & hit-test round-trip for every node
            AssertTrue(SupercomputerLogic.GetMaxPanX() > 0 && SupercomputerLogic.GetMaxPanY() > 0,
                "tech tree supports both horizontal and vertical panning");
            HashSet<string> occupiedCells = new HashSet<string>(StringComparer.Ordinal);
            int col2Count = 0;
            for (int i = 0; i < nodes.Length; i++)
            {
                AssertTrue(nodes[i].Column >= 0 && nodes[i].Row >= 0, "auto-layout assigns non-negative (col,row) to " + nodes[i].Id);
                AssertTrue(occupiedCells.Add(nodes[i].Column + "," + nodes[i].Row),
                    "auto-layout has no overlapping (col,row) for " + nodes[i].Id);
                if (nodes[i].Column == 2) col2Count++;
                comp.SetPan(0, 0);
                comp.EnsureNodeVisible(nodes[i].Id);
                int rx, ry, rw, rh;
                SupercomputerLogic.GetNodeScreenRect(nodes[i], comp.PanX, comp.PanY, out rx, out ry, out rw, out rh);
                AssertTrue(rx >= 0 && rx + rw <= SupercomputerLogic.MainScreenW && ry >= 0 && ry + rh <= SupercomputerLogic.ViewportTopY,
                    "node becomes fully visible inside viewport after pan: " + nodes[i].Id);
                float normX = (rx + rw * 0.5f) / SupercomputerLogic.MainScreenW;
                float normY = (ry + rh * 0.5f) / SupercomputerLogic.MainScreenH;
                TechNodeDefinition hit;
                AssertTrue(SupercomputerLogic.TryHitTestNode(normX, normY, comp.PanX, comp.PanY, out hit) && hit.Id == nodes[i].Id,
                    "screen hit-test hits panned node " + nodes[i].Id);
            }
            // Verify pan clamping & header click rejection
            comp.SetPan(0, 0);
            AssertTrue(comp.PanBy(SupercomputerLogic.PanStepX, SupercomputerLogic.PanStepY), "pan right & down works");
            AssertTrue(comp.PanX > 0 && comp.PanY > 0, "pan offsets positive after pan right/down");
            AssertTrue(comp.PanBy(-9999, -9999) && comp.PanX == 0 && comp.PanY == 0, "pan clamps cleanly to 0,0");
            TechNodeDefinition headerHit;
            AssertFalse(SupercomputerLogic.TryHitTestNode(0.15f, 0.95f, 0, 128, out headerHit), "clicks inside top header/tier bar rejected");
            AssertTrue(col2Count == 1, "T2.5 column contains only tech_advanced_chip");
            TechNodeDefinition ejectionNode, solarNode, droneNode;
            AssertTrue(TechTreeCatalog.TryGetNode("tech_ejection", out ejectionNode) && ejectionNode.Tier == 2 && ejectionNode.Column == 1 && !ejectionNode.RequiresAdvancedChip && !ejectionNode.RequiresWaterCooling,
                "tech_ejection moved to T2 (column 1, basic circuit board, no water)");
            AssertTrue(TechTreeCatalog.TryGetNode("tech_solar_power", out solarNode) && solarNode.Tier == 2 && solarNode.Column == 1,
                "tech_solar_power moved to T2 (column 1)");
            AssertTrue(TechTreeCatalog.TryGetNode("tech_drone_trading", out droneNode) && droneNode.Tier == 2 && droneNode.Column == 1,
                "tech_drone_trading moved to T2 (column 1)");

            // 7. Supercomputer water pipe inlet geometry
            AssertTrue(WaterInletGeometry.IsPipeAtSupercomputerInlet(0.75f, 0.14f, -2.25f),
                "pipe at supercomputer rear inlet (+0.75, 0.14, -2.25) accepted");
            AssertFalse(WaterInletGeometry.IsPipeAtSupercomputerInlet(-0.75f, 0.14f, 1.50f),
                "pipe at front rejected");
            AssertNear(scCfg.StandbyPowerW, 40f, 0.001f, "supercomputer.standbyPowerW == 40");
            AssertNear(scCfg.WaterCapacity, 240f, 0.001f, "supercomputer.waterCapacity == 240");
            AssertTrue(scCfg.MaxBoardBuffer == 64, "supercomputer.maxBoardBuffer == 64");

            // Verify items.json initial lock states
            ItemConfigEntry cableCfg = GameConfigStore.GetItemConfig("IR_Placeable_PowerCable");
            ItemConfigEntry connCfg = GameConfigStore.GetItemConfig("IR_CableConnector");
            ItemConfigEntry compCfg = GameConfigStore.GetItemConfig("IR_Placeable_Supercomputer");
            ItemConfigEntry genCfg = GameConfigStore.GetItemConfig("IR_Placeable_PrototypeGenerator");
            ItemConfigEntry cannonCfg = GameConfigStore.GetItemConfig("IR_Placeable_CationCannon");
            ItemConfigEntry advChipCfg = GameConfigStore.GetItemConfig("IR_Item_AdvancedChip");
            AssertTrue(cableCfg != null && cableCfg.Crafting != null && cableCfg.Crafting.LearnedFromBeginning, "PowerCable learnedFromBeginning == true");
            AssertTrue(connCfg != null && connCfg.Crafting != null && connCfg.Crafting.LearnedFromBeginning, "CableConnector learnedFromBeginning == true");
            AssertTrue(compCfg != null && compCfg.Crafting != null && compCfg.Crafting.LearnedFromBeginning, "Supercomputer learnedFromBeginning == true");
            AssertTrue(genCfg != null && genCfg.Crafting != null && !genCfg.Crafting.LearnedFromBeginning && !genCfg.Crafting.Learned, "PrototypeGenerator initially locked");
            AssertTrue(cannonCfg != null && cannonCfg.Crafting != null && !cannonCfg.Crafting.LearnedFromBeginning && !cannonCfg.Crafting.Learned, "CationCannon initially locked");
            AssertTrue(advChipCfg != null && advChipCfg.Crafting != null && !advChipCfg.Crafting.LearnedFromBeginning && !advChipCfg.Crafting.Learned, "AdvancedChip initially locked");
        }

        private static void TestPowerExpansionWindTurbine()
        {
            LoadRealConfigForTests();
            WindTurbineConfig cfg = GameConfigStore.GetWindTurbineConfig();
            AssertTrue(cfg != null, "machines.json -> windTurbine config loaded");
            AssertNear(cfg.BaseOutputW, 90f, 0.01f, "windTurbine.baseOutputW == 90");
            AssertNear(cfg.MinOutputW, 65f, 0.01f, "windTurbine.minOutputW == 65");
            AssertNear(cfg.MaxOutputW, 150f, 0.01f, "windTurbine.maxOutputW == 150");

            // Unplaced, disabled, or tripped -> 0W
            AssertNear(WindTurbineLogic.ComputeOutputW(false, true, false, 0f, 0f, 0f, cfg), 0f, 0.001f, "unplaced wind turbine -> 0W");
            AssertNear(WindTurbineLogic.ComputeOutputW(true, false, false, 3f, 2f, 0f, cfg), 0f, 0.001f, "disabled wind turbine -> 0W");
            AssertNear(WindTurbineLogic.ComputeOutputW(true, true, true, 3f, 2f, 0f, cfg), 0f, 0.001f, "tripped wind turbine -> 0W");

            // Deck level, stationary, neutral gust (sin(0)=0) -> baseOutputW (90W)
            float baseW = WindTurbineLogic.ComputeOutputW(true, true, false, 0f, 0f, 0f, cfg);
            AssertNear(baseW, 90f, 0.01f, "deck level stationary neutral gust == 90W");

            // Higher altitude increases output smoothly up to heightBonusMaxW
            float midHeightW = WindTurbineLogic.ComputeOutputW(true, true, false, 3f, 0f, 0f, cfg);
            float maxHeightW = WindTurbineLogic.ComputeOutputW(true, true, false, 12f, 0f, 0f, cfg);
            AssertTrue(midHeightW > baseW, "3m height produces more than deck level");
            AssertNear(maxHeightW, 90f + 35f, 0.01f, "height bonus caps at heightBonusMaxW (125W)");

            // Raft speed adds bonus up to maxSpeedBonusW
            float movingW = WindTurbineLogic.ComputeOutputW(true, true, false, 0f, 2.0f, 0f, cfg);
            AssertNear(movingW, 90f + 16f, 0.01f, "2 m/s raft speed adds 16W");
            float clampedMaxW = WindTurbineLogic.ComputeOutputW(true, true, false, 10f, 10f, cfg.GustPeriodSeconds * 0.25f, cfg);
            AssertNear(clampedMaxW, cfg.MaxOutputW, 0.01f, "output clamps to maxOutputW (150W)");

            // Gust oscillation stays within [minOutputW, maxOutputW]
            float troughW = WindTurbineLogic.ComputeOutputW(true, true, false, 0f, 0f, cfg.GustPeriodSeconds * 0.75f, cfg);
            AssertTrue(troughW >= cfg.MinOutputW && troughW < baseW, "gust trough stays above minOutputW and below base");

            // Blade spin speed scales with output
            AssertNear(WindTurbineLogic.ComputeBladeDegPerSec(0f, cfg), 0f, 0.001f, "0W -> 0 deg/s spin");
            AssertTrue(WindTurbineLogic.ComputeBladeDegPerSec(150f, cfg) > WindTurbineLogic.ComputeBladeDegPerSec(90f, cfg), "higher output spins faster");
        }

        private static void TestPowerExpansionSolarPanel()
        {
            LoadRealConfigForTests();
            SolarPanelConfig cfg = GameConfigStore.GetSolarPanelConfig();
            AssertTrue(cfg != null, "machines.json -> solarPanel config loaded");
            AssertNear(cfg.PeakOutputW, 180f, 0.01f, "solarPanel.peakOutputW == 180");
            AssertNear(cfg.SunriseHour, 5.5f, 0.01f, "solarPanel.sunriseHour == 5.5");
            AssertNear(cfg.SunsetHour, 19.5f, 0.01f, "solarPanel.sunsetHour == 19.5");

            // Night hours strictly 0W
            AssertNear(SolarPanelLogic.ComputeOutputW(true, true, false, 0.0f, cfg), 0f, 0.001f, "midnight 00:00 -> 0W");
            AssertNear(SolarPanelLogic.ComputeOutputW(true, true, false, 5.5f, cfg), 0f, 0.001f, "exact sunrise 05:30 -> 0W");
            AssertNear(SolarPanelLogic.ComputeOutputW(true, true, false, 19.5f, cfg), 0f, 0.001f, "exact sunset 19:30 -> 0W");
            AssertNear(SolarPanelLogic.ComputeOutputW(true, true, false, 23.0f, cfg), 0f, 0.001f, "night 23:00 -> 0W");

            // Solar noon (12:30) reaches full peakOutputW
            float noonW = SolarPanelLogic.ComputeOutputW(true, true, false, 12.5f, cfg);
            AssertNear(noonW, 180f, 0.01f, "solar noon 12:30 -> 180W peak");

            // Symmetry: morning 09:00 == afternoon 16:00 (both 3.5h from noon)
            float morningW = SolarPanelLogic.ComputeOutputW(true, true, false, 9.0f, cfg);
            float afternoonW = SolarPanelLogic.ComputeOutputW(true, true, false, 16.0f, cfg);
            AssertNear(morningW, afternoonW, 0.01f, "symmetric daylight curve morning == afternoon");
            AssertTrue(morningW > 80f && morningW < 180f, "mid-morning output between 80W and 180W");

            // Disabled, unplaced, or tripped -> 0W even at noon
            AssertNear(SolarPanelLogic.ComputeOutputW(true, false, false, 12.5f, cfg), 0f, 0.001f, "disabled solar panel -> 0W");
            AssertNear(SolarPanelLogic.ComputeOutputW(false, true, false, 12.5f, cfg), 0f, 0.001f, "unplaced solar panel -> 0W");
            AssertNear(SolarPanelLogic.ComputeOutputW(true, true, true, 12.5f, cfg), 0f, 0.001f, "tripped solar panel -> 0W");

            // Wrap-around hour normalization (e.g. 36.5h == 12.5h)
            AssertNear(SolarPanelLogic.ComputeOutputW(true, true, false, 36.5f, cfg), 180f, 0.01f, "hour wraps mod 24");

            // Dual-axis sun tracking geometry: overhead -> 0 deg pitch, 45 deg front -> yaw=0 pitch=45, east low -> yaw=90 pitch clamped to 48
            float yaw, pitch;
            SolarPanelLogic.ComputeSunTrackAngles(0f, 1f, 0f, true, out yaw, out pitch);
            AssertNear(pitch, 0f, 0.01f, "overhead sun -> flat 0 deg pitch");

            SolarPanelLogic.ComputeSunTrackAngles(0f, 0.7071f, 0.7071f, true, out yaw, out pitch);
            AssertNear(yaw, 0f, 0.1f, "front sun -> 0 deg yaw");
            AssertNear(pitch, 45f, 0.2f, "45 deg front sun -> 45 deg pitch");

            SolarPanelLogic.ComputeSunTrackAngles(0.95f, 0.25f, 0f, true, out yaw, out pitch);
            AssertNear(yaw, 90f, 0.1f, "east sun -> +90 deg yaw");
            AssertNear(pitch, SolarPanelLogic.MaxTrackerPitchDeg, 0.01f, "low sun pitch clamps to 48 deg clearance limit");

            // Inactive / night sun -> stow flat (0, 0)
            SolarPanelLogic.ComputeSunTrackAngles(0.7f, 0.7f, 0f, false, out yaw, out pitch);
            AssertNear(yaw, 0f, 0.01f, "inactive tracker stows yaw to 0");
            AssertNear(pitch, 0f, 0.01f, "inactive tracker stows pitch to 0");

            float fx, fy, fz;
            SolarPanelLogic.ComputeFallbackSunDirection(12.5f, cfg.SunriseHour, cfg.SunsetHour, out fx, out fy, out fz);
            AssertTrue(fy > 0.85f, "fallback solar noon sun is high");
            SolarPanelLogic.ComputeFallbackSunDirection(2.0f, cfg.SunriseHour, cfg.SunsetHour, out fx, out fy, out fz);
            AssertTrue(fy < 0f, "fallback night sun is below horizon");
        }

        private static void TestPowerExpansionBiofuelTurbine()
        {
            LoadRealConfigForTests();
            BiofuelTurbineConfig cfg = GameConfigStore.GetBiofuelTurbineConfig();
            AssertTrue(cfg != null, "machines.json -> biofuelTurbine config loaded");
            AssertNear(cfg.BaseOutputW, 600f, 0.01f, "biofuelTurbine.baseOutputW == 600");
            AssertNear(cfg.MaxFuelUnits, 600f, 0.01f, "biofuelTurbine.maxFuelUnits == 600");
            AssertNear(cfg.FuelPerBiofuelItem, 100f, 0.01f, "biofuelTurbine.fuelPerBiofuelItem == 100");
            AssertTrue(string.Equals(cfg.FuelItemName, "BioFuel", StringComparison.OrdinalIgnoreCase), "fuelItemName == BioFuel");

            BiofuelTurbineLogic logic = new BiofuelTurbineLogic();
            AssertFalse(logic.IsRunning(true, cfg), "starts empty and not running");
            AssertNear(logic.ComputeRatedOutputW(true, cfg), 0f, 0.001f, "empty turbine outputs 0W");

            // Refuel 2 BioFuel items -> 200 units
            AssertTrue(logic.TryAddFuel(cfg.FuelPerBiofuelItem, cfg) > 99f, "add 1st BioFuel (+100)");
            AssertTrue(logic.TryAddFuel(cfg.FuelPerBiofuelItem, cfg) > 99f, "add 2nd BioFuel (+100)");
            AssertNear(logic.FuelUnits, 200f, 0.01f, "200 fuel units stored");
            AssertTrue(logic.IsRunning(true, cfg), "running with fuel at default gear 1");
            AssertNear(logic.ComputeRatedOutputW(true, cfg), 600f, 0.01f, "gear 1 -> 600W");

            // Gear cycling: 1 -> 2 (1200W) -> 3 (1800W) -> 0 (standby 0W)
            AssertTrue(logic.CycleGear(cfg) == 2, "cycle to gear 2");
            AssertNear(logic.ComputeRatedOutputW(true, cfg), 1200f, 0.01f, "gear 2 -> 1200W");
            AssertTrue(logic.CycleGear(cfg) == 3, "cycle to gear 3");
            AssertNear(logic.ComputeRatedOutputW(true, cfg), 1800f, 0.01f, "gear 3 -> 1800W");
            AssertTrue(logic.CycleGear(cfg) == 0, "cycle to gear 0 (standby)");
            AssertFalse(logic.IsRunning(true, cfg), "gear 0 is standby");
            AssertNear(logic.ComputeRatedOutputW(true, cfg), 0f, 0.001f, "gear 0 -> 0W");

            // Fuel burn rate scales with gear and grid load ratio
            logic.RestoreState(logic.FuelUnits, 3, cfg);
            float fullBurn = logic.ComputeBurnRateUnitsPerSec(true, true, 1.0f, false, cfg);
            float idleBurn = logic.ComputeBurnRateUnitsPerSec(true, true, 0.0f, false, cfg);
            float trippedBurn = logic.ComputeBurnRateUnitsPerSec(true, true, 1.0f, true, cfg);
            AssertNear(fullBurn, 3.0f, 0.01f, "gear 3 at 100% load burns 3.0 units/s");
            AssertNear(idleBurn, 3.0f * 0.15f, 0.01f, "gear 3 at 0% load burns idleBurnFraction (0.45 units/s)");
            AssertNear(trippedBurn, 0f, 0.001f, "tripped grid burns 0 fuel");

            // StepFuelBurn drains fuel cleanly
            bool ranOut = logic.StepFuelBurn(10f, true, true, 1.0f, false, cfg);
            AssertFalse(ranOut, "still has fuel after 10s burn");
            AssertNear(logic.FuelUnits, 170f, 0.01f, "170 units remain after 30 units burned");

            // Fluid pipe intake caps at MaxFuelUnits
            float added = logic.TryAddFuel(1000f, cfg);
            AssertNear(added, 430f, 0.01f, "fluid top-up clamped to remaining capacity (430)");
            AssertNear(logic.FuelUnits, 600f, 0.01f, "tank full at 600 units");
            AssertNear(logic.GetFuelRatio(cfg), 1.0f, 0.001f, "fuel ratio == 1.0 when full");

            // 5x3 real-scale rear-center fuel pipe flange (0, 0.14, -2.25) & adjacent pipe tile (0, 0.14, -3.00)
            AssertTrue(BiofuelTurbineLogic.IsPipeAtBiofuelInlet(0f, 0.14f, -2.25f), "5x3 rear flange (-Z=-2.25) accepted");
            AssertTrue(BiofuelTurbineLogic.IsPipeAtBiofuelInlet(0f, 0.14f, -3.00f), "5x3 adjacent pipe tile (-Z=-3.00) accepted");
            AssertFalse(BiofuelTurbineLogic.IsPipeAtBiofuelInlet(0f, 0.14f, 2.25f), "front (+Z) rejected");
            AssertFalse(BiofuelTurbineLogic.IsPipeAtBiofuelInlet(1.50f, 0.14f, -3.00f), "off-center X rejected");

            // Vanilla fuel pipe / fuel tank strict allow-list checks (distinct from water pipes/tanks)
            AssertTrue(WaterPipeNetworkSolver.IsVanillaFuelPipeItemName("Placeable_Pipe_Fuel"), "Placeable_Pipe_Fuel recognized");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaFuelPipeItemName("Placeable_Pipe_Water"), "Placeable_Pipe_Water rejected by fuel allow-list");
            AssertTrue(WaterPipeNetworkSolver.IsVanillaFuelTankItemName("Placeable_FuelTank"), "Placeable_FuelTank recognized");
            AssertFalse(WaterPipeNetworkSolver.IsVanillaFuelTankItemName("Placeable_WaterTank"), "Placeable_WaterTank rejected by fuel allow-list");
        }

        private static void TestWaterLoopIndustrialDesalinator()
        {
            LoadRealConfigForTests();
            IndustrialDesalinatorConfig cfg = GameConfigStore.GetIndustrialDesalinatorConfig();
            AssertTrue(cfg != null, "machines.json -> industrialDesalinator config loaded");
            AssertNear(cfg.ActivePowerW, 180f, 0.01f, "industrialDesalinator.activePowerW == 180");
            AssertNear(cfg.StandbyPowerW, 15f, 0.01f, "industrialDesalinator.standbyPowerW == 15");
            AssertNear(cfg.FreshWaterCapacity, 120f, 0.01f, "industrialDesalinator.freshWaterCapacity == 120");
            AssertNear(cfg.SeawaterBufferCapacity, 60f, 0.01f, "industrialDesalinator.seawaterBufferCapacity == 60");
            AssertNear(cfg.ProductionRatePerSec, 12f, 0.01f, "industrialDesalinator.productionRatePerSec == 12");
            AssertNear(cfg.SeawaterMaxDeckY, 0.65f, 0.01f, "industrialDesalinator.seawaterMaxDeckY == 0.65");

            // Power demand: off -> 0W, active -> 180W, standby -> 15W
            AssertNear(IndustrialDesalinatorLogic.ComputeDemandPowerW(false, true, cfg.ActivePowerW, cfg.StandbyPowerW), 0f, 0.001f, "switch off -> 0W");
            AssertNear(IndustrialDesalinatorLogic.ComputeDemandPowerW(true, true, cfg.ActivePowerW, cfg.StandbyPowerW), 180f, 0.001f, "producing -> 180W");
            AssertNear(IndustrialDesalinatorLogic.ComputeDemandPowerW(true, false, cfg.ActivePowerW, cfg.StandbyPowerW), 15f, 0.001f, "standby -> 15W");

            FluidTankLogic freshTank = new FluidTankLogic(FluidRequirementKind.FreshWater, cfg.FreshWaterCapacity);
            FluidTankLogic seaTank = new FluidTankLogic(FluidRequirementKind.AnyWater, cfg.SeawaterBufferCapacity);

            // Ocean access mode: produces 12/s without consuming manual seawater buffer
            bool producing;
            float produced = IndustrialDesalinatorLogic.StepProduction(
                freshTank, seaTank, true, true, false, true, cfg.ProductionRatePerSec, 5f, out producing);
            AssertTrue(producing, "ocean access step produces actively");
            AssertNear(produced, 60f, 0.01f, "5s at 12/s -> 60 freshwater");
            AssertNear(freshTank.CurrentAmount, 60f, 0.01f, "freshTank now 60/120");
            AssertNear(seaTank.CurrentAmount, 0f, 0.01f, "ocean access does not touch seaTank");

            // Power outage or tripped grid halts production
            float outageProd = IndustrialDesalinatorLogic.StepProduction(
                freshTank, seaTank, true, false, false, true, cfg.ProductionRatePerSec, 2f, out producing);
            AssertFalse(producing, "unpowered does not produce");
            AssertNear(outageProd, 0f, 0.001f, "unpowered produced 0");

            float trippedProd = IndustrialDesalinatorLogic.StepProduction(
                freshTank, seaTank, true, true, true, true, cfg.ProductionRatePerSec, 2f, out producing);
            AssertFalse(producing, "tripped grid does not produce");
            AssertNear(trippedProd, 0f, 0.001f, "tripped produced 0");

            // Upper deck (no ocean access): empty seaTank cannot produce
            float dryProd = IndustrialDesalinatorLogic.StepProduction(
                freshTank, seaTank, true, true, false, false, cfg.ProductionRatePerSec, 2f, out producing);
            AssertFalse(producing, "no ocean and empty seaTank -> standby");
            AssertNear(dryProd, 0f, 0.001f, "no seawater produced 0");

            // Pouring 18 units of seawater converts 1:1 into freshwater
            seaTank.TryAdd(FluidKind.SaltWater, 18f);
            float manualProd = IndustrialDesalinatorLogic.StepProduction(
                freshTank, seaTank, true, true, false, false, cfg.ProductionRatePerSec, 2f, out producing);
            AssertTrue(producing, "manual seawater converts actively");
            AssertNear(manualProd, 18f, 0.01f, "capped by available 18 seawater (want 24)");
            AssertNear(seaTank.CurrentAmount, 0f, 0.01f, "manual seawater fully consumed");
            AssertNear(freshTank.CurrentAmount, 78f, 0.01f, "freshTank now 78/120");

            // Filling to capacity transitions cleanly to standby
            float fillProd = IndustrialDesalinatorLogic.StepProduction(
                freshTank, seaTank, true, true, false, true, cfg.ProductionRatePerSec, 10f, out producing);
            AssertTrue(producing, "final top-up produces remaining 42");
            AssertNear(fillProd, 42f, 0.01f, "clamped to remaining space 42");
            AssertTrue(freshTank.IsFull, "freshTank full at 120");

            float fullProd = IndustrialDesalinatorLogic.StepProduction(
                freshTank, seaTank, true, true, false, true, cfg.ProductionRatePerSec, 2f, out producing);
            AssertFalse(producing, "full tank switches to standby");
            AssertNear(fullProd, 0f, 0.001f, "full tank produces 0");

            // Outlet geometry (2x2 even footprint): rear-right -Z flange at (+0.75, 0.14, -1.50) -> connects to pipe tile (+0.75, 0.14, -2.25)
            AssertTrue(IndustrialDesalinatorLogic.IsPipeAtDesalinatorOutlet(0.75f, 0.14f, -2.25f), "2x2 pipe at rear-right -Z tile (+0.75, -2.25) connects");
            AssertFalse(IndustrialDesalinatorLogic.IsPipeAtDesalinatorOutlet(-0.75f, 0.14f, -2.25f), "rear-left -Z tile (-0.75, -2.25) rejects pipe");
            AssertFalse(IndustrialDesalinatorLogic.IsPipeAtDesalinatorOutlet(0.75f, 0.14f, 2.25f), "front +Z power side rejects pipe");
            AssertFalse(IndustrialDesalinatorLogic.IsPipeAtDesalinatorOutlet(0f, 0.14f, -1.50f), "legacy 1x1 center tile rejects pipe");
        }

        private static void TestWaterLoopIndustrialWaterTankAndPipePriority()
        {
            LoadRealConfigForTests();
            IndustrialWaterTankConfig cfg = GameConfigStore.GetIndustrialWaterTankConfig();
            AssertTrue(cfg != null, "machines.json -> industrialWaterTank config loaded");
            AssertNear(cfg.FreshWaterCapacity, 1200f, 0.01f, "industrialWaterTank.freshWaterCapacity == 1200");
            AssertNear(cfg.MaxPipeTransferRatePerSec, 40f, 0.01f, "industrialWaterTank.maxPipeTransferRatePerSec == 40");

            // Dual-port geometry: both -Z and +Z pipe tile centers at (0, 0.14, ±1.50) connect
            AssertTrue(IndustrialWaterTankLogic.IsPipeAtNegZPort(0f, 0.14f, -1.50f), "WaterTank -Z port connects");
            AssertTrue(IndustrialWaterTankLogic.IsPipeAtPosZPort(0f, 0.14f, 1.50f), "WaterTank +Z port connects");
            AssertFalse(IndustrialWaterTankLogic.IsPipeAtNegZPort(1.50f, 0.14f, 0f), "WaterTank +X side rejects pipe");
            AssertFalse(IndustrialWaterTankLogic.IsPipeAtPosZPort(-1.50f, 0.14f, 0f), "WaterTank -X side rejects pipe");

            // Tank-to-tank equalization: deadband (2%) prevents oscillation; 50% convergence step
            float eqStep = IndustrialWaterTankLogic.ComputeEqualizationTransfer(1000f, 1200f, 200f, 1200f, 40f);
            AssertNear(eqStep, 40f, 0.01f, "large imbalance clamped to maxStepTransfer (40)");

            float smallGapStep = IndustrialWaterTankLogic.ComputeEqualizationTransfer(620f, 1200f, 580f, 1200f, 40f);
            AssertNear(smallGapStep, 10f, 0.01f, "target=600, delta=20, 50% convergence step=10");

            float deadbandStep = IndustrialWaterTankLogic.ComputeEqualizationTransfer(610f, 1200f, 600f, 1200f, 40f);
            AssertNear(deadbandStep, 0f, 0.001f, "ratio diff 0.83% <= 2% deadband -> 0 transfer");

            float reverseStep = IndustrialWaterTankLogic.ComputeEqualizationTransfer(400f, 1200f, 800f, 1200f, 40f);
            AssertNear(reverseStep, 0f, 0.001f, "lower-fill src never pushes to higher-fill dst");

            // Multi-hop pipe network priority: Producer (Desalinator) sorted BEFORE Buffer (WaterTank)
            // even when WaterTank is physically closer to the consumer!
            List<WaterPipeNode> pipes = new List<WaterPipeNode>();
            pipes.Add(new WaterPipeNode(1, new GridVec3(0f, 0f, 1.5f)));
            pipes.Add(new WaterPipeNode(2, new GridVec3(0f, 0f, 3.0f)));
            pipes.Add(new WaterPipeNode(3, new GridVec3(0f, 0f, 4.5f)));

            // Consumer at (0,0,0) facing +Z -> connects to pipe 1 at (0,0,1.5)
            MachineWaterInletSpec consumerInlet = new MachineWaterInletSpec(new GridVec3(0f, 0f, 0f), 0, 1);

            List<WaterSourcePort> sources = new List<WaterSourcePort>();
            // Closer Buffer at (1.5, 0, 1.5) facing -X -> connects to pipe 1 (distance 0)
            sources.Add(new WaterSourcePort(200, new GridVec3(1.5f, 0f, 1.5f), -1, 0, FluidSourceRole.Buffer));
            // Farther Producer at (0, 0, 6.0) facing -Z -> connects to pipe 3 (distance 2)
            sources.Add(new WaterSourcePort(100, new GridVec3(0f, 0f, 6.0f), 0, -1, FluidSourceRole.Producer));

            WaterPipeTopologyResult topo = WaterPipeNetworkSolver.SolveInlet(
                consumerInlet, pipes, sources, null, null, null);
            List<int> ordered = topo.ReachableSourceIds;
            AssertTrue(topo.IsPipeConnected, "consumer inlet connected to pipe network");
            AssertTrue(ordered.Count == 2, "both Producer and Buffer are reachable");
            AssertTrue(ordered[0] == 100, "Producer (100) is prioritized ahead of closer Buffer (200)");
            AssertTrue(ordered[1] == 200, "Buffer (200) serves as backup when Producer is depleted/offline");

            // Power-outage continuity simulation: Desalinator offline (0 water), Buffer tank (1200) continues supplying
            FluidTankLogic desalTank = new FluidTankLogic(FluidRequirementKind.FreshWater, 120f);
            FluidTankLogic bufferTank = new FluidTankLogic(FluidRequirementKind.FreshWater, 1200f);
            bufferTank.TryAdd(FluidKind.FreshWater, 500f);

            float drawn = 0f;
            float consumerNeed = 15f;
            for (int i = 0; i < ordered.Count && drawn < consumerNeed; i++)
            {
                FluidTankLogic srcTank = ordered[i] == 100 ? desalTank : bufferTank;
                float want = consumerNeed - drawn;
                if (srcTank.CurrentAmount > 0.001f)
                {
                    float take = want < srcTank.CurrentAmount ? want : srcTank.CurrentAmount;
                    if (srcTank.TryConsume(take))
                    {
                        drawn += take;
                    }
                }
            }
            AssertNear(drawn, 15f, 0.01f, "consumer seamlessly draws 15 freshwater from Buffer when Producer is empty");
            AssertNear(bufferTank.CurrentAmount, 485f, 0.01f, "Buffer tank depleted cleanly from 500 to 485");

            // Dual-zone interaction regression checks:
            // Partially filled canteen (can both pour and take) must TAKE at the spout so it can fill completely!
            AssertTrue(
                IndustrialWaterTankLogic.ResolveZoneAction(WaterTankInteractZoneMode.TakeOnly, true, true) == WaterTankInteractAction.Take,
                "TakeOnly spout allows continuing to fill partially-filled canteen");
            AssertTrue(
                IndustrialWaterTankLogic.ResolveZoneAction(WaterTankInteractZoneMode.PourOnly, true, true) == WaterTankInteractAction.Pour,
                "PourOnly tank body pours partially-filled canteen");
            // Empty canteen
            AssertTrue(
                IndustrialWaterTankLogic.ResolveZoneAction(WaterTankInteractZoneMode.TakeOnly, false, true) == WaterTankInteractAction.Take,
                "TakeOnly spout fills empty canteen");
            AssertTrue(
                IndustrialWaterTankLogic.ResolveZoneAction(WaterTankInteractZoneMode.PourOnly, false, true) == WaterTankInteractAction.None,
                "PourOnly tank body hides prompt for empty canteen");
            // Full canteen
            AssertTrue(
                IndustrialWaterTankLogic.ResolveZoneAction(WaterTankInteractZoneMode.TakeOnly, true, false) == WaterTankInteractAction.None,
                "TakeOnly spout never pours back full canteen");
            AssertTrue(
                IndustrialWaterTankLogic.ResolveZoneAction(WaterTankInteractZoneMode.PourOnly, true, false) == WaterTankInteractAction.Pour,
                "PourOnly tank body pours full canteen");
            // Empty-handed
            AssertTrue(
                IndustrialWaterTankLogic.ResolveZoneAction(WaterTankInteractZoneMode.TakeOnly, false, false) == WaterTankInteractAction.None,
                "TakeOnly spout hides prompt when empty-handed");
            AssertTrue(
                IndustrialWaterTankLogic.ResolveZoneAction(WaterTankInteractZoneMode.PourOnly, false, false) == WaterTankInteractAction.None,
                "PourOnly tank body hides prompt when empty-handed");
        }

        private static void TestWaterLoopPrioritySupplyToConsumersAndVanillaBuffers()
        {
            // 0. 校验 machines.json -> waterNetwork 供水优先级配置加载与解析
            LoadRealConfigForTests();
            WaterNetworkConfig wnCfg = GameConfigStore.GetWaterNetworkConfig();
            AssertTrue(wnCfg != null, "machines.json -> waterNetwork config loaded");
            AssertNear(wnCfg.EqualizationDeadbandRatio, 0.02f, 0.0001f, "waterNetwork.equalizationDeadbandRatio == 0.02");
            AssertTrue(wnCfg.DefaultConsumerPriority == 60, "waterNetwork.defaultConsumerPriority == 60");
            AssertTrue(wnCfg.DefaultBufferPriority == 20, "waterNetwork.defaultBufferPriority == 20");
            AssertTrue(wnCfg.ResolveSinkPriority("Placeable_Sprinkler", false) == 100, "Placeable_Sprinkler priority == 100");
            AssertTrue(wnCfg.ResolveSinkPriority("placeable_sprinkler", false) == 100, "sinkPriorities lookup is case-insensitive");
            AssertTrue(wnCfg.ResolveSinkPriority("Placeable_WaterTank", true) == 20, "Placeable_WaterTank priority == 20");
            AssertTrue(wnCfg.ResolveSinkPriority("Unknown_Consumer", false) == 60, "unknown consumer falls back to defaultConsumerPriority (60)");
            AssertTrue(wnCfg.ResolveSinkPriority("Unknown_Buffer", true) == 20, "unknown buffer falls back to defaultBufferPriority (20)");

            // 1. 严格优先级排序：使用配置解析出的整型优先级（Sprinkler 100 > Standard 60 > WaterTank 20）
            //    在总预算稀缺（25单位）时，先喂满 Sprinkler，再给 Standard，Buffer 不应抢走高优先级用水
            List<WaterSinkDemand> scarceDemands = new List<WaterSinkDemand>
            {
                new WaterSinkDemand(0, wnCfg.ResolveSinkPriority("Placeable_WaterTank", true), true, 0f, 100f),
                new WaterSinkDemand(1, wnCfg.ResolveSinkPriority("Unknown_Consumer", false), false, 0f, 30f),
                new WaterSinkDemand(2, wnCfg.ResolveSinkPriority("Placeable_Sprinkler", false), false, 5f, 20f) // needs 15
            };
            List<WaterSinkAllocation> scarceAlloc = WaterPipeNetworkSolver.AllocateWaterByPriority(
                25f, scarceDemands, false, 120f, 120f, wnCfg.EqualizationDeadbandRatio);
            AssertTrue(scarceAlloc.Count == 2, "scarce budget only reaches Critical + partial Standard (Buffer gets 0)");
            AssertTrue(scarceAlloc[0].SinkIndex == 2, "CriticalConsumer (index 2) allocated first");
            AssertNear(scarceAlloc[0].Amount, 15f, 0.01f, "CriticalConsumer filled completely with 15");
            AssertTrue(scarceAlloc[1].SinkIndex == 1, "StandardConsumer (index 1) allocated second");
            AssertNear(scarceAlloc[1].Amount, 10f, 0.01f, "StandardConsumer receives remaining 10");

            // 1b. 自定义任意数值优先级覆盖（例如配置中将自定义机器设为 150 高于洒水器 100）
            List<WaterSinkDemand> customPrioDemands = new List<WaterSinkDemand>
            {
                new WaterSinkDemand(0, 100, false, 0f, 20f),
                new WaterSinkDemand(1, 150, false, 0f, 12f)
            };
            List<WaterSinkAllocation> customAlloc = WaterPipeNetworkSolver.AllocateWaterByPriority(
                15f, customPrioDemands, false, 120f, 120f, wnCfg.EqualizationDeadbandRatio);
            AssertTrue(customAlloc.Count == 2, "custom priority 150 served before 100");
            AssertTrue(customAlloc[0].SinkIndex == 1 && Math.Abs(customAlloc[0].Amount - 12f) <= 0.01f, "priority 150 filled first with 12");
            AssertTrue(customAlloc[1].SinkIndex == 0 && Math.Abs(customAlloc[1].Amount - 3f) <= 0.01f, "priority 100 gets remaining 3");

            // 2. 同优先级内按液位比从低到高（越缺水越先补）
            List<WaterSinkDemand> sameTierDemands = new List<WaterSinkDemand>
            {
                new WaterSinkDemand(10, WaterSupplyPriority.CriticalConsumer, false, 15f, 20f), // 75% full, needs 5
                new WaterSinkDemand(11, WaterSupplyPriority.CriticalConsumer, false, 2f, 20f),  // 10% full, needs 18
                new WaterSinkDemand(12, WaterSupplyPriority.CriticalConsumer, false, 10f, 20f)  // 50% full, needs 10
            };
            List<WaterSinkAllocation> sameTierAlloc = WaterPipeNetworkSolver.AllocateWaterByPriority(
                20f, sameTierDemands, false, 120f, 120f);
            AssertTrue(sameTierAlloc.Count == 2, "budget 20 covers emptiest (18) + 2 into second emptiest");
            AssertTrue(sameTierAlloc[0].SinkIndex == 11, "10%-full sprinkler (11) served first");
            AssertNear(sameTierAlloc[0].Amount, 18f, 0.01f, "sprinkler 11 filled by 18");
            AssertTrue(sameTierAlloc[1].SinkIndex == 12, "50%-full sprinkler (12) served second");
            AssertNear(sameTierAlloc[1].Amount, 2f, 0.01f, "sprinkler 12 receives remaining 2");

            // 3. Producer（淡水站）可直接满额向原版储水箱（BufferTank）推水
            List<WaterSinkDemand> producerToBuffer = new List<WaterSinkDemand>
            {
                new WaterSinkDemand(0, WaterSupplyPriority.BufferTank, true, 90f, 100f) // 90% full, needs 10
            };
            // 即使淡水站自身液位比低于原版储水箱（50/120 = 41.7% < 90%），产水机仍应直接满额推送
            List<WaterSinkAllocation> prodBufAlloc = WaterPipeNetworkSolver.AllocateWaterByPriority(
                12f, producerToBuffer, false, 50f, 120f);
            AssertTrue(prodBufAlloc.Count == 1, "Producer pushes directly to BufferTank regardless of ratio");
            AssertNear(prodBufAlloc[0].Amount, 10f, 0.01f, "BufferTank topped up by 10 to full");

            // 4. Buffer（工业储水罐）向原版洒水器直接供水，向原版储水箱采用 2% 死区 + 50% 半差均衡
            //    4a. Buffer 50% (600/1200) -> Sprinkler 0/20 (Critical) + VanillaWaterTank 49/100 (49%, within 2% deadband)
            List<WaterSinkDemand> bufDeadbandDemands = new List<WaterSinkDemand>
            {
                new WaterSinkDemand(0, WaterSupplyPriority.BufferTank, true, 49f, 100f),      // 49% (diff 1% <= 2% deadband)
                new WaterSinkDemand(1, WaterSupplyPriority.CriticalConsumer, false, 0f, 20f)  // needs 20
            };
            List<WaterSinkAllocation> bufDeadbandAlloc = WaterPipeNetworkSolver.AllocateWaterByPriority(
                40f, bufDeadbandDemands, true, 600f, 1200f);
            AssertTrue(bufDeadbandAlloc.Count == 1, "Buffer feeds CriticalConsumer directly and skips BufferTank within 2% deadband");
            AssertTrue(bufDeadbandAlloc[0].SinkIndex == 1, "CriticalConsumer served by Buffer");
            AssertNear(bufDeadbandAlloc[0].Amount, 20f, 0.01f, "CriticalConsumer receives full 20 from Buffer");

            //    4b. Buffer 80% (960/1200) -> VanillaWaterTank 20% (20/100):
            //        targetDst = (980 / 1300) * 100 = 75.3846, delta = 55.3846, 50% step = 27.6923, clamped to budget 20
            List<WaterSinkDemand> bufEqDemands = new List<WaterSinkDemand>
            {
                new WaterSinkDemand(0, WaterSupplyPriority.BufferTank, true, 20f, 100f)
            };
            List<WaterSinkAllocation> bufEqAlloc = WaterPipeNetworkSolver.AllocateWaterByPriority(
                20f, bufEqDemands, true, 960f, 1200f);
            AssertTrue(bufEqAlloc.Count == 1, "higher-fill Buffer equalizes into lower-fill VanillaWaterTank");
            AssertNear(bufEqAlloc[0].Amount, 20f, 0.01f, "equalization step clamped to budget 20");

            //    4c. Buffer 30% (360/1200) -> VanillaWaterTank 60% (60/100): lower-fill Buffer must NOT push to higher-fill Buffer
            List<WaterSinkDemand> bufReverseDemands = new List<WaterSinkDemand>
            {
                new WaterSinkDemand(0, WaterSupplyPriority.BufferTank, true, 60f, 100f)
            };
            List<WaterSinkAllocation> bufReverseAlloc = WaterPipeNetworkSolver.AllocateWaterByPriority(
                20f, bufReverseDemands, true, 360f, 1200f);
            AssertTrue(bufReverseAlloc.Count == 0, "lower-fill Buffer never pushes to higher-fill VanillaWaterTank (prevents ping-pong)");

            // 5. BFS 8-arg SolveInlet 同步发现可达原版受水目标，并过滤被遮挡或未连通目标
            List<WaterPipeNode> pipes = new List<WaterPipeNode>
            {
                new WaterPipeNode(1, new GridVec3(0f, 0f, 1.5f)),
                new WaterPipeNode(2, new GridVec3(0f, 0f, 3.0f)),
                new WaterPipeNode(3, new GridVec3(1.5f, 0f, 3.0f))
            };
            MachineWaterInletSpec outlet = new MachineWaterInletSpec(new GridVec3(0f, 0f, 0f), 0, 1);
            List<WaterSourcePort> sinkPorts = new List<WaterSourcePort>
            {
                new WaterSourcePort(501, new GridVec3(0f, 0f, 4.5f), 0, -1),   // connected to pipe 2
                new WaterSourcePort(502, new GridVec3(3.0f, 0f, 3.0f), -1, 0), // connected to pipe 3, will be occluded
                new WaterSourcePort(503, new GridVec3(4.5f, 0f, 4.5f), -1, 0)  // disconnected
            };
            WaterPipeTopologyResult topo = WaterPipeNetworkSolver.SolveInlet(
                outlet,
                pipes,
                null,
                sinkPorts,
                null,
                null,
                null,
                delegate(int pipeIdx, int sinkPortIdx) { return sinkPorts[sinkPortIdx].SourceId != 502; });
            AssertTrue(topo.IsPipeConnected, "outlet connected to pipe network");
            AssertTrue(topo.ReachableSinkIds.Count == 1 && topo.ReachableSinkIds[0] == 501,
                "BFS discovers connected unoccluded sink (501) and excludes occluded (502) & disconnected (503)");
        }

        private static void TestClientSyncedTripHonoredAndNonTrippedSuppressed()
        {
            // 1. 客机同步到房主已跳闸状态（WasTripped=true, SuppressTrip=true）时：
            //    即使当前负载 <= 发电功率，也必须保持跳闸断电且不重复触发 NewlyTripped 告警
            PowerBalanceInput syncedTrip = new PowerBalanceInput
            {
                GenerationW = 300f,
                DemandW = 100f,
                HasAnyGenerator = true,
                WasTripped = true,
                SuppressTrip = true
            };
            PowerBalanceResult r1 = PowerBalanceSolver.Solve(syncedTrip);
            AssertTrue(r1.IsTripped, "Client must honor host-synced tripped state even when demand <= supply");
            AssertFalse(r1.NewlyTripped, "Client honoring synced trip must not re-fire NewlyTripped toast");
            AssertFalse(r1.IsPowered, "Tripped subnetwork must remain unpowered");

            // 2. 客机未收到房主跳闸快照（WasTripped=false, SuppressTrip=true）时：
            //    即使本地瞬时算得过载，也不应自行锁死本地跳闸或刷屏告警
            PowerBalanceInput localOverloadOnClient = new PowerBalanceInput
            {
                GenerationW = 100f,
                DemandW = 250f,
                HasAnyGenerator = true,
                WasTripped = false,
                SuppressTrip = true
            };
            PowerBalanceResult r2 = PowerBalanceSolver.Solve(localOverloadOnClient);
            AssertFalse(r2.IsTripped, "Client with SuppressTrip=true must not latch local trip independently");
            AssertFalse(r2.NewlyTripped, "Client with SuppressTrip=true must not emit NewlyTripped");

            // 3. 房主合闸复位后（WasTripped=false, SuppressTrip=false, Demand <= Supply）：干净恢复供电
            PowerBalanceInput afterReset = new PowerBalanceInput
            {
                GenerationW = 300f,
                DemandW = 150f,
                HasAnyGenerator = true,
                WasTripped = false,
                SuppressTrip = false
            };
            PowerBalanceResult r3 = PowerBalanceSolver.Solve(afterReset);
            AssertFalse(r3.IsTripped, "Grid clears trip after breaker reset");
            AssertTrue(r3.IsPowered, "Grid restores power cleanly after breaker reset");
        }

        private static void TestTrashCompactorLogicAndConfig()
        {
            LoadRealConfigForTests();
            TrashCompactorLogic logic = new TrashCompactorLogic();
            AssertTrue(string.Equals(logic.OutputItemName, "Trashcube", StringComparison.OrdinalIgnoreCase), "outputItem is vanilla Trashcube");
            AssertTrue(logic.PointsPerCube == 150, "pointsPerCube matches vanilla 150");

            int plasticPts;
            AssertTrue(logic.TryGetItemPoints("Plastic", out plasticPts) && plasticPts == 5, "Plastic = 5 pts");
            int woolPts;
            AssertTrue(logic.TryGetItemPoints("Wool", out woolPts) && woolPts == 75, "Wool = 75 pts");
            int invalidPts;
            AssertFalse(logic.TryGetItemPoints("NonExistentItem_XYZ", out invalidPts), "unknown item rejected");

            // 2x Wool = 150 pts -> 1 Trashcube
            int inserted = logic.TryInsertItem("Wool", 2);
            AssertTrue(inserted == 2 && logic.InputPoints == 150, "2 wool inserts 150 points");
            AssertNear(logic.ComputeDemandPowerW(true, true), logic.ActivePowerW, 0.01f, "active demand when ready");
            AssertNear(logic.ComputeDemandPowerW(true, false), 0f, 0.01f, "zero demand when switch off");

            // Unpowered tick pauses without consuming
            TrashCompactorTickResult offTick = logic.Tick(20f, true, false, false);
            AssertFalse(offTick.IsWorking, "not working without power");
            AssertTrue(offTick.CubesProduced == 0 && logic.InputPoints == 150, "points preserved without power");

            // Powered half cycle then completion
            float dur = logic.CycleDurationSeconds;
            TrashCompactorTickResult mid = logic.Tick(dur * 0.5f, true, true, false);
            AssertTrue(mid.IsWorking && mid.CubesProduced == 0, "working at 50% cycle");
            TrashCompactorTickResult done = logic.Tick(dur * 0.6f, true, true, false);
            AssertTrue(done.CubesProduced == 1 && logic.OutputCubes == 1 && logic.InputPoints == 0, "1 cube produced and 150 pts consumed");
            AssertNear(logic.ComputeDemandPowerW(true, true), logic.StandbyPowerW, 0.01f, "falls back to standby when hopper empty");

            // Persist & restore
            TrashCompactorLogic restored = new TrashCompactorLogic();
            restored.LoadPersistedState(300, 3, 12.5f);
            AssertTrue(restored.InputPoints == 300 && restored.OutputCubes == 3, "persisted points & cubes restored");
            AssertNear(restored.ProgressSeconds, 12.5f, 0.01f, "persisted progress restored");
            AssertTrue(restored.TryTakeOutput(2) == 2 && restored.OutputCubes == 1, "TryTakeOutput pops requested count");
        }

        private static void TestDroneTradingStationLogicAndConfig()
        {
            LoadRealConfigForTests();
            DroneTradingStationLogic logic = new DroneTradingStationLogic();
            AssertTrue(string.Equals(logic.CurrencyItemName, "Trashcube", StringComparison.OrdinalIgnoreCase), "currency is vanilla Trashcube");
            AssertTrue(logic.MaxCurrencyBuffer == 256 && logic.MaxOutputBuffer == 256, "station storage buffers are 256");
            AssertTrue(logic.OfferCount >= 12, "offers loaded from drone_trading.json");

            AssertTrue(logic.SelectOffer("titanium_ore"), "can select titanium_ore offer");
            DroneTradeOfferConfig titOffer = logic.GetSelectedOffer();
            AssertTrue(titOffer != null && titOffer.RewardItem == "TitaniumOre" && titOffer.CostCubes == 3, "titanium offer config matches");

            // Reject non-currency items
            AssertFalse(logic.CanAcceptCurrency("Plastic", 1), "non-currency rejected");
            AssertTrue(logic.TryInsertCurrency("Trashcube", 8) == 8 && logic.CurrencyCount == 8, "inserted 8 trash cubes");

            // Must NOT auto-launch when conditions are met until player presses Start Exchange
            DroneTradingTickResult idleTick = logic.Tick(5f, true, true, false);
            AssertFalse(idleTick.LaunchedFlight || logic.IsFlightActive || logic.IsExchangeRunning, "must stay idle before player starts exchange");
            AssertTrue(logic.CurrencyCount == 8, "no trash cubes consumed before start");
            AssertNear(logic.ComputeDemandPowerW(true, true), logic.StandbyPowerW, 0.01f, "standby power before start");

            // Set quantity = 2 and start exchange -> launches batch 1 (deducts 3 cubes -> 5 left, 1 remaining)
            AssertTrue(logic.SetOrderQuantity(2) == 2 && logic.OrderQuantity == 2, "set order quantity to 2");
            AssertTrue(logic.TryStartExchange() && logic.IsExchangeRunning && logic.RemainingOrders == 2, "start exchange arms 2 orders");

            DroneTradingTickResult launch = logic.Tick(1f, true, true, false);
            AssertTrue(launch.LaunchedFlight && logic.IsFlightActive, "drone launched after player start");
            AssertTrue(logic.CurrencyCount == 5 && logic.RemainingOrders == 1, "costCubes & remaining orders deducted on launch");
            AssertNear(logic.ComputeDemandPowerW(true, true), logic.ActivePowerW, 0.01f, "active power during flight");

            // Power outage pauses flight without losing order
            float beforePause = logic.FlightElapsedSeconds;
            DroneTradingTickResult paused = logic.Tick(10f, true, false, false);
            AssertTrue(paused.Status == DroneTradingStatus.NoPower && logic.IsFlightActive, "flight pauses safely on power loss");
            AssertNear(logic.FlightElapsedSeconds, beforePause, 0.001f, "elapsed frozen during power loss");

            // Complete batch 1 -> delivers TitaniumOre; batch 2 launches on next tick -> 2 cubes left, 0 remaining
            DroneTradingTickResult delivered = logic.Tick(titOffer.FlightSeconds + 1f, true, true, false);
            AssertTrue(delivered.DeliveredCargo && delivered.DeliveredItemName == "TitaniumOre" && delivered.DeliveredCount == titOffer.RewardCount, "batch 1 cargo delivered on arrival");
            AssertTrue(logic.OutputCount == titOffer.RewardCount && logic.OutputItemName == "TitaniumOre", "output buffer populated");
            AssertTrue(logic.IsExchangeRunning && logic.RemainingOrders == 1, "exchange continues for batch 2");

            DroneTradingTickResult launch2 = logic.Tick(1f, true, true, false);
            AssertTrue(launch2.LaunchedFlight && logic.IsFlightActive && logic.RemainingOrders == 0 && logic.CurrencyCount == 2, "batch 2 launched cleanly");
            DroneTradingTickResult delivered2 = logic.Tick(titOffer.FlightSeconds + 1f, true, true, false);
            AssertTrue(delivered2.DeliveredCargo && logic.OutputCount == titOffer.RewardCount * 2, "batch 2 delivered");
            AssertFalse(logic.IsExchangeRunning, "exchange auto-stops once requested quantity is fulfilled");

            // Mismatch protection when switching offer & attempting to start while output holds TitaniumOre
            AssertTrue(logic.SelectOffer("metal_ore"), "switch to metal_ore");
            AssertFalse(logic.TryStartExchange(), "blocks start when cargo bay holds different item");
            AssertTrue(logic.LastStatus == DroneTradingStatus.OutputMismatch && !logic.IsFlightActive, "reports OutputMismatch on blocked start");

            // Drain cargo bay
            string takenName;
            int taken = logic.TryTakeOutput(20, out takenName);
            AssertTrue(taken == titOffer.RewardCount * 2 && takenName == "TitaniumOre" && logic.OutputCount == 0, "cargo bay drained cleanly");

            // Screen hit-test matches offer row, qty -/+, and start/stop button
            DroneTradeOfferConfig hitOffer;
            AssertTrue(logic.TryHitTestOffer(0.5f, 0.80f, out hitOffer) && hitOffer != null, "screen hit test hits offer row");
            DroneTradingScreenHitKind hitKind;
            AssertTrue(logic.TryHitTestScreen(0.08f, 0.28f, out hitKind, out hitOffer) && hitKind == DroneTradingScreenHitKind.QtyDec, "hits QtyDec button");
            AssertTrue(logic.TryHitTestScreen(0.66f, 0.28f, out hitKind, out hitOffer) && hitKind == DroneTradingScreenHitKind.QtyInc, "hits QtyInc button");
            AssertTrue(logic.TryHitTestScreen(0.86f, 0.28f, out hitKind, out hitOffer) && hitKind == DroneTradingScreenHitKind.StartStop, "hits StartStop button");

            // Persist & restore (including orderQuantity, isExchangeRunning, remainingOrders)
            DroneTradingStationLogic restored = new DroneTradingStationLogic();
            restored.LoadPersistedState(7, "metal_ore", true, "metal_ore", 10.5f, "MetalOre", 4, 5, true, 3);
            AssertTrue(restored.CurrencyCount == 7 && restored.IsFlightActive && restored.OutputCount == 4, "station persisted state restored");
            AssertTrue(restored.OrderQuantity == 5 && restored.IsExchangeRunning && restored.RemainingOrders == 3, "persisted order quantity & queue restored");
            AssertNear(restored.FlightElapsedSeconds, 10.5f, 0.01f, "flight elapsed restored");
        }

        private static void TestDroneTradingExternalOffersApi()
        {
            // 1. Pre-load registration (simulates external mod Awake running before Industrial Raft config load)
            GameConfigStore.ResetForTests();
            AssertTrue(
                GameConfigStore.RegisterExternalDroneTradeOffer("nwm_record_press", "NWM_Placeable_RecordPress", 1, 5, 60f, 3),
                "can register external offer before config load");
            AssertFalse(
                GameConfigStore.RegisterExternalDroneTradeOffer("", "NWM_Placeable_RecordPress", 1, 5, 60f, 3),
                "rejects empty offer id");
            AssertFalse(
                GameConfigStore.RegisterExternalDroneTradeOffer("bad_cost", "NWM_Placeable_RecordPress", 1, 0, 60f, 3),
                "rejects non-positive costCubes");

            LoadRealConfigForTests();
            DroneTradingStationLogic logic = new DroneTradingStationLogic();
            DroneTradeOfferConfig extOffer;
            AssertTrue(logic.TryGetOffer("nwm_record_press", out extOffer), "pre-registered external offer survives config load");
            AssertTrue(
                extOffer != null && extOffer.RewardItem == "NWM_Placeable_RecordPress" && extOffer.RewardCount == 1 && extOffer.CostCubes == 5 && extOffer.Tier == 3,
                "external offer fields preserved");
            AssertNear(extOffer.FlightSeconds, 60f, 0.01f, "external offer flightSeconds preserved");

            // 2. Built-in offer protection & idempotent update
            int countBefore = logic.OfferCount;
            AssertFalse(
                GameConfigStore.RegisterExternalDroneTradeOffer("metal_ore", "FakeItem", 1, 1, 10f, 1),
                "cannot overwrite built-in offer id");
            AssertTrue(
                GameConfigStore.RegisterExternalDroneTradeOffer("NWM_RECORD_PRESS", "NWM_Placeable_RecordPress", 1, 6, 65f, 3),
                "idempotent update of existing external offer succeeds");
            AssertTrue(logic.OfferCount == countBefore, "updating external offer does not duplicate");
            AssertTrue(logic.TryGetOffer("nwm_record_press", out extOffer) && extOffer.CostCubes == 6, "updated costCubes reflected live");

            // 3. Reload preserves external offers
            LoadRealConfigForTests();
            AssertTrue(logic.TryGetOffer("nwm_record_press", out extOffer) && extOffer.CostCubes == 6, "external offer survives config reload");

            // 4. End-to-end trade execution with Trashcube currency
            AssertTrue(logic.SelectOffer("nwm_record_press"), "can select external offer");
            AssertTrue(logic.TryInsertCurrency("Trashcube", 6) == 6, "can insert 6 Trashcube");
            AssertTrue(logic.TryStartExchange(), "can start exchange for external offer");
            DroneTradingTickResult launch = logic.Tick(1f, true, true, false);
            AssertTrue(launch.LaunchedFlight && logic.CurrencyCount == 0, "external offer deducts currency and launches");
            DroneTradingTickResult delivered = logic.Tick(66f, true, true, false);
            AssertTrue(
                delivered.DeliveredCargo && delivered.DeliveredItemName == "NWM_Placeable_RecordPress" && delivered.DeliveredCount == 1,
                "external offer delivers custom reward item");

            // 5. Unregister & clear never affect built-in offers
            AssertFalse(GameConfigStore.UnregisterExternalDroneTradeOffer("metal_ore"), "cannot unregister built-in offer");
            AssertTrue(logic.IndexOfOffer("metal_ore") >= 0, "built-in offer intact");
            AssertTrue(GameConfigStore.UnregisterExternalDroneTradeOffer("nwm_record_press"), "can unregister external offer");
            AssertTrue(logic.IndexOfOffer("nwm_record_press") < 0, "unregistered external offer removed from live config");
            GameConfigStore.ClearExternalDroneTradeOffers();
        }

        private static void TestAutoAssemblerLogicAndConfig()
        {
            LoadRealConfigForTests();
            AutoAssemblerConfigRoot cfg = GameConfigStore.GetAutoAssemblerConfig();
            AssertTrue(cfg != null && cfg.IsLoaded && cfg.Recipes.Count >= 9, "assembler_recipes.json loaded with >= 9 recipes");

            AutoAssemblerLogic logic = new AutoAssemblerLogic();
            logic.EnsureValidSelection();
            AssertTrue(logic.SelectRecipeById("advanced_chip"), "can select 4-ingredient advanced_chip recipe");
            AssemblerRecipeConfig rec = logic.GetSelectedRecipe();
            AssertTrue(rec != null && rec.Ingredients.Count >= 3, "advanced_chip has multi-ingredient recipe");

            // Reject unrelated items; accept all required ingredients up to MaxInputPerSlot (20)
            AssertFalse(logic.CanAcceptInput("Plank"), "unrelated item rejected for advanced_chip");
            for (int i = 0; i < rec.Ingredients.Count; i++)
            {
                AssemblerIngredientConfig ing = rec.Ingredients[i];
                AssertTrue(logic.CanAcceptInput(ing.Item), "accepts required ingredient " + ing.Item);
                int added = logic.TryInsertInput(ing.Item, ing.Count);
                AssertTrue(added == ing.Count, "inserted exact count for " + ing.Item);
            }

            // Standby vs active power & operating mode scaling
            AssertNear(logic.ComputeDemandPowerW(true, false), 0f, 0.01f, "switch off -> 0W");
            AssertNear(logic.ComputeDemandPowerW(true, true), cfg.ActivePowerW, 0.01f, "standard mode active power");
            logic.SetOperatingMode(AutoAssemblerLogic.ModeOverclock);
            AssertTrue(logic.ComputeDemandPowerW(true, true) > cfg.ActivePowerW, "overclock increases power demand");
            logic.SetOperatingMode(AutoAssemblerLogic.ModeEco);
            AssertTrue(logic.ComputeDemandPowerW(true, true) < cfg.ActivePowerW, "eco reduces power demand");
            logic.SetOperatingMode(AutoAssemblerLogic.ModeStandard);

            // Unpowered tick does not start crafting or consume ingredients
            AssertFalse(logic.Tick(5f, false), "unpowered tick returns false");
            AssertFalse(logic.IsCrafting, "not crafting while unpowered");

            // Powered tick starts crafting, consumes ingredients, then finishes
            AssertTrue(logic.Tick(rec.DurationSeconds * 0.5f, true), "starts crafting when powered");
            AssertTrue(logic.IsCrafting && logic.ProgressNormalized > 0.4f && logic.ProgressNormalized < 0.6f, "progress ~50%");
            AssertTrue(logic.Tick(rec.DurationSeconds * 0.6f, true), "completes craft");
            AssertFalse(logic.IsCrafting, "returns to idle after craft");
            AssertTrue(logic.OutputCount == rec.OutputCount && string.Equals(logic.OutputItemName, rec.OutputItem, StringComparison.OrdinalIgnoreCase), "output populated");
            AssertNear(logic.ComputeDemandPowerW(true, true), cfg.StandbyPowerW, 0.01f, "drops to standby when inputs empty");

            // Screen hit-test hits top row (v near topOfList)
            int hitIdx;
            AssertTrue(logic.TryHitTestScreen(0.5f, 0.72f, out hitIdx) && hitIdx >= 0, "screen hit test hits valid recipe row");
            AssertFalse(logic.TryHitTestScreen(0.5f, 0.05f, out hitIdx), "footer area does not hit recipe row");

            // KV state round-trip
            Dictionary<string, string> saved = new Dictionary<string, string>();
            logic.SetOperatingMode(AutoAssemblerLogic.ModeOverclock);
            logic.TryInsertInput(rec.Ingredients[0].Item, 3);
            logic.WriteState(saved);

            AutoAssemblerLogic restored = new AutoAssemblerLogic();
            restored.ApplyState(saved);
            AssertTrue(restored.SelectedRecipeId == "advanced_chip", "restored recipe id");
            AssertTrue(restored.OperatingMode == AutoAssemblerLogic.ModeOverclock, "restored operating mode");
            AssertTrue(restored.OutputCount == rec.OutputCount, "restored output count");
            AssertTrue(restored.GetInputCount(rec.Ingredients[0].Item) == 3, "restored input buffer count");
        }

        private static void TestNetExtractorLogicAndConfig()
        {
            LoadRealConfigForTests();
            NetExtractorConfig cfg = GameConfigStore.GetNetExtractorConfig();
            AssertTrue(cfg != null, "machines.json -> netExtractor loaded");
            AssertNear(cfg.ActivePowerW, 45f, 0.01f, "netExtractor activePowerW == 45");
            AssertNear(cfg.StandbyPowerW, 5f, 0.01f, "netExtractor standbyPowerW == 5");
            AssertTrue(cfg.BufferCapacity == 16 && cfg.BarrelMinFreeSlots == 6, "buffer=16, barrelMinFreeSlots=6");

            NetExtractorLogic logic = new NetExtractorLogic();

            // 1x3 rear coverage: (-1.5, 0, -1.5), (0, 0, -1.5), (+1.5, 0, -1.5) covered; front or 2nd row or +/-3.0m excluded
            AssertTrue(logic.IsCollectorInConfiguredCoverage(0f, 0f, -1.5f), "center rear net covered");
            AssertTrue(logic.IsCollectorInConfiguredCoverage(-1.5f, 0f, -1.5f), "left rear net covered");
            AssertTrue(logic.IsCollectorInConfiguredCoverage(1.5f, 0f, -1.5f), "right rear net covered");
            AssertFalse(logic.IsCollectorInConfiguredCoverage(0f, 0f, 1.5f), "front tile excluded");
            AssertFalse(logic.IsCollectorInConfiguredCoverage(0f, 0f, -3.0f), "2nd row rear excluded");
            AssertFalse(logic.IsCollectorInConfiguredCoverage(3.0f, 0f, -1.5f), "far right 2nd column excluded");

            // Barrel backpressure: allowed when freeSlots >= 6, blocked when < 6 or filter is active
            AssertTrue(logic.CanExtractBarrel(), "barrel allowed when empty (16 free >= 6)");
            for (int i = 0; i < 11; i++)
            {
                AssertTrue(logic.TryEnqueueItem(100 + i), "enqueue item " + i);
            }
            AssertTrue(logic.FreeSlots == 5, "5 free slots remaining");
            AssertFalse(logic.CanExtractBarrel(), "barrel blocked when freeSlots == 5 < 6");

            int dequeued;
            AssertTrue(logic.TryDequeueOutput(out dequeued) == 1 && dequeued == 100, "FIFO dequeue returns first item");
            AssertTrue(logic.FreeSlots == 6 && logic.CanExtractBarrel(), "barrel allowed again at exactly 6 free slots");

            // Filter blocks unknown barrels and non-matching items
            logic.SetFilter(42);
            AssertFalse(logic.CanExtractBarrel(), "barrel skipped when single-item filter active");
            AssertTrue(logic.MatchesFilter(42), "filter matches 42");
            AssertFalse(logic.MatchesFilter(43), "filter rejects 43");

            // Speed tier & power demand
            AssertTrue(logic.SpeedTier == 1, "starts at 1x speed");
            float t1 = logic.ExtractIntervalSeconds;
            AssertTrue(logic.CycleSpeedTier() == 2, "cycles to 2x speed");
            AssertTrue(logic.ExtractIntervalSeconds < t1, "2x speed has shorter interval");
            AssertNear(logic.ComputeDemandPowerW(true, true, true), 45f, 0.01f, "active power 45W");
            AssertNear(logic.ComputeDemandPowerW(true, true, false), 5f, 0.01f, "standby power 5W");
            AssertNear(logic.ComputeDemandPowerW(true, false, true), 0f, 0.01f, "switch off 0W");

            // KV round-trip
            Dictionary<string, string> saved = new Dictionary<string, string>();
            logic.WriteState(saved);
            NetExtractorLogic restored = new NetExtractorLogic();
            restored.ApplyState(saved);
            AssertTrue(restored.FilterItemIndex == 42 && restored.SpeedTier == 2, "restored filter & speed");
            AssertTrue(restored.BufferCount == logic.BufferCount && restored.PeekOutputItem() == 101, "restored FIFO buffer");
        }

        private static void TestLogisticsMetadataExclusiveStringPassthrough()
        {
            const string genePayload = "IRG2|v=2;s=fast_growth:2,drought_free:1;u=0";

            // 1. ConveyorLane preserves exclusiveString across insert, advance, compact serialization, and consume
            ConveyorLane lane = new ConveyorLane(3.0f);
            AssertTrue(lane.TryInsertAtStart(123, 0f, genePayload), "insert gene item at belt start");
            lane.Advance(5.0f);
            int peekIdx;
            string peekMeta;
            AssertTrue(lane.PeekReadyAtEnd(out peekIdx, out peekMeta) && peekIdx == 123 && peekMeta == genePayload, "peek ready returns exact gene payload");

            string serialized = lane.SerializeCompact();
            ConveyorLane restoredLane = new ConveyorLane(3.0f);
            restoredLane.DeserializeCompact(serialized);
            int consumedIdx;
            string consumedMeta;
            AssertTrue(restoredLane.TryConsumeAtEnd(out consumedIdx, out consumedMeta), "consume restored gene item");
            AssertTrue(consumedIdx == 123 && consumedMeta == genePayload, "restored belt preserves exact exclusiveString");

            // 2. DelegateItemPortHandler rejects non-empty metadata on legacy handler without metadata delegate
            DelegateItemPortHandler legacyHandler = new DelegateItemPortHandler(idx => idx == 123, (idx, cnt) => cnt, null, null);
            AssertTrue(legacyHandler.CanAccept(123, null), "legacy handler accepts plain item");
            AssertFalse(legacyHandler.CanAccept(123, genePayload), "legacy handler rejects gene item to prevent metadata loss");
            AssertTrue(legacyHandler.TryPush(123, 1, genePayload) == 0, "legacy TryPush refuses gene item");

            // 3. StorageHopperLogic StepWithMetadata transfers exclusiveString losslessly
            StorageHopperLogic hopper = new StorageHopperLogic();
            hopper.Mode = HopperTransferMode.Extract;
            int pulledFromChest = 0;
            DelegateItemPortHandler chest = new DelegateItemPortHandler(
                null, null,
                filter => pulledFromChest == 0 ? 123 : 0,
                null, null, null,
                delegate(int filter, out int oIdx, out int oCnt, out string oMeta)
                {
                    if (pulledFromChest == 0)
                    {
                        pulledFromChest++;
                        oIdx = 123;
                        oCnt = 1;
                        oMeta = genePayload;
                        return true;
                    }
                    oIdx = 0; oCnt = 0; oMeta = null;
                    return false;
                });
            string pushedMeta = null;
            int pushedItem = 0;
            bool chestMod;
            hopper.StepWithMetadata(1.0f, true, chest, (idx, meta) => { pushedItem = idx; pushedMeta = meta; return true; }, null, out chestMod);
            hopper.StepWithMetadata(1.0f, true, chest, (idx, meta) => { pushedItem = idx; pushedMeta = meta; return true; }, null, out chestMod);
            AssertTrue(pushedItem == 123 && pushedMeta == genePayload, "hopper StepWithMetadata preserves gene payload end-to-end");
        }

        private static void TestFarmFenceGeometry()
        {
            List<FarmPoint2D> poly = new List<FarmPoint2D>();
            // < 2 beacons -> invalid polygon
            AssertFalse(FarmFenceGeometry.BuildFencePolygon(null, poly), "null beacons invalid");
            AssertFalse(FarmFenceGeometry.BuildFencePolygon(new List<FarmPoint2D> { new FarmPoint2D(0f, 0f) }, poly), "1 beacon invalid");

            // 2 beacons -> AABB rectangle (4 vertices)
            AssertTrue(FarmFenceGeometry.BuildFencePolygon(new List<FarmPoint2D>
            {
                new FarmPoint2D(-3f, -2f),
                new FarmPoint2D(3f, 2f)
            }, poly), "2 beacons build AABB");
            AssertTrue(poly.Count == 4, "2 beacons produce 4-corner AABB");
            AssertTrue(FarmFenceGeometry.IsPointInsidePolygon(poly, 0f, 0f), "center inside AABB");
            AssertTrue(FarmFenceGeometry.IsPointInsidePolygon(poly, 3.25f, 0f), "within 0.40m edge margin included");
            AssertFalse(FarmFenceGeometry.IsPointInsidePolygon(poly, 5.0f, 0f), "far outside excluded");

            // 5 beacons (4 corners + 1 interior point) -> 4-vertex convex hull
            AssertTrue(FarmFenceGeometry.BuildFencePolygon(new List<FarmPoint2D>
            {
                new FarmPoint2D(0f, 0f),
                new FarmPoint2D(6f, 0f),
                new FarmPoint2D(6f, 6f),
                new FarmPoint2D(0f, 6f),
                new FarmPoint2D(3f, 3f)
            }, poly), "5 beacons build convex hull");
            AssertTrue(poly.Count == 4, "interior beacon pruned from convex hull");
            AssertTrue(FarmFenceGeometry.IsPointInsidePolygon(poly, 2f, 4f), "point inside hull");
            AssertFalse(FarmFenceGeometry.IsPointInsidePolygon(poly, -2f, 3f), "point outside hull");
        }

        private static void TestFarmBotPathfinder()
        {
            // 10x10 walkable grid with a vertical wall at x=5 (leaving gap at z=8)
            FarmGridMap grid = new FarmGridMap(0f, 0f, 7.0f, 7.0f, 0.75f);
            for (int z = 0; z < grid.Height; z++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    grid.SetWalkable(x, z, true);
                }
            }
            for (int z = 0; z < 8 && z < grid.Height; z++)
            {
                grid.SetWalkable(5, z, false);
            }

            FarmGridCell startCell = new FarmGridCell(2, 2);
            FarmGridCell goalCell = new FarmGridCell(8, 2);
            FarmPoint2D goalPt = grid.CellToCenter(goalCell.X, goalCell.Z);
            List<FarmPoint2D> path = new List<FarmPoint2D>();
            AssertTrue(FarmBotPathfinder.FindPath(grid, startCell, goalCell, path), "A* finds path around wall");
            AssertTrue(path.Count >= 2, "path has >= 2 waypoints");
            FarmPoint2D last = path[path.Count - 1];
            AssertNear(last.X, goalPt.X, 0.01f, "path ends at goal X");
            AssertNear(last.Z, goalPt.Z, 0.01f, "path ends at goal Z");

            // Approach cell around blocked cropplot cell (5, 4)
            FarmGridCell approach;
            AssertTrue(FarmBotPathfinder.TryFindApproachCell(grid, grid.CellToCenter(5, 4), grid.CellToCenter(2, 2), 2.0f, out approach), "finds adjacent walkable approach cell");
            AssertTrue(grid.IsWalkable(approach.X, approach.Z), "approach cell is walkable");

            // Fully walled off -> no path
            for (int z = 0; z < grid.Height; z++)
            {
                grid.SetWalkable(5, z, false);
            }
            AssertFalse(FarmBotPathfinder.FindPath(grid, startCell, goalCell, path), "completely blocked map returns false");
        }

        private static void TestFarmBotStationLogicAndConfig()
        {
            LoadRealConfigForTests();
            FarmBotStationConfig cfg = GameConfigStore.GetFarmBotStationConfig();
            AssertTrue(cfg != null, "machines.json -> farmBotStation loaded");
            AssertNear(cfg.ActivePowerW, 120f, 0.01f, "farmBotStation activePowerW == 120");
            AssertNear(cfg.StandbyPowerW, 15f, 0.01f, "farmBotStation standbyPowerW == 15");
            AssertTrue(cfg.AllowTreeHarvest, "allowTreeHarvest enabled by default");

            // Demand power: NoFenceStandby uses standbyPowerW, MovingToPlot uses activePowerW, switchOff -> 0W
            AssertNear(FarmBotStationLogic.ComputeDemandPowerW(false, FarmBotPhase.MovingToPlot, 120f, 15f), 0f, 0.01f, "switch off -> 0W");
            AssertNear(FarmBotStationLogic.ComputeDemandPowerW(true, FarmBotPhase.NoFenceStandby, 120f, 15f), 15f, 0.01f, "NoFenceStandby -> standbyW");
            AssertNear(FarmBotStationLogic.ComputeDemandPowerW(true, FarmBotPhase.MovingToPlot, 120f, 15f), 120f, 0.01f, "MovingToPlot -> activeW");

            // Transgenic seed self-loop & unload + Base64 serialization round-trip
            const string geneSeedMeta = "IRG2|v=2;s=cluster_seed:2;u=0";
            FarmBotStationLogic logic = new FarmBotStationLogic(8, 8, 8);
            AssertTrue(logic.TryPushSeedInput(501, geneSeedMeta, true), "push transgenic seed into station");
            AssertTrue(logic.LoadBotSeedsForDeparture() == 1, "bot loads 1 seed for departure");
            AssertTrue(logic.SeedCount == 0 && logic.BotSeedCount == 1, "seed moved from station to bot");

            // Bot consumes seed for matching plot -> exact exclusiveString preserved
            FarmItemEntry plantedSeed;
            AssertTrue(logic.TryConsumeBotSeedForPlot(idx => idx == 501, out plantedSeed), "bot consumes matching seed");
            AssertTrue(plantedSeed.ItemIndex == 501 && plantedSeed.ExclusiveString == geneSeedMeta, "planted seed retains exact gene payload");

            // Bot harvests offspring seed + non-seed fruit
            AssertTrue(logic.TryAddBotHarvestedItem(501, geneSeedMeta, true), "bot harvests transgenic offspring seed");
            AssertTrue(logic.TryAddBotHarvestedItem(601, null, false), "bot harvests plain fruit");
            AssertTrue(logic.UnloadBotCargoToStation(idx => idx == 501) == 2, "bot unloads both items to station");
            AssertTrue(logic.SeedCount == 1, "offspring seed routed back to station seed buffer for self-loop");
            AssertTrue(logic.OutputCount == 1, "plain fruit routed to output buffer");

            // Serialization round-trip preserves exclusiveString
            string sb = logic.SerializeSeedBuffer();
            string ob = logic.SerializeOutputBuffer();
            FarmBotStationLogic restored = new FarmBotStationLogic(8, 8, 8);
            restored.DeserializeSeedBuffer(sb);
            restored.DeserializeOutputBuffer(ob);
            FarmItemEntry takenSeed;
            AssertTrue(restored.TryTakeSeedFromStation(out takenSeed) && takenSeed.ItemIndex == 501 && takenSeed.ExclusiveString == geneSeedMeta, "restored station seed retains gene payload");
            FarmItemEntry takenOut;
            AssertTrue(restored.TryPullOutput(0, out takenOut) && takenOut.ItemIndex == 601 && takenOut.ExclusiveString == null, "restored station output retains plain fruit");
        }

        private static void TestShallowMiningLogic()
        {
            ShallowMiningLogic logic = new ShallowMiningLogic();
            AssertTrue(logic.IsItemAllowed("MetalOre"), "MetalOre enabled by default");
            AssertTrue(logic.IsItemAllowed("SeaVine"), "SeaVine enabled by default");
            AssertTrue(logic.IsItemAllowed("Placeable_GiantClam"), "Placeable_GiantClam enabled by default");
            AssertFalse(logic.IsItemAllowed("Seaweed"), "Legacy wrong name Seaweed is rejected");
            AssertFalse(logic.IsItemAllowed("GiantClam"), "Legacy wrong name GiantClam is rejected");
            AssertFalse(logic.IsItemAllowed("TitaniumOre"), "TitaniumOre is not a shallow target");

            logic.ClearAllFilters();
            AssertFalse(logic.IsItemAllowed("MetalOre"), "ClearAll disables MetalOre");
            logic.ToggleFilter(0); // MetalOre
            AssertTrue(logic.IsItemAllowed("MetalOre"), "ToggleFilter re-enables MetalOre");
            AssertFalse(logic.IsItemAllowed("CopperOre"), "CopperOre stays disabled");

            // Screen hit test: filter cell 0, select all, clear all, start/stop
            int rx, ry, rw, rh;
            ShallowMiningLogic.GetFilterCellRect(0, out rx, out ry, out rw, out rh);
            ShallowMiningScreenHitKind hitKind;
            int hitSlot;
            AssertTrue(logic.TryHitTestScreen((rx + rw * 0.5f) / ShallowMiningLogic.ScreenW, (ry + rh * 0.5f) / ShallowMiningLogic.ScreenH, out hitKind, out hitSlot), "hits filter slot 0");
            AssertTrue(hitKind == ShallowMiningScreenHitKind.FilterToggle && hitSlot == 0, "hitKind==FilterToggle slot 0");

            ShallowMiningLogic.GetStartStopButtonRect(out rx, out ry, out rw, out rh);
            AssertTrue(logic.TryHitTestScreen((rx + rw * 0.5f) / ShallowMiningLogic.ScreenW, (ry + rh * 0.5f) / ShallowMiningLogic.ScreenH, out hitKind, out hitSlot), "hits start/stop button");
            AssertTrue(hitKind == ShallowMiningScreenHitKind.StartStop, "hitKind==StartStop");

            // Anchor gate & harvest cycle + output serialization
            AssertFalse(logic.StepHarvest(4.0f, true, false, true), "unanchored blocks shallow harvest");
            AssertTrue(logic.LastStatus == ShallowMiningStatus.NeedAnchor, "status==NeedAnchor");
            AssertFalse(logic.StepHarvest(1.5f, true, true, true), "partial harvest cycle");
            AssertTrue(logic.LastStatus == ShallowMiningStatus.Harvesting, "status==Harvesting");
            AssertNear(logic.ComputeDemandPowerW(true, true), ShallowMiningLogic.ActivePowerW, 0.01f, "active power 200W");
            AssertTrue(logic.StepHarvest(2.0f, true, true, true), "completes harvest cycle");

            logic.TryEnqueueHarvested("MetalOre", 2);
            logic.TryEnqueueHarvested("Sand", 1);
            string ser = logic.SerializeOutputBuffer();
            ShallowMiningLogic restored = new ShallowMiningLogic();
            restored.DeserializeOutputBuffer(ser);
            AssertTrue(restored.OutputCount == 3 && restored.PeekFrontSameItemCount() == 2, "restored output FIFO preserves order and front count");
            string item;
            AssertTrue(restored.TryDequeueOutput(out item) && item == "MetalOre", "dequeues MetalOre first");
        }

        private static void TestDeepMiningLogicAndVeins()
        {
            // Find a TitaniumHydrothermal cell deterministically
            int tiX = 0, tiZ = 0;
            bool foundTi = false;
            for (int x = -20; x <= 20 && !foundTi; x++)
            {
                for (int z = -20; z <= 20 && !foundTi; z++)
                {
                    DeepSeabedCellInfo ci = DeepSeabedVeinModel.EvaluateCell(x, z);
                    if (ci.Kind == DeepVeinKind.TitaniumHydrothermal && ci.InitialReserve >= 60)
                    {
                        tiX = x;
                        tiZ = z;
                        foundTi = true;
                    }
                }
            }
            AssertTrue(foundTi, "deterministic seabed vein generator yields TitaniumHydrothermal cells");

            DeepSeabedVeinLedger ledger = new DeepSeabedVeinLedger();
            DeepSeabedCellInfo tiInfo;
            int initRem = ledger.GetRemainingReserve(tiX, tiZ, out tiInfo);
            AssertTrue(initRem == tiInfo.InitialReserve && initRem >= 60, "initial reserve matches cell info");

            DeepMiningLogic logic = new DeepMiningLogic();
            float waterUsed;
            string produced;

            // Requires drill bit
            AssertFalse(logic.StepDrilling(1.0f, true, true, true, tiX, tiZ, ledger, 200f, out waterUsed, out produced), "no drill bit blocks drilling");
            AssertTrue(logic.LastStatus == DeepMiningStatus.NeedDrillBit, "status==NeedDrillBit");

            // Insert 1 drill bit -> 24 charges loaded
            AssertTrue(logic.TryInsertDrillBits(1) == 1, "inserts 1 drill bit");
            AssertTrue(logic.ActiveBitCharges == DeepMiningLogic.ChargesPerDrillBit && logic.BufferedDrillBits == 0, "auto-loads drill bit charges");

            // Requires freshwater coolant
            AssertFalse(logic.StepDrilling(1.0f, true, true, true, tiX, tiZ, ledger, 5f, out waterUsed, out produced), "insufficient freshwater blocks drilling");
            AssertTrue(logic.LastStatus == DeepMiningStatus.NeedWater, "status==NeedWater");

            // Shallow water blocks deep rig
            AssertFalse(logic.StepDrilling(1.0f, true, true, false, tiX, tiZ, ledger, 200f, out waterUsed, out produced), "shallow water blocks deep rig");
            AssertTrue(logic.LastStatus == DeepMiningStatus.ShallowWater, "status==ShallowWater");

            // Deploy then complete mining cycles -> consumes freshwater, drill charge, vein reserve, and yields TitaniumOre among drops
            AssertFalse(logic.StepDrilling(DeepMiningLogic.DeployDurationSeconds, true, true, true, tiX, tiZ, ledger, 200f, out waterUsed, out produced), "deploys drill string");
            AssertNear(logic.DrillDeploy01, 1f, 0.01f, "drill string fully deployed");

            bool sawTitanium = false;
            for (int c = 0; c < 12; c++)
            {
                bool mined = logic.StepDrilling(DeepMiningLogic.CycleDurationSeconds, true, true, true, tiX, tiZ, ledger, 200f, out waterUsed, out produced);
                AssertTrue(mined, "completes deep mining cycle");
                AssertNear(waterUsed, DeepMiningLogic.FreshWaterPerCycle, 0.01f, "consumes freshwater coolant per cycle");
                if (produced == "TitaniumOre") sawTitanium = true;
            }
            AssertTrue(sawTitanium, "TitaniumHydrothermal vein produces TitaniumOre");
            AssertTrue(ledger.GetRemainingReserve(tiX, tiZ, out tiInfo) == initRem - 12, "vein reserve decremented by 12");
            AssertTrue(logic.ActiveBitCharges == DeepMiningLogic.ChargesPerDrillBit - 12, "drill bit charges decremented by 12");

            // Ledger serialization round-trip
            string ledgerSer = ledger.Serialize();
            DeepSeabedVeinLedger restoredLedger = new DeepSeabedVeinLedger();
            restoredLedger.MergeFromSerialized(ledgerSer);
            AssertTrue(restoredLedger.GetExtracted(tiX, tiZ) == 12, "vein ledger serialization preserves extracted count");
        }

        private static void TestBiofuelFactoryLogicAndConfig()
        {
            LoadRealConfigForTests();
            BiofuelFactoryConfig cfg = GameConfigStore.GetBiofuelFactoryConfig();
            AssertTrue(cfg != null, "machines.json loads biofuelFactory config");
            AssertTrue(cfg.ActivePowerW > 0f && cfg.StandbyPowerW > 0f, "power ratings positive");
            AssertTrue(cfg.BiomassValues.Count >= 20, "biomassValues table populated");

            IndustrialRaft.Machines.Biofuel.BiofuelFactoryLogic logic = new IndustrialRaft.Machines.Biofuel.BiofuelFactoryLogic();
            AssertFalse(logic.CanAcceptInput("MetalOre", cfg), "rejects non-biomass/non-honey items");
            AssertTrue(logic.CanAcceptInput("Watermelon", cfg), "accepts biomass food");
            AssertTrue(logic.CanAcceptInput("HoneyComb", cfg), "accepts HoneyComb");

            // Insert only biomass -> strictly requires honey too
            AssertTrue(logic.TryInsertInput("Watermelon", cfg), "inserts 1st Watermelon (+25)");
            AssertTrue(logic.TryInsertInput("Watermelon", cfg), "inserts 2nd Watermelon (+25 = 50 >= 40)");
            AssertFalse(logic.HasMaterialsForCycle(cfg), "biomass alone cannot start cycle without honey");
            AssertNear(logic.ComputeDemandPowerW(true, true, true, false, false, 1f, cfg), cfg.StandbyPowerW, 0.01f, "standby power without honey");

            // Insert honey -> starts refining
            AssertTrue(logic.TryInsertInput("HoneyComb", cfg), "inserts HoneyComb");
            AssertTrue(logic.HasMaterialsForCycle(cfg), "both biomass and honey satisfy cycle requirement");
            AssertNear(logic.ComputeDemandPowerW(true, true, true, false, false, 1.65f, cfg), cfg.ActivePowerW * 1.65f, 0.01f, "overclock mode scales active power");

            // Connected to fuel pipe: first 100 units stay as pipe reserve (not bottled)
            bool completed;
            bool bottled;
            AssertTrue(logic.StepHost(cfg.CycleDurationSeconds, true, true, true, false, false, true, false, 1.0f, true, cfg, out completed, out bottled), "runs cycle");
            AssertTrue(completed, "completes first cycle");
            AssertFalse(bottled, "keeps first 100u in liquid tank as pipe reserve when pipe connected");
            AssertNear(logic.FuelTankUnits, 100f, 0.01f, "liquid fuel tank holds 100u reserve");
            AssertTrue(logic.OutputCanCount == 0, "0 cans bottled while at pipe reserve");

            // Second cycle while pipe connected -> surplus 100u auto-bottles into 1 BioFuel can
            AssertTrue(logic.TryInsertInput("Watermelon", cfg) && logic.TryInsertInput("Watermelon", cfg), "refills biomass");
            AssertTrue(logic.TryInsertInput("HoneyComb", cfg), "refills honey");
            AssertTrue(logic.StepHost(cfg.CycleDurationSeconds, true, true, true, false, false, true, false, 1.0f, true, cfg, out completed, out bottled), "runs 2nd cycle");
            AssertTrue(completed && bottled, "2nd cycle bottles surplus above pipe reserve");
            AssertNear(logic.FuelTankUnits, 100f, 0.01f, "retains 100u pipe reserve");
            AssertTrue(logic.OutputCanCount == 1, "1 BioFuel can bottled");

            // Pipe draw draws from liquid tank; taking can decrements output buffer
            float drawn = logic.TryDrawLiquidFuelHost(60f);
            AssertNear(drawn, 60f, 0.01f, "pipe draws 60u from liquid tank");
            AssertNear(logic.FuelTankUnits, 40f, 0.01f, "40u remaining in liquid tank");
            AssertTrue(logic.TryTakeOutputCanHost() && logic.OutputCanCount == 0, "takes bottled BioFuel can");

            // Tech tree validation: tech_biofuel_factory exists and is prerequisite of tech_high_power
            TechNodeDefinition bioNode;
            TechNodeDefinition hpNode;
            AssertTrue(TechTreeCatalog.TryGetNode("tech_biofuel_factory", out bioNode) && bioNode != null && bioNode.Tier == 2, "tech_biofuel_factory exists at Tier 2");
            AssertTrue(TechTreeCatalog.TryGetNode("tech_high_power", out hpNode) && hpNode != null && Array.IndexOf(hpNode.Prerequisites, "tech_biofuel_factory") >= 0, "tech_high_power requires tech_biofuel_factory");
        }

        private static void TestShipSnapshotRemapper()
        {
            Dictionary<uint, uint> map = new Dictionary<uint, uint>();
            map[101u] = 901u;
            map[102u] = 902u;
            map[201u] = 950u;
            map[301u] = 999u;

            string input =
                "VERSION=2\n" +
                "MACHINE|BANK|101|1|0|2|wh=500;mode=1\n" +
                "MACHINE|CATION|102|3|0|4|teid=777;mode=2\n" +
                "LINK|1|101|0|1|0|2|2|102|1|3|0|4\n" +
                "CONVEYOR|belt1|1,101,out,0,0,0,1,0,0|2,201,in,2,0,0,-1,0,0|0|0|1|10:0.5\n" +
                "PLANTGENE|301|g1=2\n" +
                "PLANTGENE|888|unmapped\n" +
                "TECH_INIT|1\n" +
                "TECH|tech_high_power\n" +
                "TRIP_INIT|1\n" +
                "TRIP|1|101|0|1|0|2\n";

            string output = ShipSnapshotRemapper.RemapSnapshot(input, map, "s2_abc123");

            AssertTrue(output.IndexOf("TECH_INIT", StringComparison.Ordinal) < 0, "TECH_INIT must be stripped");
            AssertTrue(output.IndexOf("TECH|tech_high_power", StringComparison.Ordinal) < 0, "TECH entries must be stripped");
            AssertTrue(output.IndexOf("MACHINE|BANK|901|1|0|2|wh=500;mode=1", StringComparison.Ordinal) >= 0, "BANK objectIndex remapped");
            AssertTrue(output.IndexOf("MACHINE|CATION|902|3|0|4|teid=0;mode=2", StringComparison.Ordinal) >= 0, "CATION objectIndex remapped and teid reset");
            AssertTrue(output.IndexOf("LINK|1|901|0|1|0|2|2|902|1|3|0|4", StringComparison.Ordinal) >= 0, "LINK endpoints remapped");
            AssertTrue(output.IndexOf("CONVEYOR|belt1_s2_abc123|1,901,out,0,0,0,1,0,0|2,950,in,2,0,0,-1,0,0|0|0|1|10:0.5", StringComparison.Ordinal) >= 0, "CONVEYOR spanId suffixed and anchor indices remapped");
            AssertTrue(output.IndexOf("PLANTGENE|999|g1=2", StringComparison.Ordinal) >= 0, "Mapped PLANTGENE remapped");
            AssertTrue(output.IndexOf("unmapped", StringComparison.Ordinal) < 0, "Unmapped PLANTGENE dropped");
            AssertTrue(output.IndexOf("TRIP|1|901|0|1|0|2", StringComparison.Ordinal) >= 0, "TRIP objectIndex remapped");
        }

        private static void TestSlopedRoofDoorLogic()
        {
            float ux, uy, uz;

            SlopedRoofDoorLogic.SlopedToLocal(0f, 0f, 0f, out ux, out uy, out uz);
            AssertNear(ux, 0f, 1e-3f, "origin ux");
            AssertNear(uy, 0f, 1e-3f, "origin uy");
            AssertNear(uz, 0f, 1e-3f, "origin uz");

            SlopedRoofDoorLogic.SlopedToLocal(0f, SlopedRoofDoorLogic.SingleRampLength, 0f, out ux, out uy, out uz);
            AssertNear(ux, 0f, 1e-3f, "single top ux");
            AssertNear(uy, SlopedRoofDoorLogic.SingleRiseY, 1e-3f, "single top uy");
            AssertNear(uz, SlopedRoofDoorLogic.SingleRunZ, 1e-3f, "single top uz");

            SlopedRoofDoorLogic.SlopedToLocal(0f, SlopedRoofDoorLogic.TallRampLength, 0f, out ux, out uy, out uz);
            AssertNear(ux, 0f, 1e-3f, "tall top ux");
            AssertNear(uy, SlopedRoofDoorLogic.TallRiseY, 1e-3f, "tall top uy");
            AssertNear(uz, SlopedRoofDoorLogic.TallRunZ, 1e-3f, "tall top uz");

            // Progress stepping & monotonic cubic easing
            AssertNear(SlopedRoofDoorLogic.EvaluateSmoothAngleDeg(0f), 0f, 1e-4f, "closed angle");
            AssertNear(SlopedRoofDoorLogic.EvaluateSmoothAngleDeg(1f), SlopedRoofDoorLogic.OpenAngleDeg, 1e-4f, "open angle");
            float p = 0f;
            float prevAng = -1f;
            for (int i = 0; i < 10; i++)
            {
                p = SlopedRoofDoorLogic.StepProgress(p, true, SlopedRoofDoorLogic.AnimDurationSec * 0.1f);
                float ang = SlopedRoofDoorLogic.EvaluateSmoothAngleDeg(p);
                AssertTrue(ang >= prevAng, "opening angle must be monotonic");
                prevAng = ang;
            }
            AssertNear(p, 1f, 1e-4f, "reaches full open");
            p = SlopedRoofDoorLogic.StepProgress(p, false, SlopedRoofDoorLogic.AnimDurationSec * 2f);
            AssertNear(p, 0f, 1e-4f, "clamps cleanly at closed");

            // Clearance invariant across full 0..95 deg swing for both leaves at u = 0.08m
            for (int deg = 0; deg <= 95; deg += 5)
            {
                SlopedRoofDoorLogic.EvaluateLeafFreeEdgePosition(true, 0.08f, deg, out ux, out uy, out uz);
                AssertTrue(uy > 0.05f, "left leaf clears deck/foundation at deg=" + deg + " (uy=" + uy + ")");
                AssertTrue(Math.Abs(ux) <= 0.74f, "left leaf clears side roof at deg=" + deg + " (ux=" + ux + ")");

                SlopedRoofDoorLogic.EvaluateLeafFreeEdgePosition(false, 0.08f, deg, out ux, out uy, out uz);
                AssertTrue(uy > 0.05f, "right leaf clears deck/foundation at deg=" + deg + " (uy=" + uy + ")");
                AssertTrue(Math.Abs(ux) <= 0.74f, "right leaf clears side roof at deg=" + deg + " (ux=" + ux + ")");
            }

            // Encode / decode round-trip
            AssertTrue(SlopedRoofDoorLogic.DecodeOpenState(SlopedRoofDoorLogic.EncodeOpenState(true), false), "decode true");
            AssertFalse(SlopedRoofDoorLogic.DecodeOpenState(SlopedRoofDoorLogic.EncodeOpenState(false), true), "decode false");
            AssertTrue(SlopedRoofDoorLogic.DecodeOpenState("", true), "decode fallback true");
            AssertFalse(SlopedRoofDoorLogic.DecodeOpenState("bad", false), "decode fallback false");
        }

        private static void TestCationCannonTraverseLogic()
        {
            CationCannonTraverseLogic.Obb[] scratch = new CationCannonTraverseLogic.Obb[CationCannonTraverseLogic.MovingObbCount];

            // 1. Validate collider specs are well-formed and positive
            AssertTrue(CationCannonTraverseLogic.BaseColliderSpecs.Length == 8, "base spec count");
            AssertTrue(CationCannonTraverseLogic.TurretColliderSpecs.Length == 5, "turret spec count");
            AssertTrue(CationCannonTraverseLogic.BarrelColliderSpecs.Length == 3, "barrel spec count");
            AssertTrue(
                CationCannonTraverseLogic.TurretColliderSpecs.Length + CationCannonTraverseLogic.BarrelColliderSpecs.Length
                == CationCannonTraverseLogic.MovingObbCount,
                "moving obb count matches specs");

            List<CationCannonTraverseLogic.Obb> baseObbs = new List<CationCannonTraverseLogic.Obb>();
            for (int i = 0; i < CationCannonTraverseLogic.BaseColliderSpecs.Length; i++)
            {
                CationCannonTraverseLogic.BoxSpec s = CationCannonTraverseLogic.BaseColliderSpecs[i];
                AssertTrue(s.SizeX > 0f && s.SizeY > 0f && s.SizeZ > 0f, "base size > 0: " + s.Name);
                baseObbs.Add(CationCannonTraverseLogic.Obb.CreateAxisAligned(
                    new CationCannonTraverseLogic.Vec3(s.CenterX - s.SizeX * 0.5f, s.CenterY - s.SizeY * 0.5f, s.CenterZ - s.SizeZ * 0.5f),
                    new CationCannonTraverseLogic.Vec3(s.CenterX + s.SizeX * 0.5f, s.CenterY + s.SizeY * 0.5f, s.CenterZ + s.SizeZ * 0.5f)));
            }
            for (int i = 0; i < CationCannonTraverseLogic.TurretColliderSpecs.Length; i++)
            {
                CationCannonTraverseLogic.BoxSpec s = CationCannonTraverseLogic.TurretColliderSpecs[i];
                AssertTrue(s.SizeX > 0f && s.SizeY > 0f && s.SizeZ > 0f, "turret size > 0: " + s.Name);
            }
            for (int i = 0; i < CationCannonTraverseLogic.BarrelColliderSpecs.Length; i++)
            {
                CationCannonTraverseLogic.BoxSpec s = CationCannonTraverseLogic.BarrelColliderSpecs[i];
                AssertTrue(s.SizeX > 0f && s.SizeY > 0f && s.SizeZ > 0f, "barrel size > 0: " + s.Name);
            }

            // Turret & barrel must clear own base at yaw=0, pitch=0..65
            for (int p = 0; p <= 65; p += 5)
            {
                float pen = CationCannonTraverseLogic.EvaluatePosePenetration(0f, p, baseObbs, scratch);
                AssertTrue(pen <= 0f, "self-base clearance at yaw=0 pitch=" + p + " pen=" + pen);
            }

            // 2. OBB SAT penetration math (aligned, separated, 45-deg rotated overlap, edge separation)
            CationCannonTraverseLogic.Obb boxA = CationCannonTraverseLogic.Obb.CreateAxisAligned(
                new CationCannonTraverseLogic.Vec3(-1f, -1f, -1f),
                new CationCannonTraverseLogic.Vec3(1f, 1f, 1f));
            CationCannonTraverseLogic.Obb boxBOverlap = CationCannonTraverseLogic.Obb.CreateAxisAligned(
                new CationCannonTraverseLogic.Vec3(0.5f, -1f, -1f),
                new CationCannonTraverseLogic.Vec3(2.5f, 1f, 1f));
            AssertNear(CationCannonTraverseLogic.ComputeObbPenetration(boxA, boxBOverlap), 0.5f, 1e-3f, "AABB overlap depth");

            CationCannonTraverseLogic.Obb boxBSep = CationCannonTraverseLogic.Obb.CreateAxisAligned(
                new CationCannonTraverseLogic.Vec3(1.1f, -1f, -1f),
                new CationCannonTraverseLogic.Vec3(3.1f, 1f, 1f));
            AssertNear(CationCannonTraverseLogic.ComputeObbPenetration(boxA, boxBSep), 0f, 1e-5f, "AABB separated");

            float r45 = 0.70710678f;
            CationCannonTraverseLogic.Obb boxRotOverlap = CationCannonTraverseLogic.Obb.Create(
                new CationCannonTraverseLogic.Vec3(2.2f, 0f, 0f),
                new CationCannonTraverseLogic.Vec3(r45, 0f, r45),
                new CationCannonTraverseLogic.Vec3(0f, 1f, 0f),
                new CationCannonTraverseLogic.Vec3(-r45, 0f, r45),
                1f, 1f, 1f);
            AssertTrue(CationCannonTraverseLogic.ComputeObbPenetration(boxA, boxRotOverlap) > 0.1f, "rotated 45-deg overlap");

            CationCannonTraverseLogic.Obb boxRotSep = CationCannonTraverseLogic.Obb.Create(
                new CationCannonTraverseLogic.Vec3(2.45f, 0f, 0f),
                new CationCannonTraverseLogic.Vec3(r45, 0f, r45),
                new CationCannonTraverseLogic.Vec3(0f, 1f, 0f),
                new CationCannonTraverseLogic.Vec3(-r45, 0f, r45),
                1f, 1f, 1f);
            AssertNear(CationCannonTraverseLogic.ComputeObbPenetration(boxA, boxRotSep), 0f, 1e-5f, "rotated 45-deg separated");

            // 3. Free 360 yaw & -11..+65 pitch with no obstacles
            List<CationCannonTraverseLogic.Obb> emptyObs = new List<CationCannonTraverseLogic.Obb>();
            float fy = 0f, fp = 0f, fyv = 0f, fpv = 0f;
            bool yb, pb, col;
            for (int step = 0; step < 300; step++)
            {
                CationCannonTraverseLogic.StepConstrainedTurret(
                    ref fy, ref fp, 175f, 65f, ref fyv, ref fpv, 0.05f, emptyObs, scratch, out yb, out pb, out col);
                AssertFalse(yb || pb || col, "no block in free space");
            }
            AssertTrue(Math.Abs(CationCannonTraverseLogic.DeltaAngle(fy, 175f)) < 1.0f, "reaches yaw 175 free");
            AssertNear(fp, 65f, 0.5f, "reaches pitch 65 free");

            for (int step = 0; step < 300; step++)
            {
                CationCannonTraverseLogic.StepConstrainedTurret(
                    ref fy, ref fp, -170f, -11f, ref fyv, ref fpv, 0.05f, emptyObs, scratch, out yb, out pb, out col);
            }
            AssertTrue(Math.Abs(CationCannonTraverseLogic.DeltaAngle(fy, -170f)) < 1.0f, "reaches yaw -170 free");
            AssertNear(fp, -11f, 0.5f, "reaches pitch -11 free");

            // 4. Side wall at X = +3.5m physically stops yaw rotation & zeroes yawVel
            List<CationCannonTraverseLogic.Obb> sideWall = new List<CationCannonTraverseLogic.Obb>
            {
                CationCannonTraverseLogic.Obb.CreateAxisAligned(
                    new CationCannonTraverseLogic.Vec3(3.5f, 0f, 1.5f),
                    new CationCannonTraverseLogic.Vec3(4.2f, 5.0f, 9.0f))
            };
            float wy = 0f, wp = 5f, wyv = 0f, wpv = 0f;
            bool sawYawBlock = false;
            for (int step = 0; step < 200; step++)
            {
                CationCannonTraverseLogic.StepConstrainedTurret(
                    ref wy, ref wp, 90f, 5f, ref wyv, ref wpv, 0.05f, sideWall, scratch, out yb, out pb, out col);
                AssertFalse(col, "side wall never penetrated");
                if (yb)
                {
                    sawYawBlock = true;
                    AssertNear(wyv, 0f, 1e-4f, "yawVel zeroed when blocked by side wall");
                }
            }
            AssertTrue(sawYawBlock, "side wall blocked yaw");
            AssertTrue(wy > 10f && wy < 85f, "stopped flush before side wall (wy=" + wy + ")");

            // 5. Rear bridge superstructure blocks 150..180..-150: smart routing via bow & unreachable dead zone
            List<CationCannonTraverseLogic.Obb> rearBridge = new List<CationCannonTraverseLogic.Obb>
            {
                CationCannonTraverseLogic.Obb.CreateAxisAligned(
                    new CationCannonTraverseLogic.Vec3(-3.0f, 0f, -10.0f),
                    new CationCannonTraverseLogic.Vec3(3.0f, 6.0f, -5.5f))
            };
            AssertTrue(
                CationCannonTraverseLogic.CanReachTargetPose(120f, 10f, -120f, 10f, rearBridge, scratch),
                "rear bridge allows routing via forward bow");
            AssertFalse(
                CationCannonTraverseLogic.CanReachTargetPose(120f, 10f, 180f, 10f, rearBridge, scratch),
                "rear bridge 180 deg is dead zone");

            float ry = 120f, rp = 10f, ryv = 0f, rpv = 0f;
            bool crossedZero = false;
            for (int step = 0; step < 300; step++)
            {
                CationCannonTraverseLogic.StepConstrainedTurret(
                    ref ry, ref rp, -120f, 10f, ref ryv, ref rpv, 0.05f, rearBridge, scratch, out yb, out pb, out col);
                AssertFalse(col, "routing around rear bridge never collides");
                if (Math.Abs(ry) < 15f)
                {
                    crossedZero = true;
                }
            }
            AssertTrue(crossedZero, "turret smartly routed across bow (0 deg)");
            AssertTrue(Math.Abs(CationCannonTraverseLogic.DeltaAngle(ry, -120f)) < 1.0f, "turret reached -120 deg");

            // 6. Low half-wall (Y=0..1.21m) clears at pitch >= 0, blocks depression, and decoupled pitch-up clears barrier
            List<CationCannonTraverseLogic.Obb> lowWall = new List<CationCannonTraverseLogic.Obb>
            {
                CationCannonTraverseLogic.Obb.CreateAxisAligned(
                    new CationCannonTraverseLogic.Vec3(-4.0f, 0f, 6.5f),
                    new CationCannonTraverseLogic.Vec3(4.0f, 1.21f, 7.0f))
            };
            AssertFalse(CationCannonTraverseLogic.IsPoseBlocked(0f, 0f, lowWall, scratch), "low half-wall clears at pitch=0");
            AssertTrue(CationCannonTraverseLogic.IsPoseBlocked(0f, -12f, lowWall, scratch), "low half-wall blocks pitch=-12");
            float ly = 0f, lp = 0f, lyv = 0f, lpv = 0f;
            bool sawPitchBlock = false;
            for (int step = 0; step < 100; step++)
            {
                CationCannonTraverseLogic.StepConstrainedTurret(
                    ref ly, ref lp, 0f, -12f, ref lyv, ref lpv, 0.05f, lowWall, scratch, out yb, out pb, out col);
                AssertFalse(col, "never depresses through low half-wall");
                if (pb) sawPitchBlock = true;
            }
            AssertTrue(sawPitchBlock, "low half-wall blocks depression");
            AssertTrue(lp > -11.5f, "stopped above low half-wall (lp=" + lp + ")");

            // Decoupled pitch-up clears a mid-height barrier before yawing over it
            List<CationCannonTraverseLogic.Obb> midBarrier = new List<CationCannonTraverseLogic.Obb>
            {
                CationCannonTraverseLogic.Obb.CreateAxisAligned(
                    new CationCannonTraverseLogic.Vec3(2.8f, 0f, 4.5f),
                    new CationCannonTraverseLogic.Vec3(3.4f, 3.0f, 6.5f))
            };
            AssertTrue(
                CationCannonTraverseLogic.CanReachTargetPose(0f, 0f, 45f, 35f, midBarrier, scratch),
                "decoupled pitch-up makes yaw over mid barrier reachable");
            float my = 0f, mp = 0f, myv = 0f, mpv = 0f;
            for (int step = 0; step < 160; step++)
            {
                CationCannonTraverseLogic.StepConstrainedTurret(
                    ref my, ref mp, 45f, 35f, ref myv, ref mpv, 0.05f, midBarrier, scratch, out yb, out pb, out col);
                AssertFalse(col, "decoupled pitch-up never collides");
            }
            AssertTrue(mp > 25f, "turret pitched up over mid barrier (mp=" + mp + ")");

            // 7. Extended forward deck stops extreme barrel depression cleanly above deck (physical limit ~ -11.7 deg)
            List<CationCannonTraverseLogic.Obb> fwdDeck = new List<CationCannonTraverseLogic.Obb>
            {
                CationCannonTraverseLogic.Obb.CreateAxisAligned(
                    new CationCannonTraverseLogic.Vec3(-6.0f, -0.35f, 5.0f),
                    new CationCannonTraverseLogic.Vec3(6.0f, 0.0f, 12.0f))
            };
            AssertTrue(CationCannonTraverseLogic.IsPoseBlocked(0f, -12f, fwdDeck, scratch), "forward deck blocks pitch=-12");
            AssertFalse(CationCannonTraverseLogic.IsPoseBlocked(0f, -11.5f, fwdDeck, scratch), "forward deck clears pitch=-11.5");
            float dy = 0f, dp = 5f, dyv = 0f, dpv = 0f;
            for (int step = 0; step < 120; step++)
            {
                CationCannonTraverseLogic.StepConstrainedTurret(
                    ref dy, ref dp, 0f, -12f, ref dyv, ref dpv, 0.05f, fwdDeck, scratch, out yb, out pb, out col);
                AssertFalse(col, "never penetrates forward deck");
            }
            AssertTrue(dp >= -11.7f && dp <= -11.0f, "barrel stops flush above forward deck (dp=" + dp + ")");

            // 8. Unstick safety: overlapping wall forbids rotating deeper while permitting backing out
            List<CationCannonTraverseLogic.Obb> overlapWall = new List<CationCannonTraverseLogic.Obb>
            {
                CationCannonTraverseLogic.Obb.CreateAxisAligned(
                    new CationCannonTraverseLogic.Vec3(0.1f, 1.5f, 5.0f),
                    new CationCannonTraverseLogic.Vec3(2.0f, 3.5f, 8.0f))
            };
            float startPen = CationCannonTraverseLogic.EvaluatePosePenetration(0f, 0f, overlapWall, scratch);
            AssertTrue(startPen > 0f, "setup starts overlapping");

            float uyDeep = 0f, upDeep = 0f, uyvDeep = 0f, upvDeep = 0f;
            CationCannonTraverseLogic.StepConstrainedTurret(
                ref uyDeep, ref upDeep, 15f, 0f, ref uyvDeep, ref upvDeep, 0.1f, overlapWall, scratch, out yb, out pb, out col);
            float deeperPen = CationCannonTraverseLogic.EvaluatePosePenetration(uyDeep, upDeep, overlapWall, scratch);
            AssertTrue(deeperPen <= startPen + 1e-4f, "unstick forbids rotating deeper into wall");

            float uyOut = 0f, upOut = 0f, uyvOut = 0f, upvOut = 0f;
            for (int step = 0; step < 40; step++)
            {
                CationCannonTraverseLogic.StepConstrainedTurret(
                    ref uyOut, ref upOut, -30f, 0f, ref uyvOut, ref upvOut, 0.05f, overlapWall, scratch, out yb, out pb, out col);
            }
            float outPen = CationCannonTraverseLogic.EvaluatePosePenetration(uyOut, upOut, overlapWall, scratch);
            AssertTrue(outPen < startPen, "unstick allows backing out (outPen=" + outPen + " < startPen=" + startPen + ")");

            // 9. ChooseYawErrorAlongClearArc fast paths: small delta bypass, dead-zone early-out, clear long-arc routing
            float smallErr = CationCannonTraverseLogic.ChooseYawErrorAlongClearArc(120f, 10f, 130f, 10f, rearBridge, scratch);
            AssertNear(smallErr, 10f, 1e-4f, "small delta (<15 deg) returns shortDelta directly");

            float deadZoneErr = CationCannonTraverseLogic.ChooseYawErrorAlongClearArc(120f, 10f, 180f, 10f, rearBridge, scratch);
            AssertNear(deadZoneErr, 60f, 1e-4f, "dead-zone blocked endpoint returns shortDelta immediately");

            float detourErr = CationCannonTraverseLogic.ChooseYawErrorAlongClearArc(120f, 10f, -120f, 10f, rearBridge, scratch);
            AssertNear(detourErr, -240f, 1e-4f, "lateral blocker routes via clear long arc");
        }

        private static void TestCationCannonHullDamageLogic()
        {
            // 1. Exact Ray-OBB slab intersection (head-on, 45-deg rotated, miss, behind ray, beyond maxT)
            CationCannonTraverseLogic.Obb aabb = CationCannonTraverseLogic.Obb.CreateAxisAligned(
                new CationCannonTraverseLogic.Vec3(8f, -1f, -1f),
                new CationCannonTraverseLogic.Vec3(12f, 3f, 1f));
            float hitT;
            AssertTrue(
                CationCannonHullDamageLogic.TryIntersectRayObb(
                    new CationCannonTraverseLogic.Vec3(0f, 1f, 0f),
                    new CationCannonTraverseLogic.Vec3(1f, 0f, 0f),
                    0f, 50f, aabb, out hitT),
                "head-on ray hits AABB");
            AssertNear(hitT, 8f, 1e-4f, "head-on hitT == 8");

            AssertFalse(
                CationCannonHullDamageLogic.TryIntersectRayObb(
                    new CationCannonTraverseLogic.Vec3(0f, 1f, 0f),
                    new CationCannonTraverseLogic.Vec3(1f, 0f, 0f),
                    0f, 7.5f, aabb, out hitT),
                "ray stops before maxT");

            AssertFalse(
                CationCannonHullDamageLogic.TryIntersectRayObb(
                    new CationCannonTraverseLogic.Vec3(20f, 1f, 0f),
                    new CationCannonTraverseLogic.Vec3(1f, 0f, 0f),
                    0f, 50f, aabb, out hitT),
                "OBB behind ray misses");

            AssertFalse(
                CationCannonHullDamageLogic.TryIntersectRayObb(
                    new CationCannonTraverseLogic.Vec3(0f, 5f, 0f),
                    new CationCannonTraverseLogic.Vec3(1f, 0f, 0f),
                    0f, 50f, aabb, out hitT),
                "parallel high ray misses");

            float r45 = 0.70710678f;
            CationCannonTraverseLogic.Obb rotObb = CationCannonTraverseLogic.Obb.Create(
                new CationCannonTraverseLogic.Vec3(10f, 1f, 0f),
                new CationCannonTraverseLogic.Vec3(r45, 0f, r45),
                new CationCannonTraverseLogic.Vec3(0f, 1f, 0f),
                new CationCannonTraverseLogic.Vec3(-r45, 0f, r45),
                1f, 1f, 1f);
            AssertTrue(
                CationCannonHullDamageLogic.TryIntersectRayObb(
                    new CationCannonTraverseLogic.Vec3(0f, 1f, 0f),
                    new CationCannonTraverseLogic.Vec3(1f, 0f, 0f),
                    0f, 50f, rotObb, out hitT),
                "ray hits 45-deg rotated OBB");
            AssertNear(hitT, 10f - 1.41421356f, 1e-3f, "45-deg rotated OBB entry hitT");

            // 2. Point-to-OBB distance (inside=0, face, corner)
            AssertNear(
                CationCannonHullDamageLogic.ComputePointToObbDistance(
                    new CationCannonTraverseLogic.Vec3(10f, 1f, 0f), aabb),
                0f, 1e-5f, "point inside OBB has distance 0");
            AssertNear(
                CationCannonHullDamageLogic.ComputePointToObbDistance(
                    new CationCannonTraverseLogic.Vec3(6.5f, 1f, 0f), aabb),
                1.5f, 1e-4f, "point facing OBB side");
            AssertNear(
                CationCannonHullDamageLogic.ComputePointToObbDistance(
                    new CationCannonTraverseLogic.Vec3(5f, 3f, 5f), aabb),
                5f, 1e-4f, "point off OBB corner (3-4-5 triangle)");

            // 3. Direct vs splash falloff and Reinforced armor resistance (0.40x)
            int directNormal = CationCannonHullDamageLogic.ComputeHullBlockDamage(0f, 5.5f, true, 220f, 160f, false, 0.40f);
            int directReinf = CationCannonHullDamageLogic.ComputeHullBlockDamage(0f, 5.5f, true, 220f, 160f, true, 0.40f);
            int splashClose = CationCannonHullDamageLogic.ComputeHullBlockDamage(0.5f, 5.5f, false, 220f, 160f, false, 0.40f);
            int splashFar = CationCannonHullDamageLogic.ComputeHullBlockDamage(5.0f, 5.5f, false, 220f, 160f, false, 0.40f);
            int splashOut = CationCannonHullDamageLogic.ComputeHullBlockDamage(5.6f, 5.5f, false, 220f, 160f, false, 0.40f);
            int splashEdge = CationCannonHullDamageLogic.ComputeHullBlockDamage(5.5f, 5.5f, false, 220f, 160f, false, 0.40f);

            AssertTrue(directNormal == 220, "direct normal == 220 (got " + directNormal + ")");
            AssertTrue(directReinf == 88, "direct reinforced == 88 (got " + directReinf + ")");
            AssertTrue(splashClose > splashFar && splashFar > 0, "splash falls off monotonically");
            AssertTrue(splashEdge == 40, "splash at radius edge == 0.25 * 160 (got " + splashEdge + ")");
            AssertTrue(splashOut == 0, "splash outside radius == 0");

            // 4. ResolveAppliedDamage: Ship 0 preserves last foundation, MultiRaft guest ship allows complete destruction
            int applied, nextHostFnd;
            bool directRemove, willDestroy;

            CationCannonHullDamageLogic.ResolveAppliedDamage(
                220, 100, 100, true, 0, true, 1,
                out applied, out directRemove, out willDestroy, out nextHostFnd);
            AssertTrue(applied == 99 && !willDestroy && !directRemove && nextHostFnd == 1,
                "Ship 0 last foundation clamped to 1 HP");

            CationCannonHullDamageLogic.ResolveAppliedDamage(
                220, 100, 100, true, 0, true, 2,
                out applied, out directRemove, out willDestroy, out nextHostFnd);
            AssertTrue(applied == 220 && willDestroy && nextHostFnd == 1,
                "Ship 0 destroys foundation when >1 remain and decrements counter");

            CationCannonHullDamageLogic.ResolveAppliedDamage(
                220, 100, 100, true, 2, true, 1,
                out applied, out directRemove, out willDestroy, out nextHostFnd);
            AssertTrue(applied == 220 && willDestroy && !directRemove && nextHostFnd == 1,
                "MultiRaft guest ship (shipId=2) ignores host last-foundation protection");

            // maxHealth <= 0 blocks only break when rawDamage >= DefaultFallbackBlockMaxHealth
            CationCannonHullDamageLogic.ResolveAppliedDamage(
                80, 0, 0, false, 2, true, 1,
                out applied, out directRemove, out willDestroy, out nextHostFnd);
            AssertFalse(directRemove || willDestroy, "maxHealth<=0 survives damage below threshold");

            CationCannonHullDamageLogic.ResolveAppliedDamage(
                120, 0, 0, false, 2, true, 1,
                out applied, out directRemove, out willDestroy, out nextHostFnd);
            AssertTrue(directRemove && willDestroy && applied == 0, "maxHealth<=0 removed directly above threshold");

            // 5. Real machines.json config loads all 6 new hull damage fields cleanly
            CationCannonConfig cfg = GameConfigStore.GetCationCannonConfig();
            AssertTrue(cfg != null, "cationCannon config loaded");
            AssertTrue(cfg.HullDamageEnabled, "hullDamageEnabled == true");
            AssertNear(cfg.HullDirectDamage, 220f, 1e-3f, "hullDirectDamage");
            AssertNear(cfg.HullSplashDamage, 160f, 1e-3f, "hullSplashDamage");
            AssertNear(cfg.HullSplashRadiusMeters, 5.5f, 1e-3f, "hullSplashRadiusMeters");
            AssertNear(cfg.ReinforcedHullDamageMultiplier, 0.40f, 1e-3f, "reinforcedHullDamageMultiplier");
            AssertTrue(cfg.PreserveLastHostFoundation, "preserveLastHostFoundation == true");
        }

        private static void TestDefaultDenyAndScopedPortHandlerKeepsOutOfScopeOnBelt()
        {
            // 1. MachineItemBuffer with null inputFilter must default-deny all input
            MachineItemBuffer unfilteredBuf = new MachineItemBuffer(10, 10);
            AssertFalse(unfilteredBuf.CanAcceptInput(101), "MachineItemBuffer without inputFilter rejects CanAcceptInput");
            AssertTrue(unfilteredBuf.TryPushInput(101, 3) == 0, "MachineItemBuffer without inputFilter rejects TryPushInput");
            AssertTrue(unfilteredBuf.InputCount == 0 && unfilteredBuf.InputItemIndex == 0, "unfiltered buffer stays empty");

            // 2. DelegateItemPortHandler.TryPush must enforce CanAccept (even when called directly without CanAccept)
            int directPushCalls = 0;
            DelegateItemPortHandler missingCanAccept = new DelegateItemPortHandler(
                canAccept: null,
                tryPush: delegate(int idx, int cnt) { directPushCalls++; return cnt; });
            AssertFalse(missingCanAccept.CanAccept(101), "missing canAccept returns false");
            AssertTrue(missingCanAccept.TryPush(101, 2) == 0, "missing canAccept blocks direct TryPush");
            AssertTrue(directPushCalls == 0, "tryPush delegate never invoked when canAccept is missing");

            DelegateItemPortHandler falseCanAccept = new DelegateItemPortHandler(
                canAccept: delegate(int idx) { return idx == 101; },
                tryPush: delegate(int idx, int cnt) { directPushCalls++; return cnt; });
            AssertTrue(falseCanAccept.TryPush(999, 2) == 0, "false canAccept blocks direct TryPush for out-of-scope item");
            AssertTrue(directPushCalls == 0, "tryPush delegate never invoked for out-of-scope item");

            // 3. CreateMachineInput & ScopedItemPortHandler reject out-of-scope items and preserve metadata guard
            int stored = 0;
            IItemPortHandler machineIn = DelegateItemPortHandler.CreateMachineInput(
                delegate(int idx) { return idx == 101; },
                delegate(int idx) { return stored < 2; },
                delegate(int idx, int cnt) { stored += cnt; return cnt; });

            AssertFalse(machineIn.CanAccept(999), "CreateMachineInput rejects out-of-scope");
            AssertTrue(machineIn.TryPush(999, 1) == 0 && stored == 0, "out-of-scope never enters storage");
            AssertTrue(machineIn.CanAccept(101), "CreateMachineInput accepts in-scope");
            AssertFalse(machineIn.CanAccept(101, "IRG2|test"), "non-meta CreateMachineInput rejects metadata");

            // Wrap an otherwise permissive handler with ScopedItemPortHandler
            int innerStored = 0;
            IItemPortHandler permissiveInner = new DelegateItemPortHandler(
                canAcceptMeta: delegate(int idx, string meta) { return true; },
                tryPushMeta: delegate(int idx, int cnt, string meta) { innerStored += cnt; return cnt; });
            ScopedItemPortHandler scoped = new ScopedItemPortHandler(
                permissiveInner,
                delegate(int idx) { return idx == 202; });
            AssertFalse(scoped.CanAccept(999), "ScopedItemPortHandler blocks out-of-scope");
            AssertTrue(scoped.TryPush(999, 1) == 0 && innerStored == 0, "ScopedItemPortHandler TryPush blocks out-of-scope");
            AssertFalse(scoped.CanAccept(202, "IRG2|test"), "simple ScopedItemPortHandler rejects metadata");

            // 4. Simulate conveyor handoff: out-of-scope stays on belt; in-scope transfers into machine
            ConveyorLane lane = new ConveyorLane(1.5f);
            AssertTrue(lane.TryInsertAtStart(999, 0f), "insert out-of-scope item on belt");
            lane.Advance(2.0f);
            int readyItem;
            string readyMeta;
            AssertTrue(lane.PeekReadyAtEnd(out readyItem, out readyMeta) && readyItem == 999, "out-of-scope reaches end of belt");
            bool deliveredOutOfScope = machineIn.CanAccept(readyItem, readyMeta) && machineIn.TryPush(readyItem, 1, readyMeta) > 0;
            AssertFalse(deliveredOutOfScope, "belt refuses to hand off out-of-scope item to machine");
            AssertTrue(lane.Count == 1 && lane.PeekReadyAtEnd() == 999 && stored == 0, "out-of-scope stays on belt and machine storage remains empty");

            // Replace front item with in-scope item -> transfers cleanly
            int removed;
            AssertTrue(lane.TryConsumeAtEnd(out removed) && removed == 999, "manually remove blocked item");
            AssertTrue(lane.TryInsertAtStart(101, 0f), "insert in-scope item on belt");
            lane.Advance(2.0f);
            AssertTrue(lane.PeekReadyAtEnd(out readyItem, out readyMeta) && readyItem == 101, "in-scope reaches end of belt");
            bool deliveredInScope = machineIn.CanAccept(readyItem, readyMeta) && machineIn.TryPush(readyItem, 1, readyMeta) > 0;
            AssertTrue(deliveredInScope, "belt delivers in-scope item to machine");
            if (deliveredInScope)
            {
                int consumed;
                lane.TryConsumeAtEnd(out consumed);
            }
            AssertTrue(lane.Count == 0 && stored == 1, "in-scope leaves belt and enters storage");
        }

        private static void TestSplitterCanRouteToAnyConnectedOutputRejectsUnroutable()
        {
            ConveyorSplitterRouter router = new ConveyorSplitterRouter();
            AssertFalse(router.CanRouteToAnyConnectedOutput(0, true, true, true), "item 0 unroutable");
            AssertFalse(router.CanRouteToAnyConnectedOutput(100, false, false, false), "all disconnected unroutable");
            AssertTrue(router.CanRouteToAnyConnectedOutput(100, true, false, false), "straight connected routable");

            // Left filter matched, but left disconnected -> must reject at input so item stays on belt
            router.LeftFilterItemIndex = 50;
            AssertFalse(router.CanRouteToAnyConnectedOutput(50, true, false, true), "filtered item rejected when matching side disconnected");
            AssertTrue(router.CanRouteToAnyConnectedOutput(50, false, true, false), "filtered item accepted when matching side connected");

            // Straight disconnected & both side ports filtered to other items -> unmatched item has no route
            router.RightFilterItemIndex = 60;
            AssertFalse(router.CanRouteToAnyConnectedOutput(999, false, true, true), "unmatched item rejected when straight disconnected and sides filtered");
            AssertTrue(router.CanRouteToAnyConnectedOutput(999, true, true, true), "unmatched item accepted when straight connected");
            AssertTrue(router.CanRouteToAnyConnectedOutput(60, false, false, true), "right-filtered item accepted when right connected");
        }

        private static void TestAllMachineLogicsRejectOutOfScopeWithoutStoring()
        {
            const string bogus = "IR_Test_NonExistent_OutOfScope_Item";

            // 1. AutoAssemblerLogic
            AutoAssemblerLogic assembler = new AutoAssemblerLogic();
            assembler.EnsureValidSelection();
            AssertFalse(assembler.IsItemInProcessingScope(bogus), "AutoAssembler rejects bogus item scope");
            AssertFalse(assembler.CanAcceptInput(bogus), "AutoAssembler CanAcceptInput rejects bogus");
            AssertTrue(assembler.TryInsertInput(bogus, 5) == 0 && assembler.GetInputCount(bogus) == 0, "AutoAssembler stores nothing");

            // 2. BiofuelFactoryLogic
            BiofuelFactoryConfig bioCfg = GameConfigStore.GetBiofuelFactoryConfig();
            BiofuelFactoryLogic bio = new BiofuelFactoryLogic();
            AssertFalse(BiofuelFactoryLogic.IsItemInProcessingScope(bogus, bioCfg), "BiofuelFactory rejects bogus item scope");
            AssertFalse(bio.CanAcceptInput(bogus, bioCfg), "BiofuelFactory CanAcceptInput rejects bogus");
            AssertFalse(bio.TryInsertInput(bogus, bioCfg), "BiofuelFactory TryInsertInput rejects bogus");
            AssertNear(bio.BiomassUnits, 0f, 1e-4f, "BiofuelFactory biomass untouched");
            AssertNear(bio.HoneyUnits, 0f, 1e-4f, "BiofuelFactory honey untouched");

            // 3. TrashCompactorLogic
            TrashCompactorLogic compactor = new TrashCompactorLogic();
            AssertFalse(compactor.CanAcceptItem(bogus, 1), "TrashCompactor rejects bogus");
            AssertTrue(compactor.TryInsertItem(bogus, 5) == 0 && compactor.InputPoints == 0, "TrashCompactor points untouched");

            // 4. DroneTradingStationLogic
            DroneTradingStationLogic trader = new DroneTradingStationLogic();
            AssertFalse(trader.IsCurrencyItem(bogus), "DroneTradingStation rejects non-currency");
            AssertFalse(trader.CanAcceptCurrency(bogus, 1), "DroneTradingStation CanAcceptCurrency rejects non-currency");
            AssertTrue(trader.TryInsertCurrency(bogus, 5) == 0 && trader.CurrencyCount == 0, "DroneTradingStation currency untouched");

            // 5. SupercomputerLogic
            SupercomputerLogic sc = new SupercomputerLogic(100f, 16);
            AssertFalse(sc.CanAcceptBoardItem(bogus, 1), "Supercomputer rejects bogus");
            AssertFalse(sc.TryPushBoards(bogus, 1), "Supercomputer TryPushBoards rejects bogus");
            AssertTrue(sc.BufferedBoards == 0 && sc.BufferedAdvancedChips == 0, "Supercomputer buffers untouched");

            // 6. FarmBotStationLogic
            FarmBotStationLogic farm = new FarmBotStationLogic();
            AssertFalse(farm.CanAcceptSeedInput(999, false), "FarmBot rejects non-plantable seed");
            AssertFalse(farm.TryPushSeedInput(999, null, false), "FarmBot TryPushSeedInput rejects non-plantable");
            farm.FilterSeedItemIndex = 101;
            AssertFalse(farm.CanAcceptSeedInput(202, true), "FarmBot rejects seed not matching filter");
            AssertFalse(farm.TryPushSeedInput(202, null, true), "FarmBot TryPushSeedInput rejects unfiltered seed");
            AssertTrue(farm.SeedCount == 0, "FarmBot seed buffer untouched");

            // 7. StorageHopperLogic
            StorageHopperLogic hopper = new StorageHopperLogic();
            hopper.Mode = HopperTransferMode.Insert;
            hopper.FilterItemIndex = 101;
            int chestAccepted = 0;
            IItemPortHandler chest = new DelegateItemPortHandler(
                canAcceptMeta: delegate(int idx, string meta) { return true; },
                tryPushMeta: delegate(int idx, int cnt, string meta) { chestAccepted += cnt; return cnt; });
            AssertFalse(hopper.CanAcceptExternalInput(202, chest), "StorageHopper rejects out-of-filter input");
            AssertTrue(hopper.TryAcceptExternalInput(202, 1, chest) == 0, "StorageHopper TryAcceptExternalInput rejects out-of-filter");
            AssertTrue(hopper.BufferedItemIndex == 0 && chestAccepted == 0, "StorageHopper buffer and chest untouched");
        }

        private static void TestDigitalStorageConfigAndCodec()
        {
            LoadRealConfigForTests();
            DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
            AssertTrue(cfg != null, "machines.json -> digitalStorage loaded");
            AssertNear(cfg.DriveBasePowerW, 40f, 0.01f, "DriveBasePowerW");
            AssertNear(cfg.DrivePerDiskPowerW, 10f, 0.01f, "DrivePerDiskPowerW");
            AssertNear(cfg.BusBasePowerW, 25f, 0.01f, "BusBasePowerW");
            AssertNear(cfg.DriveWirelessRangeM, 45f, 0.01f, "DriveWirelessRangeM");
            AssertNear(cfg.BusWirelessRangeM, 120f, 0.01f, "BusWirelessRangeM");
            AssertTrue(cfg.Disk1KMaxItems == 1024 && cfg.Disk1KMaxTypes == 16, "1K capacity");
            AssertTrue(cfg.Disk4KMaxItems == 4096 && cfg.Disk4KMaxTypes == 32, "4K capacity");
            AssertTrue(cfg.Disk16KMaxItems == 16384 && cfg.Disk16KMaxTypes == 64, "16K capacity");
            AssertNear(cfg.StateBroadcastThrottleSeconds, 0.5f, 0.01f, "StateBroadcastThrottleSeconds");

            // Tier <-> ItemIndex mapping & anti-nesting helper
            AssertTrue(StorageDiskCodec.IsStorageDiskItem(StorageDiskCodec.ItemIndexDisk1K), "1K is disk item");
            AssertTrue(StorageDiskCodec.IsStorageDiskItem(StorageDiskCodec.ItemIndexDisk4K), "4K is disk item");
            AssertTrue(StorageDiskCodec.IsStorageDiskItem(StorageDiskCodec.ItemIndexDisk16K), "16K is disk item");
            AssertFalse(StorageDiskCodec.IsStorageDiskItem(101), "regular item is not disk");
            AssertTrue(StorageDiskCodec.GetTierForItemIndex(29061) == 1, "29061 -> tier 1");
            AssertTrue(StorageDiskCodec.GetTierForItemIndex(29062) == 2, "29062 -> tier 2");
            AssertTrue(StorageDiskCodec.GetTierForItemIndex(29063) == 3, "29063 -> tier 3");
            AssertTrue(StorageDiskCodec.GetItemIndexForTier(1) == 29061, "tier 1 -> 29061");
            AssertTrue(StorageDiskCodec.GetItemIndexForTier(2) == 29062, "tier 2 -> 29062");
            AssertTrue(StorageDiskCodec.GetItemIndexForTier(3) == 29063, "tier 3 -> 29063");

            // Empty / null payload handling
            StorageDiskData emptyDisk;
            AssertFalse(StorageDiskCodec.TryDeserialize(null, out emptyDisk), "null without fallback tier fails");
            AssertTrue(StorageDiskCodec.TryDeserialize(null, StorageDiskCodec.Tier1K, out emptyDisk) && emptyDisk != null, "null with fallback creates empty 1K disk");
            AssertTrue(emptyDisk.Tier == 1 && emptyDisk.MaxItems == 1024 && emptyDisk.MaxTypes == 16 && emptyDisk.TotalItems == 0, "empty 1K stats");
            AssertTrue(StorageDiskCodec.Serialize(emptyDisk) == "IRME1|1|", "empty serialize format");

            StorageDiskData emptyFromHeader;
            AssertTrue(StorageDiskCodec.TryDeserialize("IRME1|2|", out emptyFromHeader) && emptyFromHeader.Tier == 2 && emptyFromHeader.MaxItems == 4096, "empty 4K header deserializes");

            // Round-trip with plain items and IRG2 metadata (contains '|', ';', '=', UTF-8)
            StorageDiskData src = StorageDiskCodec.CreateEmptyDisk(StorageDiskCodec.Tier4K, cfg);
            string geneMeta = "IRG2|v=2;s=FastGrowth:2|lbl=速生";
            AssertTrue(src.TryInsert(101, 25, "") == 25, "insert plain item");
            AssertTrue(src.TryInsert(202, 7, geneMeta) == 7, "insert meta item");
            AssertTrue(src.TryInsert(202, 3, null) == 3, "insert same itemId with empty meta as separate key");

            string encoded = StorageDiskCodec.Serialize(src);
            AssertTrue(encoded.StartsWith("IRME1|2|", StringComparison.Ordinal), "serialized prefix and tier");

            StorageDiskData decoded;
            AssertTrue(StorageDiskCodec.TryDeserialize(encoded, 0, cfg, out decoded) && decoded != null, "round-trip deserialize succeeds");
            AssertTrue(decoded.Tier == 2 && decoded.TotalItems == 35 && decoded.UsedTypes == 3, "round-trip totals match");
            AssertTrue(decoded.GetCount(101, "") == 25, "plain item count restored");
            AssertTrue(decoded.GetCount(202, geneMeta) == 7, "metadata item count & exact IRG2 payload restored");
            AssertTrue(decoded.GetCount(202, "") == 3, "same itemId empty-meta key kept distinct");

            // Fast summary parser
            StorageDiskSummary sum = StorageDiskCodec.ParseSummary(encoded, 0, cfg);
            AssertTrue(sum.IsValid && sum.Tier == 2 && sum.TotalItems == 35 && sum.MaxItems == 4096 && sum.UsedTypes == 3 && sum.MaxTypes == 32, "fast summary matches");
            StorageDiskSummary emptySum = StorageDiskCodec.ParseSummary("", StorageDiskCodec.Tier16K, cfg);
            AssertTrue(emptySum.IsValid && emptySum.Tier == 3 && emptySum.TotalItems == 0 && emptySum.MaxItems == 16384 && emptySum.UsedTypes == 0 && emptySum.MaxTypes == 64, "empty summary valid");

            // Corrupt / malformed payloads never throw
            StorageDiskData bad;
            AssertFalse(StorageDiskCodec.TryDeserialize("GARBAGE", out bad), "garbage header rejected");
            AssertFalse(StorageDiskCodec.TryDeserialize("IRME2|1|101:5", out bad), "wrong prefix rejected");
            AssertFalse(StorageDiskCodec.TryDeserialize("IRME1|9|101:5", out bad), "invalid tier rejected");
            AssertFalse(StorageDiskCodec.TryDeserialize("IRME1|1|badentry", out bad), "all-corrupt body rejected");
            AssertFalse(StorageDiskCodec.TryDeserialize("IRME1|1|101:5:!!!notbase64!!!", out bad), "bad base64 rejected");
            AssertFalse(StorageDiskCodec.TryDeserialize("IRME1|1|29061:1", out bad), "disk-in-disk entry rejected");
            AssertFalse(StorageDiskCodec.ParseSummary("GARBAGE", 0).IsValid, "corrupt summary invalid");
            AssertFalse(StorageDiskCodec.ParseSummary("IRME1|1|29062:1", 0).IsValid, "disk-in-disk summary invalid");

            // Partial recovery skips bad entry while preserving valid siblings
            int rejected;
            AssertTrue(StorageDiskCodec.TryDeserialize("IRME1|1|101:4,corrupt,-1:5,29061:1,102:6", 0, cfg, out decoded, out rejected), "partial recovery succeeds");
            AssertTrue(rejected == 3 && decoded.UsedTypes == 2 && decoded.TotalItems == 10, "3 bad entries skipped, 2 valid kept");
            AssertTrue(decoded.GetCount(101, "") == 4 && decoded.GetCount(102, "") == 6, "valid siblings preserved");
        }

        private static void TestDigitalStorageDiskCapsAndAntiNesting()
        {
            StorageDiskData disk = new StorageDiskData(StorageDiskCodec.Tier1K, 10, 2);
            AssertFalse(disk.CanAccept(0, ""), "rejects itemIndex 0");
            AssertFalse(disk.CanAccept(-5, ""), "rejects negative itemIndex");
            AssertFalse(disk.CanAccept(StorageDiskCodec.ItemIndexDisk1K, ""), "rejects 1K disk nesting");
            AssertFalse(disk.CanAccept(StorageDiskCodec.ItemIndexDisk4K, ""), "rejects 4K disk nesting");
            AssertFalse(disk.CanAccept(StorageDiskCodec.ItemIndexDisk16K, ""), "rejects 16K disk nesting");
            AssertTrue(disk.TryInsert(StorageDiskCodec.ItemIndexDisk1K, 1, "") == 0, "TryInsert rejects disk-in-disk");

            // Type cap enforcement
            AssertTrue(disk.GetAcceptableCount(101, "") == 10, "empty disk accepts 10");
            AssertTrue(disk.TryInsert(101, 4, "") == 4, "insert type 1");
            AssertTrue(disk.TryInsert(102, 2, "IRG2|a") == 2, "insert type 2");
            AssertTrue(disk.UsedTypes == 2 && disk.RemainingTypes == 0 && disk.RemainingItems == 4, "caps tracked");
            AssertFalse(disk.CanAccept(103, ""), "new type rejected at type cap");
            AssertFalse(disk.CanAccept(102, "IRG2|b"), "same itemIndex with different meta is a new type and rejected");
            AssertTrue(disk.TryInsert(103, 1, "") == 0, "TryInsert rejects new type at cap");

            // Existing type still accepted up to item cap
            AssertTrue(disk.CanAccept(101, ""), "existing type still accepted");
            AssertTrue(disk.GetAcceptableCount(101, "") == 4, "acceptable count clamped to RemainingItems");
            AssertTrue(disk.TryInsert(101, 99, "") == 4, "insert clamped to remaining 4 items");
            AssertTrue(disk.TotalItems == 10 && disk.RemainingItems == 0, "disk full");
            AssertNear(disk.FillRatio, 1.0f, 0.001f, "fill ratio 1.0 when full");
            AssertFalse(disk.CanAccept(101, ""), "full disk rejects even existing type");

            // Peek match wildcard & filtered
            StorageItemKey peekKey;
            int peekCnt;
            AssertTrue(disk.TryPeekMatch(0, out peekKey, out peekCnt) && peekKey.ItemIndex == 101 && peekCnt == 8, "wildcard peek finds first entry");
            AssertTrue(disk.TryPeekMatch(102, out peekKey, out peekCnt) && peekKey.ExclusiveString == "IRG2|a" && peekCnt == 2, "filtered peek finds meta entry");
            AssertFalse(disk.TryPeekMatch(999, out peekKey, out peekCnt), "filtered peek returns false on miss");

            // Clone independence
            StorageDiskData clone = disk.Clone();
            AssertTrue(clone.TryExtract(101, 5, "") == 5 && clone.GetCount(101, "") == 3, "extract from clone");
            AssertTrue(disk.GetCount(101, "") == 8, "original untouched after clone mutation");

            // Extract frees type slot when stack reaches zero
            AssertTrue(disk.TryExtract(102, 10, "IRG2|a") == 2, "extract clamps to existing count");
            AssertTrue(disk.UsedTypes == 1 && disk.RemainingTypes == 1 && disk.RemainingItems == 2, "type slot freed on empty stack");
            AssertTrue(disk.CanAccept(103, ""), "new type allowed after slot freed");

            // SnapshotEntries
            List<StorageItemEntry> entries = new List<StorageItemEntry>();
            disk.SnapshotEntries(entries);
            AssertTrue(entries.Count == 1 && entries[0].Key.ItemIndex == 101 && entries[0].Count == 8, "snapshot matches remaining entry");
        }

        private static void TestDigitalStorageDriveLogic()
        {
            DigitalStorageDriveLogic drive = new DigitalStorageDriveLogic();
            AssertTrue(drive.IsEnabled, "drive enabled by default");
            AssertTrue(drive.OccupiedBayCount == 0 && drive.FindFirstEmptyBay() == 0, "empty drive starts at bay 0");
            AssertNear(drive.ComputePowerDemandW(40f, 10f), 40f, 0.01f, "empty drive consumes base power");

            StorageDiskData d0 = StorageDiskCodec.CreateEmptyDisk(StorageDiskCodec.Tier1K);
            StorageDiskData d2 = StorageDiskCodec.CreateEmptyDisk(StorageDiskCodec.Tier4K);
            d0.TryInsert(101, 15, "");
            d2.TryInsert(202, 5, "IRG2|gene=1");

            AssertFalse(drive.TryInsertDisk(-1, d0), "negative bay rejected");
            AssertFalse(drive.TryInsertDisk(DigitalStorageDriveLogic.BayCount, d0), "bay >= 6 rejected");
            AssertFalse(drive.TryInsertDisk(0, null), "null disk rejected");
            AssertTrue(drive.TryInsertDisk(0, d0), "insert bay 0");
            AssertFalse(drive.TryInsertDisk(0, d2), "occupied bay rejected");
            AssertTrue(drive.FindFirstEmptyBay() == 1, "first empty bay is 1");
            AssertTrue(drive.TryInsertDisk(2, d2), "insert bay 2");
            AssertTrue(drive.OccupiedBayCount == 2 && drive.HasDisk(0) && !drive.HasDisk(1) && drive.HasDisk(2), "bay occupancy tracked");
            AssertTrue(drive.TotalItems == 20 && drive.TotalCapacity == 1024 + 4096 && drive.UsedTypes == 2 && drive.TotalTypeCapacity == 16 + 32, "drive aggregates match");
            AssertNear(drive.ComputePowerDemandW(40f, 10f), 60f, 0.01f, "2 occupied bays = 40 + 20W");

            drive.IsEnabled = false;
            AssertNear(drive.ComputePowerDemandW(40f, 10f), 0f, 0.01f, "disabled drive draws 0W");
            drive.IsEnabled = true;

            // State dict round-trip
            Dictionary<string, string> state = new Dictionary<string, string>(StringComparer.Ordinal);
            drive.WriteStateDict(state);
            AssertTrue(state.ContainsKey("en") && state.ContainsKey("b0") && !state.ContainsKey("b1") && state.ContainsKey("b2"), "state dict keys");

            DigitalStorageDriveLogic restored = new DigitalStorageDriveLogic();
            restored.TryInsertDisk(1, StorageDiskCodec.CreateEmptyDisk(StorageDiskCodec.Tier1K)); // should be cleared by ReadStateDict
            restored.ReadStateDict(state);
            AssertTrue(restored.IsEnabled && restored.OccupiedBayCount == 2 && !restored.HasDisk(1), "restored clears missing bay");
            AssertTrue(restored.GetBayDisk(0).GetCount(101, "") == 15, "bay 0 restored");
            AssertTrue(restored.GetBayDisk(2).GetCount(202, "IRG2|gene=1") == 5, "bay 2 meta restored");

            // Disabled flag round-trip
            drive.IsEnabled = false;
            state.Clear();
            drive.WriteStateDict(state);
            restored.ReadStateDict(state);
            AssertFalse(restored.IsEnabled, "disabled state restored");

            // Eject
            StorageDiskData ejected;
            AssertFalse(drive.TryEjectDisk(1, out ejected), "eject empty bay fails");
            AssertTrue(drive.TryEjectDisk(0, out ejected) && ejected == d0 && !drive.HasDisk(0), "eject bay 0 succeeds");
            AssertTrue(drive.FindFirstEmptyBay() == 0, "bay 0 available again");
        }

        private static void TestDigitalStorageNetworkLogic()
        {
            DigitalStorageDriveLogic driveA = new DigitalStorageDriveLogic();
            DigitalStorageDriveLogic driveB = new DigitalStorageDriveLogic();
            DigitalStorageDriveLogic driveOff = new DigitalStorageDriveLogic();
            driveOff.IsEnabled = false;

            StorageDiskData disk1K = new StorageDiskData(StorageDiskCodec.Tier1K, 10, 4);
            StorageDiskData disk4K = new StorageDiskData(StorageDiskCodec.Tier4K, 100, 8);
            StorageDiskData disk1KSecond = new StorageDiskData(StorageDiskCodec.Tier1K, 10, 4);
            StorageDiskData diskOff = new StorageDiskData(StorageDiskCodec.Tier16K, 500, 16);

            disk1K.TryInsert(101, 4, "");     // existing small stack on 1K
            diskOff.TryInsert(999, 50, "");   // on disabled drive, must be ignored

            driveA.TryInsertDisk(0, disk1K);
            driveA.TryInsertDisk(1, disk4K);
            driveB.TryInsertDisk(0, disk1KSecond);
            driveOff.TryInsertDisk(0, diskOff);

            List<DigitalStorageDriveLogic> net = new List<DigitalStorageDriveLogic>();
            net.Add(driveA);
            net.Add(driveB);
            net.Add(driveOff);

            bool mutated;
            // Disk-in-disk rejected at network level
            AssertFalse(DigitalStorageNetworkLogic.CanAccept(net, StorageDiskCodec.ItemIndexDisk1K, ""), "network rejects disk-in-disk");
            AssertTrue(DigitalStorageNetworkLogic.TryInsert(net, StorageDiskCodec.ItemIndexDisk1K, 1, "", out mutated) == 0 && !mutated, "network TryInsert rejects disk-in-disk");

            // Insert existing key 101 -> consolidates onto disk1K first (fills 6), then spills remaining 9 onto highest-tier disk4K
            int inserted101 = DigitalStorageNetworkLogic.TryInsert(net, 101, 15, "", out mutated);
            AssertTrue(inserted101 == 15 && mutated, "split insert total 15");
            AssertTrue(disk1K.GetCount(101, "") == 10, "disk1K consolidated to full (4+6=10)");
            AssertTrue(disk4K.GetCount(101, "") == 9, "overflow spilled onto highest-tier disk4K");
            AssertTrue(disk1KSecond.GetCount(101, "") == 0, "lower-tier disk1KSecond untouched");

            // Insert brand-new key 202 -> prefers highest-tier disk4K
            int inserted202 = DigitalStorageNetworkLogic.TryInsert(net, 202, 5, "IRG2|x", out mutated);
            AssertTrue(inserted202 == 5 && mutated && disk4K.GetCount(202, "IRG2|x") == 5, "new key routed to highest-tier disk4K");

            // Summary: totalDisks ignores disabled driveOff; usedTypeSlots=3, distinctTypes=2 (101 appears on 2 disks)
            int totalItems, totalCap, usedSlots, totalSlots, distinctTypes, totalDisks;
            DigitalStorageNetworkLogic.ComputeSummary(net, out totalItems, out totalCap, out usedSlots, out totalSlots, out distinctTypes, out totalDisks);
            AssertTrue(totalDisks == 3, "3 online disks");
            AssertTrue(totalItems == 24 && totalCap == 120, "pooled items/capacity");
            AssertTrue(usedSlots == 3 && totalSlots == 16 && distinctTypes == 2, "usedTypeSlots=3 vs distinctTypes=2");

            int sumItems5, sumCap5, sumUsed5, sumSlots5, sumDisks5;
            DigitalStorageNetworkLogic.ComputeSummary(net, out sumItems5, out sumCap5, out sumUsed5, out sumSlots5, out sumDisks5);
            AssertTrue(sumItems5 == 24 && sumCap5 == 120 && sumUsed5 == 3 && sumSlots5 == 16 && sumDisks5 == 3, "6-arg ComputeSummary matches");

            // ContainsItemIndex respects disabled drive
            AssertTrue(DigitalStorageNetworkLogic.ContainsItemIndex(net, 101), "contains 101");
            AssertTrue(DigitalStorageNetworkLogic.ContainsItemIndex(net, 202), "contains 202");
            AssertFalse(DigitalStorageNetworkLogic.ContainsItemIndex(net, 999), "ignores disabled drive item 999");

            // BuildMergedSnapshot merges identical keys across disks & sorts deterministically
            List<StorageItemEntry> snap = new List<StorageItemEntry>();
            DigitalStorageNetworkLogic.BuildMergedSnapshot(net, snap);
            AssertTrue(snap.Count == 2, "merged snapshot has 2 distinct entries");
            AssertTrue(snap[0].Key.ItemIndex == 101 && snap[0].Count == 19, "101 merged (10+9=19)");
            AssertTrue(snap[1].Key.ItemIndex == 202 && snap[1].Key.ExclusiveString == "IRG2|x" && snap[1].Count == 5, "202 preserved with meta");

            // Extract drains SMALLEST stack first (disk4K has 9 < disk1K has 10) -> frees type slot on disk4K first!
            int extracted = DigitalStorageNetworkLogic.TryExtract(net, 101, 11, "", out mutated);
            AssertTrue(extracted == 11 && mutated, "cross-disk extract pulled 11");
            AssertTrue(disk4K.GetCount(101, "") == 0, "smallest stack (9 on disk4K) drained completely first");
            AssertTrue(disk1K.GetCount(101, "") == 8, "remainder (2) drawn from disk1K");

            // Hopper peek & pull with filter and wildcard
            StorageItemKey peekKey;
            AssertTrue(DigitalStorageNetworkLogic.TryPeekForHopper(net, 202, out peekKey) && peekKey.ItemIndex == 202 && peekKey.ExclusiveString == "IRG2|x", "hopper filtered peek");
            AssertFalse(DigitalStorageNetworkLogic.TryPeekForHopper(net, 999, out peekKey), "hopper peek ignores disabled drive");

            StorageItemKey pulledKey;
            int pulledCnt;
            AssertTrue(DigitalStorageNetworkLogic.TryPullForHopper(net, 0, 3, out pulledKey, out pulledCnt, out mutated), "hopper wildcard pull");
            AssertTrue(mutated && pulledKey.ItemIndex == 101 && pulledCnt == 3 && disk1K.GetCount(101, "") == 5, "hopper pulled 3x101");

            AssertTrue(DigitalStorageNetworkLogic.TryPullForHopper(net, 202, 10, out pulledKey, out pulledCnt, out mutated), "hopper filtered pull clamps");
            AssertTrue(mutated && pulledKey.ItemIndex == 202 && pulledKey.ExclusiveString == "IRG2|x" && pulledCnt == 5, "hopper pulled all 5 meta items");
            AssertFalse(DigitalStorageNetworkLogic.ContainsItemIndex(net, 202), "202 fully drained");
        }

        private static void TestDigitalStorageMultiShipWirelessAnchorIsolation()
        {
            List<DigitalStorageAnchorCandidate> candidates = new List<DigitalStorageAnchorCandidate>();
            // Index 0: Ship 1 online Bus only 5m away (best ratio overall if ship isolation were missing!)
            candidates.Add(new DigitalStorageAnchorCandidate
            {
                ShipId = 1,
                IsBus = true,
                IsOnline = true,
                HasPower = true,
                IsTripped = false,
                DistanceM = 5f,
                MaxRangeM = 120f
            });
            // Index 1: Ship 0 online Drive 30m away (ratio 30/45 = 0.67)
            candidates.Add(new DigitalStorageAnchorCandidate
            {
                ShipId = 0,
                IsBus = false,
                IsOnline = true,
                HasPower = true,
                IsTripped = false,
                DistanceM = 30f,
                MaxRangeM = 45f
            });
            // Index 2: Ship 0 online Bus 60m away (ratio 60/120 = 0.50 -> better than Drive on Ship 0)
            candidates.Add(new DigitalStorageAnchorCandidate
            {
                ShipId = 0,
                IsBus = true,
                IsOnline = true,
                HasPower = true,
                IsTripped = false,
                DistanceM = 60f,
                MaxRangeM = 120f
            });
            // Index 3: Ship 2 unpowered Drive 2m away
            candidates.Add(new DigitalStorageAnchorCandidate
            {
                ShipId = 2,
                IsBus = false,
                IsOnline = false,
                HasPower = false,
                IsTripped = false,
                DistanceM = 2f,
                MaxRangeM = 45f
            });
            // Index 4: Ship 3 online Drive out of range (80m > 45m)
            candidates.Add(new DigitalStorageAnchorCandidate
            {
                ShipId = 3,
                IsBus = false,
                IsOnline = true,
                HasPower = true,
                IsTripped = false,
                DistanceM = 80f,
                MaxRangeM = 45f
            });

            int selected;
            string failKey;

            // Player on Ship 0 must pick Ship 0's Bus (index 2), NEVER Ship 1's closer Bus (index 0)
            AssertTrue(DigitalStorageNetworkLogic.SelectBestWirelessAnchor(candidates, 0, out selected, out failKey), "Ship 0 finds own anchor");
            AssertTrue(selected == 2, "Ship 0 picks own best-ratio Bus (index 2), not Ship 1 (index 0)");

            // Player on Ship 1 picks Ship 1's Bus (index 0)
            AssertTrue(DigitalStorageNetworkLogic.SelectBestWirelessAnchor(candidates, 1, out selected, out failKey), "Ship 1 finds own anchor");
            AssertTrue(selected == 0, "Ship 1 picks index 0");

            // Player on Ship 2 (only unpowered node) gets me.toast.no_power, never falls back to Ship 0/1
            AssertFalse(DigitalStorageNetworkLogic.SelectBestWirelessAnchor(candidates, 2, out selected, out failKey), "Ship 2 cannot hijack Ship 0/1");
            AssertTrue(failKey == "me.toast.no_power", "Ship 2 reports no_power");

            // Player on Ship 3 (own drive out of range) gets me.toast.out_of_range, never falls back to Ship 0/1
            AssertFalse(DigitalStorageNetworkLogic.SelectBestWirelessAnchor(candidates, 3, out selected, out failKey), "Ship 3 out-of-range does not leak");
            AssertTrue(failKey == "me.toast.out_of_range", "Ship 3 reports out_of_range");

            // Player on Ship 4 (no nodes on Ship 4) gets me.toast.offline
            AssertFalse(DigitalStorageNetworkLogic.SelectBestWirelessAnchor(candidates, 4, out selected, out failKey), "Ship 4 empty returns false");
            AssertTrue(failKey == "me.toast.offline", "Ship 4 reports offline");
        }

        private static void TestDigitalStorageShipSnapshotRemapper()
        {
            StorageDiskData disk = StorageDiskCodec.CreateEmptyDisk(StorageDiskCodec.Tier4K);
            disk.TryInsert(101, 250, "");
            disk.TryInsert(202, 7, "IRG2|Y=3");
            string payload = StorageDiskCodec.Serialize(disk);
            string escapedPayload = payload.Replace("%", "%25").Replace("|", "%7C").Replace(";", "%3B").Replace("=", "%3D");

            string src =
                "VERSION=2\n" +
                "MACHINE|MEDRV|5001|1.5|0|3.0|en=1;b0=" + escapedPayload + "\n" +
                "MACHINE|MEBUS|5002|4.5|0|3.0|en=1\n" +
                "LINK|30|5001|0|1.5|0|3.0|31|5002|0|4.5|0|3.0\n";

            Dictionary<uint, uint> map = new Dictionary<uint, uint>();
            map[5001u] = 9001u;
            map[5002u] = 9002u;

            string remapped = ShipSnapshotRemapper.RemapSnapshot(src, map, "s2");
            AssertTrue(remapped.IndexOf("MACHINE|MEDRV|9001|1.5|0|3.0|en=1;b0=" + escapedPayload, StringComparison.Ordinal) >= 0,
                "MEDRV index remapped and disk payload preserved intact");
            AssertTrue(remapped.IndexOf("MACHINE|MEBUS|9002|4.5|0|3.0|en=1", StringComparison.Ordinal) >= 0,
                "MEBUS index remapped");
            AssertTrue(remapped.IndexOf("LINK|30|9001|0|1.5|0|3.0|31|9002|0|4.5|0|3.0", StringComparison.Ordinal) >= 0,
                "MEDRV-MEBUS power link remapped");
        }

        private static void TestDigitalDataGraphIsolationAndAdjacency()
        {
            // Two separate ME data networks on the SAME electrical grid (ElectricalGridId = 0)
            // must stay 100% data-isolated (different NetworkId).
            MeGraphNodeInput[] nodes = new MeGraphNodeInput[]
            {
                // Net A: Drive (0,0,0) sitting over Floor Cable (0,0,0) -> adjacent Floor Cable (1.5,0,0) -> Terminal (3.0,0,0)
                new MeGraphNodeInput { Index = 0, ObjectIndex = 1, Kind = MeNodeKind.Drive, ShipId = 0, IsEnabled = true, LocalX = 0f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 50f, CanActAsPowerFeed = true, ElectricalGridId = 0 },
                new MeGraphNodeInput { Index = 1, ObjectIndex = 2, Kind = MeNodeKind.DataCable, ShipId = 0, IsEnabled = true, IsWallCable = false, LocalX = 0f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 0f, CanActAsPowerFeed = false, ElectricalGridId = -1 },
                new MeGraphNodeInput { Index = 2, ObjectIndex = 3, Kind = MeNodeKind.DataCable, ShipId = 0, IsEnabled = true, IsWallCable = false, LocalX = 1.5f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 0f, CanActAsPowerFeed = false, ElectricalGridId = -1 },
                new MeGraphNodeInput { Index = 3, ObjectIndex = 4, Kind = MeNodeKind.Terminal, ShipId = 0, IsEnabled = true, LocalX = 3.0f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 15f, CanActAsPowerFeed = true, ElectricalGridId = -1 },

                // Net B: Drive (10,0,0) orthogonally touching Bus (11.5,0,0), diagonal Terminal (11.5,0,1.5) NOT touching Drive directly
                // Wait: Bus (11.5,0,0) DOES orthogonally touch Terminal (11.5,0,1.5). Let's put Net C diagonally at (13.0,0,1.5) to test no diagonal leak.
                new MeGraphNodeInput { Index = 4, ObjectIndex = 5, Kind = MeNodeKind.Drive, ShipId = 0, IsEnabled = true, LocalX = 10f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 40f, CanActAsPowerFeed = true, ElectricalGridId = 0 },
                new MeGraphNodeInput { Index = 5, ObjectIndex = 6, Kind = MeNodeKind.Bus, ShipId = 0, IsEnabled = true, LocalX = 11.5f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 25f, CanActAsPowerFeed = false, ElectricalGridId = -1 },

                // Isolated diagonal node (13.0,0,1.5) from Bus (11.5,0,0) -> MUST NOT connect
                new MeGraphNodeInput { Index = 6, ObjectIndex = 7, Kind = MeNodeKind.Terminal, ShipId = 0, IsEnabled = true, LocalX = 13.0f, LocalY = 0f, LocalZ = 1.5f, SelfPowerDemandW = 15f, CanActAsPowerFeed = false, ElectricalGridId = -1 },

                // Ship 1 overlapping at exact same coords as Net A -> MUST stay isolated by ShipId
                new MeGraphNodeInput { Index = 7, ObjectIndex = 8, Kind = MeNodeKind.Drive, ShipId = 1, IsEnabled = true, LocalX = 0f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 40f, CanActAsPowerFeed = false, ElectricalGridId = -1 }
            };

            ElectricalGridSummary[] grids = new ElectricalGridSummary[]
            {
                new ElectricalGridSummary { HasActiveSupply = true, HasAnyPowerSource = true, IsAlreadyTripped = false }
            };

            int compCount;
            MeNodeSolveResult[] res = DigitalDataNetworkGraphLogic.SolvePrePower(nodes, new MeFiberEdgeInput[0], grids, out compCount);
            AssertTrue(compCount == 4, "Expected 4 isolated ME components (NetA, NetB, Diag, Ship1), got " + compCount);
            AssertTrue(res[0].NetworkId == res[1].NetworkId && res[1].NetworkId == res[2].NetworkId && res[2].NetworkId == res[3].NetworkId, "Net A connected via floor cables");
            AssertNear(res[0].AssignedGridDemandW, 65f, 0.01f, "Net A Drive bills full 50+15=65W once");
            AssertTrue(res[4].NetworkId == res[5].NetworkId, "Net B Drive orthogonally touches Bus");
            AssertTrue(res[0].NetworkId != res[4].NetworkId, "Net A and Net B isolated despite sharing ElectricalGridId=0");
            AssertNear(res[4].AssignedGridDemandW, 65f, 0.01f, "Net B Drive bills full 40+25=65W once");
            AssertTrue(res[6].NetworkId != res[5].NetworkId, "Diagonal machine does not connect");
            AssertTrue(res[7].NetworkId != res[0].NetworkId, "Different ShipId does not connect even at identical local coords");

            // Add explicit fiber link bridging Net A (idx 3) to Diagonal node (idx 6), plus an illegal cross-ship fiber link (idx 0 -> idx 7)
            MeFiberEdgeInput[] fibers = new MeFiberEdgeInput[]
            {
                new MeFiberEdgeInput(3, 6),
                new MeFiberEdgeInput(0, 7)
            };
            res = DigitalDataNetworkGraphLogic.SolvePrePower(nodes, fibers, grids, out compCount);
            AssertTrue(compCount == 3, "Same-ship fiber merges Net A + Diag; cross-ship fiber ignored");
            AssertTrue(res[3].NetworkId == res[6].NetworkId, "Fiber connects Terminal to Diag node");
            AssertTrue(res[0].NetworkId != res[7].NetworkId, "Cross-ship fiber link rejected");
            AssertNear(res[0].AssignedGridDemandW, 80f, 0.01f, "Merged Net A + Diag bills 50+15+15=80W");
        }

        private static void TestDigitalDataGraphPooledPowerAndTrip()
        {
            // Single ME network with 3 feeds:
            // - Feed 0 on Grid 0 (energized)
            // - Feed 1 on Grid 1 (energized)
            // - Feed 2 on Grid 2 (dead stub, no power source)
            // Dead stub MUST NOT steal load; energized grids split exact total demand 50/50.
            MeGraphNodeInput[] nodes = new MeGraphNodeInput[]
            {
                new MeGraphNodeInput { Index = 0, Kind = MeNodeKind.Drive, ShipId = 0, IsEnabled = true, LocalX = 0f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 60f, CanActAsPowerFeed = true, ElectricalGridId = 0 },
                new MeGraphNodeInput { Index = 1, Kind = MeNodeKind.Terminal, ShipId = 0, IsEnabled = true, LocalX = 1.5f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 20f, CanActAsPowerFeed = true, ElectricalGridId = 1 },
                new MeGraphNodeInput { Index = 2, Kind = MeNodeKind.WirelessAp, ShipId = 0, IsEnabled = true, LocalX = 3.0f, LocalY = 0f, LocalZ = 0f, SelfPowerDemandW = 20f, CanActAsPowerFeed = true, ElectricalGridId = 2 }
            };
            ElectricalGridSummary[] grids = new ElectricalGridSummary[]
            {
                new ElectricalGridSummary { HasActiveSupply = true, HasAnyPowerSource = true, IsAlreadyTripped = false },
                new ElectricalGridSummary { HasActiveSupply = true, HasAnyPowerSource = true, IsAlreadyTripped = false },
                new ElectricalGridSummary { HasActiveSupply = false, HasAnyPowerSource = false, IsAlreadyTripped = false }
            };

            int compCount;
            MeNodeSolveResult[] pre = DigitalDataNetworkGraphLogic.SolvePrePower(nodes, null, grids, out compCount);
            AssertTrue(compCount == 1, "Single ME component");
            AssertNear(pre[0].AssignedGridDemandW, 50f, 0.01f, "Grid 0 gets half of 100W = 50W");
            AssertNear(pre[1].AssignedGridDemandW, 50f, 0.01f, "Grid 1 gets half of 100W = 50W");
            AssertNear(pre[2].AssignedGridDemandW, 0f, 0.01f, "Dead stub Grid 2 gets 0W");

            // Post-power: if Grid 0 is energized and Grid 1 tripped, whole ME network stays online (HasMePower=true, IsMeTripped=false)
            MeComponentPowerResult[] post = DigitalDataNetworkGraphLogic.SolvePostPower(
                nodes, pre, compCount, new bool[] { true, false, false }, new bool[] { false, true, false });
            AssertTrue(post[0].HasMePower && !post[0].IsMeTripped, "One healthy energized feed keeps whole ME net online");

            // Tier-2 tripped retention test: only tripped grid (no energized grids) keeps full 100W demand latched (zero 1-frame reset flicker)
            ElectricalGridSummary[] trippedOnlyGrids = new ElectricalGridSummary[]
            {
                new ElectricalGridSummary { HasActiveSupply = false, HasAnyPowerSource = true, IsAlreadyTripped = true },
                new ElectricalGridSummary { HasActiveSupply = false, HasAnyPowerSource = false, IsAlreadyTripped = false },
                new ElectricalGridSummary { HasActiveSupply = false, HasAnyPowerSource = false, IsAlreadyTripped = false }
            };
            MeNodeSolveResult[] preTrip = DigitalDataNetworkGraphLogic.SolvePrePower(nodes, null, trippedOnlyGrids, out compCount);
            AssertNear(preTrip[0].AssignedGridDemandW, 100f, 0.01f, "Tripped Tier-2 grid retains full 100W load");
            AssertNear(preTrip[1].AssignedGridDemandW, 0f, 0.01f, "Unpowered Tier-4 grid gets 0W");
            MeComponentPowerResult[] postTrip = DigitalDataNetworkGraphLogic.SolvePostPower(
                nodes, preTrip, compCount, new bool[] { false, false, false }, new bool[] { true, false, false });
            AssertTrue(!postTrip[0].HasMePower && postTrip[0].IsMeTripped, "ME net reports tripped when no healthy feed remains");
        }

        private static void TestDigitalStorageMeLinkRemapper()
        {
            string src =
                "VERSION=2\n" +
                "MACHINE|METRM|6001|0|0|0|en=1\n" +
                "MACHINE|MEWAP|6002|10|2|0|en=1\n" +
                "MELINK|3|6001|0|0|0|4|6002|10|2|0\n" +
                "MELINK|5|6003|1.5|0|0|1|9999|3|0|0\n";

            Dictionary<uint, uint> map = new Dictionary<uint, uint>();
            map[6001u] = 8101u;
            map[6002u] = 8102u;
            map[6003u] = 8103u;

            string remapped = ShipSnapshotRemapper.RemapSnapshot(src, map, "s9");
            AssertTrue(remapped.IndexOf("MACHINE|METRM|8101|0|0|0|en=1", StringComparison.Ordinal) >= 0, "METRM remapped");
            AssertTrue(remapped.IndexOf("MACHINE|MEWAP|8102|10|2|0|en=1", StringComparison.Ordinal) >= 0, "MEWAP remapped");
            AssertTrue(remapped.IndexOf("MELINK|3|8101|0|0|0|4|8102|10|2|0", StringComparison.Ordinal) >= 0, "MELINK both endpoints remapped");
            AssertTrue(remapped.IndexOf("MELINK|5|8103|1.5|0|0|1|0|3|0|0", StringComparison.Ordinal) >= 0, "MELINK unmapped endpoint zeroed cleanly");
        }

        private static void TestRadarScopeLut()
        {
            RadarScopeLut lut = RadarScopeLut.Shared384;
            int size = lut.Size;
            AssertTrue(size == 384, "Default scope size is 384");
            AssertTrue(lut.PixelFlags.Length == size * size, "PixelFlags length matches size^2");
            AssertTrue(lut.AngleQuantized.Length == size * size, "AngleQuantized length matches size^2");

            // Corners must be outside circle; center must be on crosshair grid
            AssertTrue(lut.PixelFlags[0] == RadarScopeLut.FlagOutside, "Top-left/bottom-left corner outside");
            AssertTrue(lut.PixelFlags[size - 1] == RadarScopeLut.FlagOutside, "Adjacent corner outside");
            int centerIdx = (size / 2) * size + (size / 2);
            AssertTrue(lut.PixelFlags[centerIdx] == RadarScopeLut.FlagGrid, "Center pixel is crosshair grid");

            // Circle mask symmetry
            int gridCount = 0;
            int insideCount = 0;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    byte f = lut.PixelFlags[y * size + x];
                    if (f == RadarScopeLut.FlagGrid) gridCount++;
                    else if (f == RadarScopeLut.FlagInside) insideCount++;
                    int mx = size - x;
                    if (mx >= 0 && mx < size)
                    {
                        byte fm = lut.PixelFlags[y * size + mx];
                        AssertTrue((f == RadarScopeLut.FlagOutside) == (fm == RadarScopeLut.FlagOutside), "Horizontal circle symmetry");
                    }
                }
            }
            AssertTrue(gridCount > 1000, "Grid mask contains rings and crosshairs");
            AssertTrue(insideCount > 50000, "Inside circle covers main scope area");

            // Quantized angle wrap-around accuracy
            ushort q0 = RadarScopeLut.QuantizeAngle(0f);
            ushort q2pi = RadarScopeLut.QuantizeAngle((float)(Math.PI * 2.0));
            AssertTrue(q0 == q2pi, "0 and 2*pi quantize identically");
            ushort qPos = RadarScopeLut.QuantizeAngle(0.1f);
            ushort qNeg = RadarScopeLut.QuantizeAngle(-0.1f);
            int wrapDiff = (qPos - qNeg) & 0xFFFF;
            int expectedWrap = RadarScopeLut.QuantizeSweepWidth(0.2f);
            AssertTrue(Math.Abs(wrapDiff - expectedWrap) <= 2, "Angle wrap-around difference matches sweep width");
        }
    }
}
