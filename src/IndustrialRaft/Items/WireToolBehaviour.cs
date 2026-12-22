using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Patches;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// 末端电缆连接头手持与接线工具逻辑：
    /// 左键先后点击甲板电缆接线盒与附近的用电器电池充电座（或发电机）完成末端接入；
    /// 右键取消当前拉线，或拆除准星所指端点上的连接头并返还物品。
    /// </summary>
    public class WireToolBehaviour : MonoBehaviour
    {
        private Network_Player _playerNetwork;
        private bool _hasStartEndpoint;
        private PowerEndpoint _startEndpoint;
        private PowerWireVisual _previewWire;

        private bool _showingHoverPrompt;

        private void Awake()
        {
            _playerNetwork = GetComponentInParent<Network_Player>();
        }

        public void OnSelect()
        {
            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            CancelSelection();
            EnsurePreviewWire();
        }

        public void OnDeSelect()
        {
            CancelSelection();
            ClearPrompt();
        }

        private void OnDestroy()
        {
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

        private void CancelSelection()
        {
            _hasStartEndpoint = false;
            _startEndpoint = default(PowerEndpoint);
            if (_previewWire != null)
            {
                _previewWire.gameObject.SetActive(false);
            }
        }

        public void OnUse()
        {
            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer || CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            PowerEndpoint aimed;
            if (!TryRaycastEndpoint(out aimed))
            {
                return;
            }

            if (!_hasStartEndpoint)
            {
                if (aimed.Kind == PowerEndpointKind.Battery && !BatteryPowerPatches.IsConnectorInstalled(aimed.Battery))
                {
                    return;
                }
                _startEndpoint = aimed;
                _hasStartEndpoint = true;
                EnsurePreviewWire();
                return;
            }

            if (!_startEndpoint.IsValid)
            {
                CancelSelection();
                return;
            }

            string msg;
            if (IndustrialNetworkSync.RequestConnectLink(_startEndpoint, aimed, out msg))
            {
                if (!Cheat.UseGodMode && _playerNetwork.Inventory != null)
                {
                    _playerNetwork.Inventory.RemoveItem(PluginInfo.ItemNameCableConnector, 1);
                }
                CancelSelection();
            }
        }

        private void Update()
        {
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer)
            {
                return;
            }

            if (CanvasHelper.ActiveMenu != MenuType.None)
            {
                if (_previewWire != null)
                {
                    _previewWire.gameObject.SetActive(false);
                }
                return;
            }

            PowerEndpoint aimed;
            bool hasAimed = TryRaycastEndpoint(out aimed);

            if (MyInput.GetButtonDown("RMB"))
            {
                if (_hasStartEndpoint)
                {
                    CancelSelection();
                }
                else if (hasAimed)
                {
                    int removed = IndustrialNetworkSync.RequestDisconnectAll(aimed);
                    if (removed > 0 && !Cheat.UseGodMode && _playerNetwork.Inventory != null)
                    {
                        _playerNetwork.Inventory.AddItem(PluginInfo.ItemNameCableConnector, removed);
                    }
                }
            }

            if (_hasStartEndpoint)
            {
                if (!_startEndpoint.IsValid)
                {
                    CancelSelection();
                }
                else
                {
                    EnsurePreviewWire();
                    Camera cam = _playerNetwork.Camera != null ? _playerNetwork.Camera : Helper.MainCamera;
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
            }

            UpdateHudPrompt(hasAimed, aimed);
        }

        private void UpdateHudPrompt(bool hasAimed, PowerEndpoint aimed)
        {
            if (_playerNetwork == null || _playerNetwork.canvas == null || _playerNetwork.canvas.displayTextManager == null)
            {
                return;
            }

            if (_hasStartEndpoint)
            {
                string prompt = (hasAimed && !aimed.Equals(_startEndpoint))
                    ? LocalizationStore.T("hud.tool.wire.prompt_connect")
                    : LocalizationStore.T("hud.tool.wire.prompt_aim_end");
                _playerNetwork.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (hasAimed)
            {
                // 未放入连接头的原版电池槽交由原版 Battery.OnIsRayed() 显示 [E] 放置 电缆连接头 提示，不覆盖其 HUD
                if (aimed.Kind == PowerEndpointKind.Battery && !BatteryPowerPatches.IsConnectorInstalled(aimed.Battery))
                {
                    _showingHoverPrompt = false;
                    return;
                }

                string extra = PowerGridManager.HasAnyWire(aimed)
                    ? LocalizationStore.T("hud.tool.wire.prompt_rmb_remove_suffix")
                    : string.Empty;
                string prompt = LocalizationStore.T("hud.tool.wire.prompt_select_start", extra);
                _playerNetwork.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (_showingHoverPrompt)
            {
                ClearPrompt();
            }
        }

        private void ClearPrompt()
        {
            _showingHoverPrompt = false;
            if (_playerNetwork != null && _playerNetwork.canvas != null && _playerNetwork.canvas.displayTextManager != null)
            {
                _playerNetwork.canvas.displayTextManager.HideDisplayTexts();
            }
        }

private bool TryRaycastEndpoint(out PowerEndpoint endpoint)
        {
            endpoint = default(PowerEndpoint);
            Camera cam = _playerNetwork != null && _playerNetwork.Camera != null ? _playerNetwork.Camera : Helper.MainCamera;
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

                BatteryBankNode bank = col.GetComponentInParent<BatteryBankNode>();
                if (bank != null && bank.IsPlaced && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = PowerEndpoint.FromBatteryBank(bank);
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
