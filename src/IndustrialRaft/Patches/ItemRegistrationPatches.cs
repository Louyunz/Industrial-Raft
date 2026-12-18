using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
using UnityEngine;

namespace IndustrialRaft.Patches
{
    [HarmonyPatch]
    internal static class ItemRegistrationPatches
    {
        private static readonly FieldInfo ConnectionDictField =
            typeof(UseItemController).GetField("connectionDictionary", BindingFlags.Instance | BindingFlags.NonPublic);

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

        [HarmonyPatch(typeof(Settings), "LocalizeItemsDirectly")]
        [HarmonyPostfix]
        private static void Settings_LocalizeItemsDirectly_Postfix()
        {
            CustomItemRegistry.RefreshLocalization();
        }

        [HarmonyPatch(typeof(UseItemController), "Awake")]
        [HarmonyPostfix]
        private static void UseItemController_Awake_Postfix(UseItemController __instance)
        {
            CustomItemRegistry.EnsureRegistered();

            Item_Base wrench = CustomItemRegistry.WrenchItem;
            if (wrench == null || __instance == null || ConnectionDictField == null)
            {
                return;
            }

            Dictionary<string, ItemConnection> dict =
                ConnectionDictField.GetValue(__instance) as Dictionary<string, ItemConnection>;
            if (dict == null || dict.ContainsKey(wrench.UniqueName))
            {
                return;
            }

            Transform handParent = __instance.transform;
            int handLayer = __instance.gameObject.layer;

            // 复用已有手持物品（如锤子或第一个连接）的父节点与渲染层，确保在手部相机中正常显示
            if (__instance.allConnections != null)
            {
                for (int i = 0; i < __instance.allConnections.Count; i++)
                {
                    ItemConnection existing = __instance.allConnections[i];
                    if (existing != null && existing.obj != null)
                    {
                        handParent = existing.obj.transform.parent != null ? existing.obj.transform.parent : __instance.transform;
                        handLayer = existing.obj.layer;
                        if (existing.inventoryItem != null && existing.inventoryItem.UniqueName == "Hammer")
                        {
                            break;
                        }
                    }
                }
            }

            GameObject handObj = CustomItemRegistry.CreateWrenchHandObject(handParent, handLayer);
            ItemConnection conn = new ItemConnection();
            conn.name = wrench.UniqueName;
            conn.inventoryItem = wrench;
            conn.obj = handObj;

            __instance.allConnections.Add(conn);
            dict[wrench.UniqueName] = conn;

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Registered IndustrialWrench hand connection on UseItemController.");
            }
        }
    }
}
