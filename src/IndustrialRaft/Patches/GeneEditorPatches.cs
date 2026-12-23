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
        private static readonly FieldInfo FiSeagullTargetCropplot = AccessTools.Field(typeof(Seagull), "targetCropplot");

        // 0. 收获转基因作物期间，拦截原版按名称发放的同种新种子/块茎，使其完整继承亲本基因且清空不稳定度
        [HarmonyPatch(typeof(Inventory), "AddItem", new Type[] { typeof(string), typeof(int) })]
        [HarmonyPrefix]
        private static bool Inventory_AddItemByName_Prefix(Inventory __instance, string uniqueItemName, int amount)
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
            ItemInstance offspring = new ItemInstance(itemBase, amount, itemBase.MaxUses, _activeHarvestOffspringEncoded);
            __instance.AddItem(offspring, true);
            return false;
        }

        // 1. 防止带基因载荷的 ItemInstance 被合并进无基因或不同基因的堆叠槽
        [HarmonyPatch(typeof(Inventory), "AddItem", new Type[] { typeof(ItemInstance), typeof(bool) })]
        [HarmonyPrefix]
        private static bool Inventory_AddItemInstance_Prefix(Inventory __instance, ItemInstance itemInstance, bool dropIfFull)
        {
            if (__instance == null || itemInstance == null || !itemInstance.Valid)
            {
                return true;
            }
            if (!GenePayload.IsGeneEncoded(itemInstance.exclusiveString))
            {
                return true;
            }

            List<Slot> slots = __instance.allSlots;
            if (slots == null)
            {
                return true;
            }

            // 若可堆叠，仅允许并入拥有完全一致 exclusiveString 的同种槽位
            int remaining = itemInstance.Amount;
            int stackLimit = itemInstance.settings_Inventory != null ? itemInstance.settings_Inventory.StackSize : 1;
            if (stackLimit > 1)
            {
                for (int i = 0; i < slots.Count && remaining > 0; i++)
                {
                    Slot s = slots[i];
                    if (s == null || s.IsEmpty || !s.active || s.slotType != SlotType.Normal)
                    {
                        continue;
                    }
                    if (s.itemInstance.UniqueIndex == itemInstance.UniqueIndex
                        && string.Equals(s.itemInstance.exclusiveString, itemInstance.exclusiveString, StringComparison.Ordinal)
                        && s.itemInstance.Amount < stackLimit)
                    {
                        int space = stackLimit - s.itemInstance.Amount;
                        int toMove = remaining < space ? remaining : space;
                        s.itemInstance.Amount += toMove;
                        remaining -= toMove;
                        s.RefreshComponents();
                    }
                }
            }

            // 剩余数量放入空槽（克隆保留 exclusiveString）
            for (int i = 0; i < slots.Count && remaining > 0; i++)
            {
                Slot s = slots[i];
                if (s == null || !s.IsEmpty || !s.active || s.slotType != SlotType.Normal)
                {
                    continue;
                }
                int toPlace = remaining < stackLimit ? remaining : stackLimit;
                ItemInstance clone = itemInstance.Clone();
                clone.Amount = toPlace;
                s.SetItem(clone);
                remaining -= toPlace;
                PlayerInventory playerInv = __instance as PlayerInventory;
                if (playerInv != null && playerInv.hotbar != null && playerInv.hotbar.IsSelectedHotSlot(s))
                {
                    playerInv.hotbar.ReselectCurrentSlot();
                }
            }

            itemInstance.Amount = remaining;
            if (remaining > 0 && dropIfFull)
            {
                PlayerInventory playerInv = __instance as PlayerInventory;
                if (playerInv != null)
                {
                    playerInv.DropItem(itemInstance);
                }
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
        private static void PlantManager_Harvest_Prefix(Plant plant, bool giveYield)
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

            string hostName = plant.item != null ? plant.item.UniqueName : string.Empty;
            string offspringEncoded = payload.CloneClearedForOffspring().Encode();
            if (giveYield)
            {
                _activeHarvestHostName = hostName;
                _activeHarvestOffspringEncoded = offspringEncoded;
                Network_Player localPlayer = RaftGameFacade.LocalPlayer;
                if (localPlayer != null && localPlayer.Inventory != null)
                {
                    GrantGeneBonusDrops(localPlayer.Inventory, hostName, offspringEncoded, payload);
                }
            }
            TransgenicPlantRegistry.UnregisterPlant(objIdx);
        }

        [HarmonyPatch(typeof(PlantManager), "Harvest")]
        [HarmonyPostfix]
        private static void PlantManager_Harvest_Postfix()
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
                        ItemInstance inst = new ItemInstance(itemBase, drop.Amount, itemBase.MaxUses, offspringEncoded);
                        inventory.AddItem(inst, true);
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
        private static void Inventory_HoverEnter_Postfix(Slot slot)
        {
            PlayerInventory playerInv = ComponentManager<PlayerInventory>.Value;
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
                    playerInv.itemDescriptionText.text = string.Format(
                        "{0}\n{1}",
                        LocalizationStore.T("item.gene_data_disk.desc"),
                        LocalizationStore.T("tooltip.gene_disk.stored", payload.FormatCompactSummaryZh(), polarity, deltaStr));
                }
                else
                {
                    playerInv.itemDescriptionText.text = string.Format(
                        "{0}\n{1}",
                        LocalizationStore.T("item.gene_data_disk.desc"),
                        LocalizationStore.T("tooltip.gene_disk.empty"));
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
                    string baseDesc = baseItem != null && baseItem.settings_Inventory != null
                        ? baseItem.settings_Inventory.Description
                        : playerInv.itemDescriptionText.text;

                    if (playerInv.itemNameText != null)
                    {
                        playerInv.itemNameText.text = LocalizationStore.T("tooltip.transgenic.name", baseName);
                    }
                    playerInv.itemDescriptionText.text = string.Format(
                        "{0}\n{1}\n{2}",
                        baseDesc,
                        LocalizationStore.T("tooltip.transgenic.traits", payload.FormatCompactSummaryZh()),
                        LocalizationStore.T("tooltip.transgenic.stats", payload.ComputeNetComplexity(), payload.Instability));
                }
            }
        }
    }
}
