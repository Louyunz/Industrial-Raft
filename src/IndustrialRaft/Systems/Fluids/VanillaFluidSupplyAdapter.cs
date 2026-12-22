using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using UnityEngine;

namespace IndustrialRaft.Systems.Fluids
{
    /// <summary>
    /// 原版 Raft 流体管网与水容器运行时适配器：
    /// 1. 自动从紧邻设备的原版水管网络（PipeGroup）中的淡水输出储罐（Electric_Purifier / WaterTank）抽取淡水；
    /// 2. 支持玩家手持原版水杯/水瓶/水壶按 E 手动向设备注入淡水或海水，并自动返还空容器。
    /// </summary>
    public static class VanillaFluidSupplyAdapter
    {
        /// <summary>
        /// 判定一个原版 Pipe 节点是否属于淡水管网（严格排除燃油管道 TileBitmaskType.Pipe）。
        /// </summary>
        public static bool IsWaterPipe(Pipe pipe)
        {
            if (pipe == null || pipe.isAboutToBeDestroyed)
            {
                return false;
            }

            PipeSocket socket = pipe as PipeSocket;
            if (socket != null)
            {
                return socket.socketType == PipeSocketType.Input_Water
                    || socket.socketType == PipeSocketType.Output_Water;
            }

            BitmaskTile tile = GameReflection.PipeBitmaskTile != null
                ? GameReflection.PipeBitmaskTile.GetValue(pipe) as BitmaskTile
                : null;
            if (tile == null)
            {
                tile = pipe.GetComponent<BitmaskTile>();
            }
            if (tile != null)
            {
                return tile.BitmaskType == TileBitmaskType.Pipe_Water;
            }

            if (pipe.block_Pipe != null && pipe.block_Pipe.buildableItem != null
                && !string.IsNullOrEmpty(pipe.block_Pipe.buildableItem.UniqueName))
            {
                return pipe.block_Pipe.buildableItem.UniqueName.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            return false;
        }

        /// <summary>
        /// 在设备指定入水口判定区内查找最近的原版淡水管节点及其所属 PipeGroup。
        /// 房主与客机均可调用（客机若 PipeGroupManager 未建组则回退扫描已放置 Block_Pipe，以保证 3D 接管桥视觉同步）。
        /// </summary>
        public static bool FindConnectedWaterPipeAtInlet(
            Transform machineTransform,
            Vector3 inletLocalPos,
            Func<Vector3, bool> localPointPredicate,
            out Pipe connectedPipe,
            out PipeGroup connectedGroup,
            out bool hasWaterSource)
        {
            connectedPipe = null;
            connectedGroup = null;
            hasWaterSource = false;

            if (machineTransform == null || localPointPredicate == null)
            {
                return false;
            }

            float bestDistSq = float.MaxValue;
            List<PipeGroup> groups = GameReflection.PipeGroupManagerPipeGroups != null
                ? GameReflection.PipeGroupManagerPipeGroups.GetValue(null) as List<PipeGroup>
                : null;

            if (groups != null)
            {
                for (int g = 0; g < groups.Count; g++)
                {
                    PipeGroup group = groups[g];
                    if (group == null) continue;
                    List<Pipe> pipes = GetPipesOfGroup(group);
                    if (pipes == null) continue;

                    for (int i = 0; i < pipes.Count; i++)
                    {
                        Pipe pipe = pipes[i];
                        if (!IsWaterPipe(pipe)) continue;
                        Vector3 local = machineTransform.InverseTransformPoint(pipe.transform.position);
                        if (!localPointPredicate(local)) continue;
                        float dSq = (local - inletLocalPos).sqrMagnitude;
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            connectedPipe = pipe;
                            connectedGroup = group;
                        }
                    }
                }
            }

            if (connectedPipe == null && !RaftGameFacade.IsHost)
            {
                List<Block> placed = BlockCreator.GetPlacedBlocks();
                if (placed != null)
                {
                    for (int i = 0; i < placed.Count; i++)
                    {
                        Block_Pipe bp = placed[i] as Block_Pipe;
                        if (bp == null) continue;
                        Pipe pipe = bp.GetComponentInChildren<Pipe>();
                        if (!IsWaterPipe(pipe)) continue;
                        Vector3 local = machineTransform.InverseTransformPoint(pipe.transform.position);
                        if (!localPointPredicate(local)) continue;
                        float dSq = (local - inletLocalPos).sqrMagnitude;
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            connectedPipe = pipe;
                            connectedGroup = pipe.pipeGroup;
                        }
                    }
                }
            }

