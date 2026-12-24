using System;
using IndustrialRaft.Systems.Fluids;

namespace IndustrialRaft.Systems.TechTree
{
    public enum SupercomputerStallReason
    {
        None = 0,
        SwitchOff = 1,
        GridTripped = 2,
        NoPower = 3,
        NoBoards = 4,
        NoWater = 5
    }

    public struct SupercomputerTickResult
    {
        public bool IsComputing;
        public bool ConsumedBoard;
        public bool CompletedTech;
        public string CompletedTechId;
        public SupercomputerStallReason StallReason;
    }

    /// <summary>
    /// 超级计算机纯逻辑核心（零 Unity 依赖，纳入 tests/ 单元测试）：
    /// 1. 维护电路板输入缓冲仓（支持手动投入与自动化传送带连续供料）与冷却水箱（T3/T4 强制液冷）；
    /// 2. 在电力、电路板与冷却水均满足时按计算时间推进科研进度，逐步消耗电路板并连续消耗冷却水；
    /// 3. 缺电、跳闸、缺电路板或后期缺水时安全暂停保留进度，补足后自动续算；
    /// 4. 提供 512×320 科技树主屏坐标布局与点击命中测试（前后端共用同一套几何映射）。
    /// </summary>
    public sealed class SupercomputerLogic
    {
        public const float DefaultActivePowerW = 320f;
        public const float DefaultStandbyPowerW = 40f;
        public const float DefaultHashBlocksPerSecond = 10f;
        public const float DefaultWaterCapacity = 240f;
        public const int DefaultMaxBoardBuffer = 64;

        // 512×320 科技树主屏布局常量（供 MFD 渲染与射线点击命中测试共用，支持上下左右平移视口）
        public const int MainScreenW = 512;
        public const int MainScreenH = 320;
        public const int NodeBoxW = 104;
        public const int NodeBoxH = 44;
        public const int MarginLeft = 12;
        public const int ColStepX = 120;
        public const int TopHeaderH = 38;
        public const int TierBarH = 18;
        public const int ViewportTopY = MainScreenH - TopHeaderH - TierBarH;
        public const int RowStepY = 64;
        public const int MarginTop = 62;
        public const int PanStepX = 60;
        public const int PanStepY = 64;

        private readonly int _maxBoardBuffer;
        private int _bufferedBoards;
        private int _bufferedAdvancedChips;
        private readonly FluidTankLogic _waterTank;

        private string _selectedTechId = "tech_grid_basics";
        private string _activeTechId = string.Empty;
        private float _computedHashBlocks;
        private int _boardsConsumed;
        private SupercomputerStallReason _lastStallReason = SupercomputerStallReason.None;
        private int _panX;
        private int _panY;

        public SupercomputerLogic(float waterCapacity, int maxBoardBuffer)
        {
            _maxBoardBuffer = maxBoardBuffer > 0 ? maxBoardBuffer : DefaultMaxBoardBuffer;
            float capWater = waterCapacity > 0f ? waterCapacity : DefaultWaterCapacity;
            _waterTank = new FluidTankLogic(FluidRequirementKind.AnyWater, capWater);
        }

        public int MaxBoardBuffer
        {
            get { return _maxBoardBuffer; }
        }

        public FluidTankLogic WaterTank
        {
            get { return _waterTank; }
        }

        public int BufferedBoards
        {
            get { return _bufferedBoards; }
        }

        public int BufferedAdvancedChips
        {
            get { return _bufferedAdvancedChips; }
        }

        public int GetBufferedChips(string itemUniqueName)
        {
            if (TechTreeCatalog.IsAdvancedChipItem(itemUniqueName))
            {
                return _bufferedAdvancedChips;
            }
            if (TechTreeCatalog.IsBasicBoardItem(itemUniqueName))
            {
                return _bufferedBoards;
            }
            return 0;
        }

        public int GetBufferedChipsForNode(TechNodeDefinition node)
        {
            if (node == null)
            {
                return _bufferedBoards;
            }
            return node.RequiresAdvancedChip ? _bufferedAdvancedChips : _bufferedBoards;
        }

        public string SelectedTechId
        {
            get { return _selectedTechId; }
        }

        public string ActiveTechId
        {
            get { return _activeTechId; }
        }

        public bool HasActiveResearch
        {
            get { return !string.IsNullOrEmpty(_activeTechId); }
        }

        public float ComputedHashBlocks
        {
            get { return _computedHashBlocks; }
        }

        public int BoardsConsumed
        {
            get { return _boardsConsumed; }
        }

