using UnityEngine;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 可组合自动化物流物理端口组件（挂载在建筑 Prefab 的子物体上）：
    /// 1. 子物体的 Transform.position / Transform.forward 天然定义端口世界坐标与对外对接法线，
    ///    彻底消除按 machineKind 硬编码端口坐标的耦合；
    /// 2. 通过组合绑定任意 IItemPortHandler（加工机、发电机、原版箱子适配器、传送带等），
    ///    未来新增机器或物品时无需修改物流层接口。
    /// </summary>
    public sealed class AutomationPortNode : MonoBehaviour
    {
        public string portTag = "main";
        public AutomationPortDirection direction = AutomationPortDirection.Input;
        public AutomationTransportMedium medium = AutomationTransportMedium.SolidBelt;
        public float snapRadius = 0.65f;

        private bool _isActive;
        private Component _ownerMachine;
        private IItemPortHandler _handler;
        private AutomationPortNode _connectedPort;

        public bool IsActive { get { return _isActive; } }
        public Component OwnerMachine { get { return _ownerMachine; } }
        public IItemPortHandler Handler { get { return _handler; } }
        public AutomationPortNode ConnectedPort { get { return _connectedPort; } }
        public bool IsConnected { get { return _connectedPort != null; } }

        public Vector3 WorldPosition { get { return transform.position; } }
        public Vector3 LocalPosition { get { return transform.localPosition; } }
        public Vector3 WorldOutwardDirection { get { return transform.forward; } }
        public Vector3 LocalOutwardDirection { get { return transform.localRotation * Vector3.forward; } }

        public bool AcceptsInput
        {
            get { return direction == AutomationPortDirection.Input || direction == AutomationPortDirection.Bidirectional; }
        }

        public bool ProvidesOutput
        {
            get { return direction == AutomationPortDirection.Output || direction == AutomationPortDirection.Bidirectional; }
        }

        /// <summary>
        /// 在 Prefab 构建阶段挂载标准化物理端口子物体。
        /// </summary>
        public static AutomationPortNode AttachTo(
            Transform parent,
            string objectName,
            string portTag,
            AutomationPortDirection direction,
            AutomationTransportMedium medium,
            Vector3 localPosition,
            Vector3 localOutwardDirection,
            float snapRadius = 0.65f)
        {
            if (parent == null)
            {
                return null;
            }

            GameObject go = new GameObject(string.IsNullOrEmpty(objectName) ? ("AutoPort_" + portTag) : objectName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            Vector3 dir = localOutwardDirection.sqrMagnitude > 0.0001f ? localOutwardDirection.normalized : Vector3.forward;
            go.transform.localRotation = Quaternion.LookRotation(dir, Vector3.up);

            AutomationPortNode port = go.AddComponent<AutomationPortNode>();
            port.portTag = string.IsNullOrEmpty(portTag) ? "main" : portTag;
            port.direction = direction;
            port.medium = medium;
            port.snapRadius = snapRadius;
            return port;
        }

        public void BindAndActivate(Component ownerMachine, IItemPortHandler handler)
        {
            _ownerMachine = ownerMachine;
            _handler = handler;
            if (!_isActive)
            {
                _isActive = true;
                LogisticsManager.RegisterPort(this);
            }
        }

        public void Deactivate()
        {
            if (_isActive)
            {
                _isActive = false;
                LogisticsManager.UnregisterPort(this);
            }
            _connectedPort = null;
            _handler = null;
        }

        internal void SetConnectedPortInternal(AutomationPortNode other)
        {
            _connectedPort = other;
        }

        public bool CanAccept(int itemIndex)
        {
            return _isActive && AcceptsInput && _handler != null && _handler.CanAccept(itemIndex);
        }

        public bool CanAccept(int itemIndex, string exclusiveString)
        {
            return _isActive && AcceptsInput && _handler != null && _handler.CanAccept(itemIndex, exclusiveString);
        }

        public int TryPush(int itemIndex, int maxCount)
        {
            if (!_isActive || !AcceptsInput || _handler == null || maxCount <= 0)
            {
                return 0;
            }
            return _handler.TryPush(itemIndex, maxCount);
        }

        public int TryPush(int itemIndex, int maxCount, string exclusiveString)
        {
            if (!_isActive || !AcceptsInput || _handler == null || maxCount <= 0)
            {
                return 0;
            }
            return _handler.TryPush(itemIndex, maxCount, exclusiveString);
        }

        public int PeekAvailableItem(int filterItemIndex = 0)
        {
            if (!_isActive || !ProvidesOutput || _handler == null)
            {
                return 0;
            }
            return _handler.PeekAvailableItem(filterItemIndex);
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count)
        {
            itemIndex = 0;
            count = 0;
            if (!_isActive || !ProvidesOutput || _handler == null)
            {
                return false;
            }
            return _handler.TryPull(filterItemIndex, out itemIndex, out count);
        }

        public bool TryPull(int filterItemIndex, out int itemIndex, out int count, out string exclusiveString)
        {
            itemIndex = 0;
            count = 0;
            exclusiveString = null;
            if (!_isActive || !ProvidesOutput || _handler == null)
            {
                return false;
            }
            return _handler.TryPull(filterItemIndex, out itemIndex, out count, out exclusiveString);
        }

        private void OnDestroy()
        {
            Deactivate();
        }
    }
}