            if (connectedGroup != null)
            {
                List<PipeSocket_Tank> outputSockets = connectedGroup.GetSocketsFromType<PipeSocket_Tank>(PipeSocketType.Output_Water);
                if (outputSockets != null)
                {
                    for (int s = 0; s < outputSockets.Count; s++)
                    {
                        if (outputSockets[s] != null && outputSockets[s].connectedTank != null)
                        {
                            hasWaterSource = true;
                            break;
                        }
                    }
                }
            }

            return connectedPipe != null;
        }

        /// <summary>
        /// 房主权威：从指定 PipeGroup 相连的 Output_Water 储罐中抽取最多 maxNeeded 单位淡水。
        /// </summary>
        public static float TryDrawFromPipeGroup(PipeGroup group, float maxNeeded)
        {
            if (group == null || maxNeeded <= 0.01f || !RaftGameFacade.IsHost)
            {
                return 0f;
            }

            List<PipeSocket_Tank> outputSockets = group.GetSocketsFromType<PipeSocket_Tank>(PipeSocketType.Output_Water);
            if (outputSockets == null || outputSockets.Count == 0)
            {
                return 0f;
            }

            float totalDrawn = 0f;
            for (int s = 0; s < outputSockets.Count && totalDrawn < maxNeeded - 0.01f; s++)
            {
                PipeSocket_Tank tankSocket = outputSockets[s];
                if (tankSocket == null || tankSocket.connectedTank == null)
                {
                    continue;
                }

                Tank srcTank = tankSocket.connectedTank;
                float avail = srcTank.CurrentTankAmount;
                if (avail <= 0.01f)
                {
                    continue;
                }

                float take = Mathf.Min(avail, maxNeeded - totalDrawn);
                if (take > 0.01f)
                {
                    srcTank.ModifyTankRPC(-take, null);
                    totalDrawn += take;
                }
            }

            return totalDrawn;
        }

        /// <summary>
        /// 房主权威：查找距离 machineWorldPos 在 reachMeters 内的原版淡水管组，
        /// 并从同组相连的 Output_Water 储罐中抽取最多 maxNeeded 单位淡水。
        /// </summary>
        public static float TryDrawFromNearbyWaterPipes(Vector3 machineWorldPos, float reachMeters, float maxNeeded)
        {
            if (maxNeeded <= 0.01f || !RaftGameFacade.IsHost)
            {
                return 0f;
            }

            List<PipeGroup> groups = GameReflection.PipeGroupManagerPipeGroups != null
                ? GameReflection.PipeGroupManagerPipeGroups.GetValue(null) as List<PipeGroup>
                : null;
            if (groups == null || groups.Count == 0)
            {
                return 0f;
            }

            float reachSq = reachMeters * reachMeters;
            float totalDrawn = 0f;

            for (int g = 0; g < groups.Count && totalDrawn < maxNeeded - 0.01f; g++)
            {
                PipeGroup group = groups[g];
                if (group == null)
                {
                    continue;
                }

                if (!IsPipeGroupNearPosition(group, machineWorldPos, reachSq))
                {
                    continue;
                }

                totalDrawn += TryDrawFromPipeGroup(group, maxNeeded - totalDrawn);
            }

            return totalDrawn;
        }

        private static List<Pipe> GetPipesOfGroup(PipeGroup group)
        {
            if (group == null) return null;
            List<Pipe> pipes = null;
            if (GameReflection.PipeGroupPipes != null)
            {
                pipes = GameReflection.PipeGroupPipes.GetValue(group) as List<Pipe>;
            }
            if (pipes == null)
            {
                pipes = group.GetPipes();
            }
            return pipes;
        }

