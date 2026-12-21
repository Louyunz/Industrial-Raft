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

            if (__instance == null || GameReflection.UseItemControllerConnections == null)
            {
                return;
            }

            Dictionary<string, ItemConnection> dict =
                GameReflection.UseItemControllerConnections.GetValue(__instance) as Dictionary<string, ItemConnection>;
            if (dict == null)
            {
                return;
            }

            Transform logicParent = __instance.transform;
            int fallbackLayer = __instance.gameObject.layer;
            ItemConnection hammerConn = null;

            // 查找 Hammer（或 Axe）的连接，以复用角色手部骨骼上的工具挂点（objs）
            if (__instance.allConnections != null)
            {
                for (int i = 0; i < __instance.allConnections.Count; i++)
                {
                    ItemConnection existing = __instance.allConnections[i];
                    if (existing != null && existing.obj != null)
                    {
                        logicParent = existing.obj.transform.parent != null ? existing.obj.transform.parent : __instance.transform;
                        fallbackLayer = existing.obj.layer;
                        if (existing.inventoryItem != null && existing.inventoryItem.UniqueName == "Hammer")
                        {
                            hammerConn = existing;
                            break;
                        }
                        if (hammerConn == null && existing.inventoryItem != null && existing.inventoryItem.UniqueName == "Axe")
                        {
                            hammerConn = existing;
                        }
                    }
                }
            }

            // 1. 注册工业扳手手持连接
            Item_Base wrench = CustomItemRegistry.WrenchItem;
            if (wrench != null && !dict.ContainsKey(wrench.UniqueName))
            {
                List<GameObject> attachedVisuals = new List<GameObject>();
                if (hammerConn != null && hammerConn.objs != null && hammerConn.objs.Count > 0)
                {
                    for (int i = 0; i < hammerConn.objs.Count; i++)
                    {
                        GameObject refVisual = hammerConn.objs[i];
                        if (refVisual != null && refVisual.transform.parent != null)
                        {
                            GameObject wrenchVisual = CustomItemRegistry.CreateWrenchVisualModel(
                                refVisual.transform.parent,
                                refVisual.transform.localPosition,
                                refVisual.transform.localRotation,
                                refVisual.layer);
                            attachedVisuals.Add(wrenchVisual);
                        }
                    }
                }

                bool needFallbackVisual = attachedVisuals.Count == 0;
                GameObject handObj = CustomItemRegistry.CreateWrenchHandObject(logicParent, fallbackLayer, needFallbackVisual);
                ItemConnection conn = new ItemConnection();
                conn.name = wrench.UniqueName;
                conn.inventoryItem = wrench;
                conn.obj = handObj;
                conn.objs = attachedVisuals;

                __instance.allConnections.Add(conn);
                dict[wrench.UniqueName] = conn;

                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Registered IndustrialWrench hand connection on UseItemController.");
                }
            }

            // 2. 注册末端电缆连接头手持连接
            Item_Base connector = CustomItemRegistry.CableConnectorItem;
            if (connector != null && !dict.ContainsKey(connector.UniqueName))
            {
                List<GameObject> wireVisuals = new List<GameObject>();
                if (hammerConn != null && hammerConn.objs != null && hammerConn.objs.Count > 0)
                {
                    for (int i = 0; i < hammerConn.objs.Count; i++)
                    {
                        GameObject refVisual = hammerConn.objs[i];
                        if (refVisual != null && refVisual.transform.parent != null)
                        {
                            GameObject wireVisual = CustomItemRegistry.CreateWireVisualModel(
                                refVisual.transform.parent,
                                refVisual.transform.localPosition,
                                refVisual.transform.localRotation,
                                refVisual.layer);
                            wireVisuals.Add(wireVisual);
                        }
                    }
                }

                bool needFallbackWireVisual = wireVisuals.Count == 0;
                GameObject wireHandObj = CustomItemRegistry.CreateWireHandObject(logicParent, fallbackLayer, needFallbackWireVisual);
                ItemConnection wireConn = new ItemConnection();
                wireConn.name = connector.UniqueName;
                wireConn.inventoryItem = connector;
                wireConn.obj = wireHandObj;
                wireConn.objs = wireVisuals;

                __instance.allConnections.Add(wireConn);
                dict[connector.UniqueName] = wireConn;

                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Registered CableConnector hand connection on UseItemController.");
                }
            }

            // 3. 注册连续自动化传送带手持铺设工具
            Item_Base conveyorTool = CustomItemRegistry.ConveyorBeltItem;
            if (conveyorTool != null && !dict.ContainsKey(conveyorTool.UniqueName))
            {
                List<GameObject> convVisuals = new List<GameObject>();
                if (hammerConn != null && hammerConn.objs != null && hammerConn.objs.Count > 0)
                {
                    for (int i = 0; i < hammerConn.objs.Count; i++)
                    {
                        GameObject refVisual = hammerConn.objs[i];
                        if (refVisual != null && refVisual.transform.parent != null)
                        {
                            GameObject convVisual = CustomItemRegistry.CreateConveyorToolVisualModel(
                                refVisual.transform.parent,
                                refVisual.transform.localPosition,
                                refVisual.transform.localRotation,
                                refVisual.layer);
                            convVisuals.Add(convVisual);
                        }
                    }
                }

                bool needFallbackConvVisual = convVisuals.Count == 0;
                GameObject convHandObj = CustomItemRegistry.CreateConveyorToolHandObject(logicParent, fallbackLayer, needFallbackConvVisual);
                ItemConnection convConn = new ItemConnection();
                convConn.name = conveyorTool.UniqueName;
                convConn.inventoryItem = conveyorTool;
                convConn.obj = convHandObj;
                convConn.objs = convVisuals;

                __instance.allConnections.Add(convConn);
                dict[conveyorTool.UniqueName] = convConn;

                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Registered ConveyorBelt hand tool connection on UseItemController.");
                }
            }

            // 4. 注册电动工具套装（电动刀、电动弓、电动斧、电动铲）
            ElectricToolSystem.RegisterElectricToolsOnController(__instance, dict);
        }
    }
}
