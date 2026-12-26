using System;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 纯 C# 可组合机器物料缓冲仓（零 Unity 依赖，可直接单测并供任意新生产建筑复用）：
    /// 统一管理输入仓、主输出仓与副产物仓的容量约束、过滤校验与交替提取，
    /// 并可直接生成标准输入/输出 IItemPortHandler 绑定到 AutomationPortNode。
    /// 输入校验遵循默认拒绝原则：必须显式提供 inputFilter，否则拒收一切外部输入以防误收范围外物品。
    /// </summary>
    public sealed class MachineItemBuffer
    {
        public int MaxInputCapacity { get; private set; }
        public int MaxOutputCapacity { get; private set; }
        public int MaxByproductCapacity { get; private set; }

        public int InputItemIndex { get; private set; }
        public int InputCount { get; private set; }
        public int OutputItemIndex { get; private set; }
        public int OutputCount { get; private set; }
        public int ByproductItemIndex { get; private set; }
        public int ByproductCount { get; private set; }

        private readonly Func<int, bool> _inputFilter;
        private readonly Func<bool> _canExtractGate;
        private readonly Action _onChanged;
        private bool _preferByproductNext;

        public MachineItemBuffer(
            int maxInputCapacity,
            int maxOutputCapacity,
            int maxByproductCapacity = 0,
            Func<int, bool> inputFilter = null,
            Func<bool> canExtractGate = null,
            Action onChanged = null)
        {
            MaxInputCapacity = Math.Max(0, maxInputCapacity);
            MaxOutputCapacity = Math.Max(0, maxOutputCapacity);
            MaxByproductCapacity = Math.Max(0, maxByproductCapacity);
            _inputFilter = inputFilter;
            _canExtractGate = canExtractGate;
            _onChanged = onChanged;
        }

        public bool HasOutputReady
        {
            get { return OutputCount > 0 || ByproductCount > 0; }
        }

        public bool CanAcceptInput(int itemIndex)
        {
            if (itemIndex == 0 || MaxInputCapacity <= 0 || InputCount >= MaxInputCapacity)
            {
                return false;
            }
            if (InputCount > 0 && InputItemIndex != 0 && InputItemIndex != itemIndex)
            {
                return false;
            }
            if (_inputFilter == null || !_inputFilter(itemIndex))
            {
                return false;
            }
            return true;
        }

        public int TryPushInput(int itemIndex, int maxCount)
        {
            if (maxCount <= 0 || !CanAcceptInput(itemIndex))
            {
                return 0;
            }
            int space = MaxInputCapacity - InputCount;
            int added = Math.Min(space, maxCount);
            if (added <= 0)
            {
                return 0;
            }
            InputItemIndex = itemIndex;
            InputCount += added;
            NotifyChanged();
            return added;
        }

        public bool TryConsumeInput(int count)
        {
            if (count <= 0 || InputCount < count)
            {
                return false;
            }
            InputCount -= count;
            if (InputCount <= 0)
            {
                InputCount = 0;
                InputItemIndex = 0;
            }
            NotifyChanged();
            return true;
        }

        public bool CanAddOutput(int itemIndex, int count)
        {
            if (itemIndex == 0 || count <= 0 || MaxOutputCapacity <= 0)
            {
                return false;
            }
            if (OutputCount > 0 && OutputItemIndex != itemIndex)
            {
                return false;
            }
            return OutputCount + count <= MaxOutputCapacity;
        }

        public int TryAddOutput(int itemIndex, int count)
        {
            if (itemIndex == 0 || count <= 0 || MaxOutputCapacity <= 0)
            {
                return 0;
            }
            if (OutputCount > 0 && OutputItemIndex != itemIndex)
            {
                return 0;
            }
            int added = Math.Min(MaxOutputCapacity - OutputCount, count);
            if (added <= 0)
            {
                return 0;
            }
            OutputItemIndex = itemIndex;
            OutputCount += added;
            NotifyChanged();
            return added;
        }

        public int TryAddByproduct(int itemIndex, int count)
        {
            if (itemIndex == 0 || count <= 0 || MaxByproductCapacity <= 0)
            {
                return 0;
            }
            if (ByproductCount > 0 && ByproductItemIndex != itemIndex)
            {
                return 0;
            }
            int added = Math.Min(MaxByproductCapacity - ByproductCount, count);
            if (added <= 0)
            {
                return 0;
            }
            ByproductItemIndex = itemIndex;
            ByproductCount += added;
            NotifyChanged();
            return added;
        }

        public int PeekAvailableOutput(int filterItemIndex)
        {
            if (_canExtractGate != null && !_canExtractGate())
            {
                return 0;
            }
            if (filterItemIndex != 0)
            {
                if (OutputCount > 0 && OutputItemIndex == filterItemIndex) return OutputItemIndex;
                if (ByproductCount > 0 && ByproductItemIndex == filterItemIndex) return ByproductItemIndex;
                return 0;
            }
            if (_preferByproductNext && ByproductCount > 0 && ByproductItemIndex != 0)
            {
                return ByproductItemIndex;
            }
            if (OutputCount > 0 && OutputItemIndex != 0)
            {
                return OutputItemIndex;
            }
            if (ByproductCount > 0 && ByproductItemIndex != 0)
            {
                return ByproductItemIndex;
            }
            return 0;
        }

        public bool TryPullOutput(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (_canExtractGate != null && !_canExtractGate())
            {
                return false;
            }

            bool pullByproduct = false;
            bool pullMain = false;

            if (filterItemIndex != 0)
            {
                if (OutputCount > 0 && OutputItemIndex == filterItemIndex) pullMain = true;
                else if (ByproductCount > 0 && ByproductItemIndex == filterItemIndex) pullByproduct = true;
            }
            else
            {
                if (_preferByproductNext && ByproductCount > 0 && ByproductItemIndex != 0)
                {
                    pullByproduct = true;
                }
                else if (OutputCount > 0 && OutputItemIndex != 0)
                {
                    pullMain = true;
                }
                else if (ByproductCount > 0 && ByproductItemIndex != 0)
                {
                    pullByproduct = true;
                }
            }

            if (pullMain)
            {
                itemIndex = OutputItemIndex;
                count = 1;
                OutputCount--;
                if (OutputCount <= 0)
                {
                    OutputCount = 0;
                    OutputItemIndex = 0;
                }
                if (ByproductCount > 0) _preferByproductNext = true;
                NotifyChanged();
                return true;
            }

            if (pullByproduct)
            {
                itemIndex = ByproductItemIndex;
                count = 1;
                ByproductCount--;
                if (ByproductCount <= 0)
                {
                    ByproductCount = 0;
                    ByproductItemIndex = 0;
                }
                _preferByproductNext = false;
                NotifyChanged();
                return true;
            }

            return false;
        }

        public void SetRawState(
            int inputItem, int inputCount,
            int outputItem, int outputCount,
            int byproductItem, int byproductCount)
        {
            InputCount = Math.Max(0, Math.Min(MaxInputCapacity, inputCount));
            InputItemIndex = InputCount > 0 ? inputItem : 0;

            OutputCount = Math.Max(0, Math.Min(MaxOutputCapacity, outputCount));
            OutputItemIndex = OutputCount > 0 ? outputItem : 0;

            ByproductCount = Math.Max(0, Math.Min(MaxByproductCapacity, byproductCount));
            ByproductItemIndex = ByproductCount > 0 ? byproductItem : 0;
        }

        public void ClearAll()
        {
            InputItemIndex = 0;
            InputCount = 0;
            OutputItemIndex = 0;
            OutputCount = 0;
            ByproductItemIndex = 0;
            ByproductCount = 0;
            _preferByproductNext = false;
        }

        public IItemPortHandler CreateInputHandler()
        {
            return new DelegateItemPortHandler(
                canAccept: CanAcceptInput,
                tryPush: TryPushInput);
        }

        public IItemPortHandler CreateOutputHandler()
        {
            return new DelegateItemPortHandler(
                peekAvailable: PeekAvailableOutput,
                tryPull: TryPullOutput);
        }

        private void NotifyChanged()
        {
            if (_onChanged != null)
            {
                _onChanged();
            }
        }
    }
}
