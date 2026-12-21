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
        public string GetControlPrompt(string ctrlId)
        {
            EnsureLinkedRadar();
            switch (ctrlId)
            {
                case "TermPower":
                    if (_isGridTripped)
                    {
                        return string.Format("[终端主电源键] ⚡ 电网过载跳闸 | 按 E {0}终端（请至发电机/电缆合闸）",
                            _switchOn ? "关闭" : "开启");
                    }
                    return _switchOn
                        ? string.Format("[终端主电源键] 状态: {0} | 按 E 关闭终端", _isPowered ? "在线 40W" : "缺电(需40W)")
                        : "[终端主电源键] 状态: 已关机 | 按 E 开启终端";

                case "FreqDial_0":
                case "FreqDial_1":
                case "FreqDial_2":
                case "FreqDial_3":
                {
                    int idx = ctrlId[ctrlId.Length - 1] - '0';
                    if (_linkedRadar == null) return string.Format("[频率旋钮 #{0}] 未检测到相控阵雷达", idx + 1);
                    int[] f = _linkedRadar.GetFrequencyCopy();
                    return string.Format("[频率旋钮 #{0}] 当前位: {1} (总频 #{2}) | 按 E +1 / Shift+E -1", idx + 1, f[idx], _linkedRadar.GetFrequencyString());
                }

                case "FreqPreset":
                {
                    if (_linkedRadar == null) return "[剧情频段快捷调谐键] 未检测到相控阵雷达";
                    ChunkPointType matched;
                    string cur = _linkedRadar.IsCurrentFrequencyUnlockedAndValid(out matched)
                        ? ("已锁定 " + PhasedArrayRadarNode.GetIslandDisplayName(matched))
                        : ("当前 #" + _linkedRadar.GetFrequencyString());
                    return "[剧情频段快捷调谐键] " + cur + " | 按 E 切换下一已解锁剧情频率";
                }

                case "ModeCombined":
                    return BuildModePrompt("综合战术", RadarDisplayMode.Combined);
                case "ModeIsland":
                    return BuildModePrompt("岛屿导航", RadarDisplayMode.IslandNav);
                case "ModeBio":
                    return BuildModePrompt("生物追踪", RadarDisplayMode.BioTrack);
                case "ModeTerrain":
                    return BuildModePrompt("地形测绘", RadarDisplayMode.Terrain);

                case "RangeCycle":
                    return string.Format("[MFD 量程键] 当前量程: {0:0}m | 按 E 切换量程", GetEffectiveScopeRange());

                case "RescanTerrain":
                    return "[MFD 地形重扫键] 按 E 清空并重新扫描周边地形高程";

                case "NextRadar":
                {
                    List<PhasedArrayRadarNode> list = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                    int idx = _linkedRadar != null ? list.IndexOf(_linkedRadar) : -1;
                    return string.Format("[MFD 雷达切换键] 当前链入: #{0}/{1} | 按 E 切换至下一座相控阵雷达",
                        idx >= 0 ? (idx + 1) : 0, list.Count);
                }

                case "RemoteRadarPower":
                {
                    if (_linkedRadar == null) return "[MFD 远程雷达电源键] 未检测到相控阵雷达";
                    if (_linkedRadar.IsGridTripped)
                    {
                        return string.Format("[MFD 远程雷达电源键] ⚡ 雷达电网跳闸 | 按 E 远程{0}（请至发电机/电缆合闸）",
                            _linkedRadar.IsSwitchOn ? "关机" : "开机");
                    }
                    string st = !_linkedRadar.IsSwitchOn ? "已关机" : (_linkedRadar.IsPowered ? "在线 160W" : "缺电(160W)");
                    return string.Format("[MFD 远程雷达电源键] 雷达状态: {0} | 按 E 远程{1}", st, _linkedRadar.IsSwitchOn ? "关机" : "开机");
                }

                case "Trackball":
                    return "[军用轨迹球] " + GetTargetSummaryShort() + " | 按 E 锁定最近敌对/生物目标";

                case "TargetPrev":
                    return "[上一生物目标键] " + GetTargetSummaryShort() + " | 按 E 切换上一目标";

                case "TargetClear":
                    return "[清除锁定键] " + GetTargetSummaryShort() + " | 按 E 清除当前火控锁定";

                case "TargetNext":
                    return "[下一生物目标键] " + GetTargetSummaryShort() + " | 按 E 切换下一目标";

                case "ArmGuard":
                    return _weaponsArmed
                        ? "[红色武器保险护罩] 已掀开 (ARMED - 火控解除保险！) | 按 E 盖下护罩上锁"
                        : "[红色武器保险护罩] 已锁定 (SAFE) | 按 E 掀开护罩解除阳离子炮发射保险";

                case "CannonSelect":
                {
                    List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                    string sel = (_selectedCannonIndex < 0 || _selectedCannonIndex >= cannons.Count)
                        ? "自动分配就绪炮塔"
                        : string.Format("指定阳离子炮 #{0} ({1})", _selectedCannonIndex + 1, cannons[_selectedCannonIndex].GetCompactStatusText());
                    return string.Format("[炮塔选择键] 当前: {0} (共 {1} 门) | 按 E 轮换", sel, cannons.Count);
                }

                case "FireSingle":
                    return _weaponsArmed
                        ? string.Format("[单炮发射键 (FIRE)] 目标: {0} | 按 E 下达单炮阳离子打击！", GetTargetSummaryShort())
                        : "[单炮发射键 (FIRE)] 武器保险未解除！请先按左侧红色武器保险护罩掀开保险";

                case "FireSalvo":
                    return _weaponsArmed
                        ? string.Format("[全舰齐射键 (SALVO)] 目标: {0} | 按 E 全舰阳离子炮齐射！", GetTargetSummaryShort())
                        : "[全舰齐射键 (SALVO)] 武器保险未解除！请先按左侧红色武器保险护罩掀开保险";

                case "PpiScreen":
                    if (!IsDataLinkActive) return "[主 PPI 战术雷达屏] 数据链离线（请确保终端 40W 与雷达 160W 均已通电开机）";
                    return string.Format("[主 PPI 战术雷达屏] {0} {1:0}m | 按 E 锁定准星处生物或标记轰炸坐标",
                        GetModeCnName(_linkedRadar.DisplayMode), GetEffectiveScopeRange());

                case "LeftPageNav":
                    return "[左屏页键: NAV 导航与频率] " + (_leftPage == LeftMfdPage.Nav ? "当前页" : "按 E 切换至此页");
                case "LeftPageGrid":
                    return "[左屏页键: GRID 全船电网监控] " + (_leftPage == LeftMfdPage.Grid ? "当前页" : "按 E 查看全船发电/储能/跳闸并远程合闸与控灯");
                case "LeftPageShip":
                    return "[左屏页键: SHIP 推进与工业产线] " + (_leftPage == LeftMfdPage.Ship ? "当前页" : "按 E 远程启停/换向全船电推并查看工业产线");

                case "LeftActionA":
                    if (_leftPage == LeftMfdPage.Nav) return "[左屏功能键 A: 剧情调频] 按 E 切换下一已解锁剧情频率";
                    if (_leftPage == LeftMfdPage.Grid) return "[左屏功能键 A: 全船合闸复位] 按 E 一键复位全木筏所有跳闸电网";
                    return "[左屏功能键 A: 全舰电推启停] 按 E 远程统一启动/停止所有重型电动推进引擎";

                case "LeftActionB":
                    if (_leftPage == LeftMfdPage.Nav) return "[左屏功能键 B: 立即重扫] 按 E 强制刷新雷达岛屿与生物扫描";
                    if (_leftPage == LeftMfdPage.Grid) return "[左屏功能键 B: 全船照明总控] 按 E 一键统一开关全木筏工业电灯";
                    return "[左屏功能键 B: 全舰电推换向] 按 E 远程切换全船重型电推前进/倒船";

                case "LeftScreen":
                    if (_leftPage == LeftMfdPage.Nav) return "[左副屏: 导航与频率 (NAV)] 按 E 切至下一页 (电网监控 GRID)";
                    if (_leftPage == LeftMfdPage.Grid) return "[左副屏: 全船电网总控 (GRID)] 按 E 切至下一页 (推进产线 SHIP)";
                    return "[左副屏: 推进与工业产线 (SHIP)] 按 E 切回导航页 (NAV)";

                case "RightPageFire":
                    return "[右屏页键: FIRE 综合火控] " + (_rightPage == RightMfdPage.Fire ? "当前页" : "按 E 切换至阳离子炮综合火控页");
                case "RightPageBio":
                    return "[右屏页键: BIO 生物威胁表] " + (_rightPage == RightMfdPage.BioList ? "当前页" : "按 E 查看 500m 分类生物威胁列表并直点锁定");
                case "RightPageGuns":
                    return "[右屏页键: GUNS 炮塔战备电源] " + (_rightPage == RightMfdPage.GunBay ? "当前页" : "按 E 逐门监控并远程开关阳离子炮电源");

                case "RightActionA":
                    if (_rightPage == RightMfdPage.Fire) return "[右屏功能键 A: 炮塔选择] 按 E 轮换 AUTO / 指定单门阳离子炮";
                    if (_rightPage == RightMfdPage.BioList) return string.Format("[右屏功能键 A: 生物威胁过滤] 当前: {0} | 按 E 切换 (全部/敌对+Boss/仅Boss)", GetBioFilterCnName());
                    return "[右屏功能键 A: 选中炮塔电源] 按 E 远程开关当前选中阳离子炮电源（AUTO 时开关全舰）";

                case "RightActionB":
                    if (_rightPage == RightMfdPage.Fire) return "[右屏功能键 B: 清除锁定] 按 E 清除当前生物锁定或轰炸坐标";
                    if (_rightPage == RightMfdPage.BioList) return "[右屏功能键 B: 锁定最高威胁] 按 E 按当前过滤一键锁定最高威胁生物";
                    return "[右屏功能键 B: 全舰炮塔战备] 按 E 一键开启/关闭全舰所有阳离子炮（省电/备战）";

                case "RightScreen":
                    if (_rightPage == RightMfdPage.BioList) return "[右副屏: 500m 生物威胁表 (BIO)] 直接瞄准屏幕某一行生物按 E 立即锁定！";
                    if (_rightPage == RightMfdPage.GunBay) return "[右副屏: 阳离子炮电源舱 (GUNS)] 对准某门炮按 E 选中 / Shift+E 远程开关该炮电源";
                    return "[右副屏: 综合火控 (FIRE)] 对准某门炮按 E 选中该炮 / 点顶部切至生物列表";

                default:
                    return GetStatusLabel();
            }
        }

        private string BuildModePrompt(string modeCn, RadarDisplayMode mode)
        {
            if (_linkedRadar == null) return string.Format("[MFD 模式键: {0}] 未检测到雷达", modeCn);
            bool active = _linkedRadar.DisplayMode == mode;
            return active
                ? string.Format("[MFD 模式键: {0}] 当前已激活", modeCn)
                : string.Format("[MFD 模式键: {0}] 按 E 切换至此模式", modeCn);
        }

        public string HandleControlInteract(string ctrlId, bool shiftHeld)
        {
            TriggerControlPressAnim(ctrlId);
            EnsureLinkedRadar();

            if (ctrlId == "TermPower")
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
                RedrawAllScreensNow();
                return !string.IsNullOrEmpty(fb) ? fb : (_switchOn ? "相控阵雷达终端已开机" : "相控阵雷达终端已关机");
            }

            if (!IsRunning)
            {
                return _isGridTripped
                    ? "终端电网过载跳闸：请前往发电机、储电模块或甲板电缆处合闸复位"
                    : (!_switchOn ? "终端已关机：请先按左侧绿色电源键开机" : "终端供电不足（需 40W）");
            }

            if (ctrlId == "ArmGuard")
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle_arm", null, out fb);
                SetFireShortStatus(_weaponsArmed ? "ARMED" : "SAFE");
                RedrawRightFireTexture();
                return fb;
            }

            if (ctrlId == "NextRadar")
            {
                List<PhasedArrayRadarNode> list = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                if (list.Count == 0) return "木筏上尚未部署任何相控阵雷达";
                int idx = _linkedRadar != null ? list.IndexOf(_linkedRadar) : -1;
                _linkedRadar = list[(idx + 1) % list.Count];
                if (_linkedRadar.IsRunning) _linkedRadar.ForceRefreshScans();
                RedrawAllScreensNow();
                return string.Format("已切换至相控阵雷达 #{0}/{1}", list.IndexOf(_linkedRadar) + 1, list.Count);
            }

            if (ctrlId == "RemoteRadarPower")
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "toggle", null, out fb);
                RedrawAllScreensNow();
                return !string.IsNullOrEmpty(fb) ? fb : "已切换远程雷达电源";
            }

            if (ctrlId.StartsWith("FreqDial_"))
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                int digitIdx = ctrlId[ctrlId.Length - 1] - '0';
                int[] freq = _linkedRadar.GetFrequencyCopy();
                freq[digitIdx] = (freq[digitIdx] + (shiftHeld ? 9 : 1)) % 10;
                return SendRadarFrequency(freq);
            }

            if (ctrlId == "FreqPreset")
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                return CycleUnlockedStoryFrequency(shiftHeld);
            }

            if (ctrlId == "ModeCombined") return SetRadarMode(RadarDisplayMode.Combined, "综合战术");
            if (ctrlId == "ModeIsland") return SetRadarMode(RadarDisplayMode.IslandNav, "岛屿导航");
            if (ctrlId == "ModeBio") return SetRadarMode(RadarDisplayMode.BioTrack, "生物追踪");
            if (ctrlId == "ModeTerrain") return SetRadarMode(RadarDisplayMode.Terrain, "地形测绘");

            if (ctrlId == "RangeCycle")
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain)
                {
                    float next = NextInCycle(TerrainRanges, _linkedRadar.TerrainScanRadius, shiftHeld);
                    _linkedRadar.TerrainScanRadius = next;
                    RedrawMainScopeTexture();
                    return string.Format("地形测绘量程已切换至 {0:0}m", next);
                }
                else
                {
                    float next = NextInCycle(StandardRanges, _linkedRadar.DisplayRange, shiftHeld);
                    _linkedRadar.DisplayRange = next;
                    RedrawMainScopeTexture();
                    return string.Format("雷达扫描量程已切换至 {0:0}m", next);
                }
            }

            if (ctrlId == "RescanTerrain")
            {
                if (_linkedRadar == null) return "未检测到相控阵雷达";
                _linkedRadar.ResetTerrainGrid();
                RedrawMainScopeTexture();
                return "已启动周边地形高程重新测绘";
            }

            if (ctrlId == "Trackball")
            {
                return LockNearestHostileOrBio();
            }
            if (ctrlId == "TargetPrev")
            {
                return CycleBioTarget(-1);
            }
            if (ctrlId == "TargetNext")
            {
                return CycleBioTarget(1);
            }
            if (ctrlId == "TargetClear")
            {
                _hasSelectedEntity = false;
                _hasMarkedWorldPos = false;
                _selectedEntityName = string.Empty;
                _markedCoordLabel = string.Empty;
                SyncCannonTrackingTargets();
                SetFireShortStatus("CLEARED");
                RedrawMainScopeTexture();
                RedrawRightFireTexture();
                return "已清除当前火控锁定与标记坐标";
            }

            if (ctrlId == "CannonSelect")
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count == 0)
                {
                    _selectedCannonIndex = -1;
                    return "木筏上尚未部署舰载阳离子炮";
                }
                _selectedCannonIndex++;
                if (_selectedCannonIndex >= cannons.Count) _selectedCannonIndex = -1;
                SyncCannonTrackingTargets();
                RedrawRightFireTexture();
                return _selectedCannonIndex < 0
                    ? "炮塔分配：自动选择就绪阳离子炮"
                    : string.Format("炮塔分配：指定阳离子炮 #{0}", _selectedCannonIndex + 1);
            }

            if (ctrlId == "FireSingle")
            {
                return ExecuteFireCommand(false);
            }
            if (ctrlId == "FireSalvo")
            {
                return ExecuteFireCommand(true);
            }

            // ===== 左副屏（NAV / GRID / SHIP）页面与快捷操控 =====
            if (ctrlId == "LeftPageNav") { _leftPage = LeftMfdPage.Nav; RedrawLeftNavTexture(); return "左屏已切换至: 导航与频率 (NAV)"; }
            if (ctrlId == "LeftPageGrid") { _leftPage = LeftMfdPage.Grid; RedrawLeftNavTexture(); return "左屏已切换至: 全船电网总控 (GRID)"; }
            if (ctrlId == "LeftPageShip") { _leftPage = LeftMfdPage.Ship; RedrawLeftNavTexture(); return "左屏已切换至: 推进与工业产线 (SHIP)"; }

            if (ctrlId == "LeftActionA")
            {
                if (_leftPage == LeftMfdPage.Nav)
                {
                    if (_linkedRadar == null) return "未检测到相控阵雷达";
                    return CycleUnlockedStoryFrequency(shiftHeld);
                }
                if (_leftPage == LeftMfdPage.Grid)
                {
                    return ExecuteFleetBreakerReset();
                }
                return ExecuteFleetEnginesToggle();
            }

            if (ctrlId == "LeftActionB")
            {
                if (_leftPage == LeftMfdPage.Nav)
                {
                    if (_linkedRadar == null || !_linkedRadar.IsRunning) return "相控阵雷达离线，无法扫描";
                    _linkedRadar.ForceRefreshScans();
                    RedrawAllScreensNow();
                    SetLeftShortStatus("SCANNED");
                    return "已强制刷新相控阵雷达岛屿与生物目标扫描";
                }
                if (_leftPage == LeftMfdPage.Grid)
                {
                    return ExecuteFleetLightsToggle();
                }
                return ExecuteFleetEnginesReverse();
            }

            // ===== 右副屏（FIRE / BIO / GUNS）页面与快捷操控 =====
            if (ctrlId == "RightPageFire") { _rightPage = RightMfdPage.Fire; RedrawRightFireTexture(); return "右屏已切换至: 综合火控总览 (FIRE)"; }
            if (ctrlId == "RightPageBio") { _rightPage = RightMfdPage.BioList; RedrawRightFireTexture(); return "右屏已切换至: 500m 生物威胁表 (BIO)"; }
            if (ctrlId == "RightPageGuns") { _rightPage = RightMfdPage.GunBay; RedrawRightFireTexture(); return "右屏已切换至: 阳离子炮电源战备 (GUNS)"; }

            if (ctrlId == "RightActionA")
            {
                if (_rightPage == RightMfdPage.Fire)
                {
                    return HandleControlInteract("CannonSelect", shiftHeld);
                }
                if (_rightPage == RightMfdPage.BioList)
                {
                    _bioFilter = (BioThreatFilter)(((int)_bioFilter + 1) % 3);
                    RedrawRightFireTexture();
                    return "生物目标过滤已切换为: " + GetBioFilterCnName();
                }
                return ExecuteCannonPowerToggle(false);
            }

            if (ctrlId == "RightActionB")
            {
                if (_rightPage == RightMfdPage.Fire)
                {
                    return HandleControlInteract("TargetClear", shiftHeld);
                }
                if (_rightPage == RightMfdPage.BioList)
                {
                    return LockNearestHostileOrBio();
                }
                return ExecuteCannonPowerToggle(true);
            }

            return GetStatusLabel();
        }

        public string HandlePpiScreenClick(float nx, float nz, bool shiftHeld)
        {
            if (!IsDataLinkActive)
            {
                return "数据链离线：请先确保终端 (40W) 与相控阵雷达 (160W) 均在线运行";
            }

            float activeRange = GetEffectiveScopeRange();
            // 推动实体轨迹球朝点击方向转动
            _trackballTargetEuler += new Vector3(nz * 65f, 0f, -nx * 65f);

            // 1. 优先锁定点击点附近的生物光点
            List<RadarBioContact> bios = _linkedRadar.BioContacts;
            float bestDistSq = 0.018f;
            int bestIdx = -1;
            for (int i = 0; i < bios.Count; i++)
            {
                RadarBioContact b = bios[i];
                if (b.Distance > activeRange) continue;
                float rad = b.RelativeBearingDeg * Mathf.Deg2Rad;
                float bx = Mathf.Sin(rad) * (b.Distance / activeRange);
                float bz = Mathf.Cos(rad) * (b.Distance / activeRange);
                float dsq = (bx - nx) * (bx - nx) + (bz - nz) * (bz - nz);
                if (dsq < bestDistSq)
                {
                    bestDistSq = dsq;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                RadarBioContact hit = bios[bestIdx];
                _hasSelectedEntity = true;
                _selectedEntityIndex = hit.EntityObjectIndex;
                _selectedEntityName = hit.DisplayName;
                _hasMarkedWorldPos = false;
                SyncCannonTrackingTargets();
                SetFireShortStatus("LOCKED");
                RedrawMainScopeTexture();
                RedrawRightFireTexture();
                return string.Format("PPI 屏直点锁定生物: {0}（距离 {1:0}m，HP {2:0}/{3:0}）",
                    hit.DisplayName, hit.Distance, hit.CurrentHealth, hit.MaxHealth);
            }

            // 2. 否则标记为定点炮击坐标
            Vector3 worldPoint = _linkedRadar.RadarNormalizedToWorldPoint(nx, nz, activeRange);
            float flatDist = Vector2.Distance(
                new Vector2(_linkedRadar.transform.position.x, _linkedRadar.transform.position.z),
                new Vector2(worldPoint.x, worldPoint.z));
            _hasMarkedWorldPos = true;
            _markedWorldPos = worldPoint;
            _hasSelectedEntity = false;
            _markedCoordLabel = string.Format("坐标 {0:0}m (高{1:0.0}m)", flatDist, worldPoint.y);
            SyncCannonTrackingTargets();
            SetFireShortStatus("MARKED");
            RedrawMainScopeTexture();
            RedrawRightFireTexture();
            return "PPI 屏已标记定点炮击坐标: " + _markedCoordLabel;
        }

        private string SendRadarFrequency(int[] freq)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["f0"] = freq[0].ToString();
            args["f1"] = freq[1].ToString();
            args["f2"] = freq[2].ToString();
            args["f3"] = freq[3].ToString();
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_freq", args, out fb);
            RedrawLeftNavTexture();
            RedrawMainScopeTexture();
            return !string.IsNullOrEmpty(fb) ? fb : ("频率已调谐至 #" + _linkedRadar.GetFrequencyString());
        }

        private string CycleUnlockedStoryFrequency(bool reverse)
        {
            List<RecieverFrequency> unlocked = new List<RecieverFrequency>();
            if (RecieverFrequency.AllFrequencies != null && NoteBook.unlockedChunkPointType != null)
            {
                for (int i = 0; i < RecieverFrequency.AllFrequencies.Length; i++)
                {
                    RecieverFrequency rf = RecieverFrequency.AllFrequencies[i];
                    if (rf != null && rf.numbers != null && rf.numbers.Length >= 4
                        && NoteBook.unlockedChunkPointType.Contains(rf.chunkPointType))
                    {
                        unlocked.Add(rf);
                    }
                }
            }
            if (unlocked.Count == 0)
            {
                return "笔记本中暂无已解锁的剧情频段";
            }

            RecieverFrequency curMatch = _linkedRadar.GetCurrentMatchingVanillaFrequency();
            int curIdx = curMatch != null ? unlocked.IndexOf(curMatch) : -1;
            int nextIdx = curIdx < 0
                ? 0
                : (curIdx + (reverse ? unlocked.Count - 1 : 1)) % unlocked.Count;
            RecieverFrequency target = unlocked[nextIdx];
            SendRadarFrequency(target.numbers);
            return string.Format("已调谐至剧情频段: {0} (#{1}{2}{3}{4})",
                PhasedArrayRadarNode.GetIslandDisplayName(target.chunkPointType),
                target.numbers[0], target.numbers[1], target.numbers[2], target.numbers[3]);
        }

        private string SetRadarMode(RadarDisplayMode mode, string cnName)
        {
            if (_linkedRadar == null) return "未检测到相控阵雷达";
            _linkedRadar.DisplayMode = mode;
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["mode"] = ((int)mode).ToString();
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_mode", args, out fb);
            RedrawMainScopeTexture();
            return "雷达显示模式已切换为: " + cnName;
        }

        public string HandleLeftScreenClick(float normY, bool shiftHeld)
        {
            if (!IsRunning) return "终端离线，请先按左侧绿色电源键开机";
            // 点击左屏本体直接轮换三页（NAV -> GRID -> SHIP），方便快速巡检全舰状态
            int dir = shiftHeld ? 2 : 1;
            _leftPage = (LeftMfdPage)(((int)_leftPage + dir) % 3);
            RedrawLeftNavTexture();
            if (_leftPage == LeftMfdPage.Nav) return "左屏已切换至: 导航与频率 (NAV)";
            if (_leftPage == LeftMfdPage.Grid) return "左屏已切换至: 全船电网总控 (GRID)";
            return "左屏已切换至: 推进与工业产线 (SHIP)";
        }

        public string HandleRightScreenClick(float normY, bool shiftHeld)
        {
            if (!IsRunning) return "终端离线，请先按左侧绿色电源键开机";

            if (_rightPage == RightMfdPage.BioList)
            {
                if (!IsDataLinkActive) return "雷达数据链离线";
                List<RadarBioContact> filtered = GetFilteredBioContacts();
                if (filtered.Count == 0) return "当前过滤条件下 500m 内无生物目标";
                // 生物列表区域 normY 大致在 0.16 .. 0.84 之间，共最多 6 行
                int row = Mathf.FloorToInt(((normY - 0.16f) / 0.68f) * 6f);
                row = Mathf.Clamp(row, 0, filtered.Count - 1);
                return SelectBioContact(filtered[row], row + 1, filtered.Count);
            }

            if (_rightPage == RightMfdPage.GunBay)
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count == 0) return "木筏上尚未部署舰载阳离子炮";
                int row = Mathf.FloorToInt(((normY - 0.18f) / 0.64f) * 4f);
                row = Mathf.Clamp(row, 0, cannons.Count - 1);
                _selectedCannonIndex = row;
                SyncCannonTrackingTargets();
                if (shiftHeld)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(cannons[row], "toggle", null, out fb);
                    RedrawRightFireTexture();
                    return string.Format("阳离子炮 #{0}: {1}", row + 1, !string.IsNullOrEmpty(fb) ? fb : "电源已切换");
                }
                RedrawRightFireTexture();
                return string.Format("已选中阳离子炮 #{0} ({1}) | 按左下 GPW 或 Shift+E 开关该炮电源",
                    row + 1, cannons[row].GetCompactStatusText());
            }

            // FIRE 页：点下半区直接选择对应炮塔，点上半区轮换到 BIO 列表页
            if (normY >= 0.50f)
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count > 0)
                {
                    int row = Mathf.FloorToInt(((normY - 0.50f) / 0.36f) * 4f);
                    row = Mathf.Clamp(row, 0, cannons.Count - 1);
                    _selectedCannonIndex = row;
                    SyncCannonTrackingTargets();
                    RedrawRightFireTexture();
                    return string.Format("火控指定阳离子炮 #{0} ({1})", row + 1, cannons[row].GetCompactStatusText());
                }
            }
            _rightPage = RightMfdPage.BioList;
            RedrawRightFireTexture();
            return "右屏已切换至: 500m 生物威胁表 (BIO)";
        }

        private List<RadarBioContact> GetFilteredBioContacts()
        {
            List<RadarBioContact> result = new List<RadarBioContact>();
            if (_linkedRadar == null) return result;
            List<RadarBioContact> all = _linkedRadar.BioContacts;
            for (int i = 0; i < all.Count; i++)
            {
                RadarBioContact b = all[i];
                if (_bioFilter == BioThreatFilter.BossOnly && b.Category != RadarBioCategory.Boss) continue;
                if (_bioFilter == BioThreatFilter.HostileAndBoss && b.Category != RadarBioCategory.Boss && b.Category != RadarBioCategory.Hostile) continue;
                result.Add(b);
            }
            return result;
        }

        private string GetBioFilterCnName()
        {
            if (_bioFilter == BioThreatFilter.BossOnly) return "仅 Boss";
            if (_bioFilter == BioThreatFilter.HostileAndBoss) return "仅敌对与 Boss";
            return "全部生物";
        }

        private string GetBioFilterAscii()
        {
            if (_bioFilter == BioThreatFilter.BossOnly) return "BOSS";
            if (_bioFilter == BioThreatFilter.HostileAndBoss) return "HOST";
            return "ALL";
        }

        private string ExecuteFleetBreakerReset()
        {
            int resetCount = 0;
            List<DeckCableNode> cables = PowerGridManager.GetCableNodesSnapshot();
            for (int i = 0; i < cables.Count; i++)
            {
                if (cables[i] != null && cables[i].PowerState == CablePowerState.Tripped)
                {
                    string msg;
                    if (IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromCableNode(cables[i]), out msg))
                    {
                        resetCount++;
                    }
                }
            }
            List<PrototypeGeneratorAnimator> gens = PowerGridManager.GetGeneratorsSnapshot();
            for (int i = 0; i < gens.Count; i++)
            {
                if (gens[i] != null)
                {
                    PowerEndpoint ep = PowerEndpoint.FromGenerator(gens[i]);
                    PowerGridNetworkState st = PowerGridManager.GetNetworkState(ep);
                    if (st != null && st.IsTripped)
                    {
                        string msg;
                        if (IndustrialNetworkSync.RequestBreakerReset(ep, out msg))
                        {
                            resetCount++;
                        }
                    }
                }
            }
            List<BatteryBankNode> banks = PowerGridManager.GetBatteryBanksSnapshot();
            for (int i = 0; i < banks.Count; i++)
            {
                if (banks[i] != null)
                {
                    PowerEndpoint ep = PowerEndpoint.FromBatteryBank(banks[i]);
                    PowerGridNetworkState st = PowerGridManager.GetNetworkState(ep);
                    if (st != null && st.IsTripped)
                    {
                        string msg;
                        if (IndustrialNetworkSync.RequestBreakerReset(ep, out msg))
                        {
                            resetCount++;
                        }
                    }
                }
            }
            SetLeftShortStatus(resetCount > 0 ? "RESET OK" : "NO TRIP");
            RedrawLeftNavTexture();
            return resetCount > 0
                ? string.Format("舰桥远程合闸：已复位 {0} 处过载跳闸配电节点！", resetCount)
                : "全船配电节点状态正常，无跳闸节点。";
        }

        private string ExecuteFleetLightsToggle()
        {
            List<IndustrialLampNode> lamps = PowerGridManager.GetIndustrialLampsSnapshot();
            int placedCount = 0;
            bool anyOff = false;
            for (int i = 0; i < lamps.Count; i++)
            {
                if (lamps[i] == null || !lamps[i].IsPlaced) continue;
                placedCount++;
                if (!lamps[i].IsSwitchOn) anyOff = true;
            }
            if (placedCount == 0) return "木筏上尚未部署航海工业电灯";

            int toggled = 0;
            for (int i = 0; i < lamps.Count; i++)
            {
                IndustrialLampNode lamp = lamps[i];
                if (lamp == null || !lamp.IsPlaced) continue;
                if (anyOff && !lamp.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(lamp, "toggle", null, out fb);
                    toggled++;
                }
                else if (!anyOff && lamp.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(lamp, "toggle", null, out fb);
                    toggled++;
                }
            }
            SetLeftShortStatus(anyOff ? "LIGHTS ON" : "LIGHTS OFF");
            RedrawLeftNavTexture();
            return anyOff
                ? string.Format("舰桥照明总控：已点亮全船 {0} 盏工业电灯", toggled)
                : string.Format("舰桥照明总控：已关闭全船 {0} 盏工业电灯", toggled);
        }

        private string ExecuteFleetEnginesToggle()
        {
            List<ElectricEngineNode> engines = PowerGridManager.GetElectricEnginesSnapshot();
            int placedCount = 0;
            bool anyStopped = false;
            for (int i = 0; i < engines.Count; i++)
            {
                if (engines[i] == null || !engines[i].IsPlaced) continue;
                placedCount++;
                if (!engines[i].IsSwitchOn) anyStopped = true;
            }
            if (placedCount == 0) return "木筏上尚未部署重型电动推进引擎";

            int changed = 0;
            for (int i = 0; i < engines.Count; i++)
            {
                ElectricEngineNode eng = engines[i];
                if (eng == null || !eng.IsPlaced) continue;
                if (anyStopped && !eng.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(eng, "toggle", null, out fb);
                    changed++;
                }
                else if (!anyStopped && eng.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(eng, "toggle", null, out fb);
                    changed++;
                }
            }
            SetLeftShortStatus(anyStopped ? "ENG START" : "ENG STOP");
            RedrawLeftNavTexture();
            return anyStopped
                ? string.Format("舰桥推进总控：已远程启动 {0} 台重型电动推进引擎！", changed)
                : string.Format("舰桥推进总控：已远程停机 {0} 台重型电动推进引擎", changed);
        }

        private string ExecuteFleetEnginesReverse()
        {
            List<ElectricEngineNode> engines = PowerGridManager.GetElectricEnginesSnapshot();
            int placedCount = 0;
            int forwardCount = 0;
            for (int i = 0; i < engines.Count; i++)
            {
                if (engines[i] == null || !engines[i].IsPlaced) continue;
                placedCount++;
                if (engines[i].IsForward) forwardCount++;
            }
            if (placedCount == 0) return "木筏上尚未部署重型电动推进引擎";

            bool targetForward = (forwardCount == 0);
            int changed = 0;
            for (int i = 0; i < engines.Count; i++)
            {
                ElectricEngineNode eng = engines[i];
                if (eng == null || !eng.IsPlaced) continue;
                if (eng.IsForward != targetForward)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(eng, "reverse", null, out fb);
                    changed++;
                }
            }
            SetLeftShortStatus(targetForward ? "DIR: FWD" : "DIR: REV");
            RedrawLeftNavTexture();
            return targetForward
                ? string.Format("舰桥推进总控：全舰 {0} 台电推已切换至【前进 FWD】", changed)
                : string.Format("舰桥推进总控：全舰 {0} 台电推已切换至【倒船 REV】", changed);
        }

        private string ExecuteCannonPowerToggle(bool forceAll)
        {
            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0) return "木筏上尚未部署舰载阳离子炮";

            if (!forceAll && _selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count)
            {
                CationCannonNode c = cannons[_selectedCannonIndex];
                if (c == null) return "所选阳离子炮失效";
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(c, "toggle", null, out fb);
                SetFireShortStatus(c.IsSwitchOn ? "GUN ON" : "GUN OFF");
                RedrawRightFireTexture();
                return string.Format("远程控制阳离子炮 #{0}: {1}", _selectedCannonIndex + 1, !string.IsNullOrEmpty(fb) ? fb : "电源已切换");
            }

            bool anyOff = false;
            for (int i = 0; i < cannons.Count; i++)
            {
                if (cannons[i] != null && cannons[i].IsPlaced && !cannons[i].IsSwitchOn)
                {
                    anyOff = true;
                    break;
                }
            }

            int changed = 0;
            for (int i = 0; i < cannons.Count; i++)
            {
                CationCannonNode c = cannons[i];
                if (c == null || !c.IsPlaced) continue;
                if (anyOff && !c.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(c, "toggle", null, out fb);
                    changed++;
                }
                else if (!anyOff && c.IsSwitchOn)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(c, "toggle", null, out fb);
                    changed++;
                }
            }
            SetFireShortStatus(anyOff ? "ALL GUN ON" : "ALL GUN OFF");
            RedrawRightFireTexture();
            return anyOff
                ? string.Format("武器战备：已远程开启全舰 {0} 门阳离子炮进入充能状态！", changed)
                : string.Format("武器节能：已远程关闭全舰 {0} 门阳离子炮（释放电网负载）", changed);
        }

        private void SetLeftShortStatus(string text)
        {
            _leftShortStatus = text;
            _leftStatusTimer = 3.5f;
        }

        private string LockNearestHostileOrBio()
        {
            if (!IsDataLinkActive) return "数据链离线，无法扫描生物目标";
            List<RadarBioContact> bios = GetFilteredBioContacts();
            if (bios.Count == 0) return string.Format("500m 内未探测到符合【{0}】条件的存活生物", GetBioFilterCnName());

            int pick = 0;
            for (int i = 0; i < bios.Count; i++)
            {
                if (bios[i].Category == RadarBioCategory.Boss)
                {
                    pick = i;
                    break;
                }
            }
            if (bios[pick].Category != RadarBioCategory.Boss)
            {
                for (int i = 0; i < bios.Count; i++)
                {
                    if (bios[i].Category == RadarBioCategory.Hostile)
                    {
                        pick = i;
                        break;
                    }
                }
            }
            return SelectBioContact(bios[pick], pick + 1, bios.Count);
        }

        private string CycleBioTarget(int delta)
        {
            if (!IsDataLinkActive) return "数据链离线，无法切换目标";
            List<RadarBioContact> bios = GetFilteredBioContacts();
            if (bios.Count == 0)
            {
                _hasSelectedEntity = false;
                return string.Format("500m 内未探测到符合【{0}】条件的存活生物", GetBioFilterCnName());
            }

            int curIdx = -1;
            if (_hasSelectedEntity)
            {
                for (int i = 0; i < bios.Count; i++)
                {
                    if (bios[i].EntityObjectIndex == _selectedEntityIndex)
                    {
                        curIdx = i;
                        break;
                    }
                }
            }

            int nextIdx = curIdx < 0
                ? (delta >= 0 ? 0 : bios.Count - 1)
                : (curIdx + delta + bios.Count) % bios.Count;

            return SelectBioContact(bios[nextIdx], nextIdx + 1, bios.Count);
        }

        private string SelectBioContact(RadarBioContact bio, int oneBasedIdx, int total)
        {
            _hasSelectedEntity = true;
            _selectedEntityIndex = bio.EntityObjectIndex;
            _selectedEntityName = bio.DisplayName;
            _hasMarkedWorldPos = false;
            _trackballTargetEuler += new Vector3(38f, 0f, -45f);
            SyncCannonTrackingTargets();
            SetFireShortStatus("LOCKED");
            RedrawMainScopeTexture();
            RedrawRightFireTexture();
            return string.Format("火控锁定 [{0}/{1}]: {2}（{3:0}m | 方位 {4:0}° | HP {5:0}/{6:0}）",
                oneBasedIdx, total, bio.DisplayName, bio.Distance, bio.RelativeBearingDeg, bio.CurrentHealth, bio.MaxHealth);
        }

        private void SyncCannonTrackingTargets()
        {
            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0)
            {
                return;
            }

            bool hasSpecificCannon = _selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count;
            bool hasTarget = _hasSelectedEntity || _hasMarkedWorldPos;

            for (int i = 0; i < cannons.Count; i++)
            {
                CationCannonNode c = cannons[i];
                if (c == null || !c.IsPlaced) continue;

                bool shouldTrack = hasTarget && (!hasSpecificCannon || i == _selectedCannonIndex);
                if (!shouldTrack)
                {
                    c.RequestClearTrack();
                }
                else if (_hasSelectedEntity)
                {
                    c.RequestTrackEntity(_selectedEntityIndex, _selectedEntityName);
                }
                else if (_hasMarkedWorldPos)
                {
                    c.RequestTrackWorldPosition(_markedWorldPos, _markedCoordLabel);
                }
            }
        }

        private string ExecuteFireCommand(bool salvoAll)
        {
            if (!_weaponsArmed)
            {
                SetFireShortStatus("SAFE LOCK");
                RedrawRightFireTexture();
                return "开火被保险拦截！请先按左侧【红色武器保险护罩】掀开保险！";
            }
            if (!IsDataLinkActive)
            {
                SetFireShortStatus("NO LINK");
                RedrawRightFireTexture();
                return "火控离线：终端 (40W) 与相控阵雷达 (160W) 均需在线运行！";
            }
            if (!_hasSelectedEntity && !_hasMarkedWorldPos)
            {
                SetFireShortStatus("NO TARGET");
                RedrawRightFireTexture();
                return "开火取消：请先按目标切换键、轨迹球或直点主 PPI 屏锁定目标！";
            }

            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0)
            {
                SetFireShortStatus("NO GUNS");
                RedrawRightFireTexture();
                return "木筏上尚未部署舰载阳离子炮！";
            }

            int fired = 0;
            string lastFb = string.Empty;

            if (!salvoAll && _selectedCannonIndex >= 0 && _selectedCannonIndex < cannons.Count)
            {
                CationCannonNode chosen = cannons[_selectedCannonIndex];
                if (chosen != null)
                {
                    bool ok = FireOneCannon(chosen, out lastFb);
                    if (ok) fired = 1;
                }
            }
            else
            {
                for (int i = 0; i < cannons.Count; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c == null || !c.IsReadyToFire) continue;
                    string fb;
                    if (FireOneCannon(c, out fb))
                    {
                        fired++;
                        lastFb = fb;
                        if (!salvoAll) break;
                    }
                    else
                    {
                        lastFb = fb;
                    }
                }
            }

            if (fired > 0)
            {
                SetFireShortStatus(salvoAll ? "SALVO!" : "FIRE!");
                RedrawRightFireTexture();
                return string.Format("已下达打击指令：{0} 门舰载阳离子炮进入发射序列！（{1}）", fired, lastFb);
            }

            SetFireShortStatus("CHARGING");
            RedrawRightFireTexture();
            return string.IsNullOrEmpty(lastFb) ? "当前没有充能就绪的阳离子炮（请检查供电与电容）" : lastFb;
        }

        private bool FireOneCannon(CationCannonNode cannon, out string fb)
        {
            if (_hasSelectedEntity)
            {
                return cannon.RequestFireAtEntity(_selectedEntityIndex, _selectedEntityName, out fb);
            }
            return cannon.RequestFireAtWorldPosition(_markedWorldPos, _markedCoordLabel, out fb);
        }

        private void SetFireShortStatus(string text)
        {
            _fireShortStatus = text;
            _fireStatusTimer = 3.5f;
        }

        private void TriggerControlPressAnim(string ctrlId)
        {
            if (_controlRigs == null) return;
            ControlRigRuntime rig;
            if (_controlRigs.TryGetValue(ctrlId, out rig))
            {
                rig.PressAnim = 1.0f;
            }
        }

        private static float NextInCycle(float[] table, float current, bool reverse)
        {
            int best = 0;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < table.Length; i++)
            {
                float d = Mathf.Abs(table[i] - current);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    best = i;
                }
            }
            return table[(best + (reverse ? table.Length - 1 : 1)) % table.Length];
        }

        private float GetEffectiveScopeRange()
        {
            if (_linkedRadar == null) return 500f;
            if (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain) return _linkedRadar.TerrainScanRadius;
            if (_linkedRadar.DisplayMode == RadarDisplayMode.BioTrack) return Mathf.Min(_linkedRadar.DisplayRange, PhasedArrayRadarNode.BioScanRadius);
            return _linkedRadar.DisplayRange;
        }

        private string GetTargetSummaryShort()
        {
            if (_hasSelectedEntity) return "生物: " + _selectedEntityName;
            if (_hasMarkedWorldPos) return _markedCoordLabel;
            return "未锁定目标";
        }

        private static string GetModeCnName(RadarDisplayMode m)
        {
            switch (m)
            {
                case RadarDisplayMode.IslandNav: return "岛屿导航";
                case RadarDisplayMode.BioTrack: return "生物追踪";
                case RadarDisplayMode.Terrain: return "地形测绘";
                default: return "综合战术";
            }
        }

        private static string GetModeShortAscii(RadarDisplayMode m)
        {
            switch (m)
            {
                case RadarDisplayMode.IslandNav: return "ISL";
                case RadarDisplayMode.BioTrack: return "BIO";
                case RadarDisplayMode.Terrain: return "TER";
                default: return "ALL";
            }
        }

    }
}
