using HarmonyLib;
using IndustrialRaft.Systems.TechTree;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 科技树与原版合成菜单 / 创造模式联动补丁：
    /// 1. CraftingMenu.InitializeRecipes 会重置全部配方的 Learned=false，补丁在之后立刻回填已解锁科技；
    /// 2. 创造模式入局（Inventory_ResearchTable.OnWorldRecievedLate）时同步全解锁科技树，使超级计算机屏幕状态一致。
    /// </summary>
    [HarmonyPatch]
    internal static class TechTreePatches
    {
        [HarmonyPatch(typeof(CraftingMenu), "InitializeRecipes")]
        [HarmonyPostfix]
        private static void CraftingMenu_InitializeRecipes_Postfix()
        {
            TechTreeRuntime.SyncRecipesToGame();
        }

        [HarmonyPatch(typeof(Inventory_ResearchTable), "OnWorldRecievedLate")]
        [HarmonyPostfix]
        private static void Inventory_ResearchTable_OnWorldRecievedLate_Postfix()
        {
            TechTreeRuntime.UnlockAllForCreativeMode();
        }
    }
}
