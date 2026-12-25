using System.Collections.Generic;
using IndustrialRaft.Machines.Logistics;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Compat
{
    /// <summary>
    /// 原版收集网（ItemCollector）安全抽料适配器：
    /// - 按 1×3 后方覆域扫描非玩家控制的原版收集网；
    /// - 房主权威单件提取漂浮物：完整解包 itemInstance / yieldHandler / dropper（木桶），
    ///   提取前先复位 Collider 与 WaterFloatSemih2（防止对象池污染），房主本地调用 PickupObjectManager.RemovePickupItem，
    ///   并通过 IndustrialNetworkSync 的 NET_EXT 消息显式通知客机执行对称清理（零原版补丁）。
    /// </summary>
    public static class VanillaCollectionNetAdapter
    {
        public static void FindCoveredCollectors(
            Transform extractorTransform,
            NetExtractorLogic logic,
            List<ItemCollector> results)
        {
            if (results == null)
            {
                return;
            }
            results.Clear();
            if (extractorTransform == null || logic == null)
            {
                return;
            }

            Transform raftPivot = RaftGameFacade.RaftLockedPivot;
            ItemCollector[] allCollectors = raftPivot != null
                ? raftPivot.GetComponentsInChildren<ItemCollector>(false)
                : Object.FindObjectsOfType<ItemCollector>();
            if (allCollectors == null || allCollectors.Length == 0)
            {
                return;
            }

            for (int i = 0; i < allCollectors.Length; i++)
            {
                ItemCollector col = allCollectors[i];
                if (col == null || col.playerControlled || !col.gameObject.activeInHierarchy)
                {
                    continue;
                }
                Vector3 localPos = extractorTransform.InverseTransformPoint(col.transform.position);
                if (logic.IsCollectorInConfiguredCoverage(localPos.x, localPos.y, localPos.z))
                {
                    results.Add(col);
                }
            }
        }

        public static bool HasExtractableCandidate(
            List<ItemCollector> collectors,
            NetExtractorLogic logic)
        {
            if (collectors == null || logic == null || logic.FreeSlots <= 0)
            {
                return false;
            }
            for (int c = 0; c < collectors.Count; c++)
            {
                ItemCollector col = collectors[c];
                if (col == null || col.collectedItems == null || col.collectedItems.Count == 0)
                {
                    continue;
                }
                for (int i = 0; i < col.collectedItems.Count; i++)
                {
                    PickupItem_Networked netItem = col.collectedItems[i];
                    if (IsCandidateEligible(netItem, logic))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static bool TryExtractOneFromCollectors(
            List<ItemCollector> collectors,
            NetExtractorLogic logic,
            List<int> extractedItemIndices)
        {
            if (extractedItemIndices != null)
            {
                extractedItemIndices.Clear();
            }
            if (!RaftGameFacade.IsHost || collectors == null || logic == null || logic.FreeSlots <= 0)
            {
                return false;
            }

            for (int c = 0; c < collectors.Count; c++)
            {
                ItemCollector col = collectors[c];
                if (col == null || col.collectedItems == null || col.collectedItems.Count == 0)
                {
                    continue;
                }

                for (int i = 0; i < col.collectedItems.Count; i++)
                {
                    PickupItem_Networked netItem = col.collectedItems[i];
                    if (!IsCandidateEligible(netItem, logic))
                    {
                        continue;
                    }

                    List<int> resolved = new List<int>();
                    ResolvePickupLoot(netItem.PickupItem, resolved);
                    if (resolved.Count == 0)
                    {
                        continue;
                    }
                    if (resolved.Count > logic.FreeSlots)
                    {
                        continue;
                    }

                    // 1. 先从房主收集网列表移除，并恢复被 CollectItem 关闭的碰撞体与浮力组件，避免对象池污染
                    uint collectorObjectIndex = col.ObjectIndex;
                    uint pickupObjectIndex = netItem.ObjectIndex;
                    col.collectedItems.RemoveAt(i);
                    RestorePooledPickupState(netItem);

                    // 2. 房主本地移除该单件漂浮物，并通过 IndustrialNetworkSync 显式通知客机执行对称清理（零原版补丁）
                    PickupObjectManager.RemovePickupItem(netItem);
                    IndustrialNetworkSync.BroadcastNetItemExtracted(collectorObjectIndex, pickupObjectIndex);

                    // 3. 将展开后的所有物品写入抽料器内部缓冲
                    for (int k = 0; k < resolved.Count; k++)
                    {
                        if (logic.TryEnqueueItem(resolved[k]) && extractedItemIndices != null)
                        {
                            extractedItemIndices.Add(resolved[k]);
                        }
                    }
                    return true;
                }
            }

            return false;
        }

        public static void ApplyClientExtractedItem(uint collectorObjectIndex, uint pickupObjectIndex)
        {
            if (RaftGameFacade.IsHost || pickupObjectIndex == 0u)
            {
                return;
            }

            ItemCollector col = collectorObjectIndex != 0u
                ? NetworkIDManager.GetNetworkIDFromObjectIndex<ItemCollector>(collectorObjectIndex)
                : null;
            PickupItem_Networked netItem = NetworkIDManager.GetNetworkIDFromObjectIndex<PickupItem_Networked>(pickupObjectIndex);

            if (col == null && netItem != null)
            {
                col = netItem.GetComponentInParent<ItemCollector>();
            }

            if (col != null && !col.playerControlled && col.collectedItems != null)
            {
                if (netItem != null)
                {
                    col.collectedItems.Remove(netItem);
                }
                else
                {
                    for (int i = col.collectedItems.Count - 1; i >= 0; i--)
                    {
                        PickupItem_Networked candidate = col.collectedItems[i];
                        if (candidate != null && candidate.ObjectIndex == pickupObjectIndex)
                        {
                            netItem = candidate;
                            col.collectedItems.RemoveAt(i);
                            break;
                        }
                    }
                }
            }

            if (netItem != null)
            {
                RestorePooledPickupState(netItem);
                PickupObjectManager.RemovePickupItem(netItem);
            }
        }

        public static void RestorePooledPickupState(PickupItem_Networked netItem)
        {
            if (netItem == null)
            {
                return;
            }
            Collider[] cols = netItem.GetComponentsInChildren<Collider>(true);
            if (cols != null)
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null)
                    {
                        cols[i].enabled = true;
                    }
                }
            }
            WaterFloatSemih2 waterFloat = netItem.GetComponent<WaterFloatSemih2>();
            if (waterFloat != null)
            {
                waterFloat.enabled = true;
            }
        }

        private static bool IsCandidateEligible(PickupItem_Networked netItem, NetExtractorLogic logic)
        {
            if (netItem == null || !netItem.CanBePickedUp())
            {
                return false;
            }
            PickupItem pi = netItem.PickupItem;
            if (pi == null || !pi.canBePickedUp || pi.pickupItemType == PickupItemType.QuestItem)
            {
                return false;
            }

            // 带 RandomDropper 的木桶/漂浮箱：设了过滤时跳过，未设过滤时需满足剩余缓冲 >= BarrelMinFreeSlots
            if (pi.dropper != null)
            {
                return logic.CanExtractBarrel();
            }

            // 直接物品实例
            if (pi.itemInstance != null && pi.itemInstance.Valid)
            {
                int amt = pi.itemInstance.Amount > 0 ? pi.itemInstance.Amount : 1;
                return amt <= logic.FreeSlots && logic.MatchesFilter(pi.itemInstance.UniqueIndex);
            }

            // 常规 YieldHandler（木板、塑料、树叶、废料等）
            if (pi.yieldHandler != null && pi.yieldHandler.Yield != null && pi.yieldHandler.Yield.Count > 0)
            {
                int totalCount = 0;
                bool anyMatched = false;
                for (int i = 0; i < pi.yieldHandler.Yield.Count; i++)
                {
                    Cost cost = pi.yieldHandler.Yield[i];
                    if (cost == null || cost.item == null || cost.amount <= 0)
                    {
                        continue;
                    }
                    if (!logic.MatchesFilter(cost.item.UniqueIndex))
                    {
                        return false;
                    }
                    totalCount += cost.amount;
                    anyMatched = true;
                }
                return anyMatched && totalCount <= logic.FreeSlots;
            }

            return false;
        }

        private static void ResolvePickupLoot(PickupItem pi, List<int> outputIndices)
        {
            if (pi == null || outputIndices == null)
            {
                return;
            }
            if (pi.itemInstance != null && pi.itemInstance.Valid)
            {
                int amt = pi.itemInstance.Amount > 0 ? pi.itemInstance.Amount : 1;
                for (int i = 0; i < amt; i++)
                {
                    outputIndices.Add(pi.itemInstance.UniqueIndex);
                }
                return;
            }

            if (pi.yieldHandler != null && pi.yieldHandler.Yield != null && pi.yieldHandler.Yield.Count > 0)
            {
                for (int i = 0; i < pi.yieldHandler.Yield.Count; i++)
                {
                    Cost cost = pi.yieldHandler.Yield[i];
                    if (cost == null || cost.item == null || cost.amount <= 0)
                    {
                        continue;
                    }
                    for (int n = 0; n < cost.amount; n++)
                    {
                        outputIndices.Add(cost.item.UniqueIndex);
                    }
                }
            }

            if (pi.dropper != null)
            {
                Item_Base[] drops = pi.dropper.GetRandomItems();
                if (drops != null)
                {
                    for (int i = 0; i < drops.Length; i++)
                    {
                        if (drops[i] != null && drops[i].UniqueIndex > 0)
                        {
                            outputIndices.Add(drops[i].UniqueIndex);
                        }
                    }
                }
            }
        }
    }
}
