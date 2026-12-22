using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// 工业万用表手持与线路检测逻辑：
    /// 1. 挂在 UseItemController 注册的 ItemConnection.obj 上，响应 OnSelect / OnUse / OnDeSelect；
    /// 2. 对准甲板电缆、悬空飞线、电缆连接头或任意并网设备按左键，抬起 3D 万用表至眼前并实时读取该子网的发电、负载与储能；
    /// 3. 读数全部渲染在万用表自身的 3D 背光 LCD 屏幕上（遵循 HUD 极简规范，不在 HUD 显示任何数值或状态）。
    /// </summary>
    public class MultimeterBehaviour : MonoBehaviour
    {
        private const int LcdSize = 256;
        private const float MaxMeasureRange = 5.5f;
        private const float MaxKeepInspectDistance = 10.5f;
        private const float WireHitRadius = 0.14f;
        private const float RedrawInterval = 0.15f;

        private static readonly Vector3 InspectLocalPos = new Vector3(0.22f, -0.055f, 0.39f);
        private static readonly Vector3 HiddenLocalPos = new Vector3(0.26f, -0.34f, 0.36f);
        private static readonly Quaternion InspectLocalRot = Quaternion.Euler(4f, -14f, 1.5f);
        private static readonly Quaternion HiddenLocalRot = Quaternion.Euler(32f, -20f, 8f);

        public List<GameObject> handVisuals = new List<GameObject>();
        public List<Renderer> handLcdRenderers = new List<Renderer>();
        public List<Renderer> handLedRenderers = new List<Renderer>();
        public List<Transform> handDialTransforms = new List<Transform>();

        private Network_Player _playerNetwork;
        private bool _isSelected;
        private bool _isInspecting;
        private float _inspectBlend;
        private float _redrawTimer;
        private bool _showingHud;

        private bool _hasMeasuredTarget;
        private PowerEndpoint _measuredEndpoint;
        private string _measuredLabel;

        private Texture2D _lcdTex;
        private Color32[] _lcdPx;
        private Material _lcdMat;
        private Material _ledMat;

        private GameObject _inspectRoot;
        private Renderer _inspectLcdRenderer;
        private Renderer _inspectLedRenderer;
        private Transform _inspectDialTransform;
        private float _dialAngle;

        private void Awake()
        {
            _playerNetwork = GetComponentInParent<Network_Player>();
            EnsureLcdResources();
        }

        private void OnDestroy()
        {
            DestroyInspectVisual();
            if (_lcdMat != null) Destroy(_lcdMat);
            if (_ledMat != null) Destroy(_ledMat);
            if (_lcdTex != null) Destroy(_lcdTex);
        }

        public void OnSelect()
        {
            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            _isSelected = true;
            _isInspecting = false;
            _inspectBlend = 0f;
            _hasMeasuredTarget = false;
            _measuredEndpoint = default(PowerEndpoint);
            _measuredLabel = null;
            _redrawTimer = 0f;

            EnsureLcdResources();
            ApplySharedMaterialsToHandVisuals();
            SetHandVisualsVisible(true);
            RedrawIdleLcd();
        }

        public void OnDeSelect()
        {
            _isSelected = false;
            StopInspecting(true);
            ClearHudPrompt();
        }

        public void OnUse()
        {
            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer)
            {
                return;
            }
            if (CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            Camera cam = _playerNetwork.Camera != null ? _playerNetwork.Camera : Helper.MainCamera;
            if (cam == null)
            {
                return;
            }

            PowerEndpoint target;
            string label;
            if (TryRaycastPowerTarget(cam, out target, out label))
            {
                _measuredEndpoint = target;
                _measuredLabel = label;
                _hasMeasuredTarget = true;
                _isInspecting = true;
                _dialAngle = (_dialAngle < 15f) ? 32f : -28f;
                EnsureInspectVisual(cam);
                RedrawMeasuredLcd();
                _redrawTimer = RedrawInterval;
            }
            else if (_isInspecting)
            {
                StopInspecting(false);
            }
        }

        private void Update()
        {
            if (!_isSelected)
            {
                return;
            }
            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer)
            {
                return;
            }

            if (RaftGameFacade.InMenuScene || CanvasHelper.ActiveMenu != MenuType.None)
            {
                if (_isInspecting)
                {
                    StopInspecting(true);
                }
                ClearHudPrompt();
                return;
            }

            if (_isInspecting && MyInput.GetButtonDown("RMB"))
            {
                StopInspecting(false);
            }

            Camera cam = _playerNetwork.Camera != null ? _playerNetwork.Camera : Helper.MainCamera;

            if (_isInspecting)
            {
                if (!_hasMeasuredTarget || !_measuredEndpoint.IsValid)
                {
                    StopInspecting(false);
                }
                else if (cam != null)
                {
                    float dist = Vector3.Distance(cam.transform.position, _measuredEndpoint.GetWorldCenter());
                    if (dist > MaxKeepInspectDistance)
                    {
                        StopInspecting(false);
                    }
                }
            }

            UpdateInspectPose(cam);

            if (_isInspecting)
            {
                _redrawTimer -= Time.deltaTime;
                if (_redrawTimer <= 0f)
                {
                    RedrawMeasuredLcd();
                    _redrawTimer = RedrawInterval;
                }
            }

            UpdateHudPrompt(cam);
        }

        private void StopInspecting(bool immediate)
        {
            _isInspecting = false;
            _hasMeasuredTarget = false;
            _measuredEndpoint = default(PowerEndpoint);
            _measuredLabel = null;
            _dialAngle = 0f;

            if (immediate)
            {
                _inspectBlend = 0f;
                if (_inspectRoot != null)
                {
                    _inspectRoot.SetActive(false);
                }
                SetHandVisualsVisible(true);
            }

            RedrawIdleLcd();
        }

        private void UpdateInspectPose(Camera cam)
        {
            float targetBlend = _isInspecting ? 1f : 0f;
            _inspectBlend = Mathf.MoveTowards(_inspectBlend, targetBlend, Time.deltaTime * 6.5f);

            if (_inspectBlend <= 0.001f)
            {
                if (_inspectRoot != null && _inspectRoot.activeSelf)
                {
                    _inspectRoot.SetActive(false);
                }
                SetHandVisualsVisible(true);
                return;
            }

            if (cam == null)
            {
                return;
            }

            EnsureInspectVisual(cam);
            if (_inspectRoot != null)
            {
                if (!_inspectRoot.activeSelf)
                {
                    _inspectRoot.SetActive(true);
                }
                SetHandVisualsVisible(false);

                float eased = 1f - (1f - _inspectBlend) * (1f - _inspectBlend);
                _inspectRoot.transform.localPosition = Vector3.Lerp(HiddenLocalPos, InspectLocalPos, eased);
                _inspectRoot.transform.localRotation = Quaternion.Slerp(HiddenLocalRot, InspectLocalRot, eased);

                if (_inspectDialTransform != null)
                {
                    Quaternion targetDial = Quaternion.Euler(0f, 0f, _dialAngle);
                    _inspectDialTransform.localRotation = Quaternion.Slerp(
                        _inspectDialTransform.localRotation, targetDial, Time.deltaTime * 12f);
                }
            }
        }

        private void SetHandVisualsVisible(bool visible)
        {
            for (int i = 0; i < handVisuals.Count; i++)
            {
                if (handVisuals[i] != null && handVisuals[i].activeSelf != visible)
                {
                    handVisuals[i].SetActive(visible);
                }
            }
        }

        private void EnsureInspectVisual(Camera cam)
        {
            if (cam == null)
            {
                return;
            }

            if (_inspectRoot == null)
            {
                _inspectRoot = new GameObject("IR_Multimeter_InspectView");
                _inspectRoot.transform.SetParent(cam.transform, false);
                _inspectRoot.transform.localPosition = HiddenLocalPos;
                _inspectRoot.transform.localRotation = HiddenLocalRot;
                _inspectRoot.transform.localScale = Vector3.one * 0.92f;

                BuildMultimeterBody(
                    _inspectRoot.transform,
                    0,
                    true,
                    out _inspectLcdRenderer,
                    out _inspectLedRenderer,
                    out _inspectDialTransform);

                EnsureLcdResources();
                if (_inspectLcdRenderer != null && _lcdMat != null)
                {
                    _inspectLcdRenderer.sharedMaterial = _lcdMat;
                }
                if (_inspectLedRenderer != null && _ledMat != null)
                {
                    _inspectLedRenderer.sharedMaterial = _ledMat;
                }
            }
            else if (_inspectRoot.transform.parent != cam.transform)
            {
                _inspectRoot.transform.SetParent(cam.transform, false);
            }
        }

        private void DestroyInspectVisual()
        {
            if (_inspectRoot != null)
            {
                Destroy(_inspectRoot);
                _inspectRoot = null;
                _inspectLcdRenderer = null;
                _inspectLedRenderer = null;
                _inspectDialTransform = null;
            }
        }

        private void EnsureLcdResources()
        {
            if (_lcdTex == null)
            {
                _lcdTex = new Texture2D(LcdSize, LcdSize, TextureFormat.RGBA32, false);
                _lcdTex.name = "IR_Multimeter_LCD";
                _lcdTex.filterMode = FilterMode.Point;
                _lcdTex.wrapMode = TextureWrapMode.Clamp;
                _lcdPx = new Color32[LcdSize * LcdSize];
            }

            if (_lcdMat == null)
            {
                Shader shader = Shader.Find("Unlit/Texture");
                if (shader == null)
                {
                    shader = Shader.Find("Standard");
                }
                _lcdMat = new Material(shader);
                _lcdMat.name = "IR_Multimeter_LCD_Mat";
                _lcdMat.mainTexture = _lcdTex;
                if (_lcdMat.HasProperty("_EmissionColor"))
                {
                    _lcdMat.EnableKeyword("_EMISSION");
                    _lcdMat.SetColor("_EmissionColor", Color.white);
                    _lcdMat.SetTexture("_EmissionMap", _lcdTex);
                }
            }

            if (_ledMat == null)
            {
                _ledMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Multimeter_LED_Mat",
                    new Color(0.18f, 0.30f, 0.28f, 1f),
                    0.10f,
                    0.70f,
                    new Color(0.06f, 0.25f, 0.22f, 1f));
            }
        }

        private void ApplySharedMaterialsToHandVisuals()
        {
            for (int i = 0; i < handLcdRenderers.Count; i++)
            {
                if (handLcdRenderers[i] != null && _lcdMat != null)
                {
                    handLcdRenderers[i].sharedMaterial = _lcdMat;
                }
            }
            for (int i = 0; i < handLedRenderers.Count; i++)
            {
                if (handLedRenderers[i] != null && _ledMat != null)
                {
                    handLedRenderers[i].sharedMaterial = _ledMat;
                }
            }
        }

        private void SetLedColor(Color baseCol, Color emissionCol)
        {
            if (_ledMat == null)
            {
                return;
            }
            _ledMat.color = baseCol;
            if (_ledMat.HasProperty("_EmissionColor"))
            {
                _ledMat.EnableKeyword("_EMISSION");
                _ledMat.SetColor("_EmissionColor", emissionCol);
            }
        }

        // =========================================================================
        // 3D 万用表实体外观构建（手持与眼前读数复用同一模型结构）
        // =========================================================================

        internal static GameObject BuildMultimeterBody(
            Transform parent,
            int layer,
            bool disableShadows,
            out Renderer lcdRenderer,
            out Renderer ledRenderer,
            out Transform dialTransform)
        {
            GameObject root = new GameObject("IR_MultimeterBody");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            Material holsterMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Meter_Holster", new Color(0.90f, 0.62f, 0.10f, 1f), 0.08f, 0.36f, Color.black);
            Material bodyMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Meter_Body", new Color(0.14f, 0.17f, 0.20f, 1f), 0.18f, 0.42f, Color.black);
            Material bezelMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Meter_Bezel", new Color(0.08f, 0.10f, 0.12f, 1f), 0.20f, 0.48f, Color.black);
            Material dialMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Meter_Dial", new Color(0.24f, 0.28f, 0.33f, 1f), 0.25f, 0.50f, Color.black);
            Material redMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Meter_Red", new Color(0.84f, 0.16f, 0.16f, 1f), 0.12f, 0.45f, Color.black);
            Material blackMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Meter_Black", new Color(0.10f, 0.11f, 0.13f, 1f), 0.12f, 0.42f, Color.black);
            Material steelMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Meter_Steel", new Color(0.82f, 0.86f, 0.90f, 1f), 0.85f, 0.72f, Color.black);

            // 黄色防摔橡胶护套外壳
            CreatePart("Holster", PrimitiveType.Cube, root.transform,
                new Vector3(0f, 0f, 0.004f), new Vector3(0.118f, 0.188f, 0.036f), Quaternion.identity, holsterMat, disableShadows);
            // 深灰主机壳体（前表面位于 z = -0.017，朝向 -Z 面对玩家）
            CreatePart("CoreBody", PrimitiveType.Cube, root.transform,
                new Vector3(0f, 0f, -0.002f), new Vector3(0.104f, 0.172f, 0.030f), Quaternion.identity, bodyMat, disableShadows);

            // 上半区 LCD 屏幕外框
            CreatePart("LcdBezel", PrimitiveType.Cube, root.transform,
                new Vector3(0f, 0.034f, -0.0175f), new Vector3(0.094f, 0.094f, 0.004f), Quaternion.identity, bezelMat, disableShadows);

            // 3D 背光 LCD 屏幕 Quad（面向 -Z 即朝向玩家摄像机）
            GameObject lcdObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            lcdObj.name = "LcdScreen";
            lcdObj.transform.SetParent(root.transform, false);
            lcdObj.transform.localPosition = new Vector3(0f, 0.034f, -0.0202f);
            lcdObj.transform.localRotation = Quaternion.identity;
            lcdObj.transform.localScale = new Vector3(0.088f, 0.088f, 1f);
            Collider lcdCol = lcdObj.GetComponent<Collider>();
            if (lcdCol != null) DestroyImmediate(lcdCol);
            lcdRenderer = lcdObj.GetComponent<MeshRenderer>();
            if (lcdRenderer != null && disableShadows)
            {
                lcdRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lcdRenderer.receiveShadows = false;
            }

            // 顶部状态指示灯 LED
            GameObject ledObj = CreatePart("StatusLed", PrimitiveType.Cube, root.transform,
                new Vector3(0.038f, 0.082f, -0.0175f), new Vector3(0.014f, 0.006f, 0.004f), Quaternion.identity, bezelMat, disableShadows);
            ledRenderer = ledObj.GetComponent<MeshRenderer>();

            // 三枚功能键
            CreatePart("BtnHold", PrimitiveType.Cube, root.transform,
                new Vector3(-0.028f, -0.020f, -0.0185f), new Vector3(0.020f, 0.009f, 0.005f), Quaternion.identity, holsterMat, disableShadows);
            CreatePart("BtnRange", PrimitiveType.Cube, root.transform,
                new Vector3(0f, -0.020f, -0.0185f), new Vector3(0.020f, 0.009f, 0.005f), Quaternion.identity, dialMat, disableShadows);
            CreatePart("BtnMode", PrimitiveType.Cube, root.transform,
                new Vector3(0.028f, -0.020f, -0.0185f), new Vector3(0.020f, 0.009f, 0.005f), Quaternion.identity, dialMat, disableShadows);

            // 中央量程旋钮
            GameObject dialPivot = new GameObject("RotaryDial");
            dialPivot.transform.SetParent(root.transform, false);
            dialPivot.transform.localPosition = new Vector3(0f, -0.050f, -0.018f);
            dialPivot.transform.localRotation = Quaternion.identity;
            CreatePart("DialBase", PrimitiveType.Cylinder, dialPivot.transform,
                Vector3.zero, new Vector3(0.036f, 0.004f, 0.036f), Quaternion.Euler(90f, 0f, 0f), dialMat, disableShadows);
            CreatePart("DialPointer", PrimitiveType.Cube, dialPivot.transform,
                new Vector3(0f, 0.003f, -0.004f), new Vector3(0.007f, 0.028f, 0.006f), Quaternion.identity, holsterMat, disableShadows);
            dialTransform = dialPivot.transform;

            // 底部香蕉插孔（黑 COM / 红 V·W）
            CreatePart("JackCom", PrimitiveType.Cylinder, root.transform,
                new Vector3(-0.024f, -0.076f, -0.0175f), new Vector3(0.013f, 0.003f, 0.013f), Quaternion.Euler(90f, 0f, 0f), blackMat, disableShadows);
            CreatePart("JackPos", PrimitiveType.Cylinder, root.transform,
                new Vector3(0.024f, -0.076f, -0.0175f), new Vector3(0.013f, 0.003f, 0.013f), Quaternion.Euler(90f, 0f, 0f), redMat, disableShadows);

            // 两侧收纳式红/黑表笔探针
            CreatePart("ProbeRedHandle", PrimitiveType.Cylinder, root.transform,
                new Vector3(0.064f, 0.015f, 0.002f), new Vector3(0.011f, 0.042f, 0.011f), Quaternion.identity, redMat, disableShadows);
            CreatePart("ProbeRedTip", PrimitiveType.Cylinder, root.transform,
                new Vector3(0.064f, 0.072f, 0.002f), new Vector3(0.0035f, 0.018f, 0.0035f), Quaternion.identity, steelMat, disableShadows);

            CreatePart("ProbeBlackHandle", PrimitiveType.Cylinder, root.transform,
                new Vector3(-0.064f, 0.015f, 0.002f), new Vector3(0.011f, 0.042f, 0.011f), Quaternion.identity, blackMat, disableShadows);
            CreatePart("ProbeBlackTip", PrimitiveType.Cylinder, root.transform,
                new Vector3(-0.064f, 0.072f, 0.002f), new Vector3(0.0035f, 0.018f, 0.0035f), Quaternion.identity, steelMat, disableShadows);

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            return root;
        }

        private static GameObject CreatePart(
            string name,
            PrimitiveType primitive,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Quaternion localRot,
            Material mat,
            bool disableShadows)
        {
            GameObject part = GameObject.CreatePrimitive(primitive);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = localRot;
            part.transform.localScale = localScale;
            Collider col = part.GetComponent<Collider>();
            if (col != null) DestroyImmediate(col);
            Renderer rend = part.GetComponent<Renderer>();
            if (rend != null)
            {
                if (mat != null) rend.sharedMaterial = mat;
                if (disableShadows)
                {
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rend.receiveShadows = false;
                }
            }
            return part;
        }

        // =========================================================================
        // 3D 背光 LCD 屏幕渲染（复用 RadarTerminalMfdPresenter 5x7 + 12x12 CJK 点阵引擎）
        // =========================================================================

        private void RedrawIdleLcd()
        {
            EnsureLcdResources();
            if (_lcdTex == null || _lcdPx == null) return;

            Color32 bg = new Color32(8, 22, 26, 255);
            Color32 border = new Color32(24, 72, 82, 255);
            Color32 hdrBg = new Color32(14, 48, 60, 255);
            Color32 cyan = new Color32(82, 232, 255, 255);
            Color32 dim = new Color32(70, 140, 155, 255);

            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 0, 0, LcdSize, LcdSize, border);
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 3, 3, LcdSize - 6, LcdSize - 6, bg);
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 6, 222, LcdSize - 12, 26, hdrBg);

            RadarTerminalMfdPresenter.DrawText(
                _lcdPx, LcdSize, LcdSize, 12, 229, LocalizationStore.T("meter.title"), cyan, 1);

            RadarTerminalMfdPresenter.DrawTextCentered(
                _lcdPx, LcdSize, LcdSize, LcdSize / 2, 134, "--- W", dim, 3);

            RadarTerminalMfdPresenter.DrawTextCentered(
                _lcdPx, LcdSize, LcdSize, LcdSize / 2, 86, LocalizationStore.T("meter.idle"), cyan, 1);

            _lcdTex.SetPixels32(_lcdPx);
            _lcdTex.Apply(false);

            SetLedColor(new Color(0.14f, 0.36f, 0.40f, 1f), new Color(0.08f, 0.30f, 0.34f, 1f));
        }

        private void RedrawMeasuredLcd()
        {
            EnsureLcdResources();
            if (_lcdTex == null || _lcdPx == null) return;

            PowerGridNetworkState state = _hasMeasuredTarget
                ? PowerGridManager.GetNetworkState(_measuredEndpoint)
                : null;

            // 若对准未并网的独立工业原型电机，仍读取其单机发电功率
            bool isStandaloneGen = false;
            if (state == null && _hasMeasuredTarget && _measuredEndpoint.Kind == PowerEndpointKind.PrototypeGenerator)
            {
                float ratedMaxW;
                float outW = PowerRatings.GetGeneratorOutputW(_measuredEndpoint, out ratedMaxW);
                state = new PowerGridNetworkState();
                state.HasAnyGenerator = true;
                state.GenerationW = outW;
                state.ActiveGeneratorCount = outW > 0.01f ? 1 : 0;
                isStandaloneGen = true;
            }

            Color32 bg = new Color32(7, 20, 25, 255);
            Color32 cardBg = new Color32(11, 30, 38, 255);
            Color32 hdrBg = new Color32(16, 52, 74, 255);
            Color32 border = new Color32(28, 78, 96, 255);
            Color32 cyan = new Color32(82, 232, 255, 255);
            Color32 green = new Color32(74, 255, 152, 255);
            Color32 amber = new Color32(255, 198, 64, 255);
            Color32 red = new Color32(255, 72, 62, 255);
            Color32 dim = new Color32(105, 150, 165, 255);
            Color32 barBg = new Color32(16, 36, 44, 255);

            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 0, 0, LcdSize, LcdSize, border);
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 3, 3, LcdSize - 6, LcdSize - 6, bg);
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 6, 222, LcdSize - 12, 26, hdrBg);

            RadarTerminalMfdPresenter.DrawText(
                _lcdPx, LcdSize, LcdSize, 12, 229, LocalizationStore.T("meter.title"), cyan, 1);

            string statusText;
            Color32 statusCol;
            if (state == null)
            {
                statusText = LocalizationStore.T("meter.no_grid");
                statusCol = dim;
                SetLedColor(new Color(0.28f, 0.30f, 0.32f, 1f), Color.black);
            }
            else if (state.IsTripped)
            {
                bool flash = Mathf.Sin(Time.time * 12f) > 0f;
                statusText = LocalizationStore.T("meter.status.trip");
                statusCol = flash ? red : amber;
                SetLedColor(
                    new Color(0.95f, 0.14f, 0.10f, 1f),
                    flash ? new Color(1.0f, 0.15f, 0.08f, 1f) * 2.2f : new Color(0.20f, 0.02f, 0.01f, 1f));
            }
            else if (state.GenerationW <= 0.01f && state.StorageDischargeW <= 0.01f && state.TotalStoredWh <= 0.01f)
            {
                statusText = LocalizationStore.T("meter.status.off");
                statusCol = dim;
                SetLedColor(new Color(0.24f, 0.28f, 0.30f, 1f), Color.black);
            }
            else if (state.LoadRatio >= 0.80f)
            {
                statusText = LocalizationStore.T("meter.status.high");
                statusCol = amber;
                SetLedColor(new Color(0.98f, 0.72f, 0.14f, 1f), new Color(0.95f, 0.65f, 0.10f, 1f) * 1.6f);
            }
            else
            {
                statusText = LocalizationStore.T("meter.status.ok");
                statusCol = green;
                SetLedColor(new Color(0.16f, 0.94f, 0.56f, 1f), new Color(0.14f, 0.90f, 0.52f, 1f) * 1.5f);
            }

            RadarTerminalMfdPresenter.DrawTextRight(
                _lcdPx, LcdSize, LcdSize, LcdSize - 12, 229, statusText, statusCol, 1);

            float genW = state != null ? state.GenerationW : 0f;
            float loadW = state != null ? (state.IsTripped ? state.DemandW : state.ConsumedW) : 0f;
            float loadRatio = state != null ? state.LoadRatio : 0f;
            float loadPct = Mathf.Clamp(loadRatio * 100f, 0f, 999f);

            // 发电功率大号卡片
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, 174, LcdSize - 16, 42, cardBg);
            string genLine = LocalizationStore.T("meter.gen", genW);
            genLine = RadarTerminalMfdPresenter.TruncateTextToWidth(genLine, LcdSize - 28, 2);
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 183, genLine, genW > 0.01f ? green : dim, 2);

            // 负载功率大号卡片（跳闸时显示超载需求功率）
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, 126, LcdSize - 16, 42, cardBg);
            string loadKey = (state != null && state.IsTripped) ? "meter.demand" : "meter.load";
            string loadLine = LocalizationStore.T(loadKey, loadW);
            loadLine = RadarTerminalMfdPresenter.TruncateTextToWidth(loadLine, LcdSize - 28, 2);
            Color32 loadCol = (state != null && state.IsTripped)
                ? red
                : (loadRatio >= 0.80f ? amber : cyan);
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 135, loadLine, loadCol, 2);

            // 负载率与节点计数 + 16 段负载进度条
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, 86, LcdSize - 16, 34, cardBg);
            string ratioStr = LocalizationStore.T("meter.ratio", loadPct);
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 105, ratioStr, loadCol, 1);

            if (state != null)
            {
                string nodesStr = LocalizationStore.T(
                    "meter.nodes",
                    state.ActiveGeneratorCount,
                    state.ActiveConsumerCount,
                    state.TotalConsumerCount);
                RadarTerminalMfdPresenter.DrawTextRight(_lcdPx, LcdSize, LcdSize, LcdSize - 14, 105, nodesStr, dim, 1);
            }

            const int segCount = 16;
            int barX = 14;
            int barY = 91;
            int barW = LcdSize - 28;
            int segGap = 2;
            int segW = (barW - (segCount - 1) * segGap) / segCount;
            int litSegs = (state != null && state.IsTripped)
                ? segCount
                : Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(loadRatio) * segCount), 0, segCount);
            for (int s = 0; s < segCount; s++)
            {
                Color32 segCol = barBg;
                if (s < litSegs)
                {
                    if (state != null && state.IsTripped)
                    {
                        segCol = red;
                    }
                    else if (s >= 13)
                    {
                        segCol = red;
                    }
                    else if (s >= 10)
                    {
                        segCol = amber;
                    }
                    else
                    {
                        segCol = green;
                    }
                }
                RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, barX + s * (segW + segGap), barY, segW, 9, segCol);
            }

            // 储能状态卡片
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, 46, LcdSize - 16, 34, cardBg);
            if (state != null && state.TotalCapacityWh > 0.01f)
            {
                float batRatio = Mathf.Clamp01(state.TotalStoredWh / state.TotalCapacityWh);
                string batPct = LocalizationStore.T("meter.bat", batRatio * 100f);
                RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 64, batPct, cyan, 1);

                string batFlow;
                Color32 batFlowCol;
                if (state.StorageChargeW > 0.5f)
                {
                    batFlow = LocalizationStore.T("meter.bat_chg", state.StorageChargeW);
                    batFlowCol = green;
                }
                else if (state.StorageDischargeW > 0.5f)
                {
                    batFlow = LocalizationStore.T("meter.bat_dis", state.StorageDischargeW);
                    batFlowCol = amber;
                }
                else
                {
                    batFlow = LocalizationStore.T("meter.bat_idle");
                    batFlowCol = dim;
                }
                RadarTerminalMfdPresenter.DrawTextRight(_lcdPx, LcdSize, LcdSize, LcdSize - 14, 64, batFlow, batFlowCol, 1);

                RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 14, 51, LcdSize - 28, 7, barBg);
                int fillW = Mathf.RoundToInt((LcdSize - 28) * batRatio);
                if (fillW > 0)
                {
                    RadarTerminalMfdPresenter.FillRect(
                        _lcdPx, LcdSize, LcdSize, 14, 51, fillW, 7, batRatio < 0.20f ? amber : green);
                }
            }
            else
            {
                string batNone = isStandaloneGen
                    ? LocalizationStore.T("meter.no_grid")
                    : LocalizationStore.T("meter.bat_none");
                RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 57, batNone, dim, 1);
            }

            // 底部测点标识
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, 8, LcdSize - 16, 32, cardBg);
            string targetText = LocalizationStore.T(
                "meter.target_prefix",
                string.IsNullOrEmpty(_measuredLabel) ? LocalizationStore.T("meter.target_cable") : _measuredLabel);
            targetText = RadarTerminalMfdPresenter.TruncateTextToWidth(targetText, LcdSize - 28, 1);
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 18, targetText, dim, 1);

            _lcdTex.SetPixels32(_lcdPx);
            _lcdTex.Apply(false);
        }

        // =========================================================================
        // 射线检测：支持甲板电缆、悬空飞线、电缆连接头与全部工业供电设备
        // =========================================================================

        private static bool TryRaycastPowerTarget(Camera cam, out PowerEndpoint endpoint, out string label)
        {
            endpoint = default(PowerEndpoint);
            label = null;
            if (cam == null)
            {
                return false;
            }

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            int mask = LayerMasks.MASK_RaycastInteractable.value | LayerMasks.MASK_Block.value | (1 << 0);
            RaycastHit[] hits = Physics.RaycastAll(ray, MaxMeasureRange, mask, QueryTriggerInteraction.Collide);

            PowerEndpoint best = default(PowerEndpoint);
            string bestLabel = null;
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || hits[i].distance >= bestDist)
                {
                    continue;
                }

                DeckCableNode cable = col.GetComponentInParent<DeckCableNode>();
                if (cable != null && cable.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromCableNode(cable);
                    bestLabel = LocalizationStore.T("meter.target_cable");
                    found = true;
                    continue;
                }

                Battery bat = col.GetComponent<Battery>();
                if (bat == null)
                {
                    bat = col.GetComponentInParent<Battery>();
                }
                if (bat != null)
                {
                    PowerEndpoint batEp = PowerEndpoint.FromBattery(bat);
                    if (PowerGridManager.GetNetworkState(batEp) != null || PowerGridManager.HasAnyWire(batEp))
                    {
                        bestDist = hits[i].distance;
                        best = batEp;
                        bestLabel = GetEndpointTargetLabel(batEp);
                        found = true;
                        continue;
                    }
                }

                PrototypeGeneratorAnimator gen = col.GetComponentInParent<PrototypeGeneratorAnimator>();
                if (gen != null)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromGenerator(gen);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                BatteryBankNode bank = col.GetComponentInParent<BatteryBankNode>();
                if (bank != null && bank.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromBatteryBank(bank);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                IndustrialLampNode lamp = col.GetComponentInParent<IndustrialLampNode>();
                if (lamp != null && lamp.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromIndustrialLamp(lamp);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                ElectricEngineNode engine = col.GetComponentInParent<ElectricEngineNode>();
                if (engine != null && engine.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromElectricEngine(engine);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                ToolChargingStationNode station = col.GetComponentInParent<ToolChargingStationNode>();
                if (station != null && station.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromToolChargingStation(station);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                IndustrialProcessorNode proc = col.GetComponentInParent<IndustrialProcessorNode>();
                if (proc != null && proc.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromProcessor(proc);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                PhasedArrayRadarNode radar = col.GetComponentInParent<PhasedArrayRadarNode>();
                if (radar != null && radar.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromPhasedArrayRadar(radar);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                CationCannonNode cannon = col.GetComponentInParent<CationCannonNode>();
                if (cannon != null && cannon.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromCationCannon(cannon);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                RadarTerminalNode term = col.GetComponentInParent<RadarTerminalNode>();
                if (term != null && term.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromRadarTerminal(term);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                SmallSprinklerNode sprinkler = col.GetComponentInParent<SmallSprinklerNode>();
                if (sprinkler != null && sprinkler.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromSmallSprinkler(sprinkler);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                InductionCookerNode cooker = col.GetComponentInParent<InductionCookerNode>();
                if (cooker != null && cooker.IsPlaced && cooker.IsInstalled)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromInductionCooker(cooker);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                }
            }

            // 同步检测所有悬空连接线（PowerWireVisual 贝塞尔曲线精确命中）
            List<PowerWireLink> links = PowerGridManager.GetLinksSnapshot();
            for (int i = 0; i < links.Count; i++)
            {
                PowerWireLink link = links[i];
                if (link == null || link.Visual == null)
                {
                    continue;
                }

                float wireDist;
                if (link.Visual.TryHitRay(ray, MaxMeasureRange, WireHitRadius, out wireDist) && wireDist < bestDist)
                {
                    PowerEndpoint wireEp = link.EndpointA.IsValid ? link.EndpointA : link.EndpointB;
                    if (wireEp.IsValid)
                    {
                        bestDist = wireDist;
                        best = wireEp;
                        bestLabel = LocalizationStore.T("meter.target_wire");
                        found = true;
                    }
                }
            }

            if (found)
            {
                endpoint = best;
                label = bestLabel;
                return true;
            }
            return false;
        }

        private void UpdateHudPrompt(Camera cam)
        {
            if (cam == null)
            {
                ClearHudPrompt();
                return;
            }

            PowerEndpoint aimed;
            string aimedLabel;
            bool hasAimed = TryRaycastPowerTarget(cam, out aimed, out aimedLabel);

            if (hasAimed && _isInspecting)
            {
                RaftGameFacade.ShowPlainPrompt(LocalizationStore.T("hud.tool.multimeter.prompt_measure_or_release"));
                _showingHud = true;
            }
            else if (hasAimed)
            {
                RaftGameFacade.ShowPlainPrompt(LocalizationStore.T("hud.tool.multimeter.prompt_measure"));
                _showingHud = true;
            }
            else if (_isInspecting)
            {
                RaftGameFacade.ShowPlainPrompt(LocalizationStore.T("hud.tool.multimeter.prompt_release"));
                _showingHud = true;
            }
            else
            {
                ClearHudPrompt();
            }
        }

        private static string GetEndpointTargetLabel(PowerEndpoint ep)
        {
            switch (ep.Kind)
            {
                case PowerEndpointKind.DeckCable:
                    return LocalizationStore.T("meter.target_cable");
                case PowerEndpointKind.PrototypeGenerator:
                    return LocalizationStore.T("item.generator.name");
                case PowerEndpointKind.BatteryBank:
                    return LocalizationStore.T("item.battery_bank.name");
                case PowerEndpointKind.IndustrialLamp:
                    return LocalizationStore.T("item.industrial_lamp.name");
                case PowerEndpointKind.ElectricEngine:
                    return LocalizationStore.T("item.electric_engine.name");
                case PowerEndpointKind.ToolChargingStation:
                    return LocalizationStore.T("item.tool_charging_station.name");
                case PowerEndpointKind.Processor:
                    return ep.Processor != null ? ep.Processor.MachineDisplayName : LocalizationStore.T("hud.common.machine_default");
                case PowerEndpointKind.PhasedArrayRadar:
                    return LocalizationStore.T("item.phased_array_radar.name");
                case PowerEndpointKind.CationCannon:
                    return LocalizationStore.T("item.cation_cannon.name");
                case PowerEndpointKind.RadarTerminal:
                    return LocalizationStore.T("item.radar_terminal.name");
                case PowerEndpointKind.SmallSprinkler:
                    return LocalizationStore.T("item.small_sprinkler.name");
                case PowerEndpointKind.InductionCooker:
                    return LocalizationStore.T("item.induction_cooker.name");
                case PowerEndpointKind.Battery:
                {
                    if (ep.Battery != null)
                    {
                        float ratedW;
                        bool demanding;
                        string machineName;
                        PowerRatings.EvaluateConsumer(ep.Battery, out ratedW, out demanding, out machineName);
                        if (!string.IsNullOrEmpty(machineName))
                        {
                            return machineName;
                        }
                    }
                    return LocalizationStore.T("item.cable_connector.name");
                }
                default:
                    return LocalizationStore.T("meter.target_cable");
            }
        }

        private void ClearHudPrompt()
        {
            if (_showingHud)
            {
                RaftGameFacade.HideHud();
                _showingHud = false;
            }
        }
    }
}
