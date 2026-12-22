using System.Collections.Generic;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// 客户端 Prefab 视觉装饰器占位骨架（Phase 3 将承接 CustomItemRegistry 中的 OBJ/PBR/Icon/仪表装配）。
    /// </summary>
    public sealed class ClientPrefabVisualDecorator : IPrefabVisualDecorator
    {
        public Sprite LoadItemIcon(string uniqueName)
        {
            return null;
        }

        public void DecoratePrefab(int itemIndex, GameObject prefabRoot, List<Item_Base> allItems)
        {
        }

        public void AttachHeldToolVisual(UseItemController controller, Transform handBone)
        {
        }
    }
}
