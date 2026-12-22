using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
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
                        return LocalizationStore.Format(
                            "ctrl.prompt.term_power_tripped",
                            "[终端主电源键] ⚡ 电网过载跳闸 | 按 E {0}终端（请至发电机/电缆合闸）",
                            _switchOn ? LocalizationStore.Get("ctrl.common.close", "关闭") : LocalizationStore.Get("ctrl.common.open", "开启"));
                    }
                    return _switchOn
                        ? LocalizationStore.Format(
                            "ctrl.prompt.term_power_on",
                            "[终端主电源键] 状态: {0} | 按 E 关闭终端",
                            _isPowered
                                ? LocalizationStore.Get("ctrl.common.online_40w", "在线 40W")
                                : LocalizationStore.Get("ctrl.common.no_power_40w", "缺电(需40W)"))
                        : LocalizationStore.Get("ctrl.prompt.term_power_off", "[终端主电源键] 状态: 已关机 | 按 E 开启终端");

                case "FreqDial_0":
                case "FreqDial_1":
                case "FreqDial_2":
                case "FreqDial_3":
                {
                    int idx = ctrlId[ctrlId.Length - 1] - '0';
                    if (_linkedRadar == null)
                    {
                        return LocalizationStore.Format("ctrl.prompt.freq_dial_no_radar", "[频率旋钮 #{0}] 未检测到相控阵雷达", idx + 1);
                    }
                    int[] f = _linkedRadar.GetFrequencyCopy();
                    return LocalizationStore.Format(
                        "ctrl.prompt.freq_dial",
                        "[频率旋钮 #{0}] 当前位: {1} (总频 #{2}) | 按 E +1 / Shift+E -1",
                        idx + 1, f[idx], _linkedRadar.GetFrequencyString());
                }

                case "FreqPreset":
                {
                    if (_linkedRadar == null)
                    {
                        return LocalizationStore.Get("ctrl.prompt.freq_preset_no_radar", "[剧情频段快捷调谐键] 未检测到相控阵雷达");
                    }
                    ChunkPointType matched;
                    string cur = _linkedRadar.IsCurrentFrequencyUnlockedAndValid(out matched)
                        ? LocalizationStore.Format("ctrl.prompt.freq_preset_locked", "已锁定 {0}", PhasedArrayRadarNode.GetIslandDisplayName(matched))
                        : LocalizationStore.Format("ctrl.prompt.freq_preset_cur", "当前 #{0}", _linkedRadar.GetFrequencyString());
                    return LocalizationStore.Format("ctrl.prompt.freq_preset", "[剧情频段快捷调谐键] {0} | 按 E 切换下一已解锁剧情频率", cur);
                }

                case "ModeCombined":
                    return BuildModePrompt(GetModeCnName(RadarDisplayMode.Combined), RadarDisplayMode.Combined);
                case "ModeIsland":
                    return BuildModePrompt(GetModeCnName(RadarDisplayMode.IslandNav), RadarDisplayMode.IslandNav);
                case "ModeBio":
                    return BuildModePrompt(GetModeCnName(RadarDisplayMode.BioTrack), RadarDisplayMode.BioTrack);
                case "ModeTerrain":
                    return BuildModePrompt(GetModeCnName(RadarDisplayMode.Terrain), RadarDisplayMode.Terrain);

                case "RangeCycle":
                    return LocalizationStore.Format("ctrl.prompt.range_cycle", "[MFD 量程键] 当前量程: {0:0}m | 按 E 切换量程", GetEffectiveScopeRange());

                case "RescanTerrain":
                    return LocalizationStore.Get("ctrl.prompt.rescan_terrain", "[MFD 地形重扫键] 按 E 清空并重新扫描周边地形高程");

                case "NextRadar":
                {
                    List<PhasedArrayRadarNode> list = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                    int idx = _linkedRadar != null ? list.IndexOf(_linkedRadar) : -1;
                    return LocalizationStore.Format(
                        "ctrl.prompt.next_radar",
                        "[MFD 雷达切换键] 当前链入: #{0}/{1} | 按 E 切换至下一座相控阵雷达",
                        idx >= 0 ? (idx + 1) : 0, list.Count);
                }

                case "RemoteRadarPower":
                {
                    if (_linkedRadar == null)
                    {
                        return LocalizationStore.Get("ctrl.prompt.remote_pwr_no_radar", "[MFD 远程雷达电源键] 未检测到相控阵雷达");
                    }
                    if (_linkedRadar.IsGridTripped)
                    {
                        return LocalizationStore.Format(
                            "ctrl.prompt.remote_pwr_tripped",
                            "[MFD 远程雷达电源键] ⚡ 雷达电网跳闸 | 按 E 远程{0}（请至发电机/电缆合闸）",
                            _linkedRadar.IsSwitchOn
                                ? LocalizationStore.Get("ctrl.common.power_off", "关机")
                                : LocalizationStore.Get("ctrl.common.power_on", "开机"));
                    }
                    string st = !_linkedRadar.IsSwitchOn
                        ? LocalizationStore.Get("ctrl.prompt.remote_pwr_off", "已关机")
                        : (_linkedRadar.IsPowered
                            ? LocalizationStore.Get("ctrl.prompt.remote_pwr_online", "在线 160W")
                            : LocalizationStore.Get("ctrl.prompt.remote_pwr_nopwr", "缺电(160W)"));
                    return LocalizationStore.Format(
                        "ctrl.prompt.remote_pwr",
                        "[MFD 远程雷达电源键] 雷达状态: {0} | 按 E 远程{1}",
                        st,
                        _linkedRadar.IsSwitchOn
                            ? LocalizationStore.Get("ctrl.common.power_off", "关机")
                            : LocalizationStore.Get("ctrl.common.power_on", "开机"));
                }

                case "Trackball":
                    return LocalizationStore.Format("ctrl.prompt.trackball", "[军用轨迹球] {0} | 按 E 锁定最近敌对/生物目标", GetTargetSummaryShort());

                case "TargetPrev":
                    return LocalizationStore.Format("ctrl.prompt.target_prev", "[上一生物目标键] {0} | 按 E 切换上一目标", GetTargetSummaryShort());

                case "TargetClear":
                    return LocalizationStore.Format("ctrl.prompt.target_clear", "[清除锁定键] {0} | 按 E 清除当前火控锁定", GetTargetSummaryShort());

                case "TargetNext":
                    return LocalizationStore.Format("ctrl.prompt.target_next", "[下一生物目标键] {0} | 按 E 切换下一目标", GetTargetSummaryShort());

                case "ArmGuard":
                    return _weaponsArmed
                        ? LocalizationStore.Get("ctrl.prompt.arm_guard_armed", "[红色武器保险护罩] 已掀开 (火控解除保险！) | 按 E 盖下护罩上锁")
                        : LocalizationStore.Get("ctrl.prompt.arm_guard_safe", "[红色武器保险护罩] 已锁定 (安全) | 按 E 掀开护罩解除阳离子炮发射保险");

                case "CannonSelect":
                {
                    List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                    string sel = (_selectedCannonIndex < 0 || _selectedCannonIndex >= cannons.Count)
                        ? LocalizationStore.Get("ctrl.prompt.cannon_sel_auto", "自动分配就绪炮塔")
                        : LocalizationStore.Format("ctrl.prompt.cannon_sel_one", "指定阳离子炮 #{0} ({1})", _selectedCannonIndex + 1, cannons[_selectedCannonIndex].GetCompactStatusText());
                    return LocalizationStore.Format("ctrl.prompt.cannon_sel", "[炮塔选择键] 当前: {0} (共 {1} 门) | 按 E 轮换", sel, cannons.Count);
                }

                case "FireSingle":
                    return _weaponsArmed
                        ? LocalizationStore.Format("ctrl.prompt.fire_single_armed", "[单炮发射键] 目标: {0} | 按 E 下达单炮阳离子打击！", GetTargetSummaryShort())
                        : LocalizationStore.Get("ctrl.prompt.fire_single_safe", "[单炮发射键] 武器保险未解除！请先按左侧红色武器保险护罩掀开保险");

                case "FireSalvo":
                    return _weaponsArmed
                        ? LocalizationStore.Format("ctrl.prompt.fire_salvo_armed", "[全舰齐射键] 目标: {0} | 按 E 全舰阳离子炮齐射！", GetTargetSummaryShort())
                        : LocalizationStore.Get("ctrl.prompt.fire_salvo_safe", "[全舰齐射键] 武器保险未解除！请先按左侧红色武器保险护罩掀开保险");

                case "PpiScreen":
                    if (!IsDataLinkActive)
                    {
                        return LocalizationStore.Get("ctrl.prompt.ppi_offline", "[主 PPI 战术雷达屏] 数据链离线（请确保终端 40W 与雷达 160W 均已通电开机）");
                    }
                    return LocalizationStore.Format(
                        "ctrl.prompt.ppi_online",
                        "[主 PPI 战术雷达屏] {0} {1:0}m | 按 E 锁定准星处生物或标记轰炸坐标",
                        GetModeCnName(_linkedRadar.DisplayMode), GetEffectiveScopeRange());

                case "LeftPageNav":
                    return LocalizationStore.Format("ctrl.prompt.left_page_nav", "[左屏页键: 导航与频率] {0}",
                        _leftPage == LeftMfdPage.Nav
                            ? LocalizationStore.Get("ctrl.common.current_page", "当前页")
                            : LocalizationStore.Get("ctrl.prompt.left_page_nav_hint", "按 E 切换至此页"));
                case "LeftPageGrid":
                    return LocalizationStore.Format("ctrl.prompt.left_page_grid", "[左屏页键: 全船电网监控] {0}",
                        _leftPage == LeftMfdPage.Grid
                            ? LocalizationStore.Get("ctrl.common.current_page", "当前页")
                            : LocalizationStore.Get("ctrl.prompt.left_page_grid_hint", "按 E 查看全船发电/储能/跳闸并远程合闸与控灯"));
                case "LeftPageShip":
                    return LocalizationStore.Format("ctrl.prompt.left_page_ship", "[左屏页键: 推进与工业产线] {0}",
                        _leftPage == LeftMfdPage.Ship
                            ? LocalizationStore.Get("ctrl.common.current_page", "当前页")
                            : LocalizationStore.Get("ctrl.prompt.left_page_ship_hint", "按 E 远程启停/换向全船电推并查看工业产线"));

                case "LeftActionA":
                    if (_leftPage == LeftMfdPage.Nav) return LocalizationStore.Get("ctrl.prompt.left_act_a_nav", "[左屏功能键 A: 剧情调频] 按 E 切换下一已解锁剧情频率");
                    if (_leftPage == LeftMfdPage.Grid) return LocalizationStore.Get("ctrl.prompt.left_act_a_grid", "[左屏功能键 A: 全船合闸复位] 按 E 一键复位全木筏所有跳闸电网");
                    return LocalizationStore.Get("ctrl.prompt.left_act_a_ship", "[左屏功能键 A: 全舰电推启停] 按 E 远程统一启动/停止所有重型电动推进引擎");

                case "LeftActionB":
                    if (_leftPage == LeftMfdPage.Nav) return LocalizationStore.Get("ctrl.prompt.left_act_b_nav", "[左屏功能键 B: 立即重扫] 按 E 强制刷新雷达岛屿与生物扫描");
                    if (_leftPage == LeftMfdPage.Grid) return LocalizationStore.Get("ctrl.prompt.left_act_b_grid", "[左屏功能键 B: 全船照明总控] 按 E 一键统一开关全木筏工业电灯");
                    return LocalizationStore.Get("ctrl.prompt.left_act_b_ship", "[左屏功能键 B: 全舰电推换向] 按 E 远程切换全船重型电推前进/倒船");

                case "LeftScreen":
                    if (_leftPage == LeftMfdPage.Nav) return LocalizationStore.Get("ctrl.prompt.left_scr_nav", "[左副屏: 导航与频率] 按 E 切至下一页 (全船电网监控)");
                    if (_leftPage == LeftMfdPage.Grid) return LocalizationStore.Get("ctrl.prompt.left_scr_grid", "[左副屏: 全船电网总控] 按 E 切至下一页 (推进与工业产线)");
                    return LocalizationStore.Get("ctrl.prompt.left_scr_ship", "[左副屏: 推进与工业产线] 按 E 切回导航页");

                case "RightPageFire":
                    return LocalizationStore.Format("ctrl.prompt.right_page_fire", "[右屏页键: 综合火控] {0}",
                        _rightPage == RightMfdPage.Fire
                            ? LocalizationStore.Get("ctrl.common.current_page", "当前页")
                            : LocalizationStore.Get("ctrl.prompt.right_page_fire_hint", "按 E 切换至阳离子炮综合火控页"));
                case "RightPageBio":
                    return LocalizationStore.Format("ctrl.prompt.right_page_bio", "[右屏页键: 生物威胁表] {0}",
                        _rightPage == RightMfdPage.BioList
                            ? LocalizationStore.Get("ctrl.common.current_page", "当前页")
                            : LocalizationStore.Get("ctrl.prompt.right_page_bio_hint", "按 E 查看 500m 分类生物威胁列表并直点锁定"));
                case "RightPageGuns":
                    return LocalizationStore.Format("ctrl.prompt.right_page_guns", "[右屏页键: 炮塔战备电源] {0}",
                        _rightPage == RightMfdPage.GunBay
                            ? LocalizationStore.Get("ctrl.common.current_page", "当前页")
                            : LocalizationStore.Get("ctrl.prompt.right_page_guns_hint", "按 E 逐门监控并远程开关阳离子炮电源"));

                case "RightActionA":
                    if (_rightPage == RightMfdPage.Fire) return LocalizationStore.Get("ctrl.prompt.right_act_a_fire", "[右屏功能键 A: 炮塔选择] 按 E 轮换自动分配 / 指定单门阳离子炮");
                    if (_rightPage == RightMfdPage.BioList)
                    {
                        return LocalizationStore.Format("ctrl.prompt.right_act_a_bio", "[右屏功能键 A: 生物威胁过滤] 当前: {0} | 按 E 切换 (全部/敌对+Boss/仅Boss)", GetBioFilterCnName());
                    }
                    return LocalizationStore.Get("ctrl.prompt.right_act_a_guns", "[右屏功能键 A: 选中炮塔电源] 按 E 远程开关当前选中阳离子炮电源（自动模式时开关全舰）");

                case "RightActionB":
                    if (_rightPage == RightMfdPage.Fire) return LocalizationStore.Get("ctrl.prompt.right_act_b_fire", "[右屏功能键 B: 清除锁定] 按 E 清除当前生物锁定或轰炸坐标");
                    if (_rightPage == RightMfdPage.BioList) return LocalizationStore.Get("ctrl.prompt.right_act_b_bio", "[右屏功能键 B: 锁定最高威胁] 按 E 按当前过滤一键锁定最高威胁生物");
                    return LocalizationStore.Get("ctrl.prompt.right_act_b_guns", "[右屏功能键 B: 全舰炮塔战备] 按 E 一键开启/关闭全舰所有阳离子炮（省电/备战）");

                case "RightScreen":
                    if (_rightPage == RightMfdPage.BioList) return LocalizationStore.Get("ctrl.prompt.right_scr_bio", "[右副屏: 500m 生物威胁表] 直接瞄准屏幕某一行生物按 E 立即锁定！");
                    if (_rightPage == RightMfdPage.GunBay) return LocalizationStore.Get("ctrl.prompt.right_scr_guns", "[右副屏: 阳离子炮电源舱] 对准某门炮按 E 选中 / Shift+E 远程开关该炮电源");
                    return LocalizationStore.Get("ctrl.prompt.right_scr_fire", "[右副屏: 综合火控] 对准某门炮按 E 选中该炮 / 点顶部切至生物列表");

                default:
                    return GetStatusLabel();
            }
        }

        private string BuildModePrompt(string modeCn, RadarDisplayMode mode)
        {
            if (_linkedRadar == null)
            {
                return LocalizationStore.Format("ctrl.prompt.mode_no_radar", "[MFD 模式键: {0}] 未检测到雷达", modeCn);
            }
            bool active = _linkedRadar.DisplayMode == mode;
            return active
                ? LocalizationStore.Format("ctrl.prompt.mode_active", "[MFD 模式键: {0}] 当前已激活", modeCn)
                : LocalizationStore.Format("ctrl.prompt.mode_switch", "[MFD 模式键: {0}] 按 E 切换至此模式", modeCn);
        }

        public string HandleControlInteract(string ctrlId, bool shiftHeld)
        {
            TriggerControlPressAnim(ctrlId);
            EnsureLinkedRadar();

            if (ctrlId == "TermPower")
            {
                PlayControlAudio(ctrlId, true);
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
                RedrawAllScreensNow();
                return !string.IsNullOrEmpty(fb)
                    ? fb
                    : (_switchOn
                        ? LocalizationStore.Get("ctrl.fb.term_on", "相控阵雷达终端已开机")
                        : LocalizationStore.Get("ctrl.fb.term_off", "相控阵雷达终端已关机"));
            }

            if (!IsRunning)
            {
                PlayControlAudio(ctrlId, false);
                return _isGridTripped
                    ? LocalizationStore.Get("ctrl.fb.term_tripped", "终端电网过载跳闸：请前往发电机、储电模块或甲板电缆处合闸复位")
                    : (!_switchOn
                        ? LocalizationStore.Get("ctrl.fb.term_off_hint", "终端已关机：请先按左侧绿色电源键开机")
                        : LocalizationStore.Get("ctrl.fb.term_nopwr", "终端供电不足（需 40W）"));
            }

            if (ctrlId == "ArmGuard")
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle_arm", null, out fb);
                RedrawRightFireTexture();
                return fb;
            }

            if (ctrlId == "FireSingle" || ctrlId == "FireSalvo")
            {
                bool canFire = _weaponsArmed && IsDataLinkActive && (_hasSelectedEntity || _hasMarkedWorldPos);
                PlayControlAudio(ctrlId, canFire);
                Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                args["salvo"] = ctrlId == "FireSalvo" ? "1" : "0";
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "fire", args, out fb);
                RedrawRightFireTexture();
                return fb;
            }

            if (ctrlId == "RightActionA" && _rightPage == RightMfdPage.Fire)
            {
                return HandleControlInteract("CannonSelect", shiftHeld);
            }
            if (ctrlId == "RightActionB" && _rightPage == RightMfdPage.Fire)
            {
                return HandleControlInteract("TargetClear", shiftHeld);
            }

            PlayControlAudio(ctrlId, true);

            if (ctrlId == "NextRadar")
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "next_radar", null, out fb);
                RedrawAllScreensNow();
                return fb;
            }

            if (ctrlId == "RemoteRadarPower")
            {
                if (_linkedRadar == null) return LocalizationStore.Get("ctrl.common.no_radar", "未检测到相控阵雷达");
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "toggle", null, out fb);
                RedrawAllScreensNow();
                return !string.IsNullOrEmpty(fb)
                    ? fb
                    : LocalizationStore.Get("ctrl.fb.remote_radar_toggled", "已切换远程雷达电源");
            }

            if (ctrlId.StartsWith("FreqDial_"))
            {
                if (_linkedRadar == null) return LocalizationStore.Get("ctrl.common.no_radar", "未检测到相控阵雷达");
                int digitIdx = ctrlId[ctrlId.Length - 1] - '0';
                int[] freq = _linkedRadar.GetFrequencyCopy();
                freq[digitIdx] = (freq[digitIdx] + (shiftHeld ? 9 : 1)) % 10;
                return SendRadarFrequency(freq);
            }

            if (ctrlId == "FreqPreset")
            {
                if (_linkedRadar == null) return LocalizationStore.Get("ctrl.common.no_radar", "未检测到相控阵雷达");
                return CycleUnlockedStoryFrequency(shiftHeld);
            }

            if (ctrlId == "ModeCombined") return SetRadarMode(RadarDisplayMode.Combined, GetModeCnName(RadarDisplayMode.Combined));
            if (ctrlId == "ModeIsland") return SetRadarMode(RadarDisplayMode.IslandNav, GetModeCnName(RadarDisplayMode.IslandNav));
            if (ctrlId == "ModeBio") return SetRadarMode(RadarDisplayMode.BioTrack, GetModeCnName(RadarDisplayMode.BioTrack));
            if (ctrlId == "ModeTerrain") return SetRadarMode(RadarDisplayMode.Terrain, GetModeCnName(RadarDisplayMode.Terrain));

            if (ctrlId == "RangeCycle")
            {
                if (_linkedRadar == null) return LocalizationStore.Get("ctrl.common.no_radar", "未检测到相控阵雷达");
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain)
                {
                    float next = NextInCycle(TerrainRanges, _linkedRadar.TerrainScanRadius, shiftHeld);
                    Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                    args["trng"] = next.ToString("F1", CultureInfo.InvariantCulture);
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_terrain_range", args, out fb);
                    RedrawMainScopeTexture();
                    return LocalizationStore.Format("ctrl.fb.terrain_range", "地形测绘量程已切换至 {0:0}m", next);
                }
                else
                {
                    float next = NextInCycle(StandardRanges, _linkedRadar.DisplayRange, shiftHeld);
                    Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                    args["rng"] = next.ToString("F1", CultureInfo.InvariantCulture);
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_range", args, out fb);
                    RedrawMainScopeTexture();
                    return LocalizationStore.Format("ctrl.fb.radar_range", "雷达扫描量程已切换至 {0:0}m", next);
                }
            }

            if (ctrlId == "RescanTerrain")
            {
                if (_linkedRadar == null) return LocalizationStore.Get("ctrl.common.no_radar", "未检测到相控阵雷达");
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "rescan_terrain", null, out fb);
                RedrawMainScopeTexture();
                return LocalizationStore.Get("ctrl.fb.terrain_rescan", "已启动周边地形高程重新测绘");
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
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "clear_target", null, out fb);
                RedrawMainScopeTexture();
                RedrawRightFireTexture();
                return !string.IsNullOrEmpty(fb)
                    ? fb
                    : LocalizationStore.Get("ctrl.fb.lock_cleared", "已清除当前火控锁定与标记坐标");
            }

            if (ctrlId == "CannonSelect")
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "cycle_cannon", null, out fb);
                RedrawRightFireTexture();
                return fb;
            }

            // ===== 左副屏（导航 / 电网 / 舰船）页面与快捷操控 =====
            if (ctrlId == "LeftPageNav")
            {
                return RequestSetLeftPage(LeftMfdPage.Nav);
            }
            if (ctrlId == "LeftPageGrid")
            {
                return RequestSetLeftPage(LeftMfdPage.Grid);
            }
            if (ctrlId == "LeftPageShip")
            {
                return RequestSetLeftPage(LeftMfdPage.Ship);
            }

            if (ctrlId == "LeftActionA")
            {
                if (_leftPage == LeftMfdPage.Nav)
                {
                    if (_linkedRadar == null) return LocalizationStore.Get("ctrl.common.no_radar", "未检测到相控阵雷达");
                    return CycleUnlockedStoryFrequency(shiftHeld);
                }
                if (_leftPage == LeftMfdPage.Grid)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "fleet_breaker_reset", null, out fb);
                    RedrawLeftNavTexture();
                    return fb;
                }
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "fleet_engines_toggle", null, out fb);
                    RedrawLeftNavTexture();
                    return fb;
                }
            }

            if (ctrlId == "LeftActionB")
            {
                if (_leftPage == LeftMfdPage.Nav)
                {
                    if (_linkedRadar == null || !_linkedRadar.IsRunning)
                    {
                        return LocalizationStore.Get("ctrl.fb.radar_offline_scan", "相控阵雷达离线，无法扫描");
                    }
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "radar_rescan", null, out fb);
                    RedrawAllScreensNow();
                    return !string.IsNullOrEmpty(fb)
                        ? fb
                        : LocalizationStore.Get("ctrl.fb.radar_rescanned", "已强制刷新相控阵雷达岛屿与生物目标扫描");
                }
                if (_leftPage == LeftMfdPage.Grid)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "fleet_lights_toggle", null, out fb);
                    RedrawLeftNavTexture();
                    return fb;
                }
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "fleet_engines_reverse", null, out fb);
                    RedrawLeftNavTexture();
                    return fb;
                }
            }

            // ===== 右副屏（火控 / 生物 / 炮塔）页面与快捷操控 =====
            if (ctrlId == "RightPageFire")
            {
                return RequestSetRightPage(RightMfdPage.Fire);
            }
            if (ctrlId == "RightPageBio")
            {
                return RequestSetRightPage(RightMfdPage.BioList);
            }
            if (ctrlId == "RightPageGuns")
            {
                return RequestSetRightPage(RightMfdPage.GunBay);
            }

            if (ctrlId == "RightActionA")
            {
                if (_rightPage == RightMfdPage.Fire)
                {
                    return HandleControlInteract("CannonSelect", shiftHeld);
                }
                if (_rightPage == RightMfdPage.BioList)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "cycle_bio_filter", null, out fb);
                    RedrawRightFireTexture();
                    return fb;
                }
                return RequestCannonPowerToggle(false);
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
                return RequestCannonPowerToggle(true);
            }

            return GetStatusLabel();
        }

        private string RequestSetLeftPage(LeftMfdPage page)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["page"] = StateCodec.FormatInt((int)page);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "set_left_page", args, out fb);
            RedrawLeftNavTexture();
            return !string.IsNullOrEmpty(fb) ? fb : GetLeftPageFeedback(page);
        }

        private string RequestSetRightPage(RightMfdPage page)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["page"] = StateCodec.FormatInt((int)page);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "set_right_page", args, out fb);
            RedrawRightFireTexture();
            return !string.IsNullOrEmpty(fb) ? fb : GetRightPageFeedback(page);
        }

        private string RequestCannonPowerToggle(bool forceAll)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["all"] = forceAll ? "1" : "0";
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "cannon_power_toggle", args, out fb);
            RedrawRightFireTexture();
            return fb;
        }

        private void RequestSelectEntityTarget(uint entityObjectIndex, string displayName, float tbx, float tbz)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["eid"] = StateCodec.FormatUInt(entityObjectIndex);
            args["name"] = displayName ?? string.Empty;
            args["tbx"] = tbx.ToString("F1", CultureInfo.InvariantCulture);
            args["tbz"] = tbz.ToString("F1", CultureInfo.InvariantCulture);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "select_entity", args, out fb);
            RedrawMainScopeTexture();
            RedrawRightFireTexture();
        }

        private void RequestSelectWorldPosTarget(Vector3 worldPos, float tbx, float tbz)
        {
            Vector3 raftLocal = RaftGameFacade.WorldToRaftLocal(worldPos);
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["lx"] = raftLocal.x.ToString("F2", CultureInfo.InvariantCulture);
            args["ly"] = raftLocal.y.ToString("F2", CultureInfo.InvariantCulture);
            args["lz"] = raftLocal.z.ToString("F2", CultureInfo.InvariantCulture);
            args["tbx"] = tbx.ToString("F1", CultureInfo.InvariantCulture);
            args["tbz"] = tbz.ToString("F1", CultureInfo.InvariantCulture);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "select_pos", args, out fb);
            RedrawMainScopeTexture();
            RedrawRightFireTexture();
        }

        private string RequestSelectCannonRow(List<CationCannonNode> cannons, int row, bool togglePower)
        {
            uint cobj = (row >= 0 && row < cannons.Count && cannons[row] != null)
                ? MachineStateRegistry.GetBlockObjectIndex(cannons[row].transform)
                : 0u;
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["idx"] = StateCodec.FormatInt(row);
            args["cobj"] = StateCodec.FormatUInt(cobj);
            if (togglePower)
            {
                args["toggle"] = "1";
            }
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "select_cannon", args, out fb);
            RedrawRightFireTexture();
            return fb;
        }

        public string HandlePpiScreenClick(float nx, float nz, bool shiftHeld)
        {
            if (!IsDataLinkActive)
            {
                PlayControlAudio("PpiScreen", false);
                return LocalizationStore.Get("ctrl.fb.datalink_offline", "数据链离线：请先确保终端 (40W) 与相控阵雷达 (160W) 均在线运行");
            }
            PlayControlAudio("PpiScreen", true);

            float activeRange = GetEffectiveScopeRange();
            float tbx = nz * 65f;
            float tbz = -nx * 65f;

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
                RequestSelectEntityTarget(hit.EntityObjectIndex, hit.DisplayName, tbx, tbz);
                return LocalizationStore.Format(
                    "ctrl.fb.ppi_bio_locked",
                    "PPI 屏直点锁定生物: {0}（距离 {1:0}m，HP {2:0}/{3:0}）",
                    hit.DisplayName, hit.Distance, hit.CurrentHealth, hit.MaxHealth);
            }

            // 2. 否则标记为定点炮击坐标
            Vector3 worldPoint = _linkedRadar.RadarNormalizedToWorldPoint(nx, nz, activeRange);
            float flatDist = Vector2.Distance(
                new Vector2(_linkedRadar.transform.position.x, _linkedRadar.transform.position.z),
                new Vector2(worldPoint.x, worldPoint.z));
            string coordLabel = LocalizationStore.Format("ctrl.fb.coord_label", "坐标 {0:0}m (高{1:0.0}m)", flatDist, worldPoint.y);
            RequestSelectWorldPosTarget(worldPoint, tbx, tbz);
            return LocalizationStore.Format("ctrl.fb.ppi_coord_marked", "PPI 屏已标记定点炮击坐标: {0}", coordLabel);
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
            return !string.IsNullOrEmpty(fb)
                ? fb
                : LocalizationStore.Format("ctrl.fb.freq_tuned", "频率已调谐至 #{0}", _linkedRadar.GetFrequencyString());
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
                return LocalizationStore.Get("ctrl.fb.no_story_freq", "笔记本中暂无已解锁的剧情频段");
            }

            RecieverFrequency curMatch = _linkedRadar.GetCurrentMatchingVanillaFrequency();
            int curIdx = curMatch != null ? unlocked.IndexOf(curMatch) : -1;
            int nextIdx = curIdx < 0
                ? 0
                : (curIdx + (reverse ? unlocked.Count - 1 : 1)) % unlocked.Count;
            RecieverFrequency target = unlocked[nextIdx];
            SendRadarFrequency(target.numbers);
            return LocalizationStore.Format(
                "ctrl.fb.story_freq_tuned",
                "已调谐至剧情频段: {0} (#{1}{2}{3}{4})",
                PhasedArrayRadarNode.GetIslandDisplayName(target.chunkPointType),
                target.numbers[0], target.numbers[1], target.numbers[2], target.numbers[3]);
        }

        private string SetRadarMode(RadarDisplayMode mode, string cnName)
        {
            if (_linkedRadar == null) return LocalizationStore.Get("ctrl.common.no_radar", "未检测到相控阵雷达");
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["mode"] = ((int)mode).ToString(CultureInfo.InvariantCulture);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_mode", args, out fb);
            RedrawMainScopeTexture();
            return LocalizationStore.Format("ctrl.fb.mode_switched", "雷达显示模式已切换为: {0}", cnName);
        }

        public string HandleLeftScreenClick(float normY, bool shiftHeld)
        {
            if (!IsRunning)
            {
                PlayControlAudio("LeftScreen", false);
                return LocalizationStore.Get("ctrl.fb.term_offline_click", "终端离线，请先按左侧绿色电源键开机");
            }
            PlayControlAudio("LeftScreen", true);
            // 点击左屏本体直接轮换三页（导航 -> 电网 -> 舰船），方便快速巡检全舰状态
            int dir = shiftHeld ? 2 : 1;
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["dir"] = StateCodec.FormatInt(dir);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "cycle_left_page", args, out fb);
            RedrawLeftNavTexture();
            return !string.IsNullOrEmpty(fb) ? fb : GetLeftPageFeedback(_leftPage);
        }

        public string HandleRightScreenClick(float normY, bool shiftHeld)
        {
            if (!IsRunning)
            {
                PlayControlAudio("RightScreen", false);
                return LocalizationStore.Get("ctrl.fb.term_offline_click", "终端离线，请先按左侧绿色电源键开机");
            }
            PlayControlAudio("RightScreen", true);

            if (_rightPage == RightMfdPage.BioList)
            {
                if (!IsDataLinkActive) return LocalizationStore.Get("ctrl.fb.link_offline_short", "雷达数据链离线");
                List<RadarBioContact> filtered = GetFilteredBioContacts();
                if (filtered.Count == 0) return LocalizationStore.Get("ctrl.fb.no_filtered_bio", "当前过滤条件下 500m 内无生物目标");
                // 生物列表区域 normY 大致在 0.16 .. 0.84 之间，共最多 6 行
                int row = Mathf.FloorToInt(((normY - 0.16f) / 0.68f) * 6f);
                row = Mathf.Clamp(row, 0, filtered.Count - 1);
                return SelectBioContact(filtered[row], row + 1, filtered.Count);
            }

            if (_rightPage == RightMfdPage.GunBay)
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count == 0) return LocalizationStore.Get("ctrl.fb.no_cannon_deployed", "木筏上尚未部署舰载阳离子炮");
                int row = Mathf.FloorToInt(((normY - 0.18f) / 0.64f) * 4f);
                row = Mathf.Clamp(row, 0, cannons.Count - 1);
                string fb = RequestSelectCannonRow(cannons, row, shiftHeld);
                if (shiftHeld)
                {
                    return !string.IsNullOrEmpty(fb)
                        ? fb
                        : LocalizationStore.Format(
                            "ctrl.fb.cannon_remote_fb",
                            "阳离子炮 #{0}: {1}",
                            row + 1,
                            LocalizationStore.Get("ctrl.fb.cannon_pwr_switched", "电源已切换"));
                }
                return LocalizationStore.Format(
                    "ctrl.fb.cannon_selected_hint",
                    "已选中阳离子炮 #{0} ({1}) | 按左下单炮电源键或 Shift+E 开关该炮电源",
                    row + 1, cannons[row].GetCompactStatusText());
            }

            // 火控页：点下半区直接选择对应炮塔，点上半区轮换到生物列表页
            if (normY >= 0.50f)
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count > 0)
                {
                    int row = Mathf.FloorToInt(((normY - 0.50f) / 0.36f) * 4f);
                    row = Mathf.Clamp(row, 0, cannons.Count - 1);
                    RequestSelectCannonRow(cannons, row, false);
                    return LocalizationStore.Format(
                        "ctrl.fb.cannon_fire_assign",
                        "火控指定阳离子炮 #{0} ({1})",
                        row + 1, cannons[row].GetCompactStatusText());
                }
            }
            return RequestSetRightPage(RightMfdPage.BioList);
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
            if (_bioFilter == BioThreatFilter.BossOnly) return LocalizationStore.Get("ctrl.bio_filter.boss", "仅 Boss");
            if (_bioFilter == BioThreatFilter.HostileAndBoss) return LocalizationStore.Get("ctrl.bio_filter.hostile", "仅敌对与 Boss");
            return LocalizationStore.Get("ctrl.bio_filter.all", "全部生物");
        }

        private string ExecuteFleetBreakerResetHost()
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
                ? LocalizationStore.Format("ctrl.fb.breaker_reset_ok", "舰桥远程合闸：已复位 {0} 处过载跳闸配电节点！", resetCount)
                : LocalizationStore.Get("ctrl.fb.breaker_no_trip", "全船配电节点状态正常，无跳闸节点。");
        }

        private string ExecuteFleetLightsToggleHost()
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
            if (placedCount == 0) return LocalizationStore.Get("ctrl.fb.no_lamps", "木筏上尚未部署航海工业电灯");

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
                ? LocalizationStore.Format("ctrl.fb.lights_on", "舰桥照明总控：已点亮全船 {0} 盏工业电灯", toggled)
                : LocalizationStore.Format("ctrl.fb.lights_off", "舰桥照明总控：已关闭全船 {0} 盏工业电灯", toggled);
        }

        private string ExecuteFleetEnginesToggleHost()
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
            if (placedCount == 0) return LocalizationStore.Get("ctrl.fb.no_engines", "木筏上尚未部署重型电动推进引擎");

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
                ? LocalizationStore.Format("ctrl.fb.engines_start", "舰桥推进总控：已远程启动 {0} 台重型电动推进引擎！", changed)
                : LocalizationStore.Format("ctrl.fb.engines_stop", "舰桥推进总控：已远程停机 {0} 台重型电动推进引擎", changed);
        }

        private string ExecuteFleetEnginesReverseHost()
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
            if (placedCount == 0) return LocalizationStore.Get("ctrl.fb.no_engines", "木筏上尚未部署重型电动推进引擎");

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
                ? LocalizationStore.Format("ctrl.fb.engines_fwd", "舰桥推进总控：全舰 {0} 台电推已切换至【正车前进】", changed)
                : LocalizationStore.Format("ctrl.fb.engines_rev", "舰桥推进总控：全舰 {0} 台电推已切换至【倒车后退】", changed);
        }

        private string ExecuteCannonPowerToggleHost(bool forceAll)
        {
            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0) return LocalizationStore.Get("ctrl.fb.no_cannon_deployed", "木筏上尚未部署舰载阳离子炮");

            int selIdx = ResolveSelectedCannonIndex(cannons);
            if (!forceAll && selIdx >= 0 && selIdx < cannons.Count)
            {
                CationCannonNode c = cannons[selIdx];
                if (c == null) return LocalizationStore.Get("ctrl.fb.cannon_invalid", "所选阳离子炮失效");
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(c, "toggle", null, out fb);
                SetFireShortStatus(c.IsSwitchOn ? "GUN ON" : "GUN OFF");
                RedrawRightFireTexture();
                return LocalizationStore.Format(
                    "ctrl.fb.cannon_remote_ctrl",
                    "远程控制阳离子炮 #{0}: {1}",
                    selIdx + 1,
                    !string.IsNullOrEmpty(fb) ? fb : LocalizationStore.Get("ctrl.fb.cannon_pwr_switched", "电源已切换"));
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
                ? LocalizationStore.Format("ctrl.fb.all_cannons_on", "武器战备：已远程开启全舰 {0} 门阳离子炮进入充能状态！", changed)
                : LocalizationStore.Format("ctrl.fb.all_cannons_off", "武器节能：已远程关闭全舰 {0} 门阳离子炮（释放电网负载）", changed);
        }

        private void SetLeftShortStatus(string text)
        {
            _leftShortStatus = text;
            _leftStatusTimer = 3.5f;
            _leftStatusSeq++;
        }

        private string LockNearestHostileOrBio()
        {
            if (!IsDataLinkActive) return LocalizationStore.Get("ctrl.fb.datalink_offline_bio", "数据链离线，无法扫描生物目标");
            List<RadarBioContact> bios = GetFilteredBioContacts();
            if (bios.Count == 0)
            {
                return LocalizationStore.Format("ctrl.fb.no_bio_matching", "500m 内未探测到符合【{0}】条件的存活生物", GetBioFilterCnName());
            }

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
            if (!IsDataLinkActive) return LocalizationStore.Get("ctrl.fb.datalink_offline_cycle", "数据链离线，无法切换目标");
            List<RadarBioContact> bios = GetFilteredBioContacts();
            if (bios.Count == 0)
            {
                if (_hasSelectedEntity)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "clear_target", null, out fb);
                }
                return LocalizationStore.Format("ctrl.fb.no_bio_matching", "500m 内未探测到符合【{0}】条件的存活生物", GetBioFilterCnName());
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
            RequestSelectEntityTarget(bio.EntityObjectIndex, bio.DisplayName, 38f, -45f);
            return LocalizationStore.Format(
                "ctrl.fb.bio_locked",
                "火控锁定 [{0}/{1}]: {2}（{3:0}m | 方位 {4:0}° | HP {5:0}/{6:0}）",
                oneBasedIdx, total, bio.DisplayName, bio.Distance, bio.RelativeBearingDeg, bio.CurrentHealth, bio.MaxHealth);
        }

        private void SyncCannonTrackingTargets()
        {
            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0)
            {
                return;
            }

            int selIdx = ResolveSelectedCannonIndex(cannons);
            bool hasSpecificCannon = selIdx >= 0 && selIdx < cannons.Count;
            bool hasTarget = _hasSelectedEntity || _hasMarkedWorldPos;

            for (int i = 0; i < cannons.Count; i++)
            {
                CationCannonNode c = cannons[i];
                if (c == null || !c.IsPlaced) continue;

                bool shouldTrack = hasTarget && (!hasSpecificCannon || i == selIdx);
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

        private string ExecuteFireCommandHost(bool salvoAll)
        {
            if (!_weaponsArmed)
            {
                SetFireShortStatus("SAFE LOCK");
                RedrawRightFireTexture();
                return LocalizationStore.Get("ctrl.fb.fire_safe_blocked", "开火被保险拦截！请先按左侧【红色武器保险护罩】掀开保险！");
            }
            if (!IsDataLinkActive)
            {
                SetFireShortStatus("NO LINK");
                RedrawRightFireTexture();
                return LocalizationStore.Get("ctrl.fb.fire_no_link", "火控离线：终端 (40W) 与相控阵雷达 (160W) 均需在线运行！");
            }
            if (!_hasSelectedEntity && !_hasMarkedWorldPos)
            {
                SetFireShortStatus("NO TARGET");
                RedrawRightFireTexture();
                return LocalizationStore.Get("ctrl.fb.fire_no_target", "开火取消：请先按目标切换键、轨迹球或直点主 PPI 屏锁定目标！");
            }

            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0)
            {
                SetFireShortStatus("NO GUNS");
                RedrawRightFireTexture();
                return LocalizationStore.Get("ctrl.fb.fire_no_cannons", "木筏上尚未部署舰载阳离子炮！");
            }

            int fired = 0;
            string lastFb = string.Empty;
            int selIdx = ResolveSelectedCannonIndex(cannons);

            if (!salvoAll && selIdx >= 0 && selIdx < cannons.Count)
            {
                CationCannonNode chosen = cannons[selIdx];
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
                return LocalizationStore.Format("ctrl.fb.fire_executed", "已下达打击指令：{0} 门舰载阳离子炮进入发射序列！（{1}）", fired, lastFb);
            }

            bool hasNoWaterCannon = false;
            bool hasNoPipeCannon = false;
            if (!salvoAll && selIdx >= 0 && selIdx < cannons.Count)
            {
                CationCannonNode chosen = cannons[selIdx];
                if (chosen != null && chosen.IsSwitchOn && chosen.IsPowered && !chosen.IsGridTripped
                    && chosen.CapacitorCharge >= 0.999f && !chosen.HasFreshWaterForShot)
                {
                    hasNoWaterCannon = true;
                    if (!chosen.IsWaterPipeConnected) hasNoPipeCannon = true;
                }
            }
            else
            {
                for (int i = 0; i < cannons.Count; i++)
                {
                    CationCannonNode c = cannons[i];
                    if (c != null && c.IsSwitchOn && c.IsPowered && !c.IsGridTripped
                        && c.CapacitorCharge >= 0.999f && !c.HasFreshWaterForShot)
                    {
                        hasNoWaterCannon = true;
                        if (!c.IsWaterPipeConnected) hasNoPipeCannon = true;
                    }
                }
            }

            if (hasNoWaterCannon)
            {
                SetFireShortStatus(hasNoPipeCannon ? "NO PIPE" : "NO WATER");
                RedrawRightFireTexture();
                if (!string.IsNullOrEmpty(lastFb)) return lastFb;
                return hasNoPipeCannon
                    ? LocalizationStore.Get("ctrl.fb.fire_no_pipe", "阳离子炮后方入水口未接入淡水管，请接水管或手动注入淡水")
                    : LocalizationStore.Get("ctrl.fb.fire_no_water", "冷却淡水不足，请接入水管或手动注入淡水");
            }

            SetFireShortStatus("CHARGING");
            RedrawRightFireTexture();
            return string.IsNullOrEmpty(lastFb)
                ? LocalizationStore.Get("ctrl.fb.fire_charging", "当前没有充能就绪的阳离子炮（请检查供电与电容）")
                : lastFb;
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
            _fireStatusSeq++;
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
            if (table == null || table.Length == 0)
            {
                return current;
            }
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
            if (_hasSelectedEntity) return LocalizationStore.Format("ctrl.target.bio", "生物: {0}", _selectedEntityName);
            if (_hasMarkedWorldPos) return _markedCoordLabel;
            return LocalizationStore.Get("ctrl.target.none", "未锁定目标");
        }

        private static string GetModeCnName(RadarDisplayMode m)
        {
            switch (m)
            {
                case RadarDisplayMode.IslandNav: return LocalizationStore.Get("ctrl.mode.island", "岛屿导航");
                case RadarDisplayMode.BioTrack: return LocalizationStore.Get("ctrl.mode.bio", "生物追踪");
                case RadarDisplayMode.Terrain: return LocalizationStore.Get("ctrl.mode.terrain", "地形测绘");
                default: return LocalizationStore.Get("ctrl.mode.combined", "综合战术");
            }
        }
    }
}
