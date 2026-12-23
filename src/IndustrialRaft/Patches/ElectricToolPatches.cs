using System.Reflection;
using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Items;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 电动工具核心运行时补丁：
    /// 1. 电量消耗不损毁工具（Uses 最低停在 1 代表 0% 耗尽）；
    /// 2. 耗尽状态下禁止使用并提示充电，支持按 R 消耗背包电池应急充能；
    /// 3. 电动斧双倍砍树效率、电动铲双倍挖宝效率。
    /// </summary>
    [HarmonyPatch]
    internal static class ElectricToolPatches
    {
        private static readonly FieldInfo UseCtrlPlayerField = GameReflection.UseItemControllerPlayerNetwork;
        private static readonly FieldInfo AxePlayerField = GameReflection.AxePlayerNetwork;
        private static readonly FieldInfo AxeCanvasField = GameReflection.AxeCanvas;
        private static readonly FieldInfo ShovelTreasureMgrField = GameReflection.ShovelTreasurePointManager;

        private static float _hudTipCooldown;

        private static void ShowHudTip(Network_Player player, string msg)
        {
            if (player == null || !player.IsLocalPlayer)
            {
                return;
            }
            if (Time.time < _hudTipCooldown)
            {
                return;
            }
            _hudTipCooldown = Time.time + 0.6f;
            RaftGameFacade.ShowToast(msg, 2, player);
        }

        // 1. 拦截原版耐久归零销毁：电动工具耗电最低保留 Uses = 1（代表 0% 没电，永不碎裂消失）
        [HarmonyPatch(typeof(PlayerInventory), "RemoveStacksFromSlot")]
        [HarmonyPrefix]
        private static bool PlayerInventory_RemoveStacksFromSlot_Prefix(Slot slot, int stacksToRemove, ref bool __result)
        {
            if (slot == null || slot.IsEmpty || slot.itemInstance == null || !ElectricToolSystem.IsElectricTool(slot.itemInstance.baseItem))
            {
                return true;
            }

            int remove = Mathf.Max(1, stacksToRemove);
            int cur = slot.itemInstance.Uses;
            int next = Mathf.Max(1, cur - remove);
            int delta = next - cur;
            if (delta != 0)
            {
                slot.IncrementUses(delta);
            }
            __result = (next <= 1);
            return false;
        }

        // 2. 拦截 UseItemController.Use：电动工具没电时禁止挥刀/砍树/使用
        [HarmonyPatch(typeof(UseItemController), "Use")]
        [HarmonyPrefix]
        private static bool UseItemController_Use_Prefix(UseItemController __instance)
        {
            if (__instance == null || UseCtrlPlayerField == null)
            {
                return true;
            }
            Network_Player player = UseCtrlPlayerField.GetValue(__instance) as Network_Player;
            Slot slot;
            ItemInstance held = ElectricToolSystem.GetHeldElectricTool(player, out slot);
            if (held != null && ElectricToolSystem.IsDepleted(held))
            {
                ShowHudTip(player, LocalizationStore.T("hud.electric_tool.depleted"));
                return false;
            }
            return true;
        }

        // 3. 手持未满电电动工具按 R 键随时使用背包电池应急充能
        [HarmonyPatch(typeof(UseItemController), "Update")]
        [HarmonyPostfix]
        private static void UseItemController_Update_Postfix(UseItemController __instance)
        {
            if (__instance == null || UseCtrlPlayerField == null || CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }
            Network_Player player = UseCtrlPlayerField.GetValue(__instance) as Network_Player;
            if (player == null || !player.IsLocalPlayer)
            {
                return;
            }
            if (!Input.GetKeyDown(KeyCode.R))
            {
                return;
            }

            Slot slot;
            ItemInstance held = ElectricToolSystem.GetHeldElectricTool(player, out slot);
            if (held == null)
            {
                return;
            }

            string fb;
            ElectricToolSystem.TryRechargeFromInventoryBattery(player, out fb);
            if (!string.IsNullOrEmpty(fb))
            {
                _hudTipCooldown = 0f;
                ShowHudTip(player, fb);
            }
        }

        // 4. 电动斧没电时阻止按住拆块；有电拆块成功时额外消耗 1 点电量
        [HarmonyPatch(typeof(Axe), "Update")]
        [HarmonyPrefix]
        private static bool Axe_Update_Prefix(Axe __instance)
        {
            if (__instance == null || AxePlayerField == null)
            {
                return true;
            }
            ElectricToolTag tag = __instance.GetComponent<ElectricToolTag>();
            if (tag == null || tag.Kind != ElectricToolKind.Axe)
            {
                return true;
            }

            Network_Player player = AxePlayerField.GetValue(__instance) as Network_Player;
            Slot slot;
            ItemInstance held = ElectricToolSystem.GetHeldElectricTool(player, out slot);
            if (held != null && ElectricToolSystem.IsDepleted(held))
            {
                CanvasHelper canvas = AxeCanvasField != null ? AxeCanvasField.GetValue(__instance) as CanvasHelper : null;
                if (canvas != null)
                {
                    canvas.SetLoadCircle(false);
                }
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Axe), "DestroyBlock")]
        [HarmonyPostfix]
        private static void Axe_DestroyBlock_Postfix(Axe __instance, bool __result)
        {
            if (!__result || __instance == null || AxePlayerField == null)
            {
                return;
            }
            ElectricToolTag tag = __instance.GetComponent<ElectricToolTag>();
            if (tag == null || tag.Kind != ElectricToolKind.Axe)
            {
                return;
            }
            Network_Player player = AxePlayerField.GetValue(__instance) as Network_Player;
            if (player != null && player.IsLocalPlayer && player.Inventory != null)
            {
                player.Inventory.RemoveDurabillityFromHotSlot(1);
            }
        }

        // 电动斧砍树双倍效率：命中未枯竭的树木时追加 1 次砍伐收获（房主直接收获，客机发送 AxeHit 联机包）
        [HarmonyPatch(typeof(Axe), "OnAxeHit")]
        [HarmonyPostfix]
        private static void Axe_OnAxeHit_Postfix(Axe __instance)
        {
            if (__instance == null || !__instance.gameObject.activeInHierarchy || AxePlayerField == null)
            {
                return;
            }
            ElectricToolTag tag = __instance.GetComponent<ElectricToolTag>();
            if (tag == null || tag.Kind != ElectricToolKind.Axe)
            {
                return;
            }
            Network_Player player = AxePlayerField.GetValue(__instance) as Network_Player;
            if (player == null || !player.IsLocalPlayer)
            {
                return;
            }

            RaycastHit hit;
            if (Helper.HitAtCursor(out hit, 5f, __instance.hitmask) && hit.transform != null && hit.transform.tag == "Tree")
            {
                HarvestableTree tree = hit.transform.GetComponentInParent<HarvestableTree>();
                if (tree != null && !tree.Depleted)
                {
                    if (Raft_Network.IsHost)
                    {
                        tree.Harvest(player.Inventory);
                    }
                    else if (tree.PickupNetwork != null)
                    {
                        Message_AxeHit extraHit = new Message_AxeHit(Messages.AxeHit, player, player.steamID);
                        extraHit.treeObjectIndex = (int)tree.PickupNetwork.ObjectIndex;
                        extraHit.HitPoint = hit.point;
                        extraHit.HitNormal = hit.normal;
                        player.SendP2P(extraHit, Steamworks.EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game);
                    }
                }
            }
        }

        // 5. 电动铲没电时阻止挖掘，有电挖宝时双倍挖掘进度
        [HarmonyPatch(typeof(Shovel), "ChannelItem")]
        [HarmonyPrefix]
        private static bool Shovel_ChannelItem_Prefix(Shovel __instance, ref bool __result)
        {
            if (__instance == null)
            {
                return true;
            }
            ElectricToolTag tag = __instance.GetComponent<ElectricToolTag>();
            if (tag == null || tag.Kind != ElectricToolKind.Shovel)
            {
                return true;
            }

            Network_Player player = __instance.GetComponentInParent<Network_Player>();
            Slot slot;
            ItemInstance held = ElectricToolSystem.GetHeldElectricTool(player, out slot);
            if (held != null && ElectricToolSystem.IsDepleted(held))
            {
                __instance.ResetShovel();
                ShowHudTip(player, LocalizationStore.T("hud.electric_tool.depleted"));
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Shovel), "DigDown")]
        [HarmonyPostfix]
        private static void Shovel_DigDown_Postfix(Shovel __instance)
        {
            if (__instance == null || !__instance.gameObject.activeInHierarchy)
            {
                return;
            }
            ElectricToolTag tag = __instance.GetComponent<ElectricToolTag>();
            if (tag == null || tag.Kind != ElectricToolKind.Shovel)
            {
                return;
            }
            Network_Player player = __instance.GetComponentInParent<Network_Player>();
            if (player == null || !player.IsLocalPlayer)
            {
                return;
            }
            TreasurePointManager mgr = ShovelTreasureMgrField != null
                ? ShovelTreasureMgrField.GetValue(__instance) as TreasurePointManager
                : ComponentManager<TreasurePointManager>.Value;
            if (mgr == null)
            {
                return;
            }

            float dist;
            TreasurePoint tp = mgr.GetClosestTreasurePointTo(player.FeetPosition, 5f, false, false, out dist);
            if (tp != null && dist < 3f && tp.IsBuried)
            {
                tp.SendNetworkProgressExcevation(1);
            }
        }

        // 6. 电动弓没电时阻止拉弓蓄力
        [HarmonyPatch(typeof(ThrowableComponent), "HandleLocalClient")]
        [HarmonyPrefix]
        private static bool ThrowableComponent_HandleLocalClient_Prefix(ThrowableComponent __instance)
        {
            if (__instance == null)
            {
                return true;
            }
            ElectricToolTag tag = __instance.GetComponent<ElectricToolTag>();
            if (tag == null || tag.Kind != ElectricToolKind.Bow)
            {
                return true;
            }

            Slot slot;
            ItemInstance held = ElectricToolSystem.GetHeldElectricTool(__instance.playerNetwork, out slot);
            if (held != null && ElectricToolSystem.IsDepleted(held))
            {
                ChargeMeter meter = __instance.GetComponent<ChargeMeter>();
                if (meter != null)
                {
                    meter.Reset();
                }
                if (Input.GetMouseButtonDown(0))
                {
                    ShowHudTip(__instance.playerNetwork, LocalizationStore.T("hud.electric_tool.depleted"));
                }
                return false;
            }
            return true;
        }
    }
}
