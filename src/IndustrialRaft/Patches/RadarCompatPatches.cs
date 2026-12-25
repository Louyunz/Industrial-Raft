using System.Reflection;
using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Fluids;
using UnityEngine;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 相控阵雷达原版天线体系兼容补丁（双端共享）：
    /// 当木筏上存在通电运行中的相控阵雷达时，自动辅助维持原版 Reciever.hasSignal = true，实现与原版天线/接收器体系无缝互通。
    /// </summary>
    [HarmonyPatch]
    public static class RadarCompatPatches
    {
        [HarmonyPatch(typeof(Reciever), "CheckSignal")]
        [HarmonyPostfix]
        private static void Reciever_CheckSignal_Postfix(Reciever __instance)
        {
            if (__instance == null || __instance.hasSignal)
            {
                return;
            }
            if (PhasedArrayRadarNode.HasAnyRunningRadar())
            {
                __instance.hasSignal = true;
            }
        }

        [HarmonyPatch(typeof(Reciever), "Update")]
        [HarmonyPrefix]
        private static void Reciever_Update_Prefix(Reciever __instance)
        {
            if (__instance == null || __instance.hasSignal)
            {
                return;
            }
            if (PhasedArrayRadarNode.HasAnyRunningRadar())
            {
                __instance.hasSignal = true;
            }
        }
    }

    /// <summary>
    /// 大型舰载设施放置网格吸附预览补丁（仅客户端挂载）：
    /// 为 4×4 相控阵雷达（29026）与 4×6 舰载阳离子炮（29027）提供 1.5m 地基网格对齐吸附。
    /// </summary>
    [HarmonyPatch]
    public static class RadarPlacementPreviewPatches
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
            bool isEvenByEven = idx == PluginInfo.ItemIndexPhasedArrayRadar
                || idx == PluginInfo.ItemIndexCationCannon
                || idx == PluginInfo.ItemIndexSupercomputer
                || idx == PluginInfo.ItemIndexIndustrialDesalinator
                || idx == PluginInfo.ItemIndexDroneTradingStation
                || idx == PluginInfo.ItemIndexShallowMiningPlatform;
            bool isOddByEven3x2 = idx == PluginInfo.ItemIndexSolarPanel
                || idx == PluginInfo.ItemIndexAutoAssembler;
            bool isEvenByOdd2x3 = idx == PluginInfo.ItemIndexTrashCompactor;
            if (!isEvenByEven && !isOddByEven3x2 && !isEvenByOdd2x3)
            {
                return;
            }

            Transform pivot = RaftGameFacade.GetShipPivot(selected.transform);
            if (pivot == null)
            {
                return;
            }

            Vector3 localPos = pivot.InverseTransformPoint(selected.transform.position);
            Vector3 snappedLocal;
            if (isOddByEven3x2)
            {
                // 3×2 奇数宽×偶数深：3 格轴对齐地基中心 (n + 0.5) * 1.5m，2 格轴对齐地基缝隙 n * 1.5m
                Vector3 localRight = pivot.InverseTransformDirection(selected.transform.right);
                bool widthAlongX = Mathf.Abs(localRight.x) >= Mathf.Abs(localRight.z);
                float snappedX = widthAlongX
                    ? (Mathf.Round((localPos.x - 0.75f) / 1.5f) * 1.5f + 0.75f)
                    : WaterInletGeometry.SnapEvenFootprintCoord(localPos.x);
                float snappedZ = widthAlongX
                    ? WaterInletGeometry.SnapEvenFootprintCoord(localPos.z)
                    : (Mathf.Round((localPos.z - 0.75f) / 1.5f) * 1.5f + 0.75f);
                snappedLocal = new Vector3(snappedX, localPos.y, snappedZ);
            }
            else if (isEvenByOdd2x3)
            {
                // 2×3 偶数宽×奇数深：2 格轴(local right)对齐地基缝隙 n * 1.5m，3 格轴(local forward)对齐地基中心 (n + 0.5) * 1.5m
                Vector3 localRight = pivot.InverseTransformDirection(selected.transform.right);
                bool widthAlongX = Mathf.Abs(localRight.x) >= Mathf.Abs(localRight.z);
                float snappedX = widthAlongX
                    ? WaterInletGeometry.SnapEvenFootprintCoord(localPos.x)
                    : (Mathf.Round((localPos.x - 0.75f) / 1.5f) * 1.5f + 0.75f);
                float snappedZ = widthAlongX
                    ? (Mathf.Round((localPos.z - 0.75f) / 1.5f) * 1.5f + 0.75f)
                    : WaterInletGeometry.SnapEvenFootprintCoord(localPos.z);
                snappedLocal = new Vector3(snappedX, localPos.y, snappedZ);
            }
            else
            {
                // 2x2 / 4x4 / 4x6 均为偶数格宽/深：严格吸附到 n * 1.5m 地基缝隙交点
                snappedLocal = new Vector3(
                    WaterInletGeometry.SnapEvenFootprintCoord(localPos.x),
                    localPos.y,
                    WaterInletGeometry.SnapEvenFootprintCoord(localPos.z));
            }
            selected.transform.position = pivot.TransformPoint(snappedLocal);
        }
    }
}
