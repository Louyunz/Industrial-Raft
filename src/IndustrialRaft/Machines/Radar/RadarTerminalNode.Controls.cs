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
                        return LocalizationStore.T("ctrl.prompt.term_power_tripped", _switchOn ? LocalizationStore.T("ctrl.common.close") : LocalizationStore.T("ctrl.common.open"));
                    }
                    return _switchOn
                        ? LocalizationStore.T("ctrl.prompt.term_power_on", _isPowered
                                ? LocalizationStore.T("ctrl.common.online_40w")
                                : LocalizationStore.T("ctrl.common.no_power_40w"))
                        : LocalizationStore.T("ctrl.prompt.term_power_off");

                case "FreqDial_0":
                case "FreqDial_1":
                case "FreqDial_2":
                case "FreqDial_3":
                {
                    int idx = ctrlId[ctrlId.Length - 1] - '0';
                    if (_linkedRadar == null)
                    {
                        return LocalizationStore.T("ctrl.prompt.freq_dial_no_radar", idx + 1);
                    }
                    int[] f = _linkedRadar.GetFrequencyCopy();
                    return LocalizationStore.T("ctrl.prompt.freq_dial", idx + 1, f[idx], _linkedRadar.GetFrequencyString());
                }

                case "FreqPreset":
                {
                    if (_linkedRadar == null)
                    {
                        return LocalizationStore.T("ctrl.prompt.freq_preset_no_radar");
                    }
                    ChunkPointType matched;
                    string cur = _linkedRadar.IsCurrentFrequencyUnlockedAndValid(out matched)
                        ? LocalizationStore.T("ctrl.prompt.freq_preset_locked", PhasedArrayRadarNode.GetIslandDisplayName(matched))
                        : LocalizationStore.T("ctrl.prompt.freq_preset_cur", _linkedRadar.GetFrequencyString());
                    return LocalizationStore.T("ctrl.prompt.freq_preset", cur);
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
                    return LocalizationStore.T("ctrl.prompt.range_cycle", GetEffectiveScopeRange());

                case "RescanTerrain":
                    return LocalizationStore.T("ctrl.prompt.rescan_terrain");

                case "NextRadar":
                {
                    List<PhasedArrayRadarNode> list = PhasedArrayRadarNode.GetActiveRadarsSnapshot();
                    int idx = _linkedRadar != null ? list.IndexOf(_linkedRadar) : -1;
                    return LocalizationStore.T("ctrl.prompt.next_radar", idx >= 0 ? (idx + 1) : 0, list.Count);
                }

                case "RemoteRadarPower":
                {
                    if (_linkedRadar == null)
                    {
                        return LocalizationStore.T("ctrl.prompt.remote_pwr_no_radar");
                    }
                    if (_linkedRadar.IsGridTripped)
                    {
                        return LocalizationStore.T("ctrl.prompt.remote_pwr_tripped", _linkedRadar.IsSwitchOn
                                ? LocalizationStore.T("ctrl.common.power_off")
                                : LocalizationStore.T("ctrl.common.power_on"));
                    }
                    string st = !_linkedRadar.IsSwitchOn
                        ? LocalizationStore.T("ctrl.prompt.remote_pwr_off")
                        : (_linkedRadar.IsPowered
                            ? LocalizationStore.T("ctrl.prompt.remote_pwr_online")
                            : LocalizationStore.T("ctrl.prompt.remote_pwr_nopwr"));
                    return LocalizationStore.T("ctrl.prompt.remote_pwr", st, _linkedRadar.IsSwitchOn
                            ? LocalizationStore.T("ctrl.common.power_off")
                            : LocalizationStore.T("ctrl.common.power_on"));
                }

                case "Trackball":
                    return LocalizationStore.T("ctrl.prompt.trackball", GetTargetSummaryShort());

                case "TargetPrev":
                    return LocalizationStore.T("ctrl.prompt.target_prev", GetTargetSummaryShort());

                case "TargetClear":
                    return LocalizationStore.T("ctrl.prompt.target_clear", GetTargetSummaryShort());

                case "TargetNext":
                    return LocalizationStore.T("ctrl.prompt.target_next", GetTargetSummaryShort());

                case "ArmGuard":
                    return _weaponsArmed
                        ? LocalizationStore.T("ctrl.prompt.arm_guard_armed")
                        : LocalizationStore.T("ctrl.prompt.arm_guard_safe");

                case "CannonSelect":
                {
                    List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                    string sel = (_selectedCannonIndex < 0 || _selectedCannonIndex >= cannons.Count)
                        ? LocalizationStore.T("ctrl.prompt.cannon_sel_auto")
                        : LocalizationStore.T("ctrl.prompt.cannon_sel_one", _selectedCannonIndex + 1, cannons[_selectedCannonIndex].GetCompactStatusText());
                    return LocalizationStore.T("ctrl.prompt.cannon_sel", sel, cannons.Count);
                }

                case "FireSingle":
                    return _weaponsArmed
                        ? LocalizationStore.T("ctrl.prompt.fire_single_armed", GetTargetSummaryShort())
                        : LocalizationStore.T("ctrl.prompt.fire_single_safe");

                case "FireSalvo":
                    return _weaponsArmed
                        ? LocalizationStore.T("ctrl.prompt.fire_salvo_armed", GetTargetSummaryShort())
                        : LocalizationStore.T("ctrl.prompt.fire_salvo_safe");

                case "PpiScreen":
                    if (!IsDataLinkActive)
                    {
                        return LocalizationStore.T("ctrl.prompt.ppi_offline");
                    }
                    return LocalizationStore.T("ctrl.prompt.ppi_online", GetModeCnName(_linkedRadar.DisplayMode), GetEffectiveScopeRange());

                case "LeftPageNav":
                    return LocalizationStore.T("ctrl.prompt.left_page_nav", _leftPage == LeftMfdPage.Nav
                            ? LocalizationStore.T("ctrl.common.current_page")
                            : LocalizationStore.T("ctrl.prompt.left_page_nav_hint"));
                case "LeftPageGrid":
                    return LocalizationStore.T("ctrl.prompt.left_page_grid", _leftPage == LeftMfdPage.Grid
                            ? LocalizationStore.T("ctrl.common.current_page")
                            : LocalizationStore.T("ctrl.prompt.left_page_grid_hint"));
                case "LeftPageShip":
                    return LocalizationStore.T("ctrl.prompt.left_page_ship", _leftPage == LeftMfdPage.Ship
                            ? LocalizationStore.T("ctrl.common.current_page")
                            : LocalizationStore.T("ctrl.prompt.left_page_ship_hint"));

                case "LeftActionA":
                    if (_leftPage == LeftMfdPage.Nav) return LocalizationStore.T("ctrl.prompt.left_act_a_nav");
                    if (_leftPage == LeftMfdPage.Grid) return LocalizationStore.T("ctrl.prompt.left_act_a_grid");
                    return LocalizationStore.T("ctrl.prompt.left_act_a_ship");

                case "LeftActionB":
                    if (_leftPage == LeftMfdPage.Nav) return LocalizationStore.T("ctrl.prompt.left_act_b_nav");
                    if (_leftPage == LeftMfdPage.Grid) return LocalizationStore.T("ctrl.prompt.left_act_b_grid");
                    return LocalizationStore.T("ctrl.prompt.left_act_b_ship");

                case "LeftScreen":
                    if (_leftPage == LeftMfdPage.Nav) return LocalizationStore.T("ctrl.prompt.left_scr_nav");
                    if (_leftPage == LeftMfdPage.Grid) return LocalizationStore.T("ctrl.prompt.left_scr_grid");
                    return LocalizationStore.T("ctrl.prompt.left_scr_ship");

                case "RightPageFire":
                    return LocalizationStore.T("ctrl.prompt.right_page_fire", _rightPage == RightMfdPage.Fire
                            ? LocalizationStore.T("ctrl.common.current_page")
                            : LocalizationStore.T("ctrl.prompt.right_page_fire_hint"));
                case "RightPageBio":
                    return LocalizationStore.T("ctrl.prompt.right_page_bio", _rightPage == RightMfdPage.BioList
                            ? LocalizationStore.T("ctrl.common.current_page")
                            : LocalizationStore.T("ctrl.prompt.right_page_bio_hint"));
                case "RightPageGuns":
                    return LocalizationStore.T("ctrl.prompt.right_page_guns", _rightPage == RightMfdPage.GunBay
                            ? LocalizationStore.T("ctrl.common.current_page")
                            : LocalizationStore.T("ctrl.prompt.right_page_guns_hint"));

                case "RightActionA":
                    if (_rightPage == RightMfdPage.Fire) return LocalizationStore.T("ctrl.prompt.right_act_a_fire");
                    if (_rightPage == RightMfdPage.BioList)
                    {
                        return LocalizationStore.T("ctrl.prompt.right_act_a_bio", GetBioFilterCnName());
                    }
                    return LocalizationStore.T("ctrl.prompt.right_act_a_guns");

                case "RightActionB":
                    if (_rightPage == RightMfdPage.Fire) return LocalizationStore.T("ctrl.prompt.right_act_b_fire");
                    if (_rightPage == RightMfdPage.BioList) return LocalizationStore.T("ctrl.prompt.right_act_b_bio");
                    return LocalizationStore.T("ctrl.prompt.right_act_b_guns");

                case "RightScreen":
                    if (_rightPage == RightMfdPage.BioList) return LocalizationStore.T("ctrl.prompt.right_scr_bio");
                    if (_rightPage == RightMfdPage.GunBay) return LocalizationStore.T("ctrl.prompt.right_scr_guns");
                    return LocalizationStore.T("ctrl.prompt.right_scr_fire");

                default:
                    return GetStatusLabel();
            }
        }

        private string BuildModePrompt(string modeCn, RadarDisplayMode mode)
        {
            if (_linkedRadar == null)
            {
                return LocalizationStore.T("ctrl.prompt.mode_no_radar", modeCn);
            }
            bool active = _linkedRadar.DisplayMode == mode;
            return active
                ? LocalizationStore.T("ctrl.prompt.mode_active", modeCn)
                : LocalizationStore.T("ctrl.prompt.mode_switch", modeCn);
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
                        ? LocalizationStore.T("ctrl.fb.term_on")
                        : LocalizationStore.T("ctrl.fb.term_off"));
            }

            if (!IsRunning)
            {
                PlayControlAudio(ctrlId, false);
                return _isGridTripped
                    ? LocalizationStore.T("ctrl.fb.term_tripped")
                    : (!_switchOn
                        ? LocalizationStore.T("ctrl.fb.term_off_hint")
                        : LocalizationStore.T("ctrl.fb.term_nopwr"));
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
                if (_linkedRadar == null) return LocalizationStore.T("ctrl.common.no_radar");
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "toggle", null, out fb);
                RedrawAllScreensNow();
                return !string.IsNullOrEmpty(fb)
                    ? fb
                    : LocalizationStore.T("ctrl.fb.remote_radar_toggled");
            }

            if (ctrlId.StartsWith("FreqDial_"))
            {
                if (_linkedRadar == null) return LocalizationStore.T("ctrl.common.no_radar");
                int digitIdx = ctrlId[ctrlId.Length - 1] - '0';
                int[] freq = _linkedRadar.GetFrequencyCopy();
                freq[digitIdx] = (freq[digitIdx] + (shiftHeld ? 9 : 1)) % 10;
                return SendRadarFrequency(freq);
            }

            if (ctrlId == "FreqPreset")
            {
                if (_linkedRadar == null) return LocalizationStore.T("ctrl.common.no_radar");
                return CycleUnlockedStoryFrequency(shiftHeld);
            }

            if (ctrlId == "ModeCombined") return SetRadarMode(RadarDisplayMode.Combined, GetModeCnName(RadarDisplayMode.Combined));
            if (ctrlId == "ModeIsland") return SetRadarMode(RadarDisplayMode.IslandNav, GetModeCnName(RadarDisplayMode.IslandNav));
            if (ctrlId == "ModeBio") return SetRadarMode(RadarDisplayMode.BioTrack, GetModeCnName(RadarDisplayMode.BioTrack));
            if (ctrlId == "ModeTerrain") return SetRadarMode(RadarDisplayMode.Terrain, GetModeCnName(RadarDisplayMode.Terrain));

            if (ctrlId == "RangeCycle")
            {
                if (_linkedRadar == null) return LocalizationStore.T("ctrl.common.no_radar");
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain)
                {
                    float next = NextInCycle(TerrainRanges, _linkedRadar.TerrainScanRadius, shiftHeld);
                    Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                    args["trng"] = next.ToString("F1", CultureInfo.InvariantCulture);
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_terrain_range", args, out fb);
                    RedrawMainScopeTexture();
                    return LocalizationStore.T("ctrl.fb.terrain_range", next);
                }
                else
                {
                    float next = NextInCycle(StandardRanges, _linkedRadar.DisplayRange, shiftHeld);
                    Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                    args["rng"] = next.ToString("F1", CultureInfo.InvariantCulture);
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_range", args, out fb);
                    RedrawMainScopeTexture();
                    return LocalizationStore.T("ctrl.fb.radar_range", next);
                }
            }

            if (ctrlId == "RescanTerrain")
            {
                if (_linkedRadar == null) return LocalizationStore.T("ctrl.common.no_radar");
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "rescan_terrain", null, out fb);
                RedrawMainScopeTexture();
                return LocalizationStore.T("ctrl.fb.terrain_rescan");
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
                    : LocalizationStore.T("ctrl.fb.lock_cleared");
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
                    if (_linkedRadar == null) return LocalizationStore.T("ctrl.common.no_radar");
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
                        return LocalizationStore.T("ctrl.fb.radar_offline_scan");
                    }
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "radar_rescan", null, out fb);
                    RedrawAllScreensNow();
                    return !string.IsNullOrEmpty(fb)
                        ? fb
                        : LocalizationStore.T("ctrl.fb.radar_rescanned");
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
                return LocalizationStore.T("ctrl.fb.datalink_offline");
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
                return LocalizationStore.T("ctrl.fb.ppi_bio_locked", hit.DisplayName, hit.Distance, hit.CurrentHealth, hit.MaxHealth);
            }

            // 2. 否则标记为定点炮击坐标
            Vector3 worldPoint = _linkedRadar.RadarNormalizedToWorldPoint(nx, nz, activeRange);
            float flatDist = Vector2.Distance(
                new Vector2(_linkedRadar.transform.position.x, _linkedRadar.transform.position.z),
                new Vector2(worldPoint.x, worldPoint.z));
            string coordLabel = LocalizationStore.T("ctrl.fb.coord_label", flatDist, worldPoint.y);
            RequestSelectWorldPosTarget(worldPoint, tbx, tbz);
            return LocalizationStore.T("ctrl.fb.ppi_coord_marked", coordLabel);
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
                : LocalizationStore.T("ctrl.fb.freq_tuned", _linkedRadar.GetFrequencyString());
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
                return LocalizationStore.T("ctrl.fb.no_story_freq");
            }

            RecieverFrequency curMatch = _linkedRadar.GetCurrentMatchingVanillaFrequency();
            int curIdx = curMatch != null ? unlocked.IndexOf(curMatch) : -1;
            int nextIdx = curIdx < 0
                ? 0
                : (curIdx + (reverse ? unlocked.Count - 1 : 1)) % unlocked.Count;
            RecieverFrequency target = unlocked[nextIdx];
            SendRadarFrequency(target.numbers);
            return LocalizationStore.T("ctrl.fb.story_freq_tuned", PhasedArrayRadarNode.GetIslandDisplayName(target.chunkPointType), target.numbers[0], target.numbers[1], target.numbers[2], target.numbers[3]);
        }

        private string SetRadarMode(RadarDisplayMode mode, string cnName)
        {
            if (_linkedRadar == null) return LocalizationStore.T("ctrl.common.no_radar");
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["mode"] = ((int)mode).ToString(CultureInfo.InvariantCulture);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_mode", args, out fb);
            RedrawMainScopeTexture();
            return LocalizationStore.T("ctrl.fb.mode_switched", cnName);
        }

        public string HandleLeftScreenClick(float normY, bool shiftHeld)
        {
            if (!IsRunning)
            {
                PlayControlAudio("LeftScreen", false);
                return LocalizationStore.T("ctrl.fb.term_offline_click");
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
                return LocalizationStore.T("ctrl.fb.term_offline_click");
            }
            PlayControlAudio("RightScreen", true);

            if (_rightPage == RightMfdPage.BioList)
            {
                if (!IsDataLinkActive) return LocalizationStore.T("ctrl.fb.link_offline_short");
                List<RadarBioContact> filtered = GetFilteredBioContacts();
                if (filtered.Count == 0) return LocalizationStore.T("ctrl.fb.no_filtered_bio");
                // 生物列表区域 normY 大致在 0.16 .. 0.84 之间，共最多 6 行
                int row = Mathf.FloorToInt(((normY - 0.16f) / 0.68f) * 6f);
                row = Mathf.Clamp(row, 0, filtered.Count - 1);
                return SelectBioContact(filtered[row], row + 1, filtered.Count);
            }

            if (_rightPage == RightMfdPage.GunBay)
            {
                List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
                if (cannons.Count == 0) return LocalizationStore.T("ctrl.fb.no_cannon_deployed");
                int row = Mathf.FloorToInt(((normY - 0.18f) / 0.64f) * 4f);
                row = Mathf.Clamp(row, 0, cannons.Count - 1);
                string fb = RequestSelectCannonRow(cannons, row, shiftHeld);
                if (shiftHeld)
                {
                    return !string.IsNullOrEmpty(fb)
                        ? fb
                        : LocalizationStore.T("ctrl.fb.cannon_remote_fb", row + 1, LocalizationStore.T("ctrl.fb.cannon_pwr_switched"));
                }
                return LocalizationStore.T("ctrl.fb.cannon_selected_hint", row + 1, cannons[row].GetCompactStatusText());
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
                    return LocalizationStore.T("ctrl.fb.cannon_fire_assign", row + 1, cannons[row].GetCompactStatusText());
                }
            }
            return RequestSetRightPage(RightMfdPage.BioList);
        }

        internal List<RadarBioContact> GetFilteredBioContacts()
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
            if (_bioFilter == BioThreatFilter.BossOnly) return LocalizationStore.T("ctrl.bio_filter.boss");
            if (_bioFilter == BioThreatFilter.HostileAndBoss) return LocalizationStore.T("ctrl.bio_filter.hostile");
            return LocalizationStore.T("ctrl.bio_filter.all");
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
                ? LocalizationStore.T("ctrl.fb.breaker_reset_ok", resetCount)
                : LocalizationStore.T("ctrl.fb.breaker_no_trip");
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
            if (placedCount == 0) return LocalizationStore.T("ctrl.fb.no_lamps");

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
                ? LocalizationStore.T("ctrl.fb.lights_on", toggled)
                : LocalizationStore.T("ctrl.fb.lights_off", toggled);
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
            if (placedCount == 0) return LocalizationStore.T("ctrl.fb.no_engines");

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
                ? LocalizationStore.T("ctrl.fb.engines_start", changed)
                : LocalizationStore.T("ctrl.fb.engines_stop", changed);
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
            if (placedCount == 0) return LocalizationStore.T("ctrl.fb.no_engines");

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
                ? LocalizationStore.T("ctrl.fb.engines_fwd", changed)
                : LocalizationStore.T("ctrl.fb.engines_rev", changed);
        }

        private string ExecuteCannonPowerToggleHost(bool forceAll)
        {
            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0) return LocalizationStore.T("ctrl.fb.no_cannon_deployed");

            int selIdx = ResolveSelectedCannonIndex(cannons);
            if (!forceAll && selIdx >= 0 && selIdx < cannons.Count)
            {
                CationCannonNode c = cannons[selIdx];
                if (c == null) return LocalizationStore.T("ctrl.fb.cannon_invalid");
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(c, "toggle", null, out fb);
                SetFireShortStatus(c.IsSwitchOn ? "GUN ON" : "GUN OFF");
                RedrawRightFireTexture();
                return LocalizationStore.T("ctrl.fb.cannon_remote_ctrl", selIdx + 1, !string.IsNullOrEmpty(fb) ? fb : LocalizationStore.T("ctrl.fb.cannon_pwr_switched"));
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
                ? LocalizationStore.T("ctrl.fb.all_cannons_on", changed)
                : LocalizationStore.T("ctrl.fb.all_cannons_off", changed);
        }

        private void SetLeftShortStatus(string text)
        {
            _leftShortStatus = text;
            _leftStatusTimer = 3.5f;
            _leftStatusSeq++;
        }

        private string LockNearestHostileOrBio()
        {
            if (!IsDataLinkActive) return LocalizationStore.T("ctrl.fb.datalink_offline_bio");
            List<RadarBioContact> bios = GetFilteredBioContacts();
            if (bios.Count == 0)
            {
                return LocalizationStore.T("ctrl.fb.no_bio_matching", GetBioFilterCnName());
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
            if (!IsDataLinkActive) return LocalizationStore.T("ctrl.fb.datalink_offline_cycle");
            List<RadarBioContact> bios = GetFilteredBioContacts();
            if (bios.Count == 0)
            {
                if (_hasSelectedEntity)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "clear_target", null, out fb);
                }
                return LocalizationStore.T("ctrl.fb.no_bio_matching", GetBioFilterCnName());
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
            return LocalizationStore.T("ctrl.fb.bio_locked", oneBasedIdx, total, bio.DisplayName, bio.Distance, bio.RelativeBearingDeg, bio.CurrentHealth, bio.MaxHealth);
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
                return LocalizationStore.T("ctrl.fb.fire_safe_blocked");
            }
            if (!IsDataLinkActive)
            {
                SetFireShortStatus("NO LINK");
                RedrawRightFireTexture();
                return LocalizationStore.T("ctrl.fb.fire_no_link");
            }
            if (!_hasSelectedEntity && !_hasMarkedWorldPos)
            {
                SetFireShortStatus("NO TARGET");
                RedrawRightFireTexture();
                return LocalizationStore.T("ctrl.fb.fire_no_target");
            }

            List<CationCannonNode> cannons = CationCannonNode.GetActiveCannonsSnapshot();
            if (cannons.Count == 0)
            {
                SetFireShortStatus("NO GUNS");
                RedrawRightFireTexture();
                return LocalizationStore.T("ctrl.fb.fire_no_cannons");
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
                return LocalizationStore.T("ctrl.fb.fire_executed", fired, lastFb);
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
                    ? LocalizationStore.T("ctrl.fb.fire_no_pipe")
                    : LocalizationStore.T("ctrl.fb.fire_no_water");
            }

            SetFireShortStatus("CHARGING");
            RedrawRightFireTexture();
            return string.IsNullOrEmpty(lastFb)
                ? LocalizationStore.T("ctrl.fb.fire_charging")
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
            if (_mfdPresenter != null)
            {
                _mfdPresenter.TriggerControlPressAnim(ctrlId);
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

        internal float GetEffectiveScopeRange()
        {
            if (_linkedRadar == null) return 500f;
            if (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain) return _linkedRadar.TerrainScanRadius;
            if (_linkedRadar.DisplayMode == RadarDisplayMode.BioTrack) return Mathf.Min(_linkedRadar.DisplayRange, PhasedArrayRadarNode.BioScanRadius);
            return _linkedRadar.DisplayRange;
        }

        private string GetTargetSummaryShort()
        {
            if (_hasSelectedEntity) return LocalizationStore.T("ctrl.target.bio", _selectedEntityName);
            if (_hasMarkedWorldPos) return _markedCoordLabel;
            return LocalizationStore.T("ctrl.target.none");
        }

        private static string GetModeCnName(RadarDisplayMode m)
        {
            switch (m)
            {
                case RadarDisplayMode.IslandNav: return LocalizationStore.T("ctrl.mode.island");
                case RadarDisplayMode.BioTrack: return LocalizationStore.T("ctrl.mode.bio");
                case RadarDisplayMode.Terrain: return LocalizationStore.T("ctrl.mode.terrain");
                default: return LocalizationStore.T("ctrl.mode.combined");
            }
        }
    }
}
