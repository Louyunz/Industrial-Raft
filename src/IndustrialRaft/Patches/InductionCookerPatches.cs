using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 电磁炉共享补丁（所有运行角色挂载：ServerOnly / ListenHost / ClientOnly）：
    /// 1. 在原版烹饪锅放置时挂载 InductionCookerNode；
    /// 2. 已安装电磁炉且通电时，将原版燃料槽视为无限燃料且不消耗木板；断电或跳闸时停止供热。
    /// </summary>
    [HarmonyPatch]
    internal static class InductionCookerSharedPatches
    {
        [HarmonyPatch(typeof(CookingTable_Pot), "OnBlockPlaced")]
        [HarmonyPostfix]
        private static void CookingTablePot_OnBlockPlaced_Postfix(CookingTable_Pot __instance)
        {
            if (__instance != null)
            {
                InductionCookerNode.EnsureAttached(__instance);
            }
        }

        [HarmonyPatch(typeof(Fuel), "GetFuelCount")]
        [HarmonyPostfix]
        private static void Fuel_GetFuelCount_Postfix(Fuel __instance, ref int __result)
        {
            InductionCookerNode cooker = InductionCookerNode.FindByFuel(__instance);
            if (cooker != null && cooker.IsInstalled)
            {
                __result = cooker.IsInfiniteFuelActive ? 1 : 0;
            }
        }

        [HarmonyPatch(typeof(Fuel), "HasMaxFuel")]
        [HarmonyPostfix]
        private static void Fuel_HasMaxFuel_Postfix(Fuel __instance, ref bool __result)
        {
            InductionCookerNode cooker = InductionCookerNode.FindByFuel(__instance);
            if (cooker != null && cooker.IsInstalled)
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(Fuel), "StartBurning")]
        [HarmonyPrefix]
        private static bool Fuel_StartBurning_Prefix(Fuel __instance)
        {
            InductionCookerNode cooker = InductionCookerNode.FindByFuel(__instance);
            if (cooker == null || !cooker.IsInstalled)
            {
                return true;
            }

            if (cooker.IsInfiniteFuelActive && GameReflection.FuelBurningFuel != null)
            {
                GameReflection.FuelBurningFuel.SetValue(__instance, true);
            }
            return false;
        }

        [HarmonyPatch(typeof(Fuel), "UpdateFuel")]
        [HarmonyPrefix]
        private static bool Fuel_UpdateFuel_Prefix(Fuel __instance)
        {
            InductionCookerNode cooker = InductionCookerNode.FindByFuel(__instance);
            if (cooker == null || !cooker.IsInstalled)
            {
                return true;
            }

            // 电磁炉工作期间抑制原版木柴火焰粒子与柴火音效，且永不消耗燃料计时
            cooker.SuppressVanillaFuelEffects();
            if (!cooker.IsInfiniteFuelActive && __instance.IsBurning())
            {
                __instance.StopBurning();
            }
            return false;
        }

        [HarmonyPatch(typeof(Fuel), "RefreshFuelModels")]
        [HarmonyPostfix]
        private static void Fuel_RefreshFuelModels_Postfix(Fuel __instance)
        {
            InductionCookerNode cooker = InductionCookerNode.FindByFuel(__instance);
            if (cooker != null && cooker.IsInstalled)
            {
                cooker.SuppressVanillaFuelEffects();
            }
        }

        [HarmonyPatch(typeof(RGD_Fuel), MethodType.Constructor, new System.Type[] { typeof(Fuel) })]
        [HarmonyPostfix]
        private static void RGD_Fuel_Ctor_Postfix(RGD_Fuel __instance, Fuel fuel)
        {
            if (__instance == null || fuel == null)
            {
                return;
            }
            InductionCookerNode cooker = InductionCookerNode.FindByFuel(fuel);
            if (cooker != null && cooker.IsInstalled)
            {
                __instance.fuelCount = InductionCookerLogic.ComputePersistedFuelCount(true, cooker.GetRealFuelCount());
                __instance.fuelTimer = 0f;
            }
        }
    }

    /// <summary>
    /// 电磁炉客户端交互补丁（仅 ClientModule 挂载，ServerOnly 无头服零注册）：
    /// 拦截原版烹饪锅燃料槽准星交互，支持手持电磁炉按 E 安装以及对准已装电磁炉按 E 拆下收回，
    /// 所有状态变更均经 IndustrialNetworkSync 房主权威路由，所有文案均经 LocalizationStore.T 读取。
    /// </summary>
    [HarmonyPatch]
    internal static class InductionCookerClientPatches
    {
        [HarmonyPatch(typeof(FuelNetwork), "OnIsRayed")]
        [HarmonyPrefix]
        private static bool FuelNetwork_OnIsRayed_Prefix(FuelNetwork __instance)
        {
            if (__instance == null || RaftGameFacade.IsAnyMenuOpen || PlayerItemManager.IsBusy)
            {
                return true;
            }

            CookingTable_Pot pot = __instance.GetComponentInParent<CookingTable_Pot>();
            if (pot == null)
            {
                return true;
            }

            if (!Helper.LocalPlayerIsWithinDistance(__instance.transform.position, Player.UseDistance))
            {
                return true;
            }

            InductionCookerNode cooker = InductionCookerNode.EnsureAttached(pot);
            if (cooker == null)
            {
                return true;
            }

            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null)
            {
                return true;
            }

            Item_Base heldItem = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
            string heldName = heldItem != null ? heldItem.UniqueName : string.Empty;

            // 手持电缆连接头时让渡 HUD 给 WireToolBehaviour
            if (heldName == PluginInfo.ItemNameCableConnector)
            {
                return false;
            }

            if (cooker.IsInstalled)
            {
                string prompt = LocalizationStore.T("hud.induction_cooker.prompt_uninstall");
                RuntimeServices.Hud.ShowInteractPrompt(localPlayer, prompt);

                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string feedback;
                    if (IndustrialNetworkSync.RequestMachineCommand(cooker, "uninstall", null, out feedback))
                    {
                        if (!Cheat.UseGodMode && localPlayer.Inventory != null)
                        {
                            localPlayer.Inventory.AddItem(PluginInfo.ItemNameInductionCooker, 1);
                        }
                    }
                }
                return false;
            }

            // 未安装电磁炉：仅当玩家手持电磁炉时拦截并提示安装，否则放行原版放木板逻辑
            if (heldName == PluginInfo.ItemNameInductionCooker)
            {
                string prompt = LocalizationStore.T("hud.induction_cooker.prompt_install");
                RuntimeServices.Hud.ShowInteractPrompt(localPlayer, prompt);

                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    int existingFuelCount = cooker.GetRealFuelCount();
                    Item_Base existingFuelItem = cooker.TargetFuel != null ? cooker.TargetFuel.fuelItem : null;
                    string feedback;
                    if (IndustrialNetworkSync.RequestMachineCommand(cooker, "install", null, out feedback))
                    {
                        if (!Cheat.UseGodMode && localPlayer.Inventory != null)
                        {
                            localPlayer.Inventory.RemoveItem(PluginInfo.ItemNameInductionCooker, 1);
                            if (existingFuelCount > 0 && existingFuelItem != null && !string.IsNullOrEmpty(existingFuelItem.UniqueName))
                            {
                                localPlayer.Inventory.AddItem(existingFuelItem.UniqueName, existingFuelCount);
                            }
                        }
                    }
                }
                return false;
            }

            return true;
        }

        [HarmonyPatch(typeof(FuelNetwork), "OnRayExit")]
        [HarmonyPostfix]
        private static void FuelNetwork_OnRayExit_Postfix(FuelNetwork __instance)
        {
            if (__instance == null)
            {
                return;
            }
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer != null)
            {
                RuntimeServices.Hud.HideInteractPrompt(localPlayer);
            }
        }
    }
}
