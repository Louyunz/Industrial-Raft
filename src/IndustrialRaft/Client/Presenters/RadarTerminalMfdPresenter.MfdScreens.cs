using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    public sealed partial class RadarTerminalMfdPresenter
    {
        // =========================================================================
        // 军用三联屏实时光栅绘制引擎（384x384 主 PPI + 288x336 左导航 + 288x336 右火控）
        // 全量中文字库点阵渲染 + LocalizationStore 外部语言表驱动
        // =========================================================================

        public void RedrawMainScopeTexture()
        {
            if (_mainTex == null || _mainPx == null) return;

            Color32 bgOut = new Color32(7, 13, 18, 255);
            Color32 bgIn = new Color32(6, 26, 32, 255);
            Color32 gridCol = new Color32(26, 98, 108, 255);
            Color32 dimCol = new Color32(14, 42, 48, 255);
            Color32 cyan = new Color32(72, 245, 255, 255);
            Color32 amber = new Color32(255, 190, 62, 255);

            bool running = IsDataLinkActive;
            bool terminalOn = IsRunning;
            RadarScopeLut lut = RadarScopeLut.Shared384;
            byte[] flags = lut.PixelFlags;
            int totalPx = ScopeSize * ScopeSize;

            if (!terminalOn)
            {
                Color32 offBg = new Color32(5, 8, 10, 255);
                for (int i = 0; i < totalPx; i++)
                {
                    byte f = flags[i];
                    _mainPx[i] = f == RadarScopeLut.FlagOutside ? bgOut : (f == RadarScopeLut.FlagGrid ? dimCol : offBg);
                }
                _mainTex.SetPixels32(_mainPx);
                _mainTex.Apply(false);
                return;
            }

            float half = ScopeSize * 0.5f;
            float scopeRadiusPx = lut.RadiusPx;
            float activeRange = GetEffectiveScopeRange();
            bool showTerrain = running && (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain || _linkedRadar.DisplayMode == RadarDisplayMode.Combined);
            float terrainRadius = _linkedRadar != null ? _linkedRadar.TerrainScanRadius : 300f;
            float terrainScale = activeRange / Mathf.Max(1f, terrainRadius);
            float[] terrainHeights = _linkedRadar != null ? _linkedRadar.TerrainHeightGrid : null;
            bool[] terrainValid = _linkedRadar != null ? _linkedRadar.TerrainValidGrid : null;
            int gridRes = PhasedArrayRadarNode.TerrainGridResolution;
            float gridMax = gridRes - 1;
            float sweepRad = Mathf.Repeat(Time.time * 1.6f, Mathf.PI * 2f);
            int sweepQ = RadarScopeLut.QuantizeAngle(sweepRad);
            int sweepWidthQ = RadarScopeLut.QuantizeSweepWidth(0.52f);
            float invSweepWidthQ = sweepWidthQ > 0 ? (1f / sweepWidthQ) : 0f;
            ushort[] angleQ = lut.AngleQuantized;
            float[] normX = lut.NormX;
            float[] normY = lut.NormY;

            for (int i = 0; i < totalPx; i++)
            {
                byte f = flags[i];
                if (f == RadarScopeLut.FlagOutside)
                {
                    _mainPx[i] = bgOut;
                    continue;
                }
                if (f == RadarScopeLut.FlagGrid)
                {
                    _mainPx[i] = gridCol;
                    continue;
                }

                Color32 col = bgIn;
                if (showTerrain && terrainHeights != null && terrainValid != null)
                {
                    float wx = normX[i] * terrainScale;
                    float wz = normY[i] * terrainScale;
                    if (wx >= -1f && wx <= 1f && wz >= -1f && wz <= 1f)
                    {
                        int gx = Mathf.Clamp((int)((wx * 0.5f + 0.5f) * gridMax + 0.5f), 0, gridRes - 1);
                        int gz = Mathf.Clamp((int)((wz * 0.5f + 0.5f) * gridMax + 0.5f), 0, gridRes - 1);
                        int gi = gz * gridRes + gx;
                        if (terrainValid[gi]) col = EvaluateTerrainColor(terrainHeights[gi]);
                    }
                }

                if (running)
                {
                    int diff = (sweepQ - angleQ[i]) & 0xFFFF;
                    if (diff < sweepWidthQ)
                    {
                        float glow = (1f - diff * invSweepWidthQ) * 0.36f;
                        int nr = col.r + (int)(42f * glow);
                        int ng = col.g + (int)(225f * glow);
                        int nb = col.b + (int)(215f * glow);
                        col.r = (byte)(nr > 255 ? 255 : nr);
                        col.g = (byte)(ng > 255 ? 255 : ng);
                        col.b = (byte)(nb > 255 ? 255 : nb);
                    }
                }

                _mainPx[i] = col;
            }

            if (running)
            {
                // 岛屿光点
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Combined || _linkedRadar.DisplayMode == RadarDisplayMode.IslandNav)
                {
                    List<RadarIslandContact> islands = _linkedRadar.IslandContacts;
                    for (int i = 0; i < islands.Count; i++)
                    {
                        RadarIslandContact isl = islands[i];
                        float normDist = Mathf.Clamp01(isl.Distance / activeRange);
                        if (isl.Distance > activeRange && !isl.IsStoryLandmark) continue;
                        float rad = isl.RelativeBearingDeg * Mathf.Deg2Rad;
                        int cx = Mathf.RoundToInt(half + Mathf.Sin(rad) * normDist * (scopeRadiusPx - 7f));
                        int cy = Mathf.RoundToInt(half + Mathf.Cos(rad) * normDist * (scopeRadiusPx - 7f));
                        if (isl.IsFrequencyMatched) PixelCanvasRenderer.DrawDiamond(_mainPx, ScopeSize, ScopeSize, cx, cy, 8, new Color32(70, 255, 235, 255));
                        else if (isl.IsStoryLandmark) PixelCanvasRenderer.DrawDiamond(_mainPx, ScopeSize, ScopeSize, cx, cy, 7, new Color32(255, 200, 70, 255));
                        else PixelCanvasRenderer.DrawDot(_mainPx, ScopeSize, ScopeSize, cx, cy, 4, new Color32(80, 235, 130, 255));
                    }
                }

                // 生物光点
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Combined
                    || _linkedRadar.DisplayMode == RadarDisplayMode.BioTrack
                    || _linkedRadar.DisplayMode == RadarDisplayMode.Terrain)
                {
                    List<RadarBioContact> bios = _linkedRadar.BioContacts;
                    for (int i = 0; i < bios.Count; i++)
                    {
                        RadarBioContact bio = bios[i];
                        if (bio.Distance > activeRange) continue;
                        float rad = bio.RelativeBearingDeg * Mathf.Deg2Rad;
                        float normDist = bio.Distance / activeRange;
                        int cx = Mathf.RoundToInt(half + Mathf.Sin(rad) * normDist * (scopeRadiusPx - 6f));
                        int cy = Mathf.RoundToInt(half + Mathf.Cos(rad) * normDist * (scopeRadiusPx - 6f));

                        Color32 dc;
                        int rPx = 4;
                        if (bio.Category == RadarBioCategory.Boss) { dc = new Color32(255, 65, 220, 255); rPx = 5; }
                        else if (bio.Category == RadarBioCategory.Hostile) dc = new Color32(255, 72, 62, 255);
                        else if (bio.Category == RadarBioCategory.Bird) { dc = new Color32(235, 245, 255, 255); rPx = 3; }
                        else dc = new Color32(235, 220, 80, 255);

                        PixelCanvasRenderer.DrawDot(_mainPx, ScopeSize, ScopeSize, cx, cy, rPx, dc);
                        if (_hasSelectedEntity && bio.EntityObjectIndex == _selectedEntityIndex)
                        {
                            PixelCanvasRenderer.DrawReticle(_mainPx, ScopeSize, ScopeSize, cx, cy, 11, new Color32(255, 90, 60, 255));
                        }
                    }
                }

                // MultiRaft 邻近船体回波
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Combined
                    || _linkedRadar.DisplayMode == RadarDisplayMode.IslandNav
                    || _linkedRadar.DisplayMode == RadarDisplayMode.BioTrack)
                {
                    List<RadarShipContact> ships = _linkedRadar.ShipContacts;
                    for (int i = 0; i < ships.Count; i++)
                    {
                        RadarShipContact ship = ships[i];
                        if (ship.Distance > activeRange) continue;
                        float rad = ship.RelativeBearingDeg * Mathf.Deg2Rad;
                        float normDist = ship.Distance / activeRange;
                        int cx = Mathf.RoundToInt(half + Mathf.Sin(rad) * normDist * (scopeRadiusPx - 7f));
                        int cy = Mathf.RoundToInt(half + Mathf.Cos(rad) * normDist * (scopeRadiusPx - 7f));
                        PixelCanvasRenderer.DrawDiamond(_mainPx, ScopeSize, ScopeSize, cx, cy, 6, new Color32(255, 112, 42, 255));
                        PixelCanvasRenderer.DrawDot(_mainPx, ScopeSize, ScopeSize, cx, cy, 3, new Color32(255, 212, 128, 255));
                        if (_hasSelectedShip && ship.ShipId == _selectedShipId)
                        {
                            PixelCanvasRenderer.DrawReticle(_mainPx, ScopeSize, ScopeSize, cx, cy, 12, new Color32(255, 64, 48, 255));
                        }
                    }
                }

                // 定点坐标标记
                if (_hasMarkedWorldPos)
                {
                    Vector3 delta = _markedWorldPos - _linkedRadar.transform.position;
                    delta.y = 0f;
                    Vector3 fwd = _linkedRadar.transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                    fwd.Normalize();
                    Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                    float nx = Vector3.Dot(delta, right) / activeRange;
                    float nz = Vector3.Dot(delta, fwd) / activeRange;
                    if (nx * nx + nz * nz <= 1.0f)
                    {
                        int cx = Mathf.RoundToInt(half + nx * (scopeRadiusPx - 6f));
                        int cy = Mathf.RoundToInt(half + nz * (scopeRadiusPx - 6f));
                        PixelCanvasRenderer.DrawReticle(_mainPx, ScopeSize, ScopeSize, cx, cy, 10, new Color32(255, 225, 60, 255));
                    }
                }

                PixelCanvasRenderer.DrawDot(_mainPx, ScopeSize, ScopeSize, (int)half, (int)half, 4, new Color32(255, 255, 255, 255));
            }

            if (IsRunning)
            {
                // 顶部状态栏文字
                string topL = _linkedRadar != null
                    ? LocalizationStore.T("mfd.ppi.top_mode_range", GetModeShortLabel(_linkedRadar.DisplayMode), activeRange)
                    : LocalizationStore.T("mfd.ppi.no_radar");
                PixelCanvasRenderer.DrawText(_mainPx, ScopeSize, ScopeSize, 8, ScopeSize - 18, topL, cyan, 1);

                string topR = _linkedRadar != null
                    ? LocalizationStore.T("mfd.ppi.heading", Mathf.Repeat(_linkedRadar.transform.eulerAngles.y, 360f))
                    : LocalizationStore.T("mfd.ppi.offline");
                PixelCanvasRenderer.DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 8, ScopeSize - 18, topR, amber, 1);

                // 左侧 4 个 MFD 实体边框软键对齐标签（综合 / 岛屿 / 生物 / 地形）
                int skY0 = Mathf.RoundToInt(ScopeSize * 0.820f) - 6;
                int skY1 = Mathf.RoundToInt(ScopeSize * 0.602f) - 6;
                int skY2 = Mathf.RoundToInt(ScopeSize * 0.383f) - 6;
                int skY3 = Mathf.RoundToInt(ScopeSize * 0.164f) - 6;

                RadarDisplayMode curMode = _linkedRadar != null ? _linkedRadar.DisplayMode : RadarDisplayMode.Combined;
                PixelCanvasRenderer.DrawText(_mainPx, ScopeSize, ScopeSize, 4, skY0, LocalizationStore.T("mfd.softkey.all"), curMode == RadarDisplayMode.Combined ? cyan : gridCol, 1);
                PixelCanvasRenderer.DrawText(_mainPx, ScopeSize, ScopeSize, 4, skY1, LocalizationStore.T("mfd.softkey.isl"), curMode == RadarDisplayMode.IslandNav ? cyan : gridCol, 1);
                PixelCanvasRenderer.DrawText(_mainPx, ScopeSize, ScopeSize, 4, skY2, LocalizationStore.T("mfd.softkey.bio"), curMode == RadarDisplayMode.BioTrack ? cyan : gridCol, 1);
                PixelCanvasRenderer.DrawText(_mainPx, ScopeSize, ScopeSize, 4, skY3, LocalizationStore.T("mfd.softkey.ter"), curMode == RadarDisplayMode.Terrain ? cyan : gridCol, 1);

                // 右侧 4 个 MFD 实体边框软键对齐标签（量程 / 重扫 / 雷达 / 电源）
                PixelCanvasRenderer.DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 4, skY0, LocalizationStore.T("mfd.softkey.rng"), cyan, 1);
                PixelCanvasRenderer.DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 4, skY1, LocalizationStore.T("mfd.softkey.scn"), cyan, 1);
                PixelCanvasRenderer.DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 4, skY2, LocalizationStore.T("mfd.softkey.rdr"), amber, 1);
                PixelCanvasRenderer.DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 4, skY3, LocalizationStore.T("mfd.softkey.pwr"), running ? new Color32(70, 255, 165, 255) : amber, 1);

                // 中央离线大提示
                if (!running)
                {
                    int boxW = Mathf.Min(ScopeSize - 40, 224);
                    int boxH = 44;
                    int boxX = (ScopeSize - boxW) / 2;
                    int boxY = (ScopeSize - boxH) / 2;
                    PixelCanvasRenderer.FillRect(_mainPx, ScopeSize, ScopeSize, boxX, boxY, boxW, boxH, new Color32(28, 16, 8, 255));
                    string msg = _linkedRadar == null
                        ? LocalizationStore.T("mfd.ppi.no_radar_link")
                        : LocalizationStore.T("mfd.ppi.radar_offline");
                    int msgScale = PixelCanvasRenderer.MeasureTextWidth(msg, 2) <= boxW - 16 ? 2 : 1;
                    int msgH = PixelCanvasRenderer.MeasureTextHeight(msg, msgScale);
                    PixelCanvasRenderer.DrawTextCentered(_mainPx, ScopeSize, ScopeSize, ScopeSize / 2, boxY + (boxH - msgH) / 2, msg, amber, msgScale);
                }
            }

            _mainTex.SetPixels32(_mainPx);
            _mainTex.Apply(false);
        }

        public void RedrawLeftNavTexture()
        {
            if (_leftTex == null || _leftPx == null) return;

            Color32 bg = IsRunning ? new Color32(8, 18, 30, 255) : new Color32(5, 7, 10, 255);
            PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 0, 0, AuxW, AuxH, bg);
            if (!IsRunning)
            {
                _leftTex.SetPixels32(_leftPx);
                _leftTex.Apply(false);
                return;
            }

            Color32 hdrBg = new Color32(18, 56, 94, 255);
            Color32 cardBg = new Color32(10, 26, 40, 255);
            Color32 barBg = new Color32(12, 28, 38, 255);
            Color32 cyan = new Color32(82, 232, 255, 255);
            Color32 green = new Color32(74, 255, 152, 255);
            Color32 amber = new Color32(255, 195, 64, 255);
            Color32 red = new Color32(255, 68, 56, 255);
            Color32 dim = new Color32(52, 110, 142, 255);

            // 左侧边缘 3 个页签软键提示条（对齐外侧 3 枚实体页键：导航 / 电网 / 舰船）
            int tabH = Mathf.RoundToInt(AuxH * 0.107f);
            PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 2, Mathf.RoundToInt(AuxH * 0.679f), 5, tabH, _leftPage == RadarTerminalNode.LeftMfdPage.Nav ? cyan : dim);
            PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 2, Mathf.RoundToInt(AuxH * 0.446f), 5, tabH, _leftPage == RadarTerminalNode.LeftMfdPage.Grid ? cyan : dim);
            PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 2, Mathf.RoundToInt(AuxH * 0.214f), 5, tabH, _leftPage == RadarTerminalNode.LeftMfdPage.Ship ? cyan : dim);

            if (_leftPage == RadarTerminalNode.LeftMfdPage.Nav)
            {
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 30, AuxW - 18, 24, hdrBg);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 24, LocalizationStore.T("mfd.left.nav.header"), cyan, 1);

                // 4 位大号频段读数面板
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 14, AuxH - 92, AuxW - 24, 54, new Color32(6, 28, 42, 255));
                string freqStr = _linkedRadar != null ? ("#" + _linkedRadar.GetFrequencyString()) : "#----";
                int fScale = AuxW >= 260 ? 4 : 3;
                int fH = PixelCanvasRenderer.MeasureTextHeight(freqStr, fScale);
                PixelCanvasRenderer.DrawTextCentered(_leftPx, AuxW, AuxH, 14 + (AuxW - 24) / 2, (AuxH - 92) + (54 - fH) / 2, freqStr, cyan, fScale);

                ChunkPointType matched = ChunkPointType.None;
                bool locked = _linkedRadar != null && _linkedRadar.IsCurrentFrequencyUnlockedAndValid(out matched);
                string freqStatus = locked
                    ? LocalizationStore.T("mfd.left.nav.freq_locked", PhasedArrayRadarNode.GetIslandDisplayName(matched))
                    : LocalizationStore.T("mfd.left.nav.freq_scanning");
                freqStatus = PixelCanvasRenderer.TruncateTextToWidth(freqStatus, AuxW - 30, 1);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 112, freqStatus, locked ? green : amber, 1);

                // 实时载波波形
                int waveBoxY = AuxH - 150;
                int waveBoxH = 32;
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 14, waveBoxY, AuxW - 24, waveBoxH, new Color32(5, 22, 32, 255));
                float phase = Time.time * 4.2f;
                int waveCenterY = waveBoxY + waveBoxH / 2;
                for (int x = 18; x < AuxW - 14; x++)
                {
                    float amp = IsDataLinkActive ? (locked ? 10.5f : 6.5f) : 1.5f;
                    int wy = waveCenterY + Mathf.RoundToInt(Mathf.Sin(x * 0.11f + phase) * amp);
                    PixelCanvasRenderer.SetPxSafe(_leftPx, AuxW, AuxH, x, wy, locked ? green : cyan);
                    PixelCanvasRenderer.SetPxSafe(_leftPx, AuxW, AuxH, x, wy + 1, locked ? green : cyan);
                }

                List<PhasedArrayRadarNode> radars = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                int rIdx = _linkedRadar != null ? radars.IndexOf(_linkedRadar) + 1 : 0;
                string rLine;
                if (_linkedRadar == null)
                {
                    rLine = LocalizationStore.T("mfd.left.nav.radar_none");
                }
                else if (_linkedRadar.IsRunning)
                {
                    rLine = LocalizationStore.T("mfd.left.nav.radar_on", rIdx, radars.Count);
                }
                else
                {
                    rLine = LocalizationStore.T("mfd.left.nav.radar_off", rIdx, radars.Count);
                }
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 172, rLine, IsDataLinkActive ? green : amber, 1);

                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 194, LocalizationStore.T("mfd.left.nav.islands_hdr"), cyan, 1);
                if (IsDataLinkActive)
                {
                    List<RadarIslandContact> isls = _linkedRadar.IslandContacts;
                    int show = Mathf.Min(5, isls.Count);
                    for (int i = 0; i < show; i++)
                    {
                        RadarIslandContact isl = isls[i];
                        int rowY = AuxH - 214 - i * 20;
                        string tag = isl.IsFrequencyMatched
                            ? LocalizationStore.T("mfd.left.nav.tag_freq")
                            : (isl.IsStoryLandmark
                                ? LocalizationStore.T("mfd.left.nav.tag_story")
                                : LocalizationStore.T("mfd.left.nav.tag_island"));
                        Color32 rowCol = isl.IsFrequencyMatched ? green : (isl.IsStoryLandmark ? amber : cyan);
                        string distStr = LocalizationStore.T("mfd.left.nav.row_dist", isl.Distance, isl.RelativeBearingDeg);
                        int distW = PixelCanvasRenderer.MeasureTextWidth(distStr, 1);
                        int maxNameW = Mathf.Max(40, (AuxW - 14) - 18 - distW - 8);
                        string leftLabel = PixelCanvasRenderer.TruncateTextToWidth(tag + " " + isl.DisplayName, maxNameW, 1);
                        PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 18, rowY, leftLabel, rowCol, 1);
                        PixelCanvasRenderer.DrawTextRight(_leftPx, AuxW, AuxH, AuxW - 14, rowY, distStr, rowCol, 1);
                    }
                    if (show == 0)
                    {
                        PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 220, LocalizationStore.T("mfd.left.nav.no_contacts"), dim, 1);
                    }
                }
                else
                {
                    PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 220, LocalizationStore.T("mfd.left.nav.link_offline"), amber, 1);
                }

                DrawBottomActionBar(_leftPx, AuxW, AuxH,
                    LocalizationStore.T("mfd.btn.preset"),
                    LocalizationStore.T("mfd.btn.rescan"),
                    cyan, amber);
            }
            else if (_leftPage == RadarTerminalNode.LeftMfdPage.Grid)
            {
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 30, AuxW - 18, 24, hdrBg);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 24, LocalizationStore.T("mfd.left.grid.header"), cyan, 1);

                PowerGridNetworkState net = PowerGridManager.GetNetworkState(PowerEndpoint.FromNode(_terminal));
                float genW = net != null ? net.GenerationW : 0f;
                float demW = net != null ? (net.IsTripped ? net.DemandW : net.ConsumedW) : 0f;
                float load = net != null ? net.LoadRatio : 0f;
                float supplyRatio = net != null ? net.SupplyCapacityRatio : 0f;
                bool tripped = net != null && net.IsTripped;
                bool isBatteryDischarging = net != null && net.IsBatteryDischarging;
                bool hasGeneration = net != null && net.HasGeneration;

                // 发电与负载状态
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 54, LocalizationStore.T("mfd.left.grid.gen", genW), genW > 0.01f ? green : dim, 1);
                PixelCanvasRenderer.DrawTextRight(_leftPx, AuxW, AuxH, AuxW - 14, AuxH - 54, LocalizationStore.T("mfd.left.grid.use", demW), amber, 1);

                // 负载率进度条（纯发电负载率，电池放电兜底时切为告警色）
                Color32 loadCol = tripped
                    ? red
                    : (isBatteryDischarging
                        ? (supplyRatio >= 0.85f ? red : amber)
                        : (load >= 0.85f ? amber : green));
                string loadLbl = tripped
                    ? LocalizationStore.T("mfd.left.grid.tripped")
                    : ((isBatteryDischarging && !hasGeneration)
                        ? LocalizationStore.T("mfd.left.grid.load_no_gen")
                        : LocalizationStore.T("mfd.left.grid.load", Mathf.Clamp(load * 100f, 0f, 999f)));
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 78, loadLbl, loadCol, 1);
                int barW = AuxW - 30;
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 16, AuxH - 98, barW, 14, barBg);
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 16, AuxH - 98, Mathf.RoundToInt(barW * Mathf.Clamp01(load)), 14, loadCol);

                // 全船储能总览（储电模块 + 电容模块）
                List<BatteryBankNode> banks = PowerGridManager.GetNodesSnapshot<BatteryBankNode>();
                List<CapacitorBankNode> caps = PowerGridManager.GetNodesSnapshot<CapacitorBankNode>();
                float stored = 0f, cap = 0f, chg = 0f, dis = 0f;
                int storageCount = 0;
                for (int i = 0; i < banks.Count; i++)
                {
                    if (banks[i] == null || !banks[i].IsPlaced) continue;
                    storageCount++;
                    stored += banks[i].StoredWh;
                    cap += banks[i].capacityWh;
                    chg += banks[i].LastChargeW;
                    dis += banks[i].LastDischargeW;
                }
                for (int i = 0; i < caps.Count; i++)
                {
                    if (caps[i] == null || !caps[i].IsPlaced) continue;
                    storageCount++;
                    stored += caps[i].StoredWh;
                    cap += caps[i].capacityWh;
                    chg += caps[i].LastChargeW;
                    dis += caps[i].LastDischargeW;
                }
                float soc = cap > 0.1f ? Mathf.Clamp01(stored / cap) : 0f;
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 124, LocalizationStore.T("mfd.left.grid.bat", storageCount, soc * 100f), cyan, 1);
                string batFlow = chg > 0.5f
                    ? LocalizationStore.T("mfd.left.grid.bat_chg", chg)
                    : (dis > 0.5f
                        ? LocalizationStore.T("mfd.left.grid.bat_dis", dis)
                        : LocalizationStore.T("mfd.left.grid.bat_idle"));
                PixelCanvasRenderer.DrawTextRight(_leftPx, AuxW, AuxH, AuxW - 14, AuxH - 124, batFlow, dis > 0.5f ? amber : green, 1);
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 16, AuxH - 144, barW, 13, barBg);
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 16, AuxH - 144, Mathf.RoundToInt(barW * soc), 13, soc < 0.2f ? amber : cyan);

                // 原型发电机与燃料最低告警
                List<PrototypeGeneratorAnimator> gens = PowerGridManager.GetNodesSnapshot<PrototypeGeneratorAnimator>();
                int runGen = 0;
                float minFuelRatio = 1f;
                for (int i = 0; i < gens.Count; i++)
                {
                    if (gens[i] == null || !gens[i].IsPlaced) continue;
                    if (gens[i].IsRunning) runGen++;
                    float fr = gens[i].maxFuelSeconds > 0.1f ? Mathf.Clamp01(gens[i].FuelSeconds / gens[i].maxFuelSeconds) : 0f;
                    if (fr < minFuelRatio) minFuelRatio = fr;
                }
                if (gens.Count == 0) minFuelRatio = 0f;

                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 14, AuxH - 224, AuxW - 24, 68, cardBg);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 176, LocalizationStore.T("mfd.left.grid.gens", runGen, gens.Count), cyan, 1);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 196, LocalizationStore.T("mfd.left.grid.min_fuel", minFuelRatio * 100f), minFuelRatio < 0.2f && gens.Count > 0 ? amber : green, 1);

                // 全船照明统计
                List<IndustrialLampNode> lamps = PowerGridManager.GetNodesSnapshot<IndustrialLampNode>();
                int litLamps = 0, totalLamps = 0;
                for (int i = 0; i < lamps.Count; i++)
                {
                    if (lamps[i] == null || !lamps[i].IsPlaced) continue;
                    totalLamps++;
                    if (lamps[i].IsSwitchOn) litLamps++;
                }
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 216, LocalizationStore.T("mfd.left.grid.lights", litLamps, totalLamps), litLamps > 0 ? green : dim, 1);

                string cmdText = LocalizationStore.T("mfd.left.cmd_status", LocalizeShortStatus(_leftShortStatus));
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 16, 46, cmdText, amber, 1);

                DrawBottomActionBar(_leftPx, AuxW, AuxH,
                    LocalizationStore.T("mfd.btn.rst_grid"),
                    LocalizationStore.T("mfd.btn.lights"),
                    tripped ? red : cyan, amber);
            }
            else
            {
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 30, AuxW - 18, 24, hdrBg);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 24, LocalizationStore.T("mfd.left.ship.header"), cyan, 1);

                List<ElectricEngineNode> engines = PowerGridManager.GetNodesSnapshot<ElectricEngineNode>();
                int engTotal = 0, engOn = 0, engRun = 0, engFwd = 0;
                float spd = 0f;
                for (int i = 0; i < engines.Count; i++)
                {
                    ElectricEngineNode e = engines[i];
                    if (e == null || !e.IsPlaced) continue;
                    engTotal++;
                    if (e.IsSwitchOn) engOn++;
                    if (e.IsRunning) engRun++;
                    if (e.IsForward) engFwd++;
                    if (e.RaftSpeed > spd) spd = e.RaftSpeed;
                }

                float hdg = Mathf.Repeat(transform.eulerAngles.y, 360f);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 54, LocalizationStore.T("mfd.left.ship.hdg", hdg), cyan, 1);
                PixelCanvasRenderer.DrawTextRight(_leftPx, AuxW, AuxH, AuxW - 14, AuxH - 54, LocalizationStore.T("mfd.left.ship.spd", spd), green, 1);

                // 重型电动推进状态卡片
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 14, AuxH - 146, AuxW - 24, 80, cardBg);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 86, LocalizationStore.T("mfd.left.ship.prop", engRun, engTotal), engRun > 0 ? green : amber, 1);
                string dirText;
                if (engTotal == 0) dirText = LocalizationStore.T("mfd.left.ship.no_eng");
                else if (engOn == 0) dirText = LocalizationStore.T("mfd.left.ship.all_stop");
                else if (engFwd >= (engTotal + 1) / 2) dirText = LocalizationStore.T("mfd.left.ship.fwd");
                else dirText = LocalizationStore.T("mfd.left.ship.rev");
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 110, dirText, engRun > 0 ? cyan : dim, 1);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 134, LocalizationStore.T("mfd.left.ship.sw_on", engOn, engTotal), dim, 1);

                // 电动锚泊状态行 + 全船工业加工产线监控
                int ancTotal, ancDown, ancMoving;
                RadarTerminalNode.GetRemoteAnchorSummary(out ancTotal, out ancDown, out ancMoving);
                string ancText;
                Color32 ancCol;
                if (ancTotal == 0)
                {
                    ancText = LocalizationStore.T("mfd.left.ship.anchor_none");
                    ancCol = dim;
                }
                else if (ancMoving > 0)
                {
                    ancText = LocalizationStore.T("mfd.left.ship.anchor_move", ancDown, ancTotal);
                    ancCol = amber;
                }
                else if (ancDown > 0)
                {
                    ancText = LocalizationStore.T("mfd.left.ship.anchor_down", ancDown, ancTotal);
                    ancCol = amber;
                }
                else
                {
                    ancText = LocalizationStore.T("mfd.left.ship.anchor_up", ancTotal);
                    ancCol = green;
                }

                List<IndustrialProcessorNode> procs = PowerGridManager.GetNodesSnapshot<IndustrialProcessorNode>();
                int pTotal = 0, pRun = 0, pReady = 0;
                for (int i = 0; i < procs.Count; i++)
                {
                    IndustrialProcessorNode p = procs[i];
                    if (p == null || !p.IsPlaced) continue;
                    pTotal++;
                    if (p.IsActivelyProcessing) pRun++;
                    if (p.HasOutputReady) pReady++;
                }
                PixelCanvasRenderer.FillRect(_leftPx, AuxW, AuxH, 14, AuxH - 252, AuxW - 24, 96, cardBg);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 174, ancText, ancCol, 1);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 198, LocalizationStore.T("mfd.left.ship.fac", pRun, pTotal), pRun > 0 ? green : cyan, 1);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 222, LocalizationStore.T("mfd.left.ship.out_ready", pReady), pReady > 0 ? amber : dim, 1);
                PixelCanvasRenderer.DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 244, LocalizationStore.T("mfd.left.ship.sts", LocalizeShortStatus(_leftShortStatus)), cyan, 1);

                string anchorBtnLabel = ancDown > 0
                    ? LocalizationStore.T("mfd.btn.anchor_weigh")
                    : LocalizationStore.T("mfd.btn.anchor_drop");
                Color32 anchorBtnCol = ancTotal == 0 ? dim : (ancDown > 0 ? amber : cyan);
                DrawBottomActionBar(_leftPx, AuxW, AuxH,
                    LocalizationStore.T("mfd.btn.eng_cycle"),
                    anchorBtnLabel,
                    green, anchorBtnCol);
            }

            _leftTex.SetPixels32(_leftPx);
            _leftTex.Apply(false);
        }

        public void RedrawRightFireTexture()
        {
            if (_rightTex == null || _rightPx == null) return;

            Color32 bg = IsRunning ? new Color32(22, 12, 10, 255) : new Color32(7, 5, 5, 255);
            PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, 0, 0, AuxW, AuxH, bg);
            if (!IsRunning)
            {
                _rightTex.SetPixels32(_rightPx);
                _rightTex.Apply(false);
                return;
            }

            Color32 hdrBg = new Color32(94, 34, 16, 255);
            Color32 cardBg = new Color32(34, 16, 12, 255);
            Color32 orange = new Color32(255, 148, 48, 255);
            Color32 red = new Color32(255, 62, 50, 255);
            Color32 green = new Color32(72, 248, 160, 255);
            Color32 cyan = new Color32(82, 232, 255, 255);
            Color32 purple = new Color32(255, 76, 224, 255);
            Color32 yellow = new Color32(255, 228, 72, 255);
            Color32 dim = new Color32(138, 78, 50, 255);

            // 右侧边缘 3 个页签软键提示条（对齐外侧 3 枚实体页键：火控 / 生物 / 炮塔）
            int tabH = Mathf.RoundToInt(AuxH * 0.107f);
            PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, AuxW - 7, Mathf.RoundToInt(AuxH * 0.679f), 5, tabH, _rightPage == RadarTerminalNode.RightMfdPage.Fire ? orange : dim);
            PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, AuxW - 7, Mathf.RoundToInt(AuxH * 0.446f), 5, tabH, _rightPage == RadarTerminalNode.RightMfdPage.BioList ? orange : dim);
            PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, AuxW - 7, Mathf.RoundToInt(AuxH * 0.214f), 5, tabH, _rightPage == RadarTerminalNode.RightMfdPage.GunBay ? orange : dim);

            if (_rightPage == RadarTerminalNode.RightMfdPage.Fire)
            {
                PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 30, AuxW - 20, 24, hdrBg);
                PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 24, LocalizationStore.T("mfd.right.fire.header"), orange, 1);

                // 武器保险状态横幅
                int bannerX = 12;
                int bannerW = AuxW - 26;
                if (_weaponsArmed)
                {
                    bool flash = Mathf.PingPong(Time.time * 4f, 1f) > 0.35f;
                    PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, bannerX, AuxH - 70, bannerW, 32, flash ? new Color32(150, 20, 16, 255) : new Color32(72, 12, 10, 255));
                    PixelCanvasRenderer.DrawTextCentered(_rightPx, AuxW, AuxH, bannerX + bannerW / 2, AuxH - 60,
                        LocalizationStore.T("mfd.right.fire.armed"),
                        new Color32(255, 238, 200, 255), 1);
                }
                else
                {
                    PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, bannerX, AuxH - 70, bannerW, 32, new Color32(48, 30, 12, 255));
                    PixelCanvasRenderer.DrawTextCentered(_rightPx, AuxW, AuxH, bannerX + bannerW / 2, AuxH - 60,
                        LocalizationStore.T("mfd.right.fire.safe"),
                        orange, 1);
                }

                // 目标锁定信息框
                PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, bannerX, AuxH - 142, bannerW, 64, cardBg);
                if (_hasSelectedEntity && IsDataLinkActive)
                {
                    RadarBioContact found = default(RadarBioContact);
                    bool alive = false;
                    int idx = 0;
                    List<RadarBioContact> bios = _linkedRadar.BioContacts;
                    for (int i = 0; i < bios.Count; i++)
                    {
                        if (bios[i].EntityObjectIndex == _selectedEntityIndex)
                        {
                            found = bios[i];
                            alive = true;
                            idx = i + 1;
                            break;
                        }
                    }
                    if (alive)
                    {
                        string tgtLine = PixelCanvasRenderer.TruncateTextToWidth(
                            LocalizationStore.T("mfd.right.fire.tgt_locked", idx, bios.Count, found.DisplayName),
                            bannerW - 12, 1);
                        PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 96, tgtLine, red, 1);
                        PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 116,
                            LocalizationStore.T("mfd.right.fire.tgt_dist", found.Distance, found.RelativeBearingDeg),
                            orange, 1);
                        float hpRatio = found.MaxHealth > 0.1f ? Mathf.Clamp01(found.CurrentHealth / found.MaxHealth) : 1f;
                        int hpW = bannerW - 12;
                        PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 134, hpW, 10, new Color32(55, 20, 18, 255));
                        PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 134, Mathf.RoundToInt(hpW * hpRatio), 10, red);
                    }
                    else
                    {
                        PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 114, LocalizationStore.T("mfd.right.fire.tgt_lost"), orange, 1);
                    }
                }
                else if (_hasSelectedShip && IsDataLinkActive)
                {
                    RadarShipContact foundShip = default(RadarShipContact);
                    bool aliveShip = false;
                    List<RadarShipContact> ships = _linkedRadar.ShipContacts;
                    for (int i = 0; i < ships.Count; i++)
                    {
                        if (ships[i].ShipId == _selectedShipId)
                        {
                            foundShip = ships[i];
                            aliveShip = true;
                            break;
                        }
                    }
                    if (aliveShip)
                    {
                        string sLine = PixelCanvasRenderer.TruncateTextToWidth(
                            LocalizationStore.T("mfd.right.fire.ship_locked", foundShip.DisplayName),
                            bannerW - 12, 1);
                        PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 96, sLine, red, 1);
                        PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 118,
                            LocalizationStore.T("mfd.right.fire.ship_info", foundShip.Distance, foundShip.BlockCount),
                            orange, 1);
                    }
                    else
                    {
                        PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 114, LocalizationStore.T("mfd.right.fire.tgt_lost"), orange, 1);
                    }
                }
                else if (_hasMarkedWorldPos)
                {
                    PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 102, LocalizationStore.T("mfd.right.fire.coord_locked"), yellow, 1);
                    PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 124, LocalizationStore.T("mfd.right.fire.coord_ready"), orange, 1);
                }
                else
                {
                    int bioCnt = IsDataLinkActive ? _linkedRadar.BioContacts.Count : 0;
                    PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 102, LocalizationStore.T("mfd.right.fire.no_tgt"), dim, 1);
                    PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 124, LocalizationStore.T("mfd.right.fire.bio_cnt", bioCnt), orange, 1);
                }

                // 舰炮充能队列
                List<CationCannonNode> cannons = _terminal != null ? _terminal.GetShipCannonsSnapshot() : CationCannonNode.GetActiveCannonsSnapshot();
                string selTag = (_selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count)
                    ? LocalizationStore.T("mfd.right.fire.guns_sel", cannons.Count, _selectedCannonIndex + 1)
                    : LocalizationStore.T("mfd.right.fire.guns_auto", cannons.Count);
                PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 164, selTag, cyan, 1);

                int showGuns = Mathf.Min(4, cannons.Count);
                int barX = 44;
                int gunBarW = Mathf.Max(80, AuxW - 114);
                for (int i = 0; i < showGuns; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null) continue;
                    int y = AuxH - 188 - i * 24;
                    bool isSel = (_selectedCannonIndex == i);
                    PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 14, y, string.Format("#{0}", i + 1), isSel ? yellow : orange, 1);
                    PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, barX, y, gunBarW, 12, new Color32(42, 24, 18, 255));
                    int fillW = Mathf.RoundToInt(gunBarW * Mathf.Clamp01(c.CapacitorCharge));
                    bool lackWater = c.IsSwitchOn && c.IsPowered && !c.IsGridTripped && c.RequiresFreshWater && !c.HasFreshWaterForShot;
                    bool lackPipe = lackWater && !c.IsWaterPipeConnected;
                    bool isBlocked = c.IsSwitchOn && c.IsPowered && !c.IsGridTripped && !lackWater && c.IsTraverseBlocked;
                    Color32 barCol = isBlocked
                        ? new Color32(255, 118, 48, 255)
                        : (c.IsReadyToFire
                            ? green
                            : (c.IsGridTripped ? red : (lackWater ? orange : (c.IsSwitchOn && c.IsPowered ? cyan : dim))));
                    PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, barX, y, fillW, 12, barCol);
                    string st = isBlocked
                        ? LocalizationStore.T("mfd.right.gun_blocked")
                        : (c.IsReadyToFire
                            ? LocalizationStore.T("mfd.right.gun_rdy")
                            : (lackPipe
                                ? LocalizationStore.T("mfd.right.gun_nopipe")
                                : (lackWater
                                    ? LocalizationStore.T("mfd.right.gun_nowater")
                                    : (c.IsGridTripped
                                        ? LocalizationStore.T("mfd.right.guns.trp")
                                        : (!c.IsSwitchOn
                                            ? LocalizationStore.T("mfd.right.gun_off")
                                            : (!c.IsPowered
                                                ? LocalizationStore.T("mfd.right.guns.nop")
                                                : (c.Phase != CationCannonPhase.Idle
                                                    ? LocalizationStore.T("mfd.sts.busy")
                                                    : string.Format("{0:00}%", c.CapacitorCharge * 100f))))))));
                    PixelCanvasRenderer.DrawTextRight(_rightPx, AuxW, AuxH, AuxW - 14, y, st, barCol, 1);
                }
                if (showGuns == 0)
                {
                    PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 16, AuxH - 204, LocalizationStore.T("mfd.right.no_cannon"), dim, 1);
                }

                PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 14, 44, LocalizationStore.T("mfd.right.sts", LocalizeShortStatus(_fireShortStatus)), _weaponsArmed ? red : orange, 1);
                DrawBottomActionBar(_rightPx, AuxW, AuxH,
                    LocalizationStore.T("mfd.btn.sel_gun"),
                    LocalizationStore.T("mfd.btn.clr_lock"),
                    orange, cyan);
            }
            else if (_rightPage == RadarTerminalNode.RightMfdPage.BioList)
            {
                PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 30, AuxW - 20, 24, hdrBg);
                PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 24,
                    LocalizationStore.T("mfd.right.bio.header", GetBioFilterShortLabel()),
                    orange, 1);

                if (!IsDataLinkActive)
                {
                    PixelCanvasRenderer.DrawTextCentered(_rightPx, AuxW, AuxH, AuxW / 2, AuxH / 2,
                        LocalizationStore.T("mfd.right.bio.offline"),
                        orange, 1);
                }
                else
                {
                    List<RadarBioContact> bios = GetFilteredBioContacts();
                    PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 50,
                        LocalizationStore.T("mfd.right.bio.contacts", bios.Count),
                        cyan, 1);
                    int show = Mathf.Min(6, bios.Count);
                    int cardX = 10;
                    int cardW = AuxW - 24;
                    for (int i = 0; i < show; i++)
                    {
                        RadarBioContact b = bios[i];
                        int cardY = AuxH - 92 - i * 38;
                        bool isLocked = _hasSelectedEntity && b.EntityObjectIndex == _selectedEntityIndex;
                        PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, cardX, cardY, cardW, 34, isLocked ? new Color32(82, 22, 18, 255) : cardBg);

                        string tag = b.Category == RadarBioCategory.Boss
                            ? LocalizationStore.T("mfd.bio_tag.boss")
                            : (b.Category == RadarBioCategory.Hostile
                                ? LocalizationStore.T("mfd.bio_tag.hostile")
                                : (b.Category == RadarBioCategory.Bird
                                    ? LocalizationStore.T("mfd.bio_tag.bird")
                                    : LocalizationStore.T("mfd.bio_tag.wildlife")));
                        Color32 tc = b.Category == RadarBioCategory.Boss ? purple
                            : (b.Category == RadarBioCategory.Hostile ? red
                            : (b.Category == RadarBioCategory.Bird ? cyan : yellow));

                        string distStr = LocalizationStore.T("mfd.right.bio.dist_brg", b.Distance, b.RelativeBearingDeg);
                        int distW = PixelCanvasRenderer.MeasureTextWidth(distStr, 1);
                        int maxNameW = Mathf.Max(40, cardW - 12 - distW - 8);
                        string nameStr = PixelCanvasRenderer.TruncateTextToWidth(tag + " " + b.DisplayName, maxNameW, 1);

                        PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, cardX + 6, cardY + 15, nameStr, tc, 1);
                        PixelCanvasRenderer.DrawTextRight(_rightPx, AuxW, AuxH, cardX + cardW - 6, cardY + 15, distStr, tc, 1);

                        float hp = b.MaxHealth > 0.1f ? Mathf.Clamp01(b.CurrentHealth / b.MaxHealth) : 1f;
                        int hpW = cardW - 12;
                        PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, cardX + 6, cardY + 4, hpW, 6, new Color32(55, 24, 20, 255));
                        PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, cardX + 6, cardY + 4, Mathf.RoundToInt(hpW * hp), 6, tc);
                    }
                    if (show == 0)
                    {
                        PixelCanvasRenderer.DrawTextCentered(_rightPx, AuxW, AuxH, AuxW / 2, AuxH / 2,
                            LocalizationStore.T("mfd.right.bio.none"),
                            dim, 1);
                    }
                }

                DrawBottomActionBar(_rightPx, AuxW, AuxH,
                    LocalizationStore.T("mfd.btn.filter"),
                    LocalizationStore.T("mfd.btn.lock_top"),
                    orange, cyan);
            }
            else
            {
                PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 30, AuxW - 20, 24, hdrBg);
                PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 24, LocalizationStore.T("mfd.right.guns.header"), orange, 1);

                List<CationCannonNode> cannons = _terminal != null ? _terminal.GetShipCannonsSnapshot() : CationCannonNode.GetActiveCannonsSnapshot();
                float totalW = 0f;
                int readyCnt = 0;
                for (int i = 0; i < cannons.Count; i++)
                {
                    if (cannons[i] == null || !cannons[i].IsPlaced) continue;
                    if (cannons[i].IsDemandingPower) totalW += cannons[i].EffectiveDemandPowerW;
                    if (cannons[i].IsReadyToFire) readyCnt++;
                }
                PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 52,
                    LocalizationStore.T("mfd.right.guns.summary", readyCnt, cannons.Count, totalW),
                    cyan, 1);

                int show = Mathf.Min(4, cannons.Count);
                int cardX = 10;
                int cardW = AuxW - 24;
                for (int i = 0; i < show; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null) continue;
                    int cardY = AuxH - 108 - i * 48;
                    bool isSel = (_selectedCannonIndex == i);
                    PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, cardX, cardY, cardW, 42, isSel ? new Color32(66, 36, 18, 255) : cardBg);

                    string pwrStr = c.IsGridTripped
                        ? LocalizationStore.T("mfd.right.guns.trp")
                        : (!c.IsSwitchOn
                            ? LocalizationStore.T("mfd.right.guns.off")
                            : (c.IsPowered ? string.Format("{0:0}W", c.EffectiveDemandPowerW) : LocalizationStore.T("mfd.right.guns.nop")));
                    Color32 sc = c.IsGridTripped ? red : (!c.IsSwitchOn ? dim : (c.IsReadyToFire ? green : cyan));
                    PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, cardX + 6, cardY + 21,
                        LocalizationStore.T("mfd.right.guns.row", i + 1, pwrStr),
                        isSel ? yellow : sc, 1);
                    PixelCanvasRenderer.DrawTextRight(_rightPx, AuxW, AuxH, cardX + cardW - 6, cardY + 21, string.Format("{0:0}%", c.CapacitorCharge * 100f), sc, 1);

                    int capW = cardW - 12;
                    PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, cardX + 6, cardY + 6, capW, 9, new Color32(52, 24, 18, 255));
                    PixelCanvasRenderer.FillRect(_rightPx, AuxW, AuxH, cardX + 6, cardY + 6, Mathf.RoundToInt(capW * Mathf.Clamp01(c.CapacitorCharge)), 9, sc);
                }
                if (show == 0)
                {
                    PixelCanvasRenderer.DrawTextCentered(_rightPx, AuxW, AuxH, AuxW / 2, AuxH / 2,
                        LocalizationStore.T("mfd.right.no_cannon"),
                        dim, 1);
                }

                PixelCanvasRenderer.DrawText(_rightPx, AuxW, AuxH, 14, 44, LocalizationStore.T("mfd.right.sts", LocalizeShortStatus(_fireShortStatus)), orange, 1);
                DrawBottomActionBar(_rightPx, AuxW, AuxH,
                    LocalizationStore.T("mfd.btn.gun_pwr"),
                    LocalizationStore.T("mfd.btn.all_pwr"),
                    orange, cyan);
            }

            _rightTex.SetPixels32(_rightPx);
            _rightTex.Apply(false);
        }

        private static void DrawBottomActionBar(Color32[] buf, int w, int h, string lblA, string lblB, Color32 colA, Color32 colB)
        {
            int padX = 12;
            int gap = 8;
            int btnW = (w - padX * 2 - gap) / 2;
            int btnH = 24;
            int btnY = 8;
            Color32 btnBg = new Color32(16, 26, 34, 255);
            PixelCanvasRenderer.FillRect(buf, w, h, padX, btnY, btnW, btnH, btnBg);
            PixelCanvasRenderer.FillRect(buf, w, h, padX + btnW + gap, btnY, btnW, btnH, btnBg);

            int textYA = btnY + (btnH - PixelCanvasRenderer.MeasureTextHeight(lblA, 1)) / 2;
            int textYB = btnY + (btnH - PixelCanvasRenderer.MeasureTextHeight(lblB, 1)) / 2;
            PixelCanvasRenderer.DrawTextCentered(buf, w, h, padX + btnW / 2, textYA, lblA, colA, 1);
            PixelCanvasRenderer.DrawTextCentered(buf, w, h, padX + btnW + gap + btnW / 2, textYB, lblB, colB, 1);
        }

        private static string GetModeShortLabel(RadarDisplayMode m)
        {
            switch (m)
            {
                case RadarDisplayMode.IslandNav: return LocalizationStore.T("mfd.softkey.isl");
                case RadarDisplayMode.BioTrack: return LocalizationStore.T("mfd.softkey.bio");
                case RadarDisplayMode.Terrain: return LocalizationStore.T("mfd.softkey.ter");
                default: return LocalizationStore.T("mfd.softkey.all");
            }
        }

        private string GetBioFilterShortLabel()
        {
            if (_bioFilter == RadarTerminalNode.BioThreatFilter.BossOnly) return LocalizationStore.T("mfd.bio_filter.boss");
            if (_bioFilter == RadarTerminalNode.BioThreatFilter.HostileAndBoss) return LocalizationStore.T("mfd.bio_filter.hostile");
            return LocalizationStore.T("mfd.bio_filter.all");
        }

        private static string LocalizeShortStatus(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            switch (raw)
            {
                case "READY": return LocalizationStore.T("mfd.sts.ready");
                case "ARMED": return LocalizationStore.T("mfd.sts.armed");
                case "SAFE": return LocalizationStore.T("mfd.sts.safe");
                case "CLEARED": return LocalizationStore.T("mfd.sts.cleared");
                case "LOCKED": return LocalizationStore.T("mfd.sts.locked");
                case "MARKED": return LocalizationStore.T("mfd.sts.marked");
                case "GUN ON": return LocalizationStore.T("mfd.sts.gun_on");
                case "GUN OFF": return LocalizationStore.T("mfd.sts.gun_off");
                case "ALL GUN ON": return LocalizationStore.T("mfd.sts.all_gun_on");
                case "ALL GUN OFF": return LocalizationStore.T("mfd.sts.all_gun_off");
                case "SAFE LOCK": return LocalizationStore.T("mfd.sts.safe_lock");
                case "NO LINK": return LocalizationStore.T("mfd.sts.no_link");
                case "NO TARGET": return LocalizationStore.T("mfd.sts.no_target");
                case "NO GUNS": return LocalizationStore.T("mfd.sts.no_guns");
                case "SALVO!": return LocalizationStore.T("mfd.sts.salvo");
                case "FIRE!": return LocalizationStore.T("mfd.sts.fire");
                case "NO PIPE": return LocalizationStore.T("mfd.sts.no_pipe");
                case "NO WATER": return LocalizationStore.T("mfd.sts.no_water");
                case "CHARGING": return LocalizationStore.T("mfd.sts.charging");
                case "TGT LOST": return LocalizationStore.T("mfd.sts.tgt_lost");
                case "OUT RANGE": return LocalizationStore.T("mfd.sts.out_range");
                case "ARC BLOCKED": return LocalizationStore.T("mfd.sts.arc_blocked");
                case "GRID TRIP": return LocalizationStore.T("mfd.sts.grid_trip");
                case "NO POWER": return LocalizationStore.T("mfd.sts.no_power");
                case "BUSY": return LocalizationStore.T("mfd.sts.busy");
                case "OK": return LocalizationStore.T("mfd.sts.ok");
                case "SCANNED": return LocalizationStore.T("mfd.sts.scanned");
                case "RESET OK": return LocalizationStore.T("mfd.sts.reset_ok");
                case "NO TRIP": return LocalizationStore.T("mfd.sts.no_trip");
                case "LIGHTS ON": return LocalizationStore.T("mfd.sts.lights_on");
                case "LIGHTS OFF": return LocalizationStore.T("mfd.sts.lights_off");
                case "ENG START": return LocalizationStore.T("mfd.sts.eng_start");
                case "ANCHOR DOWN": return LocalizationStore.T("mfd.sts.anchor_down");
                case "ANCHOR UP": return LocalizationStore.T("mfd.sts.anchor_up");
                case "NO ANCHOR": return LocalizationStore.T("mfd.sts.no_anchor");
                case "ANCHOR BUSY": return LocalizationStore.T("mfd.sts.anchor_busy");
                case "ENG STOP": return LocalizationStore.T("mfd.sts.eng_stop");
                case "DIR: FWD": return LocalizationStore.T("mfd.sts.dir_fwd");
                case "DIR: REV": return LocalizationStore.T("mfd.sts.dir_rev");
                default: return raw;
            }
        }

        private static Color32 EvaluateTerrainColor(float heightY)
        {
            if (heightY < -6f) return new Color32(10, 28, 48, 255);
            if (heightY < -0.5f) return new Color32(18, 72, 96, 255);
            if (heightY < 2.2f) return new Color32(165, 148, 86, 255);
            if (heightY < 10f) return new Color32(52, 142, 74, 255);
            if (heightY < 24f) return new Color32(138, 118, 68, 255);
            return new Color32(198, 92, 62, 255);
        }
    }
}
