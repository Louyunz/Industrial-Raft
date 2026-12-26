using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.TechTree;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 超级计算机客户端专属 MFD 双屏光栅渲染器（ServerOnly 下零挂载、零纹理、零字库开销）：
    /// - 主屏（512×320）：完整 T1–T4 工业科技树有向图、状态着色、活跃进度条与点击选中高亮框；
    /// - 副屏（256×320）：选中科技详情、电路板缓冲/消耗、功耗、耗时、水冷需求/液位条与解锁物品清单；
    /// - 同步驱动状态指示灯与液冷视窗液位缩放。
    /// </summary>
    public sealed class SupercomputerScreenPresenter : MonoBehaviour, IClientPresenter
    {
        private const int MainW = SupercomputerLogic.MainScreenW; // 512
        private const int MainH = SupercomputerLogic.MainScreenH; // 320
        private const int DetailW = 256;
        private const int DetailH = 320;
        private const float ActiveRefreshInterval = 0.25f;

        private SupercomputerNode _computer;
        private bool _initialized;
        private bool _dirty = true;
        private float _refreshTimer;

        private Texture2D _mainTex;
        private Color32[] _mainPx;
        private Texture2D _detailTex;
        private Color32[] _detailPx;

        private Material _mainMat;
        private Material _detailMat;
        private Material _statusLedMat;
        private Material _computeLedMat;
        private bool _statusLedCached;
        private Color _lastStatusLedCol;
        private Color _lastStatusLedEmis;
        private bool _computeLedCached;
        private Color _lastComputeLedCol;
        private Color _lastComputeLedEmis;

        private Vector3 _waterBaseScale;
        private bool _waterBaseCaptured;

        // 军工科技屏色板
        private static readonly Color32 ColBg = new Color32(8, 16, 22, 255);
        private static readonly Color32 ColOffBg = new Color32(5, 8, 10, 255);
        private static readonly Color32 ColHeaderBg = new Color32(14, 30, 42, 255);
        private static readonly Color32 ColGrid = new Color32(16, 30, 40, 255);
        private static readonly Color32 ColBorder = new Color32(38, 76, 98, 255);

        private static readonly Color32 ColUnlockedFill = new Color32(14, 52, 34, 255);
        private static readonly Color32 ColUnlockedEdge = new Color32(48, 214, 128, 255);
        private static readonly Color32 ColResearchFill = new Color32(12, 48, 66, 255);
        private static readonly Color32 ColResearchEdge = new Color32(56, 218, 255, 255);
        private static readonly Color32 ColAvailFill = new Color32(52, 38, 12, 255);
        private static readonly Color32 ColAvailEdge = new Color32(236, 178, 52, 255);
        private static readonly Color32 ColLockedFill = new Color32(20, 26, 32, 255);
        private static readonly Color32 ColLockedEdge = new Color32(66, 78, 90, 255);

        private static readonly Color32 ColTextMain = new Color32(226, 242, 248, 255);
        private static readonly Color32 ColTextDim = new Color32(132, 162, 178, 255);
        private static readonly Color32 ColTextGreen = new Color32(86, 236, 148, 255);
        private static readonly Color32 ColTextCyan = new Color32(82, 228, 255, 255);
        private static readonly Color32 ColTextAmber = new Color32(248, 196, 72, 255);
        private static readonly Color32 ColTextRed = new Color32(246, 86, 76, 255);
        private static readonly Color32 ColSelectWhite = new Color32(248, 252, 255, 255);
        private static readonly Color32 ColLinkLockedDim = new Color32(34, 58, 72, 255);
        private static readonly Color32 ColLinkUnlockedDim = new Color32(24, 108, 68, 255);
        private static readonly Color32 ColLinkFocusUnlocked = new Color32(72, 246, 154, 255);
        private static readonly Color32 ColLinkFocusLocked = new Color32(236, 184, 62, 255);

        public void Bind(SupercomputerNode computer)
        {
            if (computer == null)
            {
                return;
            }
            if (_initialized && _computer == computer)
            {
                MarkDirty();
                return;
            }

            _computer = computer;
            _initialized = true;

            AllocateTextures();

            if (_computer.mainScreenRenderer != null)
            {
                _mainMat = _computer.mainScreenRenderer.material;
                BindScreenMaterial(_mainMat, _mainTex);
            }
            if (_computer.detailScreenRenderer != null)
            {
                _detailMat = _computer.detailScreenRenderer.material;
                BindScreenMaterial(_detailMat, _detailTex);
            }
            if (_computer.statusLedRenderer != null)
            {
                _statusLedMat = _computer.statusLedRenderer.material;
                if (_statusLedMat != null && _statusLedMat.HasProperty("_EmissionColor"))
                {
                    _statusLedMat.EnableKeyword("_EMISSION");
                }
            }
            if (_computer.computeLedRenderer != null)
            {
                _computeLedMat = _computer.computeLedRenderer.material;
                if (_computeLedMat != null && _computeLedMat.HasProperty("_EmissionColor"))
                {
                    _computeLedMat.EnableKeyword("_EMISSION");
                }
            }
            if (_computer.waterLevelTransform != null && !_waterBaseCaptured)
            {
                _waterBaseScale = _computer.waterLevelTransform.localScale;
                _waterBaseCaptured = true;
            }

            _dirty = true;
            RedrawNow();
            UpdateHardwareIndicators(0f);
        }

        public void MarkDirty()
        {
            _dirty = true;
        }

        public void RefreshImmediate()
        {
            _dirty = false;
            RedrawNow();
            UpdateHardwareIndicators(Time.time);
        }

        private void AllocateTextures()
        {
            if (_mainTex == null)
            {
                _mainTex = new Texture2D(MainW, MainH, TextureFormat.RGBA32, false);
                _mainTex.filterMode = FilterMode.Point;
                _mainTex.wrapMode = TextureWrapMode.Clamp;
                _mainPx = new Color32[MainW * MainH];
            }
            if (_detailTex == null)
            {
                _detailTex = new Texture2D(DetailW, DetailH, TextureFormat.RGBA32, false);
                _detailTex.filterMode = FilterMode.Point;
                _detailTex.wrapMode = TextureWrapMode.Clamp;
                _detailPx = new Color32[DetailW * DetailH];
            }
        }

        private static void BindScreenMaterial(Material mat, Texture2D tex)
        {
            if (mat == null || tex == null)
            {
                return;
            }
            mat.mainTexture = tex;
            mat.color = Color.white;
            if (mat.HasProperty("_EmissionMap"))
            {
                mat.SetTexture("_EmissionMap", tex);
            }
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.white * 0.92f);
            }
        }

        private void Update()
        {
            if (!_initialized || _computer == null || !_computer.IsPlaced)
            {
                return;
            }

            float dt = Time.deltaTime;
            Camera cam = Helper.MainCamera;
            float sqrDist = cam != null ? (cam.transform.position - transform.position).sqrMagnitude : 0f;
            bool withinIndicators = cam == null || sqrDist <= 1024f;
            bool withinScreen = cam == null || sqrDist <= 576f;

            if (withinIndicators || _dirty)
            {
                UpdateHardwareIndicators(Time.time);
            }

            if (withinScreen && _computer.HasActiveResearch && _computer.IsScreenInteractive)
            {
                _refreshTimer += dt;
                if (_refreshTimer >= ActiveRefreshInterval)
                {
                    _refreshTimer = 0f;
                    _dirty = true;
                }
            }
            else if (!_computer.HasActiveResearch || !_computer.IsScreenInteractive)
            {
                _refreshTimer = 0f;
            }

            if (_dirty)
            {
                _dirty = false;
                RedrawNow();
            }
        }

        private void OnDestroy()
        {
            if (_mainTex != null)
            {
                UnityEngine.Object.Destroy(_mainTex);
                _mainTex = null;
            }
            if (_detailTex != null)
            {
                UnityEngine.Object.Destroy(_detailTex);
                _detailTex = null;
            }
        }

        private void UpdateHardwareIndicators(float timeNow)
        {
            if (_computer == null)
            {
                return;
            }

            bool on = _computer.IsSwitchOn;
            bool powered = _computer.IsGridPowered;
            bool tripped = _computer.IsGridTripped;
            bool active = _computer.IsScreenInteractive && _computer.HasActiveResearch
                && _computer.Logic.LastStallReason == SupercomputerStallReason.None;

            if (_statusLedMat != null)
            {
                Color c;
                float em;
                if (!on)
                {
                    c = new Color(0.14f, 0.16f, 0.18f, 1f);
                    em = 0f;
                }
                else if (tripped)
                {
                    bool blink = Mathf.Sin(timeNow * 12f) > 0f;
                    c = blink ? new Color(1f, 0.22f, 0.16f, 1f) : new Color(0.30f, 0.06f, 0.05f, 1f);
                    em = blink ? 1.6f : 0.2f;
                }
                else if (!powered)
                {
                    c = new Color(0.92f, 0.56f, 0.12f, 1f);
                    em = 0.75f;
                }
                else
                {
                    c = new Color(0.18f, 0.94f, 0.56f, 1f);
                    em = 1.35f;
                }
                ApplyLedColorCached(_statusLedMat, c, em, ref _lastStatusLedCol, ref _lastStatusLedEmis, ref _statusLedCached);
            }

            if (_computeLedMat != null)
            {
                Color c;
                float em;
                if (active)
                {
                    float pulse = 0.7f + 0.3f * Mathf.Sin(timeNow * 7f);
                    c = new Color(0.18f, 0.86f, 1f, 1f);
                    em = 1.6f * pulse;
                }
                else if (_computer.HasActiveResearch && _computer.IsScreenInteractive)
                {
                    c = new Color(0.96f, 0.68f, 0.18f, 1f);
                    em = 0.85f;
                }
                else
                {
                    c = new Color(0.12f, 0.16f, 0.20f, 1f);
                    em = 0f;
                }
                ApplyLedColorCached(_computeLedMat, c, em, ref _lastComputeLedCol, ref _lastComputeLedEmis, ref _computeLedCached);
            }

            if (_computer.waterLevelTransform != null && _waterBaseCaptured)
            {
                float ratio = Mathf.Clamp(_computer.WaterFillRatio, 0.02f, 1f);
                _computer.waterLevelTransform.localScale = new Vector3(
                    _waterBaseScale.x,
                    _waterBaseScale.y * ratio,
                    _waterBaseScale.z);
            }
        }

        private static void ApplyLedColorCached(Material mat, Color col, float emission, ref Color lastCol, ref Color lastEmis, ref bool hasCache)
        {
            Color emis = emission > 0.01f ? col * emission : Color.black;
            if (hasCache
                && Mathf.Abs(col.r - lastCol.r) < 0.004f
                && Mathf.Abs(col.g - lastCol.g) < 0.004f
                && Mathf.Abs(col.b - lastCol.b) < 0.004f
                && Mathf.Abs(emis.r - lastEmis.r) < 0.004f
                && Mathf.Abs(emis.g - lastEmis.g) < 0.004f
                && Mathf.Abs(emis.b - lastEmis.b) < 0.004f)
            {
                return;
            }
            lastCol = col;
            lastEmis = emis;
            hasCache = true;
            mat.color = col;
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", emis);
            }
        }

        private void RedrawNow()
        {
            if (_mainTex == null || _detailTex == null || _computer == null)
            {
                return;
            }

            bool screenOn = _computer.IsScreenInteractive;
            DrawMainScreen(screenOn);
            DrawDetailScreen(screenOn);

            _mainTex.SetPixels32(_mainPx);
            _mainTex.Apply(false, false);

            _detailTex.SetPixels32(_detailPx);
            _detailTex.Apply(false, false);

            float emScale = screenOn ? 0.92f : 0.18f;
            if (_mainMat != null && _mainMat.HasProperty("_EmissionColor"))
            {
                _mainMat.SetColor("_EmissionColor", Color.white * emScale);
            }
            if (_detailMat != null && _detailMat.HasProperty("_EmissionColor"))
            {
                _detailMat.SetColor("_EmissionColor", Color.white * emScale);
            }
        }

        private void DrawMainScreen(bool screenOn)
        {
            if (!screenOn)
            {
                ClearBuf(_mainPx, ColOffBg);
                string offText = !_computer.IsSwitchOn
                    ? LocalizationStore.T("mfd.supercomputer.state.off")
                    : (_computer.IsGridTripped
                        ? LocalizationStore.T("mfd.supercomputer.state.tripped")
                        : LocalizationStore.T("mfd.supercomputer.state.nopower"));
                Color32 offCol = _computer.IsGridTripped ? ColTextRed : ColTextAmber;
                int tw = PixelCanvasRenderer.MeasureTextWidth(offText, 2);
                PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, (MainW - tw) / 2, MainH / 2 - 12, offText, offCol, 2);
                return;
            }

            ClearBuf(_mainPx, ColBg);

            int panX = _computer.PanX;
            int panY = _computer.PanY;
            int hdrY = MainH - SupercomputerLogic.TopHeaderH;
            int vpTopY = SupercomputerLogic.ViewportTopY;

            // 背景细网格（随平移视口同步滚动，增强平移空间感）
            int gridOffX = ((panX % 32) + 32) % 32;
            int gridOffY = ((panY % 32) + 32) % 32;
            for (int gx = (32 - gridOffX) % 32; gx < MainW; gx += 32)
            {
                PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, gx, 0, 1, vpTopY, ColGrid);
            }
            for (int gy = gridOffY; gy < vpTopY; gy += 32)
            {
                PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, 0, gy, MainW, 1, ColGrid);
            }

            TechTreeState treeState = TechTreeRuntime.State;
            string selectedId = _computer.SelectedTechId;

            // 先绘制前置依赖连线（全局正交寻路 + 同源共享主干 + 列槽/行隙无冲突泳道 + 选中路径高亮降噪）
            TechNodeDefinition[] nodes = TechTreeCatalog.GetAllNodes();
            DrawAllPrerequisiteLinks(nodes, treeState, selectedId, panX, panY);

            // 再绘制全部科技节点卡片（随 panX / panY 平移）
            string activeId = _computer.ActiveTechId;
            float activeProg = _computer.ActiveProgress01;

            for (int i = 0; i < nodes.Length; i++)
            {
                TechNodeDefinition node = nodes[i];
                int rx, ry, rw, rh;
                SupercomputerLogic.GetNodeScreenRect(node, panX, panY, out rx, out ry, out rw, out rh);

                // 完全在可视区外时直接跳过
                if (rx + rw < -4 || rx > MainW + 4 || ry + rh < -4 || ry > vpTopY + 4)
                {
                    continue;
                }

                TechNodeStatus status = treeState.GetNodeStatus(node.Id, activeId);
                bool isSelected = string.Equals(node.Id, selectedId, StringComparison.OrdinalIgnoreCase);

                Color32 fillCol;
                Color32 edgeCol;
                Color32 textCol;
                if (status == TechNodeStatus.Unlocked)
                {
                    fillCol = ColUnlockedFill;
                    edgeCol = ColUnlockedEdge;
                    textCol = ColTextGreen;
                }
                else if (status == TechNodeStatus.Researching)
                {
                    fillCol = ColResearchFill;
                    edgeCol = ColResearchEdge;
                    textCol = ColTextCyan;
                }
                else if (status == TechNodeStatus.Available)
                {
                    fillCol = ColAvailFill;
                    edgeCol = ColAvailEdge;
                    textCol = ColTextMain;
                }
                else
                {
                    fillCol = ColLockedFill;
                    edgeCol = ColLockedEdge;
                    textCol = ColTextDim;
                }

                PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, rx, ry, rw, rh, fillCol);
                DrawRectOutline(_mainPx, MainW, MainH, rx, ry, rw, rh, 1, edgeCol);

                if (isSelected)
                {
                    DrawRectOutline(_mainPx, MainW, MainH, rx - 2, ry - 2, rw + 4, rh + 4, 2, ColSelectWhite);
                }

                // 节点名称（顶部）
                string name = LocalizationStore.T(node.LocKey + ".short");
                string clipped = PixelCanvasRenderer.TruncateTextToWidth(name, rw - 8, 1);
                PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, rx + 4, ry + rh - 16, clipped, textCol, 1);

                // 底部信息条（状态 / 芯片数 / 水冷标识）
                if (status == TechNodeStatus.Researching)
                {
                    int barW = rw - 8;
                    int filledW = Mathf.Clamp(Mathf.RoundToInt(barW * activeProg), 0, barW);
                    PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, rx + 4, ry + 5, barW, 8, ColBg);
                    if (filledW > 0)
                    {
                        PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, rx + 4, ry + 5, filledW, 8, ColTextCyan);
                    }
                }
                else if (status == TechNodeStatus.Unlocked)
                {
                    string ok = LocalizationStore.T("mfd.supercomputer.badge.done");
                    PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, rx + 4, ry + 5, ok, ColTextGreen, 1);
                }
                else
                {
                    string chipTag = node.RequiresAdvancedChip ? "A" : "P";
                    string meta = node.RequiresWaterCooling
                        ? string.Format("{0}{1} {2}H*", node.CircuitBoardsRequired, chipTag, node.HashBlocksRequired)
                        : string.Format("{0}{1} {2}H", node.CircuitBoardsRequired, chipTag, node.HashBlocksRequired);
                    PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, rx + 4, ry + 5, meta,
                        node.RequiresWaterCooling ? ColTextCyan : ColTextDim, 1);
                }
            }

            // 滚动条指示器（右侧纵向 + 底部横向）
            int maxPanY = SupercomputerLogic.GetMaxPanY();
            if (maxPanY > 0)
            {
                int trackY = 8;
                int trackH = vpTopY - 14;
                PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, MainW - 5, trackY, 3, trackH, ColGrid);
                int thumbH = Mathf.Max(24, (trackH * vpTopY) / (vpTopY + maxPanY));
                float tY = Mathf.Clamp01((float)panY / maxPanY);
                int thumbTop = trackY + trackH - Mathf.RoundToInt(tY * (trackH - thumbH));
                PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, MainW - 5, thumbTop - thumbH, 3, thumbH, ColTextCyan);
            }
            int maxPanX = SupercomputerLogic.GetMaxPanX();
            if (maxPanX > 0)
            {
                int trackX = 8;
                int trackW = MainW - 20;
                PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, trackX, 2, trackW, 3, ColGrid);
                int thumbW = Mathf.Max(40, (trackW * MainW) / (MainW + maxPanX));
                float tX = Mathf.Clamp01((float)panX / maxPanX);
                int thumbLeft = trackX + Mathf.RoundToInt(tX * (trackW - thumbW));
                PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, thumbLeft, 2, thumbW, 3, ColTextCyan);
            }

            // 列阶梯标签栏（覆盖绘制于 vpTopY..hdrY，实现平滑向上裁切，并随 panX 水平联动）
            PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, 0, vpTopY, MainW, hdrY - vpTopY, ColBg);
            PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, 0, vpTopY, MainW, 1, ColBorder);
            string[] tierKeys = new string[]
            {
                "mfd.supercomputer.tier1",
                "mfd.supercomputer.tier2",
                "mfd.supercomputer.tier25",
                "mfd.supercomputer.tier3",
                "mfd.supercomputer.tier4"
            };
            for (int col = 0; col < tierKeys.Length; col++)
            {
                int cx = SupercomputerLogic.MarginLeft + col * SupercomputerLogic.ColStepX - panX;
                if (cx + SupercomputerLogic.NodeBoxW < 0 || cx > MainW) continue;
                string label = LocalizationStore.T(tierKeys[col]);
                Color32 tcol = col >= 3 ? ColTextCyan : (col == 2 ? ColTextAmber : ColTextDim);
                PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, cx + 2, vpTopY + 3, label, tcol, 1);
            }

            // 顶栏（覆盖绘制于 hdrY..MainH）
            PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, 0, hdrY, MainW, SupercomputerLogic.TopHeaderH, ColHeaderBg);
            PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, 0, hdrY, MainW, 2, ColBorder);

            string title = LocalizationStore.T("mfd.supercomputer.title");
            PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, 8, hdrY + 13, title, ColTextCyan, 1);

            string progText = LocalizationStore.T(
                "mfd.supercomputer.unlocked_count",
                treeState.UnlockedCount,
                TechTreeCatalog.Count);
            PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, 108, hdrY + 13, progText, ColTextGreen, 1);

            string chipText = LocalizationStore.T(
                "mfd.supercomputer.chips_short",
                _computer.BufferedBoards,
                _computer.BufferedAdvancedChips);
            PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, 214, hdrY + 13, chipText, ColTextAmber, 1);

            int waterPct = Mathf.RoundToInt(_computer.WaterFillRatio * 100f);
            string waterText = LocalizationStore.T("mfd.supercomputer.water_short", waterPct);
            Color32 waterCol = _computer.IsWaterPipeConnected ? ColTextCyan : ColTextDim;
            PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, 342, hdrY + 13, waterText, waterCol, 1);

            string powerText = string.Format("{0:0}W", _computer.EffectiveDemandPowerW);
            PixelCanvasRenderer.DrawText(_mainPx, MainW, MainH, 450, hdrY + 13, powerText, ColTextMain, 1);
        }

        private void DrawDetailScreen(bool screenOn)
        {
            if (!screenOn)
            {
                ClearBuf(_detailPx, ColOffBg);
                return;
            }

            ClearBuf(_detailPx, ColBg);

            // 顶栏
            int hdrY = DetailH - 32;
            PixelCanvasRenderer.FillRect(_detailPx, DetailW, DetailH, 0, hdrY, DetailW, 32, ColHeaderBg);
            PixelCanvasRenderer.FillRect(_detailPx, DetailW, DetailH, 0, hdrY, DetailW, 2, ColBorder);
            PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, hdrY + 10,
                LocalizationStore.T("mfd.supercomputer.detail_title"), ColTextCyan, 1);

            TechNodeDefinition node;
            if (!TechTreeCatalog.TryGetNode(_computer.SelectedTechId, out node))
            {
                return;
            }

            TechTreeState treeState = TechTreeRuntime.State;
            TechNodeStatus status = treeState.GetNodeStatus(node.Id, _computer.ActiveTechId);

            int y = hdrY - 20;
            // 科技名 + 阶梯
            string fullName = LocalizationStore.T(node.LocKey + ".name");
            PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, y,
                PixelCanvasRenderer.TruncateTextToWidth(fullName, DetailW - 16, 1), ColTextMain, 1);
            y -= 18;

            string statusKey;
            Color32 statusCol;
            if (status == TechNodeStatus.Unlocked)
            {
                statusKey = "mfd.supercomputer.status.unlocked";
                statusCol = ColTextGreen;
            }
            else if (status == TechNodeStatus.Researching)
            {
                statusKey = "mfd.supercomputer.status.researching";
                statusCol = ColTextCyan;
            }
            else if (status == TechNodeStatus.Available)
            {
                statusKey = "mfd.supercomputer.status.available";
                statusCol = ColTextAmber;
            }
            else
            {
                statusKey = "mfd.supercomputer.status.locked";
                statusCol = ColTextRed;
            }
            string tierAndStatus = string.Format("T{0}  {1}", node.Tier, LocalizationStore.T(statusKey));
            PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, y, tierAndStatus, statusCol, 1);
            y -= 18;

            // 分割线
            PixelCanvasRenderer.FillRect(_detailPx, DetailW, DetailH, 8, y + 6, DetailW - 16, 1, ColBorder);

            // 消耗参数
            int nodeBuffered = _computer.Logic.GetBufferedChipsForNode(node);
            string boardsLine;
            if (node.RequiresAdvancedChip)
            {
                boardsLine = status == TechNodeStatus.Researching
                    ? LocalizationStore.T("mfd.supercomputer.req.adv_chips_prog", _computer.Logic.BoardsConsumed, node.CircuitBoardsRequired, nodeBuffered)
                    : LocalizationStore.T("mfd.supercomputer.req.adv_chips", node.CircuitBoardsRequired, nodeBuffered);
            }
            else
            {
                boardsLine = status == TechNodeStatus.Researching
                    ? LocalizationStore.T("mfd.supercomputer.req.boards_prog", _computer.Logic.BoardsConsumed, node.CircuitBoardsRequired, nodeBuffered)
                    : LocalizationStore.T("mfd.supercomputer.req.boards", node.CircuitBoardsRequired, nodeBuffered);
            }
            PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, y - 10, boardsLine,
                node.RequiresAdvancedChip ? ColTextCyan : ColTextAmber, 1);
            y -= 28;

            string hashLine = status == TechNodeStatus.Researching
                ? LocalizationStore.T("mfd.supercomputer.req.hash_prog", _computer.ComputedHashBlocks, node.HashBlocksRequired, _computer.HashBlocksPerSecond)
                : LocalizationStore.T("mfd.supercomputer.req.hash", node.HashBlocksRequired, _computer.HashBlocksPerSecond);
            PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, y, hashLine, ColTextMain, 1);
            y -= 16;

            string powerLine = LocalizationStore.T("mfd.supercomputer.req.power_const", _computer.ActivePowerW);
            PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, y, powerLine, ColTextDim, 1);
            y -= 16;

            string waterReqLine = node.RequiresWaterCooling
                ? LocalizationStore.T("mfd.supercomputer.req.water_need", node.WaterRequired)
                : LocalizationStore.T("mfd.supercomputer.req.water_none");
            PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, y, waterReqLine,
                node.RequiresWaterCooling ? ColTextCyan : ColTextDim, 1);
            y -= 22;

            // 冷却水箱液位条
            string pipeLabel = _computer.IsWaterPipeConnected
                ? (_computer.HasWaterPipeSource
                    ? LocalizationStore.T("mfd.supercomputer.pipe.ok")
                    : LocalizationStore.T("mfd.supercomputer.pipe.dry"))
                : LocalizationStore.T("mfd.supercomputer.pipe.none");
            string tankLine = LocalizationStore.T("mfd.supercomputer.tank", _computer.WaterAmount, _computer.WaterCapacity, pipeLabel);
            PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, y,
                PixelCanvasRenderer.TruncateTextToWidth(tankLine, DetailW - 16, 1), ColTextCyan, 1);
            y -= 12;

            int barW = DetailW - 16;
            PixelCanvasRenderer.FillRect(_detailPx, DetailW, DetailH, 8, y, barW, 8, ColLockedFill);
            int wFill = Mathf.Clamp(Mathf.RoundToInt(barW * _computer.WaterFillRatio), 0, barW);
            if (wFill > 0)
            {
                PixelCanvasRenderer.FillRect(_detailPx, DetailW, DetailH, 8, y, wFill, 8, ColTextCyan);
            }
            DrawRectOutline(_detailPx, DetailW, DetailH, 8, y, barW, 8, 1, ColBorder);
            y -= 20;

            // 当前计算进度条或阻塞提示
            if (_computer.HasActiveResearch)
            {
                int pct = Mathf.RoundToInt(_computer.ActiveProgress01 * 100f);
                SupercomputerStallReason stall = _computer.Logic.LastStallReason;
                string progLabel;
                Color32 progCol;
                if (stall == SupercomputerStallReason.NoBoards)
                {
                    TechNodeDefinition activeNode;
                    bool activeNeedsAdv = TechTreeCatalog.TryGetNode(_computer.ActiveTechId, out activeNode)
                        && activeNode != null && activeNode.RequiresAdvancedChip;
                    progLabel = LocalizationStore.T(
                        activeNeedsAdv ? "mfd.supercomputer.stall.adv_chips" : "mfd.supercomputer.stall.boards",
                        pct);
                    progCol = ColTextAmber;
                }
                else if (stall == SupercomputerStallReason.NoWater)
                {
                    progLabel = LocalizationStore.T("mfd.supercomputer.stall.water", pct);
                    progCol = ColTextRed;
                }
                else
                {
                    progLabel = LocalizationStore.T("mfd.supercomputer.computing", pct);
                    progCol = ColTextGreen;
                }
                PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, y, progLabel, progCol, 1);
                y -= 12;

                PixelCanvasRenderer.FillRect(_detailPx, DetailW, DetailH, 8, y, barW, 10, ColLockedFill);
                int pFill = Mathf.Clamp(Mathf.RoundToInt(barW * _computer.ActiveProgress01), 0, barW);
                if (pFill > 0)
                {
                    PixelCanvasRenderer.FillRect(_detailPx, DetailW, DetailH, 8, y, pFill, 10, progCol);
                }
                DrawRectOutline(_detailPx, DetailW, DetailH, 8, y, barW, 10, 1, ColBorder);
                y -= 20;
            }

            // 解锁物品列表
            PixelCanvasRenderer.FillRect(_detailPx, DetailW, DetailH, 8, y + 6, DetailW - 16, 1, ColBorder);
            PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 8, y - 10,
                LocalizationStore.T("mfd.supercomputer.unlocks_header"), ColTextDim, 1);
            y -= 26;

            for (int i = 0; i < node.UnlockedItemNames.Length && y >= 10; i++)
            {
                Item_Base itemBase = ItemManager.GetItemByName(node.UnlockedItemNames[i]);
                string disp = itemBase != null ? RaftGameFacade.GetItemDisplayName(itemBase) : null;
                if (string.IsNullOrEmpty(disp))
                {
                    disp = node.UnlockedItemNames[i];
                }
                string line = "- " + disp;
                PixelCanvasRenderer.DrawText(_detailPx, DetailW, DetailH, 10, y,
                    PixelCanvasRenderer.TruncateTextToWidth(line, DetailW - 18, 1), ColTextMain, 1);
                y -= 16;
            }
        }

        private struct GutterTrack
        {
            public int GutterCol;
            public int LaneIdx;
            public int MinY;
            public int MaxY;
            public string SharedSourceId;
        }

        private struct CorridorTrack
        {
            public int CorridorAfterRow;
            public int LaneIdx;
            public int MinX;
            public int MaxX;
        }

        private struct RoutedLink
        {
            public int[] Xs;
            public int[] Ys;
            public int PointCount;
            public int ArrowDir; // 0=Right, 1=Up, 2=Down
            public int ArrowTipX;
            public int ArrowTipY;
            public bool HasJunctionDot;
            public int DotX;
            public int DotY;
            public bool PrereqUnlocked;
            public bool IsFocused;
        }

        private static readonly int[] GutterLaneOffsets = new int[] { 14, 8, 20, 5, 23 };
        private static readonly int[] CorridorLaneOffsets = new int[] { 0, -4, 4, -7, 7 };

        private void DrawAllPrerequisiteLinks(
            TechNodeDefinition[] nodes,
            TechTreeState treeState,
            string selectedId,
            int panX,
            int panY)
        {
            if (nodes == null || nodes.Length == 0)
            {
                return;
            }

            bool hasSelection = !string.IsNullOrEmpty(selectedId);
            List<GutterTrack> gutterTracks = new List<GutterTrack>(32);
            List<CorridorTrack> corridorTracks = new List<CorridorTrack>(16);
            List<RoutedLink> routed = new List<RoutedLink>(32);

            for (int i = 0; i < nodes.Length; i++)
            {
                TechNodeDefinition target = nodes[i];
                for (int p = 0; p < target.Prerequisites.Length; p++)
                {
                    TechNodeDefinition prereq;
                    if (!TechTreeCatalog.TryGetNode(target.Prerequisites[p], out prereq))
                    {
                        continue;
                    }
                    bool prereqUnlocked = treeState.IsUnlocked(prereq.Id);
                    bool isFocused = hasSelection
                        && (string.Equals(prereq.Id, selectedId, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(target.Id, selectedId, StringComparison.OrdinalIgnoreCase));
                    routed.Add(RoutePrerequisiteLink(
                        nodes, prereq, target, panX, panY,
                        prereqUnlocked, isFocused,
                        gutterTracks, corridorTracks));
                }
            }

            // 3 遍 Z 序绘制：未聚焦暗线(锁/解)在下，聚焦高亮链路在最上层
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < routed.Count; i++)
                {
                    RoutedLink link = routed[i];
                    int linkPass = link.IsFocused ? 2 : (link.PrereqUnlocked ? 1 : 0);
                    if (linkPass != pass)
                    {
                        continue;
                    }

                    Color32 col;
                    if (link.IsFocused)
                    {
                        col = link.PrereqUnlocked ? ColLinkFocusUnlocked : ColLinkFocusLocked;
                    }
                    else if (!hasSelection)
                    {
                        col = link.PrereqUnlocked ? ColUnlockedEdge : ColBorder;
                    }
                    else
                    {
                        col = link.PrereqUnlocked ? ColLinkUnlockedDim : ColLinkLockedDim;
                    }

                    RenderRoutedLink(link, col);
                }
            }
        }

        private static RoutedLink RoutePrerequisiteLink(
            TechNodeDefinition[] nodes,
            TechNodeDefinition prereq,
            TechNodeDefinition target,
            int panX,
            int panY,
            bool prereqUnlocked,
            bool isFocused,
            List<GutterTrack> gutterTracks,
            List<CorridorTrack> corridorTracks)
        {
            int px, py, pw, ph;
            int tx, ty, tw, th;
            SupercomputerLogic.GetNodeScreenRect(prereq, panX, panY, out px, out py, out pw, out ph);
            SupercomputerLogic.GetNodeScreenRect(target, panX, panY, out tx, out ty, out tw, out th);

            int y0 = py + ph / 2;
            int y1 = ty + th / 2;

            // 多左侧前置入线端口错开（保持同行直连端口在中心，上下来源错开 ±8px）
            int leftPrereqCount = 0;
            for (int k = 0; k < target.Prerequisites.Length; k++)
            {
                TechNodeDefinition other;
                if (TechTreeCatalog.TryGetNode(target.Prerequisites[k], out other) && other.Column < target.Column)
                {
                    leftPrereqCount++;
                }
            }
            if (leftPrereqCount > 1 && prereq.Column < target.Column)
            {
                if (prereq.Row < target.Row)
                {
                    y1 += 8;
                }
                else if (prereq.Row > target.Row)
                {
                    y1 -= 8;
                }
            }

            RoutedLink res = new RoutedLink();
            res.PrereqUnlocked = prereqUnlocked;
            res.IsFocused = isFocused;

            // 1. 同列连线：无遮挡直接竖直连接；有遮挡时走本列左侧绕行
            if (prereq.Column == target.Column)
            {
                int minRow = Mathf.Min(prereq.Row, target.Row);
                int maxRow = Mathf.Max(prereq.Row, target.Row);
                bool blocked = false;
                for (int r = minRow + 1; r < maxRow; r++)
                {
                    if (HasNodeAt(nodes, prereq.Column, r))
                    {
                        blocked = true;
                        break;
                    }
                }

                if (!blocked)
                {
                    int cx = px + pw / 2;
                    if (target.Row < prereq.Row)
                    {
                        res.Xs = new int[] { cx, cx };
                        res.Ys = new int[] { py + ph, ty - 2 };
                        res.PointCount = 2;
                        res.ArrowDir = 1;
                        res.ArrowTipX = cx;
                        res.ArrowTipY = ty - 1;
                    }
                    else
                    {
                        res.Xs = new int[] { cx, cx };
                        res.Ys = new int[] { py, ty + th + 2 };
                        res.PointCount = 2;
                        res.ArrowDir = 2;
                        res.ArrowTipX = cx;
                        res.ArrowTipY = ty + th + 1;
                    }
                    return res;
                }

                int bypassX = prereq.Column == 0 ? (4 - panX) : (px - 6);
                int by0 = y0 - 4;
                int by1 = y1 + 4;
                res.Xs = new int[] { px, bypassX, bypassX, tx - 2 };
                res.Ys = new int[] { by0, by0, by1, by1 };
                res.PointCount = 4;
                res.ArrowDir = 0;
                res.ArrowTipX = tx - 1;
                res.ArrowTipY = by1;
                return res;
            }

            int x0 = px + pw;
            int x1 = tx - 2;
            int colDelta = target.Column - prereq.Column;

            // 2. 相邻列连线：同行纯水平直连；跨行按同源共享主干 + 无冲突泳道布线
            if (colDelta == 1)
            {
                if (Mathf.Abs(y0 - y1) <= 1)
                {
                    res.Xs = new int[] { x0, x1 };
                    res.Ys = new int[] { y1, y1 };
                    res.PointCount = 2;
                    res.ArrowDir = 0;
                    res.ArrowTipX = tx - 1;
                    res.ArrowTipY = y1;
                    return res;
                }

                int busX = AllocateGutterX(gutterTracks, prereq.Column, x0, y0, y1, prereq.Id);
                res.Xs = new int[] { x0, busX, busX, x1 };
                res.Ys = new int[] { y0, y0, y1, y1 };
                res.PointCount = 4;
                res.HasJunctionDot = true;
                res.DotX = busX;
                res.DotY = y0;
                res.ArrowDir = 0;
                res.ArrowTipX = tx - 1;
                res.ArrowTipY = y1;
                return res;
            }

            // 3. 跨多列连线：
            // 3a) 同行且中间列该行无卡片遮挡 -> 纯水平直线直穿
            bool sourceRowClear = IsRowClearAcross(nodes, prereq.Column + 1, target.Column - 1, prereq.Row);
            if (sourceRowClear && Mathf.Abs(y0 - y1) <= 1)
            {
                res.Xs = new int[] { x0, x1 };
                res.Ys = new int[] { y1, y1 };
                res.PointCount = 2;
                res.ArrowDir = 0;
                res.ArrowTipX = tx - 1;
                res.ArrowTipY = y1;
                return res;
            }

            // 3b) 源行在中间列全空 -> 先水平直穿，再在目标左侧槽道无冲突泳道转入
            if (sourceRowClear)
            {
                int targetGutterCol = target.Column - 1;
                int targetGutterBaseX = tx - (SupercomputerLogic.ColStepX - SupercomputerLogic.NodeBoxW);
                int enterX = AllocateGutterX(gutterTracks, targetGutterCol, targetGutterBaseX, y0, y1, null);
                res.Xs = new int[] { x0, enterX, enterX, x1 };
                res.Ys = new int[] { y0, y0, y1, y1 };
                res.PointCount = 4;
                res.ArrowDir = 0;
                res.ArrowTipX = tx - 1;
                res.ArrowTipY = y1;
                return res;
            }

            // 3c) 目标行在中间列全空 -> 先在源右侧槽道无冲突泳道转向，再水平直穿目标行
            bool targetRowClear = IsRowClearAcross(nodes, prereq.Column + 1, target.Column - 1, target.Row);
            if (targetRowClear)
            {
                int exitX = AllocateGutterX(gutterTracks, prereq.Column, x0, y0, y1, null);
                res.Xs = new int[] { x0, exitX, exitX, x1 };
                res.Ys = new int[] { y0, y0, y1, y1 };
                res.PointCount = 4;
                res.ArrowDir = 0;
                res.ArrowTipX = tx - 1;
                res.ArrowTipY = y1;
                return res;
            }

            // 3d) 源行与目标行在中间列均有卡片 -> 借道最近的行间 20px 安全走廊并分配无冲突 Y 泳道
            int corridorAfterRow;
            if (prereq.Row < target.Row)
            {
                corridorAfterRow = (prereq.Row + target.Row) / 2;
            }
            else if (prereq.Row > target.Row)
            {
                corridorAfterRow = (prereq.Row + target.Row) / 2;
            }
            else
            {
                corridorAfterRow = prereq.Row > 0 ? prereq.Row - 1 : 0;
            }

            int rowBottom = MainH - SupercomputerLogic.MarginTop - corridorAfterRow * SupercomputerLogic.RowStepY - SupercomputerLogic.NodeBoxH + panY;
            int nextRowTop = MainH - SupercomputerLogic.MarginTop - (corridorAfterRow + 1) * SupercomputerLogic.RowStepY + panY;
            int baseCorridorY = (rowBottom + nextRowTop) / 2;
            int corridorY = AllocateCorridorY(corridorTracks, corridorAfterRow, baseCorridorY, x0, x1);

            int exitLaneX = AllocateGutterX(gutterTracks, prereq.Column, x0, y0, corridorY, null);
            int enterGutterBaseX = tx - (SupercomputerLogic.ColStepX - SupercomputerLogic.NodeBoxW);
            int enterLaneX = AllocateGutterX(gutterTracks, target.Column - 1, enterGutterBaseX, corridorY, y1, null);

            res.Xs = new int[] { x0, exitLaneX, exitLaneX, enterLaneX, enterLaneX, x1 };
            res.Ys = new int[] { y0, y0, corridorY, corridorY, y1, y1 };
            res.PointCount = 6;
            res.ArrowDir = 0;
            res.ArrowTipX = tx - 1;
            res.ArrowTipY = y1;
            return res;
        }

        private static int AllocateGutterX(
            List<GutterTrack> tracks,
            int gutterCol,
            int colRightX,
            int yA,
            int yB,
            string sharedSourceId)
        {
            int minY = Mathf.Min(yA, yB);
            int maxY = Mathf.Max(yA, yB);

            // 同源相邻列共享同一竖干泳道
            if (!string.IsNullOrEmpty(sharedSourceId))
            {
                for (int i = 0; i < tracks.Count; i++)
                {
                    GutterTrack t = tracks[i];
                    if (t.GutterCol == gutterCol
                        && string.Equals(t.SharedSourceId, sharedSourceId, StringComparison.OrdinalIgnoreCase))
                    {
                        t.MinY = Mathf.Min(t.MinY, minY);
                        t.MaxY = Mathf.Max(t.MaxY, maxY);
                        tracks[i] = t;
                        return colRightX + GutterLaneOffsets[t.LaneIdx];
                    }
                }
            }

            int chosenLane = 0;
            for (int lane = 0; lane < GutterLaneOffsets.Length; lane++)
            {
                bool conflict = false;
                for (int i = 0; i < tracks.Count; i++)
                {
                    GutterTrack t = tracks[i];
                    if (t.GutterCol == gutterCol && t.LaneIdx == lane)
                    {
                        if (minY <= t.MaxY + 2 && maxY >= t.MinY - 2)
                        {
                            conflict = true;
                            break;
                        }
                    }
                }
                if (!conflict)
                {
                    chosenLane = lane;
                    break;
                }
            }

            GutterTrack added = new GutterTrack();
            added.GutterCol = gutterCol;
            added.LaneIdx = chosenLane;
            added.MinY = minY;
            added.MaxY = maxY;
            added.SharedSourceId = sharedSourceId;
            tracks.Add(added);
            return colRightX + GutterLaneOffsets[chosenLane];
        }

        private static int AllocateCorridorY(
            List<CorridorTrack> tracks,
            int corridorAfterRow,
            int baseCorridorY,
            int xA,
            int xB)
        {
            int minX = Mathf.Min(xA, xB);
            int maxX = Mathf.Max(xA, xB);
            int chosenLane = 0;
            for (int lane = 0; lane < CorridorLaneOffsets.Length; lane++)
            {
                bool conflict = false;
                for (int i = 0; i < tracks.Count; i++)
                {
                    CorridorTrack t = tracks[i];
                    if (t.CorridorAfterRow == corridorAfterRow && t.LaneIdx == lane)
                    {
                        if (minX <= t.MaxX + 2 && maxX >= t.MinX - 2)
                        {
                            conflict = true;
                            break;
                        }
                    }
                }
                if (!conflict)
                {
                    chosenLane = lane;
                    break;
                }
            }

            CorridorTrack added = new CorridorTrack();
            added.CorridorAfterRow = corridorAfterRow;
            added.LaneIdx = chosenLane;
            added.MinX = minX;
            added.MaxX = maxX;
            tracks.Add(added);
            return baseCorridorY + CorridorLaneOffsets[chosenLane];
        }

        private static bool IsRowClearAcross(TechNodeDefinition[] nodes, int startCol, int endCol, int row)
        {
            for (int c = startCol; c <= endCol; c++)
            {
                if (HasNodeAt(nodes, c, row))
                {
                    return false;
                }
            }
            return true;
        }

        private void RenderRoutedLink(RoutedLink link, Color32 col)
        {
            for (int i = 0; i + 1 < link.PointCount; i++)
            {
                int x0 = link.Xs[i];
                int y0 = link.Ys[i];
                int x1 = link.Xs[i + 1];
                int y1 = link.Ys[i + 1];
                if (y0 == y1)
                {
                    DrawHLine(_mainPx, MainW, MainH, x0, x1, y0, col);
                }
                else
                {
                    DrawVLine(_mainPx, MainW, MainH, x0, y0, y1, col);
                }
            }

            if (link.HasJunctionDot)
            {
                PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, link.DotX - 1, link.DotY - 1, 4, 4, col);
            }

            if (link.ArrowDir == 0)
            {
                DrawArrowRight(_mainPx, MainW, MainH, link.ArrowTipX, link.ArrowTipY, col);
            }
            else if (link.ArrowDir == 1)
            {
                DrawArrowUp(_mainPx, MainW, MainH, link.ArrowTipX, link.ArrowTipY, col);
            }
            else
            {
                DrawArrowDown(_mainPx, MainW, MainH, link.ArrowTipX, link.ArrowTipY, col);
            }
        }

        private static void DrawArrowRight(Color32[] buf, int w, int h, int tipX, int cy, Color32 col)
        {
            PixelCanvasRenderer.FillRect(buf, w, h, tipX - 1, cy, 2, 2, col);
            PixelCanvasRenderer.FillRect(buf, w, h, tipX - 3, cy - 1, 2, 4, col);
            PixelCanvasRenderer.FillRect(buf, w, h, tipX - 5, cy - 2, 2, 6, col);
        }

        private static void DrawArrowUp(Color32[] buf, int w, int h, int cx, int tipY, Color32 col)
        {
            PixelCanvasRenderer.FillRect(buf, w, h, cx, tipY - 1, 2, 2, col);
            PixelCanvasRenderer.FillRect(buf, w, h, cx - 1, tipY - 3, 4, 2, col);
            PixelCanvasRenderer.FillRect(buf, w, h, cx - 2, tipY - 5, 6, 2, col);
        }

        private static void DrawArrowDown(Color32[] buf, int w, int h, int cx, int tipY, Color32 col)
        {
            PixelCanvasRenderer.FillRect(buf, w, h, cx, tipY, 2, 2, col);
            PixelCanvasRenderer.FillRect(buf, w, h, cx - 1, tipY + 2, 4, 2, col);
            PixelCanvasRenderer.FillRect(buf, w, h, cx - 2, tipY + 4, 6, 2, col);
        }

        private static bool HasNodeAt(TechNodeDefinition[] nodes, int column, int row)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].Column == column && nodes[i].Row == row)
                {
                    return true;
                }
            }
            return false;
        }

        private static void ClearBuf(Color32[] buf, Color32 col)
        {
            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] = col;
            }
        }

        private static void DrawRectOutline(Color32[] buf, int w, int h, int x, int y, int rw, int rh, int thickness, Color32 col)
        {
            PixelCanvasRenderer.FillRect(buf, w, h, x, y, rw, thickness, col);
            PixelCanvasRenderer.FillRect(buf, w, h, x, y + rh - thickness, rw, thickness, col);
            PixelCanvasRenderer.FillRect(buf, w, h, x, y, thickness, rh, col);
            PixelCanvasRenderer.FillRect(buf, w, h, x + rw - thickness, y, thickness, rh, col);
        }

        private static void DrawHLine(Color32[] buf, int w, int h, int x0, int x1, int y, Color32 col)
        {
            int minX = Mathf.Min(x0, x1);
            int len = Mathf.Abs(x1 - x0) + 1;
            PixelCanvasRenderer.FillRect(buf, w, h, minX, y, len, 2, col);
        }

        private static void DrawVLine(Color32[] buf, int w, int h, int x, int y0, int y1, Color32 col)
        {
            int minY = Mathf.Min(y0, y1);
            int len = Mathf.Abs(y1 - y0) + 1;
            PixelCanvasRenderer.FillRect(buf, w, h, x, minY, 2, len, col);
        }
    }
}
