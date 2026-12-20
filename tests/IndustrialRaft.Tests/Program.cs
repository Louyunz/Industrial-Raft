using System;
using IndustrialRaft.Systems;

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
    }
}