        public SupercomputerStallReason LastStallReason
        {
            get { return _lastStallReason; }
        }

        public float ActiveProgress01
        {
            get
            {
                TechNodeDefinition node;
                if (!TechTreeCatalog.TryGetNode(_activeTechId, out node) || node.HashBlocksRequired <= 0)
                {
                    return 0f;
                }
                float p = _computedHashBlocks / (float)node.HashBlocksRequired;
                if (p < 0f) return 0f;
                if (p > 1f) return 1f;
                return p;
            }
        }

        public bool CanAcceptBoardItem(string itemUniqueName, int count)
        {
            if (count <= 0)
            {
                return false;
            }
            if (TechTreeCatalog.IsBasicBoardItem(itemUniqueName))
            {
                return _bufferedBoards + count <= _maxBoardBuffer;
            }
            if (TechTreeCatalog.IsAdvancedChipItem(itemUniqueName))
            {
                return _bufferedAdvancedChips + count <= _maxBoardBuffer;
            }
            return false;
        }

        public bool TryPushBoards(string itemUniqueName, int count)
        {
            if (!CanAcceptBoardItem(itemUniqueName, count))
            {
                return false;
            }
            if (TechTreeCatalog.IsAdvancedChipItem(itemUniqueName))
            {
                _bufferedAdvancedChips += count;
            }
            else
            {
                _bufferedBoards += count;
            }
            return true;
        }

        public int TryPopBoards(int maxCount)
        {
            return TryPopBoards(TechTreeCatalog.CircuitBoardItemName, maxCount);
        }

        public int TryPopBoards(string itemUniqueName, int maxCount)
        {
            if (maxCount <= 0)
            {
                return 0;
            }
            if (TechTreeCatalog.IsAdvancedChipItem(itemUniqueName))
            {
                if (_bufferedAdvancedChips <= 0)
                {
                    return 0;
                }
                int poppedAdv = maxCount < _bufferedAdvancedChips ? maxCount : _bufferedAdvancedChips;
                _bufferedAdvancedChips -= poppedAdv;
                return poppedAdv;
            }
            if (TechTreeCatalog.IsBasicBoardItem(itemUniqueName))
            {
                if (_bufferedBoards <= 0)
                {
                    return 0;
                }
                int popped = maxCount < _bufferedBoards ? maxCount : _bufferedBoards;
                _bufferedBoards -= popped;
                return popped;
            }
            return 0;
        }

        public bool SelectNode(string techId)
        {
            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNode(techId, out node))
            {
                return false;
            }
            _selectedTechId = node.Id;
            return true;
        }

        public string StepSelection(int delta)
        {
            int count = TechTreeCatalog.Count;
            if (count <= 0)
            {
                return _selectedTechId;
            }
            int cur = TechTreeCatalog.IndexOf(_selectedTechId);
            if (cur < 0) cur = 0;
            int next = (cur + delta) % count;
            if (next < 0) next += count;
            TechNodeDefinition node = TechTreeCatalog.GetAt(next);
            if (node != null)
            {
                _selectedTechId = node.Id;
            }
            return _selectedTechId;
        }

