using System;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;

namespace IndustrialRaft.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Console.WriteLine("=== Industrial Raft Pure Logic Unit Tests ===");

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
            Run("Splitter_UnfilteredRoundRobinAndOverflow", TestSplitterUnfilteredRoundRobinAndOverflow);
            Run("Splitter_SideFilterStrictRouting", TestSplitterSideFilterStrictRouting);
            Run("Splitter_DualSameFilterAlternation", TestSplitterDualSameFilterAlternation);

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
            ConveyorLane lane = new ConveyorLane();
            AssertTrue(lane.TryInsertAtRear(101, 0f), "inserts first item at rear");
            AssertFalse(lane.CanAcceptAtRear(), "blocks rear insert before first moves past MinItemSpacing");

            lane.Advance(0.40f);
            AssertTrue(lane.CanAcceptAtRear(), "accepts second item after spacing cleared");
            AssertTrue(lane.TryInsertAtRear(102, 0f), "inserts second item");

            lane.Advance(0.40f);
            AssertTrue(lane.TryInsertAtRear(103, 0f), "inserts third item");
            AssertTrue(lane.IsFull, "lane full at 3 items");

            // Push all items hard against blocked outlet and verify zero overlap
            lane.Advance(2.0f);
            AssertNear(lane.GetItem(0).Progress, 1.0f, 0.001f, "frontmost clamped at 1.0");
            AssertNear(lane.GetItem(1).Progress, 1.0f - ConveyorLane.MinItemSpacing, 0.002f, "second backs up cleanly");
            AssertNear(lane.GetItem(2).Progress, 1.0f - 2f * ConveyorLane.MinItemSpacing, 0.002f, "third backs up cleanly");
        }

        private static void TestConveyorOutletHandoffAndManualInsert()
        {
            ConveyorLane lane = new ConveyorLane();
            AssertTrue(lane.TryInsertManual(201), "manual insert 1");
            AssertTrue(lane.PeekReadyAtOutlet() == 0, "not ready before reaching outlet");

            lane.Advance(0.80f);
            AssertTrue(lane.PeekReadyAtOutlet() == 201, "peeks 201 at outlet");
            int taken;
            AssertTrue(lane.TryConsumeAtOutlet(out taken) && taken == 201, "consumes 201 at outlet");
            AssertTrue(lane.IsEmpty, "empty after outlet handoff");

            AssertTrue(lane.TryInsertAtRear(301, 0.90f), "inserts near front");
            AssertTrue(lane.TryInsertAtRear(302, 0.05f), "inserts near rear");
            AssertTrue(lane.TryInsertManual(303), "manual insert finds middle gap");
            AssertTrue(lane.Count == 3, "holds 3 items");
            System.Collections.Generic.List<int> refunded = new System.Collections.Generic.List<int>();
            AssertTrue(lane.TakeAll(refunded) == 3 && refunded.Count == 3, "refunds all 3 items on destroy");
            AssertTrue(lane.IsEmpty, "empty after TakeAll");
        }

        private static void TestConveyorCompactSerializationRoundTrip()
        {
            ConveyorLane a = new ConveyorLane();
            a.TryInsertAtRear(29013, 0.82f);
            a.TryInsertAtRear(14, 0.41f);
            string encoded = a.SerializeCompact();

            ConveyorLane b = new ConveyorLane();
            b.DeserializeCompact(encoded);
            AssertTrue(b.Count == 2, "restored 2 items");
            AssertTrue(b.GetItem(0).ItemIndex == 29013, "front item index preserved");
            AssertNear(b.GetItem(0).Progress, 0.82f, 0.002f, "front progress preserved");
            AssertTrue(b.GetItem(1).ItemIndex == 14, "rear item index preserved");
            AssertNear(b.GetItem(1).Progress, 0.41f, 0.002f, "rear progress preserved");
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
    }
}
