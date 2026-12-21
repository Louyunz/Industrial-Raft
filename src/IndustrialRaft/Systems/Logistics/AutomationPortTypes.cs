using System;

namespace IndustrialRaft.Systems.Logistics
{
    public enum AutomationPortDirection
    {
        Input = 1,
        Output = 2,
        Bidirectional = 3
    }

    public enum AutomationTransportMedium
    {
        SolidBelt = 1,
        FluidPipe = 2,
        Pneumatic = 3
    }

    /// <summary>
    /// 通用物品端口能力接口（组合式物流底座）：
    /// 传送带、分拣器、提升机、装卸器只依赖此接口，不直接耦合任何具体机器或物品枚举。
    /// </summary>
    public interface IItemPortHandler
    {
        /// <summary>
        /// 预检：当前端口是否允许接收指定 itemIndex（Raft ItemManager 唯一索引）。
        /// </summary>
        bool CanAccept(int itemIndex);

        /// <summary>
        /// 推入物品：返回实际接收数量（0 表示拒收或已满，避免调用方误扣库存）。
        /// </summary>
        int TryPush(int itemIndex, int maxCount);

        /// <summary>
        /// 预览下一个可提取的物品索引（filterItemIndex == 0 表示任意物品，返回 0 表示当前无可提取物品）。
        /// </summary>
        int PeekAvailableItem(int filterItemIndex);

        /// <summary>
        /// 拉取物品：filterItemIndex == 0 表示任意可用物品，非 0 表示按过滤提取（支持主产物、副产物与分拣器）。
        /// </summary>
        bool TryPull(int filterItemIndex, out int itemIndex, out int count);
    }

    /// <summary>
    /// 零样板委托适配器：允许任意机器通过组合回调绑定端口，无需为每种机器重写独立适配类。
    /// </summary>
    public sealed class DelegateItemPortHandler : IItemPortHandler
    {
        public delegate bool PullItemDelegate(int filterItemIndex, out int itemIndex, out int count);

        private readonly Func<int, bool> _canAccept;
        private readonly Func<int, int, int> _tryPush;
        private readonly Func<int, int> _peekAvailable;
        private readonly PullItemDelegate _tryPull;

        public DelegateItemPortHandler(
            Func<int, bool> canAccept = null,
            Func<int, int, int> tryPush = null,
            Func<int, int> peekAvailable = null,
            PullItemDelegate tryPull = null)
        {
            _canAccept = canAccept;
            _tryPush = tryPush;
            _peekAvailable = peekAvailable;
            _tryPull = tryPull;
        }

        public bool CanAccept(int itemIndex)
        {
            return _canAccept != null && itemIndex != 0 && _canAccept(itemIndex);
        }

        public int TryPush(int itemIndex, int maxCount)
        {
            if (_tryPush == null || itemIndex == 0 || maxCount <= 0)
            {
                return 0;
            }
            return _tryPush(itemIndex, maxCount);
        }

        public int PeekAvailableItem(int filterItemIndex)
        {
            return _peekAvailable != null ? _peekAvailable(filterItemIndex) : 0;
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (_tryPull == null)
            {
                return false;
            }
            return _tryPull(filterItemIndex, out itemIndex, out count);
        }
    }
}
