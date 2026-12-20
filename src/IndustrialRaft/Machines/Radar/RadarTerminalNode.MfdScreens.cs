using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public partial class RadarTerminalNode
    {
        // =========================================================================
        // 军用三联屏实时光栅绘制引擎（256x256 主 PPI + 192x224 左导航 + 192x224 右火控）
        // =========================================================================

        private void RedrawMainScopeTexture()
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
            float scopeRadiusPx = ScopeSize * 0.42f;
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
                    if (Mathf.Abs(r - 0.33f) < 0.011f
                        || Mathf.Abs(r - 0.66f) < 0.011f
                        || Mathf.Abs(r - 0.99f) < 0.016f
                        || Mathf.Abs(nx) < 0.008f
                        || Mathf.Abs(ny) < 0.008f)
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
                        int cx = Mathf.RoundToInt(half + Mathf.Sin(rad) * normDist * (scopeRadiusPx - 5f));
                        int cy = Mathf.RoundToInt(half + Mathf.Cos(rad) * normDist * (scopeRadiusPx - 5f));
                        if (isl.IsFrequencyMatched) DrawDiamond(_mainPx, ScopeSize, ScopeSize, cx, cy, 6, new Color32(70, 255, 235, 255));
                        else if (isl.IsStoryLandmark) DrawDiamond(_mainPx, ScopeSize, ScopeSize, cx, cy, 5, new Color32(255, 200, 70, 255));
                        else DrawDot(_mainPx, ScopeSize, ScopeSize, cx, cy, 3, new Color32(80, 235, 130, 255));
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
                        int cx = Mathf.RoundToInt(half + Mathf.Sin(rad) * normDist * (scopeRadiusPx - 4f));
                        int cy = Mathf.RoundToInt(half + Mathf.Cos(rad) * normDist * (scopeRadiusPx - 4f));

                        Color32 dc;
                        int rPx = 3;
                        if (bio.Category == RadarBioCategory.Boss) { dc = new Color32(255, 65, 220, 255); rPx = 4; }
                        else if (bio.Category == RadarBioCategory.Hostile) dc = new Color32(255, 72, 62, 255);
                        else if (bio.Category == RadarBioCategory.Bird) { dc = new Color32(235, 245, 255, 255); rPx = 2; }
                        else dc = new Color32(235, 220, 80, 255);

                        DrawDot(_mainPx, ScopeSize, ScopeSize, cx, cy, rPx, dc);
                        if (_hasSelectedEntity && bio.EntityObjectIndex == _selectedEntityIndex)
                        {
                            DrawReticle(_mainPx, ScopeSize, ScopeSize, cx, cy, 8, new Color32(255, 90, 60, 255));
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
                        int cx = Mathf.RoundToInt(half + nx * (scopeRadiusPx - 4f));
                        int cy = Mathf.RoundToInt(half + nz * (scopeRadiusPx - 4f));
                        DrawReticle(_mainPx, ScopeSize, ScopeSize, cx, cy, 7, new Color32(255, 225, 60, 255));
                    }
                }

                DrawDot(_mainPx, ScopeSize, ScopeSize, (int)half, (int)half, 3, new Color32(255, 255, 255, 255));
            }

            if (IsRunning)
            {
                // 顶部状态栏文字
                string topL = _linkedRadar != null
                    ? string.Format("{0} {1:0}M", GetModeShortAscii(_linkedRadar.DisplayMode), activeRange)
                    : "NO RADAR";
                DrawText(_mainPx, ScopeSize, ScopeSize, 6, ScopeSize - 14, topL, cyan, 1);

                string topR = _linkedRadar != null
                    ? string.Format("HDG {0:000}", Mathf.Repeat(_linkedRadar.transform.eulerAngles.y, 360f))
                    : "OFFLINE";
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 50, ScopeSize - 14, topR, amber, 1);

                // 左侧 4 个 MFD 实体边框软键对齐标签（ALL / ISL / BIO / TER）
                RadarDisplayMode curMode = _linkedRadar != null ? _linkedRadar.DisplayMode : RadarDisplayMode.Combined;
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, 210, "ALL", curMode == RadarDisplayMode.Combined ? cyan : gridCol, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, 154, "ISL", curMode == RadarDisplayMode.IslandNav ? cyan : gridCol, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, 98, "BIO", curMode == RadarDisplayMode.BioTrack ? cyan : gridCol, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, 4, 42, "TER", curMode == RadarDisplayMode.Terrain ? cyan : gridCol, 1);

                // 右侧 4 个 MFD 实体边框软键对齐标签（RNG / SCN / RDR / PWR）
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 24, 210, "RNG", cyan, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 24, 154, "SCN", cyan, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 24, 98, "RDR", amber, 1);
                DrawText(_mainPx, ScopeSize, ScopeSize, ScopeSize - 24, 42, "PWR", running ? new Color32(70, 255, 165, 255) : amber, 1);

                // 中央离线大提示
                if (!running)
                {
                    FillRect(_mainPx, ScopeSize, ScopeSize, 46, 114, 164, 28, new Color32(28, 16, 8, 255));
                    string msg = _linkedRadar == null ? "NO RADAR LINK" : "RADAR OFFLINE";
                    DrawText(_mainPx, ScopeSize, ScopeSize, 60, 122, msg, amber, 2);
                }
            }

            _mainTex.SetPixels32(_mainPx);
            _mainTex.Apply(false);
        }

        private void RedrawLeftNavTexture()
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
            Color32 cyan = new Color32(82, 232, 255, 255);
            Color32 green = new Color32(74, 255, 152, 255);
            Color32 amber = new Color32(255, 195, 64, 255);
            Color32 red = new Color32(255, 68, 56, 255);
            Color32 dim = new Color32(42, 92, 124, 255);

            // 左侧边缘 3 个页签软键提示条（对齐外侧 3 枚实体页键：NAV / GRD / SHP）
            FillRect(_leftPx, AuxW, AuxH, 2, 152, 4, 24, _leftPage == LeftMfdPage.Nav ? cyan : dim);
            FillRect(_leftPx, AuxW, AuxH, 2, 100, 4, 24, _leftPage == LeftMfdPage.Grid ? cyan : dim);
            FillRect(_leftPx, AuxW, AuxH, 2, 48, 4, 24, _leftPage == LeftMfdPage.Ship ? cyan : dim);

            if (_leftPage == LeftMfdPage.Nav)
            {
                FillRect(_leftPx, AuxW, AuxH, 8, AuxH - 22, AuxW - 12, 18, hdrBg);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 17, "1/3 NAV / FREQ", cyan, 1);

                FillRect(_leftPx, AuxW, AuxH, 10, AuxH - 66, AuxW - 16, 38, new Color32(6, 28, 42, 255));
                string freqStr = _linkedRadar != null ? ("#" + _linkedRadar.GetFrequencyString()) : "#----";
                DrawText(_leftPx, AuxW, AuxH, 26, AuxH - 57, freqStr, cyan, 3);

                ChunkPointType matched;
                bool locked = _linkedRadar != null && _linkedRadar.IsCurrentFrequencyUnlockedAndValid(out matched);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 80, locked ? "FREQ: STORY LOCK" : "FREQ: SCANNING", locked ? green : amber, 1);

                FillRect(_leftPx, AuxW, AuxH, 10, AuxH - 108, AuxW - 16, 22, new Color32(5, 22, 32, 255));
                float phase = Time.time * 4.2f;
                for (int x = 12; x < AuxW - 10; x++)
                {
                    float amp = IsDataLinkActive ? (locked ? 7f : 4.5f) : 1f;
                    int wy = (AuxH - 97) + Mathf.RoundToInt(Mathf.Sin(x * 0.16f + phase) * amp);
                    SetPxSafe(_leftPx, AuxW, AuxH, x, wy, locked ? green : cyan);
                    SetPxSafe(_leftPx, AuxW, AuxH, x, wy + 1, locked ? green : cyan);
                }

                List<PhasedArrayRadarNode> radars = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                int rIdx = _linkedRadar != null ? radars.IndexOf(_linkedRadar) + 1 : 0;
                string rLine = _linkedRadar == null
                    ? "RDR: NONE"
                    : string.Format("RDR {0}/{1}: {2}", rIdx, radars.Count, _linkedRadar.IsRunning ? "ON 160W" : "OFF");
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 122, rLine, IsDataLinkActive ? green : amber, 1);

                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 136, "ISLANDS:", cyan, 1);
                if (IsDataLinkActive)
                {
                    List<RadarIslandContact> isls = _linkedRadar.IslandContacts;
                    int show = Mathf.Min(4, isls.Count);
                    for (int i = 0; i < show; i++)
                    {
                        RadarIslandContact isl = isls[i];
                        string tag = isl.IsFrequencyMatched ? "*" : (isl.IsStoryLandmark ? "S" : "I");
                        string row = string.Format("{0} {1:0000}M {2:000}D", tag, isl.Distance, isl.RelativeBearingDeg);
                        DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 150 - i * 12, row, isl.IsFrequencyMatched ? green : cyan, 1);
                    }
                    if (show == 0) DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 152, "NO CONTACTS", dim, 1);
                }
                else
                {
                    DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 152, "LINK OFFLINE", amber, 1);
                }

                DrawBottomActionBar(_leftPx, AuxW, AuxH, "PRESET", "RESCAN", cyan, amber);
            }
            else if (_leftPage == LeftMfdPage.Grid)
            {
                FillRect(_leftPx, AuxW, AuxH, 8, AuxH - 22, AuxW - 12, 18, hdrBg);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 17, "2/3 PWR GRID SCADA", cyan, 1);

                PowerGridNetworkState net = PowerGridManager.GetNetworkState(PowerEndpoint.FromRadarTerminal(this));
                float genW = net != null ? net.GenerationW : 0f;
                float demW = net != null ? net.DemandW : 0f;
                float load = net != null ? net.LoadRatio : 0f;
                bool tripped = net != null && net.IsTripped;

                // 发电与负载状态
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 38, string.Format("GEN: {0:0000}W", genW), green, 1);
                DrawText(_leftPx, AuxW, AuxH, 102, AuxH - 38, string.Format("USE: {0:0000}W", demW), amber, 1);

                // 负载率进度条
                Color32 loadCol = tripped ? red : (load >= 0.85f ? amber : green);
                string loadLbl = tripped ? "!! GRID TRIPPED !!" : string.Format("LOAD: {0:000}%", Mathf.Clamp(load * 100f, 0f, 999f));
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 54, loadLbl, loadCol, 1);
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 68, AuxW - 22, 10, new Color32(12, 28, 38, 255));
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 68, Mathf.RoundToInt((AuxW - 22) * Mathf.Clamp01(load)), 10, loadCol);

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
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 86, string.Format("BAT({0}): {1:000}%", banks.Count, soc * 100f), cyan, 1);
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 100, AuxW - 22, 9, new Color32(12, 28, 38, 255));
                FillRect(_leftPx, AuxW, AuxH, 12, AuxH - 100, Mathf.RoundToInt((AuxW - 22) * soc), 9, soc < 0.2f ? amber : cyan);
                string batFlow = chg > 0.5f ? string.Format("CHG +{0:0}W", chg) : (dis > 0.5f ? string.Format("DIS -{0:0}W", dis) : "IDLE 0W");
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 114, batFlow, dis > 0.5f ? amber : green, 1);

                // 原型发电机燃料最低告警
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
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 132, string.Format("GENS:{0}/{1} MIN FUEL:{2:00}%", runGen, gens.Count, minFuelRatio * 100f), minFuelRatio < 0.2f && gens.Count > 0 ? amber : cyan, 1);

                // 全船照明统计
                List<IndustrialLampNode> lamps = PowerGridManager.GetIndustrialLampsSnapshot();
                int litLamps = 0, totalLamps = 0;
                for (int i = 0; i < lamps.Count; i++)
                {
                    if (lamps[i] == null || !lamps[i].IsPlaced) continue;
                    totalLamps++;
                    if (lamps[i].IsSwitchOn) litLamps++;
                }
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 150, string.Format("DECK LIGHTS: {0}/{1} ON", litLamps, totalLamps), litLamps > 0 ? green : dim, 1);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 168, "CMD: " + _leftShortStatus, amber, 1);

                DrawBottomActionBar(_leftPx, AuxW, AuxH, "RST GRID", "LIGHTS", tripped ? red : cyan, amber);
            }
            else
            {
                FillRect(_leftPx, AuxW, AuxH, 8, AuxH - 22, AuxW - 12, 18, hdrBg);
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 17, "3/3 SHIP / ENG", cyan, 1);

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
                DrawText(_leftPx, AuxW, AuxH, 12, AuxH - 40, string.Format("HDG: {0:000}D", hdg), cyan, 1);
                DrawText(_leftPx, AuxW, AuxH, 102, AuxH - 40, string.Format("SPD: {0:0.0}", spd), green, 1);

                // 重型电动推进状态卡片
                FillRect(_leftPx, AuxW, AuxH, 10, AuxH - 96, AuxW - 16, 48, new Color32(10, 26, 40, 255));
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 60, string.Format("PROPULSION: {0}/{1}", engRun, engTotal), engRun > 0 ? green : amber, 1);
                string dirText = engTotal == 0 ? "NO ENGINE" : (engOn == 0 ? "ALL STOP" : (engFwd >= (engTotal + 1) / 2 ? "DRIVE: FORWARD" : "DRIVE: REVERSE"));
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 76, dirText, engRun > 0 ? cyan : dim, 1);
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 90, string.Format("SWITCH ON: {0}/{1}", engOn, engTotal), dim, 1);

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
                FillRect(_leftPx, AuxW, AuxH, 10, AuxH - 150, AuxW - 16, 46, new Color32(10, 26, 40, 255));
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 116, string.Format("FACTORIES: {0}/{1} RUN", pRun, pTotal), pRun > 0 ? green : cyan, 1);
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 132, string.Format("OUT READY: {0} UNITS", pReady), pReady > 0 ? amber : dim, 1);
                DrawText(_leftPx, AuxW, AuxH, 14, AuxH - 144, "STS: " + _leftShortStatus, cyan, 1);

                DrawBottomActionBar(_leftPx, AuxW, AuxH, "ENG ON/OF", "FWD/REV", green, amber);
            }

            _leftTex.SetPixels32(_leftPx);
            _leftTex.Apply(false);
        }

        private void RedrawRightFireTexture()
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

            Color32 orange = new Color32(255, 148, 48, 255);
            Color32 red = new Color32(255, 62, 50, 255);
            Color32 green = new Color32(72, 248, 160, 255);
            Color32 cyan = new Color32(82, 232, 255, 255);
            Color32 purple = new Color32(255, 76, 224, 255);
            Color32 yellow = new Color32(255, 228, 72, 255);
            Color32 dim = new Color32(124, 68, 42, 255);

            // 右侧边缘 3 个页签软键提示条（对齐外侧 3 枚实体页键：FIR / BIO / GUN）
            FillRect(_rightPx, AuxW, AuxH, AuxW - 6, 152, 4, 24, _rightPage == RightMfdPage.Fire ? orange : dim);
            FillRect(_rightPx, AuxW, AuxH, AuxW - 6, 100, 4, 24, _rightPage == RightMfdPage.BioList ? orange : dim);
            FillRect(_rightPx, AuxW, AuxH, AuxW - 6, 48, 4, 24, _rightPage == RightMfdPage.GunBay ? orange : dim);

            if (_rightPage == RightMfdPage.Fire)
            {
                FillRect(_rightPx, AuxW, AuxH, 4, AuxH - 22, AuxW - 12, 18, new Color32(94, 34, 16, 255));
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 17, "1/3 CATION FIRE CTRL", orange, 1);

                if (_weaponsArmed)
                {
                    bool flash = Mathf.PingPong(Time.time * 4f, 1f) > 0.35f;
                    FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 48, AuxW - 18, 20, flash ? new Color32(150, 20, 16, 255) : new Color32(72, 12, 10, 255));
                    DrawText(_rightPx, AuxW, AuxH, 16, AuxH - 42, "!! WEAPONS ARMED !!", new Color32(255, 238, 200, 255), 1);
                }
                else
                {
                    FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 48, AuxW - 18, 20, new Color32(48, 30, 12, 255));
                    DrawText(_rightPx, AuxW, AuxH, 22, AuxH - 42, "SAFE - FLIP COVER", orange, 1);
                }

                FillRect(_rightPx, AuxW, AuxH, 8, AuxH - 96, AuxW - 18, 42, new Color32(34, 16, 12, 255));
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
                        DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 66, string.Format("TGT {0}/{1} LOCKED", idx, bios.Count), red, 1);
                        DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 78, string.Format("D:{0:000}M B:{1:000}D", found.Distance, found.RelativeBearingDeg), orange, 1);
                        float hpRatio = found.MaxHealth > 0.1f ? Mathf.Clamp01(found.CurrentHealth / found.MaxHealth) : 1f;
                        FillRect(_rightPx, AuxW, AuxH, 12, AuxH - 90, 152, 7, new Color32(55, 20, 18, 255));
                        FillRect(_rightPx, AuxW, AuxH, 12, AuxH - 90, Mathf.RoundToInt(152 * hpRatio), 7, red);
                    }
                    else
                    {
                        DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 74, "TARGET LOST", orange, 1);
                    }
                }
                else if (_hasMarkedWorldPos)
                {
                    DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 68, "COORD MARK LOCKED", yellow, 1);
                    DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 82, "READY FOR STRIKE", orange, 1);
                }
                else
                {
                    int bioCnt = IsDataLinkActive ? _linkedRadar.BioContacts.Count : 0;
                    DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 68, "NO TARGET LOCKED", dim, 1);
                    DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 82, string.Format("BIO CONTACTS: {0}", bioCnt), orange, 1);
                }

                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                string selTag = (_selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count)
                    ? string.Format("GUNS ({0}) SEL:#{1}", cannons.Count, _selectedCannonIndex + 1)
                    : string.Format("GUNS ({0}) AUTO", cannons.Count);
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 110, selTag, cyan, 1);

                int showGuns = Mathf.Min(4, cannons.Count);
                for (int i = 0; i < showGuns; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null) continue;
                    int y = AuxH - 126 - i * 16;
                    bool isSel = (_selectedCannonIndex == i);
                    DrawText(_rightPx, AuxW, AuxH, 10, y, string.Format("#{0}", i + 1), isSel ? yellow : orange, 1);
                    FillRect(_rightPx, AuxW, AuxH, 28, y, 100, 8, new Color32(42, 24, 18, 255));
                    int fillW = Mathf.RoundToInt(100f * Mathf.Clamp01(c.CapacitorCharge));
                    Color32 barCol = c.IsReadyToFire ? green : (c.IsPowered ? cyan : dim);
                    FillRect(_rightPx, AuxW, AuxH, 28, y, fillW, 8, barCol);
                    string st = c.IsReadyToFire ? "RDY" : (c.IsPowered ? string.Format("{0:00}%", c.CapacitorCharge * 100f) : "OFF");
                    DrawText(_rightPx, AuxW, AuxH, 134, y, st, barCol, 1);
                }
                if (showGuns == 0) DrawText(_rightPx, AuxW, AuxH, 12, AuxH - 130, "NO CANNON DEPLOYED", dim, 1);

                DrawText(_rightPx, AuxW, AuxH, 10, 30, "STS: " + _fireShortStatus, _weaponsArmed ? red : orange, 1);
                DrawBottomActionBar(_rightPx, AuxW, AuxH, "SEL GUN", "CLR LOCK", orange, cyan);
            }
            else if (_rightPage == RightMfdPage.BioList)
            {
                FillRect(_rightPx, AuxW, AuxH, 4, AuxH - 22, AuxW - 12, 18, new Color32(94, 34, 16, 255));
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 17, string.Format("2/3 BIO [{0}]", GetBioFilterAscii()), orange, 1);

                if (!IsDataLinkActive)
                {
                    DrawText(_rightPx, AuxW, AuxH, 18, AuxH - 90, "RADAR LINK OFFLINE", orange, 1);
                }
                else
                {
                    List<RadarBioContact> bios = GetFilteredBioContacts();
                    DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 34, string.Format("CONTACTS: {0} (TAP ROW)", bios.Count), cyan, 1);
                    int show = Mathf.Min(6, bios.Count);
                    for (int i = 0; i < show; i++)
                    {
                        RadarBioContact b = bios[i];
                        int y = AuxH - 56 - i * 24;
                        bool isLocked = _hasSelectedEntity && b.EntityObjectIndex == _selectedEntityIndex;
                        FillRect(_rightPx, AuxW, AuxH, 8, y - 4, AuxW - 18, 20, isLocked ? new Color32(82, 22, 18, 255) : new Color32(32, 16, 12, 255));

                        string tag = b.Category == RadarBioCategory.Boss ? "B"
                            : (b.Category == RadarBioCategory.Hostile ? "H"
                            : (b.Category == RadarBioCategory.Bird ? "A" : "W"));
                        Color32 tc = b.Category == RadarBioCategory.Boss ? purple
                            : (b.Category == RadarBioCategory.Hostile ? red
                            : (b.Category == RadarBioCategory.Bird ? cyan : yellow));

                        DrawText(_rightPx, AuxW, AuxH, 12, y + 6, string.Format("{0} {1:000}M {2:000}D", tag, b.Distance, b.RelativeBearingDeg), tc, 1);
                        float hp = b.MaxHealth > 0.1f ? Mathf.Clamp01(b.CurrentHealth / b.MaxHealth) : 1f;
                        FillRect(_rightPx, AuxW, AuxH, 12, y - 1, 148, 4, new Color32(55, 24, 20, 255));
                        FillRect(_rightPx, AuxW, AuxH, 12, y - 1, Mathf.RoundToInt(148f * hp), 4, tc);
                    }
                    if (show == 0) DrawText(_rightPx, AuxW, AuxH, 16, AuxH - 80, "NO MATCHING BIO", dim, 1);
                }

                DrawBottomActionBar(_rightPx, AuxW, AuxH, "FILTER", "LOCK TOP", orange, cyan);
            }
            else
            {
                FillRect(_rightPx, AuxW, AuxH, 4, AuxH - 22, AuxW - 12, 18, new Color32(94, 34, 16, 255));
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 17, "3/3 GUN BAY POWER", orange, 1);

                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                float totalW = 0f;
                int readyCnt = 0;
                for (int i = 0; i < cannons.Count; i++)
                {
                    if (cannons[i] == null || !cannons[i].IsPlaced) continue;
                    if (cannons[i].IsDemandingPower) totalW += cannons[i].EffectiveDemandPowerW;
                    if (cannons[i].IsReadyToFire) readyCnt++;
                }
                DrawText(_rightPx, AuxW, AuxH, 10, AuxH - 36, string.Format("RDY:{0}/{1} PWR:{2:0}W", readyCnt, cannons.Count, totalW), cyan, 1);

                int show = Mathf.Min(4, cannons.Count);
                for (int i = 0; i < show; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null) continue;
                    int y = AuxH - 68 - i * 32;
                    bool isSel = (_selectedCannonIndex == i);
                    FillRect(_rightPx, AuxW, AuxH, 8, y - 4, AuxW - 18, 27, isSel ? new Color32(66, 36, 18, 255) : new Color32(32, 16, 12, 255));

                    string pwrStr = c.IsGridTripped ? "TRP" : (!c.IsSwitchOn ? "OFF" : (c.IsPowered ? string.Format("{0:0}W", c.EffectiveDemandPowerW) : "NOP"));
                    Color32 sc = c.IsGridTripped ? red : (!c.IsSwitchOn ? dim : (c.IsReadyToFire ? green : cyan));
                    DrawText(_rightPx, AuxW, AuxH, 12, y + 10, string.Format("GUN #{0}  {1}", i + 1, pwrStr), isSel ? yellow : sc, 1);
                    DrawText(_rightPx, AuxW, AuxH, 120, y + 10, string.Format("{0:000}%", c.CapacitorCharge * 100f), sc, 1);

                    FillRect(_rightPx, AuxW, AuxH, 12, y, 152, 6, new Color32(52, 24, 18, 255));
                    FillRect(_rightPx, AuxW, AuxH, 12, y, Mathf.RoundToInt(152f * Mathf.Clamp01(c.CapacitorCharge)), 6, sc);
                }
                if (show == 0) DrawText(_rightPx, AuxW, AuxH, 14, AuxH - 80, "NO CANNON DEPLOYED", dim, 1);

                DrawText(_rightPx, AuxW, AuxH, 10, 30, "STS: " + _fireShortStatus, orange, 1);
                DrawBottomActionBar(_rightPx, AuxW, AuxH, "GUN PWR", "ALL PWR", orange, cyan);
            }

            _rightTex.SetPixels32(_rightPx);
            _rightTex.Apply(false);
        }

        private static void DrawBottomActionBar(Color32[] buf, int w, int h, string lblA, string lblB, Color32 colA, Color32 colB)
        {
            FillRect(buf, w, h, 8, 6, 84, 16, new Color32(16, 26, 34, 255));
            FillRect(buf, w, h, 98, 6, 84, 16, new Color32(16, 26, 34, 255));
            DrawText(buf, w, h, 14, 10, lblA, colA, 1);
            DrawText(buf, w, h, 104, 10, lblB, colB, 1);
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