        public bool TryStartResearch(string techId, TechTreeState treeState)
        {
            if (treeState == null)
            {
                return false;
            }
            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNode(techId, out node))
            {
                return false;
            }
            if (!treeState.CanStartResearch(node.Id))
            {
                return false;
            }
            if (string.Equals(_activeTechId, node.Id, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            _selectedTechId = node.Id;
            _activeTechId = node.Id;
            _computedHashBlocks = 0f;
            _boardsConsumed = 0;
            _lastStallReason = SupercomputerStallReason.None;
            return true;
        }

        public bool CancelResearch()
        {
            if (string.IsNullOrEmpty(_activeTechId))
            {
                return false;
            }
            _activeTechId = string.Empty;
            _computedHashBlocks = 0f;
            _boardsConsumed = 0;
            _lastStallReason = SupercomputerStallReason.None;
            return true;
        }

        public float ComputeDemandPowerW(bool isPlaced, bool switchOn, float activePowerW, float standbyPowerW)
        {
            if (!isPlaced || !switchOn)
            {
                return 0f;
            }
            float standbyW = standbyPowerW > 0f ? standbyPowerW : DefaultStandbyPowerW;
            float activeW = activePowerW > 0f ? activePowerW : DefaultActivePowerW;
            TechNodeDefinition activeNode;
            if (TechTreeCatalog.TryGetNode(_activeTechId, out activeNode))
            {
                // 若因缺电路板或缺水暂停计算，退回待机功耗，避免白耗满载电力
                if (_lastStallReason == SupercomputerStallReason.NoBoards
                    || _lastStallReason == SupercomputerStallReason.NoWater)
                {
                    return standbyW;
                }
                return activeW;
            }
            return standbyW;
        }

        public SupercomputerTickResult TickCompute(
            float dt,
            float hashBlocksPerSecond,
            bool switchOn,
            bool isGridPowered,
            bool isGridTripped,
            TechTreeState treeState)
        {
            SupercomputerTickResult res = new SupercomputerTickResult();
            if (treeState == null || string.IsNullOrEmpty(_activeTechId))
            {
                _lastStallReason = switchOn
                    ? (isGridTripped ? SupercomputerStallReason.GridTripped
                        : (isGridPowered ? SupercomputerStallReason.None : SupercomputerStallReason.NoPower))
                    : SupercomputerStallReason.SwitchOff;
                res.StallReason = _lastStallReason;
                return res;
            }

            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNode(_activeTechId, out node) || treeState.IsUnlocked(node.Id))
            {
                CancelResearch();
                res.StallReason = SupercomputerStallReason.None;
                return res;
            }

            if (!switchOn)
            {
                _lastStallReason = SupercomputerStallReason.SwitchOff;
                res.StallReason = _lastStallReason;
                return res;
            }
            if (isGridTripped)
            {
                _lastStallReason = SupercomputerStallReason.GridTripped;
                res.StallReason = _lastStallReason;
                return res;
            }
            if (!isGridPowered)
            {
                _lastStallReason = SupercomputerStallReason.NoPower;
                res.StallReason = _lastStallReason;
                return res;
            }

            if (dt <= 0f)
            {
                res.IsComputing = true;
                res.StallReason = SupercomputerStallReason.None;
                return res;
            }

            float hashRate = hashBlocksPerSecond > 0f ? hashBlocksPerSecond : DefaultHashBlocksPerSecond;
            float requiredHash = node.HashBlocksRequired > 0 ? (float)node.HashBlocksRequired : 1f;
            bool useAdvChip = node.RequiresAdvancedChip;

            // 1. 渐进消耗对应芯片（T1/T2 消耗电路板，T3/T4 消耗高级芯片；第 1 块在启动计算时即消耗）
            int targetBoards = ComputeRequiredConsumedBoards(node, _computedHashBlocks);
            while (_boardsConsumed < targetBoards)
            {
                int avail = useAdvChip ? _bufferedAdvancedChips : _bufferedBoards;
                if (avail <= 0)
                {
                    _lastStallReason = SupercomputerStallReason.NoBoards;
                    res.StallReason = _lastStallReason;
                    res.IsComputing = false;
                    return res;
                }
                if (useAdvChip) _bufferedAdvancedChips--;
                else _bufferedBoards--;
                _boardsConsumed++;
                res.ConsumedBoard = true;
            }

            // 2. 先计算本次实际可推进的哈希块上限（同时受剩余哈希需求与当前可用芯片上限约束，避免缺芯或越过完成点时过量扣水）
            int curBuf = useAdvChip ? _bufferedAdvancedChips : _bufferedBoards;
            int totalAvailableBoards = _boardsConsumed + curBuf;
            if (totalAvailableBoards > node.CircuitBoardsRequired)
            {
                totalAvailableBoards = node.CircuitBoardsRequired;
            }
            float maxHashAllowed = totalAvailableBoards < node.CircuitBoardsRequired
                ? ((float)totalAvailableBoards / (float)node.CircuitBoardsRequired) * requiredHash
                : requiredHash;
            float remainingAllowed = maxHashAllowed - _computedHashBlocks;
            if (remainingAllowed < 0f)
            {
                remainingAllowed = 0f;
            }
            float deltaHash = hashRate * dt;
            float effectiveHash = deltaHash < remainingAllowed ? deltaHash : remainingAllowed;

            // 3. 后期科技（T3/T4）按实际可推进的哈希块比例扣除冷却水
            if (node.RequiresWaterCooling && effectiveHash > 0f)
            {
                float waterPerHash = node.WaterRequired / requiredHash;
                float waterNeeded = waterPerHash * effectiveHash;
                if (!_waterTank.TryConsume(waterNeeded))
                {
                    _lastStallReason = SupercomputerStallReason.NoWater;
                    res.StallReason = _lastStallReason;
                    res.IsComputing = false;
                    return res;
                }
            }

            // 4. 推进哈希块进度
            _computedHashBlocks += effectiveHash;
            _lastStallReason = SupercomputerStallReason.None;
            res.IsComputing = true;

            // 5. 补齐本次推进后的芯片门槛
            int postTargetBoards = ComputeRequiredConsumedBoards(node, _computedHashBlocks);
            while (_boardsConsumed < postTargetBoards && _boardsConsumed < node.CircuitBoardsRequired)
            {
                int avail = useAdvChip ? _bufferedAdvancedChips : _bufferedBoards;
                if (avail <= 0)
                {
                    // 进度已推进到下块芯片的边界，立即切为 NoBoards 暂停状态
                    float capHash = ((float)_boardsConsumed / (float)node.CircuitBoardsRequired) * requiredHash;
                    if (_computedHashBlocks > capHash)
                    {
                        _computedHashBlocks = capHash;
                    }
                    _lastStallReason = SupercomputerStallReason.NoBoards;
                    res.StallReason = _lastStallReason;
                    res.IsComputing = false;
                    return res;
                }
                if (useAdvChip) _bufferedAdvancedChips--;
                else _bufferedBoards--;
                _boardsConsumed++;
                res.ConsumedBoard = true;
            }

            // 6. 完成判定
            if (_computedHashBlocks >= requiredHash - 0.0001f
                && _boardsConsumed >= node.CircuitBoardsRequired)
            {
                string finishedId = node.Id;
                treeState.Unlock(finishedId);
                _activeTechId = string.Empty;
                _computedHashBlocks = 0f;
                _boardsConsumed = 0;
                _lastStallReason = SupercomputerStallReason.None;
                res.CompletedTech = true;
                res.CompletedTechId = finishedId;
                res.IsComputing = false;
            }

            return res;
        }

