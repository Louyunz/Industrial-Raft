using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Systems.Logistics;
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
            Run("Localization_RealFileLoadsCleanlyAndFormats", TestLocalizationRealFileLoadsCleanlyAndFormats);
            Run("Localization_MissingFileReturnsRawKeyAndLogsErrors", TestLocalizationMissingFileReturnsRawKeyAndLogsErrors);
            Run("Localization_MissingEntryAndFormatErrorReturnRawKeyAndLogOnce", TestLocalizationMissingEntryAndFormatErrorReturnRawKeyAndLogOnce);
            Run("Fluid_AnyWaterAndFreshWaterTankLogic", TestFluidTankLogicAndConfigs);

            LoadRealConfigForTests();

            Run("Solver_SurplusChargesStorage", TestSurplusChargesStorage);
            Run("Solver_SurplusClampedByMaxCharge", TestSurplusClampedByMaxCharge);
            Run("Solver_DeficitCoveredByStorageDischarge", TestDeficitCoveredByStorageDischarge);
            Run("Solver_PureStorageIslandPowersLoad", TestPureStorageIslandPowersLoad);
            Run("Solver_OverloadTripsBreaker", TestOverloadTripsBreaker);
            Run("Solver_AlreadyTrippedStaysTripped", TestAlreadyTrippedStaysTripped);
            Run("Solver_HighLoadWarningAt85Percent", TestHighLoadWarningAt85Percent);
            Run("Solver_UnpoweredIdleGridDoesNotTrip", TestUnpoweredIdleGridDoesNotTrip);
            Run("Topology_HorizontalDeckGridNeighbors", TestHorizontalDeckGridNeighbors);
            Run("Topology_VerticalCrossFloorNeighbors", TestVerticalCrossFloorNeighbors);
            Run("Topology_WallCornerCableVsGenerator", TestWallCornerCableVsGenerator);
            Run("Topology_RejectsDiagonalAndFarNodes", TestRejectsDiagonalAndFarNodes);
            Run("Logistics_BufferInputCapacityAndFilter", TestLogisticsBufferInputCapacityAndFilter);
            Run("Logistics_BufferAlternatingMainAndByproductPull", TestLogisticsBufferAlternatingMainAndByproductPull);
            Run("Logistics_BufferExtractGateAndItemFilter", TestLogisticsBufferExtractGateAndItemFilter);
            Run("Processor_BatchDischargeStepperEvenAndRemainder", TestBatchDischargeStepperEvenAndRemainder);
            Run("Processor_BatchDischargeStepperSmallBatch", TestBatchDischargeStepperSmallBatch);
            Run("Conveyor_LaneSpacingAndBackpressure", TestConveyorLaneSpacingAndBackpressure);
            Run("Conveyor_OutletHandoffAndManualInsert", TestConveyorOutletHandoffAndManualInsert);
            Run("Conveyor_CompactSerializationRoundTrip", TestConveyorCompactSerializationRoundTrip);
            Run("Conveyor_PathShortestVsStraightFirst", TestConveyorPathShortestVsStraightFirst);
            Run("Conveyor_PathElevationRampAndArcEval", TestConveyorPathElevationRampAndArcEval);
            Run("Splitter_UnfilteredRoundRobinAndOverflow", TestSplitterUnfilteredRoundRobinAndOverflow);
            Run("Splitter_SideFilterStrictRouting", TestSplitterSideFilterStrictRouting);
            Run("Splitter_DualSameFilterAlternation", TestSplitterDualSameFilterAlternation);
            Run("Hopper_ExtractWithFilterAndDownstream", TestHopperExtractWithFilterAndDownstream);
            Run("Hopper_InsertBackpressureAndModeSwitch", TestHopperInsertBackpressureAndModeSwitch);
            Run("Hopper_InsertPullsFromUpstreamPort", TestHopperInsertPullsFromUpstreamPort);
            Run("Hopper_IdleDoesNotPullAndReturnsOrphanedItem", TestHopperIdleDoesNotPullAndReturnsOrphanedItem);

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
            AssertNear(r.LoadRatio, 300f / 480f, 0.001f, "LoadRatio");
            AssertFalse(r.IsHighLoad, "IsHighLoad at 62.5%");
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
            AssertNear(r.LoadRatio, 150f / 360f, 0.001f, "LoadRatio");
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
            AssertNear(r.LoadRatio, 400f / 340f, 0.001f, "LoadRatio");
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

            AssertTrue(GameConfigStore.Items.Items.Count == 31, "expected 31 items, got " + GameConfigStore.Items.Items.Count);
            AssertTrue(GameConfigStore.Recipes.Recipes.Count == 26, "expected 26 recipes, got " + GameConfigStore.Recipes.Recipes.Count);

            AssertNear(PowerBalanceSolver.HighLoadThreshold, 0.85f, 0.001f, "HighLoadThreshold");
            AssertNear(ConveyorPathMath.MaxSingleItemLengthMeters, 10.0f, 0.001f, "MaxSingleItemLengthMeters");
            AssertNear(ConveyorLane.MinItemSpacingMeters, 0.50f, 0.001f, "MinItemSpacingMeters");
            AssertNear(StorageHopperLogic.TransitDuration1xSec, 0.55f, 0.001f, "TransitDuration1xSec");

            ProcessorMachineConfig crusher = GameConfigStore.GetProcessorMachineConfig("OreCrusher");
            AssertTrue(crusher != null, "OreCrusher config exists");
            AssertNear(crusher.RatedPowerW, 80f, 0.01f, "OreCrusher ratedPowerW");
            AssertTrue(crusher.MaxInputQueue == 20, "OreCrusher maxInputQueue");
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
            AssertTrue(GameConfigStore.Items.Items.Count == 0, "items dictionary empty");
            AssertTrue(GameConfigStore.Recipes.Recipes.Count == 0, "recipes list empty");
            AssertTrue(errors.Count >= 3, "logged explicit errors for all 3 missing files, got " + errors.Count);

            // Verify no silent hardcoded fallback values are returned!
            AssertNear(PowerBalanceSolver.HighLoadThreshold, 0f, 0.0001f, "HighLoadThreshold left empty (0)");
            AssertNear(ConveyorPathMath.MaxSingleItemLengthMeters, 0f, 0.0001f, "MaxSingleItemLengthMeters left empty (0)");
            AssertNear(ConveyorLane.MinItemSpacingMeters, 0f, 0.0001f, "MinItemSpacingMeters left empty (0)");
            AssertNear(StorageHopperLogic.TransitDuration1xSec, 0f, 0.0001f, "TransitDuration1xSec left empty (0)");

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
            AssertTrue(errors.Count == 3, "logged 3 syntax errors, got " + errors.Count);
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

        private static string FindLocalizationFilePath()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, Path.Combine("assets", Path.Combine("localization", "zh_CN.txt")));
                if (File.Exists(candidate))
                {
                    return candidate;
                }
                dir = Path.GetDirectoryName(dir);
            }
            return null;
        }

        private static void TestLocalizationRealFileLoadsCleanlyAndFormats()
        {
            string locPath = FindLocalizationFilePath();
            AssertTrue(!string.IsNullOrEmpty(locPath) && File.Exists(locPath), "found real zh_CN.txt");

            List<string> errors = new List<string>();
            LocalizationStore.ConfigureProviders(
                delegate(string resName)
                {
                    return resName == LocalizationStore.ResourceName ? File.ReadAllText(locPath, Encoding.UTF8) : null;
                },
                delegate(string err) { errors.Add(err); },
                null);

            LocalizationStore.Reload();

            AssertTrue(!LocalizationStore.IsFileMissing, "real localization file loaded");
            AssertTrue(LocalizationStore.EntryCount > 700, "expected >700 entries, got " + LocalizationStore.EntryCount);
            AssertTrue(errors.Count == 0, "expected 0 errors, got " + errors.Count);
            AssertTrue(LocalizationStore.T("hud.tool.conveyor.cancelled") == "已取消当前传送带铺设", "T(key) resolves text");
            AssertTrue(LocalizationStore.T("hud.conveyor.item_placed", 3) == "已放上传送带 x3", "T(key, args) formats text");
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

            // 阳离子炮后方入水口直连判定：接受后方中央两格地基中心 (±0.75, 0, -5.25)，拒绝侧边/前侧/角落/二楼
            AssertTrue(WaterInletGeometry.IsPipeAtCationCannonInlet(-0.75f, 0.0f, -5.25f), "accepts rear left inlet tile");
            AssertTrue(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 0.0f, -5.25f), "accepts rear right inlet tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(2.25f, 0.0f, -5.25f), "rejects rear corner tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(3.75f, 0.0f, -2.25f), "rejects side deck tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 0.0f, 5.25f), "rejects front deck tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 0.0f, -6.75f), "rejects far rear tile");
            AssertFalse(WaterInletGeometry.IsPipeAtCationCannonInlet(0.75f, 2.42f, -5.25f), "rejects upper floor pipe");
        }
    }
}
