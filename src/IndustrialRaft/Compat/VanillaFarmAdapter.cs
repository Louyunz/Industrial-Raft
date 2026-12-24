using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.Farming;
using IndustrialRaft.Systems.Genetics;
using Steamworks;
using UnityEngine;

namespace IndustrialRaft.Compat
{
    /// <summary>
    /// 原版种植箱 / 乔木 / 植物管理器适配器：
    /// - 统一封装普通作物与大种植箱乔木（HarvestableTree）的房主权威收割、补种与联机 RPC 同步；
    /// - 完整兼容转基因作物（IRG2|）：无损继承亲本基因并清空不稳定度、发放外来基因额外掉落、补种后自动注册至 TransgenicPlantRegistry；
    /// - 基于木筏局部坐标系扫描电子围栏内可用种植箱并生成 0.75m 栅格导航图。
    /// </summary>
    public static class VanillaFarmAdapter
    {
        public const float SameDeckYTolerance = 1.21f;
        public const float NavCellSize = 0.75f;

        public static PlantManager ResolvePlantManager()
        {
            Network_Player local = RaftGameFacade.LocalPlayer;
            if (local != null && local.PlantManager != null)
            {
                return local.PlantManager;
            }
            return UnityEngine.Object.FindObjectOfType<PlantManager>();
        }

        public static bool IsPlantableSeed(int itemIndex)
        {
            if (itemIndex <= 0)
            {
                return false;
            }
            PlantManager pm = ResolvePlantManager();
            if (pm == null)
            {
                return false;
            }
            return pm.GetPlantByIndex(itemIndex) != null;
        }

        public static bool IsValidFarmCropplot(Cropplot plot)
        {
            if (plot == null || !plot.gameObject.activeInHierarchy)
            {
                return false;
            }
            if (plot is Cropplot_Grass)
            {
                return false;
            }
            if (plot.acceptableItemTypes == null || plot.acceptableItemTypes.Count == 0)
            {
                return false;
            }
            if (plot.plantationSlots == null || plot.plantationSlots.Count == 0)
            {
                return false;
            }
            return true;
        }

        public static bool CropplotAcceptsSeed(Cropplot plot, int itemIndex)
        {
            if (plot == null || itemIndex <= 0 || plot.acceptableItemTypes == null)
            {
                return false;
            }
            for (int i = 0; i < plot.acceptableItemTypes.Count; i++)
            {
                Item_Base acc = plot.acceptableItemTypes[i];
                if (acc != null && acc.UniqueIndex == itemIndex)
                {
                    return true;
                }
            }
            return false;
        }

        public static void FindCropplotsInFence(
            Transform raftRoot,
            List<FarmPoint2D> polygon,
            float stationLocalY,
            List<Cropplot> results)
        {
            if (results == null)
            {
                return;
            }
            results.Clear();
            if (raftRoot == null || polygon == null || polygon.Count < 3)
            {
                return;
            }
            List<Cropplot> all = PlantManager.allCropplots;
            if (all == null || all.Count == 0)
            {
                return;
            }
            for (int i = 0; i < all.Count; i++)
            {
                Cropplot plot = all[i];
                if (!IsValidFarmCropplot(plot))
                {
                    continue;
                }
                Vector3 localPos = raftRoot.InverseTransformPoint(plot.transform.position);
                if (Mathf.Abs(localPos.y - stationLocalY) > SameDeckYTolerance)
                {
                    continue;
                }
                if (FarmFenceGeometry.IsPointInsidePolygon(polygon, localPos.x, localPos.z))
                {
                    results.Add(plot);
                }
            }
        }

