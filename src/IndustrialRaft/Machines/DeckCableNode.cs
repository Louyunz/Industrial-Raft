using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;
using IndustrialRaft.Compat;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 固定在木筏甲板或墙面上的工业电缆节点：
    /// 1. 整体压低贴紧表面（电缆中心仅离安装面 1.7cm，接线盒总高 3.8cm）；
    /// 2. 动态生成指向相邻节点（水平/垂直/跨层/贴墙）的 3D 管段，支持半层 1.21m 与全层 2.42m 垂直贯通；
    /// 3. 仅在开头/结尾（邻居 ≤ 1）、分支连接处（邻居 ≥ 3）或安装有末端连接头时显示接线盒，
    ///    中间直通段自动隐藏接线盒保持平滑直管，90° 拐角仅显示紧凑圆角弯头；
    /// 4. 瞄准电缆接线盒可实时查看所属电网发/用电功率与负载率，跳闸时按 E 可直接合闸复位。
    /// </summary>
    public class DeckCableNode : MonoBehaviour, IRaycastable, IWrenchInteractable, IPowerCableNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.DeckCable; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return true; } }
        public bool HasDualPowerLeads { get { return false; } }
        public Vector3 GetPowerWorldCenter() { return GetJunctionWorldPosition(); }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableCenterWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Vector3 top = GetJunctionWorldPosition();
            posRed = top;
            posBlue = top;
            posJunction = top;
            Vector3 toTarget = towardWorldPoint - top;
            Vector3 surfaceUp = GetSurfaceUpWorld();
            exitDir = toTarget.sqrMagnitude > 0.0001f
                ? (toTarget.normalized * 0.7f + surfaceUp * 0.5f).normalized
                : surfaceUp;
        }

        public const float CableCenterHeight = 0.017f;
        public const float CableDiameter = 0.032f;
        public const float JunctionTopHeight = 0.042f;
        private const int MaxDynamicArms = 6;

        public Transform surfaceFrame;
        public GameObject junctionBoxRoot;
        public GameObject elbowJoint;
        public Renderer indicatorRenderer;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private CablePowerState _powerState = CablePowerState.Unpowered;
        private Material _indicatorMatInstance;
        private bool _isHovered;

        private readonly List<Transform> _armRoots = new List<Transform>();
        private readonly List<Transform> _armTubes = new List<Transform>();
        private readonly List<Transform> _armClamps = new List<Transform>();

        private static Material _sharedCableMat;
        private static Material _sharedClampMat;

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public bool IsPowered
        {
            get { return _powerState == CablePowerState.Powered || _powerState == CablePowerState.HighLoad; }
        }

        public CablePowerState PowerState
        {
            get { return _powerState; }
        }

        public Vector3 GetSurfaceUpWorld()
        {
            Transform frame = surfaceFrame != null ? surfaceFrame : transform;
            return frame.up;
        }

        public Vector3 GetCableCenterWorldPosition()
        {
            return transform.position + GetSurfaceUpWorld() * CableCenterHeight;
        }

        public Vector3 GetJunctionWorldPosition()
        {
            return transform.position + GetSurfaceUpWorld() * JunctionTopHeight;
        }

        public void OnBlockPlaced()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;

            if (RuntimeServices.HasClient)
            {
                if (indicatorRenderer != null)
                {
                    _indicatorMatInstance = indicatorRenderer.material;
                }

                EnsureSharedMaterials();
                EnsureArmPool();
            }
            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterNode(this);
            UpdateIndicatorVisual(0f);
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                PowerGridManager.UnregisterNode(this);
            }
        }

        private void Update()
        {
if (_isPlaced && (_powerState == CablePowerState.Tripped || _powerState == CablePowerState.HighLoad))
            {
                UpdateIndicatorVisual(Time.time);
            }
        }

        public void SetGridVisualState(CablePowerState state)
        {
            if (_powerState == state && _indicatorMatInstance != null && state != CablePowerState.Tripped && state != CablePowerState.HighLoad)
            {
                return;
            }
            _powerState = state;
            UpdateIndicatorVisual(Time.time);
        }

        /// <summary>
        /// 根据实际相邻节点的世界坐标，动态拉出平滑拼接的电缆段，并决定是否显示接线盒或弯头。
        /// 电缆之间双向各拉一半长度在中点拼接；连接到电器/机器时单向拉满全长直入底座，避免出现空隙。
        /// </summary>
        public void ApplyNeighborTopology(List<CableArmTarget> neighborTargets, bool hasExternalConnector)
        {
            if (!_isPlaced || !RuntimeServices.HasClient)
            {
                return;
            }

            int count = neighborTargets != null ? neighborTargets.Count : 0;
            EnsureSharedMaterials();
            EnsureArmPool(Mathf.Max(MaxDynamicArms, count));

            Vector3 myCenter = GetCableCenterWorldPosition();
            List<Vector3> unitDirs = new List<Vector3>(count);

            for (int i = 0; i < _armRoots.Count; i++)
            {
                if (i >= count)
                {
                    _armRoots[i].gameObject.SetActive(false);
                    continue;
                }

                CableArmTarget target = neighborTargets[i];
                Vector3 deltaWorld = target.WorldPosition - myCenter;
                float dist = deltaWorld.magnitude;
                if (dist < 0.05f)
                {
                    _armRoots[i].gameObject.SetActive(false);
                    continue;
                }

                Vector3 dirWorld = deltaWorld / dist;
                unitDirs.Add(dirWorld);

                float armLen = target.FullLength ? dist : (dist * 0.5f + 0.012f);

                Vector3 localStart = transform.InverseTransformPoint(myCenter);
                Vector3 localDir = transform.InverseTransformDirection(dirWorld).normalized;

                Transform armRoot = _armRoots[i];
                armRoot.gameObject.SetActive(true);
                armRoot.localPosition = localStart;
                armRoot.localRotation = Quaternion.FromToRotation(Vector3.up, localDir);

                Transform tube = _armTubes[i];
                tube.localPosition = new Vector3(0f, armLen * 0.5f, 0f);
                tube.localScale = new Vector3(CableDiameter, armLen * 0.5f, CableDiameter);

                Transform clamp = _armClamps[i];
                if (clamp != null)
                {
                    bool isParallelToSurface = Mathf.Abs(Vector3.Dot(dirWorld, GetSurfaceUpWorld())) < 0.35f;
                    bool showClamp = target.FullLength ? (armLen > 0.60f) : (armLen > 0.30f);
                    clamp.gameObject.SetActive(showClamp);
                    clamp.localPosition = new Vector3(0f, target.FullLength ? (armLen * 0.42f) : (armLen * 0.52f), 0f);
                    if (isParallelToSurface)
                    {
                        clamp.localScale = new Vector3(0.056f, 0.028f, 0.056f);
                    }
                    else
                    {
                        clamp.localScale = new Vector3(0.050f, 0.022f, 0.050f);
                    }
                }
            }

            bool isStraightThrough = false;
            bool isElbowTurn = false;

            if (unitDirs.Count == 2 && !hasExternalConnector)
            {
                float dot = Vector3.Dot(unitDirs[0], unitDirs[1]);
                if (dot < -0.92f)
                {
                    isStraightThrough = true;
                }
                else
                {
                    isElbowTurn = true;
                }
            }

            bool showJunctionBox = !isStraightThrough && !isElbowTurn;

            if (junctionBoxRoot != null)
            {
                junctionBoxRoot.SetActive(showJunctionBox);
            }
            if (elbowJoint != null)
            {
                elbowJoint.SetActive(isElbowTurn);
            }
        }

        private static void EnsureSharedMaterials()
        {
            if (_sharedCableMat == null)
            {
                _sharedCableMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Rubber", new Color(0.09f, 0.10f, 0.11f, 1f), 0.10f, 0.35f, Color.black);
            }
            if (_sharedClampMat == null)
            {
                _sharedClampMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Clamp", new Color(0.58f, 0.62f, 0.66f, 1f), 0.78f, 0.62f, Color.black);
            }
        }

        private void EnsureArmPool(int requiredCount = MaxDynamicArms)
        {
            if (_armRoots.Count >= requiredCount)
            {
                return;
            }

            Transform container = transform.Find("DynamicArms");
            if (container == null)
            {
                GameObject c = new GameObject("DynamicArms");
                c.transform.SetParent(transform, false);
                c.transform.localPosition = Vector3.zero;
                c.transform.localRotation = Quaternion.identity;
                container = c.transform;
            }

            for (int i = _armRoots.Count; i < requiredCount; i++)
            {
                GameObject armRoot = new GameObject("CableArm_" + i);
                armRoot.transform.SetParent(container, false);

                GameObject tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tube.name = "Tube";
                tube.transform.SetParent(armRoot.transform, false);
                Collider col1 = tube.GetComponent<Collider>();
                if (col1 != null) DestroyImmediate(col1);
                Renderer rend1 = tube.GetComponent<Renderer>();
                if (rend1 != null)
                {
                    rend1.sharedMaterial = _sharedCableMat;
                    MaterialVisualHelper.SetShadowCastingOff(rend1);
                }

                GameObject clamp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                clamp.name = "Clamp";
                clamp.transform.SetParent(armRoot.transform, false);
                Collider col2 = clamp.GetComponent<Collider>();
                if (col2 != null) DestroyImmediate(col2);
                Renderer rend2 = clamp.GetComponent<Renderer>();
                if (rend2 != null)
                {
                    rend2.sharedMaterial = _sharedClampMat;
                    MaterialVisualHelper.SetShadowCastingOff(rend2);
                }

                armRoot.SetActive(false);
                _armRoots.Add(armRoot.transform);
                _armTubes.Add(tube.transform);
                _armClamps.Add(clamp.transform);
            }
        }

        private void UpdateIndicatorVisual(float time)
        {
            if (_indicatorMatInstance == null)
            {
                return;
            }

            Color c;
            float emissionScale;

            switch (_powerState)
            {
                case CablePowerState.Tripped:
                    // 过载跳闸：红橙高频警报闪烁
                    bool flashOn = Mathf.Sin(time * 14f) > 0f;
                    c = flashOn ? new Color(1.0f, 0.16f, 0.08f, 1f) : new Color(0.28f, 0.04f, 0.02f, 1f);
                    emissionScale = flashOn ? 2.2f : 0.2f;
                    break;
                case CablePowerState.HighLoad:
                    // 高负载预警：琥珀黄脉冲
                    float pulse = 0.7f + 0.3f * Mathf.Sin(time * 6f);
                    c = new Color(0.98f * pulse, 0.76f * pulse, 0.12f * pulse, 1f);
                    emissionScale = 1.5f;
                    break;
                case CablePowerState.Powered:
                    c = new Color(0.12f, 0.96f, 0.62f, 1f);
                    emissionScale = 1.4f;
                    break;
                default:
                    c = new Color(0.55f, 0.14f, 0.14f, 1f);
                    emissionScale = 0.3f;
                    break;
            }

            MaterialVisualHelper.SetColorAndEmission(_indicatorMatInstance, c, emissionScale);
        }

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }
            int mask = LayerMasks.MASK_RaycastInteractable.value;
            if (mask != 0)
            {
                for (int layer = 0; layer < 32; layer++)
                {
                    if ((mask & (1 << layer)) != 0)
                    {
                        interactTriggerObject.layer = layer;
                        return;
                    }
                }
            }
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnIsRayed()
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

            // 手持电缆连接头时，优先把底部提示区留给 WireToolBehaviour，避免文字覆盖
            if (localPlayer.PlayerItemManager != null && localPlayer.PlayerItemManager.useItemController != null)
            {
                Item_Base inHand = localPlayer.PlayerItemManager.useItemController.GetCurrentItemInHand();
                if (inHand != null && inHand.UniqueName == Core.PluginInfo.ItemNameCableConnector)
                {
                    return;
                }
            }

            PowerEndpoint ep = PowerEndpoint.FromNode(this);
            PowerGridNetworkState state = PowerGridManager.GetNetworkState(ep);

            if (state != null && state.IsTripped)
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.cable.tripped"), localPlayer);
                if (RaftGameFacade.IsButtonDown("Interact"))
                {
                    string resetMsg;
                    IndustrialNetworkSync.RequestBreakerReset(ep, out resetMsg);
                }
            }
            else
            {
                IndustrialRaft.Compat.RaftGameFacade.HideHud(localPlayer);
            }
        }

        public bool IsWrenchTargetActive
        {
            get { return _isPlaced; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string msg;
            IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromNode(this), out msg);
            toastMessage = null;
            return true;
        }

        public void OnRayExit()
        {
            if (!_isHovered)
            {
                return;
            }
            _isHovered = false;
            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer != null && localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
            {
                localPlayer.canvas.displayTextManager.HideDisplayTexts();
            }
        }
    }
}
