using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines.DigitalStorage
{
    /// <summary>
    /// ME Data Cable (29067, MECBL):
    /// Low-profile floor/wall data conduit modeled after DeckCableNode (total height <= 0.040m < 0.14m).
    /// Connects adjacent data cables, machines resting directly on top or orthogonally adjacent.
    /// Does NOT attach to PowerEndpoint or act as an electrical wire.
    /// </summary>
    public sealed class DigitalDataCableNode : MonoBehaviour, IMeDataCableNode, IMachineDisplayName
    {
        public const float CableCenterHeight = 0.017f;
        public const float CableDiameter = 0.028f;
        public const float JunctionTopHeight = 0.040f;
        private const int MaxDynamicArms = 6;

        public Transform surfaceFrame;
        public GameObject junctionBoxRoot;
        public GameObject elbowJoint;
        public Renderer indicatorRenderer;
        public GameObject interactTriggerObject;

        private Block _cachedBlock;
        private bool _isPlaced;
        private int _meNetworkId = -1;
        private bool _hasMePower;
        private bool _isMeTripped;
        private float _meNetworkTotalPowerW;

        private Material _indicatorMatInstance;
        private readonly List<Transform> _armRoots = new List<Transform>();
        private readonly List<Transform> _armTubes = new List<Transform>();
        private readonly List<Transform> _armTraces = new List<Transform>();
        private GameObject _verticalRiserObj;

        private static Material _sharedJacketMat;
        private static Material _sharedTraceOnlineMat;
        private static Material _sharedTraceOfflineMat;
        private static Material _sharedTraceTrippedMat;

        public string MachineDisplayName { get { return LocalizationStore.T("item.digital_data_cable.name"); } }
        public bool IsPlaced { get { return _isPlaced; } }

        // IMeNetworkNode
        public MeNodeKind MeKind { get { return MeNodeKind.DataCable; } }
        public bool IsMeNodePlaced { get { return _isPlaced; } }
        public bool IsMeNodeEnabled { get { return true; } }

        public bool IsWallMountedMeCable
        {
            get
            {
                Vector3 up = GetSurfaceUpWorld();
                return Mathf.Abs(up.y) < 0.5f;
            }
        }

        public Transform MeNodeTransform { get { return transform; } }

        public uint MeBlockObjectIndex
        {
            get
            {
                if (_cachedBlock == null)
                {
                    _cachedBlock = GetComponent<Block>();
                }
                return _cachedBlock != null ? _cachedBlock.ObjectIndex : 0u;
            }
        }

        public int ShipId { get { return ShipContextCompat.GetShipId(transform); } }

        public float SelfPowerDemandW
        {
            get
            {
                if (!_isPlaced)
                {
                    return 0f;
                }
                DigitalStorageConfig cfg = GameConfigStore.GetDigitalStorageConfig();
                return (cfg != null && cfg.DataCablePowerW > 0f) ? cfg.DataCablePowerW : 0f;
            }
        }

        public bool CanActAsPowerFeed { get { return false; } }
        public PowerEndpoint MePowerEndpoint { get { return default(PowerEndpoint); } }
        public bool LocalGridHasPower { get { return false; } }
        public bool LocalGridIsTripped { get { return false; } }
        public int MeNetworkId { get { return _meNetworkId; } }
        public bool HasMePower { get { return _hasMePower; } }
        public bool IsMeTripped { get { return _isMeTripped; } }
        public bool IsMeOnline { get { return _isPlaced && _hasMePower && !_isMeTripped; } }
        public float MeNetworkTotalPowerW { get { return _meNetworkTotalPowerW; } }

        public void SetAssignedGridDemandW(float watts)
        {
        }

        public void SetMeNetworkState(int networkId, bool hasMePower, bool isMeTripped, float totalDemandW)
        {
            bool changed = _meNetworkId != networkId || _hasMePower != hasMePower || _isMeTripped != isMeTripped;
            _meNetworkId = networkId;
            _hasMePower = hasMePower;
            _isMeTripped = isMeTripped;
            _meNetworkTotalPowerW = totalDemandW;
            if (changed)
            {
                UpdateIndicatorVisual();
            }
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

        public Vector3 GetMeCableBaseWorldPosition()
        {
            return GetCableCenterWorldPosition();
        }

        public void GetMeFiberAnchorWorldPosition(Vector3 towardWorldPoint, out Vector3 anchorWorldPos)
        {
            anchorWorldPos = transform.position + GetSurfaceUpWorld() * JunctionTopHeight;
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                OnBlockPlaced();
            }
        }

        public void OnBlockPlaced()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            _cachedBlock = GetComponent<Block>();

            if (RuntimeServices.HasClient)
            {
                if (indicatorRenderer != null)
                {
                    _indicatorMatInstance = indicatorRenderer.material;
                }
                EnsureSharedMaterials();
                EnsureArmPool(MaxDynamicArms);
            }
            EnsureInteractTriggerLayer();
            DigitalStorageNetworkManager.RegisterNode(this);
            UpdateIndicatorVisual();
        }

        public void OnBlockPlacedInterface()
        {
            OnBlockPlaced();
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                _isPlaced = false;
                DigitalStorageNetworkManager.UnregisterNode(this);
            }
            if (_indicatorMatInstance != null)
            {
                Destroy(_indicatorMatInstance);
            }
        }

        public void ApplyNeighborTopology(List<CableArmTarget> neighborTargets, bool hasMachineDirectlyAbove)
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

                Transform trace = _armTraces[i];
                if (trace != null)
                {
                    trace.localPosition = new Vector3(0f, armLen * 0.5f, 0.011f);
                    trace.localScale = new Vector3(CableDiameter * 0.34f, armLen * 0.48f, CableDiameter * 0.34f);
                }
            }

            if (_verticalRiserObj != null)
            {
                _verticalRiserObj.SetActive(hasMachineDirectlyAbove);
            }

            bool isStraightThrough = false;
            bool isElbowTurn = false;
            if (unitDirs.Count == 2 && !hasMachineDirectlyAbove)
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
            UpdateIndicatorVisual();
        }

        private void UpdateIndicatorVisual()
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            EnsureSharedMaterials();
            Material traceMat = _isMeTripped ? _sharedTraceTrippedMat : (_hasMePower ? _sharedTraceOnlineMat : _sharedTraceOfflineMat);

            for (int i = 0; i < _armTraces.Count; i++)
            {
                Renderer r = _armTraces[i].GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = traceMat;
                }
            }
            if (_verticalRiserObj != null)
            {
                Transform rt = _verticalRiserObj.transform.Find("RiserGlow");
                if (rt != null)
                {
                    Renderer rr = rt.GetComponent<Renderer>();
                    if (rr != null) rr.sharedMaterial = traceMat;
                }
            }

            if (_indicatorMatInstance != null)
            {
                Color c;
                Color e;
                if (_isMeTripped)
                {
                    c = new Color(0.95f, 0.20f, 0.16f, 1f);
                    e = c * 1.4f;
                }
                else if (_hasMePower)
                {
                    c = new Color(0.10f, 0.88f, 0.98f, 1f);
                    e = c * 1.3f;
                }
                else
                {
                    c = new Color(0.18f, 0.30f, 0.36f, 1f);
                    e = Color.black;
                }
                MaterialVisualHelper.SetColorAndEmission(_indicatorMatInstance, c, e);
            }
        }

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }
            int layer = LayerMask.NameToLayer("Raycasted");
            if (layer < 0)
            {
                layer = 0;
            }
            interactTriggerObject.layer = layer;
        }

        private static void EnsureSharedMaterials()
        {
            if (_sharedJacketMat == null)
            {
                _sharedJacketMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeDataCable_Jacket",
                    new Color(0.10f, 0.14f, 0.18f, 1f),
                    0.22f,
                    0.48f,
                    Color.black);
            }
            if (_sharedTraceOnlineMat == null)
            {
                _sharedTraceOnlineMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeDataCable_TraceOn",
                    new Color(0.08f, 0.86f, 0.98f, 1f),
                    0.12f,
                    0.82f,
                    new Color(0.06f, 0.72f, 0.96f, 1f));
            }
            if (_sharedTraceOfflineMat == null)
            {
                _sharedTraceOfflineMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeDataCable_TraceOff",
                    new Color(0.14f, 0.25f, 0.31f, 1f),
                    0.18f,
                    0.45f,
                    Color.black);
            }
            if (_sharedTraceTrippedMat == null)
            {
                _sharedTraceTrippedMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeDataCable_TraceTrip",
                    new Color(0.95f, 0.20f, 0.16f, 1f),
                    0.12f,
                    0.70f,
                    new Color(0.68f, 0.10f, 0.08f, 1f));
            }
        }

        private void EnsureArmPool(int requiredCount)
        {
            Transform container = transform.Find("DynamicArms");
            if (container == null)
            {
                GameObject c = new GameObject("DynamicArms");
                c.transform.SetParent(transform, false);
                c.transform.localPosition = Vector3.zero;
                c.transform.localRotation = Quaternion.identity;
                container = c.transform;
            }

            if (_verticalRiserObj == null)
            {
                GameObject riser = new GameObject("VerticalRiser");
                riser.transform.SetParent(container, false);
                riser.transform.localPosition = new Vector3(0f, 0.085f, 0f);

                GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                shaft.name = "RiserShaft";
                shaft.transform.SetParent(riser.transform, false);
                shaft.transform.localScale = new Vector3(0.036f, 0.075f, 0.036f);
                Collider sc = shaft.GetComponent<Collider>();
                if (sc != null) DestroyImmediate(sc);
                Renderer sr = shaft.GetComponent<Renderer>();
                if (sr != null)
                {
                    sr.sharedMaterial = _sharedJacketMat;
                    MaterialVisualHelper.SetShadowCastingOff(sr);
                }

                GameObject glow = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                glow.name = "RiserGlow";
                glow.transform.SetParent(riser.transform, false);
                glow.transform.localScale = new Vector3(0.042f, 0.014f, 0.042f);
                glow.transform.localPosition = new Vector3(0f, 0.025f, 0f);
                Collider gc = glow.GetComponent<Collider>();
                if (gc != null) DestroyImmediate(gc);
                Renderer gr = glow.GetComponent<Renderer>();
                if (gr != null)
                {
                    gr.sharedMaterial = _sharedTraceOfflineMat;
                    MaterialVisualHelper.SetShadowCastingOff(gr);
                }

                riser.SetActive(false);
                _verticalRiserObj = riser;
            }

            for (int i = _armRoots.Count; i < requiredCount; i++)
            {
                GameObject armRoot = new GameObject("MeCableArm_" + i);
                armRoot.transform.SetParent(container, false);

                GameObject tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tube.name = "Tube";
                tube.transform.SetParent(armRoot.transform, false);
                Collider col1 = tube.GetComponent<Collider>();
                if (col1 != null) DestroyImmediate(col1);
                Renderer rend1 = tube.GetComponent<Renderer>();
                if (rend1 != null)
                {
                    rend1.sharedMaterial = _sharedJacketMat;
                    MaterialVisualHelper.SetShadowCastingOff(rend1);
                }

                GameObject trace = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trace.name = "Trace";
                trace.transform.SetParent(armRoot.transform, false);
                Collider col2 = trace.GetComponent<Collider>();
                if (col2 != null) DestroyImmediate(col2);
                Renderer rend2 = trace.GetComponent<Renderer>();
                if (rend2 != null)
                {
                    rend2.sharedMaterial = _sharedTraceOfflineMat;
                    MaterialVisualHelper.SetShadowCastingOff(rend2);
                }

                armRoot.SetActive(false);
                _armRoots.Add(armRoot.transform);
                _armTubes.Add(tube.transform);
                _armTraces.Add(trace.transform);
            }
        }
    }
}