        private static int ComputeRequiredConsumedBoards(TechNodeDefinition node, float computedHashBlocks)
        {
            if (node == null || node.CircuitBoardsRequired <= 0)
            {
                return 0;
            }
            if (node.HashBlocksRequired <= 0)
            {
                return node.CircuitBoardsRequired;
            }
            float progress = computedHashBlocks / (float)node.HashBlocksRequired;
            if (progress < 0f) progress = 0f;
            if (progress >= 0.9999f)
            {
                return node.CircuitBoardsRequired;
            }
            int req = (int)Math.Floor(progress * node.CircuitBoardsRequired) + 1;
            if (req > node.CircuitBoardsRequired) req = node.CircuitBoardsRequired;
            return req;
        }

        public int PanX
        {
            get { return _panX; }
        }

        public int PanY
        {
            get { return _panY; }
        }

        public static int GetMaxPanX()
        {
            TechNodeDefinition[] all = TechTreeCatalog.GetAllNodes();
            int maxCol = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Column > maxCol) maxCol = all[i].Column;
            }
            int contentW = MarginLeft + maxCol * ColStepX + NodeBoxW + 12;
            return contentW > MainScreenW ? (contentW - MainScreenW) : 0;
        }

        public static int GetMaxPanY()
        {
            TechNodeDefinition[] all = TechTreeCatalog.GetAllNodes();
            int maxRow = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Row > maxRow) maxRow = all[i].Row;
            }
            int contentH = MarginTop + maxRow * RowStepY + NodeBoxH + 12;
            return contentH > MainScreenH ? (contentH - MainScreenH) : 0;
        }

        public bool PanBy(int dx, int dy)
        {
            int maxX = GetMaxPanX();
            int maxY = GetMaxPanY();
            int nx = _panX + dx;
            int ny = _panY + dy;
            if (nx < 0) nx = 0;
            if (nx > maxX) nx = maxX;
            if (ny < 0) ny = 0;
            if (ny > maxY) ny = maxY;
            if (nx == _panX && ny == _panY)
            {
                return false;
            }
            _panX = nx;
            _panY = ny;
            return true;
        }

        public void SetPan(int panX, int panY)
        {
            int maxX = GetMaxPanX();
            int maxY = GetMaxPanY();
            if (panX < 0) panX = 0;
            if (panX > maxX) panX = maxX;
            if (panY < 0) panY = 0;
            if (panY > maxY) panY = maxY;
            _panX = panX;
            _panY = panY;
        }

        public bool EnsureNodeVisible(string techId)
        {
            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNode(techId, out node) || node == null)
            {
                return false;
            }
            int rx, ry, rw, rh;
            GetNodeScreenRect(node, _panX, _panY, out rx, out ry, out rw, out rh);
            int dx = 0;
            int dy = 0;
            if (rx < 8)
            {
                dx = rx - 12;
            }
            else if (rx + rw > MainScreenW - 8)
            {
                dx = (rx + rw) - (MainScreenW - 12);
            }
            if (ry < 10)
            {
                dy = 12 - ry;
            }
            else if (ry + rh > ViewportTopY - 4)
            {
                dy = -((ry + rh) - (ViewportTopY - 6));
            }
            return (dx != 0 || dy != 0) && PanBy(dx, dy);
        }

        /// <summary>
        /// 计算节点在 512×320 主屏上的像素矩形（默认零平移重载）。
        /// </summary>
        public static void GetNodeScreenRect(TechNodeDefinition node, out int x, out int y, out int w, out int h)
        {
            GetNodeScreenRect(node, 0, 0, out x, out y, out w, out h);
        }

        /// <summary>
        /// 计算节点在 512×320 主屏上的像素矩形（含视口平移偏移 panX / panY，原点在左下角）。
        /// </summary>
        public static void GetNodeScreenRect(TechNodeDefinition node, int panX, int panY, out int x, out int y, out int w, out int h)
        {
            w = NodeBoxW;
            h = NodeBoxH;
            x = MarginLeft + node.Column * ColStepX - panX;
            int topY = MainScreenH - MarginTop - node.Row * RowStepY + panY;
            y = topY - h;
        }

        /// <summary>
        /// 将主屏归一化点击坐标映射到命中的科技节点（默认零平移重载）。
        /// </summary>
        public static bool TryHitTestNode(float normX, float normY, out TechNodeDefinition hitNode)
        {
            return TryHitTestNode(normX, normY, 0, 0, out hitNode);
        }

        /// <summary>
        /// 将主屏归一化点击坐标 (normX in [0..1] 左→右, normY in [0..1] 下→上) 映射到命中的科技节点（支持视口平移并裁切顶栏区域）。
        /// </summary>
        public static bool TryHitTestNode(float normX, float normY, int panX, int panY, out TechNodeDefinition hitNode)
        {
            int px = (int)Math.Round(normX * (MainScreenW - 1));
            int py = (int)Math.Round(normY * (MainScreenH - 1));
            if (py >= ViewportTopY)
            {
                hitNode = null;
                return false;
            }
            TechNodeDefinition[] all = TechTreeCatalog.GetAllNodes();
            for (int i = 0; i < all.Length; i++)
            {
                int rx, ry, rw, rh;
                GetNodeScreenRect(all[i], panX, panY, out rx, out ry, out rw, out rh);
                if (px >= rx - 4 && px <= rx + rw + 4 && py >= ry - 4 && py <= ry + rh + 4)
                {
                    hitNode = all[i];
                    return true;
                }
            }
            hitNode = null;
            return false;
        }

        public void LoadPersistedState(
            string selectedTechId,
            string activeTechId,
            float computedHashBlocks,
            int boardsConsumed,
            int bufferedBoards,
            float waterAmount,
            SupercomputerStallReason stallReason,
            int bufferedAdvancedChips = 0,
            int panX = 0,
            int panY = 0)
        {
            SetPan(panX, panY);
            TechNodeDefinition dummy;
            if (TechTreeCatalog.TryGetNode(selectedTechId, out dummy))
            {
                _selectedTechId = dummy.Id;
            }
            if (TechTreeCatalog.TryGetNode(activeTechId, out dummy))
            {
                _activeTechId = dummy.Id;
                _computedHashBlocks = computedHashBlocks > 0f ? computedHashBlocks : 0f;
                _boardsConsumed = boardsConsumed > 0 ? boardsConsumed : 0;
            }
            else
            {
                _activeTechId = string.Empty;
                _computedHashBlocks = 0f;
                _boardsConsumed = 0;
            }

            if (bufferedBoards < 0) bufferedBoards = 0;
            if (bufferedBoards > _maxBoardBuffer) bufferedBoards = _maxBoardBuffer;
            _bufferedBoards = bufferedBoards;

            if (bufferedAdvancedChips < 0) bufferedAdvancedChips = 0;
            if (bufferedAdvancedChips > _maxBoardBuffer) bufferedAdvancedChips = _maxBoardBuffer;
            _bufferedAdvancedChips = bufferedAdvancedChips;

            _waterTank.SetAmount(waterAmount);
            _lastStallReason = stallReason;
        }
    }
}
