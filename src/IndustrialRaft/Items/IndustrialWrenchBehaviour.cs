using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// 工业扳手手持与使用逻辑：
    /// 挂在 UseItemController 注册的 ItemConnection.obj 上，响应 OnSelect / OnUse / OnDeSelect。
    /// </summary>
    public class IndustrialWrenchBehaviour : MonoBehaviour
    {
        public Transform visualRoot;

        private Network_Player _playerNetwork;
        private float _swingTimer;
        private const float SwingDuration = 0.22f;
        private float _toastTimer;
        private string _toastText;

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
            _swingTimer = 0f;
            if (visualRoot != null)
            {
                visualRoot.localRotation = Quaternion.identity;
            }
        }

        public void OnDeSelect()
        {
            _toastTimer = 0f;
            if (_playerNetwork != null && _playerNetwork.IsLocalPlayer && _playerNetwork.canvas != null && _playerNetwork.canvas.displayTextManager != null)
            {
                _playerNetwork.canvas.displayTextManager.HideDisplayTexts();
            }
        }

        public void OnUse()
        {
            _swingTimer = SwingDuration;

            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer)
            {
                return;
            }

            Camera cam = _playerNetwork.Camera != null ? _playerNetwork.Camera : Helper.MainCamera;
            if (cam == null)
            {
                return;
            }

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            int hitMask = LayerMasks.MASK_Block.value | LayerMasks.MASK_RaycastInteractable.value | (1 << 0);
            RaycastHit[] hits = Physics.RaycastAll(ray, 5.5f, hitMask, QueryTriggerInteraction.Collide);

            IWrenchInteractable nearestTarget = null;
            Battery nearestBattery = null;
            float nearestDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || hits[i].distance >= nearestDist)
                {
                    continue;
                }

                IWrenchInteractable target = col.GetComponentInParent<IWrenchInteractable>();
                if (target != null && target.IsWrenchTargetActive)
                {
                    nearestDist = hits[i].distance;
                    nearestTarget = target;
                    nearestBattery = null;
                    continue;
                }

                Battery bat = col.GetComponent<Battery>();
                if (bat == null)
                {
                    bat = col.GetComponentInParent<Battery>();
                }
                if (bat != null)
                {
                    nearestDist = hits[i].distance;
                    nearestTarget = null;
                    nearestBattery = bat;
                }
            }

            if (nearestTarget != null)
            {
                string toast;
                if (nearestTarget.HandleWrenchLeftClick(out toast))
                {
                    if (!string.IsNullOrEmpty(toast))
                    {
                        ShowToast(toast);
                    }
                    return;
                }
            }

            if (nearestBattery != null)
            {
                PowerEndpoint batEp = PowerEndpoint.FromBattery(nearestBattery);
                PowerGridNetworkState state = PowerGridManager.GetNetworkState(batEp);
                if (state != null)
                {
                    if (state.IsTripped)
                    {
                        ShowToast(LocalizationStore.T("hud.tool.wrench.grid_tripped",
                            batEp.GetDisplayName(), state.DemandW, state.GenerationW));
                    }
                    else
                    {
                        int pct = state.GenerationW > 0f ? Mathf.RoundToInt(Mathf.Clamp01(state.LoadRatio) * 100f) : 0;
                        ShowToast(LocalizationStore.T("hud.tool.wrench.grid_ok",
                            batEp.GetDisplayName(), state.GenerationW, state.ConsumedW, pct));
                    }
                }
                else
                {
                    ShowToast(LocalizationStore.T("hud.tool.wrench.grid_unconnected", batEp.GetDisplayName()));
                }
                return;
            }

            ShowToast(LocalizationStore.T("hud.tool.wrench.idle_hint"));
        }

        private void TryDisconnectWiresAtCursor()
        {
            Camera cam = _playerNetwork != null && _playerNetwork.Camera != null ? _playerNetwork.Camera : Helper.MainCamera;
            if (cam == null)
            {
                return;
            }

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            int hitMask = LayerMasks.MASK_RaycastInteractable.value | LayerMasks.MASK_Block.value | (1 << 0);
            RaycastHit[] hits = Physics.RaycastAll(ray, 5.5f, hitMask, QueryTriggerInteraction.Collide);

            PowerEndpoint targetEndpoint = default(PowerEndpoint);
            ConveyorBeltSpan targetBeltSpan = null;
            bool foundTarget = false;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null)
                {
                    continue;
                }
                ConveyorBeltSpan beltSpan = col.GetComponentInParent<ConveyorBeltSpan>();
                if (beltSpan != null && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    targetBeltSpan = beltSpan;
                    foundTarget = false;
                    continue;
                }
                Battery bat = col.GetComponent<Battery>();
                if (bat == null)
                {
                    bat = col.GetComponentInParent<Battery>();
                }
                if (bat != null)
                {
                    PowerEndpoint batEp = PowerEndpoint.FromBattery(bat);
                    if (PowerGridManager.HasAnyWire(batEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = batEp;
                        foundTarget = true;
                        continue;
                    }
                }
                DeckCableNode cable = col.GetComponentInParent<DeckCableNode>();
                if (cable != null && cable.IsPlaced)
                {
                    PowerEndpoint cableEp = PowerEndpoint.FromCableNode(cable);
                    if (PowerGridManager.HasAnyWire(cableEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = cableEp;
                        foundTarget = true;
                        continue;
                    }
                }
                PrototypeGeneratorAnimator gen = col.GetComponentInParent<PrototypeGeneratorAnimator>();
                if (gen != null)
                {
                    PowerEndpoint genEp = PowerEndpoint.FromGenerator(gen);
                    if (PowerGridManager.HasAnyWire(genEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = genEp;
                        foundTarget = true;
                        continue;
                    }
                }
                BatteryBankNode bank = col.GetComponentInParent<BatteryBankNode>();
                if (bank != null && bank.IsPlaced)
                {
                    PowerEndpoint bankEp = PowerEndpoint.FromBatteryBank(bank);
                    if (PowerGridManager.HasAnyWire(bankEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = bankEp;
                        foundTarget = true;
                        continue;
                    }
                }
                IndustrialLampNode lamp = col.GetComponentInParent<IndustrialLampNode>();
                if (lamp != null && lamp.IsPlaced)
                {
                    PowerEndpoint lampEp = PowerEndpoint.FromIndustrialLamp(lamp);
                    if (PowerGridManager.HasAnyWire(lampEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = lampEp;
                        foundTarget = true;
                        continue;
                    }
                }
                ElectricEngineNode engine = col.GetComponentInParent<ElectricEngineNode>();
                if (engine != null && engine.IsPlaced)
                {
                    PowerEndpoint engineEp = PowerEndpoint.FromElectricEngine(engine);
                    if (PowerGridManager.HasAnyWire(engineEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = engineEp;
                        foundTarget = true;
                        continue;
                    }
                }
                PhasedArrayRadarNode radar = col.GetComponentInParent<PhasedArrayRadarNode>();
                if (radar != null && radar.IsPlaced)
                {
                    PowerEndpoint radarEp = PowerEndpoint.FromPhasedArrayRadar(radar);
                    if (PowerGridManager.HasAnyWire(radarEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = radarEp;
                        foundTarget = true;
                        continue;
                    }
                }
                CationCannonNode cannon = col.GetComponentInParent<CationCannonNode>();
                if (cannon != null && cannon.IsPlaced)
                {
                    PowerEndpoint cannonEp = PowerEndpoint.FromCationCannon(cannon);
                    if (PowerGridManager.HasAnyWire(cannonEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = cannonEp;
                        foundTarget = true;
                        continue;
                    }
                }
                RadarTerminalNode term = col.GetComponentInParent<RadarTerminalNode>();
                if (term != null && term.IsPlaced)
                {
                    PowerEndpoint termEp = PowerEndpoint.FromRadarTerminal(term);
                    if (PowerGridManager.HasAnyWire(termEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = termEp;
                        foundTarget = true;
                        continue;
                    }
                }
                SmallSprinklerNode spr = col.GetComponentInParent<SmallSprinklerNode>();
                if (spr != null && spr.IsPlaced)
                {
                    PowerEndpoint sprEp = PowerEndpoint.FromSmallSprinkler(spr);
                    if (PowerGridManager.HasAnyWire(sprEp) && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        targetEndpoint = sprEp;
                        foundTarget = true;
                    }
                }
            }

            if (targetBeltSpan != null && !foundTarget)
            {
                System.Collections.Generic.List<int> refunded = new System.Collections.Generic.List<int>();
                if (IndustrialNetworkSync.RequestRemoveConveyorSpan(targetBeltSpan.SpanId, refunded))
                {
                    _swingTimer = SwingDuration;
                    if (_playerNetwork != null && _playerNetwork.Inventory != null)
                    {
                        _playerNetwork.Inventory.AddItem(PluginInfo.ItemNameConveyorBelt, 1);
                        for (int r = 0; r < refunded.Count; r++)
                        {
                            Item_Base it = ItemManager.GetItemByIndex(refunded[r]);
                            if (it != null) _playerNetwork.Inventory.AddItem(it.UniqueName, 1);
                        }
                    }
                    ShowToast(refunded.Count > 0
                        ? LocalizationStore.T("hud.tool.wrench.conveyor_removed_with_items", refunded.Count)
                        : LocalizationStore.T("hud.tool.wrench.conveyor_removed"));
                }
                return;
            }

            if (foundTarget)
            {
                int removed = IndustrialNetworkSync.RequestDisconnectAll(targetEndpoint);
                if (removed > 0)
                {
                    _swingTimer = SwingDuration;
                    if (_playerNetwork != null && _playerNetwork.Inventory != null)
                    {
                        _playerNetwork.Inventory.AddItem(PluginInfo.ItemNameCableConnector, removed);
                    }
                    ShowToast(LocalizationStore.T("hud.tool.wrench.connectors_removed", removed));
                }
            }
        }

        private void ShowToast(string text)
        {
            _toastText = text;
            _toastTimer = 2.2f;
            if (_playerNetwork != null && _playerNetwork.canvas != null && _playerNetwork.canvas.displayTextManager != null)
            {
                _playerNetwork.canvas.displayTextManager.ShowText(_toastText, 2, false, 0);
            }
        }

        private void Update()
        {
            if (_playerNetwork != null && _playerNetwork.IsLocalPlayer && CanvasHelper.ActiveMenu == MenuType.None && MyInput.GetButtonDown("RMB"))
            {
                TryDisconnectWiresAtCursor();
            }
            if (visualRoot != null)
            {
                if (_swingTimer > 0f)
                {
                    _swingTimer -= Time.deltaTime;
                    float t = 1f - Mathf.Clamp01(_swingTimer / SwingDuration);
                    float angle = Mathf.Sin(t * Mathf.PI) * 55f;
                    visualRoot.localRotation = Quaternion.Euler(angle, 0f, -angle * 0.25f);
                }
                else if (visualRoot.localRotation != Quaternion.identity)
                {
                    visualRoot.localRotation = Quaternion.identity;
                }
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f && _playerNetwork != null && _playerNetwork.IsLocalPlayer && _playerNetwork.canvas != null && _playerNetwork.canvas.displayTextManager != null)
                {
                    _playerNetwork.canvas.displayTextManager.HideDisplayTexts();
                }
            }
        }
    }
}