        public static bool HasMatureHarvestable(Cropplot plot, bool allowTrees)
        {
            if (!IsValidFarmCropplot(plot))
            {
                return false;
            }
            for (int i = 0; i < plot.plantationSlots.Count; i++)
            {
                PlantationSlot slot = plot.plantationSlots[i];
                if (slot == null || slot.plant == null)
                {
                    continue;
                }
                if (IsPlantReadyForHarvest(slot.plant, allowTrees))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsPlantReadyForHarvest(Plant plant, bool allowTrees)
        {
            if (plant == null || !plant.FullyGrown())
            {
                return false;
            }
            if (plant.playerCanHarvest && plant.harvestable)
            {
                return true;
            }
            if (allowTrees)
            {
                HarvestableTree tree = plant.GetComponentInChildren<HarvestableTree>(true);
                if (tree != null)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool HasEmptySlot(Cropplot plot)
        {
            if (!IsValidFarmCropplot(plot))
            {
                return false;
            }
            for (int i = 0; i < plot.plantationSlots.Count; i++)
            {
                PlantationSlot slot = plot.plantationSlots[i];
                if (slot != null && slot.plant == null)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool HasPlantableEmptySlot(Cropplot plot, Func<int, bool> hasSeedForIndex)
        {
            if (!HasEmptySlot(plot) || hasSeedForIndex == null)
            {
                return false;
            }
            for (int i = 0; i < plot.acceptableItemTypes.Count; i++)
            {
                Item_Base acc = plot.acceptableItemTypes[i];
                if (acc != null && hasSeedForIndex(acc.UniqueIndex))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 房主权威收割单个种植箱内所有已成熟作物（含普通作物与大种植箱乔木），
        /// 完整处理转基因亲本基因继承（清空不稳定度）与额外基因掉落，并向远端客户端同步移除植物。
        /// </summary>
        public static int HarvestPlotHost(Cropplot plot, FarmBotStationLogic logic, bool allowTrees)
        {
            if (!RaftGameFacade.IsHost || !IsValidFarmCropplot(plot) || logic == null)
            {
                return 0;
            }
            PlantManager pm = ResolvePlantManager();
            if (pm == null)
            {
                return 0;
            }
            Raft_Network network = ComponentManager<Raft_Network>.Value;

            List<Plant> targets = new List<Plant>(plot.plantationSlots.Count);
            for (int i = 0; i < plot.plantationSlots.Count; i++)
            {
                PlantationSlot slot = plot.plantationSlots[i];
                if (slot != null && slot.plant != null && IsPlantReadyForHarvest(slot.plant, allowTrees))
                {
                    targets.Add(slot.plant);
                }
            }

            int harvested = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                Plant plant = targets[i];
                if (plant == null)
                {
                    continue;
                }

                uint objIdx = (plant.pickupComponent != null && plant.pickupComponent.networkID != null)
                    ? plant.pickupComponent.networkID.ObjectIndex
                    : 0u;
                string hostName = plant.item != null ? plant.item.UniqueName : string.Empty;

                GenePayload genePayload = null;
                string offspringEncoded = null;
                string rawPayload;
                if (objIdx != 0u
                    && TransgenicPlantRegistry.TryGetRawPayload(objIdx, out rawPayload)
                    && GenePayload.TryParse(rawPayload, out genePayload)
                    && genePayload != null
                    && !genePayload.IsEmpty)
                {
                    offspringEncoded = genePayload.CloneClearedForOffspring().Encode();
                }

                HarvestableTree tree = allowTrees ? plant.GetComponentInChildren<HarvestableTree>(true) : null;
                if (tree != null)
                {
                    if (tree.PickupItem != null)
                    {
                        ExtractPickupItemYields(tree.PickupItem, hostName, offspringEncoded, logic);
                    }
                    if (plant.pickupComponent != null && plant.pickupComponent != tree.PickupItem)
                    {
                        ExtractPickupItemYields(plant.pickupComponent, hostName, offspringEncoded, logic);
                    }
                }
                else if (plant.pickupComponent != null)
                {
                    ExtractPickupItemYields(plant.pickupComponent, hostName, offspringEncoded, logic);
                }

                // 发放转基因外来额外掉落（含花色伴生、果肉/木板与簇生同基因种子）
                if (genePayload != null && !genePayload.IsEmpty)
                {
                    float roll = UnityEngine.Random.value;
                    List<GeneDropSpec> bonusDrops = genePayload.ComputeBonusDrops(hostName, roll);
                    for (int b = 0; b < bonusDrops.Count; b++)
                    {
                        GeneDropSpec drop = bonusDrops[b];
                        if (string.IsNullOrEmpty(drop.ItemUniqueName) || drop.Amount <= 0)
                        {
                            continue;
                        }
                        Item_Base bItem = ItemManager.GetItemByName(drop.ItemUniqueName);
                        if (bItem == null)
                        {
                            continue;
                        }
                        string meta = (drop.CarryHostGenes && GenePayload.IsGeneEncoded(offspringEncoded))
                            ? offspringEncoded
                            : null;
                        bool isSeed = IsPlantableSeed(bItem.UniqueIndex);
                        for (int k = 0; k < drop.Amount; k++)
                        {
                            logic.TryAddBotHarvestedItem(bItem.UniqueIndex, meta, isSeed);
                        }
                    }
                    TransgenicPlantRegistry.UnregisterPlant(objIdx);
                }

                // 由 PlantManager 清理种植槽并销毁实体（giveYield=false 避免误发给玩家背包），再广播给联机客户端
                try
                {
                    if (network != null && plant.pickupComponent != null && plant.pickupComponent.networkID != null)
                    {
                        Message_HarvestPlant msg = new Message_HarvestPlant(
                            Messages.PlantManager_HarvestPlant, pm, plant, false);
                        network.RPC(msg, Target.Other, EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game);
                    }
                    pm.Harvest(plant, false);
                    harvested++;
                }
                catch (Exception ex)
                {
                    ModLog.Warning("[FarmBot] 收割作物同步异常: " + ex.Message);
                }
            }

            return harvested;
        }

        private static void ExtractPickupItemYields(
            PickupItem pickup,
            string hostName,
            string offspringEncoded,
            FarmBotStationLogic logic)
        {
            if (pickup == null || logic == null)
            {
                return;
            }

            if (pickup.yieldHandler != null && pickup.yieldHandler.Yield != null)
            {
                List<Cost> yields = pickup.yieldHandler.Yield;
                for (int i = 0; i < yields.Count; i++)
                {
                    Cost c = yields[i];
                    if (c != null && c.item != null && c.amount > 0)
                    {
                        AddHarvestedItemWithGene(c.item, c.amount, hostName, offspringEncoded, logic);
                    }
                }
            }

            if (pickup.dropper != null)
            {
                Item_Base[] drops = pickup.dropper.GetRandomItems();
                if (drops != null)
                {
                    for (int i = 0; i < drops.Length; i++)
                    {
                        if (drops[i] != null)
                        {
                            AddHarvestedItemWithGene(drops[i], 1, hostName, offspringEncoded, logic);
                        }
                    }
                }
            }

            if (pickup.itemInstance != null && pickup.itemInstance.Valid && pickup.itemInstance.baseItem != null)
            {
                int amt = pickup.itemInstance.Amount > 0 ? pickup.itemInstance.Amount : 1;
                AddHarvestedItemWithGene(pickup.itemInstance.baseItem, amt, hostName, offspringEncoded, logic);
            }
        }

        private static void AddHarvestedItemWithGene(
            Item_Base itemBase,
            int amount,
            string hostName,
            string offspringEncoded,
            FarmBotStationLogic logic)
        {
            if (itemBase == null || amount <= 0 || logic == null)
            {
                return;
            }
            string meta = null;
            if (!string.IsNullOrEmpty(offspringEncoded)
                && !string.IsNullOrEmpty(hostName)
                && string.Equals(itemBase.UniqueName, hostName, StringComparison.OrdinalIgnoreCase))
            {
                meta = offspringEncoded;
            }
            bool isSeed = IsPlantableSeed(itemBase.UniqueIndex);
            for (int i = 0; i < amount; i++)
            {
                logic.TryAddBotHarvestedItem(itemBase.UniqueIndex, meta, isSeed);
            }
        }

        /// <summary>
        /// 房主权威向种植箱的所有空槽补种匹配种子，保留转基因载荷并广播 Message_PlantSeed。
        /// </summary>
        public static int PlantEmptySlotsHost(Cropplot plot, FarmBotStationLogic logic)
        {
            if (!RaftGameFacade.IsHost || !IsValidFarmCropplot(plot) || logic == null)
            {
                return 0;
            }
            PlantManager pm = ResolvePlantManager();
            if (pm == null)
            {
                return 0;
            }
            Raft_Network network = ComponentManager<Raft_Network>.Value;

            bool isRaining = false;
            WeatherManager wm = ComponentManager<WeatherManager>.Value;
            if (wm != null && wm.GetCurrentWeatherType() == UniqueWeatherType.Rain)
            {
                isRaining = true;
            }

            int plantedCount = 0;
            for (int i = 0; i < plot.plantationSlots.Count; i++)
            {
                PlantationSlot slot = plot.plantationSlots[i];
                if (slot == null || slot.plant != null)
                {
                    continue;
                }

                FarmItemEntry seed;
                if (!logic.TryConsumeBotSeedForPlot(idx => CropplotAcceptsSeed(plot, idx), out seed))
                {
                    break;
                }

                Plant plantPrefab = pm.GetPlantByIndex(seed.ItemIndex);
                if (plantPrefab == null)
                {
                    logic.TryAddBotHarvestedItem(seed.ItemIndex, seed.ExclusiveString, true);
                    continue;
                }

                try
                {
                    uint newObjIdx = SaveAndLoad.GetUniqueObjectIndex();
                    bool ok = pm.PlantSeed(plot, plantPrefab, newObjIdx, isRaining, false);
                    if (!ok)
                    {
                        logic.TryAddBotHarvestedItem(seed.ItemIndex, seed.ExclusiveString, true);
                        break;
                    }

                    Plant planted = slot.plant;
                    if (GenePayload.IsGeneEncoded(seed.ExclusiveString))
                    {
                        TransgenicPlantRegistry.RegisterPlant(newObjIdx, seed.ExclusiveString, planted);
                    }

                    if (network != null)
                    {
                        Message_PlantSeed msg = new Message_PlantSeed(
                            Messages.PlantManager_PlantSeed, pm, plot, plantPrefab, isRaining);
                        msg.plantObjectIndex = newObjIdx;
                        network.RPC(msg, Target.Other, EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game);
                    }

                    plantedCount++;
                }
                catch (Exception ex)
                {
                    logic.TryAddBotHarvestedItem(seed.ItemIndex, seed.ExclusiveString, true);
                    ModLog.Warning("[FarmBot] 补种同步异常: " + ex.Message);
                    break;
                }
            }

            return plantedCount;
        }

        /// <summary>
        /// 在木筏局部坐标系下为围栏包围盒构建 0.75m 栅格导航图：
        /// 脚下有甲板且上方无障碍物即视为可通行，自动忽略种植箱本身、信标、玩家与触发器。
        /// </summary>
        public static FarmGridMap BuildLocalNavGrid(
            Transform raftRoot,
            float minX,
            float maxX,
            float minZ,
            float maxZ,
            float stationLocalY,
            FarmPoint2D stationLocalPos,
            FarmPoint2D dockLocalPos,
            Transform stationTransform)
        {
            FarmGridMap grid = new FarmGridMap(minX, minZ, maxX, maxZ, NavCellSize);
            if (raftRoot == null)
            {
                return grid;
            }

            int ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
            int interactLayer = RaftGameFacade.InteractLayer;
            Vector3 halfExtents = new Vector3(0.28f, 0.36f, 0.28f);
            Vector3 downDir = -raftRoot.up;

            for (int gz = 0; gz < grid.Height; gz++)
            {
                for (int gx = 0; gx < grid.Width; gx++)
                {
                    FarmPoint2D localPt = grid.CellToCenter(gx, gz);

                    // 1. 甲板支撑检测：向下射线必须命中甲板/地基
                    Vector3 rayOrigin = raftRoot.TransformPoint(new Vector3(localPt.X, stationLocalY + 0.35f, localPt.Z));
                    RaycastHit hit;
                    if (!Physics.Raycast(rayOrigin, downDir, out hit, 0.85f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }

                    // 2. 上方机身障碍检测
                    Vector3 boxCenter = raftRoot.TransformPoint(new Vector3(localPt.X, stationLocalY + 0.56f, localPt.Z));
                    Collider[] hits = Physics.OverlapBox(boxCenter, halfExtents, raftRoot.rotation, ~0, QueryTriggerInteraction.Ignore);
                    bool blocked = false;
                    if (hits != null)
                    {
                        for (int k = 0; k < hits.Length; k++)
                        {
                            Collider c = hits[k];
                            if (c == null || c.isTrigger)
                            {
                                continue;
                            }
                            if (c.gameObject.layer == ignoreRaycastLayer || (interactLayer >= 0 && c.gameObject.layer == interactLayer))
                            {
                                continue;
                            }
                            if (stationTransform != null && (c.transform == stationTransform || c.transform.IsChildOf(stationTransform)))
                            {
                                continue;
                            }
                            if (c.GetComponentInParent<Network_Player>() != null)
                            {
                                continue;
                            }
                            if (c.GetComponentInParent<Machines.FarmFenceBeaconNode>() != null)
                            {
                                continue;
                            }
                            if (c.GetComponentInParent<Cropplot>() != null || c.GetComponentInParent<Plant>() != null)
                            {
                                // 种植箱本身作为障碍绕行，避免小机器人穿模
                                blocked = true;
                                break;
                            }

                            // 忽略贴地薄板/电缆（顶面高度低于基站甲板 + 0.18m）
                            Vector3 topLocal = raftRoot.InverseTransformPoint(new Vector3(c.bounds.center.x, c.bounds.max.y, c.bounds.center.z));
                            if (topLocal.y <= stationLocalY + 0.18f)
                            {
                                continue;
                            }

                            blocked = true;
                            break;
                        }
                    }

                    if (!blocked)
                    {
                        grid.SetWalkable(gx, gz, true);
                    }
                }
            }

            // 强制确保基站停机位与出车口始终可通行
            FarmGridCell stCell = grid.PointToCell(stationLocalPos.X, stationLocalPos.Z);
            FarmGridCell dockCell = grid.PointToCell(dockLocalPos.X, dockLocalPos.Z);
            grid.SetWalkable(stCell.X, stCell.Z, true);
            grid.SetWalkable(dockCell.X, dockCell.Z, true);
            return grid;
        }
    }
}
