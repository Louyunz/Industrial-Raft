using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 船体推进、原版引擎控制器联动与电动引擎水池放置校验补丁：
    /// 1. 拦截 RaftVelocityManager.RecalculateMotors，将运行中的 ElectricEngineNode 叠加到原版木筏物理推进管线；
    /// 2. 拦截 EngineControls.ReverseDirection / InvertPower，让原版引擎控制器一键联动所有电动推进引擎（房主权威）；
    /// 3. 拦截 BlockCreator.SetGhostBlockPositionAndRotation / CanBuildBlock，使 3x3 电动引擎吸附 1.5m 网格并要求中央镂空见水。
    /// </summary>
    [HarmonyPatch]
    public static class PropulsionPatches
    {
        private static readonly FieldInfo MotorDirectionField = GameReflection.RaftVelocityMotorDirection;
        private static readonly MethodInfo RecalculateMotorsMethod = GameReflection.RaftVelocityRecalculateMotors;

        private static Quaternion _lastTrackedRaftRotation = Quaternion.identity;
        private static bool _hasTrackedRaftRotation;

        public static void RequestRecalculateMotors()
        {
            if (RecalculateMotorsMethod != null)
            {
                RecalculateMotorsMethod.Invoke(null, null);
            }
        }

        [HarmonyPatch(typeof(RaftVelocityManager), "Update")]
        [HarmonyPostfix]
        private static void RaftVelocityManager_Update_Postfix()
        {
            List<ElectricEngineNode> engines = PowerGridManager.GetNodesSnapshot<ElectricEngineNode>();
            if (engines == null || engines.Count == 0)
            {
                _hasTrackedRaftRotation = false;
                return;
            }

            bool anyRunning = false;
            for (int i = 0; i < engines.Count; i++)
            {
                if (engines[i] != null && engines[i].IsRunning)
                {
                    anyRunning = true;
                    break;
                }
            }
            if (!anyRunning)
            {
                return;
            }

            Raft raft = ComponentManager<Raft>.Value;
            if (raft == null)
            {
                return;
            }

            Quaternion currentRot = raft.transform.rotation;
            if (!_hasTrackedRaftRotation || Quaternion.Angle(_lastTrackedRaftRotation, currentRot) > 0.5f)
            {
                _lastTrackedRaftRotation = currentRot;
                _hasTrackedRaftRotation = true;
                RequestRecalculateMotors();
            }
        }

        [HarmonyPatch(typeof(RaftVelocityManager), "RecalculateMotors")]
        [HarmonyPostfix]
        private static void RecalculateMotors_Postfix()
        {
            List<ElectricEngineNode> engines = PowerGridManager.GetNodesSnapshot<ElectricEngineNode>();
            if (engines == null || engines.Count == 0)
            {
                return;
            }

            Vector3 dir = MotorDirectionField != null ? (Vector3)MotorDirectionField.GetValue(null) : Vector3.zero;
            int strength = RaftVelocityManager.motorStrength;
            int extraStrength = RaftVelocityManager.extraMotorStrength;
            float speed = RaftVelocityManager.motorSpeed;

            bool anyAdded = false;
            for (int i = 0; i < engines.Count; i++)
            {
                ElectricEngineNode engine = engines[i];
                if (engine == null || !engine.IsRunning)
                {
                    continue;
                }

                dir += engine.PushDirection;
                strength += engine.MotorStrength;
                extraStrength += engine.ExtraMotorStrength;
                speed += engine.RaftSpeed;
                anyAdded = true;
            }

            if (anyAdded)
            {
                // 避免相反朝向引擎推力抵消时因浮点误差残留微小非零向量导致船体偏航
                if (dir.sqrMagnitude < 0.001f)
                {
                    dir = Vector3.zero;
                }

                if (MotorDirectionField != null)
                {
                    MotorDirectionField.SetValue(null, dir);
                }
                RaftVelocityManager.motorStrength = strength;
                RaftVelocityManager.extraMotorStrength = extraStrength;
                RaftVelocityManager.motorSpeed = speed;

                Raft raft = ComponentManager<Raft>.Value;
                if (raft != null)
                {
                    _lastTrackedRaftRotation = raft.transform.rotation;
                    _hasTrackedRaftRotation = true;
                }
            }
        }

        // =========================================================================
        // 原版引擎控制器（EngineControls）一键联动
        // =========================================================================

        [HarmonyPatch(typeof(EngineControls), "ReverseDirection")]
        [HarmonyPostfix]
        private static void EngineControls_ReverseDirection_Postfix()
        {
            if (!Raft_Network.IsHost)
            {
                return;
            }
            List<ElectricEngineNode> engines = PowerGridManager.GetNodesSnapshot<ElectricEngineNode>();
            for (int i = 0; i < engines.Count; i++)
            {
                ElectricEngineNode engine = engines[i];
                if (engine != null && engine.IsPlaced)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(engine, "reverse", null, out fb);
                }
            }
        }

        [HarmonyPatch(typeof(EngineControls), "InvertPower")]
        [HarmonyPostfix]
        private static void EngineControls_InvertPower_Postfix()
        {
            if (!Raft_Network.IsHost)
            {
                return;
            }
            List<ElectricEngineNode> engines = PowerGridManager.GetNodesSnapshot<ElectricEngineNode>();
            for (int i = 0; i < engines.Count; i++)
            {
                ElectricEngineNode engine = engines[i];
                if (engine != null && engine.IsPlaced)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(engine, "toggle", null, out fb);
                }
            }
        }

        // =========================================================================
        // 3x3 奇数格建筑（电动引擎 / 洗矿机 / 电解槽 / 洒水器）1.5m 地基中心网格吸附与电动引擎水池校验（仅客户端挂载）
        // =========================================================================
    }

    [HarmonyPatch]
    public static class PropulsionPlacementPatches
    {
        private static readonly FieldInfo BlockCreatorSelectedBlockField = GameReflection.BlockCreatorSelectedBlock;

        [HarmonyPatch(typeof(BlockCreator), "SetGhostBlockPositionAndRotation")]
        [HarmonyPostfix]
        private static void BlockCreator_SetGhostBlockPositionAndRotation_Postfix(BlockCreator __instance)
        {
            if (__instance == null || BlockCreatorSelectedBlockField == null)
            {
                return;
            }

            Block selected = BlockCreatorSelectedBlockField.GetValue(__instance) as Block;
            if (selected == null || selected.buildableItem == null)
            {
                return;
            }

            int idx = selected.buildableItem.UniqueIndex;
            bool snapOddFoundationCenter = (idx == PluginInfo.ItemIndexElectricEngine
                || idx == PluginInfo.ItemIndexOreWasher
                || idx == PluginInfo.ItemIndexChemicalElectrolyzer
                || idx == PluginInfo.ItemIndexSmallSprinkler
                || idx == PluginInfo.ItemIndexWaterTank
                || idx == PluginInfo.ItemIndexDeepMiningPlatform
                || idx == PluginInfo.ItemIndexBiofuelFactory);
            if (!snapOddFoundationCenter)
            {
                return;
            }

            GameManager gm = SingletonGeneric<GameManager>.Singleton;
            if (gm == null || gm.lockedPivot == null)
            {
                return;
            }

            // 3x3 奇数格建筑锚点对齐木筏 1.5m 地基网格中心 (n + 0.5) * 1.5m，保证后方中央入水口与外侧原版水管严格共轴对齐
            Transform pivot = gm.lockedPivot;
            Vector3 localPos = pivot.InverseTransformPoint(selected.transform.position);
            Vector3 snappedLocal = new Vector3(
                IndustrialRaft.Systems.Fluids.WaterInletGeometry.SnapFoundationCenterCoord(localPos.x),
                localPos.y,
                IndustrialRaft.Systems.Fluids.WaterInletGeometry.SnapFoundationCenterCoord(localPos.z));
            selected.transform.position = pivot.TransformPoint(snappedLocal);
        }

        [HarmonyPatch(typeof(BlockCreator), "CanBuildBlock")]
        [HarmonyPostfix]
        private static void BlockCreator_CanBuildBlock_Postfix(Block block, ref BuildError __result)
        {
            if (__result != BuildError.None || block == null || block.buildableItem == null)
            {
                return;
            }

            int idx = block.buildableItem.UniqueIndex;
            bool isEngine = idx == PluginInfo.ItemIndexElectricEngine;
            bool isDeepMine = idx == PluginInfo.ItemIndexDeepMiningPlatform;
            bool isShallowMine = idx == PluginInfo.ItemIndexShallowMiningPlatform;
            if (!isEngine && !isDeepMine && !isShallowMine)
            {
                return;
            }

            GameManager gm = SingletonGeneric<GameManager>.Singleton;
            if (gm == null || gm.lockedPivot == null)
            {
                return;
            }

            // 必须在海平面甲板层（不能架在二楼）
            Vector3 localPos = gm.lockedPivot.InverseTransformPoint(block.transform.position);
            if (Mathf.Abs(localPos.y) > 0.65f)
            {
                __result = BuildError.PositionOccupied;
                return;
            }

            if (isEngine)
            {
                // 中央明轮位置（相对一侧放置锚点偏移 +1.5m）必须镂空见水，禁止压在实心甲板/地基上
                Vector3 wheelCenter = block.transform.TransformPoint(ElectricEngineNode.CenterLocalOffset);
                if (HasDeckAtWorldPos(wheelCenter, block))
                {
                    __result = BuildError.PositionOccupied;
                }
            }
            else if (isDeepMine)
            {
                // 3×3 深海钻井平台中央钻井月池（相对后方支撑甲板锚点偏移 +1.5m）必须镂空见水，禁止压在实心地基上
                Vector3 wellCenter = block.transform.TransformPoint(DeepMiningPlatformNode.CenterLocalOffset);
                if (HasDeckAtWorldPos(wellCenter, block))
                {
                    __result = BuildError.PositionOccupied;
                }
            }
        }

        private static bool HasDeckAtWorldPos(Vector3 worldPos, Block ignoreBlock)
        {
            Collider[] cols = Physics.OverlapBox(
                worldPos,
                new Vector3(0.45f, 0.75f, 0.45f),
                Quaternion.identity,
                LayerMasks.MASK_Block.value,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < cols.Length; i++)
            {
                Collider col = cols[i];
                if (col == null)
                {
                    continue;
                }
                Block b = col.GetComponentInParent<Block>();
                if (b == null || b == ignoreBlock || b.buildableItem == null)
                {
                    continue;
                }
                int idx = b.buildableItem.UniqueIndex;
                if (Block.IsBlockIndexFoundation(idx) || Block.IsBlockIndexFloor(idx))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
