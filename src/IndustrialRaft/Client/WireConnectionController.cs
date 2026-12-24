using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Patches;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client
{
    /// <summary>
    /// 客户端全局接线交互控制器（仅在 HasClient 角色下由 ClientModule 挂载，ServerOnly 零开销）：
    /// 1. 无需手持电缆连接头，准星对准已插入电池槽的电缆连接头按鼠标左键即可起线并实时预览，再左键点击目标端点完成连线（不消耗额外物品）；
    /// 2. 手持电缆连接头时也可从电缆接线盒等端点起线；
    /// 3. 右键取消拉线，或对已接线端点右键断开连线（不返还额外物品，取回连接头统一通过电池槽按 E 拿取）。
    /// </summary>
    public class WireConnectionController : MonoBehaviour
    {
        public static WireConnectionController Instance { get; private set; }

        private bool _hasStartEndpoint;
        private PowerEndpoint _startEndpoint;
        private PowerWireVisual _previewWire;
        private bool _showingHoverPrompt;

        public bool IsPullingWire
        {
            get { return _hasStartEndpoint; }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            ResetSession();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void ResetSession()
        {
            CancelSelection();
            _showingHoverPrompt = false;
            if (_previewWire != null)
            {
                Destroy(_previewWire.gameObject);
                _previewWire = null;
            }
        }

        private void EnsurePreviewWire()
        {
            if (_previewWire == null)
            {
                _previewWire = PowerWireVisual.CreatePreview(null);
            }
        }

        public void CancelSelection()
        {
            _hasStartEndpoint = false;
            _startEndpoint = default(PowerEndpoint);
            if (_previewWire != null)
            {
                _previewWire.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (RaftGameFacade.InMenuScene)
            {
                if (_hasStartEndpoint)
                {
                    CancelSelection();
                }
                return;
            }

            Network_Player player = RaftGameFacade.LocalPlayer;
            if (player == null || !player.IsLocalPlayer)
            {
                return;
            }

            if (RaftGameFacade.IsAnyMenuOpen)
            {
                if (_previewWire != null && _previewWire.gameObject.activeSelf)
                {
                    _previewWire.gameObject.SetActive(false);
                }
                return;
            }

            ItemInstance selectedItem = null;
            if (player.Inventory != null)
            {
                selectedItem = player.Inventory.GetSelectedHotbarItem();
            }
            bool holdingConnector = selectedItem != null && selectedItem.UniqueIndex == PluginInfo.ItemIndexCableConnector;
            bool holdingWrench = selectedItem != null && selectedItem.UniqueIndex == PluginInfo.ItemIndexWrench;
            bool holdingConveyor = selectedItem != null && selectedItem.UniqueIndex == PluginInfo.ItemIndexConveyorBelt;
            bool holdingMultimeter = selectedItem != null && selectedItem.UniqueIndex == PluginInfo.ItemIndexMultimeter;

            PowerEndpoint aimed;
            bool hasAimed = TryRaycastEndpoint(player, out aimed);

            bool aimedInstalledConnector = hasAimed
                && aimed.Kind == PowerEndpointKind.Battery
                && BatteryPowerPatches.IsConnectorInstalled(aimed.Battery);

            // 1. 若正在拉线，校验起点有效性
            if (_hasStartEndpoint)
            {
                bool startValid = _startEndpoint.IsValid
                    && (_startEndpoint.Kind != PowerEndpointKind.Battery
                        || BatteryPowerPatches.IsConnectorInstalled(_startEndpoint.Battery));
                if (!startValid)
                {
                    CancelSelection();
                }
            }

            // 2. 处理右键：取消拉线，或断开已安装连接头/端点的飞线（不返还物品）
            if (RaftGameFacade.IsButtonDown("RMB"))
            {
                if (_hasStartEndpoint)
                {
                    CancelSelection();
                }
                else if (hasAimed && !holdingWrench && !holdingConveyor)
                {
                    bool hasWire = PowerGridManager.HasAnyWire(aimed);
                    bool canDirectDisconnect = aimedInstalledConnector && hasWire;
                    if (canDirectDisconnect || holdingConnector)
                    {
                        IndustrialNetworkSync.RequestDisconnectAll(aimed);
                        if (hasWire)
                        {
                            RuntimeServices.Audio.PlayOneShot3D("cable_plug_disconnect.wav", aimed.GetWorldCenter(), 0.78f, 1.5f, 12f, 0.04f);
                        }
                    }
                }
            }

            // 3. 处理左键：对着已安装的电缆连接头直接起线，或在拉线中完成接入（均不消耗额外物品）
            if (RaftGameFacade.IsButtonDown("LMB"))
            {
                if (_hasStartEndpoint)
                {
                    if (hasAimed)
                    {
                        string msg;
                        if (IndustrialNetworkSync.RequestConnectLink(_startEndpoint, aimed, out msg))
                        {
                            RuntimeServices.Audio.PlayOneShot3D("cable_plug_connect.wav", aimed.GetWorldCenter(), 0.80f, 1.5f, 12f, 0.04f);
                            CancelSelection();
                        }
                    }
                }
                else if (!holdingWrench && !holdingConveyor && !holdingMultimeter)
                {
                    if (aimedInstalledConnector)
                    {
                        _startEndpoint = aimed;
                        _hasStartEndpoint = true;
                        EnsurePreviewWire();
                    }
                    else if (holdingConnector && hasAimed && aimed.Kind != PowerEndpointKind.Battery)
                    {
                        _startEndpoint = aimed;
                        _hasStartEndpoint = true;
                        EnsurePreviewWire();
                    }
                }
            }

            // 4. 更新拉线预览
            if (_hasStartEndpoint && _startEndpoint.IsValid)
            {
                EnsurePreviewWire();
                Camera cam = player.Camera != null ? player.Camera : Helper.MainCamera;
                Vector3 fallbackPt = cam != null
                    ? cam.transform.position + cam.transform.forward * 2.2f
                    : _startEndpoint.GetWorldCenter();

                bool aimedBatteryReady = aimed.Kind != PowerEndpointKind.Battery
                    || BatteryPowerPatches.IsConnectorInstalled(aimed.Battery);
                bool canConnect = hasAimed && !aimed.Equals(_startEndpoint)
                    && aimedBatteryReady
                    && Vector3.Distance(_startEndpoint.GetWorldCenter(), aimed.GetWorldCenter()) <= PowerGridManager.MaxConnectorLength;

                _previewWire.UpdatePreview(
                    _startEndpoint,
                    hasAimed ? (PowerEndpoint?)aimed : null,
                    fallbackPt,
                    canConnect);
            }

            UpdateHudPrompt(player, holdingConnector, hasAimed, aimed);
        }

        private void UpdateHudPrompt(Network_Player player, bool holdingConnector, bool hasAimed, PowerEndpoint aimed)
        {
            if (player == null || player.canvas == null || player.canvas.displayTextManager == null)
            {
                return;
            }

            if (_hasStartEndpoint)
            {
                string prompt;
                if (hasAimed && !aimed.Equals(_startEndpoint))
                {
                    prompt = LocalizationStore.T("hud.tool.wire.prompt_connect");
                }
                else
                {
                    prompt = LocalizationStore.T("hud.tool.wire.prompt_aim_end");
                }
                player.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (holdingConnector && hasAimed && aimed.Kind != PowerEndpointKind.Battery)
            {
                string extra = PowerGridManager.HasAnyWire(aimed)
                    ? LocalizationStore.T("hud.tool.wire.prompt_rmb_remove_suffix")
                    : string.Empty;
                string prompt = LocalizationStore.T("hud.tool.wire.prompt_select_start", extra);
                player.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (_showingHoverPrompt)
            {
                _showingHoverPrompt = false;
                if (!hasAimed || aimed.Kind != PowerEndpointKind.Battery)
                {
                    player.canvas.displayTextManager.HideDisplayTexts();
                }
            }
        }

        private static bool TryRaycastEndpoint(Network_Player player, out PowerEndpoint endpoint)
        {
            endpoint = default(PowerEndpoint);
            Camera cam = player != null && player.Camera != null ? player.Camera : Helper.MainCamera;
            if (cam == null)
            {
                return false;
            }

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            int mask = LayerMasks.MASK_RaycastInteractable.value | LayerMasks.MASK_Block.value | (1 << 0);
            RaycastHit[] hits = Physics.RaycastAll(ray, 5.5f, mask, QueryTriggerInteraction.Collide);

            PowerEndpoint best = default(PowerEndpoint);
            float bestDist = float.MaxValue;
            bool found = false;
            //一坨狗屎
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null)
                {
                    continue;
                }

                Battery bat = col.GetComponent<Battery>();
                if (bat == null)
                {
                    bat = col.GetComponentInParent<Battery>();
                }
                if (bat != null && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromBattery(bat);
                    found = true;
                    continue;
                }

                DeckCableNode cable = col.GetComponentInParent<DeckCableNode>();
                if (cable != null && cable.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromCableNode(cable);
                    found = true;
                    continue;
                }

                PrototypeGeneratorAnimator gen = col.GetComponentInParent<PrototypeGeneratorAnimator>();
                if (gen != null && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromGenerator(gen);
                    found = true;
                    continue;
                }

                WindTurbineNode wt = col.GetComponentInParent<WindTurbineNode>();
                if (wt != null && wt.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromWindTurbine(wt);
                    found = true;
                    continue;
                }

                SolarPanelNode sp = col.GetComponentInParent<SolarPanelNode>();
                if (sp != null && sp.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromSolarPanel(sp);
                    found = true;
                    continue;
                }

                BiofuelTurbineNode bt = col.GetComponentInParent<BiofuelTurbineNode>();
                if (bt != null && bt.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromBiofuelTurbine(bt);
                    found = true;
                    continue;
                }

                BatteryBankNode bank = col.GetComponentInParent<BatteryBankNode>();
                if (bank != null && bank.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromBatteryBank(bank);
                    found = true;
                    continue;
                }

                CapacitorBankNode cap = col.GetComponentInParent<CapacitorBankNode>();
                if (cap != null && cap.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromCapacitorBank(cap);
                    found = true;
                    continue;
                }

                IndustrialLampNode lamp = col.GetComponentInParent<IndustrialLampNode>();
                if (lamp != null && lamp.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromIndustrialLamp(lamp);
                    found = true;
                    continue;
                }

                ElectricEngineNode engine = col.GetComponentInParent<ElectricEngineNode>();
                if (engine != null && engine.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromElectricEngine(engine);
                    found = true;
                    continue;
                }

                ToolChargingStationNode station = col.GetComponentInParent<ToolChargingStationNode>();
                if (station != null && station.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromToolChargingStation(station);
                    found = true;
                    continue;
                }

                IndustrialProcessorNode proc = col.GetComponentInParent<IndustrialProcessorNode>();
                if (proc != null && proc.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromProcessor(proc);
                    found = true;
                    continue;
                }

                PhasedArrayRadarNode radar = col.GetComponentInParent<PhasedArrayRadarNode>();
                if (radar != null && radar.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromPhasedArrayRadar(radar);
                    found = true;
                    continue;
                }

                CationCannonNode cannon = col.GetComponentInParent<CationCannonNode>();
                if (cannon != null && cannon.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromCationCannon(cannon);
                    found = true;
                    continue;
                }

                RadarTerminalNode term = col.GetComponentInParent<RadarTerminalNode>();
                if (term != null && term.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromRadarTerminal(term);
                    found = true;
                    continue;
                }

                SmallSprinklerNode sprinkler = col.GetComponentInParent<SmallSprinklerNode>();
                if (sprinkler != null && sprinkler.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromSmallSprinkler(sprinkler);
                    found = true;
                    continue;
                }

                EjectionSeatNode seat = col.GetComponentInParent<EjectionSeatNode>();
                if (seat != null && seat.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromEjectionSeat(seat);
                    found = true;
                    continue;
                }

                GeneEditorNode editor = col.GetComponentInParent<GeneEditorNode>();
                if (editor != null && editor.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromGeneEditor(editor);
                    found = true;
                    continue;
                }

                SupercomputerNode supercomp = col.GetComponentInParent<SupercomputerNode>();
                if (supercomp != null && supercomp.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromSupercomputer(supercomp);
                    found = true;
                    continue;
                }

                IndustrialDesalinatorNode desal = col.GetComponentInParent<IndustrialDesalinatorNode>();
                if (desal != null && desal.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromIndustrialDesalinator(desal);
                    found = true;
                    continue;
                }

                InductionCookerNode cooker = col.GetComponentInParent<InductionCookerNode>();
                if (cooker != null && cooker.IsPlaced && cooker.IsInstalled && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromInductionCooker(cooker);
                    found = true;
                }
            }

            if (found)
            {
                endpoint = best;
                return true;
            }

            return false;
        }
    }
}
