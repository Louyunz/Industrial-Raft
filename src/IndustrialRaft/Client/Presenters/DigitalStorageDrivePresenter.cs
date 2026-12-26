using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.DigitalStorage;
using IndustrialRaft.Systems.DigitalStorage;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 数字存储主机（MEDRV）客户端表现层：
    /// - 驱动 6 个盘位磁带外观（BayCartridge_0..5）显隐与容量等级配色（1K 翠绿 / 4K 青蓝 / 16K 琥珀金）；
    /// - 驱动 6 颗盘位状态 LED（BayLed_0..5）按占用率/离线/跳闸着色；
    /// - 使用 192×96 PixelCanvasRenderer 绘制顶部状态 LCD（DriveStatusLcd）。
    /// ServerOnly 模式下不会挂载本组件。
    /// </summary>
    public sealed class DigitalStorageDrivePresenter : MonoBehaviour, IClientPresenter
    {
        private const int BayCount = DigitalStorageDriveLogic.BayCount;
        private const int LcdW = 192;
        private const int LcdH = 96;
        private const float SlowRefreshInterval = 0.5f;

        private DigitalStorageDriveNode _drive;
        private bool _initialized;
        private bool _dirty = true;
        private float _refreshTimer;
        private bool _lastOnline;
        private bool _lastTripped;
        private bool _lastHasPower;
        private float _lastPowerW;

        private readonly GameObject[] _cartridges = new GameObject[BayCount];
        private readonly Renderer[] _cartridgeRends = new Renderer[BayCount];
        private readonly Material[] _cartridgeMats = new Material[BayCount];
        private readonly Renderer[] _bayLeds = new Renderer[BayCount];
        private readonly Material[] _bayLedMats = new Material[BayCount];

        private Renderer _lcdRenderer;
        private Texture2D _lcdTex;
        private Color32[] _lcdPx;
        private Material _lcdMat;

        private static readonly Color ColTier1K = new Color(0.18f, 0.80f, 0.44f, 1f);
        private static readonly Color ColTier4K = new Color(0.13f, 0.83f, 0.93f, 1f);
        private static readonly Color ColTier16K = new Color(0.96f, 0.62f, 0.04f, 1f);

        private static readonly Color32 LcdBg = new Color32(7, 16, 22, 255);
        private static readonly Color32 LcdHdr = new Color32(14, 38, 52, 255);
        private static readonly Color32 LcdBorder = new Color32(30, 82, 102, 255);
        private static readonly Color32 LcdCyan = new Color32(82, 232, 255, 255);
        private static readonly Color32 LcdGreen = new Color32(74, 245, 148, 255);
        private static readonly Color32 LcdAmber = new Color32(252, 196, 62, 255);
        private static readonly Color32 LcdRed = new Color32(248, 82, 72, 255);
        private static readonly Color32 LcdDim = new Color32(118, 156, 170, 255);
        private static readonly Color32 LcdBarBg = new Color32(18, 36, 46, 255);

        private void Awake()
        {
            if (!RuntimeServices.HasClient)
            {
                enabled = false;
                return;
            }
        }

        private void Start()
        {
            if (!RuntimeServices.HasClient)
            {
                enabled = false;
                return;
            }
            BindFromSelf();
        }

        private void OnEnable()
        {
            if (_initialized && _drive != null)
            {
                _drive.OnVisualStateChanged += HandleVisualStateChanged;
                _dirty = true;
            }
        }

        private void OnDisable()
        {
            if (_drive != null)
            {
                _drive.OnVisualStateChanged -= HandleVisualStateChanged;
            }
        }

        private void OnDestroy()
        {
            if (_drive != null)
            {
                _drive.OnVisualStateChanged -= HandleVisualStateChanged;
            }
            if (_lcdTex != null)
            {
                Destroy(_lcdTex);
                _lcdTex = null;
            }
            if (_lcdMat != null)
            {
                Destroy(_lcdMat);
                _lcdMat = null;
            }
            for (int i = 0; i < BayCount; i++)
            {
                if (_cartridgeMats[i] != null)
                {
                    Destroy(_cartridgeMats[i]);
                    _cartridgeMats[i] = null;
                }
                if (_bayLedMats[i] != null)
                {
                    Destroy(_bayLedMats[i]);
                    _bayLedMats[i] = null;
                }
            }
        }

        private void BindFromSelf()
        {
            if (_initialized)
            {
                return;
            }

            _drive = GetComponent<DigitalStorageDriveNode>();
            if (_drive == null)
            {
                return;
            }

            Transform searchRoot = transform.Find("VisualRoot");
            if (searchRoot == null)
            {
                searchRoot = transform;
            }

            for (int i = 0; i < BayCount; i++)
            {
                Transform cartTr = FindChildRecursive(searchRoot, "BayCartridge_" + i);
                if (cartTr != null)
                {
                    _cartridges[i] = cartTr.gameObject;
                    _cartridgeRends[i] = cartTr.GetComponent<Renderer>();
                    if (_cartridgeRends[i] != null)
                    {
                        _cartridgeMats[i] = _cartridgeRends[i].material;
                        EnableEmissionKeywordOnce(_cartridgeMats[i]);
                    }
                }

                Transform ledTr = FindChildRecursive(searchRoot, "BayLed_" + i);
                if (ledTr != null)
                {
                    _bayLeds[i] = ledTr.GetComponent<Renderer>();
                    if (_bayLeds[i] != null)
                    {
                        _bayLedMats[i] = _bayLeds[i].material;
                        EnableEmissionKeywordOnce(_bayLedMats[i]);
                    }
                }
            }

            Transform lcdTr = FindChildRecursive(searchRoot, "DriveStatusLcd");
            if (lcdTr != null)
            {
                _lcdRenderer = lcdTr.GetComponent<Renderer>();
                EnsureLcdResources();
                if (_lcdRenderer != null && _lcdMat != null)
                {
                    _lcdRenderer.sharedMaterial = _lcdMat;
                }
            }

            _drive.OnVisualStateChanged += HandleVisualStateChanged;
            _initialized = true;
            _dirty = true;
            RefreshImmediate();
        }

        private void HandleVisualStateChanged()
        {
            _dirty = true;
        }

        public void RefreshImmediate()
        {
            if (!_initialized)
            {
                BindFromSelf();
            }
            if (_drive == null)
            {
                return;
            }

            _dirty = false;
            _lastOnline = _drive.IsMeOnline;
            _lastTripped = _drive.IsMeTripped;
            _lastHasPower = _drive.HasMePower;
            _lastPowerW = _drive.SelfPowerDemandW;

            UpdateBayVisuals();
            RedrawLcd();
        }

        private void Update()
        {
            if (!_initialized)
            {
                BindFromSelf();
                return;
            }
            if (_drive == null)
            {
                return;
            }

            _refreshTimer += Time.deltaTime;
            if (_refreshTimer >= SlowRefreshInterval)
            {
                _refreshTimer = 0f;
                if (_drive.IsMeOnline != _lastOnline
                    || _drive.IsMeTripped != _lastTripped
                    || _drive.HasMePower != _lastHasPower
                    || Mathf.Abs(_drive.SelfPowerDemandW - _lastPowerW) > 0.1f)
                {
                    _dirty = true;
                }
            }

            if (_dirty)
            {
                RefreshImmediate();
            }
            else if (_drive.IsTripped)
            {
                Camera cam = Helper.MainCamera;
                if (cam == null || (cam.transform.position - transform.position).sqrMagnitude <= 784f)
                {
                    UpdateBayLedBlink();
                }
            }
        }

        private void UpdateBayVisuals()
        {
            bool online = _drive.IsOnline;
            bool tripped = _drive.IsTripped;

            for (int i = 0; i < BayCount; i++)
            {
                int tier = _drive.GetBayDiskTier(i);
                float fill = _drive.GetBayFillRatio(i);
                bool hasDisk = tier > 0;

                if (_cartridges[i] != null)
                {
                    _cartridges[i].SetActive(hasDisk);
                }

                if (hasDisk && _cartridgeMats[i] != null)
                {
                    Color tierCol = GetTierColor(tier);
                    _cartridgeMats[i].color = tierCol;
                    ApplyEmission(_cartridgeMats[i], tierCol * (online ? 0.35f : 0.04f));
                }

                if (_bayLedMats[i] != null)
                {
                    Color ledCol;
                    Color emitCol;
                    if (!hasDisk)
                    {
                        ledCol = new Color(0.08f, 0.10f, 0.12f, 1f);
                        emitCol = Color.black;
                    }
                    else if (tripped || !online)
                    {
                        ledCol = new Color(0.95f, 0.22f, 0.18f, 1f);
                        emitCol = ledCol * (tripped ? 1.4f : 0.6f);
                    }
                    else if (fill >= 0.90f)
                    {
                        ledCol = new Color(0.96f, 0.28f, 0.22f, 1f);
                        emitCol = ledCol * 1.25f;
                    }
                    else if (fill >= 0.70f)
                    {
                        ledCol = new Color(0.96f, 0.72f, 0.16f, 1f);
                        emitCol = ledCol * 1.15f;
                    }
                    else
                    {
                        ledCol = new Color(0.20f, 0.94f, 0.50f, 1f);
                        emitCol = ledCol * 1.25f;
                    }

                    _bayLedMats[i].color = ledCol;
                    ApplyEmission(_bayLedMats[i], emitCol);
                }
            }
        }

        private void UpdateBayLedBlink()
        {
            bool blink = Mathf.Sin(Time.time * 10f) > 0f;
            Color ledCol = blink ? new Color(1f, 0.22f, 0.16f, 1f) : new Color(0.28f, 0.06f, 0.05f, 1f);
            Color emitCol = blink ? ledCol * 1.5f : Color.black;
            for (int i = 0; i < BayCount; i++)
            {
                if (_drive.GetBayDiskTier(i) > 0 && _bayLedMats[i] != null)
                {
                    _bayLedMats[i].color = ledCol;
                    ApplyEmission(_bayLedMats[i], emitCol);
                }
            }
        }

        private void EnsureLcdResources()
        {
            if (_lcdTex == null)
            {
                _lcdTex = new Texture2D(LcdW, LcdH, TextureFormat.RGBA32, false);
                _lcdTex.name = "IR_MEDRV_LCD";
                _lcdTex.filterMode = FilterMode.Point;
                _lcdTex.wrapMode = TextureWrapMode.Clamp;
                _lcdPx = new Color32[LcdW * LcdH];
            }
            if (_lcdMat == null)
            {
                Shader sh = Shader.Find("Unlit/Texture");
                if (sh == null)
                {
                    sh = Shader.Find("Standard");
                }
                _lcdMat = new Material(sh);
                _lcdMat.name = "IR_MEDRV_LCD_Mat";
                _lcdMat.mainTexture = _lcdTex;
                if (_lcdMat.HasProperty("_EmissionColor"))
                {
                    _lcdMat.EnableKeyword("_EMISSION");
                    _lcdMat.SetColor("_EmissionColor", Color.white * 0.9f);
                    _lcdMat.SetTexture("_EmissionMap", _lcdTex);
                }
            }
        }

        private void RedrawLcd()
        {
            if (_lcdTex == null || _lcdPx == null || _drive == null)
            {
                return;
            }

            PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, 0, 0, LcdW, LcdH, LcdBorder);
            PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, 2, 2, LcdW - 4, LcdH - 4, LcdBg);
            PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, 3, 72, LcdW - 6, 21, LcdHdr);

            string title = LocalizationStore.Get("me.lcd.title", "数字存储");
            PixelCanvasRenderer.DrawText(_lcdPx, LcdW, LcdH, 7, 76, title, LcdCyan, 1);

            string stateText;
            Color32 stateCol;
            if (_drive.IsTripped)
            {
                stateText = LocalizationStore.Get("me.lcd.tripped", "跳闸");
                stateCol = LcdRed;
            }
            else if (!_drive.HasPower)
            {
                stateText = LocalizationStore.Get("me.lcd.nopower", "无供电");
                stateCol = LcdAmber;
            }
            else if (!_drive.IsOnline)
            {
                stateText = LocalizationStore.Get("me.lcd.offline", "离线");
                stateCol = LcdRed;
            }
            else
            {
                stateText = LocalizationStore.Get("me.lcd.online", "在线");
                stateCol = LcdGreen;
            }
            PixelCanvasRenderer.DrawTextRight(_lcdPx, LcdW, LcdH, LcdW - 7, 76, stateText, stateCol, 1);

            DigitalStorageDriveLogic logic = _drive.Logic;
            int disks = logic != null ? logic.OccupiedBayCount : 0;
            int items = logic != null ? logic.TotalItems : 0;
            int cap = logic != null ? logic.TotalCapacity : 0;
            int types = logic != null ? logic.UsedTypes : 0;
            int typeCap = logic != null ? logic.TotalTypeCapacity : 0;

            string diskLine = LocalizationStore.T("me.lcd.disks", disks);
            PixelCanvasRenderer.DrawText(_lcdPx, LcdW, LcdH, 7, 54, diskLine, LcdDim, 1);

            string powerLine = LocalizationStore.T("me.lcd.power", _drive.SelfPowerDemandW);
            PixelCanvasRenderer.DrawTextRight(_lcdPx, LcdW, LcdH, LcdW - 7, 54, powerLine, _drive.HasMePower ? LcdCyan : LcdDim, 1);

            string itemsLine = LocalizationStore.T("me.lcd.items", items, cap);
            PixelCanvasRenderer.DrawText(_lcdPx, LcdW, LcdH, 7, 36,
                PixelCanvasRenderer.TruncateTextToWidth(itemsLine, LcdW - 14, 1), LcdCyan, 1);

            float itemRatio = cap > 0 ? Mathf.Clamp01((float)items / cap) : 0f;
            DrawLcdBar(7, 29, LcdW - 14, 5, itemRatio);

            string typesLine = LocalizationStore.T("me.lcd.types", types, typeCap);
            PixelCanvasRenderer.DrawText(_lcdPx, LcdW, LcdH, 7, 13,
                PixelCanvasRenderer.TruncateTextToWidth(typesLine, LcdW - 14, 1), LcdDim, 1);

            float typeRatio = typeCap > 0 ? Mathf.Clamp01((float)types / typeCap) : 0f;
            DrawLcdBar(7, 6, LcdW - 14, 5, typeRatio);

            _lcdTex.SetPixels32(_lcdPx);
            _lcdTex.Apply(false);

            if (_lcdMat != null && _lcdMat.HasProperty("_EmissionColor"))
            {
                _lcdMat.SetColor("_EmissionColor", Color.white * (_drive.IsOnline ? 0.92f : 0.40f));
            }
        }

        private void DrawLcdBar(int x, int y, int w, int h, float ratio)
        {
            PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, x, y, w, h, LcdBarBg);
            int fillW = Mathf.RoundToInt(w * Mathf.Clamp01(ratio));
            if (fillW > 0)
            {
                Color32 col = ratio >= 0.90f ? LcdRed : (ratio >= 0.70f ? LcdAmber : LcdGreen);
                PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, x, y, fillW, h, col);
            }
        }

        private static Color GetTierColor(int tier)
        {
            if (tier == StorageDiskCodec.Tier16K)
            {
                return ColTier16K;
            }
            if (tier == StorageDiskCodec.Tier4K)
            {
                return ColTier4K;
            }
            return ColTier1K;
        }

        internal static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent == null || string.IsNullOrEmpty(targetName))
            {
                return null;
            }
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name == targetName)
                {
                    return child;
                }
                Transform found = FindChildRecursive(child, targetName);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        internal static void EnableEmissionKeywordOnce(Material mat)
        {
            if (mat != null && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
            }
        }

        internal static void ApplyEmission(Material mat, Color emission)
        {
            if (mat == null || !mat.HasProperty("_EmissionColor"))
            {
                return;
            }
            if (emission.r > 0.005f || emission.g > 0.005f || emission.b > 0.005f)
            {
                mat.SetColor("_EmissionColor", emission);
            }
            else
            {
                mat.SetColor("_EmissionColor", Color.black);
            }
        }
    }

    /// <summary>
    /// 数字存储总线（MEBUS）客户端表现层：
    /// 驱动核心光环（BusCoreGlow）与天线信标灯（BusStatusLed）状态发光。
    /// ServerOnly 模式下不会挂载本组件。
    /// </summary>
    public sealed class DigitalStorageBusPresenter : MonoBehaviour, IClientPresenter
    {
        private const float SlowRefreshInterval = 0.5f;

        private DigitalStorageBusNode _bus;
        private bool _initialized;
        private bool _dirty = true;
        private float _refreshTimer;
        private bool _lastOnline;
        private bool _lastTripped;
        private bool _lastHasPower;
        private bool _lastEnabled;

        private readonly List<Material> _coreMats = new List<Material>(4);
        private Material _ledMat;

        private void Awake()
        {
            if (!RuntimeServices.HasClient)
            {
                enabled = false;
            }
        }

        private void Start()
        {
            if (!RuntimeServices.HasClient)
            {
                enabled = false;
                return;
            }
            BindFromSelf();
        }

        private void OnEnable()
        {
            if (_initialized && _bus != null)
            {
                _bus.OnVisualStateChanged += HandleVisualStateChanged;
                _dirty = true;
            }
        }

        private void OnDisable()
        {
            if (_bus != null)
            {
                _bus.OnVisualStateChanged -= HandleVisualStateChanged;
            }
        }

        private void OnDestroy()
        {
            if (_bus != null)
            {
                _bus.OnVisualStateChanged -= HandleVisualStateChanged;
            }
            for (int i = 0; i < _coreMats.Count; i++)
            {
                if (_coreMats[i] != null)
                {
                    Destroy(_coreMats[i]);
                }
            }
            _coreMats.Clear();
            if (_ledMat != null)
            {
                Destroy(_ledMat);
                _ledMat = null;
            }
        }

        private void BindFromSelf()
        {
            if (_initialized)
            {
                return;
            }
            _bus = GetComponent<DigitalStorageBusNode>();
            if (_bus == null)
            {
                return;
            }

            Transform searchRoot = transform.Find("VisualRoot");
            if (searchRoot == null)
            {
                searchRoot = transform;
            }

            Transform coreTr = DigitalStorageDrivePresenter.FindChildRecursive(searchRoot, "BusCoreGlow");
            if (coreTr != null)
            {
                Renderer[] rends = coreTr.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] != null)
                    {
                        Material m = rends[i].material;
                        DigitalStorageDrivePresenter.EnableEmissionKeywordOnce(m);
                        _coreMats.Add(m);
                    }
                }
            }

            Transform ledTr = DigitalStorageDrivePresenter.FindChildRecursive(searchRoot, "BusStatusLed");
            if (ledTr != null)
            {
                Renderer ledRend = ledTr.GetComponent<Renderer>();
                if (ledRend != null)
                {
                    _ledMat = ledRend.material;
                    DigitalStorageDrivePresenter.EnableEmissionKeywordOnce(_ledMat);
                }
            }

            _bus.OnVisualStateChanged += HandleVisualStateChanged;
            _initialized = true;
            _dirty = true;
            RefreshImmediate();
        }

        private void HandleVisualStateChanged()
        {
            _dirty = true;
        }

        public void RefreshImmediate()
        {
            if (!_initialized)
            {
                BindFromSelf();
            }
            if (_bus == null)
            {
                return;
            }

            _dirty = false;
            _lastOnline = _bus.IsOnline;
            _lastTripped = _bus.IsTripped;
            _lastHasPower = _bus.HasPower;
            _lastEnabled = _bus.IsEnabled;

            ApplyColors(1f);
        }

        private void Update()
        {
            if (!_initialized)
            {
                BindFromSelf();
                return;
            }
            if (_bus == null)
            {
                return;
            }

            _refreshTimer += Time.deltaTime;
            if (_refreshTimer >= SlowRefreshInterval)
            {
                _refreshTimer = 0f;
                if (_bus.IsOnline != _lastOnline
                    || _bus.IsTripped != _lastTripped
                    || _bus.HasPower != _lastHasPower
                    || _bus.IsEnabled != _lastEnabled)
                {
                    _dirty = true;
                }
            }

            if (_dirty)
            {
                RefreshImmediate();
            }
            else if (_bus.IsTripped || _bus.IsOnline)
            {
                Camera cam = Helper.MainCamera;
                if (cam == null || (cam.transform.position - transform.position).sqrMagnitude <= 784f)
                {
                    if (_bus.IsTripped)
                    {
                        float blink = Mathf.Sin(Time.time * 10f) > 0f ? 1.4f : 0.15f;
                        ApplyColors(blink);
                    }
                    else
                    {
                        float pulse = 0.85f + 0.18f * Mathf.Sin(Time.time * 3.0f);
                        ApplyColors(pulse);
                    }
                }
            }
        }

        private void ApplyColors(float intensity)
        {
            Color baseCol;
            Color emitCol;

            if (_bus.IsTripped)
            {
                baseCol = new Color(0.96f, 0.20f, 0.16f, 1f);
                emitCol = baseCol * intensity;
            }
            else if (_bus.IsOnline)
            {
                baseCol = new Color(0.14f, 0.86f, 0.96f, 1f);
                emitCol = baseCol * (1.25f * intensity);
            }
            else if (!_bus.IsEnabled)
            {
                baseCol = new Color(0.14f, 0.17f, 0.20f, 1f);
                emitCol = Color.black;
            }
            else
            {
                baseCol = new Color(0.76f, 0.22f, 0.16f, 1f);
                emitCol = baseCol * 0.45f;
            }

            for (int i = 0; i < _coreMats.Count; i++)
            {
                if (_coreMats[i] != null)
                {
                    _coreMats[i].color = baseCol;
                    DigitalStorageDrivePresenter.ApplyEmission(_coreMats[i], emitCol);
                }
            }
            if (_ledMat != null)
            {
                _ledMat.color = baseCol;
                DigitalStorageDrivePresenter.ApplyEmission(_ledMat, emitCol * 1.2f);
            }
        }
    }

    /// <summary>
    /// Digital Storage Terminal (METRM) client presenter:
    /// draws network overview on 192x96 PixelCanvasRenderer LCD + drives TerminalStatusLed.
    /// </summary>
    public sealed class DigitalStorageTerminalPresenter : MonoBehaviour, IClientPresenter
    {
        private const int LcdW = 192;
        private const int LcdH = 96;
        private const float SlowRefreshInterval = 0.45f;

        private DigitalStorageTerminalNode _terminal;
        private bool _initialized;
        private bool _dirty = true;
        private float _refreshTimer;

        private Renderer _lcdRenderer;
        private Texture2D _lcdTex;
        private Color32[] _lcdPx;
        private Material _lcdMat;
        private Material _ledMat;

        private static readonly Color32 LcdBg = new Color32(7, 16, 22, 255);
        private static readonly Color32 LcdHdr = new Color32(14, 38, 52, 255);
        private static readonly Color32 LcdBorder = new Color32(30, 82, 102, 255);
        private static readonly Color32 LcdCyan = new Color32(82, 232, 255, 255);
        private static readonly Color32 LcdGreen = new Color32(74, 245, 148, 255);
        private static readonly Color32 LcdAmber = new Color32(252, 196, 62, 255);
        private static readonly Color32 LcdRed = new Color32(248, 82, 72, 255);
        private static readonly Color32 LcdDim = new Color32(118, 156, 170, 255);
        private static readonly Color32 LcdBarBg = new Color32(18, 36, 46, 255);

        private void Awake()
        {
            if (!RuntimeServices.HasClient)
            {
                enabled = false;
            }
        }

        private void Start()
        {
            if (!RuntimeServices.HasClient)
            {
                enabled = false;
                return;
            }
            BindFromSelf();
        }

        private void OnEnable()
        {
            if (_initialized && _terminal != null)
            {
                _terminal.OnVisualStateChanged += HandleChanged;
                DigitalStorageNetworkManager.OnAnyNetworkStateChanged += HandleChanged;
                _dirty = true;
            }
        }

        private void OnDisable()
        {
            if (_terminal != null)
            {
                _terminal.OnVisualStateChanged -= HandleChanged;
            }
            DigitalStorageNetworkManager.OnAnyNetworkStateChanged -= HandleChanged;
        }

        private void OnDestroy()
        {
            if (_terminal != null)
            {
                _terminal.OnVisualStateChanged -= HandleChanged;
            }
            DigitalStorageNetworkManager.OnAnyNetworkStateChanged -= HandleChanged;
            if (_lcdTex != null) Destroy(_lcdTex);
            if (_lcdMat != null) Destroy(_lcdMat);
            if (_ledMat != null) Destroy(_ledMat);
        }

        private void HandleChanged()
        {
            _dirty = true;
        }

        private void BindFromSelf()
        {
            if (_initialized) return;
            _terminal = GetComponent<DigitalStorageTerminalNode>();
            if (_terminal == null) return;

            Transform searchRoot = transform.Find("VisualRoot");
            if (searchRoot == null) searchRoot = transform;

            Transform lcdTr = DigitalStorageDrivePresenter.FindChildRecursive(searchRoot, "TerminalStatusLcd");
            if (lcdTr != null)
            {
                _lcdRenderer = lcdTr.GetComponent<Renderer>();
                EnsureLcdResources();
                if (_lcdRenderer != null && _lcdMat != null)
                {
                    _lcdRenderer.sharedMaterial = _lcdMat;
                }
            }

            Transform ledTr = DigitalStorageDrivePresenter.FindChildRecursive(searchRoot, "TerminalStatusLed");
            if (ledTr != null)
            {
                Renderer r = ledTr.GetComponent<Renderer>();
                if (r != null)
                {
                    _ledMat = r.material;
                    DigitalStorageDrivePresenter.EnableEmissionKeywordOnce(_ledMat);
                }
            }

            _terminal.OnVisualStateChanged += HandleChanged;
            DigitalStorageNetworkManager.OnAnyNetworkStateChanged += HandleChanged;
            _initialized = true;
            _dirty = true;
            RefreshImmediate();
        }

        private void EnsureLcdResources()
        {
            if (_lcdTex == null)
            {
                _lcdTex = new Texture2D(LcdW, LcdH, TextureFormat.RGBA32, false);
                _lcdTex.name = "IR_METRM_LCD";
                _lcdTex.filterMode = FilterMode.Point;
                _lcdTex.wrapMode = TextureWrapMode.Clamp;
                _lcdPx = new Color32[LcdW * LcdH];
            }
            if (_lcdMat == null)
            {
                Shader sh = Shader.Find("Unlit/Texture");
                if (sh == null) sh = Shader.Find("Standard");
                _lcdMat = new Material(sh);
                _lcdMat.name = "IR_METRM_LCD_Mat";
                _lcdMat.mainTexture = _lcdTex;
                if (_lcdMat.HasProperty("_EmissionColor"))
                {
                    _lcdMat.EnableKeyword("_EMISSION");
                    _lcdMat.SetColor("_EmissionColor", Color.white * 0.9f);
                    _lcdMat.SetTexture("_EmissionMap", _lcdTex);
                }
            }
        }

        private void Update()
        {
            if (!_initialized)
            {
                BindFromSelf();
                return;
            }
            _refreshTimer += Time.deltaTime;
            if (_refreshTimer >= SlowRefreshInterval)
            {
                _refreshTimer = 0f;
                Camera cam = Helper.MainCamera;
                if (cam == null || (cam.transform.position - transform.position).sqrMagnitude <= 576f)
                {
                    _dirty = true;
                }
            }
            if (_dirty)
            {
                RefreshImmediate();
            }
        }

        public void RefreshImmediate()
        {
            if (!_initialized) BindFromSelf();
            if (_terminal == null) return;
            _dirty = false;

            if (_ledMat != null)
            {
                Color c;
                Color e;
                if (_terminal.IsMeTripped)
                {
                    c = new Color(0.96f, 0.22f, 0.16f, 1f);
                    e = c * 1.4f;
                }
                else if (_terminal.IsMeOnline)
                {
                    c = new Color(0.14f, 0.90f, 0.98f, 1f);
                    e = c * 1.35f;
                }
                else
                {
                    c = new Color(0.20f, 0.26f, 0.30f, 1f);
                    e = Color.black;
                }
                _ledMat.color = c;
                DigitalStorageDrivePresenter.ApplyEmission(_ledMat, e);
            }

            if (_lcdTex == null || _lcdPx == null) return;

            PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, 0, 0, LcdW, LcdH, LcdBorder);
            PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, 2, 2, LcdW - 4, LcdH - 4, LcdBg);
            PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, 3, 72, LcdW - 6, 21, LcdHdr);

            string title = LocalizationStore.Get("me.lcd.terminal_title", "存储终端");
            PixelCanvasRenderer.DrawText(_lcdPx, LcdW, LcdH, 7, 76, title, LcdCyan, 1);

            string stateText;
            Color32 stateCol;
            if (_terminal.IsMeTripped)
            {
                stateText = LocalizationStore.Get("me.lcd.tripped", "跳闸");
                stateCol = LcdRed;
            }
            else if (!_terminal.HasMePower)
            {
                stateText = LocalizationStore.Get("me.lcd.nopower", "无供电");
                stateCol = LcdAmber;
            }
            else if (!_terminal.IsMeOnline)
            {
                stateText = LocalizationStore.Get("me.lcd.offline", "离线");
                stateCol = LcdRed;
            }
            else
            {
                stateText = LocalizationStore.Get("me.lcd.online", "在线");
                stateCol = LcdGreen;
            }
            PixelCanvasRenderer.DrawTextRight(_lcdPx, LcdW, LcdH, LcdW - 7, 76, stateText, stateCol, 1);

            int totalItems;
            int totalCap;
            int usedTypes;
            int totalTypeCap;
            int onlineDrives;
            int totalDrives;
            int onlineBuses;
            float netPowerW;
            DigitalStorageNetworkManager.GetNetworkSnapshot(
                _terminal, null, out totalItems, out totalCap, out usedTypes, out totalTypeCap,
                out onlineDrives, out totalDrives, out onlineBuses, out netPowerW);

            PixelCanvasRenderer.DrawText(_lcdPx, LcdW, LcdH, 7, 54,
                LocalizationStore.T("me.lcd.drives", onlineDrives, totalDrives), LcdDim, 1);
            PixelCanvasRenderer.DrawTextRight(_lcdPx, LcdW, LcdH, LcdW - 7, 54,
                LocalizationStore.T("me.lcd.power", netPowerW), _terminal.HasMePower ? LcdCyan : LcdDim, 1);

            PixelCanvasRenderer.DrawText(_lcdPx, LcdW, LcdH, 7, 36,
                PixelCanvasRenderer.TruncateTextToWidth(LocalizationStore.T("me.lcd.items", totalItems, totalCap), LcdW - 14, 1), LcdCyan, 1);
            DrawBar(7, 29, LcdW - 14, 5, totalCap > 0 ? Mathf.Clamp01((float)totalItems / totalCap) : 0f);

            PixelCanvasRenderer.DrawText(_lcdPx, LcdW, LcdH, 7, 13,
                PixelCanvasRenderer.TruncateTextToWidth(LocalizationStore.T("me.lcd.types", usedTypes, totalTypeCap), LcdW - 14, 1), LcdDim, 1);
            DrawBar(7, 6, LcdW - 14, 5, totalTypeCap > 0 ? Mathf.Clamp01((float)usedTypes / totalTypeCap) : 0f);

            _lcdTex.SetPixels32(_lcdPx);
            _lcdTex.Apply(false);
        }

        private void DrawBar(int x, int y, int w, int h, float ratio)
        {
            PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, x, y, w, h, LcdBarBg);
            int fw = Mathf.RoundToInt(w * Mathf.Clamp01(ratio));
            if (fw > 0)
            {
                Color32 col = ratio >= 0.90f ? LcdRed : (ratio >= 0.70f ? LcdAmber : LcdGreen);
                PixelCanvasRenderer.FillRect(_lcdPx, LcdW, LcdH, x, y, fw, h, col);
            }
        }
    }

    /// <summary>
    /// Wireless Access Point (MEWAP) client presenter:
    /// drives WirelessApCoreGlow rings and pulsing WirelessApBeaconLed.
    /// </summary>
    public sealed class DigitalStorageWirelessApPresenter : MonoBehaviour, IClientPresenter
    {
        private DigitalStorageWirelessApNode _ap;
        private bool _initialized;
        private readonly List<Material> _coreMats = new List<Material>(4);
        private Material _beaconMat;

        private void Awake()
        {
            if (!RuntimeServices.HasClient) enabled = false;
        }

        private void Start()
        {
            if (!RuntimeServices.HasClient)
            {
                enabled = false;
                return;
            }
            BindFromSelf();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _coreMats.Count; i++)
            {
                if (_coreMats[i] != null) Destroy(_coreMats[i]);
            }
            _coreMats.Clear();
            if (_beaconMat != null) Destroy(_beaconMat);
        }

        private void BindFromSelf()
        {
            if (_initialized) return;
            _ap = GetComponent<DigitalStorageWirelessApNode>();
            if (_ap == null) return;

            Transform searchRoot = transform.Find("VisualRoot");
            if (searchRoot == null) searchRoot = transform;

            Transform coreTr = DigitalStorageDrivePresenter.FindChildRecursive(searchRoot, "WirelessApCoreGlow");
            if (coreTr != null)
            {
                Renderer[] rends = coreTr.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] != null)
                    {
                        Material m = rends[i].material;
                        DigitalStorageDrivePresenter.EnableEmissionKeywordOnce(m);
                        _coreMats.Add(m);
                    }
                }
            }
            Transform ledTr = DigitalStorageDrivePresenter.FindChildRecursive(searchRoot, "WirelessApBeaconLed");
            if (ledTr != null)
            {
                Renderer lr = ledTr.GetComponent<Renderer>();
                if (lr != null)
                {
                    _beaconMat = lr.material;
                    DigitalStorageDrivePresenter.EnableEmissionKeywordOnce(_beaconMat);
                }
            }

            _initialized = true;
            RefreshImmediate();
        }

        private void Update()
        {
            if (!_initialized)
            {
                BindFromSelf();
                return;
            }
            Camera cam = Helper.MainCamera;
            if (cam != null && (cam.transform.position - transform.position).sqrMagnitude > 784f)
            {
                return;
            }
            RefreshImmediate();
        }

        public void RefreshImmediate()
        {
            if (_ap == null) return;
            Color baseCol;
            Color emitCol;
            if (_ap.IsMeTripped)
            {
                float blink = Mathf.Sin(Time.time * 10f) > 0f ? 1.5f : 0.15f;
                baseCol = new Color(0.96f, 0.20f, 0.16f, 1f);
                emitCol = baseCol * blink;
            }
            else if (_ap.IsMeOnline)
            {
                float pulse = 0.85f + 0.25f * Mathf.Sin(Time.time * 3.4f);
                baseCol = new Color(0.14f, 0.88f, 0.98f, 1f);
                emitCol = baseCol * (1.25f * pulse);
            }
            else if (!_ap.IsEnabled)
            {
                baseCol = new Color(0.14f, 0.17f, 0.20f, 1f);
                emitCol = Color.black;
            }
            else
            {
                baseCol = new Color(0.76f, 0.22f, 0.16f, 1f);
                emitCol = baseCol * 0.45f;
            }

            for (int i = 0; i < _coreMats.Count; i++)
            {
                if (_coreMats[i] != null)
                {
                    _coreMats[i].color = baseCol;
                    DigitalStorageDrivePresenter.ApplyEmission(_coreMats[i], emitCol);
                }
            }
            if (_beaconMat != null)
            {
                _beaconMat.color = baseCol;
                DigitalStorageDrivePresenter.ApplyEmission(_beaconMat, emitCol * 1.25f);
            }
        }
    }
}
