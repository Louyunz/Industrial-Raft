using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
using UnityEngine;

namespace IndustrialRaft.Patches
{
    [HarmonyPatch]
    internal static class ItemRegistrationPatches
    {
        [HarmonyPatch(typeof(ItemManager), "LoadAllItems")]
        [HarmonyPostfix]
        private static void ItemManager_LoadAllItems_Postfix()
        {
            CustomItemRegistry.EnsureRegistered();
        }

        [HarmonyPatch(typeof(ItemManager), "PreloadAllItems")]
        [HarmonyPostfix]
        private static void ItemManager_PreloadAllItems_Postfix(ref IEnumerator __result)
        {
            __result = WrapPreloadCoroutine(__result);
        }

        private static IEnumerator WrapPreloadCoroutine(IEnumerator original)
        {
            while (original != null && original.MoveNext())
            {
                yield return original.Current;
            }
            CustomItemRegistry.EnsureRegistered();
        }

        [HarmonyPatch(typeof(ItemManager), "GetAllItems")]
        [HarmonyPostfix]
        private static void ItemManager_GetAllItems_Postfix()
        {
            CustomItemRegistry.EnsureRegistered();
        }

        [HarmonyPatch(typeof(ItemManager), "GetItemByIndex")]
        [HarmonyPostfix]
        private static void ItemManager_GetItemByIndex_Postfix(int uniqueIndex, ref Item_Base __result)
        {
            if (__result != null || !ItemRegistryCompat.IsLegacyCustomItemIndex(uniqueIndex))
            {
                return;
            }

            CustomItemRegistry.EnsureRegistered();
            int remapped = ItemRegistryCompat.RemapLegacyItemIndex(uniqueIndex);
            if (remapped != uniqueIndex)
            {
                __result = ItemManager.GetItemByIndex(remapped);
            }
        }

        [HarmonyPatch(typeof(Helper), "OnLeaveGame")]
        [HarmonyPostfix]
        private static void Helper_OnLeaveGame_Postfix()
        {
            RaftGameFacade.NotifySessionCleanup();
        }

        [HarmonyPatch(typeof(Settings), "LocalizeItemsDirectly")]
        [HarmonyPostfix]
        private static void Settings_LocalizeItemsDirectly_Postfix()
        {
            CustomItemRegistry.RefreshLocalization();
        }

        [HarmonyPatch(typeof(Helper), "GetTerm")]
        [HarmonyPostfix]
        private static void Helper_GetTerm_Postfix(string term, ref string __result)
        {
            if (!string.IsNullOrEmpty(__result) || string.IsNullOrEmpty(term))
            {
                return;
            }
            const string prefix = "CraftingSub/IR_";
            if (!term.StartsWith(prefix, System.StringComparison.Ordinal))
            {
                return;
            }
            string subKey = term.Substring("CraftingSub/".Length);
            string locKey = "craft.sub." + subKey;
            if (Utils.LocalizationStore.HasKey(locKey))
            {
                __result = Utils.LocalizationStore.T(locKey);
            }
        }

        [HarmonyPatch(typeof(Storage_Small), "OnFinishedPlacement")]
        [HarmonyPostfix]
        private static void Storage_Small_OnFinishedPlacement_Postfix(Storage_Small __instance)
        {
            CustomItemRegistry.EnsureRegistered();
            Systems.Logistics.StorageHopperMountHelper.EnsureMountQuads(__instance);
            Systems.Logistics.ConveyorNetworkManager.MarkBindingsDirty();
        }

        [HarmonyPatch(typeof(SO_BlockQuadType), "AcceptsBlock")]
        [HarmonyPostfix]
        private static void SO_BlockQuadType_AcceptsBlock_Postfix(SO_BlockQuadType __instance, Item_Base block, ref bool __result)
        {
            if (__result || __instance == null || block == null)
            {
                return;
            }

            List<Item_Base> templateItems;
            if (CustomItemRegistry.TryGetPlacementTemplates(block, out templateItems))
            {
                for (int i = 0; i < templateItems.Count; i++)
                {
                    if (__instance.AcceptsBlock(templateItems[i]))
                    {
                        __result = true;
                        return;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(SO_BlockCollisionMask), "IgnoresBlock")]
        [HarmonyPostfix]
        private static void SO_BlockCollisionMask_IgnoresBlock_Postfix(SO_BlockCollisionMask __instance, Item_Base itemToCheck, ref bool __result)
        {
            if (__result || __instance == null || itemToCheck == null)
            {
                return;
            }

            List<Item_Base> templateItems;
            if (CustomItemRegistry.TryGetPlacementTemplates(itemToCheck, out templateItems))
            {
                for (int i = 0; i < templateItems.Count; i++)
                {
                    if (__instance.IgnoresBlock(templateItems[i]))
                    {
                        __result = true;
                        return;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(UseItemController), "Awake")]
        [HarmonyPostfix]
        private static void UseItemController_Awake_Postfix(UseItemController __instance)
        {
            CustomItemRegistry.EnsureRegistered();
            RuntimeServices.VisualDecorator.AttachHeldToolVisual(__instance, null);
        }
    }
}
