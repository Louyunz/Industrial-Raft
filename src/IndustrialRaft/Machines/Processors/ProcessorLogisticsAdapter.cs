using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业加工机自动化物流端口适配器：
    /// 负责扫描并绑定输入/输出 AutomationPortNode，处理房主权威推料、按过滤提料与主/副产物交替提取。
    /// </summary>
    public sealed class ProcessorLogisticsAdapter
    {
        private readonly IndustrialProcessorNode _owner;
        private AutomationPortNode _inputPort;
        private AutomationPortNode _outputPort;
        private bool _preferByproductAutoExtract;

        public ProcessorLogisticsAdapter(IndustrialProcessorNode owner)
        {
            _owner = owner;
        }

        public AutomationPortNode InputPort
        {
            get { return _inputPort; }
        }

        public AutomationPortNode OutputPort
        {
            get { return _outputPort; }
        }

        public bool HasConnectedOutputConveyor
        {
            get { return _outputPort != null && _outputPort.IsConnected; }
        }

        public Vector3 AutoInletLocalPosition
        {
            get { return _inputPort != null ? _inputPort.LocalPosition : Vector3.zero; }
        }

        public Vector3 AutoOutletLocalPosition
        {
            get { return _outputPort != null ? _outputPort.LocalPosition : Vector3.zero; }
        }

        public void Bind()
        {
            AutomationPortNode[] ports = _owner.GetComponentsInChildren<AutomationPortNode>(true);
            if (ports == null || ports.Length == 0)
            {
                return;
            }

            IItemPortHandler inputHandler = new DelegateItemPortHandler(
                CanAcceptInput,
                TryPushInput,
                null,
                null);
            IItemPortHandler outputHandler = new DelegateItemPortHandler(
                null,
                null,
                PeekOutput,
                TryPullOutput);

            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode port = ports[i];
                if (port == null)
                {
                    continue;
                }
                if (port.AcceptsInput && _inputPort == null)
                {
                    _inputPort = port;
                    port.BindAndActivate(_owner, inputHandler, IsItemInProcessingScope);
                }
                else if (port.ProvidesOutput && _outputPort == null)
                {
                    _outputPort = port;
                    port.BindAndActivate(_owner, outputHandler);
                }
            }
        }

        public void Unbind()
        {
            if (_inputPort != null)
            {
                _inputPort.Deactivate();
                _inputPort = null;
            }
            if (_outputPort != null)
            {
                _outputPort.Deactivate();
                _outputPort = null;
            }
        }

        private bool IsItemInProcessingScope(int itemIndex)
        {
            if (itemIndex == 0)
            {
                return false;
            }
            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            if (item == null)
            {
                return false;
            }
            OreProcessingRecipe recipe = OreProcessingRecipes.FindRecipe(_owner.machineKind, item);
            return recipe != null && recipe.InputCount > 0 && (recipe.ExplodesOnProcess || recipe.ResolvedOutputIndex != 0);
        }

        private bool CanAcceptInput(int itemIndex)
        {
            if (!_owner.IsPlaced || !IsItemInProcessingScope(itemIndex))
            {
                return false;
            }
            if (_owner.TotalQueuedInputCount >= _owner.MaxInputQueue)
            {
                return false;
            }
            int activeItem = _owner.EffectiveQueuedInputItemIndex;
            if (_owner.TotalQueuedInputCount > 0 && activeItem != 0 && activeItem != itemIndex)
            {
                return false;
            }
            return true;
        }

        private int TryPushInput(int itemIndex, int maxCount)
        {
            if (!RaftGameFacade.IsHost || maxCount <= 0 || !CanAcceptInput(itemIndex))
            {
                return 0;
            }
            int space = _owner.MaxInputQueue - _owner.TotalQueuedInputCount;
            if (space <= 0)
            {
                return 0;
            }
            int add = Mathf.Min(space, maxCount);
            _owner.AddInput(itemIndex, add);
            PowerGridManager.RecalculatePowerGrid(0f);
            IndustrialNetworkSync.BroadcastMachineState(_owner);
            return add;
        }

        private bool CanExtractNow()
        {
            if (!_owner.IsPlaced || _owner.IsDischargeAnimationBusy)
            {
                return false;
            }
            // 连接自动化传送带时，等待机器内部滚筒把最前端产出平滑滚抵传送带接口口沿再移交，彻底消除瞬移感
            if (HasConnectedOutputConveyor && !_owner.IsOutputAtPortalMouth)
            {
                return false;
            }
            return true;
        }

        private int PeekOutput(int filterItemIndex)
        {
            if (!CanExtractNow())
            {
                return 0;
            }
            bool hasMain = _owner.OutputCount > 0 && _owner.OutputItemIndex != 0;
            bool hasByproduct = _owner.ByproductCount > 0 && _owner.ByproductItemIndex != 0;
            if (!hasMain && !hasByproduct)
            {
                return 0;
            }

            if (filterItemIndex != 0)
            {
                if (hasMain && _owner.OutputItemIndex == filterItemIndex)
                {
                    return _owner.OutputItemIndex;
                }
                if (hasByproduct && _owner.ByproductItemIndex == filterItemIndex)
                {
                    return _owner.ByproductItemIndex;
                }
                return 0;
            }

            if (hasMain && hasByproduct)
            {
                return _preferByproductAutoExtract ? _owner.ByproductItemIndex : _owner.OutputItemIndex;
            }
            return hasMain ? _owner.OutputItemIndex : _owner.ByproductItemIndex;
        }

        private bool TryPullOutput(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (!RaftGameFacade.IsHost || !CanExtractNow())
            {
                return false;
            }

            bool hasMain = _owner.OutputCount > 0 && _owner.OutputItemIndex != 0;
            bool hasByproduct = _owner.ByproductCount > 0 && _owner.ByproductItemIndex != 0;
            if (!hasMain && !hasByproduct)
            {
                return false;
            }

            bool pullByproduct;
            if (filterItemIndex != 0)
            {
                if (hasMain && _owner.OutputItemIndex == filterItemIndex)
                {
                    pullByproduct = false;
                }
                else if (hasByproduct && _owner.ByproductItemIndex == filterItemIndex)
                {
                    pullByproduct = true;
                }
                else
                {
                    return false;
                }
            }
            else if (hasMain && hasByproduct)
            {
                pullByproduct = _preferByproductAutoExtract;
                _preferByproductAutoExtract = !_preferByproductAutoExtract;
            }
            else
            {
                pullByproduct = hasByproduct;
            }

            if (pullByproduct)
            {
                itemIndex = _owner.TakeOneByproduct();
                count = 1;
            }
            else
            {
                itemIndex = _owner.TakeOneOutput();
                count = 1;
            }

            if (HasConnectedOutputConveyor)
            {
                _owner.TriggerConveyorOutputSlide(itemIndex);
            }
            PowerGridManager.RecalculatePowerGrid(0f);
            IndustrialNetworkSync.BroadcastMachineState(_owner);
            return true;
        }
    }
}
