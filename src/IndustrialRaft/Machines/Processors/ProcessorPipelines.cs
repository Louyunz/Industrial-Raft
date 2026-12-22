using System;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 加工机工艺流水线策略接口：
    /// 隔离“粉碎机预上料耦合流水线”与“电弧炉/洗矿机/电解槽整批加工流水线”。
    /// </summary>
    public interface IProcessorPipeline
    {
        int TotalQueuedInputCount { get; }
        int EffectiveQueuedInputItemIndex { get; }
        int ActiveRecipeInputItemIndex { get; }
        bool CanProcessNextBatch { get; }
        bool IsFeedingWithoutCrushing { get; }

        void Tick(float workDt);
        void ResetTransientState();
        void ReturnInFlightItems(Action<int, int> giveItem);
    }

    /// <summary>
    /// 通用批处理流水线（工业电弧炉 / 工业洗矿磁选机 / 工业化学电解槽）：
    /// 整批加工期间成品暂存于机内（Molten/InMachine 缓冲），整批结束后触发视觉顺序出料。
    /// </summary>
    public sealed class BatchProcessorPipeline : IProcessorPipeline
    {
        private readonly IndustrialProcessorNode _owner;
        private readonly bool _stageToInMachineBuffer;

        public BatchProcessorPipeline(IndustrialProcessorNode owner, bool stageToInMachineBuffer)
        {
            _owner = owner;
            _stageToInMachineBuffer = stageToInMachineBuffer;
        }

        public int TotalQueuedInputCount
        {
            get { return _owner.InputCount; }
        }

        public int EffectiveQueuedInputItemIndex
        {
            get { return _owner.InputItemIndex; }
        }

        public int ActiveRecipeInputItemIndex
        {
            get { return _owner.InputItemIndex; }
        }

        public bool IsFeedingWithoutCrushing
        {
            get { return false; }
        }

        public bool CanProcessNextBatch
        {
            get
            {
                if (!_owner.IsPlaced || _owner.InputItemIndex == 0 || _owner.InputCount <= 0)
                {
                    return false;
                }
                OreProcessingRecipe recipe = _owner.ActiveRecipe;
                if (recipe == null || _owner.InputCount < recipe.InputCount)
                {
                    return false;
                }
                if (recipe.ExplodesOnProcess)
                {
                    return true;
                }
                if (!_owner.HasFluidForNextBatch)
                {
                    return false;
                }
                int outIdx = recipe.ResolvedOutputIndex;
                if (outIdx == 0)
                {
                    return false;
                }
                if (_owner.OutputCount > 0 && _owner.OutputItemIndex != outIdx)
                {
                    return false;
                }
                if (_owner.MoltenCount > 0 && _owner.MoltenItemIndex != outIdx)
                {
                    return false;
                }
                return _owner.OutputCount + _owner.MoltenCount + recipe.OutputCount <= _owner.MaxOutputBuffer;
            }
        }

        public void Tick(float workDt)
        {
            OreProcessingRecipe recipe = _owner.ActiveRecipe;
            if (recipe == null)
            {
                return;
            }
            _owner.AdvanceProgress(workDt);
            if (_owner.ProgressSeconds >= recipe.DurationSeconds)
            {
                CompleteOneBatch(recipe);
            }
        }

        private void CompleteOneBatch(OreProcessingRecipe recipe)
        {
            if (recipe.ExplodesOnProcess)
            {
                _owner.TriggerSteamExplosion();
                return;
            }

            _owner.ResetProgress();
            _owner.ConsumeInput(recipe.InputCount);
            bool consumedFluid = _owner.RequiresFluid && _owner.ConsumeFluidForBatch();

            int outIdx = recipe.ResolvedOutputIndex;
            if (outIdx != 0)
            {
                if (_stageToInMachineBuffer)
                {
                    _owner.AddMoltenOutput(outIdx, recipe.OutputCount);
                }
                else
                {
                    _owner.AddDirectOutput(outIdx, recipe.OutputCount);
                }
            }

            _owner.TryRollByproduct(recipe);

            if (consumedFluid && RaftGameFacade.IsHost)
            {
                IndustrialNetworkSync.BroadcastMachineState(_owner);
            }

            if (!CanProcessNextBatch)
            {
                if (_stageToInMachineBuffer && _owner.MoltenCount > 0)
                {
                    _owner.NotifyBatchDischargeReady();
                }
                PowerGridManager.RecalculatePowerGrid(0f);
            }
        }

        public void ResetTransientState()
        {
        }

        public void ReturnInFlightItems(Action<int, int> giveItem)
        {
        }
    }

    /// <summary>
    /// 工业粉碎机专属耦合流水线：
    /// 临时进料仓（Input） -> 倾斜振动给料机（Transit） -> 颚破破碎腔（Chamber）。
    /// 上料期间不计破碎进度，破碎尾声提前预上料实现无缝衔接。
    /// </summary>
    public sealed class CrusherProcessorPipeline : IProcessorPipeline
    {
        public static float FeedDuration
        {
            get
            {
                ProcessorMachineConfig cfg = GameConfigStore.GetProcessorMachineConfig("OreCrusher");
                return cfg != null ? cfg.FeedDurationSeconds : 0f;
            }
        }

        private readonly IndustrialProcessorNode _owner;

        public int TransitItemIndex { get; private set; }
        public int TransitCount { get; private set; }
        public float TransitProgress { get; private set; }
        public int ChamberItemIndex { get; private set; }
        public int ChamberCount { get; private set; }

        public CrusherProcessorPipeline(IndustrialProcessorNode owner)
        {
            _owner = owner;
        }

        private bool HasInFlight
        {
            get { return TransitCount > 0 || ChamberCount > 0; }
        }

        public int TotalQueuedInputCount
        {
            get { return _owner.InputCount + TransitCount + ChamberCount; }
        }

        public int ActiveRecipeInputItemIndex
        {
            get
            {
                if (ChamberCount > 0 && ChamberItemIndex != 0) return ChamberItemIndex;
                if (TransitCount > 0 && TransitItemIndex != 0) return TransitItemIndex;
                return _owner.InputItemIndex;
            }
        }

        public int EffectiveQueuedInputItemIndex
        {
            get
            {
                if (_owner.InputCount > 0 && _owner.InputItemIndex != 0) return _owner.InputItemIndex;
                return ActiveRecipeInputItemIndex;
            }
        }

        public bool IsFeedingWithoutCrushing
        {
            get { return ChamberCount == 0 && TransitCount > 0; }
        }

        public bool CanProcessNextBatch
        {
            get
            {
                if (!_owner.IsPlaced)
                {
                    return false;
                }
                if (HasInFlight)
                {
                    OreProcessingRecipe inFlightRecipe = _owner.ActiveRecipe;
                    if (inFlightRecipe == null)
                    {
                        return false;
                    }
                    if (inFlightRecipe.ExplodesOnProcess)
                    {
                        return true;
                    }
                    int inFlightOut = inFlightRecipe.ResolvedOutputIndex;
                    if (inFlightOut == 0)
                    {
                        return false;
                    }
                    if (_owner.OutputCount > 0 && _owner.OutputItemIndex != inFlightOut)
                    {
                        return false;
                    }
                    return _owner.OutputCount + inFlightRecipe.OutputCount <= _owner.MaxOutputBuffer;
                }

                return CanPullFromInputBuffer(0);
            }
        }

        private bool CanPullFromInputBuffer(int reservedOutputCount)
        {
            if (_owner.InputItemIndex == 0 || _owner.InputCount <= 0)
            {
                return false;
            }
            OreProcessingRecipe nextRecipe = OreProcessingRecipes.FindRecipeByInputIndex(_owner.machineKind, _owner.InputItemIndex);
            if (nextRecipe == null || _owner.InputCount < nextRecipe.InputCount)
            {
                return false;
            }
            if (nextRecipe.ExplodesOnProcess)
            {
                return true;
            }
            int outIdx = nextRecipe.ResolvedOutputIndex;
            if (outIdx == 0)
            {
                return false;
            }
            if (_owner.OutputCount > 0 && _owner.OutputItemIndex != outIdx)
            {
                return false;
            }
            return _owner.OutputCount + reservedOutputCount + nextRecipe.OutputCount <= _owner.MaxOutputBuffer;
        }

        private bool TryStartFeedFromBuffer(int reservedOutputCount)
        {
            if (TransitCount > 0 || !CanPullFromInputBuffer(reservedOutputCount))
            {
                return false;
            }
            OreProcessingRecipe recipe = OreProcessingRecipes.FindRecipeByInputIndex(_owner.machineKind, _owner.InputItemIndex);
            if (recipe == null)
            {
                return false;
            }
            int itemIdx = _owner.InputItemIndex;
            int takeCount = recipe.InputCount;
            _owner.ConsumeInput(takeCount);

            TransitItemIndex = itemIdx;
            TransitCount = takeCount;
            TransitProgress = 0f;
            return true;
        }

        private void DropTransitIntoChamber()
        {
            if (TransitCount <= 0 || ChamberCount > 0)
            {
                return;
            }
            ChamberItemIndex = TransitItemIndex;
            ChamberCount = TransitCount;
            TransitItemIndex = 0;
            TransitCount = 0;
            TransitProgress = 0f;
            _owner.ResetProgress();
        }

        public void Tick(float workDt)
        {
            if (ChamberCount == 0 && TransitCount == 0)
            {
                TryStartFeedFromBuffer(0);
            }

            if (TransitCount > 0)
            {
                float feedDur = FeedDuration;
                if (feedDur > 0.001f)
                {
                    TransitProgress += workDt / feedDur;
                }
                if (TransitProgress >= 1f)
                {
                    if (ChamberCount == 0)
                    {
                        DropTransitIntoChamber();
                    }
                    else
                    {
                        TransitProgress = 0.99f;
                    }
                }
            }

            if (ChamberCount > 0)
            {
                OreProcessingRecipe recipe = OreProcessingRecipes.FindRecipeByInputIndex(_owner.machineKind, ChamberItemIndex);
                if (recipe == null)
                {
                    ChamberCount = 0;
                    ChamberItemIndex = 0;
                    _owner.ResetProgress();
                    return;
                }

                _owner.AdvanceProgress(workDt);

                float remaining = recipe.DurationSeconds - _owner.ProgressSeconds;
                float prefetchWindow = Mathf.Min(FeedDuration, recipe.DurationSeconds * 0.45f);
                if (TransitCount == 0 && remaining <= prefetchWindow)
                {
                    TryStartFeedFromBuffer(recipe.OutputCount);
                }

                if (_owner.ProgressSeconds >= recipe.DurationSeconds)
                {
                    CompleteChamberBatch(recipe);
                }
            }
        }

        private void CompleteChamberBatch(OreProcessingRecipe recipe)
        {
            if (recipe.ExplodesOnProcess)
            {
                _owner.TriggerSteamExplosion();
                return;
            }

            _owner.ResetProgress();
            ChamberCount = 0;
            ChamberItemIndex = 0;

            int outIdx = recipe.ResolvedOutputIndex;
            if (outIdx != 0)
            {
                _owner.AddDirectOutput(outIdx, recipe.OutputCount);
            }

            _owner.TryRollByproduct(recipe);

            if (TransitCount > 0 && TransitProgress >= 0.99f)
            {
                DropTransitIntoChamber();
            }
            else if (TransitCount == 0)
            {
                TryStartFeedFromBuffer(0);
            }

            if (!CanProcessNextBatch)
            {
                PowerGridManager.RecalculatePowerGrid(0f);
            }
        }

        public void ResetTransientState()
        {
            TransitItemIndex = 0;
            TransitCount = 0;
            TransitProgress = 0f;
            ChamberItemIndex = 0;
            ChamberCount = 0;
        }

        public void ReturnInFlightItems(Action<int, int> giveItem)
        {
            if (giveItem != null)
            {
                giveItem(TransitItemIndex, TransitCount);
                giveItem(ChamberItemIndex, ChamberCount);
            }
            ResetTransientState();
        }
    }
}