        private static bool IsPipeGroupNearPosition(PipeGroup group, Vector3 worldPos, float reachSq)
        {
            List<Pipe> pipes = GetPipesOfGroup(group);
            if (pipes == null)
            {
                return false;
            }

            for (int i = 0; i < pipes.Count; i++)
            {
                Pipe pipe = pipes[i];
                if (!IsWaterPipe(pipe))
                {
                    continue;
                }
                Vector3 delta = pipe.transform.position - worldPos;
                if (delta.sqrMagnitude <= reachSq)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 检测玩家当前手持快捷栏物品是否为原版水容器，以及目标设备储罐是否接受该流体。
        /// </summary>
        public static bool InspectHeldWaterContainer(
            Network_Player player,
            FluidTankLogic tank,
            out FluidContainerSpec spec,
            out Slot heldSlot,
            out string displayName,
            out bool canPour,
            out bool rejectedSaltWater)
        {
            spec = null;
            heldSlot = null;
            displayName = string.Empty;
            canPour = false;
            rejectedSaltWater = false;

            if (player == null || player.Inventory == null || tank == null || !tank.IsEnabled)
            {
                return false;
            }

            heldSlot = player.Inventory.GetSelectedHotbarSlot();
            if (heldSlot == null || heldSlot.IsEmpty || heldSlot.itemInstance == null || !heldSlot.itemInstance.Valid || heldSlot.itemInstance.baseItem == null)
            {
                return false;
            }

            Item_Base baseItem = heldSlot.itemInstance.baseItem;
            if (!FluidContainerCatalog.TryGetSpec(baseItem.UniqueName, out spec))
            {
                return false;
            }

            displayName = (baseItem.settings_Inventory != null && !string.IsNullOrEmpty(baseItem.settings_Inventory.DisplayName))
                ? baseItem.settings_Inventory.DisplayName
                : baseItem.UniqueName;

            if (!tank.Accepts(spec.Kind))
            {
                rejectedSaltWater = (spec.Kind == FluidKind.SaltWater && tank.Requirement == FluidRequirementKind.FreshWater);
                return true;
            }

            canPour = !tank.IsFull;
            return true;
        }

        /// <summary>
        /// 从玩家当前手持的水容器中消耗 1 次（按住 Shift 消耗至满罐或容器耗尽）并返回实际倾倒的流体单位。
        /// 若容器次数耗尽，自动替换为对应的空杯/空瓶/空水壶。
        /// </summary>
        public static float ConsumeHeldWaterContainer(
            Network_Player player,
            FluidTankLogic tank,
            bool pourAll,
            out FluidKind pouredKind,
            out string containerDisplayName)
        {
            pouredKind = FluidKind.None;
            containerDisplayName = string.Empty;

            FluidContainerSpec spec;
            Slot heldSlot;
            bool canPour;
            bool rejectedSalt;
            if (!InspectHeldWaterContainer(player, tank, out spec, out heldSlot, out containerDisplayName, out canPour, out rejectedSalt)
                || !canPour
                || spec == null
                || heldSlot == null)
            {
                return 0f;
            }

            ItemInstance inst = heldSlot.itemInstance;
            int availUses = Mathf.Max(1, inst.Uses);
            int maxUsesForSpace = Mathf.Max(1, Mathf.CeilToInt(tank.RemainingSpace / spec.UnitsPerUse));
            int usesToConsume = pourAll ? Mathf.Min(availUses, maxUsesForSpace) : 1;
            float units = usesToConsume * spec.UnitsPerUse;
            pouredKind = spec.Kind;

            if (!Cheat.UseGodMode)
            {
                if (inst.Amount > 1)
                {
                    player.Inventory.RemoveItem(spec.ItemName, 1);
                    Item_Base emptyItem = ItemManager.GetItemByName(spec.EmptyItemName);
                    if (emptyItem != null)
                    {
                        player.Inventory.AddItem(emptyItem.UniqueName, 1);
                    }
                }
                else
                {
                    int remainingUses = inst.Uses - usesToConsume;
                    if (remainingUses > 0)
                    {
                        heldSlot.IncrementUses(-usesToConsume);
                    }
                    else
                    {
                        Item_Base emptyItem = ItemManager.GetItemByName(spec.EmptyItemName);
                        if (emptyItem != null)
                        {
                            heldSlot.SetItem(new ItemInstance(emptyItem, 1, emptyItem.MaxUses));
                        }
                        else
                        {
                            heldSlot.SetItem(null);
                        }
                        if (player.Inventory.hotbar != null)
                        {
                            player.Inventory.hotbar.ReselectCurrentSlot();
                        }
                    }
                }
            }

            return units;
        }
    }
}
