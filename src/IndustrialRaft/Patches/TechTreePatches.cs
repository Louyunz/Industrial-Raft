using HarmonyLib;
using IndustrialRaft.Systems.TechTree;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 科技树与原版合成菜单联动补丁：
    /// 1. CraftingMenu.InitializeRecipes 会重置全部配方的 Learned=false，补丁在之后立刻回填已解锁科技；
    /// 2. 入局（Inventory_ResearchTable.OnWorldRecievedLate）后强制按科技树状态同步，确保创造模式也不会默认全解锁工业科技。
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
            TechTreeRuntime.SyncRecipesToGame();
        }
    }
}
