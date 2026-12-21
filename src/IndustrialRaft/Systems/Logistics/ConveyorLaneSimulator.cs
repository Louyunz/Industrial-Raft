using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 传送带单格上的单个物料状态（零 Unity 依赖，可用于纯逻辑单测）。
    /// Progress: 0.0 = 入口端（后方），1.0 = 出口端（前方）。
    /// </summary>
    public struct ConveyorBeltItem
    {
        public int ItemIndex;
        public float Progress;

        public ConveyorBeltItem(int itemIndex, float progress)
        {
            ItemIndex = itemIndex;
            Progress = progress;
        }
    }

    public enum SplitterOutputChannel
    {
        None = -1,
        Straight = 0,
        Left = 1,
        Right = 2
    }

    /// <summary>
    /// 零 Unity 依赖的单节自动化传送带连续车道模拟器：
    /// 1. 维护最多 MaxSlots 件物料（按 Progress 降序排列，索引 0 为最前端）；
    /// 2. 严格维持 MinItemSpacing 间距与出口背压堆积（前方堵塞时后续物料自动紧贴排队不穿模）；
    /// 3. 提供与 IStatefulMachine 兼容的紧凑无区域性序列化格式。
    /// </summary>
    public sealed class ConveyorLane
    {
        public const int MaxSlots = 3;
        public const float MinItemSpacing = 0.3333f;
        public const float ExitThreshold = 0.985f;

        private readonly List<ConveyorBeltItem> _items = new List<ConveyorBeltItem>(MaxSlots);

        public int Count
        {
            get { return _items.Count; }
        }

        public bool IsEmpty
        {
            get { return _items.Count == 0; }
        }

        public bool IsFull
        {
            get { return _items.Count >= MaxSlots; }
        }

        public ConveyorBeltItem GetItem(int index)
        {
            return _items[index];
        }

        public void Clear()
        {
            _items.Clear();
        }

        public bool CanAcceptAtRear()
        {
            if (_items.Count >= MaxSlots)
            {
                return false;
            }
            if (_items.Count == 0)
            {
                return true;
            }
            ConveyorBeltItem rearmost = _items[_items.Count - 1];
            return rearmost.Progress >= MinItemSpacing - 0.001f;
        }

        public bool TryInsertAtRear(int itemIndex, float initialProgress = 0f)
        {
            if (itemIndex == 0 || !CanAcceptAtRear())
            {
                return false;
            }
            float p = initialProgress;
            if (p < 0f) p = 0f;
            if (p > 1f) p = 1f;
            if (_items.Count > 0)
            {
                float maxAllowed = _items[_items.Count - 1].Progress - MinItemSpacing;
                if (p > maxAllowed)
                {
                    p = maxAllowed;
                }
                if (p < 0f)
                {
                    p = 0f;
                }
            }
            _items.Add(new ConveyorBeltItem(itemIndex, p));
            return true;
        }

        /// <summary>
        /// 供玩家手动按 E 将手中物品放到传送带上：优先放在中后部空档，不与其他物料重叠。
        /// </summary>
        public bool TryInsertManual(int itemIndex)
        {
            if (itemIndex == 0 || _items.Count >= MaxSlots)
            {
                return false;
            }
            if (_items.Count == 0)
            {
                _items.Add(new ConveyorBeltItem(itemIndex, 0.25f));
                return true;
            }
            if (CanAcceptAtRear())
            {
                _items.Add(new ConveyorBeltItem(itemIndex, 0f));
                return true;
            }

            // 尝试在相邻空隙中插入（从后往前找足够宽的空档）
            for (int i = _items.Count - 1; i >= 1; i--)
            {
                float gap = _items[i - 1].Progress - _items[i].Progress;
                if (gap >= MinItemSpacing * 2f - 0.002f)
                {
                    float mid = (_items[i - 1].Progress + _items[i].Progress) * 0.5f;
                    _items.Insert(i, new ConveyorBeltItem(itemIndex, mid));
                    return true;
                }
            }

            // 尝试插在最前端前方空位
            if (1.0f - _items[0].Progress >= MinItemSpacing)
            {
                float frontPos = Math.Min(0.95f, _items[0].Progress + MinItemSpacing);
                _items.Insert(0, new ConveyorBeltItem(itemIndex, frontPos));
                return true;
            }

            return false;
        }

        public bool Advance(float deltaProgress)
        {
            if (_items.Count == 0 || deltaProgress <= 0f)
            {
                return false;
            }

            bool movedAny = false;
            for (int i = 0; i < _items.Count; i++)
            {
                ConveyorBeltItem cur = _items[i];
                float limit = (i == 0)
                    ? 1.0f
                    : (_items[i - 1].Progress - MinItemSpacing);
                if (limit < 0f) limit = 0f;
                if (limit > 1.0f) limit = 1.0f;

                float next = cur.Progress + deltaProgress;
                if (next > limit)
                {
                    next = limit;
                }
                if (next > cur.Progress + 0.00001f)
                {
                    cur.Progress = next;
                    _items[i] = cur;
                    movedAny = true;
                }
            }
            return movedAny;
        }

        public int PeekReadyAtOutlet()
        {
            if (_items.Count == 0)
            {
                return 0;
            }
            return _items[0].Progress >= ExitThreshold ? _items[0].ItemIndex : 0;
        }

        public bool TryConsumeAtOutlet(out int itemIndex)
        {
            itemIndex = 0;
            if (_items.Count == 0 || _items[0].Progress < ExitThreshold)
            {
                return false;
            }
            itemIndex = _items[0].ItemIndex;
            _items.RemoveAt(0);
            return true;
        }

        public bool TryTakeFrontmost(out int itemIndex)
        {
            itemIndex = 0;
            if (_items.Count == 0)
            {
                return false;
            }
            itemIndex = _items[0].ItemIndex;
            _items.RemoveAt(0);
            return true;
        }

        public int TakeAll(List<int> outItemIndices)
        {
            int taken = _items.Count;
            if (outItemIndices != null)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    if (_items[i].ItemIndex != 0)
                    {
                        outItemIndices.Add(_items[i].ItemIndex);
                    }
                }
            }
            _items.Clear();
            return taken;
        }

        public string SerializeCompact()
        {
            if (_items.Count == 0)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder(32);
            for (int i = 0; i < _items.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(_items[i].ItemIndex.ToString(CultureInfo.InvariantCulture));
                sb.Append(':');
                sb.Append(_items[i].Progress.ToString("0.###", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public void DeserializeCompact(string raw)
        {
            _items.Clear();
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }

            string[] tokens = raw.Split(',');
            for (int i = 0; i < tokens.Length && _items.Count < MaxSlots; i++)
            {
                string tok = tokens[i];
                if (string.IsNullOrEmpty(tok)) continue;
                int colon = tok.IndexOf(':');
                if (colon <= 0 || colon >= tok.Length - 1) continue;

                int itemIdx;
                float prog;
                if (int.TryParse(tok.Substring(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out itemIdx)
                    && float.TryParse(tok.Substring(colon + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out prog)
                    && itemIdx != 0)
                {
                    if (prog < 0f) prog = 0f;
                    if (prog > 1f) prog = 1f;
                    _items.Add(new ConveyorBeltItem(itemIdx, prog));
                }
            }

            // 保持按 Progress 降序排列
            _items.Sort(CompareByProgressDesc);
        }

        private static int CompareByProgressDesc(ConveyorBeltItem a, ConveyorBeltItem b)
        {
            return b.Progress.CompareTo(a.Progress);
        }
    }

    /// <summary>
    /// 零 Unity 依赖的三向智能分拣/均衡分流路由器：
    /// - 若 Left/Right 配置了过滤物品且命中，则严格导向对应侧口（避免副产物污染直通主线）；
    /// - 未命中任何过滤的物品，在直通口（Straight）及所有未设过滤的侧口之间按轮询（Round-Robin）均衡分发。
    /// </summary>
    public sealed class ConveyorSplitterRouter
    {
        public int LeftFilterItemIndex;
        public int RightFilterItemIndex;

        private int _roundRobinCursor;
        private bool _dualFilterToggle;

        public int RoundRobinCursor
        {
            get { return _roundRobinCursor; }
            set { _roundRobinCursor = ((value % 3) + 3) % 3; }
        }

        public SplitterOutputChannel ChooseOutput(
            int itemIndex,
            bool straightReady,
            bool leftReady,
            bool rightReady)
        {
            if (itemIndex == 0)
            {
                return SplitterOutputChannel.None;
            }

            bool matchLeft = LeftFilterItemIndex != 0 && LeftFilterItemIndex == itemIndex;
            bool matchRight = RightFilterItemIndex != 0 && RightFilterItemIndex == itemIndex;

            if (matchLeft && matchRight)
            {
                if (leftReady && rightReady)
                {
                    SplitterOutputChannel picked = _dualFilterToggle
                        ? SplitterOutputChannel.Right
                        : SplitterOutputChannel.Left;
                    _dualFilterToggle = !_dualFilterToggle;
                    return picked;
                }
                if (leftReady) return SplitterOutputChannel.Left;
                if (rightReady) return SplitterOutputChannel.Right;
                return SplitterOutputChannel.None;
            }

            if (matchLeft)
            {
                return leftReady ? SplitterOutputChannel.Left : SplitterOutputChannel.None;
            }

            if (matchRight)
            {
                return rightReady ? SplitterOutputChannel.Right : SplitterOutputChannel.None;
            }

            // 未命中侧口过滤：仅允许发往直通口（始终允许）或未设置过滤的侧口
            bool allowStraight = straightReady;
            bool allowLeft = leftReady && LeftFilterItemIndex == 0;
            bool allowRight = rightReady && RightFilterItemIndex == 0;

            for (int step = 0; step < 3; step++)
            {
                int ch = (_roundRobinCursor + step) % 3;
                if (ch == 0 && allowStraight)
                {
                    _roundRobinCursor = 1;
                    return SplitterOutputChannel.Straight;
                }
                if (ch == 1 && allowLeft)
                {
                    _roundRobinCursor = 2;
                    return SplitterOutputChannel.Left;
                }
                if (ch == 2 && allowRight)
                {
                    _roundRobinCursor = 0;
                    return SplitterOutputChannel.Right;
                }
            }

            return SplitterOutputChannel.None;
        }
    }
}
