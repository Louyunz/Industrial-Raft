using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// 电缆连接头手持表现挂件。
    /// 放置逻辑由原版 Battery 槽位（按 E 放入/取回，一槽一接头）处理；
    /// 拉线与断线交互统一由客户端 WireConnectionController 处理（对着已安装连接头按左键直接开始拉线，不再重复扣物品）。
    /// </summary>
    public class WireToolBehaviour : MonoBehaviour
    {
        public void OnSelect()
        {
        }

        public void OnDeSelect()
        {
        }

        public void OnUse()
        {
        }
    }
}
