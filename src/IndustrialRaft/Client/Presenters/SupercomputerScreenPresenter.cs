using System;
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
            }
            if (_computer.computeLedRenderer != null)
            {
                _computeLedMat = _computer.computeLedRenderer.material;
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
            UpdateHardwareIndicators(Time.time);

            if (_computer.HasActiveResearch && _computer.IsScreenInteractive)
            {
                _refreshTimer += dt;
                if (_refreshTimer >= ActiveRefreshInterval)
                {
                    _refreshTimer = 0f;
                    _dirty = true;
                }
            }
            else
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
                ApplyLedColor(_statusLedMat, c, em);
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
                ApplyLedColor(_computeLedMat, c, em);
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

        private static void ApplyLedColor(Material mat, Color col, float emission)
        {
            mat.color = col;
            if (mat.HasProperty("_EmissionColor"))
            {
                if (emission > 0.01f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", col * emission);
                }
                else
                {
                    mat.SetColor("_EmissionColor", Color.black);
                }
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

            // 先绘制前置依赖连线（双遍 Z 序：未解锁灰线在下、已解锁绿线在上，配 PCB 总线节点与方向箭头）
            TechNodeDefinition[] nodes = TechTreeCatalog.GetAllNodes();
            for (int pass = 0; pass < 2; pass++)
            {
                bool drawUnlockedPass = (pass == 1);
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
                        if (prereqUnlocked != drawUnlockedPass)
                        {
                            continue;
                        }
                        Color32 lineCol = prereqUnlocked ? ColUnlockedEdge : ColBorder;
                        DrawPrerequisiteLink(nodes, prereq, target, panX, panY, lineCol);
                    }
                }
            }

            // 再绘制全部科技节点卡片（随 panX / panY 平移）
            string selectedId = _computer.SelectedTechId;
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

        private void DrawPrerequisiteLink(TechNodeDefinition[] nodes, TechNodeDefinition prereq, TechNodeDefinition target, int panX, int panY, Color32 lineCol)
        {
            int px, py, pw, ph;
            int tx, ty, tw, th;
            SupercomputerLogic.GetNodeScreenRect(prereq, panX, panY, out px, out py, out pw, out ph);
            SupercomputerLogic.GetNodeScreenRect(target, panX, panY, out tx, out ty, out tw, out th);

            int y0 = py + ph / 2;
            int y1 = ty + th / 2;

            // 若目标节点有多个来自左侧的前置连线，按上下方位错开入线端口，避免重合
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

            // 1. 同列连线：无遮挡时居中直连并加方向箭头；有遮挡时走本列左侧通道绕行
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
                        // 目标在上方：由 prereq 顶边向上连至 target 底边
                        DrawVLine(_mainPx, MainW, MainH, cx, py + ph, ty - 2, lineCol);
                        DrawArrowUp(_mainPx, MainW, MainH, cx, ty - 1, lineCol);
                    }
                    else
                    {
                        // 目标在下方：由 prereq 底边向下连至 target 顶边
                        DrawVLine(_mainPx, MainW, MainH, cx, ty + th + 2, py, lineCol);
                        DrawArrowDown(_mainPx, MainW, MainH, cx, ty + th + 1, lineCol);
                    }
                    return;
                }

                int bypassX = prereq.Column == 0 ? (4 - panX) : (px - 6);
                int by0 = y0 - 4;
                int by1 = y1 + 4;
                DrawHLine(_mainPx, MainW, MainH, bypassX, px, by0, lineCol);
                DrawVLine(_mainPx, MainW, MainH, bypassX, by0, by1, lineCol);
                DrawHLine(_mainPx, MainW, MainH, bypassX, tx - 2, by1, lineCol);
                DrawArrowRight(_mainPx, MainW, MainH, tx - 1, by1, lineCol);
                return;
            }

            // 2. 相邻列连线：同行直连；跨行沿 28px 列间走廊共享总线（带焊点圆点与右向箭头）
            int colDelta = target.Column - prereq.Column;
            if (colDelta == 1)
            {
                int x0 = px + pw;
                int x1 = tx - 2;
                if (Mathf.Abs(y0 - y1) <= 1)
                {
                    DrawHLine(_mainPx, MainW, MainH, x0, x1, y1, lineCol);
                    DrawArrowRight(_mainPx, MainW, MainH, tx - 1, y1, lineCol);
                    return;
                }

                int busX = x0 + 14;
                DrawHLine(_mainPx, MainW, MainH, x0, busX, y0, lineCol);
                DrawVLine(_mainPx, MainW, MainH, busX, y0, y1, lineCol);
                DrawHLine(_mainPx, MainW, MainH, busX, x1, y1, lineCol);
                PixelCanvasRenderer.FillRect(_mainPx, MainW, MainH, busX - 1, y0 - 1, 4, 4, lineCol);
                DrawArrowRight(_mainPx, MainW, MainH, tx - 1, y1, lineCol);
                return;
            }

            // 3. 跨多列连线：优先检查源行在中间列是否全空（全空则直穿空行并在目标左走廊转入，绝不绕远路或穿节点）
            bool sourceRowClear = true;
            for (int c = prereq.Column + 1; c < target.Column; c++)
            {
                if (HasNodeAt(nodes, c, prereq.Row))
                {
                    sourceRowClear = false;
                    break;
                }
            }
            if (sourceRowClear)
            {
                int x0 = px + pw;
                int x1 = tx - 2;
                if (Mathf.Abs(y0 - y1) <= 1)
                {
                    DrawHLine(_mainPx, MainW, MainH, x0, x1, y1, lineCol);
                    DrawArrowRight(_mainPx, MainW, MainH, tx - 1, y1, lineCol);
                    return;
                }

                // 错开相邻列总线（busX = tx - 14），跨列线使用 tx - 20 独立泳道
                int laneX = tx - 20;
                DrawHLine(_mainPx, MainW, MainH, x0, laneX, y0, lineCol);
                DrawVLine(_mainPx, MainW, MainH, laneX, y0, y1, lineCol);
                DrawHLine(_mainPx, MainW, MainH, laneX, x1, y1, lineCol);
                DrawArrowRight(_mainPx, MainW, MainH, tx - 1, y1, lineCol);
                return;
            }

            // 兜底：中间列源行被占用时，借道行间 20px 水平走廊绕行
            int corridorAfterRow = prereq.Row < target.Row ? (target.Row - 1) : target.Row;
            int rowBottom = MainH - SupercomputerLogic.MarginTop - corridorAfterRow * SupercomputerLogic.RowStepY - SupercomputerLogic.NodeBoxH + panY;
            int nextRowTop = MainH - SupercomputerLogic.MarginTop - (corridorAfterRow + 1) * SupercomputerLogic.RowStepY + panY;
            int corridorY = (rowBottom + nextRowTop) / 2;

            int exitX = px + pw + 8;
            int enterX = tx - 18;
            DrawHLine(_mainPx, MainW, MainH, px + pw, exitX, y0, lineCol);
            DrawVLine(_mainPx, MainW, MainH, exitX, y0, corridorY, lineCol);
            DrawHLine(_mainPx, MainW, MainH, exitX, enterX, corridorY, lineCol);
            DrawVLine(_mainPx, MainW, MainH, enterX, corridorY, y1, lineCol);
            DrawHLine(_mainPx, MainW, MainH, enterX, tx - 2, y1, lineCol);
            DrawArrowRight(_mainPx, MainW, MainH, tx - 1, y1, lineCol);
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
