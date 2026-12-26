using System;
using System.Collections.Generic;
using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.Utils;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 共享/逻辑层补丁：防止原版 Inventory.Sort() 按物品 ID 聚合重建槽位时清空存储磁盘的 exclusiveString (IRME1|...)。
    /// </summary>
    public static class DigitalStorageSharedPatches
    {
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
                if (s != null
                    && !s.IsEmpty
                    && s.itemInstance != null
                    && StorageDiskCodec.IsStorageDiskItem(s.itemInstance.UniqueIndex)
                    && !string.IsNullOrEmpty(s.itemInstance.exclusiveString))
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
    }

    /// <summary>
    /// 客户端专属补丁：在背包悬停或快捷栏选中 1K/4K/16K 存储磁盘时，
    /// 实时解析 exclusiveString (IRME1|...) 并在第 1 行展示已存件数与类型占用摘要。
    /// </summary>
    public static class DigitalStorageClientPatches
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
            ApplyDiskTooltip(playerInv, slot);
        }

        [HarmonyPatch(typeof(PlayerInventory), "SetItemDescription")]
        [HarmonyPostfix]
        private static void PlayerInventory_SetItemDescription_Postfix(PlayerInventory __instance, Item_Base item)
        {
            if (__instance == null || item == null || !StorageDiskCodec.IsStorageDiskItem(item.UniqueIndex))
            {
                return;
            }

            Slot targetSlot = null;
            if (_lastHoveredSlot != null
                && !_lastHoveredSlot.IsEmpty
                && _lastHoveredSlot.itemInstance != null
                && _lastHoveredSlot.itemInstance.UniqueIndex == item.UniqueIndex)
            {
                targetSlot = _lastHoveredSlot;
            }
            else
            {
                Slot selected = __instance.GetSelectedHotbarSlot();
                if (selected != null
                    && !selected.IsEmpty
                    && selected.itemInstance != null
                    && selected.itemInstance.UniqueIndex == item.UniqueIndex)
                {
                    targetSlot = selected;
                }
            }

            if (targetSlot != null)
            {
                ApplyDiskTooltip(__instance, targetSlot);
            }
        }

        private static void ApplyDiskTooltip(PlayerInventory playerInv, Slot slot)
        {
            if (playerInv == null
                || playerInv.itemDescriptionText == null
                || slot == null
                || slot.IsEmpty
                || slot.itemInstance == null)
            {
                return;
            }

            int uniqueIndex = slot.itemInstance.UniqueIndex;
            if (!StorageDiskCodec.IsStorageDiskItem(uniqueIndex))
            {
                return;
            }

            int tier = StorageDiskCodec.GetTierForItemIndex(uniqueIndex);
            StorageDiskSummary summary = StorageDiskCodec.ParseSummary(
                slot.itemInstance.exclusiveString,
                tier,
                GameConfigStore.GetDigitalStorageConfig());

            Item_Base baseItem = slot.itemInstance.baseItem;
            string baseName = (baseItem != null && baseItem.settings_Inventory != null)
                ? baseItem.settings_Inventory.DisplayName
                : (playerInv.itemNameText != null ? playerInv.itemNameText.text : string.Empty);
            string baseDesc = (baseItem != null && baseItem.settings_Inventory != null)
                ? baseItem.settings_Inventory.Description
                : string.Empty;

            if (summary.IsValid && summary.TotalItems > 0)
            {
                if (playerInv.itemNameText != null)
                {
                    playerInv.itemNameText.text = LocalizationStore.T(
                        "tooltip.me_disk.name_used",
                        baseName,
                        summary.TotalItems,
                        summary.MaxItems);
                }
                playerInv.itemDescriptionText.text = string.Format(
                    "{0}\n{1}",
                    LocalizationStore.T(
                        "tooltip.me_disk.capacity",
                        summary.TotalItems,
                        summary.MaxItems,
                        summary.UsedTypes,
                        summary.MaxTypes),
                    baseDesc);
            }
            else
            {
                if (playerInv.itemNameText != null)
                {
                    playerInv.itemNameText.text = LocalizationStore.T(
                        "tooltip.me_disk.name_empty",
                        baseName);
                }
                if (summary.IsValid && summary.MaxItems > 0)
                {
                    playerInv.itemDescriptionText.text = string.Format(
                        "{0} | {1}\n{2}",
                        LocalizationStore.T("tooltip.me_disk.empty"),
                        LocalizationStore.T(
                            "tooltip.me_disk.capacity",
                            0,
                            summary.MaxItems,
                            0,
                            summary.MaxTypes),
                        baseDesc);
                }
                else
                {
                    playerInv.itemDescriptionText.text = string.Format(
                        "{0}\n{1}",
                        LocalizationStore.T("tooltip.me_disk.empty"),
                        baseDesc);
                }
            }
        }
    }
}
