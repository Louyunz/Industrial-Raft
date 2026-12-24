using System;
using IndustrialRaft.Systems.Config;

namespace IndustrialRaft.Machines.DroneTrading
{
    public struct TrashCompactorTickResult
    {
        public bool IsWorking;
        public int CubesProduced;
    }

    /// <summary>
    /// 工业垃圾压缩机纯逻辑核心（零 Unity 依赖，纳入 tests/ 单元测试）：
    /// 1. 回收物品与积分权重完全由 assets/config/trash_compactor.json 驱动；
    /// 2. 积分满 pointsPerCube 且产出槽未满时，在通电开机状态下按 cycleDurationSeconds 压制出 1 个垃圾块（默认原版 Trashcube）；
    /// 3. 缺电、跳闸、关机或产满时保留当前压缩进度，恢复后无缝续压。
    /// </summary>
    public sealed class TrashCompactorLogic
    {
        private readonly TrashCompactorConfigRoot _overrideConfig;
        private int _inputPoints;
        private int _outputCubes;
        private float _progressSeconds;
        private bool _isWorking;

        public TrashCompactorLogic()
            : this(null)
        {
        }

        public TrashCompactorLogic(TrashCompactorConfigRoot overrideConfig)
        {
            _overrideConfig = overrideConfig;
        }

        public TrashCompactorConfigRoot Config
        {
            get
            {
                return _overrideConfig != null ? _overrideConfig : GameConfigStore.GetTrashCompactorConfig();
            }
        }

        public string OutputItemName
        {
            get
            {
                TrashCompactorConfigRoot cfg = Config;
                return cfg != null && !string.IsNullOrEmpty(cfg.OutputItem) ? cfg.OutputItem : string.Empty;
            }
        }

        public int PointsPerCube
        {
            get
            {
                TrashCompactorConfigRoot cfg = Config;
                return cfg != null && cfg.PointsPerCube > 0 ? cfg.PointsPerCube : 0;
            }
        }

        public int MaxInputPoints
        {
            get
            {
                TrashCompactorConfigRoot cfg = Config;
                return cfg != null && cfg.MaxInputPoints > 0 ? cfg.MaxInputPoints : 0;
            }
        }

        public int MaxOutputCubes
        {
            get
            {
                TrashCompactorConfigRoot cfg = Config;
                return cfg != null && cfg.MaxOutputCubes > 0 ? cfg.MaxOutputCubes : 0;
            }
        }

        public float CycleDurationSeconds
        {
            get
            {
                TrashCompactorConfigRoot cfg = Config;
                return cfg != null && cfg.CycleDurationSeconds > 0f ? cfg.CycleDurationSeconds : 0f;
            }
        }

        public float ActivePowerW
        {
            get
            {
                TrashCompactorConfigRoot cfg = Config;
                return cfg != null && cfg.ActivePowerW > 0f ? cfg.ActivePowerW : 0f;
            }
        }

        public float StandbyPowerW
        {
            get
            {
                TrashCompactorConfigRoot cfg = Config;
                return cfg != null && cfg.StandbyPowerW >= 0f ? cfg.StandbyPowerW : 0f;
            }
        }

        public int InputPoints { get { return _inputPoints; } }
        public int OutputCubes { get { return _outputCubes; } }
        public float ProgressSeconds { get { return _progressSeconds; } }
        public bool IsWorking { get { return _isWorking; } }

        public float InputFillRatio
        {
            get
            {
                int maxPts = MaxInputPoints;
                if (maxPts <= 0) return 0f;
                float r = (float)_inputPoints / (float)maxPts;
                if (r < 0f) return 0f;
                if (r > 1f) return 1f;
                return r;
            }
        }

        public float CycleProgress01
        {
            get
            {
                float dur = CycleDurationSeconds;
                if (dur <= 0.0001f) return 0f;
                float r = _progressSeconds / dur;
                if (r < 0f) return 0f;
                if (r > 1f) return 1f;
                return r;
            }
        }

