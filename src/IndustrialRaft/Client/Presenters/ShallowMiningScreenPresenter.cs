using IndustrialRaft.Compat;
using IndustrialRaft.Machines;
using IndustrialRaft.Machines.Mining;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 浅海自动采矿平台客户端专属 320×256 3D 筛选终端屏渲染器（ServerOnly 零挂载）。
    /// </summary>
    public sealed class ShallowMiningScreenPresenter : MonoBehaviour, IClientPresenter
    {
        private const int ScreenW = ShallowMiningLogic.ScreenW;
        private const int ScreenH = ShallowMiningLogic.ScreenH;
        private const float ActiveRefreshInterval = 0.25f;

        private ShallowMiningPlatformNode _platform;
        private bool _initialized;
        private bool _dirty = true;
        private float _refreshTimer;

        private Texture2D _tex;
        private Color32[] _px;
        private Material _mat;

        private static readonly Color32 ColBg = new Color32(8, 16, 22, 255);
        private static readonly Color32 ColOffBg = new Color32(5, 8, 10, 255);
        private static readonly Color32 ColHeaderBg = new Color32(14, 30, 42, 255);
        private static readonly Color32 ColBorder = new Color32(38, 76, 98, 255);
        private static readonly Color32 ColCellOff = new Color32(16, 24, 30, 255);
        private static readonly Color32 ColCellOn = new Color32(16, 56, 70, 255);
        private static readonly Color32 ColCellOnEdge = new Color32(64, 220, 255, 255);
        private static readonly Color32 ColBtnFill = new Color32(22, 42, 54, 255);
        private static readonly Color32 ColStartFill = new Color32(16, 78, 48, 255);
        private static readonly Color32 ColStartEdge = new Color32(72, 236, 148, 255);
        private static readonly Color32 ColStopFill = new Color32(88, 28, 24, 255);
        private static readonly Color32 ColStopEdge = new Color32(246, 98, 86, 255);
        private static readonly Color32 ColBarBg = new Color32(18, 30, 38, 255);
        private static readonly Color32 ColBarFill = new Color32(56, 218, 255, 255);
        private static readonly Color32 ColTextMain = new Color32(226, 242, 248, 255);
        private static readonly Color32 ColTextDim = new Color32(126, 152, 166, 255);
        private static readonly Color32 ColTextGreen = new Color32(86, 236, 148, 255);
        private static readonly Color32 ColTextCyan = new Color32(82, 228, 255, 255);
        private static readonly Color32 ColTextAmber = new Color32(248, 196, 72, 255);
        private static readonly Color32 ColTextRed = new Color32(246, 86, 76, 255);

        public void Bind(ShallowMiningPlatformNode platform)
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

            if (_platform.Logic.LastStatus == ShallowMiningStatus.Harvesting && _platform.IsScreenInteractive)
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
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, ScreenH - 34, ScreenW, 34, ColHeaderBg);
            DrawRectOutline(0, 0, ScreenW, ScreenH, ColBorder);

            ShallowMiningLogic logic = _platform.Logic;
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, 10, ScreenH - 23,
                LocalizationStore.T("mfd.shallow_mining.title"), ColTextCyan, 1);

            string tgtText = LocalizationStore.T("mfd.shallow_mining.targets", logic.GetTotalMatchingNearbyCount());
            int tw = PixelCanvasRenderer.MeasureTextWidth(tgtText, 1);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, ScreenW - tw - 10, ScreenH - 23, tgtText, ColTextAmber, 1);

            if (_platform.IsGridTripped || !_platform.IsPowered)
            {
                string err = LocalizationStore.T(_platform.IsGridTripped
                    ? "mfd.shallow_mining.state.tripped"
                    : "mfd.shallow_mining.state.nopower");
                int ew = PixelCanvasRenderer.MeasureTextWidth(err, 2);
                PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, (ScreenW - ew) / 2, ScreenH / 2 - 10, err, ColTextRed, 2);
                ApplyPixels(0.65f);
                return;
            }

            // 8 项水下采集目标筛选格（2列×4行）
            for (int i = 0; i < ShallowMiningLogic.FilterItemNames.Length; i++)
            {
                int rx, ry, rw, rh;
                ShallowMiningLogic.GetFilterCellRect(i, out rx, out ry, out rw, out rh);
                bool enabled = logic.IsFilterEnabled(i);
                int nearCnt = logic.GetNearbyCount(i);

                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, rx, ry, rw, rh, enabled ? ColCellOn : ColCellOff);
                DrawRectOutline(rx, ry, rw, rh, enabled ? ColCellOnEdge : ColBorder);

                // 复选框
                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, rx + 6, ry + 8, 12, 12, enabled ? ColTextGreen : ColOffBg);
                DrawRectOutline(rx + 6, ry + 8, 12, 12, enabled ? ColStartEdge : ColBorder);

                string itemDisplay = ResolveDisplayName(ShallowMiningLogic.FilterItemNames[i]);
                string label = PixelCanvasRenderer.TruncateTextToWidth(itemDisplay, rw - 54, 1);
                PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, rx + 24, ry + 9, label, enabled ? ColTextMain : ColTextDim, 1);

                string cntStr = nearCnt.ToString();
                int cw = PixelCanvasRenderer.MeasureTextWidth(cntStr, 1);
                PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, rx + rw - cw - 6, ry + 9, cntStr,
                    nearCnt > 0 ? ColTextAmber : ColTextDim, 1);
            }

            // 按钮条：全选 / 清空 / 启动停止
            int bx, by, bw, bh;
            ShallowMiningLogic.GetSelectAllButtonRect(out bx, out by, out bw, out bh);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, bx, by, bw, bh, ColBtnFill);
            DrawRectOutline(bx, by, bw, bh, ColBorder);
            PixelCanvasRenderer.DrawTextCentered(_px, ScreenW, ScreenH, bx + bw / 2, by + 7,
                LocalizationStore.T("mfd.shallow_mining.btn_all"), ColTextMain, 1);

            ShallowMiningLogic.GetClearAllButtonRect(out bx, out by, out bw, out bh);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, bx, by, bw, bh, ColBtnFill);
            DrawRectOutline(bx, by, bw, bh, ColBorder);
            PixelCanvasRenderer.DrawTextCentered(_px, ScreenW, ScreenH, bx + bw / 2, by + 7,
                LocalizationStore.T("mfd.shallow_mining.btn_none"), ColTextDim, 1);

            ShallowMiningLogic.GetStartStopButtonRect(out bx, out by, out bw, out bh);
            bool running = logic.IsMiningEnabled;
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, bx, by, bw, bh, running ? ColStopFill : ColStartFill);
            DrawRectOutline(bx, by, bw, bh, running ? ColStopEdge : ColStartEdge);
            PixelCanvasRenderer.DrawTextCentered(_px, ScreenW, ScreenH, bx + bw / 2, by + 7,
                LocalizationStore.T(running ? "mfd.shallow_mining.btn_stop" : "mfd.shallow_mining.btn_start"),
                running ? ColTextRed : ColTextGreen, 1);

            // 底部出料状态 + 进度条
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, 0, ScreenW, 42, ColHeaderBg);
            DrawRectOutline(0, 0, ScreenW, 42, ColBorder);

            string cargoText = LocalizationStore.T("mfd.shallow_mining.cargo", logic.OutputCount, ShallowMiningLogic.MaxOutputBuffer);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, 10, 24, cargoText, ColTextGreen, 1);

            string stText;
            Color32 stCol = ColTextAmber;
            if (logic.LastStatus == ShallowMiningStatus.Harvesting)
            {
                stText = LocalizationStore.T("mfd.shallow_mining.state.harvesting", Mathf.RoundToInt(logic.HarvestProgress01 * 100f));
                stCol = ColTextCyan;
            }
            else if (logic.LastStatus == ShallowMiningStatus.NeedAnchor) stText = LocalizationStore.T("mfd.shallow_mining.state.need_anchor");
            else if (logic.LastStatus == ShallowMiningStatus.NoTarget) stText = LocalizationStore.T("mfd.shallow_mining.state.no_target");
            else if (logic.LastStatus == ShallowMiningStatus.OutputFull) stText = LocalizationStore.T("mfd.shallow_mining.state.output_full");
            else { stText = LocalizationStore.T("mfd.shallow_mining.state.idle"); stCol = ColTextDim; }

            int sw = PixelCanvasRenderer.MeasureTextWidth(stText, 1);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, ScreenW - sw - 10, 24, stText, stCol, 1);

            int barX = 10;
            int barY = 7;
            int barW = ScreenW - 20;
            int barH = 10;
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, barX, barY, barW, barH, ColBarBg);
            DrawRectOutline(barX, barY, barW, barH, ColBorder);
            if (logic.LastStatus == ShallowMiningStatus.Harvesting)
            {
                int fillW = Mathf.RoundToInt((barW - 2) * logic.HarvestProgress01);
                if (fillW > 0) PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, barX + 1, barY + 1, fillW, barH - 2, ColBarFill);
            }

            ApplyPixels(0.95f);
        }

        private static string ResolveDisplayName(string uniqueName)
        {
            Item_Base item = ItemManager.GetItemByName(uniqueName);
            return item != null ? RaftGameFacade.GetItemDisplayName(item) : uniqueName;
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
