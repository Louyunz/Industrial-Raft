using HarmonyLib;
using IndustrialRaft.Compat;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 收集网单件移除同步补丁（双端共享）：
    /// 当房主通过 PickupObjectManager.RemovePickupItemNetwork 单件抽走收集网中的漂浮物时，
    /// 客机在收到 Messages.RemoveItem 触发 RemovePickupItem 前同步将目标从所属 ItemCollector.collectedItems 中移除
    /// 并恢复 Collider / WaterFloatSemih2，防止客机本地残留对象池脏引用。
    /// </summary>
    [HarmonyPatch(typeof(PickupObjectManager), "RemovePickupItem", new System.Type[] { typeof(PickupItem_Networked) })]
    public static class CollectionNetCleanupPatch
    {
        [HarmonyPrefix]
        private static void Prefix(PickupItem_Networked pickupNetwork)
        {
            if (pickupNetwork == null)
            {
                return;
            }
            ItemCollector parentCollector = pickupNetwork.GetComponentInParent<ItemCollector>();
            if (parentCollector != null && !parentCollector.playerControlled && parentCollector.collectedItems != null)
            {
                if (parentCollector.collectedItems.Remove(pickupNetwork))
                {
                    VanillaCollectionNetAdapter.RestorePooledPickupState(pickupNetwork);
                }
            }
        }
    }
}
