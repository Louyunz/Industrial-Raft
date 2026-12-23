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
    /// 1. 挂在 UseItemController 注册的 ItemConnection.obj 上，复用原版 MetalDetector 手部挂点与 Index_32_MetalDetector 动画；
    /// 2. 始终持握在玩家手中；对准甲板电缆、悬空飞线、电缆连接头或任意并网设备按左键，触发 ItemHit 手臂前伸并将手中万用表平滑举至玩家面前实时读数；
    /// 3. 读数全部渲染在万用表自身的 3D 背光 LCD 屏幕上（遵循 HUD 极简规范，不在 HUD 显示任何数值或状态）。
    /// </summary>
    public class MultimeterBehaviour : MonoBehaviour
    {
        private const int LcdSize = 256;
        private const float MaxMeasureRange = 5.5f;
        private const float MaxKeepInspectDistance = 10.5f;
        private const float WireHitRadius = 0.14f;
        private const float RedrawInterval = 0.15f;

        private static readonly Vector3 InspectCameraOffset = new Vector3(0f, -0.088f, 0.34f);

        public List<GameObject> handVisuals = new List<GameObject>();
        public List<Transform> handModelHolders = new List<Transform>();
        public List<Renderer> handLcdRenderers = new List<Renderer>();
        public List<Renderer> handLedRenderers = new List<Renderer>();
        public List<Transform> handDialTransforms = new List<Transform>();

        private readonly List<Vector3> _holderIdleLocalPos = new List<Vector3>();
        private readonly List<Quaternion> _holderIdleLocalRot = new List<Quaternion>();
        private bool _idlePosesCaptured;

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
        private float _dialAngle;

        private void Awake()
        {
            _playerNetwork = GetComponentInParent<Network_Player>();
            CaptureIdleHolderPoses();
            EnsureLcdResources();
        }

        private void OnDestroy()
        {
            SetItemHitAnimation(false);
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
            CaptureIdleHolderPoses();
            _isSelected = true;
            _isInspecting = false;
            _inspectBlend = 0f;
            _hasMeasuredTarget = false;
            _measuredEndpoint = default(PowerEndpoint);
            _measuredLabel = null;
            _redrawTimer = 0f;
            _dialAngle = 0f;

            SetItemHitAnimation(false);
            RestoreIdleHolderPoses();
            EnsureLcdResources();
            ApplySharedMaterialsToHandVisuals();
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
                SetItemHitAnimation(true);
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

            float targetBlend = _isInspecting ? 1f : 0f;
            _inspectBlend = Mathf.MoveTowards(_inspectBlend, targetBlend, Time.deltaTime * 6.5f);
            UpdateHandDialRotation();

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

        private void LateUpdate()
        {
            if (!_isSelected)
            {
                return;
            }
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer)
            {
                return;
            }

            CaptureIdleHolderPoses();
            RestoreIdleHolderPoses();

            if (_inspectBlend <= 0.001f)
            {
                return;
            }

            Camera viewCam = _playerNetwork.HandCamera != null
                ? _playerNetwork.HandCamera
                : (_playerNetwork.Camera != null ? _playerNetwork.Camera : Helper.MainCamera);
            if (viewCam == null)
            {
                return;
            }

            float eased = 1f - (1f - _inspectBlend) * (1f - _inspectBlend);
            Vector3 targetWorldPos = viewCam.transform.TransformPoint(InspectCameraOffset);
            Quaternion targetWorldRot = viewCam.transform.rotation;

            for (int i = 0; i < handModelHolders.Count; i++)
            {
                Transform holder = handModelHolders[i];
                if (holder == null || !holder.gameObject.activeInHierarchy)
                {
                    continue;
                }
                // 仅对第一人称 HandCamera 可见的手持模型执行正对视线微调，第三人称模型完全交由原版动画驱动
                if ((viewCam.cullingMask & (1 << holder.gameObject.layer)) == 0)
                {
                    continue;
                }
                holder.position = Vector3.Lerp(holder.position, targetWorldPos, eased);
                holder.rotation = Quaternion.Slerp(holder.rotation, targetWorldRot, eased);
            }
        }

        private void StopInspecting(bool immediate)
        {
            _isInspecting = false;
            _hasMeasuredTarget = false;
            _measuredEndpoint = default(PowerEndpoint);
            _measuredLabel = null;
            _dialAngle = 0f;
            SetItemHitAnimation(false);

            if (immediate)
            {
                _inspectBlend = 0f;
                RestoreIdleHolderPoses();
            }

            RedrawIdleLcd();
        }

        private void SetItemHitAnimation(bool active)
        {
            if (_playerNetwork != null && _playerNetwork.IsLocalPlayer && _playerNetwork.Animator != null && _playerNetwork.Animator.anim != null)
            {
                _playerNetwork.Animator.anim.SetBool("ItemHit", active);
            }
        }

        private void CaptureIdleHolderPoses()
        {
            if (_idlePosesCaptured && _holderIdleLocalPos.Count == handModelHolders.Count)
            {
                return;
            }
            _holderIdleLocalPos.Clear();
            _holderIdleLocalRot.Clear();
            for (int i = 0; i < handModelHolders.Count; i++)
            {
                Transform holder = handModelHolders[i];
                if (holder != null)
                {
                    _holderIdleLocalPos.Add(holder.localPosition);
                    _holderIdleLocalRot.Add(holder.localRotation);
                }
                else
                {
                    _holderIdleLocalPos.Add(Vector3.zero);
                    _holderIdleLocalRot.Add(Quaternion.identity);
                }
            }
            _idlePosesCaptured = true;
        }

        private void RestoreIdleHolderPoses()
        {
            int count = Mathf.Min(handModelHolders.Count, _holderIdleLocalPos.Count);
            for (int i = 0; i < count; i++)
            {
                Transform holder = handModelHolders[i];
                if (holder != null)
                {
                    holder.localPosition = _holderIdleLocalPos[i];
                    holder.localRotation = _holderIdleLocalRot[i];
                }
            }
        }

        private void UpdateHandDialRotation()
        {
            Quaternion targetDial = Quaternion.Euler(0f, 0f, _dialAngle);
            for (int i = 0; i < handDialTransforms.Count; i++)
            {
                Transform dial = handDialTransforms[i];
                if (dial != null)
                {
                    dial.localRotation = Quaternion.Slerp(dial.localRotation, targetDial, Time.deltaTime * 12f);
                }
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
        // 3D 万用表实体外观构建（Blender 导出 multimeter.obj + 烘焙 Contact AO）
        // =========================================================================

        private static Dictionary<string, Material> _cachedBodyMaterials;
        private static Material _cachedFallbackMat;

        private static void EnsureBodyMaterials()
        {
            if (_cachedBodyMaterials != null && _cachedFallbackMat != null)
            {
                return;
            }

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.multimeter_ao.png",
                "IR_Multimeter_ContactAO_Overlay",
                0.72f);

            Material matHolster = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Meter_Holster", new Color(0.92f, 0.62f, 0.08f, 1f), 0.06f, 0.36f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 3401, 1.30f),
                aoOverlay);
            Material matBody = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Meter_Body", new Color(0.14f, 0.17f, 0.21f, 1f), 0.14f, 0.42f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 3407, 1.25f),
                aoOverlay);
            Material matBezel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Meter_Bezel", new Color(0.08f, 0.10f, 0.12f, 1f), 0.18f, 0.48f, Color.black),
                aoOverlay);
            Material matDial = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Meter_Dial", new Color(0.24f, 0.28f, 0.33f, 1f), 0.22f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 3413, 1.20f),
                aoOverlay);
            Material matBtnAccent = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Meter_BtnAccent", new Color(0.92f, 0.52f, 0.10f, 1f), 0.08f, 0.42f, Color.black),
                aoOverlay);
            Material matBtnDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Meter_BtnDark", new Color(0.22f, 0.25f, 0.30f, 1f), 0.10f, 0.40f, Color.black),
                aoOverlay);
            Material matRed = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Meter_Red", new Color(0.84f, 0.15f, 0.14f, 1f), 0.10f, 0.45f, Color.black),
                aoOverlay);
            Material matBlack = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Meter_Black", new Color(0.10f, 0.11f, 0.13f, 1f), 0.10f, 0.42f, Color.black),
                aoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Meter_Steel", new Color(0.82f, 0.86f, 0.90f, 1f), 0.86f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.12f, 3433, 1.40f),
                aoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Meter_Brass", new Color(0.86f, 0.68f, 0.28f, 1f), 0.85f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 3449, 1.30f),
                aoOverlay);

            Material matLcdStatic = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Meter_LcdStatic", new Color(0.06f, 0.16f, 0.18f, 1f), 0.05f, 0.25f, Color.black);
            Material matLedStatic = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Meter_LedStatic", new Color(0.18f, 0.30f, 0.28f, 1f), 0.10f, 0.70f, new Color(0.06f, 0.25f, 0.22f, 1f));

            _cachedBodyMaterials = new Dictionary<string, Material>(System.StringComparer.OrdinalIgnoreCase);
            _cachedBodyMaterials["Mat_HolsterYellow"] = matHolster;
            _cachedBodyMaterials["Mat_DarkBody"] = matBody;
            _cachedBodyMaterials["Mat_BezelDark"] = matBezel;
            _cachedBodyMaterials["Mat_LcdScreen"] = matLcdStatic;
            _cachedBodyMaterials["Mat_StatusLed"] = matLedStatic;
            _cachedBodyMaterials["Mat_BtnAccent"] = matBtnAccent;
            _cachedBodyMaterials["Mat_BtnDark"] = matBtnDark;
            _cachedBodyMaterials["Mat_DialDark"] = matDial;
            _cachedBodyMaterials["Mat_DialPointer"] = matHolster;
            _cachedBodyMaterials["Mat_RedProbe"] = matRed;
            _cachedBodyMaterials["Mat_BlackProbe"] = matBlack;
            _cachedBodyMaterials["Mat_Steel"] = matSteel;
            _cachedBodyMaterials["Mat_Brass"] = matBrass;
            _cachedFallbackMat = matBody;
        }

        internal static GameObject BuildMultimeterBody(
            Transform parent,
            int layer,
            bool disableShadows,
            out Renderer lcdRenderer,
            out Renderer ledRenderer,
            out Transform dialTransform)
        {
            EnsureBodyMaterials();

            GameObject root = new GameObject("IR_MultimeterBody");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.multimeter.obj",
                root.transform,
                _cachedBodyMaterials,
                _cachedFallbackMat,
                true);

            // 隐藏静态 LCD 占位网格，避免与实时 256x256 背光 LCD Quad 发生 Z-fighting
            Transform staticLcd = root.transform.Find("Meter_LcdScreen");
            if (staticLcd != null)
            {
                staticLcd.gameObject.SetActive(false);
            }

            // 绑定顶部状态指示灯 LED 渲染器
            ledRenderer = null;
            Transform ledTr = root.transform.Find("Meter_StatusLed");
            if (ledTr != null)
            {
                ledRenderer = ledTr.GetComponent<Renderer>();
            }

            // 将量程旋钮与指针重挂到旋转轴心 (0, -0.050, -0.0205) 下，实现档位动态旋转
            Vector3 dialCenter = new Vector3(0f, -0.050f, -0.0205f);
            GameObject dialPivot = new GameObject("DialPivot");
            dialPivot.transform.SetParent(root.transform, false);
            dialPivot.transform.localPosition = dialCenter;
            dialPivot.transform.localRotation = Quaternion.identity;
            dialPivot.transform.localScale = Vector3.one;

            Transform dialKnob = root.transform.Find("Meter_DialKnob");
            if (dialKnob != null)
            {
                dialKnob.SetParent(dialPivot.transform, false);
                dialKnob.localPosition = -dialCenter;
            }
            Transform dialPointer = root.transform.Find("Meter_DialPointer");
            if (dialPointer != null)
            {
                dialPointer.SetParent(dialPivot.transform, false);
                dialPointer.localPosition = -dialCenter;
            }
            dialTransform = dialPivot.transform;

            // 3D 实时背光 LCD 屏幕 Quad（面向 -Z 朝向玩家摄像机）
            GameObject lcdObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            lcdObj.name = "LcdScreen";
            lcdObj.transform.SetParent(root.transform, false);
            lcdObj.transform.localPosition = new Vector3(0f, 0.038f, -0.0198f);
            lcdObj.transform.localRotation = Quaternion.identity;
            lcdObj.transform.localScale = new Vector3(0.086f, 0.086f, 1f);
            Collider lcdCol = lcdObj.GetComponent<Collider>();
            if (lcdCol != null) DestroyImmediate(lcdCol);
            lcdRenderer = lcdObj.GetComponent<MeshRenderer>();

            if (disableShadows)
            {
                Renderer[] allRends = root.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < allRends.Length; i++)
                {
                    if (allRends[i] != null)
                    {
                        allRends[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        allRends[i].receiveShadows = false;
                    }
                }
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            return root;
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

        private struct DeviceInspectSnapshot
        {
            public string Title;
            public string StateText;
            public Color32 StateColor;
            public Color LedBaseColor;
            public Color LedEmissionColor;
            public string ModeLine;
            public string PowerText;
            public Color32 PowerColor;
            public string DetailLeft;
            public string DetailRight;
            public bool HasProgressBar;
            public float ProgressRatio;
            public Color32 ProgressColor;
        }

        private void RedrawMeasuredLcd()
        {
            EnsureLcdResources();
            if (_lcdTex == null || _lcdPx == null) return;

            PowerGridNetworkState state = _hasMeasuredTarget
                ? PowerGridManager.GetNetworkState(_measuredEndpoint)
                : null;

            // 若对准未并网的独立发电机，仍读取其单机发电功率
            bool isStandaloneGen = false;
            if (state == null && _hasMeasuredTarget && PowerRatings.IsGeneratorEndpoint(_measuredEndpoint))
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

            string gridStatusText;
            Color32 gridStatusCol;
            Color gridLedBase;
            Color gridLedEmit;
            ResolveGridStatus(state, green, amber, red, dim, out gridStatusText, out gridStatusCol, out gridLedBase, out gridLedEmit);

            DeviceInspectSnapshot devSnap = default(DeviceInspectSnapshot);
            bool hasDeviceSnap = _hasMeasuredTarget && TryBuildDeviceSnapshot(
                _measuredEndpoint, state, cyan, green, amber, red, dim, out devSnap);

            if (hasDeviceSnap)
            {
                DrawDeviceInspectionLayout(
                    devSnap, state, isStandaloneGen,
                    gridStatusText, gridStatusCol,
                    cardBg, cyan, green, amber, red, dim, barBg);
                SetLedColor(devSnap.LedBaseColor, devSnap.LedEmissionColor);
                _lcdTex.SetPixels32(_lcdPx);
                _lcdTex.Apply(false);
                return;
            }

            SetLedColor(gridLedBase, gridLedEmit);

            RadarTerminalMfdPresenter.DrawText(
                _lcdPx, LcdSize, LcdSize, 12, 229, LocalizationStore.T("meter.title"), cyan, 1);

            RadarTerminalMfdPresenter.DrawTextRight(
                _lcdPx, LcdSize, LcdSize, LcdSize - 12, 229, gridStatusText, gridStatusCol, 1);

            float genW = state != null ? state.GenerationW : 0f;
            float loadW = state != null ? (state.IsTripped ? state.DemandW : state.ConsumedW) : 0f;
            bool isBatteryDischarging = state != null && state.IsBatteryDischarging;
            bool hasGeneration = state != null && state.HasGeneration;
            float loadRatio = state != null ? state.LoadRatio : 0f;
            float supplyRatio = state != null ? state.SupplyCapacityRatio : 0f;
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
                : (isBatteryDischarging
                    ? (supplyRatio >= 0.80f ? red : amber)
                    : (loadRatio >= 0.80f ? amber : cyan));
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 135, loadLine, loadCol, 2);

            // 负载率与节点计数 + 16 段负载进度条
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, 86, LcdSize - 16, 34, cardBg);
            string ratioStr = (isBatteryDischarging && !hasGeneration)
                ? LocalizationStore.T("meter.ratio_no_gen")
                : LocalizationStore.T("meter.ratio", loadPct);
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

            DrawLoadSegments(state, loadRatio, isBatteryDischarging, 14, 91, LcdSize - 28, 9, green, amber, red, barBg);

            // 储能状态卡片
            DrawGridStorageCard(state, isStandaloneGen, 46, 34, cardBg, cyan, green, amber, dim, barBg);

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

        private void DrawDeviceInspectionLayout(
            DeviceInspectSnapshot dev,
            PowerGridNetworkState state,
            bool isStandaloneGen,
            string gridStatusText,
            Color32 gridStatusCol,
            Color32 cardBg,
            Color32 cyan,
            Color32 green,
            Color32 amber,
            Color32 red,
            Color32 dim,
            Color32 barBg)
        {
            // 顶部标题栏：左 = 设备名称，右 = 本机实时工作状态
            string title = RadarTerminalMfdPresenter.TruncateTextToWidth(dev.Title, 142, 1);
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 12, 229, title, cyan, 1);
            RadarTerminalMfdPresenter.DrawTextRight(_lcdPx, LcdSize, LcdSize, LcdSize - 12, 229, dev.StateText, dev.StateColor, 1);

            // 卡片 1：本机模式/挡位、实时功率与核心指标进度条 (y=152..216, h=64)
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, 152, LcdSize - 16, 64, cardBg);
            string modeLine = RadarTerminalMfdPresenter.TruncateTextToWidth(dev.ModeLine ?? string.Empty, 150, 1);
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 198, modeLine, cyan, 1);
            if (!string.IsNullOrEmpty(dev.PowerText))
            {
                RadarTerminalMfdPresenter.DrawTextRight(_lcdPx, LcdSize, LcdSize, LcdSize - 14, 198, dev.PowerText, dev.PowerColor, 1);
            }

            if (!string.IsNullOrEmpty(dev.DetailLeft))
            {
                string leftText = RadarTerminalMfdPresenter.TruncateTextToWidth(dev.DetailLeft, 134, 1);
                RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 176, leftText, dim, 1);
            }
            if (!string.IsNullOrEmpty(dev.DetailRight))
            {
                string rightText = RadarTerminalMfdPresenter.TruncateTextToWidth(dev.DetailRight, 112, 1);
                RadarTerminalMfdPresenter.DrawTextRight(_lcdPx, LcdSize, LcdSize, LcdSize - 14, 176, rightText, dim, 1);
            }

            if (dev.HasProgressBar)
            {
                int barW = LcdSize - 28;
                RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 14, 159, barW, 8, barBg);
                int fillW = Mathf.RoundToInt(barW * Mathf.Clamp01(dev.ProgressRatio));
                if (fillW > 0)
                {
                    RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 14, 159, fillW, 8, dev.ProgressColor);
                }
            }

            // 卡片 2：所属子网工况摘要 (y=80..146, h=66)
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, 80, LcdSize - 16, 66, cardBg);
            string gridHeader = LocalizationStore.T("meter.grid_prefix", gridStatusText);
            gridHeader = RadarTerminalMfdPresenter.TruncateTextToWidth(gridHeader, 134, 1);
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 128, gridHeader, gridStatusCol, 1);

            if (state != null)
            {
                string nodesStr = LocalizationStore.T(
                    "meter.nodes",
                    state.ActiveGeneratorCount,
                    state.ActiveConsumerCount,
                    state.TotalConsumerCount);
                RadarTerminalMfdPresenter.DrawTextRight(_lcdPx, LcdSize, LcdSize, LcdSize - 14, 128, nodesStr, dim, 1);
            }

            float genW = state != null ? state.GenerationW : 0f;
            float loadW = state != null ? (state.IsTripped ? state.DemandW : state.ConsumedW) : 0f;
            bool isBatteryDischarging = state != null && state.IsBatteryDischarging;
            float loadRatio = state != null ? state.LoadRatio : 0f;
            float supplyRatio = state != null ? state.SupplyCapacityRatio : 0f;
            Color32 loadCol = (state != null && state.IsTripped)
                ? red
                : (isBatteryDischarging
                    ? (supplyRatio >= 0.80f ? red : amber)
                    : (loadRatio >= 0.80f ? amber : cyan));

            string genShort = LocalizationStore.T("meter.gen_short", genW);
            string loadShort = LocalizationStore.T(
                (state != null && state.IsTripped) ? "meter.demand_short" : "meter.load_short",
                loadW);
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 108, genShort, genW > 0.01f ? green : dim, 1);
            RadarTerminalMfdPresenter.DrawTextRight(_lcdPx, LcdSize, LcdSize, LcdSize - 14, 108, loadShort, loadCol, 1);

            DrawLoadSegments(state, loadRatio, isBatteryDischarging, 14, 87, LcdSize - 28, 8, green, amber, red, barBg);

            // 卡片 3：子网储能总览 (y=40..74, h=34)
            DrawGridStorageCard(state, isStandaloneGen, 40, 34, cardBg, cyan, green, amber, dim, barBg);

            // 底部测点标识 (y=8..34, h=26)
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, 8, LcdSize - 16, 26, cardBg);
            string targetText = LocalizationStore.T("meter.target_prefix", dev.Title);
            targetText = RadarTerminalMfdPresenter.TruncateTextToWidth(targetText, LcdSize - 28, 1);
            RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, 15, targetText, dim, 1);
        }

        private void DrawLoadSegments(
            PowerGridNetworkState state,
            float loadRatio,
            bool isBatteryDischarging,
            int barX,
            int barY,
            int barW,
            int barH,
            Color32 green,
            Color32 amber,
            Color32 red,
            Color32 barBg)
        {
            const int segCount = 16;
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
                    else if (isBatteryDischarging)
                    {
                        segCol = (s >= 13 || (state != null && state.SupplyCapacityRatio >= 0.80f)) ? red : amber;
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
                RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, barX + s * (segW + segGap), barY, segW, barH, segCol);
            }
        }

        private void DrawGridStorageCard(
            PowerGridNetworkState state,
            bool isStandaloneGen,
            int cardY,
            int cardH,
            Color32 cardBg,
            Color32 cyan,
            Color32 green,
            Color32 amber,
            Color32 dim,
            Color32 barBg)
        {
            RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 8, cardY, LcdSize - 16, cardH, cardBg);
            if (state != null && state.TotalCapacityWh > 0.01f)
            {
                float batRatio = Mathf.Clamp01(state.TotalStoredWh / state.TotalCapacityWh);
                string batPct = LocalizationStore.T("meter.bat", batRatio * 100f);
                RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, cardY + 18, batPct, cyan, 1);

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
                RadarTerminalMfdPresenter.DrawTextRight(_lcdPx, LcdSize, LcdSize, LcdSize - 14, cardY + 18, batFlow, batFlowCol, 1);

                RadarTerminalMfdPresenter.FillRect(_lcdPx, LcdSize, LcdSize, 14, cardY + 5, LcdSize - 28, 7, barBg);
                int fillW = Mathf.RoundToInt((LcdSize - 28) * batRatio);
                if (fillW > 0)
                {
                    RadarTerminalMfdPresenter.FillRect(
                        _lcdPx, LcdSize, LcdSize, 14, cardY + 5, fillW, 7, batRatio < 0.20f ? amber : green);
                }
            }
            else
            {
                string batNone = isStandaloneGen
                    ? LocalizationStore.T("meter.no_grid")
                    : LocalizationStore.T("meter.bat_none");
                RadarTerminalMfdPresenter.DrawText(_lcdPx, LcdSize, LcdSize, 14, cardY + 11, batNone, dim, 1);
            }
        }

        private static void ResolveGridStatus(
            PowerGridNetworkState state,
            Color32 green,
            Color32 amber,
            Color32 red,
            Color32 dim,
            out string statusText,
            out Color32 statusCol,
            out Color ledBase,
            out Color ledEmit)
        {
            if (state == null)
            {
                statusText = LocalizationStore.T("meter.no_grid");
                statusCol = dim;
                ledBase = new Color(0.28f, 0.30f, 0.32f, 1f);
                ledEmit = Color.black;
            }
            else if (state.IsTripped)
            {
                bool flash = Mathf.Sin(Time.time * 12f) > 0f;
                statusText = LocalizationStore.T("meter.status.trip");
                statusCol = flash ? red : amber;
                ledBase = new Color(0.95f, 0.14f, 0.10f, 1f);
                ledEmit = flash ? new Color(1.0f, 0.15f, 0.08f, 1f) * 2.2f : new Color(0.20f, 0.02f, 0.01f, 1f);
            }
            else if (state.GenerationW <= 0.01f && state.StorageDischargeW <= 0.01f && state.TotalStoredWh <= 0.01f)
            {
                statusText = LocalizationStore.T("meter.status.off");
                statusCol = dim;
                ledBase = new Color(0.24f, 0.28f, 0.30f, 1f);
                ledEmit = Color.black;
            }
            else if (state.IsBatteryDischarging)
            {
                bool nearTrip = state.SupplyCapacityRatio >= 0.80f;
                statusText = !state.HasGeneration
                    ? LocalizationStore.T("meter.status.battery_only")
                    : LocalizationStore.T("meter.status.deficit");
                statusCol = nearTrip ? red : amber;
                ledBase = nearTrip ? new Color(0.95f, 0.24f, 0.12f, 1f) : new Color(0.98f, 0.72f, 0.14f, 1f);
                ledEmit = nearTrip ? new Color(1.0f, 0.22f, 0.10f, 1f) * 1.8f : new Color(0.95f, 0.65f, 0.10f, 1f) * 1.6f;
            }
            else if (state.LoadRatio >= 0.80f)
            {
                statusText = LocalizationStore.T("meter.status.high");
                statusCol = amber;
                ledBase = new Color(0.98f, 0.72f, 0.14f, 1f);
                ledEmit = new Color(0.95f, 0.65f, 0.10f, 1f) * 1.6f;
            }
            else
            {
                statusText = LocalizationStore.T("meter.status.ok");
                statusCol = green;
                ledBase = new Color(0.16f, 0.94f, 0.56f, 1f);
                ledEmit = new Color(0.14f, 0.90f, 0.52f, 1f) * 1.5f;
            }
        }

        private static string FormatStorageMode(BatteryBankMode mode)
        {
            switch (mode)
            {
                case BatteryBankMode.ChargeOnly:
                    return LocalizationStore.T("meter.mode.charge_only");
                case BatteryBankMode.DischargeOnly:
                    return LocalizationStore.T("meter.mode.discharge_only");
                default:
                    return LocalizationStore.T("meter.mode.auto");
            }
        }

        private static void SetLedForState(bool tripped, bool active, bool warning, out Color ledBase, out Color ledEmit)
        {
            if (tripped)
            {
                bool flash = Mathf.Sin(Time.time * 12f) > 0f;
                ledBase = new Color(0.95f, 0.14f, 0.10f, 1f);
                ledEmit = flash ? new Color(1.0f, 0.15f, 0.08f, 1f) * 2.2f : new Color(0.20f, 0.02f, 0.01f, 1f);
            }
            else if (warning)
            {
                ledBase = new Color(0.98f, 0.72f, 0.14f, 1f);
                ledEmit = new Color(0.95f, 0.65f, 0.10f, 1f) * 1.6f;
            }
            else if (active)
            {
                ledBase = new Color(0.16f, 0.94f, 0.56f, 1f);
                ledEmit = new Color(0.14f, 0.90f, 0.52f, 1f) * 1.5f;
            }
            else
            {
                ledBase = new Color(0.24f, 0.28f, 0.30f, 1f);
                ledEmit = Color.black;
            }
        }

        private static bool TryBuildDeviceSnapshot(
            PowerEndpoint ep,
            PowerGridNetworkState gridState,
            Color32 cyan,
            Color32 green,
            Color32 amber,
            Color32 red,
            Color32 dim,
            out DeviceInspectSnapshot snap)
        {
            snap = default(DeviceInspectSnapshot);
            bool gridTripped = gridState != null && gridState.IsTripped;

            if (ep.Kind == PowerEndpointKind.CapacitorBank && ep.CapacitorBank != null)
            {
                CapacitorBankNode c = ep.CapacitorBank;
                bool tripped = c.IsGridTripped || gridTripped;
                bool charging = c.LastChargeW > 0.5f;
                bool discharging = c.LastDischargeW > 0.5f;
                snap.Title = LocalizationStore.T("item.capacitor_bank.name");
                snap.ModeLine = LocalizationStore.T("meter.mode_prefix", FormatStorageMode(c.Mode));
                snap.DetailLeft = LocalizationStore.T("meter.dev.soc", c.ChargeRatio * 100f);
                snap.DetailRight = LocalizationStore.T("meter.dev.wh", c.StoredWh, c.capacityWh);
                snap.HasProgressBar = true;
                snap.ProgressRatio = c.ChargeRatio;
                snap.ProgressColor = c.ChargeRatio < 0.25f ? amber : cyan;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else if (charging)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.charging");
                    snap.StateColor = green;
                    snap.PowerText = LocalizationStore.T("meter.power_chg", c.LastChargeW);
                    snap.PowerColor = green;
                }
                else if (discharging)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.discharging");
                    snap.StateColor = amber;
                    snap.PowerText = LocalizationStore.T("meter.power_dis", c.LastDischargeW);
                    snap.PowerColor = amber;
                }
                else if (c.ChargeRatio >= 0.999f)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.full");
                    snap.StateColor = cyan;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = dim;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }

                SetLedForState(tripped, charging || discharging || c.ChargeRatio >= 0.999f, discharging, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.BatteryBank && ep.BatteryBank != null)
            {
                BatteryBankNode b = ep.BatteryBank;
                bool tripped = b.IsGridTripped || gridTripped;
                bool charging = b.LastChargeW > 0.5f;
                bool discharging = b.LastDischargeW > 0.5f;
                snap.Title = LocalizationStore.T("item.battery_bank.name");
                snap.ModeLine = LocalizationStore.T("meter.mode_prefix", FormatStorageMode(b.Mode));
                snap.DetailLeft = LocalizationStore.T("meter.dev.soc", b.ChargeRatio * 100f);
                snap.DetailRight = LocalizationStore.T("meter.dev.wh", b.StoredWh, b.capacityWh);
                snap.HasProgressBar = true;
                snap.ProgressRatio = b.ChargeRatio;
                snap.ProgressColor = b.ChargeRatio < 0.20f ? amber : green;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else if (charging)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.charging");
                    snap.StateColor = green;
                    snap.PowerText = LocalizationStore.T("meter.power_chg", b.LastChargeW);
                    snap.PowerColor = green;
                }
                else if (discharging)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.discharging");
                    snap.StateColor = amber;
                    snap.PowerText = LocalizationStore.T("meter.power_dis", b.LastDischargeW);
                    snap.PowerColor = amber;
                }
                else if (b.ChargeRatio >= 0.999f)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.full");
                    snap.StateColor = cyan;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = dim;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }

                SetLedForState(tripped, charging || discharging || b.ChargeRatio >= 0.999f, discharging, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.PrototypeGenerator && ep.Generator != null)
            {
                PrototypeGeneratorAnimator g = ep.Generator;
                bool tripped = g.IsGridTripped || gridTripped;
                float fuelRatio = g.maxFuelSeconds > 0.01f ? Mathf.Clamp01(g.FuelSeconds / g.maxFuelSeconds) : 0f;
                snap.Title = LocalizationStore.T("item.generator.name");
                snap.ModeLine = LocalizationStore.T("meter.gear_prefix", g.SpeedGear);
                snap.DetailLeft = LocalizationStore.T("meter.dev.fuel", g.FuelSeconds);
                snap.DetailRight = LocalizationStore.T("meter.dev.rated", g.RatedOutputW);
                snap.HasProgressBar = true;
                snap.ProgressRatio = fuelRatio;
                snap.ProgressColor = fuelRatio < 0.20f ? amber : green;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else if (g.IsRunning)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.running");
                    snap.StateColor = green;
                    snap.PowerText = LocalizationStore.T("meter.power_chg", g.CurrentOutputW);
                    snap.PowerColor = green;
                }
                else if (!g.HasFuel)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_fuel");
                    snap.StateColor = amber;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = dim;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }

                SetLedForState(tripped, g.IsRunning, !g.HasFuel, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.IndustrialWindTurbine && ep.WindTurbine != null)
            {
                WindTurbineNode wt = ep.WindTurbine;
                bool tripped = wt.IsGridTripped || gridTripped;
                float maxW = wt.RatedMaxOutputW;
                float availW = wt.CurrentAvailableOutputW;
                float outRatio = maxW > 0.01f ? Mathf.Clamp01(availW / maxW) : 0f;
                snap.Title = LocalizationStore.T("item.wind_turbine.name");
                snap.ModeLine = LocalizationStore.T("meter.dev.rated", maxW);
                snap.DetailLeft = LocalizationStore.T("meter.gen_short", availW);
                snap.DetailRight = LocalizationStore.T("meter.ratio", outRatio * 100f);
                snap.HasProgressBar = true;
                snap.ProgressRatio = outRatio;
                snap.ProgressColor = green;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else if (wt.IsEnabled && availW > 0.01f)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.running");
                    snap.StateColor = green;
                    snap.PowerText = LocalizationStore.T("meter.power_chg", wt.CurrentOutputW > 0.01f ? wt.CurrentOutputW : availW);
                    snap.PowerColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.status.off");
                    snap.StateColor = dim;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }

                SetLedForState(tripped, wt.IsEnabled && availW > 0.01f, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.SolarPanel && ep.SolarPanel != null)
            {
                SolarPanelNode sp = ep.SolarPanel;
                bool tripped = sp.IsGridTripped || gridTripped;
                float peakW = sp.PeakOutputW;
                float availW = sp.CurrentAvailableOutputW;
                float dayFactor = sp.CurrentDaylightFactor;
                snap.Title = LocalizationStore.T("item.solar_panel.name");
                snap.ModeLine = LocalizationStore.T("meter.dev.rated", peakW);
                snap.DetailLeft = LocalizationStore.T("meter.gen_short", availW);
                snap.DetailRight = LocalizationStore.T("meter.ratio", dayFactor * 100f);
                snap.HasProgressBar = true;
                snap.ProgressRatio = dayFactor;
                snap.ProgressColor = dayFactor < 0.25f ? amber : cyan;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else if (!sp.IsEnabled)
                {
                    snap.StateText = LocalizationStore.T("meter.status.off");
                    snap.StateColor = dim;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else if (availW > 0.01f)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.running");
                    snap.StateColor = green;
                    snap.PowerText = LocalizationStore.T("meter.power_chg", sp.CurrentOutputW > 0.01f ? sp.CurrentOutputW : availW);
                    snap.PowerColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = dim;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }

                SetLedForState(tripped, sp.IsEnabled && availW > 0.01f, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.BiofuelTurbine && ep.BiofuelTurbine != null)
            {
                BiofuelTurbineNode bt = ep.BiofuelTurbine;
                bool tripped = bt.IsGridTripped || gridTripped;
                float fuelRatio = bt.FuelRatio;
                snap.Title = LocalizationStore.T("item.biofuel_turbine.name");
                snap.ModeLine = LocalizationStore.T("meter.gear_prefix", bt.SpeedGear);
                snap.DetailLeft = LocalizationStore.T("meter.dev.fuel", bt.FuelUnits);
                snap.DetailRight = LocalizationStore.T("meter.dev.rated", bt.RatedOutputW);
                snap.HasProgressBar = true;
                snap.ProgressRatio = fuelRatio;
                snap.ProgressColor = fuelRatio < 0.20f ? amber : green;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else if (bt.IsRunning)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.running");
                    snap.StateColor = green;
                    snap.PowerText = LocalizationStore.T("meter.power_chg", bt.CurrentOutputW > 0.01f ? bt.CurrentOutputW : bt.RatedOutputW);
                    snap.PowerColor = green;
                }
                else if (!bt.HasFuel)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_fuel");
                    snap.StateColor = amber;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = dim;
                    snap.PowerText = LocalizationStore.T("meter.power_w", 0f);
                    snap.PowerColor = dim;
                }

                SetLedForState(tripped, bt.IsRunning, !bt.HasFuel, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.Processor && ep.Processor != null)
            {
                IndustrialProcessorNode p = ep.Processor;
                MachineTelemetry t = p.GetTelemetry();
                bool tripped = t.IsTripped || p.IsGridTripped || gridTripped;
                bool warning = false;
                bool active = false;

                snap.Title = !string.IsNullOrEmpty(p.MachineDisplayName)
                    ? p.MachineDisplayName
                    : LocalizationStore.T("hud.common.machine_default");
                snap.ModeLine = LocalizationStore.T("meter.mode_prefix", string.IsNullOrEmpty(t.OperatingModeName) ? "-" : t.OperatingModeName);
                snap.PowerText = LocalizationStore.T("meter.power_w", t.CurrentPowerW);
                snap.PowerColor = t.CurrentPowerW > 0.5f ? cyan : dim;
                snap.DetailLeft = LocalizationStore.T("meter.dev.progress", p.ProgressRatio * 100f);
                snap.DetailRight = p.RequiresFluid
                    ? LocalizationStore.T("meter.dev.fluid", p.FluidFillRatio * 100f)
                    : LocalizationStore.T("meter.dev.rated", t.RatedPowerW);
                snap.HasProgressBar = true;
                snap.ProgressRatio = p.ProgressRatio;
                snap.ProgressColor = p.IsActivelyProcessing ? green : cyan;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (t.IsEStopEngaged)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.estop");
                    snap.StateColor = red;
                    warning = true;
                }
                else if (!t.IsBreakerClosed)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.breaker_open");
                    snap.StateColor = amber;
                    warning = true;
                }
                else if (t.IsManualPaused)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.paused");
                    snap.StateColor = amber;
                    warning = true;
                }
                else if (!p.IsGridPowered)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }
                else if (p.RequiresFluid && !p.HasFluidForNextBatch)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_water");
                    snap.StateColor = amber;
                    warning = true;
                }
                else if (p.IsActivelyProcessing)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.processing");
                    snap.StateColor = green;
                    active = true;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = cyan;
                }

                SetLedForState(tripped || t.IsEStopEngaged, active, warning, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.CationCannon && ep.CationCannon != null)
            {
                CationCannonNode cc = ep.CationCannon;
                bool tripped = cc.IsGridTripped || gridTripped;
                bool active = cc.IsSwitchOn && cc.IsPowered && !tripped;
                float drawW = active ? cc.EffectiveDemandPowerW : 0f;
                bool lowWater = cc.RequiresFreshWater && !cc.HasFreshWaterForShot;

                snap.Title = LocalizationStore.T("item.cation_cannon.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(cc.IsSwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.DetailLeft = LocalizationStore.T("meter.dev.charge", cc.CapacitorCharge * 100f);
                snap.DetailRight = LocalizationStore.T("meter.dev.freshwater", cc.FreshWaterFillRatio * 100f);
                snap.HasProgressBar = true;
                snap.ProgressRatio = cc.CapacitorCharge;
                snap.ProgressColor = cc.IsReadyToFire ? green : cyan;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!cc.IsSwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (!cc.IsPowered)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }
                else if (lowWater)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_water");
                    snap.StateColor = amber;
                }
                else if (cc.IsReadyToFire)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.ready");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.charging");
                    snap.StateColor = cyan;
                }

                SetLedForState(tripped, active && !lowWater, lowWater, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.ElectricEngine && ep.ElectricEngine != null)
            {
                ElectricEngineNode eng = ep.ElectricEngine;
                bool tripped = eng.IsGridTripped || gridTripped;
                float drawW = eng.IsRunning ? ElectricEngineNode.RatedPowerW : 0f;

                snap.Title = LocalizationStore.T("item.electric_engine.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.dir_prefix",
                    LocalizationStore.T(eng.IsForward ? "meter.dir.forward" : "meter.dir.reverse"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.DetailLeft = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(eng.IsSwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.DetailRight = string.Empty;
                snap.HasProgressBar = false;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!eng.IsSwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (eng.IsRunning)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.running");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }

                SetLedForState(tripped, eng.IsRunning, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.ToolChargingStation && ep.ToolChargingStation != null)
            {
                ToolChargingStationNode st = ep.ToolChargingStation;
                float drawW = st.IsActivelyCharging ? ToolChargingStationNode.RatedPowerW : 0f;

                snap.Title = LocalizationStore.T("item.tool_charging_station.name");
                snap.ModeLine = LocalizationStore.T("meter.mode_prefix", LocalizationStore.T("meter.mode.auto"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.DetailLeft = st.HasDockedTool
                    ? LocalizationStore.T("meter.dev.slot_pct", st.DockedChargePercent)
                    : LocalizationStore.T("meter.dev.state.empty");
                snap.DetailRight = string.Empty;
                snap.HasProgressBar = st.HasDockedTool;
                snap.ProgressRatio = st.HasDockedTool ? st.DockedChargeRatio : 0f;
                snap.ProgressColor = st.IsDockedToolFull ? cyan : green;

                if (gridTripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!st.HasDockedTool)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.empty");
                    snap.StateColor = dim;
                }
                else if (st.IsDockedToolFull)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.full");
                    snap.StateColor = cyan;
                }
                else if (st.IsActivelyCharging)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.charging");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }

                SetLedForState(gridTripped, st.IsActivelyCharging || st.IsDockedToolFull, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.IndustrialLamp && ep.IndustrialLamp != null)
            {
                IndustrialLampNode lamp = ep.IndustrialLamp;
                bool tripped = lamp.IsGridTripped || gridTripped;
                float drawW = lamp.IsLit ? IndustrialLampNode.RatedPowerW : 0f;

                snap.Title = LocalizationStore.T("item.industrial_lamp.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(lamp.IsSwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.HasProgressBar = false;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!lamp.IsSwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (lamp.IsLit)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.lit");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }

                SetLedForState(tripped, lamp.IsLit, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.PhasedArrayRadar && ep.PhasedArrayRadar != null)
            {
                PhasedArrayRadarNode r = ep.PhasedArrayRadar;
                bool tripped = r.IsGridTripped || gridTripped;
                float drawW = r.IsRunning ? PhasedArrayRadarNode.RatedPowerW : 0f;

                snap.Title = LocalizationStore.T("item.phased_array_radar.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(r.IsSwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.HasProgressBar = false;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!r.IsSwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (r.IsRunning)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.scanning");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }

                SetLedForState(tripped, r.IsRunning, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.RadarTerminal && ep.RadarTerminal != null)
            {
                RadarTerminalNode rt = ep.RadarTerminal;
                bool tripped = rt.IsGridTripped || gridTripped;
                float drawW = rt.IsRunning ? RadarTerminalNode.RatedPowerW : 0f;

                snap.Title = LocalizationStore.T("item.radar_terminal.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(rt.IsSwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.DetailLeft = LocalizationStore.T(rt.IsWeaponsArmed ? "meter.weapon.armed" : "meter.weapon.safe");
                snap.DetailRight = LocalizationStore.T(rt.IsDataLinkActive ? "meter.link.ok" : "meter.link.off");
                snap.HasProgressBar = false;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!rt.IsSwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (rt.IsRunning)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.running");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }

                SetLedForState(tripped, rt.IsRunning, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.SmallSprinkler && ep.SmallSprinkler != null)
            {
                SmallSprinklerNode sp = ep.SmallSprinkler;
                bool tripped = sp.IsGridTripped || gridTripped;
                bool active = sp.IsSwitchOn && sp.IsPowered && !tripped;
                float drawW = active ? sp.EffectiveDemandPowerW : 0f;
                bool spraying = active && drawW > SmallSprinklerNode.StandbyPowerW + 1f;

                snap.Title = LocalizationStore.T("item.small_sprinkler.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(sp.IsSwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.HasProgressBar = false;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!sp.IsSwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (!sp.IsPowered)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }
                else if (spraying)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.spraying");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = cyan;
                }

                SetLedForState(tripped, active, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.InductionCooker && ep.InductionCooker != null)
            {
                InductionCookerNode ck = ep.InductionCooker;
                bool tripped = ck.IsGridTripped || gridTripped;
                bool powered = ck.IsPowered && !tripped;
                float drawW = powered ? ck.EffectiveDemandPowerW : 0f;

                snap.Title = LocalizationStore.T("item.induction_cooker.name");
                snap.ModeLine = LocalizationStore.T("meter.mode_prefix", LocalizationStore.T("meter.mode.auto"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.HasProgressBar = false;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!ck.IsPowered)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }
                else if (ck.IsActivelyHeating)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.heating");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = cyan;
                }

                SetLedForState(tripped, powered, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.EjectionSeat && ep.EjectionSeat != null)
            {
                EjectionSeatNode seat = ep.EjectionSeat;
                bool tripped = seat.IsGridTripped || gridTripped;
                bool powered = seat.IsGridPowered && !tripped;
                float drawW = (powered && seat.SwitchOn) ? seat.CurrentPowerDemandW : 0f;

                snap.Title = LocalizationStore.T("item.ejection_seat.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(seat.SwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.DetailLeft = LocalizationStore.T("meter.dev.charge", seat.ChargeFraction * 100f);
                snap.HasProgressBar = true;
                snap.ProgressRatio = Mathf.Clamp01(seat.ChargeFraction);
                snap.ProgressColor = seat.ChargeFraction >= 0.999f ? green : cyan;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!seat.SwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (!seat.IsGridPowered)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }
                else if (seat.ChargeFraction >= 0.999f)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.ready");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.charging");
                    snap.StateColor = amber;
                }

                SetLedForState(tripped, powered && seat.SwitchOn, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.GeneEditor && ep.GeneEditor != null)
            {
                GeneEditorNode editor = ep.GeneEditor;
                bool tripped = editor.IsGridTripped || gridTripped;
                bool powered = editor.IsGridPowered && !tripped;
                float drawW = (powered && editor.SwitchOn) ? editor.CurrentPowerDemandW : 0f;

                snap.Title = LocalizationStore.T("item.gene_editor.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(editor.SwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.HasProgressBar = editor.IsWorking;
                snap.ProgressRatio = Mathf.Clamp01(editor.JobProgress);
                snap.ProgressColor = green;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!editor.SwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (!editor.IsGridPowered)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }
                else if (editor.IsWorking)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.running");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = cyan;
                }

                SetLedForState(tripped, powered && editor.SwitchOn, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.Supercomputer && ep.Supercomputer != null)
            {
                SupercomputerNode comp = ep.Supercomputer;
                bool tripped = comp.IsGridTripped || gridTripped;
                bool powered = comp.IsGridPowered && !tripped;
                float drawW = (powered && comp.IsSwitchOn) ? comp.EffectiveDemandPowerW : 0f;

                snap.Title = LocalizationStore.T("item.supercomputer.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(comp.IsSwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.HasProgressBar = comp.HasActiveResearch;
                snap.ProgressRatio = Mathf.Clamp01(comp.ActiveProgress01);
                snap.ProgressColor = green;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!comp.IsSwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (!comp.IsGridPowered)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }
                else if (comp.HasActiveResearch)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.running");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = cyan;
                }

                SetLedForState(tripped, powered && comp.IsSwitchOn, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            if (ep.Kind == PowerEndpointKind.IndustrialDesalinator && ep.IndustrialDesalinator != null)
            {
                IndustrialDesalinatorNode desal = ep.IndustrialDesalinator;
                bool tripped = desal.IsGridTripped || gridTripped;
                bool active = desal.IsSwitchOn && desal.IsPowered && !tripped;
                float drawW = active ? desal.EffectiveDemandPowerW : 0f;

                snap.Title = LocalizationStore.T("item.industrial_desalinator.name");
                snap.ModeLine = LocalizationStore.T(
                    "meter.switch_prefix",
                    LocalizationStore.T(desal.IsSwitchOn ? "meter.mode.on" : "meter.mode.off"));
                snap.PowerText = LocalizationStore.T("meter.power_w", drawW);
                snap.PowerColor = drawW > 0.5f ? cyan : dim;
                snap.HasProgressBar = true;
                snap.ProgressRatio = Mathf.Clamp01(desal.FreshWaterFillRatio);
                snap.ProgressColor = desal.FreshWaterFillRatio >= 0.99f ? green : cyan;

                if (tripped)
                {
                    snap.StateText = LocalizationStore.T("meter.status.trip");
                    snap.StateColor = red;
                }
                else if (!desal.IsSwitchOn)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.off");
                    snap.StateColor = dim;
                }
                else if (!desal.IsPowered)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.no_power");
                    snap.StateColor = dim;
                }
                else if (desal.IsProducing)
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.running");
                    snap.StateColor = green;
                }
                else
                {
                    snap.StateText = LocalizationStore.T("meter.dev.state.standby");
                    snap.StateColor = cyan;
                }

                SetLedForState(tripped, active, false, out snap.LedBaseColor, out snap.LedEmissionColor);
                return true;
            }

            return false;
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

                WindTurbineNode wt = col.GetComponentInParent<WindTurbineNode>();
                if (wt != null && wt.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromWindTurbine(wt);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                SolarPanelNode sp = col.GetComponentInParent<SolarPanelNode>();
                if (sp != null && sp.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromSolarPanel(sp);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                BiofuelTurbineNode bt = col.GetComponentInParent<BiofuelTurbineNode>();
                if (bt != null && bt.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromBiofuelTurbine(bt);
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

                CapacitorBankNode cap = col.GetComponentInParent<CapacitorBankNode>();
                if (cap != null && cap.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromCapacitorBank(cap);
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
                    continue;
                }

                EjectionSeatNode ejectionSeat = col.GetComponentInParent<EjectionSeatNode>();
                if (ejectionSeat != null && ejectionSeat.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromEjectionSeat(ejectionSeat);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                GeneEditorNode geneEditor = col.GetComponentInParent<GeneEditorNode>();
                if (geneEditor != null && geneEditor.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromGeneEditor(geneEditor);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                SupercomputerNode supercomp = col.GetComponentInParent<SupercomputerNode>();
                if (supercomp != null && supercomp.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromSupercomputer(supercomp);
                    bestLabel = GetEndpointTargetLabel(best);
                    found = true;
                    continue;
                }

                IndustrialDesalinatorNode desal = col.GetComponentInParent<IndustrialDesalinatorNode>();
                if (desal != null && desal.IsPlaced)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromIndustrialDesalinator(desal);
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
                case PowerEndpointKind.CapacitorBank:
                    return LocalizationStore.T("item.capacitor_bank.name");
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
                case PowerEndpointKind.EjectionSeat:
                    return LocalizationStore.T("item.ejection_seat.name");
                case PowerEndpointKind.GeneEditor:
                    return LocalizationStore.T("item.gene_editor.name");
                case PowerEndpointKind.Supercomputer:
                    return LocalizationStore.T("item.supercomputer.name");
                case PowerEndpointKind.IndustrialDesalinator:
                    return LocalizationStore.T("item.industrial_desalinator.name");
                case PowerEndpointKind.IndustrialWindTurbine:
                    return LocalizationStore.T("item.wind_turbine.name");
                case PowerEndpointKind.SolarPanel:
                    return LocalizationStore.T("item.solar_panel.name");
                case PowerEndpointKind.BiofuelTurbine:
                    return LocalizationStore.T("item.biofuel_turbine.name");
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
