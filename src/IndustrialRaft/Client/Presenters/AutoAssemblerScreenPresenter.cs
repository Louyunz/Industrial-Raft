using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Machines;
using IndustrialRaft.Machines.Assembler;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 工业自动组装机客户端专属 320×256 MFD 配方屏渲染器（ServerOnly 下零挂载、零纹理开销）。
    /// </summary>
    public sealed class AutoAssemblerScreenPresenter : MonoBehaviour, IClientPresenter
    {
        private const int ScreenW = AutoAssemblerLogic.ScreenW;
        private const int ScreenH = AutoAssemblerLogic.ScreenH;
        private const float ActiveRefreshInterval = 0.25f;

        private AutoAssemblerNode _assembler;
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
        private static readonly Color32 ColBarBg = new Color32(18, 30, 38, 255);
        private static readonly Color32 ColBarFill = new Color32(72, 232, 148, 255);

        private static readonly Color32 ColTextMain = new Color32(226, 242, 248, 255);
        private static readonly Color32 ColTextDim = new Color32(132, 162, 178, 255);
        private static readonly Color32 ColTextGreen = new Color32(86, 236, 148, 255);
        private static readonly Color32 ColTextCyan = new Color32(82, 228, 255, 255);
        private static readonly Color32 ColTextAmber = new Color32(248, 196, 72, 255);
        private static readonly Color32 ColTextRed = new Color32(246, 86, 76, 255);

        public void Bind(AutoAssemblerNode assembler)
        {
            if (assembler == null)
            {
                return;
            }
            if (_initialized && _assembler == assembler)
            {
                MarkDirty();
                return;
            }
            _assembler = assembler;
            _initialized = true;

            if (_tex == null)
            {
                _tex = new Texture2D(ScreenW, ScreenH, TextureFormat.RGBA32, false);
                _tex.filterMode = FilterMode.Point;
                _tex.wrapMode = TextureWrapMode.Clamp;
                _px = new Color32[ScreenW * ScreenH];
            }

            if (_assembler.screenRenderer != null)
            {
                _mat = _assembler.screenRenderer.material;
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

        public void MarkDirty() { _dirty = true; }
        public void RefreshImmediate() { _dirty = false; RedrawNow(); }

        private void Update()
        {
            if (!_initialized || _assembler == null || !_assembler.IsPlaced)
            {
                return;
            }
            if (_assembler.Logic.IsCrafting && _assembler.IsScreenInteractive)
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
            if (_tex == null || _px == null || _assembler == null)
            {
                return;
            }

            if (!_assembler.IsSwitchOn)
            {
                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, 0, ScreenW, ScreenH, ColOffBg);
                ApplyPixels(0.08f);
                return;
            }

            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, 0, ScreenW, ScreenH, ColBg);
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 0, ScreenH - 34, ScreenW, 34, ColHeaderBg);
            DrawRectOutline(0, 0, ScreenW, ScreenH, ColBorder);

            AutoAssemblerLogic logic = _assembler.Logic;
            string title = LocalizationStore.T("mfd.assembler.title");
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, 10, ScreenH - 23, title, ColTextCyan, 1);

            string modeKey = logic.OperatingMode == AutoAssemblerLogic.ModeEco
                ? "mfd.assembler.mode_eco"
                : (logic.OperatingMode == AutoAssemblerLogic.ModeOverclock ? "mfd.assembler.mode_oc" : "mfd.assembler.mode_std");
            string modeLabel = LocalizationStore.T(modeKey);
            int modeW = PixelCanvasRenderer.MeasureTextWidth(modeLabel, 1);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, ScreenW - modeW - 10, ScreenH - 23, modeLabel, ColTextAmber, 1);

            if (_assembler.IsGridTripped || !_assembler.IsPowered)
            {
                string errText = LocalizationStore.T(_assembler.IsGridTripped
                    ? "mfd.assembler.state.tripped"
                    : "mfd.assembler.state.nopower");
                int ew = PixelCanvasRenderer.MeasureTextWidth(errText, 2);
                PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, (ScreenW - ew) / 2, ScreenH / 2 - 12, errText, ColTextRed, 2);
                ApplyPixels(0.65f);
                return;
            }

            // 中部 5 行配方列表
            IList<AssemblerRecipeConfig> recipes = logic.GetRecipes();
            int selIdx = logic.GetSelectedRecipeIndex();
            int topOfList = AutoAssemblerLogic.ListStartY + AutoAssemblerLogic.VisibleRows * AutoAssemblerLogic.RowHeight;

            for (int row = 0; row < AutoAssemblerLogic.VisibleRows; row++)
            {
                int rIdx = logic.ScrollOffset + row;
                if (rIdx < 0 || rIdx >= recipes.Count)
                {
                    break;
                }
                AssemblerRecipeConfig rec = recipes[rIdx];
                int ry = topOfList - (row + 1) * AutoAssemblerLogic.RowHeight;
                bool isSel = rIdx == selIdx;

                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, 8, ry + 1, ScreenW - 16, AutoAssemblerLogic.RowHeight - 2,
                    isSel ? ColRowSelFill : ColRowFill);
                if (isSel)
                {
                    DrawRectOutline(8, ry + 1, ScreenW - 16, AutoAssemblerLogic.RowHeight - 2, ColRowSelEdge);
                }

                string outName = ResolveItemDisplayName(rec.OutputItem);
                string line = outName + " x" + rec.OutputCount;
                line = PixelCanvasRenderer.TruncateTextToWidth(line, 190, 1);
                PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, 14, ry + 6, line, isSel ? ColTextMain : ColTextDim, 1);

                string dur = rec.DurationSeconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "s";
                int dw = PixelCanvasRenderer.MeasureTextWidth(dur, 1);
                PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, ScreenW - dw - 14, ry + 6, dur, isSel ? ColTextCyan : ColTextDim, 1);
            }

            // 底部原料库存与进度条区 (y = 8..72)
            AssemblerRecipeConfig activeRec = logic.GetSelectedRecipe();
            if (activeRec != null)
            {
                int ingY = 56;
                int xCursor = 10;
                for (int i = 0; i < activeRec.Ingredients.Count; i++)
                {
                    AssemblerIngredientConfig ing = activeRec.Ingredients[i];
                    int have = logic.GetInputCount(ing.Item);
                    string shortName = PixelCanvasRenderer.TruncateTextToWidth(ResolveItemDisplayName(ing.Item), 56, 1);
                    string chip = shortName + " " + have + "/" + ing.Count;
                    Color32 col = have >= ing.Count ? ColTextGreen : ColTextAmber;
                    PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, xCursor, ingY, chip, col, 1);
                    xCursor += 76;
                    if (i == 1)
                    {
                        xCursor = 10;
                        ingY = 40;
                    }
                }
            }

            // 状态文本与成品库存
            AssemblerStatus st = logic.GetStatus();
            string statusText;
            Color32 stCol;
            if (st == AssemblerStatus.Working)
            {
                int pct = Mathf.RoundToInt(logic.ProgressNormalized * 100f);
                statusText = LocalizationStore.T("mfd.assembler.state.working", pct);
                stCol = ColTextGreen;
            }
            else if (st == AssemblerStatus.OutputFull)
            {
                statusText = LocalizationStore.T("mfd.assembler.state.output_full");
                stCol = ColTextAmber;
            }
            else
            {
                statusText = LocalizationStore.T("mfd.assembler.state.idle");
                stCol = ColTextDim;
            }
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, 10, 22, statusText, stCol, 1);

            string outText = LocalizationStore.T("mfd.assembler.output", logic.OutputCount, logic.MaxOutputBuffer);
            int ow = PixelCanvasRenderer.MeasureTextWidth(outText, 1);
            PixelCanvasRenderer.DrawText(_px, ScreenW, ScreenH, ScreenW - ow - 10, 22, outText, ColTextCyan, 1);

            // 底部进度条
            int barX = 10;
            int barY = 8;
            int barW = ScreenW - 20;
            int barH = 10;
            PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, barX, barY, barW, barH, ColBarBg);
            int fillW = Mathf.RoundToInt(barW * logic.ProgressNormalized);
            if (fillW > 0)
            {
                PixelCanvasRenderer.FillRect(_px, ScreenW, ScreenH, barX, barY, fillW, barH, ColBarFill);
            }
            DrawRectOutline(barX, barY, barW, barH, ColBorder);

            ApplyPixels(0.92f);
        }

        private string ResolveItemDisplayName(string uniqueName)
        {
            if (string.IsNullOrEmpty(uniqueName))
            {
                return string.Empty;
            }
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

        private void ApplyPixels(float emission)
        {
            _tex.SetPixels32(_px);
            _tex.Apply(false, false);
            if (_mat != null && _mat.HasProperty("_EmissionColor"))
            {
                _mat.SetColor("_EmissionColor", Color.white * emission);
            }
        }
    }
}
