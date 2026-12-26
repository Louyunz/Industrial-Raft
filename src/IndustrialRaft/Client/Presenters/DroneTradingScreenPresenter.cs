using System;
using IndustrialRaft.Compat;
using IndustrialRaft.Machines;
using IndustrialRaft.Machines.DroneTrading;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 无人机交易站客户端专属 320×256 MFD 终端屏渲染器（ServerOnly 下零挂载、零纹理开销）：
    /// - 顶部显示标题与当前垃圾块库存；
    /// - 中部滚动展示 6 条可点选商品报价（高亮当前选中项）；
    /// - 底部显示货舱状态、无人机运行状态与飞行兑换进度条。
    /// </summary>
    public sealed class DroneTradingScreenPresenter : MonoBehaviour, IClientPresenter
    {
        private const int ScreenW = DroneTradingStationLogic.ScreenW;
        private const int ScreenH = DroneTradingStationLogic.ScreenH;
        private const float ActiveRefreshInterval = 0.25f;

        private DroneTradingStationNode _station;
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
        private static readonly Color32 ColRowFill = new Color32(16, 26, 34, 255);
        private static readonly Color32 ColRowSelFill = new Color32(16, 54, 72, 255);
        private static readonly Color32 ColRowSelEdge = new Color32(64, 220, 255, 255);
        private static readonly Color32 ColBtnFill = new Color32(22, 42, 54, 255);
        private static readonly Color32 ColStartFill = new Color32(16, 78, 48, 255);
        private static readonly Color32 ColStartEdge = new Color32(72, 236, 148, 255);
        private static readonly Color32 ColStopFill = new Color32(88, 28, 24, 255);
        private static readonly Color32 ColStopEdge = new Color32(246, 98, 86, 255);
        private static readonly Color32 ColBarBg = new Color32(18, 30, 38, 255);
        private static readonly Color32 ColBarFill = new Color32(56, 218, 255, 255);

        private static readonly Color32 ColTextMain = new Color32(226, 242, 248, 255);
        private static readonly Color32 ColTextDim = new Color32(132, 162, 178, 255);
        private static readonly Color32 ColTextGreen = new Color32(86, 236, 148, 255);
        private static readonly Color32 ColTextCyan = new Color32(82, 228, 255, 255);
        private static readonly Color32 ColTextAmber = new Color32(248, 196, 72, 255);
        private static readonly Color32 ColTextRed = new Color32(246, 86, 76, 255);

        public void Bind(DroneTradingStationNode station)
        {
            if (station == null)
            {
                return;
            }
            if (_initialized && _station == station)
            {
                MarkDirty();
                return;
            }
            _station = station;
            _initialized = true;

            if (_tex == null)
            {
                _tex = new Texture2D(ScreenW, ScreenH, TextureFormat.RGBA32, false);
                _tex.filterMode = FilterMode.Point;
                _tex.wrapMode = TextureWrapMode.Clamp;
                _px = new Color32[ScreenW * ScreenH];
            }

            if (_station.screenRenderer != null)
            {
                _mat = _station.screenRenderer.material;
                if (_mat != null)
                {
                    _mat.mainTexture = _tex;
                    _mat.color = Color.white;
                    if (_mat.HasProperty("_EmissionMap"))
                    {
                        _mat.SetTexture("_EmissionMap", _tex);
                    }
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

        public void MarkDirty()
        {
            _dirty = true;
        }

        public void RefreshImmediate()
        {
            _dirty = false;
            RedrawNow();
        }

        private void Update()
        {
            if (!_initialized || _station == null || !_station.IsPlaced)
            {
                return;
            }

            bool needPeriodic = _station.Logic.IsFlightActive && _station.IsScreenInteractive;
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
            if (_tex == null || _px == null || _station == null)
            {
                return;
            }

            if (!_station.IsSwitchOn)
            {
                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, 0, ScreenW, ScreenH, ColOffBg);
                ApplyPixels(0.08f);
                return;
            }

            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, 0, ScreenW, ScreenH, ColBg);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, ScreenH - 34, ScreenW, 34, ColHeaderBg);
            DrawRectOutline(0, 0, ScreenW, ScreenH, ColBorder);

            DroneTradingStationLogic logic = _station.Logic;
            string title = LocalizationStore.T("mfd.drone_trading.title");
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, 10, ScreenH - 23, title, ColTextCyan, 1);

            string curText = LocalizationStore.T("mfd.drone_trading.currency", logic.CurrencyCount, logic.MaxCurrencyBuffer);
            int curW = PixelCanvasRenderer.MeasureTextWidth(curText, 1);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, ScreenW - curW - 10, ScreenH - 23, curText, ColTextAmber, 1);

            if (_station.IsGridTripped || !_station.IsPowered)
            {
                string errText = LocalizationStore.T(_station.IsGridTripped
                    ? "mfd.drone_trading.state.tripped"
                    : "mfd.drone_trading.state.nopower");
                int ew = PixelCanvasRenderer.MeasureTextWidth(errText, 2);
                PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, (ScreenW - ew) / 2, ScreenH / 2 - 12, errText, ColTextRed, 2);
                ApplyPixels(0.65f);
                return;
            }

            // 中部商品清单（6 行可视窗口）
            int offerCount = logic.OfferCount;
            int start = logic.GetScrollStartIndex();
            int visible = offerCount - start;
            if (visible > DroneTradingStationLogic.VisibleRows)
            {
                visible = DroneTradingStationLogic.VisibleRows;
            }

            for (int slot = 0; slot < visible; slot++)
            {
                DroneTradeOfferConfig offer = logic.GetOfferAt(start + slot);
                if (offer == null) continue;

                bool isSelected = string.Equals(offer.Id, logic.SelectedOfferId, StringComparison.OrdinalIgnoreCase);
                int rx, ry, rw, rh;
                DroneTradingStationLogic.GetOfferRowRect(slot, out rx, out ry, out rw, out rh);

                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, rx, ry, rw, rh, isSelected ? ColRowSelFill : ColRowFill);
                DrawRectOutline(rx, ry, rw, rh, isSelected ? ColRowSelEdge : ColBorder);

                string rewardName = ResolveDisplayName(offer.RewardItem);
                string line = LocalizationStore.T("mfd.drone_trading.offer_cost", offer.CostCubes, rewardName, offer.RewardCount);
                string clipped = PixelCanvasRenderer.TruncateTextToWidth(line, rw - 16, 1);
                Color32 rowTextCol = isSelected ? ColTextMain : ColTextDim;
                PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, rx + 8, ry + 5, clipped, rowTextCol, 1);
            }

            // 中下部订单操作条：[-] 数量与总计 [+]  [启动 / 停止]
            int decX, decY, decW, decH;
            DroneTradingStationLogic.GetQtyDecButtonRect(out decX, out decY, out decW, out decH);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, decX, decY, decW, decH, ColBtnFill);
            DrawRectOutline(decX, decY, decW, decH, ColRowSelEdge);
            PixelCanvasRenderer.DrawTextCentered(_px, ScreenW, ScreenH, decX + decW / 2, decY + 8, "-", ColTextMain, 2);

            int incX, incY, incW, incH;
            DroneTradingStationLogic.GetQtyIncButtonRect(out incX, out incY, out incW, out incH);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, incX, incY, incW, incH, ColBtnFill);
            DrawRectOutline(incX, incY, incW, incH, ColRowSelEdge);
            PixelCanvasRenderer.DrawTextCentered(_px, ScreenW, ScreenH, incX + incW / 2, incY + 8, "+", ColTextMain, 2);

            int infoX = decX + decW + 4;
            int infoW = incX - infoX - 4;
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, infoX, decY, infoW, decH, ColRowFill);
            DrawRectOutline(infoX, decY, infoW, decH, ColBorder);

            DroneTradeOfferConfig selOffer = logic.GetSelectedOffer();
            int qty = logic.OrderQuantity;
            string qtyLine;
            if (selOffer != null)
            {
                int totalCubes = selOffer.CostCubes * qty;
                int totalReward = selOffer.RewardCount * qty;
                qtyLine = LocalizationStore.T("mfd.drone_trading.order_summary", qty, totalCubes, totalReward);
            }
            else
            {
                qtyLine = LocalizationStore.T("mfd.drone_trading.order_qty", qty);
            }
            string clippedQty = PixelCanvasRenderer.TruncateTextToWidth(qtyLine, infoW - 8, 1);
            PixelCanvasRenderer.DrawTextCentered(_px, ScreenW, ScreenH, infoX + infoW / 2, decY + 9, clippedQty, ColTextAmber, 1);

            int btnX, btnY, btnW, btnH;
            DroneTradingStationLogic.GetStartStopButtonRect(out btnX, out btnY, out btnW, out btnH);
            bool running = logic.IsExchangeRunning;
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, btnX, btnY, btnW, btnH, running ? ColStopFill : ColStartFill);
            DrawRectOutline(btnX, btnY, btnW, btnH, running ? ColStopEdge : ColStartEdge);
            string btnText = LocalizationStore.T(running ? "mfd.drone_trading.btn_stop" : "mfd.drone_trading.btn_start");
            PixelCanvasRenderer.DrawTextCentered(_px, ScreenW, ScreenH, btnX + btnW / 2, btnY + 9, btnText,
                running ? ColTextRed : ColTextGreen, 1);

            // 底部状态与进度条
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, 0, ScreenW, 48, ColHeaderBg);
            DrawRectOutline(0, 0, ScreenW, 48, ColBorder);

            string cargoLine;
            if (logic.OutputCount > 0 && !string.IsNullOrEmpty(logic.OutputItemName))
            {
                cargoLine = LocalizationStore.T("mfd.drone_trading.cargo",
                    RaftGameFacade.FormatItemAmount(logic.OutputItemName, logic.OutputCount));
            }
            else
            {
                cargoLine = LocalizationStore.T("mfd.drone_trading.cargo_empty");
            }
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, 10, 28,
                PixelCanvasRenderer.TruncateTextToWidth(cargoLine, 165, 1), ColTextGreen, 1);

            string statusLine;
            Color32 statusCol = ColTextDim;
            if (logic.IsFlightActive)
            {
                int pct = Mathf.RoundToInt(logic.FlightProgress01 * 100f);
                statusLine = LocalizationStore.T("mfd.drone_trading.state.flying", pct);
                statusCol = ColTextCyan;
            }
            else if (logic.LastStatus == DroneTradingStatus.NeedCurrency)
            {
                statusLine = LocalizationStore.T("mfd.drone_trading.state.no_cubes");
                statusCol = ColTextAmber;
            }
            else if (logic.LastStatus == DroneTradingStatus.OutputFull)
            {
                statusLine = LocalizationStore.T("mfd.drone_trading.state.output_full");
                statusCol = ColTextAmber;
            }
            else if (logic.LastStatus == DroneTradingStatus.OutputMismatch)
            {
                statusLine = LocalizationStore.T("mfd.drone_trading.state.output_mismatch");
                statusCol = ColTextAmber;
            }
            else
            {
                statusLine = LocalizationStore.T("mfd.drone_trading.state.idle");
                statusCol = ColTextGreen;
            }

            int sw = PixelCanvasRenderer.MeasureTextWidth(statusLine, 1);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, ScreenW - sw - 10, 28, statusLine, statusCol, 1);

            // 飞行进度条
            int barX = 10;
            int barY = 8;
            int barW = ScreenW - 20;
            int barH = 12;
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, barX, barY, barW, barH, ColBarBg);
            DrawRectOutline(barX, barY, barW, barH, ColBorder);
            if (logic.IsFlightActive)
            {
                int fillW = Mathf.RoundToInt((barW - 2) * logic.FlightProgress01);
                if (fillW > 0)
                {
                    PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, barX + 1, barY + 1, fillW, barH - 2, ColBarFill);
                }
            }

            ApplyPixels(0.95f);
        }

        private static string ResolveDisplayName(string uniqueName)
        {
            if (string.IsNullOrEmpty(uniqueName))
            {
                return string.Empty;
            }
            Item_Base item = ItemManager.GetItemByName(uniqueName);
            if (item != null)
            {
                return RaftGameFacade.GetItemDisplayName(item);
            }
            return uniqueName;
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
