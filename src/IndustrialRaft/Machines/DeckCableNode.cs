using System.Collections.Generic;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 固定在木筏甲板或墙面上的工业电缆节点：
    /// 1. 整体压低贴紧表面（电缆中心仅离安装面 1.7cm，接线盒总高 3.8cm）；
    /// 2. 动态生成指向相邻节点（水平/垂直/跨层/贴墙）的 3D 管段，支持半层 1.21m 与全层 2.42m 垂直贯通；
    /// 3. 仅在开头/结尾（邻居 ≤ 1）、分支连接处（邻居 ≥ 3）或安装有末端连接头时显示接线盒，
    ///    中间直通段自动隐藏接线盒保持平滑直管，90° 拐角仅显示紧凑圆角弯头。
    /// </summary>
    public class DeckCableNode : MonoBehaviour
    {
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
        private bool _isPowered;
        private Material _indicatorMatInstance;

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
            get { return _isPowered; }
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

            if (indicatorRenderer != null)
            {
                _indicatorMatInstance = indicatorRenderer.material;
            }

            EnsureSharedMaterials();
            EnsureArmPool();
            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterCableNode(this);
            UpdateIndicatorVisual();
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                PowerGridManager.UnregisterCableNode(this);
            }
        }

        public void SetPowered(bool powered)
        {
            if (_isPowered == powered && _indicatorMatInstance != null)
            {
                return;
            }
            _isPowered = powered;
            UpdateIndicatorVisual();
        }

        /// <summary>
        /// 根据实际相邻节点的世界坐标，动态拉出平滑拼接的电缆段，并决定是否显示接线盒或弯头。
        /// </summary>
        public void ApplyNeighborTopology(List<Vector3> neighborWorldCenters, bool hasExternalConnector)
        {
            if (!_isPlaced)
            {
                return;
            }

            EnsureSharedMaterials();
            EnsureArmPool();

            Vector3 myCenter = GetCableCenterWorldPosition();
            int count = neighborWorldCenters != null ? Mathf.Min(neighborWorldCenters.Count, MaxDynamicArms) : 0;

            List<Vector3> unitDirs = new List<Vector3>(count);

            for (int i = 0; i < MaxDynamicArms; i++)
            {
                if (i >= count)
                {
                    _armRoots[i].gameObject.SetActive(false);
                    continue;
                }

                Vector3 deltaWorld = neighborWorldCenters[i] - myCenter;
                float dist = deltaWorld.magnitude;
                if (dist < 0.05f)
                {
                    _armRoots[i].gameObject.SetActive(false);
                    continue;
                }

                Vector3 dirWorld = deltaWorld / dist;
                unitDirs.Add(dirWorld);

                // 每个节点向相邻节点伸出一半长度 + 1.2cm 搭接，严丝合缝且兼容任意水平/垂直跨层距离
                float armLen = dist * 0.5f + 0.012f;

                Vector3 localStart = transform.InverseTransformPoint(myCenter);
                Vector3 localDir = transform.InverseTransformDirection(dirWorld).normalized;

                Transform armRoot = _armRoots[i];
                armRoot.gameObject.SetActive(true);
                armRoot.localPosition = localStart;
                armRoot.localRotation = Quaternion.FromToRotation(Vector3.up, localDir);

                // Unity Cylinder 默认高 2、直径 1，沿局部 +Y 伸出 armLen
                Transform tube = _armTubes[i];
                tube.localPosition = new Vector3(0f, armLen * 0.5f, 0f);
                tube.localScale = new Vector3(CableDiameter, armLen * 0.5f, CableDiameter);

                // 贴面金属固定卡扣（距离中心约 52% 处）
                Transform clamp = _armClamps[i];
                if (clamp != null)
                {
                    // 若该臂基本平行于安装面（贴地/贴墙），显示扁平卡扣；若为跨层悬空立管则显示圆环箍
                    bool isParallelToSurface = Mathf.Abs(Vector3.Dot(dirWorld, GetSurfaceUpWorld())) < 0.35f;
                    clamp.gameObject.SetActive(armLen > 0.30f);
                    clamp.localPosition = new Vector3(0f, armLen * 0.52f, 0f);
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

            // 规则：
            // - 开头/结尾（count <= 1）、多路分支（count >= 3）、或外接末端连接头 -> 显示接线盒（连接头）
            // - 恰好 2 根反向共线且无外接连接头 -> 纯直通管，隐藏接线盒与弯头
            // - 恰好 2 根非共线拐角且无外接连接头 -> 隐藏方块接线盒，仅显示紧凑圆角弯头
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

        private void EnsureArmPool()
        {
            if (_armRoots.Count >= MaxDynamicArms)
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

            for (int i = _armRoots.Count; i < MaxDynamicArms; i++)
            {
                GameObject armRoot = new GameObject("CableArm_" + i);
                armRoot.transform.SetParent(container, false);

                GameObject tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tube.name = "Tube";
                tube.transform.SetParent(armRoot.transform, false);
                Collider col1 = tube.GetComponent<Collider>();
                if (col1 != null) DestroyImmediate(col1);
                Renderer rend1 = tube.GetComponent<Renderer>();
                if (rend1 != null) rend1.sharedMaterial = _sharedCableMat;

                GameObject clamp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                clamp.name = "Clamp";
                clamp.transform.SetParent(armRoot.transform, false);
                Collider col2 = clamp.GetComponent<Collider>();
                if (col2 != null) DestroyImmediate(col2);
                Renderer rend2 = clamp.GetComponent<Renderer>();
                if (rend2 != null) rend2.sharedMaterial = _sharedClampMat;

                armRoot.SetActive(false);
                _armRoots.Add(armRoot.transform);
                _armTubes.Add(tube.transform);
                _armClamps.Add(clamp.transform);
            }
        }

        private void UpdateIndicatorVisual()
        {
            if (_indicatorMatInstance == null)
            {
                return;
            }

            Color c = _isPowered
                ? new Color(0.12f, 0.96f, 0.62f, 1f)
                : new Color(0.60f, 0.14f, 0.14f, 1f);

            _indicatorMatInstance.color = c;
            if (_indicatorMatInstance.HasProperty("_EmissionColor"))
            {
                _indicatorMatInstance.EnableKeyword("_EMISSION");
                _indicatorMatInstance.SetColor("_EmissionColor", c * (_isPowered ? 1.4f : 0.3f));
            }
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
    }
}
