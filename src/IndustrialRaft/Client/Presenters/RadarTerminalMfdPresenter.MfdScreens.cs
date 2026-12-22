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
            float half = ScopeSize * 0.5f;
            float scopeRadiusPx = ScopeSize * 0.415f;
            float invR = 1f / scopeRadiusPx;
            float activeRange = GetEffectiveScopeRange();
            bool showTerrain = running && (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain || _linkedRadar.DisplayMode == RadarDisplayMode.Combined);
            float terrainRadius = _linkedRadar != null ? _linkedRadar.TerrainScanRadius : 300f;
            float[] terrainHeights = _linkedRadar != null ? _linkedRadar.TerrainHeightGrid : null;
            bool[] terrainValid = _linkedRadar != null ? _linkedRadar.TerrainValidGrid : null;
            int gridRes = PhasedArrayRadarNode.TerrainGridResolution;
            float sweepRad = Mathf.Repeat(Time.time * 1.6f, Mathf.PI * 2f);

            for (int py = 0; py < ScopeSize; py++)
            {
                float ny = (py - half) * invR;
                int rowOff = py * ScopeSize;
                for (int px = 0; px < ScopeSize; px++)
                {
                    float nx = (px - half) * invR;
                    float r2 = nx * nx + ny * ny;
                    if (r2 > 1.0f)
                    {
                        _mainPx[rowOff + px] = bgOut;
                        continue;
                    }

                    Color32 col = IsRunning ? bgIn : new Color32(5, 8, 10, 255);

                    if (showTerrain && terrainHeights != null && terrainValid != null)
                    {
                        float wx = nx * (activeRange / Mathf.Max(1f, terrainRadius));
                        float wz = ny * (activeRange / Mathf.Max(1f, terrainRadius));
                        if (Mathf.Abs(wx) <= 1f && Mathf.Abs(wz) <= 1f)
                        {
                            int gx = Mathf.Clamp(Mathf.RoundToInt((wx * 0.5f + 0.5f) * (gridRes - 1)), 0, gridRes - 1);
                            int gz = Mathf.Clamp(Mathf.RoundToInt((wz * 0.5f + 0.5f) * (gridRes - 1)), 0, gridRes - 1);
                            int gi = gz * gridRes + gx;
                            if (terrainValid[gi]) col = EvaluateTerrainColor(terrainHeights[gi]);
                        }
                    }

                    if (running)
                    {
                        float ang = Mathf.Atan2(nx, ny);
                        if (ang < 0f) ang += Mathf.PI * 2f;
                        float diff = sweepRad - ang;
                        if (diff < 0f) diff += Mathf.PI * 2f;
                        if (diff < 0.52f)
                        {
                            float glow = (1f - diff / 0.52f) * 0.36f;
                            col.r = (byte)Mathf.Min(255, col.r + Mathf.RoundToInt(42f * glow));
                            col.g = (byte)Mathf.Min(255, col.g + Mathf.RoundToInt(225f * glow));
                            col.b = (byte)Mathf.Min(255, col.b + Mathf.RoundToInt(215f * glow));
                        }
                    }

                    float r = Mathf.Sqrt(r2);
                    if (Mathf.Abs(r - 0.33f) < 0.009f
                        || Mathf.Abs(r - 0.66f) < 0.009f
                        || Mathf.Abs(r - 0.99f) < 0.013f
                        || Mathf.Abs(nx) < 0.0065f
                        || Mathf.Abs(ny) < 0.0065f)
                    {
                        col = IsRunning ? gridCol : dimCol;
                    }

                    _mainPx[rowOff + px] = col;
                }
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
                        if (isl.IsFrequencyMatched) DrawDiamond(_mainPx, ScopeSize, ScopeSize, cx, cy, 8, new Color32(70, 255, 235, 255));
                        else if (isl.IsStoryLandmark) DrawDiamond(_mainPx, ScopeSize, ScopeSize, cx, cy, 7, new Color32(255, 200, 70, 255));
                        else DrawDot(_mainPx, ScopeSize, ScopeSize, cx, cy, 4, new Color32(80, 235, 130, 255));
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

                        DrawDot(_mainPx, ScopeSize, ScopeSize, cx, cy, rPx, dc);
                        if (_hasSelectedEntity && bio.EntityObjectIndex == _selectedEntityIndex)
                        {
                            DrawReticle(_mainPx, ScopeSize, ScopeSize, cx, cy, 11, new Color32(255, 90, 60, 255));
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
                        DrawReticle(_mainPx, ScopeSize, ScopeSize, cx, cy, 10, new Color32(255, 225, 60, 255));
                    }
                }

                DrawDot(_mainPx, ScopeSize, ScopeSize, (int)half, (int)half, 4, new Color32(255, 255, 255, 255));
            }

            if (IsRunning)
            {
                // 顶部状态栏文字
                string topL = _linkedRadar != null
                    ? LocalizationStore.Format("mfd.ppi.top_mode_range", "{0} {1:0}米", GetModeShortLabel(_linkedRadar.DisplayMode), activeRange)
                    : LocalizationStore.Get("mfd.ppi.no_radar", "无雷达");
                DrawText(_mainPx, ScopeSize, ScopeSize, 8, ScopeSize - 18, topL, cyan, 1);

                string topR = _linkedRadar != null
                    ? LocalizationStore.Format("mfd.ppi.heading", "航向 {0:000}°", Mathf.Repeat(_linkedRadar.transform.eulerAngles.y, 360f))
                    : LocalizationStore.Get("mfd.ppi.offline", "离线");
                DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 8, ScopeSize - 18, topR, amber, 1);

                // 左侧 4 个 MFD 实体边框软键对齐标签（综合 / 岛屿 / 生物 / 地形）
                int skY0 = Mathf.RoundToInt(ScopeSize * 0.820f) - 6;
                int skY1 = Mathf.RoundToInt(ScopeSize * 0.602f) - 6;
                int skY2 = Mathf.RoundToInt(ScopeSize * 0.383f) - 6;
                int skY3 = Mathf.RoundToInt(ScopeSize * 0.164f) - 6;

                RadarDisplayMode curMode = _linkedRadar != null ? _linkedRadar.DisplayMode : RadarDisplayMode.Combined;
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, skY0, LocalizationStore.Get("mfd.softkey.all", "综合"), curMode == RadarDisplayMode.Combined ? cyan : gridCol, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, skY1, LocalizationStore.Get("mfd.softkey.isl", "岛屿"), curMode == RadarDisplayMode.IslandNav ? cyan : gridCol, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, skY2, LocalizationStore.Get("mfd.softkey.bio", "生物"), curMode == RadarDisplayMode.BioTrack ? cyan : gridCol, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, skY3, LocalizationStore.Get("mfd.softkey.ter", "地形"), curMode == RadarDisplayMode.Terrain ? cyan : gridCol, 1);

                // 右侧 4 个 MFD 实体边框软键对齐标签（量程 / 重扫 / 雷达 / 电源）
                DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 4, skY0, LocalizationStore.Get("mfd.softkey.rng", "量程"), cyan, 1);
                DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 4, skY1, LocalizationStore.Get("mfd.softkey.scn", "重扫"), cyan, 1);
                DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 4, skY2, LocalizationStore.Get("mfd.softkey.rdr", "雷达"), amber, 1);
                DrawTextRight(_mainPx, ScopeSize, ScopeSize, ScopeSize - 4, skY3, LocalizationStore.Get("mfd.softkey.pwr", "电源"), running ? new Color32(70, 255, 165, 255) : amber, 1);

                // 中央离线大提示
                if (!running)
                {
                    int boxW = Mathf.Min(ScopeSize - 40, 224);
                    int boxH = 44;
                    int boxX = (ScopeSize - boxW) / 2;
                    int boxY = (ScopeSize - boxH) / 2;
                    FillRect(_mainPx, ScopeSize, ScopeSize, boxX, boxY, boxW, boxH, new Color32(28, 16, 8, 255));
                    string msg = _linkedRadar == null
                        ? LocalizationStore.Get("mfd.ppi.no_radar_link", "未连接雷达")
                        : LocalizationStore.Get("mfd.ppi.radar_offline", "雷达已离线");
                    int msgScale = MeasureTextWidth(msg, 2) <= boxW - 16 ? 2 : 1;
                    int msgH = MeasureTextHeight(msg, msgScale);
                    DrawTextCentered(_mainPx, ScopeSize, ScopeSize, ScopeSize / 2, boxY + (boxH - msgH) / 2, msg, amber, msgScale);
                }
            }

            _mainTex.SetPixels32(_mainPx);
            _mainTex.Apply(false);
        }

        public void RedrawLeftNavTexture()
        {
            if (_leftTex == null || _leftPx == null) return;

            Color32 bg = IsRunning ? new Color32(8, 18, 30, 255) : new Color32(5, 7, 10, 255);
            FillRect(_leftPx, AuxW, AuxH, 0, 0, AuxW, AuxH, bg);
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
            FillRect(_leftPx, AuxW, AuxH, 2, Mathf.RoundToInt(AuxH * 0.679f), 5, tabH, _leftPage == RadarTerminalNode.LeftMfdPage.Nav ? cyan : dim);
            FillRect(_leftPx, AuxW, AuxH, 2, Mathf.RoundToInt(AuxH * 0.446f), 5, tabH, _leftPage == RadarTerminalNode.LeftMfdPage.Grid ? cyan : dim);
            FillRect(_leftPx, AuxW, AuxH, 2, Mathf.RoundToInt(AuxH * 0.214f), 5, tabH, _leftPage == RadarTerminalNode.LeftMfdPage.Ship ? cyan : dim);

            if (_leftPage == RadarTerminalNode.LeftMfdPage.Nav)
            {
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 30, AuxW - 18, 24, hdrBg);
                DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 24, LocalizationStore.Get("mfd.left.nav.header", "1/3 导航 / 频段"), cyan, 1);

                // 4 位大号频段读数面板
                FillRect(_leftPx, AuxW, AuxH, 14, AuxH - 92, AuxW - 24, 54, new Color32(6, 28, 42, 255));
                string freqStr = _linkedRadar != null ? ("#" + _linkedRadar.GetFrequencyString()) : "#----";
                int fScale = AuxW >= 260 ? 4 : 3;
                int fH = MeasureTextHeight(freqStr, fScale);
                DrawTextCentered(_leftPx, AuxW, AuxH, 14 + (AuxW - 24) / 2, (AuxH - 92) + (54 - fH) / 2, freqStr, cyan, fScale);

                ChunkPointType matched = ChunkPointType.None;
                bool locked = _linkedRadar != null && _linkedRadar.IsCurrentFrequencyUnlockedAndValid(out matched);
                string freqStatus = locked
                    ? LocalizationStore.Format("mfd.left.nav.freq_locked", "频段: 锁定 {0}", PhasedArrayRadarNode.GetIslandDisplayName(matched))
                    : LocalizationStore.Get("mfd.left.nav.freq_scanning", "频段: 扫描搜寻中");
                freqStatus = TruncateTextToWidth(freqStatus, AuxW - 30, 1);
                DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 112, freqStatus, locked ? green : amber, 1);

                // 实时载波波形
                int waveBoxY = AuxH - 150;
                int waveBoxH = 32;
                FillRect(_leftPx, AuxW, AuxH, 14, waveBoxY, AuxW - 24, waveBoxH, new Color32(5, 22, 32, 255));
                float phase = Time.time * 4.2f;
                int waveCenterY = waveBoxY + waveBoxH / 2;
                for (int x = 18; x < AuxW - 14; x++)
                {
                    float amp = IsDataLinkActive ? (locked ? 10.5f : 6.5f) : 1.5f;
                    int wy = waveCenterY + Mathf.RoundToInt(Mathf.Sin(x * 0.11f + phase) * amp);
                    SetPxSafe(_leftPx, AuxW, AuxH, x, wy, locked ? green : cyan);
                    SetPxSafe(_leftPx, AuxW, AuxH, x, wy + 1, locked ? green : cyan);
                }

                List<PhasedArrayRadarNode> radars = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                int rIdx = _linkedRadar != null ? radars.IndexOf(_linkedRadar) + 1 : 0;
                string rLine;
                if (_linkedRadar == null)
                {
                    rLine = LocalizationStore.Get("mfd.left.nav.radar_none", "雷达: 未连接");
                }
                else if (_linkedRadar.IsRunning)
                {
                    rLine = LocalizationStore.Format("mfd.left.nav.radar_on", "雷达 {0}/{1}: 在线 160W", rIdx, radars.Count);
                }
                else
                {
                    rLine = LocalizationStore.Format("mfd.left.nav.radar_off", "雷达 {0}/{1}: 离线", rIdx, radars.Count);
                }
                DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 172, rLine, IsDataLinkActive ? green : amber, 1);

                DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 194, LocalizationStore.Get("mfd.left.nav.islands_hdr", "周边岛屿目标:"), cyan, 1);
                if (IsDataLinkActive)
                {
                    List<RadarIslandContact> isls = _linkedRadar.IslandContacts;
                    int show = Mathf.Min(5, isls.Count);
                    for (int i = 0; i < show; i++)
                    {
                        RadarIslandContact isl = isls[i];
                        int rowY = AuxH - 214 - i * 20;
                        string tag = isl.IsFrequencyMatched
                            ? LocalizationStore.Get("mfd.left.nav.tag_freq", "频")
                            : (isl.IsStoryLandmark
                                ? LocalizationStore.Get("mfd.left.nav.tag_story", "剧")
                                : LocalizationStore.Get("mfd.left.nav.tag_island", "岛"));
                        Color32 rowCol = isl.IsFrequencyMatched ? green : (isl.IsStoryLandmark ? amber : cyan);
                        string distStr = LocalizationStore.Format("mfd.left.nav.row_dist", "{0:0}米 {1:000}°", isl.Distance, isl.RelativeBearingDeg);
                        int distW = MeasureTextWidth(distStr, 1);
                        int maxNameW = Mathf.Max(40, (AuxW - 14) - 18 - distW - 8);
                        string leftLabel = TruncateTextToWidth(tag + " " + isl.DisplayName, maxNameW, 1);
                        DrawText(_leftPx, AuxW, AuxH, 18, rowY, leftLabel, rowCol, 1);
                        DrawTextRight(_leftPx, AuxW, AuxH, AuxW - 14, rowY, distStr, rowCol, 1);
                    }
                    if (show == 0)
                    {
                        DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 220, LocalizationStore.Get("mfd.left.nav.no_contacts", "无岛屿回波信号"), dim, 1);
                    }
                }
                else
                {
                    DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 220, LocalizationStore.Get("mfd.left.nav.link_offline", "雷达数据链离线"), amber, 1);
                }

                DrawBottomActionBar(_leftPx, AuxW, AuxH,
                    LocalizationStore.Get("mfd.btn.preset", "剧情频段"),
                    LocalizationStore.Get("mfd.btn.rescan", "刷新扫描"),
                    cyan, amber);
            }
            else if (_leftPage == RadarTerminalNode.LeftMfdPage.Grid)
            {
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 30, AuxW - 18, 24, hdrBg);
                DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 24, LocalizationStore.Get("mfd.left.grid.header", "2/3 全船电网监控"), cyan, 1);

                PowerGridNetworkState net = PowerGridManager.GetNetworkState(PowerEndpoint.FromRadarTerminal(_terminal));
                float genW = net != null ? net.GenerationW : 0f;
                float demW = net != null ? net.DemandW : 0f;
                float load = net != null ? net.LoadRatio : 0f;
                bool tripped = net != null && net.IsTripped;

                // 发电与负载状态
                DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 54, LocalizationStore.Format("mfd.left.grid.gen", "发电: {0:0}W", genW), green, 1);
                DrawTextRight(_leftPx, AuxW, AuxH, AuxW - 14, AuxH - 54, LocalizationStore.Format("mfd.left.grid.use", "负载: {0:0}W", demW), amber, 1);

                // 负载率进度条
                Color32 loadCol = tripped ? red : (load >= 0.85f ? amber : green);
                string loadLbl = tripped
                    ? LocalizationStore.Get("mfd.left.grid.tripped", "!! 电网过载跳闸 !!")
                    : LocalizationStore.Format("mfd.left.grid.load", "负载率: {0:0}%", Mathf.Clamp(load * 100f, 0f, 999f));
                DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 78, loadLbl, loadCol, 1);
                int barW = AuxW - 30;
                FillRect(_leftPx, AuxW, AuxH, 16, AuxH - 98, barW, 14, barBg);
                FillRect(_leftPx, AuxW, AuxH, 16, AuxH - 98, Mathf.RoundToInt(barW * Mathf.Clamp01(load)), 14, loadCol);

                // 全船储能总览
                List<BatteryBankNode> banks = PowerGridManager.GetBatteryBanksSnapshot();
                float stored = 0f, cap = 0f, chg = 0f, dis = 0f;
                for (int i = 0; i < banks.Count; i++)
                {
                    if (banks[i] == null || !banks[i].IsPlaced) continue;
                    stored += banks[i].StoredWh;
                    cap += banks[i].capacityWh;
                    chg += banks[i].LastChargeW;
                    dis += banks[i].LastDischargeW;
                }
                float soc = cap > 0.1f ? Mathf.Clamp01(stored / cap) : 0f;
                DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 124, LocalizationStore.Format("mfd.left.grid.bat", "储能({0}): {1:0}%", banks.Count, soc * 100f), cyan, 1);
                string batFlow = chg > 0.5f
                    ? LocalizationStore.Format("mfd.left.grid.bat_chg", "充电 +{0:0}W", chg)
                    : (dis > 0.5f
                        ? LocalizationStore.Format("mfd.left.grid.bat_dis", "放电 -{0:0}W", dis)
                        : LocalizationStore.Get("mfd.left.grid.bat_idle", "待机 0W"));
                DrawTextRight(_leftPx, AuxW, AuxH, AuxW - 14, AuxH - 124, batFlow, dis > 0.5f ? amber : green, 1);
                FillRect(_leftPx, AuxW, AuxH, 16, AuxH - 144, barW, 13, barBg);
                FillRect(_leftPx, AuxW, AuxH, 16, AuxH - 144, Mathf.RoundToInt(barW * soc), 13, soc < 0.2f ? amber : cyan);

                // 原型发电机与燃料最低告警
                List<PrototypeGeneratorAnimator> gens = PowerGridManager.GetGeneratorsSnapshot();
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

                FillRect(_leftPx, AuxW, AuxH, 14, AuxH - 224, AuxW - 24, 68, cardBg);
                DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 176, LocalizationStore.Format("mfd.left.grid.gens", "发电机: {0}/{1} 运行", runGen, gens.Count), cyan, 1);
                DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 196, LocalizationStore.Format("mfd.left.grid.min_fuel", "最低燃料: {0:0}%", minFuelRatio * 100f), minFuelRatio < 0.2f && gens.Count > 0 ? amber : green, 1);

                // 全船照明统计
                List<IndustrialLampNode> lamps = PowerGridManager.GetIndustrialLampsSnapshot();
                int litLamps = 0, totalLamps = 0;
                for (int i = 0; i < lamps.Count; i++)
                {
                    if (lamps[i] == null || !lamps[i].IsPlaced) continue;
                    totalLamps++;
                    if (lamps[i].IsSwitchOn) litLamps++;
                }
                DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 216, LocalizationStore.Format("mfd.left.grid.lights", "甲板照明: {0}/{1} 开启", litLamps, totalLamps), litLamps > 0 ? green : dim, 1);

                string cmdText = LocalizationStore.Format("mfd.left.cmd_status", "指令: {0}", LocalizeShortStatus(_leftShortStatus));
                DrawText(_leftPx, AuxW, AuxH, 16, 46, cmdText, amber, 1);

                DrawBottomActionBar(_leftPx, AuxW, AuxH,
                    LocalizationStore.Get("mfd.btn.rst_grid", "电网合闸"),
                    LocalizationStore.Get("mfd.btn.lights", "全船照明"),
                    tripped ? red : cyan, amber);
            }
            else
            {
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 30, AuxW - 18, 24, hdrBg);
                DrawText(_leftPx, AuxW, AuxH, 18, AuxH - 24, LocalizationStore.Get("mfd.left.ship.header", "3/3 推进与工业产线"), cyan, 1);

                List<ElectricEngineNode> engines = PowerGridManager.GetElectricEnginesSnapshot();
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
                DrawText(_leftPx, AuxW, AuxH, 16, AuxH - 54, LocalizationStore.Format("mfd.left.ship.hdg", "航向: {0:000}°", hdg), cyan, 1);
                DrawTextRight(_leftPx, AuxW, AuxH, AuxW - 14, AuxH - 54, LocalizationStore.Format("mfd.left.ship.spd", "航速: {0:0.0}节", spd), green, 1);

                // 重型电动推进状态卡片
                FillRect(_leftPx, AuxW, AuxH, 14, AuxH - 146, AuxW - 24, 80, cardBg);
                DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 86, LocalizationStore.Format("mfd.left.ship.prop", "电动推进: {0}/{1} 运行", engRun, engTotal), engRun > 0 ? green : amber, 1);
                string dirText;
                if (engTotal == 0) dirText = LocalizationStore.Get("mfd.left.ship.no_eng", "未部署电推引擎");
                else if (engOn == 0) dirText = LocalizationStore.Get("mfd.left.ship.all_stop", "全舰停机待命");
                else if (engFwd >= (engTotal + 1) / 2) dirText = LocalizationStore.Get("mfd.left.ship.fwd", "驱动: 正车前进");
                else dirText = LocalizationStore.Get("mfd.left.ship.rev", "驱动: 倒车后退");
                DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 110, dirText, engRun > 0 ? cyan : dim, 1);
                DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 134, LocalizationStore.Format("mfd.left.ship.sw_on", "电源接通: {0}/{1}", engOn, engTotal), dim, 1);

                // 全船工业加工产线监控
                List<IndustrialProcessorNode> procs = PowerGridManager.GetProcessorsSnapshot();
                int pTotal = 0, pRun = 0, pReady = 0;
                for (int i = 0; i < procs.Count; i++)
                {
                    IndustrialProcessorNode p = procs[i];
                    if (p == null || !p.IsPlaced) continue;
                    pTotal++;
                    if (p.IsActivelyProcessing) pRun++;
                    if (p.HasOutputReady) pReady++;
                }
                FillRect(_leftPx, AuxW, AuxH, 14, AuxH - 242, AuxW - 24, 84, cardBg);
                DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 178, LocalizationStore.Format("mfd.left.ship.fac", "工业产线: {0}/{1} 运行", pRun, pTotal), pRun > 0 ? green : cyan, 1);
                DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 202, LocalizationStore.Format("mfd.left.ship.out_ready", "待取成品: {0} 台", pReady), pReady > 0 ? amber : dim, 1);
                DrawText(_leftPx, AuxW, AuxH, 20, AuxH - 228, LocalizationStore.Format("mfd.left.ship.sts", "状态: {0}", LocalizeShortStatus(_leftShortStatus)), cyan, 1);

                DrawBottomActionBar(_leftPx, AuxW, AuxH,
                    LocalizationStore.Get("mfd.btn.eng_toggle", "引擎启停"),
                    LocalizationStore.Get("mfd.btn.eng_dir", "前进倒车"),
                    green, amber);
            }

            _leftTex.SetPixels32(_leftPx);
            _leftTex.Apply(false);
        }

        public void RedrawRightFireTexture()
        {
            if (_rightTex == null || _rightPx == null) return;

            Color32 bg = IsRunning ? new Color32(22, 12, 10, 255) : new Color32(7, 5, 5, 255);
            FillRect(_rightPx, AuxW, AuxH, 0, 0, AuxW, AuxH, bg);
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
            FillRect(_rightPx, AuxW, AuxH, AuxW - 7, Mathf.RoundToInt(AuxH * 0.679f), 5, tabH, _rightPage == RadarTerminalNode.RightMfdPage.Fire ? orange : dim);
            FillRect(_rightPx, AuxW, AuxH, AuxW - 7, Mathf.RoundToInt(AuxH * 0.446f), 5, tabH, _rightPage == RadarTerminalNode.RightMfdPage.BioList ? orange : dim);
            FillRect(_rightPx, AuxW, AuxH, AuxW - 7, Mathf.RoundToInt(AuxH * 0.214f), 5, tabH, _rightPage == RadarTerminalNode.RightMfdPage.GunBay ? orange : dim);

            if (_rightPage == RadarTerminalNode.RightMfdPage.Fire)
            {
                FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 30, AuxW - 20, 24, hdrBg);
                DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 24, LocalizationStore.Get("mfd.right.fire.header", "1/3 阳离子炮火控"), orange, 1);

                // 武器保险状态横幅
                int bannerX = 12;
                int bannerW = AuxW - 26;
                if (_weaponsArmed)
                {
                    bool flash = Mathf.PingPong(Time.time * 4f, 1f) > 0.35f;
                    FillRect(_rightPx, AuxW, AuxH, bannerX, AuxH - 70, bannerW, 32, flash ? new Color32(150, 20, 16, 255) : new Color32(72, 12, 10, 255));
                    DrawTextCentered(_rightPx, AuxW, AuxH, bannerX + bannerW / 2, AuxH - 60,
                        LocalizationStore.Get("mfd.right.fire.armed", "!! 武器保险已解除 !!"),
                        new Color32(255, 238, 200, 255), 1);
                }
                else
                {
                    FillRect(_rightPx, AuxW, AuxH, bannerX, AuxH - 70, bannerW, 32, new Color32(48, 30, 12, 255));
                    DrawTextCentered(_rightPx, AuxW, AuxH, bannerX + bannerW / 2, AuxH - 60,
                        LocalizationStore.Get("mfd.right.fire.safe", "保险锁定 - 掀开护罩"),
                        orange, 1);
                }

                // 目标锁定信息框
                FillRect(_rightPx, AuxW, AuxH, bannerX, AuxH - 142, bannerW, 64, cardBg);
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
                        string tgtLine = TruncateTextToWidth(
                            LocalizationStore.Format("mfd.right.fire.tgt_locked", "锁定 [{0}/{1}] {2}", idx, bios.Count, found.DisplayName),
                            bannerW - 12, 1);
                        DrawText(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 96, tgtLine, red, 1);
                        DrawText(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 116,
                            LocalizationStore.Format("mfd.right.fire.tgt_dist", "距离:{0:0}米  方位:{1:000}°", found.Distance, found.RelativeBearingDeg),
                            orange, 1);
                        float hpRatio = found.MaxHealth > 0.1f ? Mathf.Clamp01(found.CurrentHealth / found.MaxHealth) : 1f;
                        int hpW = bannerW - 12;
                        FillRect(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 134, hpW, 10, new Color32(55, 20, 18, 255));
                        FillRect(_rightPx, AuxW, AuxH, bannerX + 6, AuxH - 134, Mathf.RoundToInt(hpW * hpRatio), 10, red);
                    }
                    else
                    {
                        DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 114, LocalizationStore.Get("mfd.right.fire.tgt_lost", "目标信号丢失"), orange, 1);
                    }
                }
                else if (_hasMarkedWorldPos)
                {
                    DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 102, LocalizationStore.Get("mfd.right.fire.coord_locked", "已标记定点打击坐标"), yellow, 1);
                    DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 124, LocalizationStore.Get("mfd.right.fire.coord_ready", "火控就绪 等待开火"), orange, 1);
                }
                else
                {
                    int bioCnt = IsDataLinkActive ? _linkedRadar.BioContacts.Count : 0;
                    DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 102, LocalizationStore.Get("mfd.right.fire.no_tgt", "尚未锁定火控目标"), dim, 1);
                    DrawText(_rightPx, AuxW, AuxH, bannerX + 8, AuxH - 124, LocalizationStore.Format("mfd.right.fire.bio_cnt", "周边生物回波: {0}", bioCnt), orange, 1);
                }

                // 舰炮充能队列
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                string selTag = (_selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count)
                    ? LocalizationStore.Format("mfd.right.fire.guns_sel", "舰炮 ({0}) 指定:#{1}", cannons.Count, _selectedCannonIndex + 1)
                    : LocalizationStore.Format("mfd.right.fire.guns_auto", "舰炮 ({0}) 自动分配", cannons.Count);
                DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 164, selTag, cyan, 1);

                int showGuns = Mathf.Min(4, cannons.Count);
                int barX = 44;
                int gunBarW = Mathf.Max(80, AuxW - 114);
                for (int i = 0; i < showGuns; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null) continue;
                    int y = AuxH - 188 - i * 24;
                    bool isSel = (_selectedCannonIndex == i);
                    DrawText(_rightPx, AuxW, AuxH, 14, y, string.Format("#{0}", i + 1), isSel ? yellow : orange, 1);
                    FillRect(_rightPx, AuxW, AuxH, barX, y, gunBarW, 12, new Color32(42, 24, 18, 255));
                    int fillW = Mathf.RoundToInt(gunBarW * Mathf.Clamp01(c.CapacitorCharge));
                    bool lackWater = c.IsSwitchOn && c.IsPowered && !c.IsGridTripped && c.RequiresFreshWater && !c.HasFreshWaterForShot;
                    bool lackPipe = lackWater && !c.IsWaterPipeConnected;
                    Color32 barCol = c.IsReadyToFire ? green : (lackWater ? orange : (c.IsPowered ? cyan : dim));
                    FillRect(_rightPx, AuxW, AuxH, barX, y, fillW, 12, barCol);
                    string st = c.IsReadyToFire
                        ? LocalizationStore.Get("mfd.right.gun_rdy", "就绪")
                        : (lackPipe
                            ? LocalizationStore.Get("mfd.right.gun_nopipe", "未接水")
                            : (lackWater
                                ? LocalizationStore.Get("mfd.right.gun_nowater", "缺淡水")
                                : (c.IsPowered ? string.Format("{0:00}%", c.CapacitorCharge * 100f) : LocalizationStore.Get("mfd.right.gun_off", "关闭"))));
                    DrawTextRight(_rightPx, AuxW, AuxH, AuxW - 14, y, st, barCol, 1);
                }
                if (showGuns == 0)
                {
                    DrawText(_rightPx, AuxW, AuxH, 16, AuxH - 204, LocalizationStore.Get("mfd.right.no_cannon", "未部署舰载阳离子炮"), dim, 1);
                }

                DrawText(_rightPx, AuxW, AuxH, 14, 44, LocalizationStore.Format("mfd.right.sts", "状态: {0}", LocalizeShortStatus(_fireShortStatus)), _weaponsArmed ? red : orange, 1);
                DrawBottomActionBar(_rightPx, AuxW, AuxH,
                    LocalizationStore.Get("mfd.btn.sel_gun", "选择炮塔"),
                    LocalizationStore.Get("mfd.btn.clr_lock", "清除锁定"),
                    orange, cyan);
            }
            else if (_rightPage == RadarTerminalNode.RightMfdPage.BioList)
            {
                FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 30, AuxW - 20, 24, hdrBg);
                DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 24,
                    LocalizationStore.Format("mfd.right.bio.header", "2/3 生物威胁 [{0}]", GetBioFilterShortLabel()),
                    orange, 1);

                if (!IsDataLinkActive)
                {
                    DrawTextCentered(_rightPx, AuxW, AuxH, AuxW / 2, AuxH / 2,
                        LocalizationStore.Get("mfd.right.bio.offline", "雷达数据链离线"),
                        orange, 1);
                }
                else
                {
                    List<RadarBioContact> bios = GetFilteredBioContacts();
                    DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 50,
                        LocalizationStore.Format("mfd.right.bio.contacts", "目标数: {0} (点击行锁定)", bios.Count),
                        cyan, 1);
                    int show = Mathf.Min(6, bios.Count);
                    int cardX = 10;
                    int cardW = AuxW - 24;
                    for (int i = 0; i < show; i++)
                    {
                        RadarBioContact b = bios[i];
                        int cardY = AuxH - 92 - i * 38;
                        bool isLocked = _hasSelectedEntity && b.EntityObjectIndex == _selectedEntityIndex;
                        FillRect(_rightPx, AuxW, AuxH, cardX, cardY, cardW, 34, isLocked ? new Color32(82, 22, 18, 255) : cardBg);

                        string tag = b.Category == RadarBioCategory.Boss
                            ? LocalizationStore.Get("mfd.bio_tag.boss", "首")
                            : (b.Category == RadarBioCategory.Hostile
                                ? LocalizationStore.Get("mfd.bio_tag.hostile", "敌")
                                : (b.Category == RadarBioCategory.Bird
                                    ? LocalizationStore.Get("mfd.bio_tag.bird", "空")
                                    : LocalizationStore.Get("mfd.bio_tag.wildlife", "野")));
                        Color32 tc = b.Category == RadarBioCategory.Boss ? purple
                            : (b.Category == RadarBioCategory.Hostile ? red
                            : (b.Category == RadarBioCategory.Bird ? cyan : yellow));

                        string distStr = LocalizationStore.Format("mfd.right.bio.dist_brg", "{0:0}米 {1:000}°", b.Distance, b.RelativeBearingDeg);
                        int distW = MeasureTextWidth(distStr, 1);
                        int maxNameW = Mathf.Max(40, cardW - 12 - distW - 8);
                        string nameStr = TruncateTextToWidth(tag + " " + b.DisplayName, maxNameW, 1);

                        DrawText(_rightPx, AuxW, AuxH, cardX + 6, cardY + 15, nameStr, tc, 1);
                        DrawTextRight(_rightPx, AuxW, AuxH, cardX + cardW - 6, cardY + 15, distStr, tc, 1);

                        float hp = b.MaxHealth > 0.1f ? Mathf.Clamp01(b.CurrentHealth / b.MaxHealth) : 1f;
                        int hpW = cardW - 12;
                        FillRect(_rightPx, AuxW, AuxH, cardX + 6, cardY + 4, hpW, 6, new Color32(55, 24, 20, 255));
                        FillRect(_rightPx, AuxW, AuxH, cardX + 6, cardY + 4, Mathf.RoundToInt(hpW * hp), 6, tc);
                    }
                    if (show == 0)
                    {
                        DrawTextCentered(_rightPx, AuxW, AuxH, AuxW / 2, AuxH / 2,
                            LocalizationStore.Get("mfd.right.bio.none", "无符合条件的生物"),
                            dim, 1);
                    }
                }

                DrawBottomActionBar(_rightPx, AuxW, AuxH,
                    LocalizationStore.Get("mfd.btn.filter", "威胁过滤"),
                    LocalizationStore.Get("mfd.btn.lock_top", "锁定首威"),
                    orange, cyan);
            }
            else
            {
                FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 30, AuxW - 20, 24, hdrBg);
                DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 24, LocalizationStore.Get("mfd.right.guns.header", "3/3 炮塔战备电源"), orange, 1);

                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                float totalW = 0f;
                int readyCnt = 0;
                for (int i = 0; i < cannons.Count; i++)
                {
                    if (cannons[i] == null || !cannons[i].IsPlaced) continue;
                    if (cannons[i].IsDemandingPower) totalW += cannons[i].EffectiveDemandPowerW;
                    if (cannons[i].IsReadyToFire) readyCnt++;
                }
                DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 52,
                    LocalizationStore.Format("mfd.right.guns.summary", "就绪:{0}/{1}  功耗:{2:0}W", readyCnt, cannons.Count, totalW),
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
                    FillRect(_rightPx, AuxW, AuxH, cardX, cardY, cardW, 42, isSel ? new Color32(66, 36, 18, 255) : cardBg);

                    string pwrStr = c.IsGridTripped
                        ? LocalizationStore.Get("mfd.right.guns.trp", "跳闸")
                        : (!c.IsSwitchOn
                            ? LocalizationStore.Get("mfd.right.guns.off", "关机")
                            : (c.IsPowered ? string.Format("{0:0}W", c.EffectiveDemandPowerW) : LocalizationStore.Get("mfd.right.guns.nop", "缺电")));
                    Color32 sc = c.IsGridTripped ? red : (!c.IsSwitchOn ? dim : (c.IsReadyToFire ? green : cyan));
                    DrawText(_rightPx, AuxW, AuxH, cardX + 6, cardY + 21,
                        LocalizationStore.Format("mfd.right.guns.row", "阳离子炮 #{0}  {1}", i + 1, pwrStr),
                        isSel ? yellow : sc, 1);
                    DrawTextRight(_rightPx, AuxW, AuxH, cardX + cardW - 6, cardY + 21, string.Format("{0:0}%", c.CapacitorCharge * 100f), sc, 1);

                    int capW = cardW - 12;
                    FillRect(_rightPx, AuxW, AuxH, cardX + 6, cardY + 6, capW, 9, new Color32(52, 24, 18, 255));
                    FillRect(_rightPx, AuxW, AuxH, cardX + 6, cardY + 6, Mathf.RoundToInt(capW * Mathf.Clamp01(c.CapacitorCharge)), 9, sc);
                }
                if (show == 0)
                {
                    DrawTextCentered(_rightPx, AuxW, AuxH, AuxW / 2, AuxH / 2,
                        LocalizationStore.Get("mfd.right.no_cannon", "未部署舰载阳离子炮"),
                        dim, 1);
                }

                DrawText(_rightPx, AuxW, AuxH, 14, 44, LocalizationStore.Format("mfd.right.sts", "状态: {0}", LocalizeShortStatus(_fireShortStatus)), orange, 1);
                DrawBottomActionBar(_rightPx, AuxW, AuxH,
                    LocalizationStore.Get("mfd.btn.gun_pwr", "单炮电源"),
                    LocalizationStore.Get("mfd.btn.all_pwr", "全舰战备"),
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
            FillRect(buf, w, h, padX, btnY, btnW, btnH, btnBg);
            FillRect(buf, w, h, padX + btnW + gap, btnY, btnW, btnH, btnBg);

            int textYA = btnY + (btnH - MeasureTextHeight(lblA, 1)) / 2;
            int textYB = btnY + (btnH - MeasureTextHeight(lblB, 1)) / 2;
            DrawTextCentered(buf, w, h, padX + btnW / 2, textYA, lblA, colA, 1);
            DrawTextCentered(buf, w, h, padX + btnW + gap + btnW / 2, textYB, lblB, colB, 1);
        }

        private static string GetModeShortLabel(RadarDisplayMode m)
        {
            switch (m)
            {
                case RadarDisplayMode.IslandNav: return LocalizationStore.Get("mfd.softkey.isl", "岛屿");
                case RadarDisplayMode.BioTrack: return LocalizationStore.Get("mfd.softkey.bio", "生物");
                case RadarDisplayMode.Terrain: return LocalizationStore.Get("mfd.softkey.ter", "地形");
                default: return LocalizationStore.Get("mfd.softkey.all", "综合");
            }
        }

        private string GetBioFilterShortLabel()
        {
            if (_bioFilter == RadarTerminalNode.BioThreatFilter.BossOnly) return LocalizationStore.Get("mfd.bio_filter.boss", "首领");
            if (_bioFilter == RadarTerminalNode.BioThreatFilter.HostileAndBoss) return LocalizationStore.Get("mfd.bio_filter.hostile", "敌对");
            return LocalizationStore.Get("mfd.bio_filter.all", "全部");
        }

        private static string LocalizeShortStatus(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            switch (raw)
            {
                case "READY": return LocalizationStore.Get("mfd.sts.ready", "待命就绪");
                case "ARMED": return LocalizationStore.Get("mfd.sts.armed", "保险解除");
                case "SAFE": return LocalizationStore.Get("mfd.sts.safe", "保险锁定");
                case "CLEARED": return LocalizationStore.Get("mfd.sts.cleared", "锁定清除");
                case "LOCKED": return LocalizationStore.Get("mfd.sts.locked", "目标锁定");
                case "MARKED": return LocalizationStore.Get("mfd.sts.marked", "坐标标记");
                case "GUN ON": return LocalizationStore.Get("mfd.sts.gun_on", "单炮开机");
                case "GUN OFF": return LocalizationStore.Get("mfd.sts.gun_off", "单炮关机");
                case "ALL GUN ON": return LocalizationStore.Get("mfd.sts.all_gun_on", "全舰开机");
                case "ALL GUN OFF": return LocalizationStore.Get("mfd.sts.all_gun_off", "全舰关机");
                case "SAFE LOCK": return LocalizationStore.Get("mfd.sts.safe_lock", "保险拦截");
                case "NO LINK": return LocalizationStore.Get("mfd.sts.no_link", "链路离线");
                case "NO TARGET": return LocalizationStore.Get("mfd.sts.no_target", "未锁目标");
                case "NO GUNS": return LocalizationStore.Get("mfd.sts.no_guns", "无炮可用");
                case "SALVO!": return LocalizationStore.Get("mfd.sts.salvo", "全舰齐射!");
                case "FIRE!": return LocalizationStore.Get("mfd.sts.fire", "单炮开火!");
                case "NO PIPE": return LocalizationStore.Get("mfd.sts.no_pipe", "后方未接水管");
                case "NO WATER": return LocalizationStore.Get("mfd.sts.no_water", "冷却淡水不足");
                case "CHARGING": return LocalizationStore.Get("mfd.sts.charging", "电容充能中");
                case "OK": return LocalizationStore.Get("mfd.sts.ok", "系统正常");
                case "SCANNED": return LocalizationStore.Get("mfd.sts.scanned", "扫描完成");
                case "RESET OK": return LocalizationStore.Get("mfd.sts.reset_ok", "合闸成功");
                case "NO TRIP": return LocalizationStore.Get("mfd.sts.no_trip", "电网正常");
                case "LIGHTS ON": return LocalizationStore.Get("mfd.sts.lights_on", "照明全开");
                case "LIGHTS OFF": return LocalizationStore.Get("mfd.sts.lights_off", "照明全关");
                case "ENG START": return LocalizationStore.Get("mfd.sts.eng_start", "引擎启动");
                case "ENG STOP": return LocalizationStore.Get("mfd.sts.eng_stop", "引擎停机");
                case "DIR: FWD": return LocalizationStore.Get("mfd.sts.dir_fwd", "正车前进");
                case "DIR: REV": return LocalizationStore.Get("mfd.sts.dir_rev", "倒车后退");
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
