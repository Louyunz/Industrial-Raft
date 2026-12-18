using HarmonyLib;
using IndustrialRaft.Systems;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 让所有通过电线连接到运转中发电机的原版 Battery 槽直接通电工作，
    /// 即使槽内未插入实体电池，也不消耗电池耐久且不会触发空引用异常。
    /// </summary>
    [HarmonyPatch]
    internal static class BatteryPowerPatches
    {
        [HarmonyPatch(typeof(Battery), "CanGiveElectricity", MethodType.Getter)]
        [HarmonyPostfix]
        private static void Battery_CanGiveElectricity_Postfix(Battery __instance, ref bool __result)
        {
            if (!__result && PowerGridManager.IsBatteryPowered(__instance))
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(Battery), "BatteryUses", MethodType.Getter)]
        [HarmonyPostfix]
        private static void Battery_BatteryUses_Postfix(Battery __instance, ref int __result)
        {
            if (__result <= 0 && PowerGridManager.IsBatteryPowered(__instance))
            {
                __result = 100;
            }
        }

        [HarmonyPatch(typeof(Battery), "NormalizedBatteryLeft", MethodType.Getter)]
        [HarmonyPostfix]
        private static void Battery_NormalizedBatteryLeft_Postfix(Battery __instance, ref float __result)
        {
            if (__result <= 0f && PowerGridManager.IsBatteryPowered(__instance))
            {
                __result = 1f;
            }
        }

        [HarmonyPatch(typeof(Battery), "RemoveBatteryUsesNetworked")]
        [HarmonyPrefix]
        private static bool Battery_RemoveBatteryUsesNetworked_Prefix(Battery __instance, ref bool __result)
        {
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
            // Electric_Purifier 等原版设备通过传入负数调用 AddBatteryUsesNetworked 扣电；由电网供电时直接放行避免空槽报错
            if (usesToAdd < 0 && PowerGridManager.IsBatteryPowered(__instance))
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Battery), "Update", new System.Type[0])]
        [HarmonyPrefix]
        private static bool Battery_Update_Prefix(Battery __instance)
        {
            // 当空电池槽由外部电线供电时，跳过原版每 10 秒扣减 batteryInstance.Uses 的逻辑，避免空引用
            if (__instance != null && __instance.BatterySlotIsEmpty && PowerGridManager.IsBatteryPowered(__instance))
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

            if (__instance.BatterySlotIsEmpty && PowerGridManager.IsBatteryPowered(__instance))
            {
                Message_Battery_OnOff onOff = msg as Message_Battery_OnOff;
                if (onOff != null)
                {
                    __instance.On = onOff.on;
                    __result = true;
                    return false;
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(Helper), "OnLeaveGame")]
        [HarmonyPostfix]
        private static void Helper_OnLeaveGame_Postfix()
        {
            PowerGridManager.ClearAll();
        }
    }
}
