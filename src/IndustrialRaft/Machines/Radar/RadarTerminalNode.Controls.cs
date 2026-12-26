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
                        ? string.Empty
                        : string.Empty);
            }

            if (!IsRunning)
            {
                PlayControlAudio(ctrlId, false);
                return _isGridTripped
                    ? string.Empty
                    : (!_switchOn
                        ? string.Empty
                        : string.Empty);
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
                bool canFire = _weaponsArmed && IsDataLinkActive && (_hasSelectedEntity || _hasSelectedShip || _hasMarkedWorldPos);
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
                if (_linkedRadar == null) return string.Empty;
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "toggle", null, out fb);
                RedrawAllScreensNow();
                return !string.IsNullOrEmpty(fb)
                    ? fb
                    : string.Empty;
            }

            if (ctrlId.StartsWith("FreqDial_"))
            {
                if (_linkedRadar == null) return string.Empty;
                int digitIdx = ctrlId[ctrlId.Length - 1] - '0';
                int[] freq = _linkedRadar.GetFrequencyCopy();
                freq[digitIdx] = (freq[digitIdx] + (shiftHeld ? 9 : 1)) % 10;
                return SendRadarFrequency(freq);
            }

            if (ctrlId == "FreqPreset")
            {
                if (_linkedRadar == null) return string.Empty;
                return CycleUnlockedStoryFrequency(shiftHeld);
            }

            if (ctrlId == "ModeCombined") return SetRadarMode(RadarDisplayMode.Combined, GetModeCnName(RadarDisplayMode.Combined));
            if (ctrlId == "ModeIsland") return SetRadarMode(RadarDisplayMode.IslandNav, GetModeCnName(RadarDisplayMode.IslandNav));
            if (ctrlId == "ModeBio") return SetRadarMode(RadarDisplayMode.BioTrack, GetModeCnName(RadarDisplayMode.BioTrack));
            if (ctrlId == "ModeTerrain") return SetRadarMode(RadarDisplayMode.Terrain, GetModeCnName(RadarDisplayMode.Terrain));

            if (ctrlId == "RangeCycle")
            {
                if (_linkedRadar == null) return string.Empty;
                if (_linkedRadar.DisplayMode == RadarDisplayMode.Terrain)
                {
                    float next = NextInCycle(TerrainRanges, _linkedRadar.TerrainScanRadius, shiftHeld);
                    Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                    args["trng"] = next.ToString("F1", CultureInfo.InvariantCulture);
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_terrain_range", args, out fb);
                    RedrawMainScopeTexture();
                    return string.Empty;
                }
                else
                {
                    float next = NextInCycle(StandardRanges, _linkedRadar.DisplayRange, shiftHeld);
                    Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
                    args["rng"] = next.ToString("F1", CultureInfo.InvariantCulture);
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_range", args, out fb);
                    RedrawMainScopeTexture();
                    return string.Empty;
                }
            }

            if (ctrlId == "RescanTerrain")
            {
                if (_linkedRadar == null) return string.Empty;
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "rescan_terrain", null, out fb);
                RedrawMainScopeTexture();
                return string.Empty;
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
                    : string.Empty;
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
                    if (_linkedRadar == null) return string.Empty;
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
                    IndustrialNetworkSync.RequestMachineCommand(this, "fleet_engines_cycle", null, out fb);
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
                        return string.Empty;
                    }
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "radar_rescan", null, out fb);
                    RedrawAllScreensNow();
                    return !string.IsNullOrEmpty(fb)
                        ? fb
                        : string.Empty;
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
                    IndustrialNetworkSync.RequestMachineCommand(this, "fleet_anchor_toggle", null, out fb);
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

            return string.Empty;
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

        private void RequestSelectShipTarget(ushort shipId, string displayName, float tbx, float tbz)
        {
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["sid"] = StateCodec.FormatInt(shipId);
            args["name"] = displayName ?? string.Empty;
            args["tbx"] = tbx.ToString("F1", CultureInfo.InvariantCulture);
            args["tbz"] = tbz.ToString("F1", CultureInfo.InvariantCulture);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "select_ship", args, out fb);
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
                return string.Empty;
            }
            PlayControlAudio("PpiScreen", true);

            float activeRange = GetEffectiveScopeRange();
            float tbx = nz * 65f;
            float tbz = -nx * 65f;

            // 1. 优先锁定点击点附近的 MultiRaft 船体或生物光点
            float bestShipDistSq = 0.036f;
            int bestShipIdx = -1;
            List<RadarShipContact> ships = _linkedRadar.ShipContacts;
            for (int i = 0; i < ships.Count; i++)
            {
                RadarShipContact s = ships[i];
                if (s.Distance > activeRange) continue;
                float rad = s.RelativeBearingDeg * Mathf.Deg2Rad;
                float sx = Mathf.Sin(rad) * (s.Distance / activeRange);
                float sz = Mathf.Cos(rad) * (s.Distance / activeRange);
                float dsq = (sx - nx) * (sx - nx) + (sz - nz) * (sz - nz);
                if (dsq < bestShipDistSq)
                {
                    bestShipDistSq = dsq;
                    bestShipIdx = i;
                }
            }

            float bestBioDistSq = bestShipIdx >= 0 ? Mathf.Min(0.022f, bestShipDistSq) : 0.022f;
            List<RadarBioContact> bios = _linkedRadar.BioContacts;
            int bestIdx = -1;
            for (int i = 0; i < bios.Count; i++)
            {
                RadarBioContact b = bios[i];
                if (b.Distance > activeRange) continue;
                float rad = b.RelativeBearingDeg * Mathf.Deg2Rad;
                float bx = Mathf.Sin(rad) * (b.Distance / activeRange);
                float bz = Mathf.Cos(rad) * (b.Distance / activeRange);
                float dsq = (bx - nx) * (bx - nx) + (bz - nz) * (bz - nz);
                if (dsq < bestBioDistSq)
                {
                    bestBioDistSq = dsq;
                    bestIdx = i;
                    bestShipIdx = -1;
                }
            }

            if (bestShipIdx >= 0)
            {
                RadarShipContact hitShip = ships[bestShipIdx];
                RequestSelectShipTarget(hitShip.ShipId, hitShip.DisplayName, tbx, tbz);
                return string.Empty;
            }

            if (bestIdx >= 0)
            {
                RadarBioContact hit = bios[bestIdx];
                RequestSelectEntityTarget(hit.EntityObjectIndex, hit.DisplayName, tbx, tbz);
                return string.Empty;
            }

            // 2. 否则标记为定点炮击坐标
            Vector3 worldPoint = _linkedRadar.RadarNormalizedToWorldPoint(nx, nz, activeRange);
            float flatDist = Vector2.Distance(
                new Vector2(_linkedRadar.transform.position.x, _linkedRadar.transform.position.z),
                new Vector2(worldPoint.x, worldPoint.z));
            string coordLabel = string.Empty;
            RequestSelectWorldPosTarget(worldPoint, tbx, tbz);
            return string.Empty;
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
                : string.Empty;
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
                return string.Empty;
            }

            RecieverFrequency curMatch = _linkedRadar.GetCurrentMatchingVanillaFrequency();
            int curIdx = curMatch != null ? unlocked.IndexOf(curMatch) : -1;
            int nextIdx = curIdx < 0
                ? 0
                : (curIdx + (reverse ? unlocked.Count - 1 : 1)) % unlocked.Count;
            RecieverFrequency target = unlocked[nextIdx];
            SendRadarFrequency(target.numbers);
            return string.Empty;
        }

        private string SetRadarMode(RadarDisplayMode mode, string cnName)
        {
            if (_linkedRadar == null) return string.Empty;
            Dictionary<string, string> args = new Dictionary<string, string>(StringComparer.Ordinal);
            args["mode"] = ((int)mode).ToString(CultureInfo.InvariantCulture);
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(_linkedRadar, "set_mode", args, out fb);
            RedrawMainScopeTexture();
            return string.Empty;
        }

        public string HandleLeftScreenClick(float normY, bool shiftHeld)
        {
            if (!IsRunning)
            {
                PlayControlAudio("LeftScreen", false);
                return string.Empty;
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
                return string.Empty;
            }
            PlayControlAudio("RightScreen", true);

            if (_rightPage == RightMfdPage.BioList)
            {
                if (!IsDataLinkActive) return string.Empty;
                List<RadarBioContact> filtered = GetFilteredBioContacts();
                if (filtered.Count == 0) return string.Empty;
                // 生物列表区域 normY 大致在 0.16 .. 0.84 之间，共最多 6 行
                int row = Mathf.FloorToInt(((normY - 0.16f) / 0.68f) * 6f);
                row = Mathf.Clamp(row, 0, filtered.Count - 1);
                return SelectBioContact(filtered[row], row + 1, filtered.Count);
            }

            if (_rightPage == RightMfdPage.GunBay)
            {
                List<CationCannonNode> cannons = GetShipCannonsSnapshot();
                if (cannons.Count == 0) return string.Empty;
                int row = Mathf.FloorToInt(((normY - 0.18f) / 0.64f) * 4f);
                row = Mathf.Clamp(row, 0, cannons.Count - 1);
                string fb = RequestSelectCannonRow(cannons, row, shiftHeld);
                if (shiftHeld)
                {
                    return !string.IsNullOrEmpty(fb)
                        ? fb
                        : string.Empty;
                }
                return string.Empty;
            }

            // 火控页：点下半区直接选择对应炮塔，点上半区轮换到生物列表页
            if (normY >= 0.50f)
            {
                List<CationCannonNode> cannons = GetShipCannonsSnapshot();
                if (cannons.Count > 0)
                {
                    int row = Mathf.FloorToInt(((normY - 0.50f) / 0.36f) * 4f);
                    row = Mathf.Clamp(row, 0, cannons.Count - 1);
                    RequestSelectCannonRow(cannons, row, false);
                    return string.Empty;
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

private string ExecuteFleetBreakerResetHost()
        {
            int resetCount = 0;
            List<DeckCableNode> cables = PowerGridManager.GetNodesSnapshot<DeckCableNode>();
            for (int i = 0; i < cables.Count; i++)
            {
                if (cables[i] != null && cables[i].PowerState == CablePowerState.Tripped)
                {
                    string msg;
                    if (IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromNode(cables[i]), out msg))
                    {
                        resetCount++;
                    }
                }
            }
            List<PrototypeGeneratorAnimator> gens = PowerGridManager.GetNodesSnapshot<PrototypeGeneratorAnimator>();
            for (int i = 0; i < gens.Count; i++)
            {
                if (gens[i] != null)
                {
                    PowerEndpoint ep = PowerEndpoint.FromNode(gens[i]);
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
            List<BatteryBankNode> banks = PowerGridManager.GetNodesSnapshot<BatteryBankNode>();
            for (int i = 0; i < banks.Count; i++)
            {
                if (banks[i] != null)
                {
                    PowerEndpoint ep = PowerEndpoint.FromNode(banks[i]);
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
                ? string.Empty
                : string.Empty;
        }

        private string ExecuteFleetLightsToggleHost()
        {
            List<IndustrialLampNode> lamps = PowerGridManager.GetNodesSnapshot<IndustrialLampNode>();
            int placedCount = 0;
            bool anyOff = false;
            for (int i = 0; i < lamps.Count; i++)
            {
                if (lamps[i] == null || !lamps[i].IsPlaced) continue;
                placedCount++;
                if (!lamps[i].IsSwitchOn) anyOff = true;
            }
            if (placedCount == 0) return string.Empty;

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
                ? string.Empty
                : string.Empty;
        }

        private string ExecuteFleetEnginesCycleHost()
        {
            List<ElectricEngineNode> engines = PowerGridManager.GetNodesSnapshot<ElectricEngineNode>();
            int placedCount = 0;
            int onCount = 0;
            int forwardOnCount = 0;
            for (int i = 0; i < engines.Count; i++)
            {
                ElectricEngineNode eng = engines[i];
                if (eng == null || !eng.IsPlaced) continue;
                placedCount++;
                if (eng.IsSwitchOn)
                {
                    onCount++;
                    if (eng.IsForward) forwardOnCount++;
                }
            }
            if (placedCount == 0) return string.Empty;

            // 三态循环：停止 -> 前进 -> 倒车 -> 停止
            bool targetOn;
            bool targetForward = true;
            string statusCode;
            if (onCount == 0)
            {
                targetOn = true;
                targetForward = true;
                statusCode = "DIR: FWD";
            }
            else if (forwardOnCount >= (onCount + 1) / 2)
            {
                targetOn = true;
                targetForward = false;
                statusCode = "DIR: REV";
            }
            else
            {
                targetOn = false;
                statusCode = "ENG STOP";
            }

            for (int i = 0; i < engines.Count; i++)
            {
                ElectricEngineNode eng = engines[i];
                if (eng == null || !eng.IsPlaced) continue;
                string fb;
                if (targetOn)
                {
                    if (eng.IsForward != targetForward)
                    {
                        IndustrialNetworkSync.RequestMachineCommand(eng, "reverse", null, out fb);
                    }
                    if (!eng.IsSwitchOn)
                    {
                        IndustrialNetworkSync.RequestMachineCommand(eng, "toggle", null, out fb);
                    }
                }
                else
                {
                    if (eng.IsSwitchOn)
                    {
                        IndustrialNetworkSync.RequestMachineCommand(eng, "toggle", null, out fb);
                    }
                }
            }

            SetLeftShortStatus(statusCode);
            RedrawLeftNavTexture();
            return string.Empty;
        }

        private string ExecuteFleetEnginesToggleHost()
        {
            List<ElectricEngineNode> engines = PowerGridManager.GetNodesSnapshot<ElectricEngineNode>();
            int placedCount = 0;
            bool anyStopped = false;
            for (int i = 0; i < engines.Count; i++)
            {
                if (engines[i] == null || !engines[i].IsPlaced) continue;
                placedCount++;
                if (!engines[i].IsSwitchOn) anyStopped = true;
            }
            if (placedCount == 0) return string.Empty;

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
                ? string.Empty
                : string.Empty;
        }

        private string ExecuteFleetEnginesReverseHost()
        {
            List<ElectricEngineNode> engines = PowerGridManager.GetNodesSnapshot<ElectricEngineNode>();
            int placedCount = 0;
            int forwardCount = 0;
            for (int i = 0; i < engines.Count; i++)
            {
                if (engines[i] == null || !engines[i].IsPlaced) continue;
                placedCount++;
                if (engines[i].IsForward) forwardCount++;
            }
            if (placedCount == 0) return string.Empty;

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
                ? string.Empty
                : string.Empty;
        }

        public static void GetRemoteAnchorSummary(out int total, out int downCount, out int movingCount)
        {
            total = 0;
            downCount = 0;
            movingCount = 0;
            Raft raft = ComponentManager<Raft>.Value;
            if (raft == null || raft.remoteAnchors == null)
            {
                return;
            }
            for (int i = 0; i < raft.remoteAnchors.Count; i++)
            {
                Anchor_Stationary anchor = raft.remoteAnchors[i];
                if (anchor == null) continue;
                total++;
                if (anchor.AtBottom || anchor.DroppingAnchor)
                {
                    downCount++;
                }
                if (!anchor.CanUse)
                {
                    movingCount++;
                }
            }
        }

        public bool IsRemoteAnchorDown
        {
            get
            {
                int total, downCount, movingCount;
                GetRemoteAnchorSummary(out total, out downCount, out movingCount);
                return total > 0 && downCount > 0;
            }
        }

        private string ExecuteFleetAnchorToggleHost()
        {
            Raft raft = ComponentManager<Raft>.Value;
            if (raft == null || raft.remoteAnchors == null || raft.remoteAnchors.Count == 0)
            {
                SetLeftShortStatus("NO ANCHOR");
                RedrawLeftNavTexture();
                return string.Empty;
            }

            int total, downCount, movingCount;
            GetRemoteAnchorSummary(out total, out downCount, out movingCount);
            if (total == 0)
            {
                SetLeftShortStatus("NO ANCHOR");
                RedrawLeftNavTexture();
                return string.Empty;
            }

            bool wantDown = (downCount == 0);
            int triggered = 0;
            Raft_Network net = ComponentManager<Raft_Network>.Value;

            for (int i = 0; i < raft.remoteAnchors.Count; i++)
            {
                Anchor_Stationary anchor = raft.remoteAnchors[i];
                if (anchor == null || !anchor.CanUse) continue;

                bool isDown = anchor.AtBottom || anchor.DroppingAnchor;
                if (isDown == wantDown) continue;

                if (GameReflection.AnchorStationaryUse != null)
                {
                    if (net != null && Raft_Network.IsHost)
                    {
                        Message_NetworkBehaviour msg = new Message_NetworkBehaviour(Messages.StationaryAnchorUse, anchor);
                        net.RPC(msg, Target.Other, Steamworks.EP2PSend.k_EP2PSendReliable, NetworkChannel.Channel_Game);
                    }
                    GameReflection.AnchorStationaryUse.Invoke(anchor, null);
                    triggered++;
                }
            }

            if (triggered == 0)
            {
                SetLeftShortStatus("ANCHOR BUSY");
                RedrawLeftNavTexture();
                return string.Empty;
            }

            // 同步已放置的原版引擎控制器（EngineControls）锚杆状态，保持双端视觉一致
            if (EngineControls.AllEngineControls != null && GameReflection.EngineControlsSetAnchorState != null)
            {
                for (int i = 0; i < EngineControls.AllEngineControls.Count; i++)
                {
                    EngineControls ec = EngineControls.AllEngineControls[i];
                    if (ec != null)
                    {
                        GameReflection.EngineControlsSetAnchorState.Invoke(ec, new object[] { wantDown });
                    }
                }
            }

            SetLeftShortStatus(wantDown ? "ANCHOR DOWN" : "ANCHOR UP");
            RedrawLeftNavTexture();
            return string.Empty;
        }

        private string ExecuteCannonPowerToggleHost(bool forceAll)
        {
            List<CationCannonNode> cannons = GetShipCannonsSnapshot();
            if (cannons.Count == 0) return string.Empty;

            int selIdx = ResolveSelectedCannonIndex(cannons);
            if (!forceAll && selIdx >= 0 && selIdx < cannons.Count)
            {
                CationCannonNode c = cannons[selIdx];
                if (c == null) return string.Empty;
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(c, "toggle", null, out fb);
                SetFireShortStatus(c.IsSwitchOn ? "GUN ON" : "GUN OFF");
                RedrawRightFireTexture();
                return string.Empty;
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
                ? string.Empty
                : string.Empty;
        }

        private void SetLeftShortStatus(string text)
        {
            _leftShortStatus = text;
            _leftStatusTimer = 3.5f;
            _leftStatusSeq++;
        }

        private List<RadarShipContact> GetInRangeShipContacts()
        {
            List<RadarShipContact> result = new List<RadarShipContact>();
            if (_linkedRadar == null)
            {
                return result;
            }
            float activeRange = GetEffectiveScopeRange();
            List<RadarShipContact> ships = _linkedRadar.ShipContacts;
            for (int i = 0; i < ships.Count; i++)
            {
                if (ships[i].Distance <= activeRange)
                {
                    result.Add(ships[i]);
                }
            }
            return result;
        }

        private string LockNearestHostileOrBio()
        {
            if (!IsDataLinkActive) return string.Empty;
            List<RadarShipContact> ships = GetInRangeShipContacts();
            List<RadarBioContact> bios = GetFilteredBioContacts();

            // 优先级：首领 Boss -> 最近船体目标 -> 敌对生物 -> 其余生物
            for (int i = 0; i < bios.Count; i++)
            {
                if (bios[i].Category == RadarBioCategory.Boss)
                {
                    return SelectBioContact(bios[i], i + 1, bios.Count);
                }
            }
            if (ships.Count > 0)
            {
                RadarShipContact s = ships[0];
                RequestSelectShipTarget(s.ShipId, s.DisplayName, 38f, -45f);
                return string.Empty;
            }
            if (bios.Count == 0)
            {
                return string.Empty;
            }

            int pick = 0;
            for (int i = 0; i < bios.Count; i++)
            {
                if (bios[i].Category == RadarBioCategory.Hostile)
                {
                    pick = i;
                    break;
                }
            }
            return SelectBioContact(bios[pick], pick + 1, bios.Count);
        }

        private string CycleBioTarget(int delta)
        {
            if (!IsDataLinkActive) return string.Empty;
            List<RadarShipContact> ships = GetInRangeShipContacts();
            List<RadarBioContact> bios = GetFilteredBioContacts();
            int total = ships.Count + bios.Count;
            if (total == 0)
            {
                if (_hasSelectedEntity || _hasSelectedShip)
                {
                    string fb;
                    IndustrialNetworkSync.RequestMachineCommand(this, "clear_target", null, out fb);
                }
                return string.Empty;
            }

            int curIdx = -1;
            if (_hasSelectedShip)
            {
                for (int i = 0; i < ships.Count; i++)
                {
                    if (ships[i].ShipId == _selectedShipId)
                    {
                        curIdx = i;
                        break;
                    }
                }
            }
            else if (_hasSelectedEntity)
            {
                for (int i = 0; i < bios.Count; i++)
                {
                    if (bios[i].EntityObjectIndex == _selectedEntityIndex)
                    {
                        curIdx = ships.Count + i;
                        break;
                    }
                }
            }

            int nextIdx = curIdx < 0
                ? (delta >= 0 ? 0 : total - 1)
                : (curIdx + delta + total) % total;

            if (nextIdx < ships.Count)
            {
                RadarShipContact s = ships[nextIdx];
                RequestSelectShipTarget(s.ShipId, s.DisplayName, 38f, -45f);
                return string.Empty;
            }
            int bioIdx = nextIdx - ships.Count;
            return SelectBioContact(bios[bioIdx], bioIdx + 1, bios.Count);
        }

        private string SelectBioContact(RadarBioContact bio, int oneBasedIdx, int total)
        {
            RequestSelectEntityTarget(bio.EntityObjectIndex, bio.DisplayName, 38f, -45f);
            return string.Empty;
        }

        private void SyncCannonTrackingTargets()
        {
            List<CationCannonNode> cannons = GetShipCannonsSnapshot();
            if (cannons.Count == 0)
            {
                return;
            }

            int selIdx = ResolveSelectedCannonIndex(cannons);
            bool hasSpecificCannon = selIdx >= 0 && selIdx < cannons.Count;
            bool hasTarget = _hasSelectedEntity || _hasSelectedShip || _hasMarkedWorldPos;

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
                else if (_hasSelectedShip)
                {
                    c.RequestTrackShip(_selectedShipId, _selectedShipName);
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
                return string.Empty;
            }
            if (!IsDataLinkActive)
            {
                SetFireShortStatus("NO LINK");
                RedrawRightFireTexture();
                return string.Empty;
            }
            if (!_hasSelectedEntity && !_hasSelectedShip && !_hasMarkedWorldPos)
            {
                SetFireShortStatus("NO TARGET");
                RedrawRightFireTexture();
                return string.Empty;
            }

            List<CationCannonNode> cannons = GetShipCannonsSnapshot();
            if (cannons.Count == 0)
            {
                SetFireShortStatus("NO GUNS");
                RedrawRightFireTexture();
                return string.Empty;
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
                return string.Empty;
            }

            if (!salvoAll && selIdx >= 0 && selIdx < cannons.Count)
            {
                CationCannonNode chosen = cannons[selIdx];
                string status = !string.IsNullOrEmpty(lastFb)
                    ? lastFb
                    : DiagnoseCannonNotReadyStatus(chosen);
                SetFireShortStatus(status);
                RedrawRightFireTexture();
                return string.Empty;
            }

            if (lastFb == "TGT LOST" || lastFb == "OUT RANGE" || lastFb == "ARC BLOCKED")
            {
                SetFireShortStatus(lastFb);
                RedrawRightFireTexture();
                return string.Empty;
            }

            bool hasNoPipeCannon = false;
            bool hasNoWaterCannon = false;
            bool hasBusyCannon = false;
            bool hasChargingCannon = false;
            bool hasTrippedCannon = false;
            bool hasNoPowerCannon = false;
            for (int i = 0; i < cannons.Count; i++)
            {
                CationCannonNode c = cannons[i];
                if (c == null) continue;
                if (c.IsSwitchOn && c.IsPowered && !c.IsGridTripped)
                {
                    if (c.Phase != CationCannonPhase.Idle)
                    {
                        hasBusyCannon = true;
                    }
                    else if (c.CapacitorCharge >= 0.999f && !c.HasFreshWaterForShot)
                    {
                        hasNoWaterCannon = true;
                        if (!c.IsWaterPipeConnected) hasNoPipeCannon = true;
                    }
                    else if (c.CapacitorCharge < 0.999f)
                    {
                        hasChargingCannon = true;
                    }
                }
                else if (c.IsGridTripped)
                {
                    hasTrippedCannon = true;
                }
                else if (c.IsSwitchOn && !c.IsPowered)
                {
                    hasNoPowerCannon = true;
                }
            }

            if (hasNoWaterCannon)
            {
                SetFireShortStatus(hasNoPipeCannon ? "NO PIPE" : "NO WATER");
            }
            else if (hasBusyCannon)
            {
                SetFireShortStatus("BUSY");
            }
            else if (hasChargingCannon)
            {
                SetFireShortStatus("CHARGING");
            }
            else if (hasTrippedCannon)
            {
                SetFireShortStatus("GRID TRIP");
            }
            else if (hasNoPowerCannon)
            {
                SetFireShortStatus("NO POWER");
            }
            else
            {
                SetFireShortStatus("GUN OFF");
            }

            RedrawRightFireTexture();
            return string.Empty;
        }

        private static string DiagnoseCannonNotReadyStatus(CationCannonNode c)
        {
            if (c == null || !c.IsSwitchOn) return "GUN OFF";
            if (c.IsGridTripped) return "GRID TRIP";
            if (!c.IsPowered) return "NO POWER";
            if (c.Phase != CationCannonPhase.Idle) return "BUSY";
            if (c.CapacitorCharge < 0.999f) return "CHARGING";
            if (c.RequiresFreshWater && !c.HasFreshWaterForShot)
            {
                return c.IsWaterPipeConnected ? "NO WATER" : "NO PIPE";
            }
            return "CHARGING";
        }

        private bool FireOneCannon(CationCannonNode cannon, out string fb)
        {
            if (_hasSelectedEntity)
            {
                return cannon.RequestFireAtEntity(_selectedEntityIndex, _selectedEntityName, out fb);
            }
            if (_hasSelectedShip)
            {
                return cannon.RequestFireAtShip(_selectedShipId, _selectedShipName, out fb);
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

private static string GetModeCnName(RadarDisplayMode m)
        {
            switch (m)
            {
                case RadarDisplayMode.IslandNav: return string.Empty;
                case RadarDisplayMode.BioTrack: return string.Empty;
                case RadarDisplayMode.Terrain: return string.Empty;
                default: return string.Empty;
            }
        }
    }
}
