using IndustrialRaft.Machines;
using IndustrialRaft.Machines.Mining;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 深海自动采矿平台客户端专属 320×256 声呐与钻探终端渲染器（ServerOnly 零挂载）：
    /// - 左侧显示以当前坐标为中心的 5×5 海底矿脉声呐格网（多金属脉/铁铜富矿/热液钛脉/贫瘠枯竭）；
    /// - 右侧显示当前矿脉储量、合金钻头耐久、冷却淡水液位、声呐扫描与下钻/收杆按钮。
    /// </summary>
    public sealed class DeepMiningScreenPresenter : MonoBehaviour, IClientPresenter
    {
        private const int ScreenW = DeepMiningLogic.ScreenW;
        private const int ScreenH = DeepMiningLogic.ScreenH;
        private const float ActiveRefreshInterval = 0.20f;

        private DeepMiningPlatformNode _platform;
        private bool _initialized;
        private bool _dirty = true;
        private float _refreshTimer;

        private Texture2D _tex;
        private Color32[] _px;
        private Material _mat;

        private static readonly Color32 ColBg = new Color32(7, 14, 22, 255);
        private static readonly Color32 ColOffBg = new Color32(5, 8, 10, 255);
        private static readonly Color32 ColHeaderBg = new Color32(12, 26, 40, 255);
        private static readonly Color32 ColBorder = new Color32(36, 76, 102, 255);
        private static readonly Color32 ColVeinNone = new Color32(14, 22, 28, 255);
        private static readonly Color32 ColVeinPoly = new Color32(158, 114, 34, 255);
        private static readonly Color32 ColVeinRich = new Color32(30, 134, 168, 255);
        private static readonly Color32 ColVeinTi = new Color32(158, 56, 178, 255);
        private static readonly Color32 ColVeinDepleted = new Color32(32, 36, 40, 255);
        private static readonly Color32 ColCenterEdge = new Color32(110, 255, 165, 255);
        private static readonly Color32 ColBtnPing = new Color32(18, 52, 76, 255);
        private static readonly Color32 ColStartFill = new Color32(16, 78, 48, 255);
        private static readonly Color32 ColStartEdge = new Color32(72, 236, 148, 255);
        private static readonly Color32 ColStopFill = new Color32(88, 28, 24, 255);
        private static readonly Color32 ColStopEdge = new Color32(246, 98, 86, 255);
        private static readonly Color32 ColBarBg = new Color32(16, 28, 38, 255);
        private static readonly Color32 ColBarWater = new Color32(42, 168, 248, 255);
        private static readonly Color32 ColBarDrill = new Color32(86, 236, 148, 255);
        private static readonly Color32 ColTextMain = new Color32(226, 242, 248, 255);
        private static readonly Color32 ColTextDim = new Color32(126, 152, 166, 255);
        private static readonly Color32 ColTextGreen = new Color32(86, 236, 148, 255);
        private static readonly Color32 ColTextCyan = new Color32(82, 228, 255, 255);
        private static readonly Color32 ColTextAmber = new Color32(248, 196, 72, 255);
        private static readonly Color32 ColTextRed = new Color32(246, 86, 76, 255);
        private static readonly Color32 ColTextMagenta = new Color32(236, 132, 255, 255);

        public void Bind(DeepMiningPlatformNode platform)
        {
            if (platform == null) return;
            if (_initialized && _platform == platform)
            {
                MarkDirty();
                return;
            }
            _platform = platform;
            _initialized = true;

            if (_tex == null)
            {
                _tex = new Texture2D(ScreenW, ScreenH, TextureFormat.RGBA32, false);
                _tex.filterMode = FilterMode.Point;
                _tex.wrapMode = TextureWrapMode.Clamp;
                _px = new Color32[ScreenW * ScreenH];
            }

            if (_platform.screenRenderer != null)
            {
                _mat = _platform.screenRenderer.material;
                if (_mat != null)
                {
                    _mat.mainTexture = _tex;
                    _mat.color = Color.white;
                    if (_mat.HasProperty("_EmissionMap")) _mat.SetTexture("_EmissionMap", _tex);
                    if (_mat.HasProperty("_EmissionColor"))
                    {
                        _mat.EnableKeyword("_EMISSION");
                        _mat.SetColor("_EmissionColor", Color.white * 0.92f);
                    }
                }
            }

            _dirty = true;
            RedrawNow();
        }

        public void MarkDirty() { _dirty = true; }
        public void RefreshImmediate() { _dirty = false; RedrawNow(); }

        private void Update()
        {
            if (!_initialized || _platform == null || !_platform.IsPlaced) return;

            DeepMiningLogic logic = _platform.Logic;
            bool needPeriodic = _platform.IsScreenInteractive && (
                logic.LastStatus == DeepMiningStatus.Mining
                || logic.LastStatus == DeepMiningStatus.Deploying
                || logic.LastStatus == DeepMiningStatus.Retracting
                || logic.SonarPingPulse01 > 0.01f);

            if (needPeriodic)
            {
                Camera cam = Helper.MainCamera;
                if (cam == null || (cam.transform.position - transform.position).sqrMagnitude <= 576f)
                {
                    _refreshTimer += Time.deltaTime;
                    if (_refreshTimer >= ActiveRefreshInterval)
                    {
                        _refreshTimer = 0f;
                        _dirty = true;
                    }
                }
            }

            if (_dirty)
            {
                _dirty = false;
                RedrawNow();
            }
        }

        private void OnDestroy()
        {
            if (_tex != null)
            {
                Destroy(_tex);
                _tex = null;
            }
        }

        private void RedrawNow()
        {
            if (_tex == null || _px == null || _platform == null) return;

            if (!_platform.IsSwitchOn)
            {
                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, 0, ScreenW, ScreenH, ColOffBg);
                ApplyPixels(0.08f);
                return;
            }

            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, 0, ScreenW, ScreenH, ColBg);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, ScreenH - 32, ScreenW, 32, ColHeaderBg);
            DrawRectOutline(0, 0, ScreenW, ScreenH, ColBorder);

            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, 10, ScreenH - 22,
                LocalizationStore.T("mfd.deep_mining.title"), ColTextCyan, 1);

            DeepMiningLogic logic = _platform.Logic;
            string cargoText = LocalizationStore.T("mfd.deep_mining.cargo", logic.OutputCount, DeepMiningLogic.MaxOutputBuffer);
            int cw = PixelCanvasRenderer.MeasureTextWidth(cargoText, 1);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, ScreenW - cw - 10, ScreenH - 22, cargoText, ColTextGreen, 1);

            if (_platform.IsGridTripped || !_platform.IsPowered)
            {
                string err = LocalizationStore.T(_platform.IsGridTripped
                    ? "mfd.deep_mining.state.tripped"
                    : "mfd.deep_mining.state.nopower");
                int ew = PixelCanvasRenderer.MeasureTextWidth(err, 2);
                PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, (ScreenW - ew) / 2, ScreenH / 2 - 10, err, ColTextRed, 2);
                ApplyPixels(0.65f);
                return;
            }

            // 左侧 5×5 海底矿脉声呐格网
            int gridOriginX = 10;
            int gridOriginY = 62;
            int cellPx = 30;
            int cx0 = _platform.CurrentCellX;
            int cz0 = _platform.CurrentCellZ;
            DeepSeabedVeinLedger ledger = DeepMiningPlatformNode.GlobalVeinLedger;

            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int gx = gridOriginX + (dx + 2) * cellPx;
                    int gy = gridOriginY + (dz + 2) * cellPx;

                    DeepSeabedCellInfo info;
                    int rem = ledger.GetRemainingReserve(cx0 + dx, cz0 + dz, out info);
                    Color32 fill = GetVeinCellColor(info.Kind, rem, info.InitialReserve);

                    PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, gx + 1, gy + 1, cellPx - 2, cellPx - 2, fill);
                    DrawRectOutline(gx, gy, cellPx, cellPx, (dx == 0 && dz == 0) ? ColCenterEdge : ColBorder);

                    if (dx == 0 && dz == 0)
                    {
                        DrawRectOutline(gx + 1, gy + 1, cellPx - 2, cellPx - 2, ColCenterEdge);
                    }
                }
            }

            // 声呐脉冲高亮框
            if (logic.SonarPingPulse01 > 0.05f)
            {
                int expand = Mathf.RoundToInt((1f - logic.SonarPingPulse01) * 70f);
                int px0 = Mathf.Clamp(gridOriginX + 75 - expand, gridOriginX, gridOriginX + 148);
                int py0 = Mathf.Clamp(gridOriginY + 75 - expand, gridOriginY, gridOriginY + 148);
                int pw = Mathf.Clamp(expand * 2, 4, 150 - (px0 - gridOriginX));
                int ph = Mathf.Clamp(expand * 2, 4, 150 - (py0 - gridOriginY));
                DrawRectOutline(px0, py0, pw, ph, ColTextCyan);
            }

            // 左下状态与钻探进度条
            string statusLine;
            Color32 statusCol = ColTextAmber;
            if (logic.LastStatus == DeepMiningStatus.Mining)
            {
                statusLine = LocalizationStore.T("mfd.deep_mining.state.mining", Mathf.RoundToInt(logic.CycleProgress01 * 100f));
                statusCol = ColTextGreen;
            }
            else if (logic.LastStatus == DeepMiningStatus.Deploying)
            {
                statusLine = LocalizationStore.T("mfd.deep_mining.state.deploying", Mathf.RoundToInt(logic.DrillDeploy01 * 100f));
                statusCol = ColTextCyan;
            }
            else if (logic.LastStatus == DeepMiningStatus.Retracting)
            {
                statusLine = LocalizationStore.T("mfd.deep_mining.state.retracting", Mathf.RoundToInt(logic.DrillDeploy01 * 100f));
                statusCol = ColTextCyan;
            }
            else if (logic.LastStatus == DeepMiningStatus.NeedAnchor) statusLine = LocalizationStore.T("mfd.deep_mining.state.need_anchor");
            else if (logic.LastStatus == DeepMiningStatus.ShallowWater) statusLine = LocalizationStore.T("mfd.deep_mining.state.shallow");
            else if (logic.LastStatus == DeepMiningStatus.NoVein) statusLine = LocalizationStore.T("mfd.deep_mining.state.no_vein");
            else if (logic.LastStatus == DeepMiningStatus.VeinDepleted) statusLine = LocalizationStore.T("mfd.deep_mining.state.depleted");
            else if (logic.LastStatus == DeepMiningStatus.NeedDrillBit) statusLine = LocalizationStore.T("mfd.deep_mining.state.need_bit");
            else if (logic.LastStatus == DeepMiningStatus.NeedWater) statusLine = LocalizationStore.T("mfd.deep_mining.state.need_water");
            else if (logic.LastStatus == DeepMiningStatus.OutputFull) statusLine = LocalizationStore.T("mfd.deep_mining.state.output_full");
            else { statusLine = LocalizationStore.T("mfd.deep_mining.state.idle"); statusCol = ColTextDim; }

            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, 10, 38,
                PixelCanvasRenderer.TruncateTextToWidth(statusLine, 152, 1), statusCol, 1);

            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 10, 16, 150, 14, ColBarBg);
            DrawRectOutline(10, 16, 150, 14, ColBorder);
            float barVal = logic.LastStatus == DeepMiningStatus.Mining ? logic.CycleProgress01 : logic.DrillDeploy01;
            int fillW = Mathf.RoundToInt(148f * Mathf.Clamp01(barVal));
            if (fillW > 0)
            {
                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 11, 17, fillW, 12, ColBarDrill);
            }

            // 右侧遥测区
            int rx = 172;
            DeepSeabedCellInfo curCell;
            int curRem = ledger.GetRemainingReserve(cx0, cz0, out curCell);
            string veinName = GetVeinName(curCell.Kind);
            Color32 veinCol = curCell.Kind == DeepVeinKind.TitaniumHydrothermal ? ColTextMagenta
                : (curCell.Kind == DeepVeinKind.IronCopperRich ? ColTextCyan
                : (curCell.Kind == DeepVeinKind.Polymetallic ? ColTextAmber : ColTextDim));

            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, rx, 200, veinName, veinCol, 1);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, rx, 180,
                LocalizationStore.T("mfd.deep_mining.reserve", curRem, curCell.InitialReserve), ColTextMain, 1);

            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, rx, 154,
                LocalizationStore.T("mfd.deep_mining.bits", logic.BufferedDrillBits, logic.ActiveBitCharges, DeepMiningLogic.ChargesPerDrillBit),
                logic.HasAnyDrillBitReady ? ColTextGreen : ColTextRed, 1);

            int curWater = Mathf.RoundToInt(_platform.FreshWaterAmount);
            int capWater = Mathf.RoundToInt(_platform.FreshWaterCapacity);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, rx, 128,
                LocalizationStore.T("mfd.deep_mining.water", curWater, capWater),
                _platform.HasWaterPipeConnected && curWater >= DeepMiningLogic.FreshWaterPerCycle ? ColTextCyan : ColTextRed, 1);

            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, rx, 110, 138, 12, ColBarBg);
            DrawRectOutline(rx, 110, 138, 12, ColBorder);
            int wFill = Mathf.RoundToInt(136f * Mathf.Clamp01(_platform.FreshWaterFillRatio));
            if (wFill > 0)
            {
                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, rx + 1, 111, wFill, 10, ColBarWater);
            }

            // 声呐扫描按钮
            int bx, by, bw, bh;
            DeepMiningLogic.GetSonarPingButtonRect(out bx, out by, out bw, out bh);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, bx, by, bw, bh, ColBtnPing);
            DrawRectOutline(bx, by, bw, bh, ColTextCyan);
            PixelCanvasRenderer.DrawTextCentered(_px, ScreenW, ScreenH, bx + bw / 2, by + 7,
                LocalizationStore.T("mfd.deep_mining.btn_ping"), ColTextCyan, 1);

            // 下钻 / 收杆按钮
            DeepMiningLogic.GetStartStopButtonRect(out bx, out by, out bw, out bh);
            bool running = logic.IsMiningEnabled;
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, bx, by, bw, bh, running ? ColStopFill : ColStartFill);
            DrawRectOutline(bx, by, bw, bh, running ? ColStopEdge : ColStartEdge);
            PixelCanvasRenderer.DrawTextCentered(_px, ScreenW, ScreenH, bx + bw / 2, by + 8,
                LocalizationStore.T(running ? "mfd.deep_mining.btn_stop" : "mfd.deep_mining.btn_start"),
                running ? ColTextRed : ColTextGreen, 1);

            ApplyPixels(0.95f);
        }

        private static string GetVeinName(DeepVeinKind kind)
        {
            if (kind == DeepVeinKind.Polymetallic) return LocalizationStore.T("mfd.deep_mining.vein.poly");
            if (kind == DeepVeinKind.IronCopperRich) return LocalizationStore.T("mfd.deep_mining.vein.rich");
            if (kind == DeepVeinKind.TitaniumHydrothermal) return LocalizationStore.T("mfd.deep_mining.vein.ti");
            return LocalizationStore.T("mfd.deep_mining.vein.none");
        }

        private static Color32 GetVeinCellColor(DeepVeinKind kind, int remaining, int initial)
        {
            if (kind == DeepVeinKind.None || initial <= 0) return ColVeinNone;
            if (remaining <= 0) return ColVeinDepleted;
            if (kind == DeepVeinKind.Polymetallic) return ColVeinPoly;
            if (kind == DeepVeinKind.IronCopperRich) return ColVeinRich;
            return ColVeinTi;
        }

        private void DrawRectOutline(int x, int y, int w, int h, Color32 col)
        {
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, x, y, w, 1, col);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, x, y + h - 1, w, 1, col);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, x, y, 1, h, col);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, x + w - 1, y, 1, h, col);
        }

        private void ApplyPixels(float emissionStrength)
        {
            _tex.SetPixels32(_px);
            _tex.Apply(false, false);
            if (_mat != null && _mat.HasProperty("_EmissionColor"))
            {
                _mat.SetColor("_EmissionColor", Color.white * emissionStrength);
            }
        }
    }
}
