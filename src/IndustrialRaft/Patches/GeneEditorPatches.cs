using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems.Genetics;
using IndustrialRaft.Utils;
using UnityEngine;
using UnityEngine.EventSystems;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 转基因系统共享/逻辑层补丁：
    /// 1. 保护带有基因载荷 (IRG1|) 的数据盘与转基因种子不被原版堆叠/整理误合并丢数据；
    /// 2. 种植转基因种子时绑定 TransgenicPlantRegistry 与 TransgenicPlantComponent；
    /// 3. 收获普通作物或砍倒转基因乔木时发放外来基因额外掉落物（含花色伴生、木板/果肉、保底返种与簇生同基因种子返还）；
    /// 4. 蜂箱传粉判定扩展（携带花蜜传粉基因的任意植物均可产蜜）；
    /// 5. 海鸥觅食保护（携带抗海鸥基因的种植箱免遭啄食）。
    /// </summary>
    public static class GeneEditorSharedPatches
    {
        private static string _pendingPlantedExclusiveString;
        private static string _pendingPlantedItemName;
        private static string _activeHarvestHostName;
        private static string _activeHarvestOffspringEncoded;
        private static string _activeAddExclusiveString;
        private static readonly FieldInfo FiSeagullTargetCropplot = AccessTools.Field(typeof(Seagull), "targetCropplot");

        // 0. 收获转基因作物期间，直接拦截 PlayerInventory.AddItem(string, int) 发放的同种新种子/块茎，
        //    使其完整继承亲本基因且清空不稳定度；严禁拦截基类 Inventory.AddItem 后再虚调 __instance.AddItem(ItemInstance)，
        //    否则外层 PlayerInventory.AddItem(string, int) 会重复触发 inventoryPickup.ShowItem() 导致右侧栏提示翻倍。
        [HarmonyPatch(typeof(PlayerInventory), "AddItem", new Type[] { typeof(string), typeof(int) })]
        [HarmonyPrefix]
        private static bool PlayerInventory_AddItemByName_Prefix(PlayerInventory __instance, string uniqueItemName, int amount, ref int __result)
        {
            if (__instance == null || amount <= 0 || string.IsNullOrEmpty(_activeHarvestOffspringEncoded) || string.IsNullOrEmpty(_activeHarvestHostName))
            {
                return true;
            }
            if (!string.Equals(uniqueItemName, _activeHarvestHostName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            Item_Base itemBase = ItemManager.GetItemByName(uniqueItemName);
            if (itemBase == null)
            {
                return true;
            }
            __result = AddGeneEncodedItem(__instance, itemBase, amount, _activeHarvestOffspringEncoded);
            return false;
        }

        private static int AddGeneEncodedItem(Inventory inventory, Item_Base itemBase, int amount, string encodedPayload)
        {
            if (inventory == null || itemBase == null || amount <= 0)
            {
                return 0;
            }
            int maxUses = itemBase.MaxUses > 0 ? itemBase.MaxUses : 1;
            int stackSize = (itemBase.settings_Inventory != null && itemBase.settings_Inventory.Stackable && itemBase.settings_Inventory.StackSize > 0)
                ? itemBase.settings_Inventory.StackSize
                : 1;

            int remaining = amount;
            int leftover = 0;
            while (remaining > 0)
            {
                int chunk = remaining > stackSize ? stackSize : remaining;
                ItemInstance offspring = new ItemInstance(itemBase, chunk, maxUses, encodedPayload);
                inventory.AddItem(offspring, true);
                leftover += offspring.Amount;
                remaining -= chunk;
            }
            return leftover;
        }

        private static bool InventoryContainsGeneItem(Inventory inv, int uniqueItemIndex)
        {
            if (inv == null || inv.allSlots == null)
            {
                return false;
            }
            for (int i = 0; i < inv.allSlots.Count; i++)
            {
                Slot s = inv.allSlots[i];
                if (s != null && !s.IsEmpty && s.itemInstance != null
                    && s.itemInstance.UniqueIndex == uniqueItemIndex
                    && GenePayload.IsGeneEncoded(s.itemInstance.exclusiveString))
                {
                    return true;
                }
            }
            return false;
        }

        // 1a. 拦截 FindFirstStackableSlot：严禁按物品 ID 查堆叠槽时返回携带基因载荷的槽位（阻断“普通作物并入转基因作物变成转基因”）
        [HarmonyPatch(typeof(Inventory), "FindFirstStackableSlot", new Type[] { typeof(int) })]
        [HarmonyPostfix]
        private static void Inventory_FindFirstStackableSlot_Postfix(Inventory __instance, int uniqueItemIndex, ref Slot __result)
        {
            if (__instance == null || __result == null || __result.IsEmpty || __result.itemInstance == null)
            {
                return;
            }
            if (!GenePayload.IsGeneEncoded(__result.itemInstance.exclusiveString))
            {
                return;
            }

            __result = null;
            if (__instance.allSlots == null)
            {
                return;
            }
            for (int i = 0; i < __instance.allSlots.Count; i++)
            {
                Slot s = __instance.allSlots[i];
                if (s == null || s.IsEmpty || !s.active || s.itemInstance == null)
                {
                    continue;
                }
                if (s.itemInstance.UniqueIndex == uniqueItemIndex
                    && !s.StackIsFull()
                    && !GenePayload.IsGeneEncoded(s.itemInstance.exclusiveString))
                {
                    __result = s;
                    return;
                }
            }
        }

        // 1b. 在原生 Inventory.AddItem(ItemInstance, bool) 执行期间记录入包物品的 exclusiveString，
        //     由 FindSuitableSlot 统一过滤兼容槽位（完全保留原版快捷栏/背包/箱子/耐久/音效逻辑，不重写 AddItem）
        [HarmonyPatch(typeof(Inventory), "AddItem", new Type[] { typeof(ItemInstance), typeof(bool) })]
        [HarmonyPrefix]
        private static void Inventory_AddItemInstance_Prefix(ItemInstance itemInstance, out string __state)
        {
            __state = _activeAddExclusiveString;
            _activeAddExclusiveString = (itemInstance != null && itemInstance.Valid)
                ? (itemInstance.exclusiveString ?? string.Empty)
                : string.Empty;
        }

        [HarmonyPatch(typeof(Inventory), "AddItem", new Type[] { typeof(ItemInstance), typeof(bool) })]
        [HarmonyFinalizer]
        private static void Inventory_AddItemInstance_Finalizer(string __state)
        {
            _activeAddExclusiveString = __state;
        }

        // 1c. 拦截 FindSuitableSlot：当入包物品带基因或容器内已有同种转基因物品时，
        //     仅匹配基因串完全一致的堆叠槽，否则回落到第一个可用空槽（包含 Hotbar / Normal / Backpack）
        [HarmonyPatch(typeof(Inventory), "FindSuitableSlot", new Type[] { typeof(Item_Base) })]
        [HarmonyPrefix]
        private static bool Inventory_FindSuitableSlot_Prefix(Inventory __instance, Item_Base stackableItem, ref Slot __result)
        {
            if (__instance == null || __instance.allSlots == null)
            {
                return true;
            }
            string incomingExclusive = _activeAddExclusiveString ?? string.Empty;
            bool incomingHasGene = GenePayload.IsGeneEncoded(incomingExclusive);
            if (!incomingHasGene && (stackableItem == null || !InventoryContainsGeneItem(__instance, stackableItem.UniqueIndex)))
            {
                return true;
            }

            Slot firstEmpty = null;
            bool canStack = stackableItem != null
                && stackableItem.settings_Inventory != null
                && stackableItem.settings_Inventory.Stackable;

            for (int i = 0; i < __instance.allSlots.Count; i++)
            {
                Slot s = __instance.allSlots[i];
                if (s == null || !s.active)
                {
                    continue;
                }
                if (s.IsEmpty)
                {
                    if (firstEmpty == null)
                    {
                        firstEmpty = s;
                    }
                    continue;
                }
                if (canStack
                    && !s.StackIsFull()
                    && s.itemInstance != null
                    && s.itemInstance.UniqueIndex == stackableItem.UniqueIndex
                    && GeneEditorLogic.CanStackItems(s.itemInstance.exclusiveString, incomingExclusive))
                {
                    __result = s;
                    return false;
                }
            }

            __result = firstEmpty;
            return false;
        }

        // 1d. 拦截手动拖拽堆叠（StackSlots）：普通作物与转基因作物、或不同转基因作物拖拽到一起时禁止合并（整组拖拽改为互换槽位）
        [HarmonyPatch(typeof(Inventory), "StackSlots", new Type[] { typeof(Slot), typeof(Slot), typeof(int) })]
        [HarmonyPrefix]
        private static bool Inventory_StackSlots_Prefix(Inventory __instance, Slot fromSlot, Slot toSlot, int dragAmount)
        {
            if (fromSlot == null || toSlot == null || fromSlot.IsEmpty || toSlot.IsEmpty
                || fromSlot.itemInstance == null || toSlot.itemInstance == null)
            {
                return true;
            }
            if (GeneEditorLogic.CanStackItems(fromSlot.itemInstance.exclusiveString, toSlot.itemInstance.exclusiveString))
            {
                return true;
            }

            // 基因不匹配：若为整组拖拽，则安全互换两格物品；若为右键拆分部分拖拽，则直接取消合并
            if (dragAmount >= fromSlot.itemInstance.Amount)
            {
                ItemInstance fromCopy = fromSlot.itemInstance.Clone();
                ItemInstance toCopy = toSlot.itemInstance.Clone();
                fromSlot.SetItem(toCopy);
                toSlot.SetItem(fromCopy);
            }
            return false;
        }

        // 1e. 拦截 Shift 快速转移（背包 <-> 箱子）：涉及转基因物品时走受保护的 AddItem(ItemInstance) 避免跨基因合并
        [HarmonyPatch(typeof(Inventory), "ShiftMoveItem", new Type[] { typeof(Slot) })]
        [HarmonyPrefix]
        private static bool Inventory_ShiftMoveItem_Prefix(Inventory __instance, Slot slot)
        {
            if (__instance == null || __instance.secondInventory == null
                || slot == null || slot.IsEmpty || slot.itemInstance == null)
            {
                return true;
            }
            bool slotHasGene = GenePayload.IsGeneEncoded(slot.itemInstance.exclusiveString);
            if (!slotHasGene && !InventoryContainsGeneItem(__instance.secondInventory, slot.itemInstance.UniqueIndex))
            {
                return true;
            }

            ItemInstance toTransfer = slot.itemInstance.Clone();
            int originalAmount = toTransfer.Amount;
            __instance.secondInventory.AddItem(toTransfer, false);
            int moved = originalAmount - toTransfer.Amount;
            if (moved > 0)
            {
                slot.RemoveItem(moved);
            }
            return false;
        }

        // 2. 防止 Inventory.Sort 把带基因数据的物品（尤其是转基因种子）按 UniqueIndex 聚合重置
        [HarmonyPatch(typeof(Inventory), "Sort")]
        [HarmonyPrefix]
        private static void Inventory_Sort_Prefix(Inventory __instance, out List<ItemInstance> __state)
        {
            __state = null;
            if (__instance == null || __instance.allSlots == null)
            {
                return;
            }
            for (int i = 0; i < __instance.allSlots.Count; i++)
            {
                Slot s = __instance.allSlots[i];
                if (s != null && !s.IsEmpty && GenePayload.IsGeneEncoded(s.itemInstance.exclusiveString))
                {
                    if (__state == null)
                    {
                        __state = new List<ItemInstance>();
                    }
                    __state.Add(s.itemInstance.Clone());
                    s.SetItem(null);
                }
            }
        }

        [HarmonyPatch(typeof(Inventory), "Sort")]
        [HarmonyPostfix]
        private static void Inventory_Sort_Postfix(Inventory __instance, List<ItemInstance> __state)
        {
            if (__instance == null || __state == null)
            {
                return;
            }
            for (int i = 0; i < __state.Count; i++)
            {
                __instance.AddItem(__state[i], true);
            }
        }

        // 3. 种植前捕获玩家当前手持种子的基因载荷
        [HarmonyPatch(typeof(PlantManager), "PlantSeed")]
        [HarmonyPrefix]
        private static void PlantManager_PlantSeed_Prefix(Plant plantPrefab, bool treatAsPlayerPlanted)
        {
            _pendingPlantedExclusiveString = null;
            _pendingPlantedItemName = null;
            if (!treatAsPlayerPlanted || plantPrefab == null || plantPrefab.item == null)
            {
                return;
            }
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return;
            }
            Slot selected = localPlayer.Inventory.GetSelectedHotbarSlot();
            if (selected != null && !selected.IsEmpty
                && string.Equals(selected.itemInstance.UniqueName, plantPrefab.item.UniqueName, StringComparison.OrdinalIgnoreCase)
                && GenePayload.IsGeneEncoded(selected.itemInstance.exclusiveString))
            {
                _pendingPlantedExclusiveString = selected.itemInstance.exclusiveString;
                _pendingPlantedItemName = selected.itemInstance.UniqueName;
            }
        }

        [HarmonyPatch(typeof(Cropplot), "PlantSeed")]
        [HarmonyPostfix]
        private static void Cropplot_PlantSeed_Postfix(Plant __result, uint plantObjectIndex)
        {
            if (__result == null || string.IsNullOrEmpty(_pendingPlantedExclusiveString))
            {
                return;
            }
            if (__result.item != null && string.Equals(__result.item.UniqueName, _pendingPlantedItemName, StringComparison.OrdinalIgnoreCase))
            {
                TransgenicPlantRegistry.RegisterPlant(plantObjectIndex, _pendingPlantedExclusiveString, __result);
            }
            _pendingPlantedExclusiveString = null;
            _pendingPlantedItemName = null;
        }

        // 4. 收获普通转基因植物时：让原版返还的种子/块茎继承亲本基因并清空不稳定度，同时发放额外基因掉落
        [HarmonyPatch(typeof(PlantManager), "Harvest")]
        [HarmonyPrefix]
        private static void PlantManager_Harvest_Prefix(PlantManager __instance, Plant plant, bool giveYield)
        {
            _activeHarvestHostName = null;
            _activeHarvestOffspringEncoded = null;
            if (plant == null || plant.pickupComponent == null || plant.pickupComponent.networkID == null)
            {
                return;
            }
            uint objIdx = plant.pickupComponent.networkID.ObjectIndex;
            string rawPayload;
            GenePayload payload;
            if (!TransgenicPlantRegistry.TryGetRawPayload(objIdx, out rawPayload)
                || !GenePayload.TryParse(rawPayload, out payload)
                || payload.IsEmpty)
            {
                return;
            }

            Network_Player harvestPlayer = __instance != null ? __instance.GetComponentInParent<Network_Player>() : null;
            bool isLocalHarvest = harvestPlayer == null || harvestPlayer.IsLocalPlayer;

            string hostName = plant.item != null ? plant.item.UniqueName : string.Empty;
            string offspringEncoded = payload.CloneClearedForOffspring().Encode();
            if (giveYield && isLocalHarvest)
            {
                _activeHarvestHostName = hostName;
                _activeHarvestOffspringEncoded = offspringEncoded;
                PlayerInventory targetInv = (harvestPlayer != null && harvestPlayer.Inventory != null)
                    ? harvestPlayer.Inventory
                    : (RaftGameFacade.LocalPlayer != null ? RaftGameFacade.LocalPlayer.Inventory : null);
                if (targetInv != null)
                {
                    GrantGeneBonusDrops(targetInv, hostName, offspringEncoded, payload);
                }
            }
            TransgenicPlantRegistry.UnregisterPlant(objIdx);
        }

        [HarmonyPatch(typeof(PlantManager), "Harvest")]
        [HarmonyFinalizer]
        private static void PlantManager_Harvest_Finalizer()
        {
            _activeHarvestHostName = null;
            _activeHarvestOffspringEncoded = null;
        }

        // 5. 砍伐转基因乔木（棕榈/芒果/香蕉/桦树/松树）时：新掉种子清空不稳定度，砍倒时发放额外掉落
        [HarmonyPatch(typeof(HarvestableTree), "Harvest")]
        [HarmonyPrefix]
        private static void HarvestableTree_Harvest_Prefix(HarvestableTree __instance)
        {
            _activeHarvestHostName = null;
            _activeHarvestOffspringEncoded = null;
            if (__instance == null)
            {
                return;
            }
            Plant plant = __instance.GetComponentInParent<Plant>();
            if (plant == null || plant.pickupComponent == null || plant.pickupComponent.networkID == null)
            {
                return;
            }
            uint objIdx = plant.pickupComponent.networkID.ObjectIndex;
            string rawPayload;
            GenePayload payload;
            if (TransgenicPlantRegistry.TryGetRawPayload(objIdx, out rawPayload)
                && GenePayload.TryParse(rawPayload, out payload)
                && !payload.IsEmpty)
            {
                _activeHarvestHostName = plant.item != null ? plant.item.UniqueName : string.Empty;
                _activeHarvestOffspringEncoded = payload.CloneClearedForOffspring().Encode();
            }
        }

        [HarmonyPatch(typeof(HarvestableTree), "Harvest")]
        [HarmonyPostfix]
        private static void HarvestableTree_Harvest_Postfix(HarvestableTree __instance, PlayerInventory playerInventory, bool __result)
        {
            string offspringEncoded = _activeHarvestOffspringEncoded;
            _activeHarvestHostName = null;
            _activeHarvestOffspringEncoded = null;

            if (!__result || __instance == null || !__instance.Depleted)
            {
                return;
            }
            Plant plant = __instance.GetComponentInParent<Plant>();
            if (plant == null || plant.pickupComponent == null || plant.pickupComponent.networkID == null)
            {
                return;
            }
            uint objIdx = plant.pickupComponent.networkID.ObjectIndex;
            string rawPayload;
            GenePayload payload;
            if (!TransgenicPlantRegistry.TryGetRawPayload(objIdx, out rawPayload)
                || !GenePayload.TryParse(rawPayload, out payload)
                || payload.IsEmpty)
            {
                return;
            }
            if (string.IsNullOrEmpty(offspringEncoded))
            {
                offspringEncoded = payload.CloneClearedForOffspring().Encode();
            }
            if (playerInventory != null)
            {
                GrantGeneBonusDrops(playerInventory, plant.item != null ? plant.item.UniqueName : string.Empty, offspringEncoded, payload);
            }
            TransgenicPlantRegistry.UnregisterPlant(objIdx);
        }

        private static void GrantGeneBonusDrops(Inventory inventory, string hostUniqueName, string offspringEncoded, GenePayload payload)
        {
            if (inventory == null || payload == null || payload.IsEmpty)
            {
                return;
            }
            float roll = UnityEngine.Random.value;
            List<GeneDropSpec> drops = payload.ComputeBonusDrops(hostUniqueName, roll);
            for (int i = 0; i < drops.Count; i++)
            {
                GeneDropSpec drop = drops[i];
                if (string.IsNullOrEmpty(drop.ItemUniqueName) || drop.Amount <= 0)
                {
                    continue;
                }
                if (drop.CarryHostGenes && GenePayload.IsGeneEncoded(offspringEncoded))
                {
                    Item_Base itemBase = ItemManager.GetItemByName(drop.ItemUniqueName);
                    if (itemBase != null)
                    {
                        AddGeneEncodedItem(inventory, itemBase, drop.Amount, offspringEncoded);
                    }
                }
                else
                {
                    inventory.AddItem(drop.ItemUniqueName, drop.Amount);
                }
            }
        }

        // 6. 蜂箱传粉判定扩展：带有花蜜传粉基因的任意植物均计为有效花朵
        [HarmonyPatch(typeof(BeeHive), "IsPlantationSlotFlower")]
        [HarmonyPostfix]
        private static void BeeHive_IsPlantationSlotFlower_Postfix(PlantationSlot slot, ref bool __result)
        {
            if (__result || slot == null || slot.plant == null)
            {
                return;
            }
            GenePayload payload;
            if (TransgenicPlantRegistry.TryGetPayload(slot.plant, out payload) && payload.HasBeePollinator())
            {
                __result = true;
            }
        }

        // 7. 海鸥觅食保护：若选中的种植箱内全部植物携带抗海鸥基因，则清除目标放弃俯冲
        [HarmonyPatch(typeof(Seagull), "FindCropplotAndNest")]
        [HarmonyPostfix]
        private static void Seagull_FindCropplotAndNest_Postfix(Seagull __instance)
        {
            if (__instance == null || FiSeagullTargetCropplot == null)
            {
                return;
            }
            Cropplot target = FiSeagullTargetCropplot.GetValue(__instance) as Cropplot;
            if (target != null && TransgenicPlantRegistry.IsCropplotProtectedFromSeagulls(target))
            {
                FiSeagullTargetCropplot.SetValue(__instance, null);
            }
        }
    }

    /// <summary>
    /// 客户端专属补丁：在背包悬停或快捷栏选中基因数据盘/转基因种子时，自动展示存储基因与复杂度/不稳定度详情。
    /// </summary>
    public static class GeneEditorClientPatches
    {
        private static Slot _lastHoveredSlot;

        [HarmonyPatch(typeof(Inventory), "HoverEnter")]
        [HarmonyPrefix]
        private static void Inventory_HoverEnter_Prefix(Slot slot)
        {
            _lastHoveredSlot = slot;
        }

        [HarmonyPatch(typeof(Inventory), "HoverEnter")]
        [HarmonyPostfix]
        private static void Inventory_HoverEnter_Postfix(Inventory __instance, Slot slot)
        {
            PlayerInventory playerInv = __instance as PlayerInventory;
            if (playerInv == null)
            {
                playerInv = ComponentManager<PlayerInventory>.Value;
            }
            if (playerInv == null && RaftGameFacade.LocalPlayer != null)
            {
                playerInv = RaftGameFacade.LocalPlayer.Inventory;
            }
            ApplyGeneTooltip(playerInv, slot);
        }

        [HarmonyPatch(typeof(PlayerInventory), "SetItemDescription")]
        [HarmonyPostfix]
        private static void PlayerInventory_SetItemDescription_Postfix(PlayerInventory __instance, Item_Base item)
        {
            if (__instance == null || item == null)
            {
                return;
            }
            Slot targetSlot = null;
            if (_lastHoveredSlot != null && !_lastHoveredSlot.IsEmpty && _lastHoveredSlot.itemInstance != null
                && _lastHoveredSlot.itemInstance.UniqueIndex == item.UniqueIndex)
            {
                targetSlot = _lastHoveredSlot;
            }
            else
            {
                Slot selected = __instance.GetSelectedHotbarSlot();
                if (selected != null && !selected.IsEmpty && selected.itemInstance != null
                    && selected.itemInstance.UniqueIndex == item.UniqueIndex)
                {
                    targetSlot = selected;
                }
            }
            if (targetSlot != null)
            {
                ApplyGeneTooltip(__instance, targetSlot);
            }
        }

        private static void ApplyGeneTooltip(PlayerInventory playerInv, Slot slot)
        {
            if (playerInv == null || playerInv.itemDescriptionText == null
                || slot == null || slot.IsEmpty || slot.itemInstance == null)
            {
                return;
            }

            string uniqueName = slot.itemInstance.UniqueName;
            string exclusive = slot.itemInstance.exclusiveString;
            bool isDisk = string.Equals(uniqueName, PluginInfo.ItemNameGeneDataDisk, StringComparison.OrdinalIgnoreCase);

            if (isDisk)
            {
                GenePayload payload;
                if (GenePayload.TryParse(exclusive, out payload) && !payload.IsEmpty)
                {
                    GeneEntry e = payload.Entries[0];
                    GeneTraitDefinition def = PlantGeneCatalog.GetTraitDefinition(e.TraitId);
                    string polarity = def != null && def.IsNegative ? "-" : "+";
                    int delta = def != null ? def.ComplexityDelta : 0;
                    string deltaStr = delta >= 0 ? ("+" + delta.ToString()) : delta.ToString();
                    string traitName = def != null ? def.NameZh : payload.FormatCompactSummaryZh();

                    if (playerInv.itemNameText != null)
                    {
                        playerInv.itemNameText.text = LocalizationStore.T("tooltip.gene_disk.name_loaded", traitName);
                    }
                    // 基因信息置顶第 1 行，防止被原版背包 3 行描述框截断
                    playerInv.itemDescriptionText.text = string.Format(
                        "{0}\n{1}",
                        LocalizationStore.T("tooltip.gene_disk.stored", traitName, polarity, deltaStr),
                        LocalizationStore.T("item.gene_data_disk.desc"));
                }
                else
                {
                    if (playerInv.itemNameText != null)
                    {
                        playerInv.itemNameText.text = LocalizationStore.T("tooltip.gene_disk.name_empty");
                    }
                    playerInv.itemDescriptionText.text = string.Format(
                        "{0}\n{1}",
                        LocalizationStore.T("tooltip.gene_disk.empty"),
                        LocalizationStore.T("item.gene_data_disk.desc"));
                }
                return;
            }

            if (GenePayload.IsGeneEncoded(exclusive))
            {
                GenePayload payload;
                if (GenePayload.TryParse(exclusive, out payload) && !payload.IsEmpty)
                {
                    Item_Base baseItem = slot.itemInstance.baseItem;
                    string baseName = baseItem != null && baseItem.settings_Inventory != null
                        ? baseItem.settings_Inventory.DisplayName
                        : (playerInv.itemNameText != null ? playerInv.itemNameText.text : string.Empty);

                    if (playerInv.itemNameText != null)
                    {
                        playerInv.itemNameText.text = LocalizationStore.T("tooltip.transgenic.name", baseName);
                    }
                    // 转基因信息直接展示在前两行，避免被原版 3 行文本框裁切
                    playerInv.itemDescriptionText.text = string.Format(
                        "{0}\n{1}",
                        LocalizationStore.T("tooltip.transgenic.traits", payload.FormatCompactSummaryZh()),
                        LocalizationStore.T("tooltip.transgenic.stats", payload.ComputeNetComplexity(), payload.Instability));
                }
            }
        }
    }
}
