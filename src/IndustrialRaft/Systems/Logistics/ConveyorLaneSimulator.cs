using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 连续传送带上的单个物料状态（零 Unity 依赖，可用于纯逻辑单测）。
    /// DistanceMeters: 0.0 = 起点端口，LengthMeters = 终点端口。
    /// </summary>
    public struct ConveyorBeltItem
    {
        public int ItemIndex;
        public float DistanceMeters;
        public string ExclusiveString;

        public ConveyorBeltItem(int itemIndex, float distanceMeters, string exclusiveString = null)
        {
            ItemIndex = itemIndex;
            DistanceMeters = distanceMeters;
            ExclusiveString = exclusiveString;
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
    /// 零 Unity 依赖的可变长度连续传送带车道模拟器（支持 0.5m ~ 10.0m 任意长度连续带）：
    /// 1. 按物理米数推进物料，严格维持 MinItemSpacingMeters (0.50m) 最小间距与自然背压排队；
    /// 2. 最多可按带长自动容纳 Math.Max(1, Floor(length / 0.50m)) 件物料（10m 传送带可同时运载 20 件！）；
    /// 3. 提供与 IStatefulMachine / 存档快照兼容的紧凑无区域性序列化格式。
    /// </summary>
    public sealed class ConveyorLane
    {
        public static float MinItemSpacingMeters
        {
            get
            {
                ConveyorBeltConfig cfg = GameConfigStore.GetConveyorBeltConfig();
                return cfg != null ? cfg.MinItemSpacingMeters : 0f;
            }
        }

        public const float ExitThresholdMarginMeters = 0.03f;

        private readonly List<ConveyorBeltItem> _items = new List<ConveyorBeltItem>(24);
        private float _lengthMeters = 1.50f;
        private int _maxSlots = 3;

        public ConveyorLane(float lengthMeters = 1.50f)
        {
            SetLength(lengthMeters);
        }

        public float LengthMeters
        {
            get { return _lengthMeters; }
        }

        public int MaxSlots
        {
            get { return _maxSlots; }
        }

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
            get { return _items.Count >= _maxSlots; }
        }

        public void SetLength(float lengthMeters)
        {
            _lengthMeters = lengthMeters < 0.35f ? 0.35f : lengthMeters;
            float spacing = MinItemSpacingMeters;
            _maxSlots = spacing > 0.01f ? Math.Max(1, (int)Math.Floor(_lengthMeters / spacing + 0.001f)) : 0;
        }

        public ConveyorBeltItem GetItem(int index)
        {
            return _items[index];
        }

        public void Clear()
        {
            _items.Clear();
        }

        public bool CanAcceptAtStart()
        {
            if (_items.Count >= _maxSlots)
            {
                return false;
            }
            if (_items.Count == 0)
            {
                return true;
            }
            ConveyorBeltItem rearmost = _items[_items.Count - 1];
            return rearmost.DistanceMeters >= MinItemSpacingMeters - 0.005f;
        }

        public bool TryInsertAtStart(int itemIndex, float initialDistanceMeters = 0f, string exclusiveString = null)
        {
            if (itemIndex == 0 || !CanAcceptAtStart())
            {
                return false;
            }
            float d = initialDistanceMeters;
            if (d < 0f) d = 0f;
            if (d > _lengthMeters) d = _lengthMeters;
            if (_items.Count > 0)
            {
                float maxAllowed = _items[_items.Count - 1].DistanceMeters - MinItemSpacingMeters;
                if (d > maxAllowed) d = maxAllowed;
                if (d < 0f) d = 0f;
            }
            _items.Add(new ConveyorBeltItem(itemIndex, d, exclusiveString));
            return true;
        }

        public bool TryInsertAtDistance(int itemIndex, float targetDistMeters, string exclusiveString = null)
        {
            if (itemIndex == 0 || _items.Count >= _maxSlots)
            {
                return false;
            }
            float d = targetDistMeters;
            if (d < 0f) d = 0f;
            if (d > _lengthMeters) d = _lengthMeters;

            if (_items.Count == 0)
            {
                _items.Add(new ConveyorBeltItem(itemIndex, d, exclusiveString));
                return true;
            }

            // 检查是否可安全插入目标位置（与前后物料保持 MinItemSpacingMeters）
            int insertIdx = _items.Count;
            for (int i = 0; i < _items.Count; i++)
            {
                if (d >= _items[i].DistanceMeters)
                {
                    insertIdx = i;
                    break;
                }
            }

            bool clearAhead = (insertIdx == 0) || (_items[insertIdx - 1].DistanceMeters - d >= MinItemSpacingMeters - 0.01f);
            bool clearBehind = (insertIdx == _items.Count) || (d - _items[insertIdx].DistanceMeters >= MinItemSpacingMeters - 0.01f);
            if (clearAhead && clearBehind)
            {
                _items.Insert(insertIdx, new ConveyorBeltItem(itemIndex, d, exclusiveString));
                return true;
            }

            return TryInsertAtStart(itemIndex, 0f, exclusiveString);
        }

        public bool Advance(float deltaMeters)
        {
            if (_items.Count == 0 || deltaMeters <= 0f)
            {
                return false;
            }

            bool movedAny = false;
            for (int i = 0; i < _items.Count; i++)
            {
                ConveyorBeltItem cur = _items[i];
                float limit = (i == 0)
                    ? _lengthMeters
                    : (_items[i - 1].DistanceMeters - MinItemSpacingMeters);
                if (limit < 0f) limit = 0f;
                if (limit > _lengthMeters) limit = _lengthMeters;

                float next = cur.DistanceMeters + deltaMeters;
                if (next > limit) next = limit;
                if (next > cur.DistanceMeters + 0.0001f)
                {
                    cur.DistanceMeters = next;
                    _items[i] = cur;
                    movedAny = true;
                }
            }
            return movedAny;
        }

        public int PeekReadyAtEnd()
        {
            if (_items.Count == 0) return 0;
            return _items[0].DistanceMeters >= (_lengthMeters - ExitThresholdMarginMeters)
                ? _items[0].ItemIndex
                : 0;
        }

        public bool PeekReadyAtEnd(out int itemIndex, out string exclusiveString)
        {
            itemIndex = 0;
            exclusiveString = null;
            if (_items.Count == 0 || _items[0].DistanceMeters < (_lengthMeters - ExitThresholdMarginMeters))
            {
                return false;
            }
            itemIndex = _items[0].ItemIndex;
            exclusiveString = _items[0].ExclusiveString;
            return itemIndex != 0;
        }

        public bool TryConsumeAtEnd(out int itemIndex)
        {
            string ignored;
            return TryConsumeAtEnd(out itemIndex, out ignored);
        }

        public bool TryConsumeAtEnd(out int itemIndex, out string exclusiveString)
        {
            itemIndex = 0;
            exclusiveString = null;
            if (_items.Count == 0 || _items[0].DistanceMeters < (_lengthMeters - ExitThresholdMarginMeters))
            {
                return false;
            }
            itemIndex = _items[0].ItemIndex;
            exclusiveString = _items[0].ExclusiveString;
            _items.RemoveAt(0);
            return true;
        }

        public bool TryTakeFrontmost(out int itemIndex)
        {
            string ignored;
            return TryTakeFrontmost(out itemIndex, out ignored);
        }

        public bool TryTakeFrontmost(out int itemIndex, out string exclusiveString)
        {
            itemIndex = 0;
            exclusiveString = null;
            if (_items.Count == 0) return false;
            itemIndex = _items[0].ItemIndex;
            exclusiveString = _items[0].ExclusiveString;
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

        public int TakeAllItems(List<ConveyorBeltItem> outItems)
        {
            int taken = _items.Count;
            if (outItems != null)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    if (_items[i].ItemIndex != 0)
                    {
                        outItems.Add(_items[i]);
                    }
                }
            }
            _items.Clear();
            return taken;
        }

        public string SerializeCompact()
        {
            if (_items.Count == 0) return string.Empty;
            StringBuilder sb = new StringBuilder(_items.Count * 16);
            for (int i = 0; i < _items.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(_items[i].ItemIndex.ToString(CultureInfo.InvariantCulture));
                sb.Append(':');
                sb.Append(_items[i].DistanceMeters.ToString("0.###", CultureInfo.InvariantCulture));
                if (!string.IsNullOrEmpty(_items[i].ExclusiveString))
                {
                    sb.Append(':');
                    sb.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(_items[i].ExclusiveString)));
                }
            }
            return sb.ToString();
        }

        public void DeserializeCompact(string raw)
        {
            _items.Clear();
            if (string.IsNullOrEmpty(raw)) return;

            string[] tokens = raw.Split(',');
            for (int i = 0; i < tokens.Length && _items.Count < _maxSlots; i++)
            {
                string tok = tokens[i];
                if (string.IsNullOrEmpty(tok)) continue;
                int firstColon = tok.IndexOf(':');
                if (firstColon <= 0 || firstColon >= tok.Length - 1) continue;
                int secondColon = tok.IndexOf(':', firstColon + 1);

                string idxStr = tok.Substring(0, firstColon);
                string distStr = secondColon > firstColon
                    ? tok.Substring(firstColon + 1, secondColon - firstColon - 1)
                    : tok.Substring(firstColon + 1);
                string meta = null;
                if (secondColon > firstColon && secondColon < tok.Length - 1)
                {
                    try
                    {
                        meta = Encoding.UTF8.GetString(Convert.FromBase64String(tok.Substring(secondColon + 1)));
                    }
                    catch
                    {
                        meta = null;
                    }
                }

                int itemIdx;
                float dist;
                if (int.TryParse(idxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out itemIdx)
                    && float.TryParse(distStr, NumberStyles.Float, CultureInfo.InvariantCulture, out dist)
                    && itemIdx != 0)
                {
                    if (dist < 0f) dist = 0f;
                    if (dist > _lengthMeters) dist = _lengthMeters;
                    _items.Add(new ConveyorBeltItem(itemIdx, dist, meta));
                }
            }

            _items.Sort(CompareByDistDesc);
        }

        private static int CompareByDistDesc(ConveyorBeltItem a, ConveyorBeltItem b)
        {
            return b.DistanceMeters.CompareTo(a.DistanceMeters);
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

        public bool CanRouteToAnyConnectedOutput(
            int itemIndex,
            bool straightConnected,
            bool leftConnected,
            bool rightConnected)
        {
            if (itemIndex == 0) return false;

            bool matchLeft = LeftFilterItemIndex != 0 && LeftFilterItemIndex == itemIndex;
            bool matchRight = RightFilterItemIndex != 0 && RightFilterItemIndex == itemIndex;

            if (matchLeft && matchRight)
            {
                return leftConnected || rightConnected;
            }
            if (matchLeft)
            {
                return leftConnected;
            }
            if (matchRight)
            {
                return rightConnected;
            }

            return straightConnected
                || (leftConnected && LeftFilterItemIndex == 0)
                || (rightConnected && RightFilterItemIndex == 0);
        }

        public SplitterOutputChannel ChooseOutput(
            int itemIndex,
            bool straightReady,
            bool leftReady,
            bool rightReady)
        {
            if (itemIndex == 0) return SplitterOutputChannel.None;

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

            if (matchLeft) return leftReady ? SplitterOutputChannel.Left : SplitterOutputChannel.None;
            if (matchRight) return rightReady ? SplitterOutputChannel.Right : SplitterOutputChannel.None;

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
