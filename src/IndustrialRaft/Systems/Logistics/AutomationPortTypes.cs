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
    /// 传送带、分拣器、提升机、装卸器只依赖此接口，不直接耦合任何具体机器或物品枚举；
    /// 同步支持可选 exclusiveString 元数据透传（如转基因种子/作物的 IRG2| 基因载荷）。
    /// </summary>
    public interface IItemPortHandler
    {
        /// <summary>
        /// 预检：当前端口是否允许接收指定 itemIndex（Raft ItemManager 唯一索引）。
        /// </summary>
        bool CanAccept(int itemIndex);

        /// <summary>
        /// 带元数据预检：支持校验携带 exclusiveString（如转基因载荷）的物品是否可接收。
        /// </summary>
        bool CanAccept(int itemIndex, string exclusiveString);

        /// <summary>
        /// 推入物品：返回实际接收数量（0 表示拒收或已满，避免调用方误扣库存）。
        /// </summary>
        int TryPush(int itemIndex, int maxCount);

        /// <summary>
        /// 带元数据推入物品：返回实际接收数量并保留 exclusiveString。
        /// </summary>
        int TryPush(int itemIndex, int maxCount, string exclusiveString);

        /// <summary>
        /// 预览下一个可提取的物品索引（filterItemIndex == 0 表示任意物品，返回 0 表示当前无可提取物品）。
        /// </summary>
        int PeekAvailableItem(int filterItemIndex);

        /// <summary>
        /// 拉取物品：filterItemIndex == 0 表示任意可用物品，非 0 表示按过滤提取（支持主产物、副产物与分拣器）。
        /// </summary>
        bool TryPull(int filterItemIndex, out int itemIndex, out int count);

        /// <summary>
        /// 带元数据拉取物品：同时返回该物品携带的 exclusiveString（无元数据时为 null 或空串）。
        /// </summary>
        bool TryPull(int filterItemIndex, out int itemIndex, out int count, out string exclusiveString);
    }

    /// <summary>
    /// 零样板委托适配器：允许任意机器通过组合回调绑定端口，无需为每种机器重写独立适配类。
    /// 旧机器只传无元数据回调即可零改动工作；未提供元数据回调时默认拒收携带基因载荷（exclusiveString 非空）的物品以防丢数据。
    /// </summary>
    public sealed class DelegateItemPortHandler : IItemPortHandler
    {
        public delegate bool PullItemDelegate(int filterItemIndex, out int itemIndex, out int count);
        public delegate bool PullItemWithMetadataDelegate(int filterItemIndex, out int itemIndex, out int count, out string exclusiveString);

        private readonly Func<int, bool> _canAccept;
        private readonly Func<int, int, int> _tryPush;
        private readonly Func<int, int> _peekAvailable;
        private readonly PullItemDelegate _tryPull;

        private readonly Func<int, string, bool> _canAcceptMeta;
        private readonly Func<int, int, string, int> _tryPushMeta;
        private readonly PullItemWithMetadataDelegate _tryPullMeta;

        public DelegateItemPortHandler(
            Func<int, bool> canAccept = null,
            Func<int, int, int> tryPush = null,
            Func<int, int> peekAvailable = null,
            PullItemDelegate tryPull = null,
            Func<int, string, bool> canAcceptMeta = null,
            Func<int, int, string, int> tryPushMeta = null,
            PullItemWithMetadataDelegate tryPullMeta = null)
        {
            _canAccept = canAccept;
            _tryPush = tryPush;
            _peekAvailable = peekAvailable;
            _tryPull = tryPull;
            _canAcceptMeta = canAcceptMeta;
            _tryPushMeta = tryPushMeta;
            _tryPullMeta = tryPullMeta;
        }

        public bool CanAccept(int itemIndex)
        {
            return CanAccept(itemIndex, null);
        }

        public bool CanAccept(int itemIndex, string exclusiveString)
        {
            if (itemIndex == 0)
            {
                return false;
            }
            if (_canAcceptMeta != null)
            {
                return _canAcceptMeta(itemIndex, exclusiveString);
            }
            if (!string.IsNullOrEmpty(exclusiveString))
            {
                return false;
            }
            return _canAccept != null && _canAccept(itemIndex);
        }

        public int TryPush(int itemIndex, int maxCount)
        {
            return TryPush(itemIndex, maxCount, null);
        }

        public int TryPush(int itemIndex, int maxCount, string exclusiveString)
        {
            if (itemIndex == 0 || maxCount <= 0 || !CanAccept(itemIndex, exclusiveString))
            {
                return 0;
            }
            if (_tryPushMeta != null)
            {
                return _tryPushMeta(itemIndex, maxCount, exclusiveString);
            }
            if (!string.IsNullOrEmpty(exclusiveString))
            {
                return 0;
            }
            return _tryPush != null ? _tryPush(itemIndex, maxCount) : 0;
        }

        /// <summary>
        /// 创建带强制处理范围校验的机器输入端口处理器（默认拒绝：范围外物品绝不进入存储，直接留在传送带上）。
        /// </summary>
        public static DelegateItemPortHandler CreateMachineInput(
            Func<int, bool> isInProcessingScope,
            Func<int, bool> canStoreNow,
            Func<int, int, int> tryPush)
        {
            return new DelegateItemPortHandler(
                canAccept: delegate(int itemIndex)
                {
                    if (itemIndex == 0 || isInProcessingScope == null || !isInProcessingScope(itemIndex))
                    {
                        return false;
                    }
                    return canStoreNow == null || canStoreNow(itemIndex);
                },
                tryPush: delegate(int itemIndex, int maxCount)
                {
                    if (itemIndex == 0 || maxCount <= 0 || isInProcessingScope == null || !isInProcessingScope(itemIndex))
                    {
                        return 0;
                    }
                    return tryPush != null ? tryPush(itemIndex, maxCount) : 0;
                });
        }

        /// <summary>
        /// 创建支持 exclusiveString 元数据透传的机器输入端口处理器（默认拒绝：范围外物品绝不进入存储，直接留在传送带上）。
        /// </summary>
        public static DelegateItemPortHandler CreateMachineInputWithMetadata(
            Func<int, string, bool> isInProcessingScope,
            Func<int, string, bool> canStoreNow,
            Func<int, int, string, int> tryPush)
        {
            return new DelegateItemPortHandler(
                canAcceptMeta: delegate(int itemIndex, string exclusiveString)
                {
                    if (itemIndex == 0 || isInProcessingScope == null || !isInProcessingScope(itemIndex, exclusiveString))
                    {
                        return false;
                    }
                    return canStoreNow == null || canStoreNow(itemIndex, exclusiveString);
                },
                tryPushMeta: delegate(int itemIndex, int maxCount, string exclusiveString)
                {
                    if (itemIndex == 0 || maxCount <= 0 || isInProcessingScope == null || !isInProcessingScope(itemIndex, exclusiveString))
                    {
                        return 0;
                    }
                    return tryPush != null ? tryPush(itemIndex, maxCount, exclusiveString) : 0;
                });
        }

        public int PeekAvailableItem(int filterItemIndex)
        {
            return _peekAvailable != null ? _peekAvailable(filterItemIndex) : 0;
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count)
        {
            string ignored;
            return TryPull(filterItemIndex, out itemIndex, out count, out ignored);
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count, out string exclusiveString)
        {
            itemIndex = 0;
            count = 0;
            exclusiveString = null;
            if (_tryPullMeta != null)
            {
                return _tryPullMeta(filterItemIndex, out itemIndex, out count, out exclusiveString);
            }
            if (_tryPull == null)
            {
                return false;
            }
            return _tryPull(filterItemIndex, out itemIndex, out count);
        }
    }

    /// <summary>
    /// 处理范围保护包装器（默认拒绝）：
    /// 在任意 IItemPortHandler 外层强制校验物品是否属于机器处理范围，范围外物品拒收并留在传送带上。
    /// </summary>
    public sealed class ScopedItemPortHandler : IItemPortHandler
    {
        private readonly IItemPortHandler _inner;
        private readonly Func<int, bool> _scopeSimple;
        private readonly Func<int, string, bool> _scopeMeta;

        public ScopedItemPortHandler(IItemPortHandler inner, Func<int, bool> isInProcessingScope)
        {
            _inner = inner;
            _scopeSimple = isInProcessingScope;
            _scopeMeta = null;
        }

        public ScopedItemPortHandler(IItemPortHandler inner, Func<int, string, bool> isInProcessingScope)
        {
            _inner = inner;
            _scopeSimple = null;
            _scopeMeta = isInProcessingScope;
        }

        public bool IsInScope(int itemIndex, string exclusiveString)
        {
            if (itemIndex == 0)
            {
                return false;
            }
            if (_scopeMeta != null)
            {
                return _scopeMeta(itemIndex, exclusiveString);
            }
            if (_scopeSimple == null || !string.IsNullOrEmpty(exclusiveString))
            {
                return false;
            }
            return _scopeSimple(itemIndex);
        }

        public bool CanAccept(int itemIndex)
        {
            return CanAccept(itemIndex, null);
        }

        public bool CanAccept(int itemIndex, string exclusiveString)
        {
            return _inner != null && IsInScope(itemIndex, exclusiveString) && _inner.CanAccept(itemIndex, exclusiveString);
        }

        public int TryPush(int itemIndex, int maxCount)
        {
            return TryPush(itemIndex, maxCount, null);
        }

        public int TryPush(int itemIndex, int maxCount, string exclusiveString)
        {
            if (maxCount <= 0 || !CanAccept(itemIndex, exclusiveString))
            {
                return 0;
            }
            return _inner.TryPush(itemIndex, maxCount, exclusiveString);
        }

        public int PeekAvailableItem(int filterItemIndex)
        {
            return _inner != null ? _inner.PeekAvailableItem(filterItemIndex) : 0;
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count)
        {
            string ignored;
            return TryPull(filterItemIndex, out itemIndex, out count, out ignored);
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count, out string exclusiveString)
        {
            itemIndex = 0;
            count = 0;
            exclusiveString = null;
            if (_inner == null)
            {
                return false;
            }
            return _inner.TryPull(filterItemIndex, out itemIndex, out count, out exclusiveString);
        }
    }
}