        public bool TryGetItemPoints(string itemUniqueName, out int points)
        {
            points = 0;
            if (string.IsNullOrEmpty(itemUniqueName))
            {
                return false;
            }
            TrashCompactorConfigRoot cfg = Config;
            if (cfg == null || cfg.PointsByItem == null)
            {
                return false;
            }
            int val;
            if (cfg.PointsByItem.TryGetValue(itemUniqueName, out val) && val > 0)
            {
                points = val;
                return true;
            }
            return false;
        }

        public bool CanAcceptItem(string itemUniqueName, int count)
        {
            if (count <= 0)
            {
                return false;
            }
            int maxPts = MaxInputPoints;
            if (maxPts <= 0)
            {
                return false;
            }
            int pts;
            if (!TryGetItemPoints(itemUniqueName, out pts))
            {
                return false;
            }
            long needed = (long)pts * (long)count;
            return (long)_inputPoints + needed <= (long)maxPts;
        }

        public int TryInsertItem(string itemUniqueName, int maxCount)
        {
            if (maxCount <= 0)
            {
                return 0;
            }
            int maxPts = MaxInputPoints;
            int pts;
            if (maxPts <= 0 || !TryGetItemPoints(itemUniqueName, out pts))
            {
                return 0;
            }
            int remainingPts = maxPts - _inputPoints;
            if (remainingPts < pts)
            {
                return 0;
            }
            int fit = remainingPts / pts;
            int accepted = fit < maxCount ? fit : maxCount;
            if (accepted <= 0)
            {
                return 0;
            }
            _inputPoints += accepted * pts;
            return accepted;
        }

        public int TryTakeOutput(int maxCount)
        {
            if (maxCount <= 0 || _outputCubes <= 0)
            {
                return 0;
            }
            int take = maxCount < _outputCubes ? maxCount : _outputCubes;
            _outputCubes -= take;
            return take;
        }

        public bool CanWorkNow()
        {
            int perCube = PointsPerCube;
            int maxOut = MaxOutputCubes;
            float dur = CycleDurationSeconds;
            if (perCube <= 0 || maxOut <= 0 || dur <= 0f)
            {
                return false;
            }
            return _inputPoints >= perCube && _outputCubes < maxOut;
        }

        public float ComputeDemandPowerW(bool isPlaced, bool switchOn)
        {
            if (!isPlaced || !switchOn)
            {
                return 0f;
            }
            return CanWorkNow() ? ActivePowerW : StandbyPowerW;
        }

        public TrashCompactorTickResult Tick(float dt, bool switchOn, bool isGridPowered, bool isGridTripped)
        {
            TrashCompactorTickResult res = new TrashCompactorTickResult();
            if (!switchOn || !isGridPowered || isGridTripped || !CanWorkNow())
            {
                _isWorking = false;
                res.IsWorking = false;
                return res;
            }

            _isWorking = true;
            res.IsWorking = true;
            if (dt <= 0f)
            {
                return res;
            }

            int perCube = PointsPerCube;
            int maxOut = MaxOutputCubes;
            float dur = CycleDurationSeconds;
            _progressSeconds += dt;

            while (_progressSeconds >= dur && _inputPoints >= perCube && _outputCubes < maxOut)
            {
                _progressSeconds -= dur;
                _inputPoints -= perCube;
                _outputCubes++;
                res.CubesProduced++;
            }

            if (!CanWorkNow())
            {
                _progressSeconds = 0f;
                _isWorking = false;
                res.IsWorking = false;
            }

            return res;
        }

        public void LoadPersistedState(int inputPoints, int outputCubes, float progressSeconds)
        {
            int maxPts = MaxInputPoints;
            int maxOut = MaxOutputCubes;
            float dur = CycleDurationSeconds;

            if (inputPoints < 0) inputPoints = 0;
            if (maxPts > 0 && inputPoints > maxPts) inputPoints = maxPts;
            _inputPoints = inputPoints;

            if (outputCubes < 0) outputCubes = 0;
            if (maxOut > 0 && outputCubes > maxOut) outputCubes = maxOut;
            _outputCubes = outputCubes;

            if (progressSeconds < 0f) progressSeconds = 0f;
            if (dur > 0f && progressSeconds > dur) progressSeconds = dur;
            _progressSeconds = progressSeconds;
        }
    }
}
