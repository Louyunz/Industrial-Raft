using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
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

        private string _toastMessage;
        private float _toastTimer;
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
            _toastTimer = 0f;
            _toastMessage = null;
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
                if (_hasStartEndpoint)
                {
                    ShowToast("请对准附近的电池充电座、甲板电缆或发电机左键接入（右键取消）");
                }
                else
                {
                    ShowToast("电缆连接头：左键点击甲板电缆接线盒或电池充电座作为起点");
                }
                return;
            }

            if (!_hasStartEndpoint)
            {
                _startEndpoint = aimed;
                _hasStartEndpoint = true;
                EnsurePreviewWire();
                ShowToast("已选起点：" + aimed.GetDisplayName() + "（左键接入终点 / 右键取消）");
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
                ShowToast(msg);
            }
            else
            {
                ShowToast(msg);
            }
        }

        private void Update()
        {
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer)
            {
                return;
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f)
                {
                    _toastMessage = null;
                }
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
                    ShowToast("已取消当前接线");
                }
                else if (hasAimed)
                {
                    int removed = IndustrialNetworkSync.RequestDisconnectAll(aimed);
                    if (removed > 0)
                    {
                        if (!Cheat.UseGodMode && _playerNetwork.Inventory != null)
                        {
                            _playerNetwork.Inventory.AddItem(PluginInfo.ItemNameCableConnector, removed);
                        }
                        ShowToast(string.Format("已拆除 {0} 个电缆连接头并返还到背包", removed));
                    }
                    else
                    {
                        ShowToast("该端点当前没有安装连接头");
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

                    bool canConnect = hasAimed && !aimed.Equals(_startEndpoint)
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

            if (!string.IsNullOrEmpty(_toastMessage))
            {
                _playerNetwork.canvas.displayTextManager.ShowText(_toastMessage, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (_hasStartEndpoint)
            {
                string prompt;
                if (hasAimed && !aimed.Equals(_startEndpoint))
                {
                    float dist = Vector3.Distance(_startEndpoint.GetWorldCenter(), aimed.GetWorldCenter());
                    prompt = string.Format("左键接入 [{0}] ({1:0.1}m / 上限 {2:0}m) / 右键取消", aimed.GetDisplayName(), dist, PowerGridManager.MaxConnectorLength);
                }
                else
                {
                    prompt = string.Format("接线中：起点 [{0}] -> 请瞄准目标端点 / 右键取消", _startEndpoint.GetDisplayName());
                }
                _playerNetwork.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (hasAimed)
            {
                string extra = PowerGridManager.HasAnyWire(aimed) ? " / 右键拆接头" : string.Empty;
                string prompt = string.Format("电缆连接头：左键选择起点 [{0}]{1}", aimed.GetDisplayName(), extra);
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

        private void ShowToast(string text)
        {
            _toastMessage = text;
            _toastTimer = 2.4f;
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
