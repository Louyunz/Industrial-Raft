using System;
using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 1. 复用原版 Battery + ItemObjectEnabler 槽位放置机制，将 IR_CableConnector 注册为可放入原版充电口的物品，
    ///    实现“一个充电口一个连接头”、与实体电池互斥、原生 E 键插拔、原生联机与 RGD_Battery 存档持久化；
    /// 2. 客户端通过 RuntimeServices.VisualDecorator.DecorateCableConnectorSlotModel 装配 3D 木板接线座模型，
    ///    ServerOnly 无头模式零视觉开销；
    /// 3. 拦截放入连接头后的发电/耗电/耐久与开关逻辑，确保仅在工业电网供电时对外供电，绝不消耗连接头耐久或触发空引用。
    /// </summary>
    [HarmonyPatch]
    internal static class BatteryPowerPatches
    {
        public static bool IsConnectorInstalled(Battery battery)
        {
            if (battery == null || battery.BatterySlotIsEmpty)
            {
                return false;
            }
            ItemInstance inst = battery.GetBatteryInstance();
            return inst != null && inst.UniqueIndex == PluginInfo.ItemIndexCableConnector;
        }

        private static bool IsGeneratorBatterySlot(Battery battery)
        {
            if (battery == null)
            {
                return false;
            }
            return battery.GetComponentInParent<WindTurbine>() != null
                || battery.GetComponentInParent<BatteryCharger>() != null;
        }

        /// <summary>
        /// 为原版 Battery 槽位的 ItemObjectEnabler 幂等注入 IR_CableConnector 接受项与 3D 槽位模型节点。
        /// </summary>
        public static void EnsureConnectorRegisteredOnBattery(Battery battery)
        {
            if (battery == null || battery.itemEnabler == null)
            {
                return;
            }
            if (GameReflection.ItemObjectEnablerConnections == null)
            {
                return;
            }

            Item_Base connectorItem = CustomItemRegistry.CableConnectorItem;
            if (connectorItem == null)
            {
                connectorItem = ItemManager.GetItemByIndex(PluginInfo.ItemIndexCableConnector);
            }
            if (connectorItem == null)
            {
                return;
            }

            ItemModelConnection[] existing =
                GameReflection.ItemObjectEnablerConnections.GetValue(battery.itemEnabler) as ItemModelConnection[];

            if (existing != null)
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    ItemModelConnection conn = existing[i];
                    if (conn != null && conn.item != null && conn.item.UniqueIndex == connectorItem.UniqueIndex)
                    {
                        return;
                    }
                }
            }

            Transform existingTransform = battery.transform.Find("IR_Model_CableConnector");
            GameObject slotModelObj;
            if (existingTransform != null)
            {
                slotModelObj = existingTransform.gameObject;
            }
            else
            {
                slotModelObj = new GameObject("IR_Model_CableConnector");
                slotModelObj.transform.SetParent(battery.transform, false);
                slotModelObj.transform.localPosition = Vector3.zero;
                slotModelObj.transform.localRotation = Quaternion.identity;
                slotModelObj.transform.localScale = Vector3.one;
                slotModelObj.layer = battery.gameObject.layer;

                // S-C 架构：客户端装配 3D 木板+接线柱+铜导线模型，ServerOnly 为零开销空实现
                RuntimeServices.VisualDecorator.DecorateCableConnectorSlotModel(slotModelObj);
                slotModelObj.SetActive(false);
            }

            int oldLen = existing != null ? existing.Length : 0;
            ItemModelConnection[] expanded = new ItemModelConnection[oldLen + 1];
            if (oldLen > 0)
            {
                Array.Copy(existing, expanded, oldLen);
            }

            ItemModelConnection newConn = new ItemModelConnection();
            newConn.item = connectorItem;
            newConn.model = slotModelObj;
            expanded[oldLen] = newConn;

            GameReflection.ItemObjectEnablerConnections.SetValue(battery.itemEnabler, expanded);
        }

        [HarmonyPatch(typeof(Battery), "Awake")]
        [HarmonyPostfix]
        private static void Battery_Awake_Postfix(Battery __instance)
        {
            EnsureConnectorRegisteredOnBattery(__instance);
        }

        [HarmonyPatch(typeof(Battery), "Start")]
        [HarmonyPostfix]
        private static void Battery_Start_Postfix(Battery __instance)
        {
            EnsureConnectorRegisteredOnBattery(__instance);
            if (IsConnectorInstalled(__instance))
            {
                PowerGridManager.RegisterConnectedBattery(__instance);
            }
        }

        [HarmonyPatch(typeof(Battery), "Insert")]
        [HarmonyPrefix]
        private static void Battery_Insert_Prefix(Battery __instance, int uniqueItemIndex)
        {
            if (uniqueItemIndex == PluginInfo.ItemIndexCableConnector)
            {
                EnsureConnectorRegisteredOnBattery(__instance);
            }
        }

        [HarmonyPatch(typeof(Battery), "Insert")]
        [HarmonyPostfix]
        private static void Battery_Insert_Postfix(Battery __instance, bool __result, int uniqueItemIndex)
        {
            if (__result && uniqueItemIndex == PluginInfo.ItemIndexCableConnector)
            {
                PowerGridManager.RegisterConnectedBattery(__instance);
            }
        }

        [HarmonyPatch(typeof(Battery), "Take")]
        [HarmonyPrefix]
        private static void Battery_Take_Prefix(Battery __instance, out bool __state)
        {
            __state = IsConnectorInstalled(__instance);
        }

        [HarmonyPatch(typeof(Battery), "Take")]
        [HarmonyPostfix]
        private static void Battery_Take_Postfix(Battery __instance, bool __result, bool __state)
        {
            if (__result && __state)
            {
                PowerGridManager.UnregisterConnectedBattery(__instance);
            }
        }

        [HarmonyPatch(typeof(Battery), "CanGiveElectricity", MethodType.Getter)]
        [HarmonyPostfix]
        private static void Battery_CanGiveElectricity_Postfix(Battery __instance, ref bool __result)
        {
            if (IsConnectorInstalled(__instance))
            {
                __result = PowerGridManager.IsBatteryPowered(__instance);
                return;
            }
            if (!__result && PowerGridManager.IsBatteryPowered(__instance))
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(Battery), "BatteryUses", MethodType.Getter)]
        [HarmonyPostfix]
        private static void Battery_BatteryUses_Postfix(Battery __instance, ref int __result)
        {
            if (IsConnectorInstalled(__instance))
            {
                __result = PowerGridManager.IsBatteryPowered(__instance) ? 100 : 0;
                return;
            }
            if (__result <= 0 && PowerGridManager.IsBatteryPowered(__instance))
            {
                __result = 100;
            }
        }

        [HarmonyPatch(typeof(Battery), "NormalizedBatteryLeft", MethodType.Getter)]
        [HarmonyPostfix]
        private static void Battery_NormalizedBatteryLeft_Postfix(Battery __instance, ref float __result)
        {
            if (IsConnectorInstalled(__instance))
            {
                // 发电端（风力涡轮机/生物燃料充电器）返回 1f，避免原版将连接头误判为待充电电池而空烧燃料或播放充电音效
                if (IsGeneratorBatterySlot(__instance))
                {
                    __result = 1f;
                }
                else
                {
                    __result = PowerGridManager.IsBatteryPowered(__instance) ? 1f : 0f;
                }
                return;
            }
            if (__result <= 0f && PowerGridManager.IsBatteryPowered(__instance))
            {
                __result = 1f;
            }
        }

        [HarmonyPatch(typeof(Battery), "RemoveBatteryUsesNetworked")]
        [HarmonyPrefix]
        private static bool Battery_RemoveBatteryUsesNetworked_Prefix(Battery __instance, ref bool __result)
        {
            if (IsConnectorInstalled(__instance))
            {
                __result = PowerGridManager.IsBatteryPowered(__instance);
                return false;
            }
            if (PowerGridManager.IsBatteryPowered(__instance))
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Battery), "AddBatteryUsesNetworked")]
        [HarmonyPrefix]
        private static bool Battery_AddBatteryUsesNetworked_Prefix(Battery __instance, int usesToAdd, ref bool __result)
        {
            if (IsConnectorInstalled(__instance))
            {
                __result = true;
                return false;
            }
            // Electric_Purifier 等原版设备通过传入负数调用 AddBatteryUsesNetworked 扣电；由电网供电时直接放行避免空槽报错
            if (usesToAdd < 0 && PowerGridManager.IsBatteryPowered(__instance))
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Battery), "Update", new Type[0])]
        [HarmonyPrefix]
        private static bool Battery_Update_Prefix(Battery __instance)
        {
            // 槽内为电缆连接头或空槽电网供电时，跳过原版每 10 秒扣减 batteryInstance.Uses 的逻辑
            if (__instance != null && (IsConnectorInstalled(__instance) || (__instance.BatterySlotIsEmpty && PowerGridManager.IsBatteryPowered(__instance))))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Battery), "OnBatteryMessage")]
        [HarmonyPrefix]
        private static bool Battery_OnBatteryMessage_Prefix(Battery __instance, Message_NetworkBehaviour msg, ref bool __result)
        {
            if (__instance == null || msg == null || msg.Type != Messages.Battery_OnOff)
            {
                return true;
            }

            if (IsConnectorInstalled(__instance) || (__instance.BatterySlotIsEmpty && PowerGridManager.IsBatteryPowered(__instance)))
            {
                Message_Battery_OnOff onOff = msg as Message_Battery_OnOff;
                if (onOff != null)
                {
                    bool canPower = PowerGridManager.IsBatteryPowered(__instance);
                    if (Raft_Network.IsHost)
                    {
                        if (onOff.on && canPower)
                        {
                            PowerGridManager.ClearAutoPausedBattery(__instance);
                            __instance.On = true;
                            __result = true;
                            return false;
                        }
                        if (!onOff.on)
                        {
                            PowerGridManager.ClearAutoPausedBattery(__instance);
                            __instance.On = false;
                            __result = true;
                            return false;
                        }
                        __result = false;
                        return false;
                    }
                    PowerGridManager.ClearAutoPausedBattery(__instance);
                    __instance.On = onOff.on;
                    __result = true;
                    return false;
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(BatteryCharger), "AttemptRechargeBattery")]
        [HarmonyPrefix]
        private static bool BatteryCharger_AttemptRechargeBattery_Prefix(Battery battery, ref bool __result)
        {
            if (IsConnectorInstalled(battery))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BatteryCharger), "DoesRequireCharge")]
        [HarmonyPrefix]
        private static bool BatteryCharger_DoesRequireCharge_Prefix(Battery battery, ref bool __result)
        {
            if (IsConnectorInstalled(battery))
            {
                __result = false;
                return false;
            }
            return true;
        }
    }
}
