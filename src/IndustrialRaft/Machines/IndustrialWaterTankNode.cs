using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业储水罐（29046，1×1 地基，0W 无源液压缓冲节点）：
    /// 1. 接入现有工业/原版淡水管网（前后 -Z / +Z 双标准蓝色法兰 Y=0.14m），作为大容量淡水缓冲储罐；
    /// 2. 房主权威周期从连通产水设备（反渗透净水机、原版电动净水器）吸入淡水，并与液位更高的其他储水罐平滑均衡；
    /// 3. 实现通用 IFluidPipeFreshWaterSource（FluidSourceRole.Buffer），电网断电或净水机停机时继续向超算水冷、洗矿机、洒水器等平稳供水；
    /// 4. 罐体配有大尺寸可视化液位窗随储量实时平滑升降；右前侧设有独立取水口（专司取水），罐体其余区域专司加水，玩家 HUD 严格遵守 Action-Only（仅显示 加水/取水，空手静默隐藏）。
    /// </summary>
    public sealed class IndustrialWaterTankNode : MonoBehaviour,
        IRaycastable, IStatefulMachine, IMachineDisplayName, IFluidPipeFreshWaterSource
    {
        public const string TypeId = "WTANK";

        private const float PipeRefreshIntervalSeconds = 0.5f;
        private const float BroadcastDeltaThreshold = 6.0f;

        private static readonly Vector3 PortAnchorLocal = new Vector3(
            WaterInletGeometry.WaterTankPortAnchorX,
            0f,
            WaterInletGeometry.WaterTankPortAnchorZ);

        private static readonly Vector3 PortNegZFlangeProbeLocal = new Vector3(
            WaterInletGeometry.WaterTankPortAnchorX,
            WaterInletGeometry.WaterTankPortFlangeY,
            WaterInletGeometry.WaterTankPortNegZFlangeZ);

        private static readonly Vector3 PortPosZFlangeProbeLocal = new Vector3(
            WaterInletGeometry.WaterTankPortAnchorX,
            WaterInletGeometry.WaterTankPortFlangeY,
            WaterInletGeometry.WaterTankPortPosZFlangeZ);

        public static float FreshWaterCapacityVal { get { return IndustrialWaterTankLogic.FreshWaterCapacity; } }
        public static float MaxPipeTransferRatePerSec { get { return IndustrialWaterTankLogic.MaxPipeTransferRatePerSec; } }

        public Transform waterLevelTransform;
        public GameObject interactTriggerObject;
        public GameObject spoutInteractTriggerObject;

        private bool _isPlaced;
        private FluidTankLogic _waterTank;
        private WaterInletConnectionStatus _portNegZStatus;
        private WaterInletConnectionStatus _portPosZStatus;
        private WaterPipeVisualSyncer _pipeVisualSyncer;

        private float _pipeRefreshTimer;
        private float _lastBroadcastWater = -1f;
        private float _displayFillRatio;
        private int _hoverCount;

        public string MachineTypeId { get { return TypeId; } }
        public string MachineDisplayName { get { return LocalizationStore.T("item.water_tank.name"); } }
        public bool IsPlaced { get { return _isPlaced; } }
        public Transform MachineTransform { get { return transform; } }

        // IFluidPipeFreshWaterSource
        public Transform SourceTransform { get { return transform; } }
        public FluidSourceRole SourceRole { get { return FluidSourceRole.Buffer; } }

        public float AvailableFreshWater
        {
            get
            {
                EnsureWaterTank();
                return _waterTank.CurrentAmount;
            }
        }

        public float FreshWaterCapacity
        {
            get
            {
                EnsureWaterTank();
                return _waterTank.Capacity;
            }
        }

        public float FillRatio
        {
            get
            {
                EnsureWaterTank();
                return _waterTank.FillRatio;
            }
        }

        public void GetFluidPipePorts(List<FluidPipePortDescriptor> outPorts)
        {
            if (outPorts == null)
            {
                return;
            }
            outPorts.Add(new FluidPipePortDescriptor(PortAnchorLocal, Vector3.back, PortNegZFlangeProbeLocal));
            outPorts.Add(new FluidPipePortDescriptor(PortAnchorLocal, Vector3.forward, PortPosZFlangeProbeLocal));
        }

        public float TryDrawFreshWaterHost(float maxNeeded)
        {
            if (!_isPlaced || !RaftGameFacade.IsHost || maxNeeded <= 0.01f)
            {
                return 0f;
            }
            EnsureWaterTank();
            float avail = _waterTank.CurrentAmount;
            if (avail <= 0.01f)
            {
                return 0f;
            }
            float take = Mathf.Min(avail, maxNeeded);
            if (take <= 0.01f || !_waterTank.TryConsume(take))
            {
                return 0f;
            }
            MaybeBroadcastWaterState(false);
            return take;
        }

        private void EnsureWaterTank()
        {
            if (_waterTank == null)
            {
                _waterTank = new FluidTankLogic(FluidRequirementKind.FreshWater, FreshWaterCapacityVal);
            }
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateTank();
            }
        }

        public void OnBlockPlaced()
        {
            ActivateTank();
        }

        public void OnBlockPlacedInterface()
        {
            ActivateTank();
        }

        private void ActivateTank()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            EnsureWaterTank();

            EnsureInteractZones();
            _pipeVisualSyncer = WaterPipeVisualSyncer.AttachIfClient(this);
            VanillaFluidSupplyAdapter.RegisterFluidSource(this);
            MachineStateRegistry.Register(this);

            RefreshPipePorts(false);
            _displayFillRatio = _waterTank.FillRatio;
            UpdateVisuals(true);
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                VanillaFluidSupplyAdapter.UnregisterFluidSource(this);
                if (_pipeVisualSyncer != null)
                {
                    _pipeVisualSyncer.DisconnectAndRestore();
                }
                MachineStateRegistry.Unregister(this);
            }
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            EnsureWaterTank();

            _pipeRefreshTimer += Time.deltaTime;
            if (_pipeRefreshTimer >= PipeRefreshIntervalSeconds)
            {
                _pipeRefreshTimer = 0f;
                RefreshPipePorts(true);
            }

            UpdateVisuals(false);
        }

        private void RefreshPipePorts(bool allowHostPull)
        {
            EnsureWaterTank();

            _portNegZStatus = VanillaFluidSupplyAdapter.EvaluateWaterInletConnection(
                transform,
                PortAnchorLocal,
                Vector3.back,
                PortNegZFlangeProbeLocal);

            _portPosZStatus = VanillaFluidSupplyAdapter.EvaluateWaterInletConnection(
                transform,
                PortAnchorLocal,
                Vector3.forward,
                PortPosZFlangeProbeLocal);

            if (_pipeVisualSyncer != null)
            {
                _pipeVisualSyncer.ApplyStatusForPort(0, _portNegZStatus);
                _pipeVisualSyncer.ApplyStatusForPort(1, _portPosZStatus);
            }

            if (allowHostPull && RaftGameFacade.IsHost && !_waterTank.IsFull)
            {
                float maxStep = Mathf.Min(_waterTank.RemainingSpace, MaxPipeTransferRatePerSec * PipeRefreshIntervalSeconds);
                if (maxStep > 0.01f)
                {
                    float totalPulled = 0f;
                    if (_portNegZStatus != null && _portNegZStatus.HasWaterSource)
                    {
                        float pulled = _portNegZStatus.TryDrawFreshWaterForBuffer(
                            maxStep - totalPulled,
                            _waterTank.CurrentAmount + totalPulled,
                            _waterTank.Capacity);
                        totalPulled += pulled;
                    }

                    if (totalPulled < maxStep - 0.01f && _portPosZStatus != null && _portPosZStatus.HasWaterSource)
                    {
                        float pulled = _portPosZStatus.TryDrawFreshWaterForBuffer(
                            maxStep - totalPulled,
                            _waterTank.CurrentAmount + totalPulled,
                            _waterTank.Capacity);
                        totalPulled += pulled;
                    }

                    if (totalPulled > 0.01f)
                    {
                        float added = _waterTank.TryAdd(FluidKind.FreshWater, totalPulled);
                        if (added > 0.01f)
                        {
                            MaybeBroadcastWaterState(false);
                        }
                    }
                }
            }

            if (allowHostPull
                && RaftGameFacade.IsHost
                && _waterTank.CurrentAmount > 0.01f
                && ((_portNegZStatus != null && _portNegZStatus.HasVanillaWaterSink)
                    || (_portPosZStatus != null && _portPosZStatus.HasVanillaWaterSink)))
            {
                float maxPush = Mathf.Min(_waterTank.CurrentAmount, MaxPipeTransferRatePerSec * PipeRefreshIntervalSeconds);
                if (maxPush > 0.01f)
                {
                    float pushed = VanillaFluidSupplyAdapter.TryPushFreshWaterToVanillaSinksAcrossPorts(
                        _portNegZStatus,
                        _portPosZStatus,
                        transform,
                        maxPush,
                        true,
                        _waterTank.CurrentAmount,
                        _waterTank.Capacity);
                    if (pushed > 0.01f && _waterTank.TryConsume(pushed))
                    {
                        MaybeBroadcastWaterState(false);
                    }
                }
            }
        }

        private void MaybeBroadcastWaterState(bool force)
        {
            if (!RaftGameFacade.IsHost)
            {
                return;
            }
            EnsureWaterTank();
            float cur = _waterTank.CurrentAmount;
            if (force
                || _lastBroadcastWater < 0f
                || Mathf.Abs(cur - _lastBroadcastWater) >= BroadcastDeltaThreshold
                || (cur <= 0.01f && _lastBroadcastWater > 0.01f)
                || (_waterTank.IsFull && _lastBroadcastWater < _waterTank.Capacity - 0.01f))
            {
                _lastBroadcastWater = cur;
                IndustrialNetworkSync.BroadcastMachineState(this);
            }
        }

        private void UpdateVisuals(bool immediate)
        {
            EnsureWaterTank();

            float targetRatio = _waterTank.FillRatio;
            if (immediate)
            {
                _displayFillRatio = targetRatio;
            }
            else
            {
                _displayFillRatio = Mathf.MoveTowards(_displayFillRatio, targetRatio, 1.2f * Time.deltaTime);
            }

            if (waterLevelTransform != null)
            {
                bool visible = _displayFillRatio > 0.005f;
                if (waterLevelTransform.gameObject.activeSelf != visible)
                {
                    waterLevelTransform.gameObject.SetActive(visible);
                }
                if (visible)
                {
                    Vector3 scl = waterLevelTransform.localScale;
                    scl.y = Mathf.Max(0.01f, _displayFillRatio);
                    waterLevelTransform.localScale = scl;
                }
            }
        }

        public void WriteState(Dictionary<string, string> data)
        {
            EnsureWaterTank();
            data["water"] = StateCodec.FormatFloat(_waterTank.CurrentAmount);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            EnsureWaterTank();
            float water = StateCodec.GetFloat(data, "water", _waterTank.CurrentAmount);
            _waterTank.SetAmount(water);
            _lastBroadcastWater = _waterTank.CurrentAmount;
            UpdateVisuals(false);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            EnsureWaterTank();
            feedback = string.Empty;

            if (command == "add_water")
            {
                float amount = args != null ? StateCodec.GetFloat(args, "amount", 0f) : 0f;
                int kindInt = args != null ? StateCodec.GetInt(args, "kind", (int)FluidKind.FreshWater) : (int)FluidKind.FreshWater;
                FluidKind kind = (FluidKind)kindInt;

                if (!_waterTank.Accepts(kind))
                {
                    return false;
                }
                float added = _waterTank.TryAdd(kind, amount);
                if (added <= 0.01f)
                {
                    return false;
                }
                _lastBroadcastWater = _waterTank.CurrentAmount;
                UpdateVisuals(false);
                return true;
            }

            if (command == "take_water")
            {
                float amount = args != null ? StateCodec.GetFloat(args, "amount", 0f) : 0f;
                if (amount <= 0.01f || !_waterTank.TryConsume(amount))
                {
                    return false;
                }
                _lastBroadcastWater = _waterTank.CurrentAmount;
                UpdateVisuals(false);
                return true;
            }

            return false;
        }

        private void EnsureInteractZones()
        {
            if (interactTriggerObject == null)
            {
                Transform t = transform.Find("WaterTankPourInteractZone");
                if (t == null)
                {
                    t = transform.Find("WaterTankInteractTrigger");
                }
                if (t != null)
                {
                    interactTriggerObject = t.gameObject;
                }
            }
            if (spoutInteractTriggerObject == null)
            {
                Transform t = transform.Find("WaterTankSpoutInteractZone");
                if (t != null)
                {
                    spoutInteractTriggerObject = t.gameObject;
                }
            }

            int layer = RaftGameFacade.InteractLayer;
            ConfigureZoneObject(interactTriggerObject, WaterTankInteractZoneMode.PourOnly, layer);
            ConfigureZoneObject(spoutInteractTriggerObject, WaterTankInteractZoneMode.TakeOnly, layer);
        }

        private void ConfigureZoneObject(GameObject zoneObj, WaterTankInteractZoneMode mode, int interactLayer)
        {
            if (zoneObj == null)
            {
                return;
            }
            if (interactLayer >= 0)
            {
                zoneObj.layer = interactLayer;
            }

            WaterTankInteractZone zone = zoneObj.GetComponent<WaterTankInteractZone>();
            if (zone != null)
            {
                zone.ownerNode = this;
                zone.zoneMode = mode;
            }

            BoxCollider[] cols = zoneObj.GetComponents<BoxCollider>();
            if (cols != null)
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null)
                    {
                        cols[i].isTrigger = true;
                        cols[i].enabled = true;
                    }
                }
            }

            RaycastInteractable rc = zoneObj.GetComponent<RaycastInteractable>();
            if (rc != null)
            {
                rc.InitRaycastables();
            }
        }

        public void OnRayEnter()
        {
            _hoverCount++;
        }

        public void OnIsRayed()
        {
            HandleZoneRayed(WaterTankInteractZoneMode.PourOnly);
        }

        public void HandleZoneRayed(WaterTankInteractZoneMode zoneMode)
        {
            if (!_isPlaced || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.canvas == null || localPlayer.canvas.displayTextManager == null)
            {
                return;
            }

            EnsureWaterTank();

            bool holdingWaterAndCanPour = false;
            if (zoneMode == WaterTankInteractZoneMode.PourOnly)
            {
                FluidContainerSpec pourSpec;
                Slot pourSlot;
                string pourName;
                bool canPour;
                bool rejectedSalt;
                bool holdingWater = VanillaFluidSupplyAdapter.InspectHeldWaterContainer(
                    localPlayer,
                    _waterTank,
                    out pourSpec,
                    out pourSlot,
                    out pourName,
                    out canPour,
                    out rejectedSalt);
                holdingWaterAndCanPour = holdingWater && canPour;
            }

            bool holdingFillableAndCanTake = false;
            if (zoneMode == WaterTankInteractZoneMode.TakeOnly)
            {
                FluidContainerSpec fillSpec;
                Slot fillSlot;
                bool isEmptyContainer;
                int missingUses;
                bool canTake;
                bool holdingFillable = VanillaFluidSupplyAdapter.InspectHeldFillableWaterContainer(
                    localPlayer,
                    _waterTank,
                    out fillSpec,
                    out fillSlot,
                    out isEmptyContainer,
                    out missingUses,
                    out canTake);
                holdingFillableAndCanTake = holdingFillable && canTake;
            }

            WaterTankInteractAction action = IndustrialWaterTankLogic.ResolveZoneAction(
                zoneMode,
                holdingWaterAndCanPour,
                holdingFillableAndCanTake);

            if (action == WaterTankInteractAction.Pour)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.fluid.prompt_pour"), localPlayer);
            }
            else if (action == WaterTankInteractAction.Take)
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.fluid.prompt_take"), localPlayer);
            }
            else
            {
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

                if (action == WaterTankInteractAction.Pour)
                {
                    FluidKind pouredKind;
                    string usedName;
                    float units = VanillaFluidSupplyAdapter.ConsumeHeldWaterContainer(
                        localPlayer,
                        _waterTank,
                        shiftHeld,
                        out pouredKind,
                        out usedName);
                    if (units > 0.01f)
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["amount"] = StateCodec.FormatFloat(units);
                        args["kind"] = StateCodec.FormatInt((int)pouredKind);
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "add_water", args, out fb);
                        RuntimeServices.Audio.PlayOneShot3D("sprinkler_pour_water.wav", transform.position, 0.72f, 1.5f, 12.0f, 0.03f);
                    }
                    return;
                }

                if (action == WaterTankInteractAction.Take)
                {
                    float taken = VanillaFluidSupplyAdapter.FillHeldWaterContainer(localPlayer, _waterTank, shiftHeld);
                    if (taken > 0.01f)
                    {
                        Dictionary<string, string> args = new Dictionary<string, string>();
                        args["amount"] = StateCodec.FormatFloat(taken);
                        string fb;
                        IndustrialNetworkSync.RequestMachineCommand(this, "take_water", args, out fb);
                        Vector3 soundPos = spoutInteractTriggerObject != null ? spoutInteractTriggerObject.transform.position : transform.position;
                        RuntimeServices.Audio.PlayOneShot3D("sprinkler_pour_water.wav", soundPos, 0.72f, 1.5f, 12.0f, 0.03f);
                    }
                }
            }
        }

        public void OnRayExit()
        {
            if (_hoverCount > 0)
            {
                _hoverCount--;
            }
            if (_hoverCount == 0)
            {
                RaftGameFacade.HideHud(ComponentManager<Network_Player>.Value);
            }
        }
    }

    /// <summary>
    /// 工业储水罐分区交互代理：挂在独立取水口（TakeOnly）子物体上，
    /// 与罐体加水区彻底分离，确保半满水壶/水瓶可连续按 E 取水直至装满。
    /// </summary>
    public sealed class WaterTankInteractZone : MonoBehaviour, IRaycastable
    {
        public IndustrialWaterTankNode ownerNode;
        public WaterTankInteractZoneMode zoneMode = WaterTankInteractZoneMode.TakeOnly;

        private IndustrialWaterTankNode ResolveOwner()
        {
            if (ownerNode == null)
            {
                ownerNode = GetComponentInParent<IndustrialWaterTankNode>();
            }
            return ownerNode;
        }

        public void OnIsRayed()
        {
            IndustrialWaterTankNode n = ResolveOwner();
            if (n != null)
            {
                n.HandleZoneRayed(zoneMode);
            }
        }

        public void OnRayEnter()
        {
            IndustrialWaterTankNode n = ResolveOwner();
            if (n != null)
            {
                n.OnRayEnter();
            }
        }

        public void OnRayExit()
        {
            IndustrialWaterTankNode n = ResolveOwner();
            if (n != null)
            {
                n.OnRayExit();
            }
        }
    }
}
