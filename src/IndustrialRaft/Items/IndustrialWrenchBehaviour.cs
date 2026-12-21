using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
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

            PrototypeGeneratorAnimator nearestMachine = null;
            DeckCableNode nearestCable = null;
            Battery nearestBattery = null;
            BatteryBankNode nearestBank = null;
            IndustrialLampNode nearestLamp = null;
            ElectricEngineNode nearestEngine = null;
            PhasedArrayRadarNode nearestRadar = null;
            CationCannonNode nearestCannon = null;
            RadarTerminalNode nearestTerminal = null;
            ConveyorBeltSpan nearestBelt = null;
            ConveyorSplitterNode nearestSplitter = null;
            StorageHopperNode nearestHopper = null;
            float nearestDist = float.MaxValue;
            int nearestKind = 0; // 1=Generator, 2=Cable, 3=Battery, 4=BatteryBank, 5=IndustrialLamp, 6=ElectricEngine, 7=PhasedArrayRadar, 8=CationCannon, 9=RadarTerminal, 10=ConveyorBeltSpan, 11=ConveyorSplitter, 12=StorageHopper

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || hits[i].distance >= nearestDist)
                {
                    continue;
                }

                PrototypeGeneratorAnimator machine = col.GetComponentInParent<PrototypeGeneratorAnimator>();
                if (machine != null)
                {
                    nearestDist = hits[i].distance;
                    nearestMachine = machine;
                    nearestKind = 1;
                    continue;
                }

                DeckCableNode cable = col.GetComponentInParent<DeckCableNode>();
                if (cable != null && cable.IsPlaced)
                {
                    nearestDist = hits[i].distance;
                    nearestCable = cable;
                    nearestKind = 2;
                    continue;
                }

                BatteryBankNode bank = col.GetComponentInParent<BatteryBankNode>();
                if (bank != null && bank.IsPlaced)
                {
                    nearestDist = hits[i].distance;
                    nearestBank = bank;
                    nearestKind = 4;
                    continue;
                }

                IndustrialLampNode lamp = col.GetComponentInParent<IndustrialLampNode>();
                if (lamp != null && lamp.IsPlaced)
                {
                    nearestDist = hits[i].distance;
                    nearestLamp = lamp;
                    nearestKind = 5;
                    continue;
                }

                ElectricEngineNode engine = col.GetComponentInParent<ElectricEngineNode>();
                if (engine != null && engine.IsPlaced)
                {
                    nearestDist = hits[i].distance;
                    nearestEngine = engine;
                    nearestKind = 6;
                    continue;
                }

                PhasedArrayRadarNode radar = col.GetComponentInParent<PhasedArrayRadarNode>();
                if (radar != null && radar.IsPlaced)
                {
                    nearestDist = hits[i].distance;
                    nearestRadar = radar;
                    nearestKind = 7;
                    continue;
                }

                CationCannonNode cannon = col.GetComponentInParent<CationCannonNode>();
                if (cannon != null && cannon.IsPlaced)
                {
                    nearestDist = hits[i].distance;
                    nearestCannon = cannon;
                    nearestKind = 8;
                    continue;
                }

                RadarTerminalNode term = col.GetComponentInParent<RadarTerminalNode>();
                if (term != null && term.IsPlaced)
                {
                    nearestDist = hits[i].distance;
                    nearestTerminal = term;
                    nearestKind = 9;
                    continue;
                }

                ConveyorBeltSpan belt = col.GetComponentInParent<ConveyorBeltSpan>();
                if (belt != null)
                {
                    nearestDist = hits[i].distance;
                    nearestBelt = belt;
                    nearestKind = 10;
                    continue;
                }

                ConveyorSplitterNode splitter = col.GetComponentInParent<ConveyorSplitterNode>();
                if (splitter != null && splitter.IsPlaced)
                {
                    nearestDist = hits[i].distance;
                    nearestSplitter = splitter;
                    nearestKind = 11;
                    continue;
                }

                StorageHopperNode hopper = col.GetComponentInParent<StorageHopperNode>();
                if (hopper != null && hopper.IsPlaced)
                {
                    nearestDist = hits[i].distance;
                    nearestHopper = hopper;
                    nearestKind = 12;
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
                    nearestBattery = bat;
                    nearestKind = 3;
                }
            }

            if (nearestKind == 1 && nearestMachine != null)
            {
                if (!nearestMachine.HasFuel)
                {
                    ShowToast("工业原型电机无燃料，请先对准按 E 添加木板或生物燃料");
                    return;
                }

                string fb;
                IndustrialNetworkSync.RequestMachineCommand(nearestMachine, "cycle_gear", null, out fb);
                ShowToast(!string.IsNullOrEmpty(fb) ? fb : nearestMachine.GetStatusLabel());
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Wrench toggled machine: " + nearestMachine.GetStatusLabel());
                }
                return;
            }

            if (nearestKind == 2 && nearestCable != null)
            {
                string msg;
                IndustrialNetworkSync.RequestBreakerReset(PowerEndpoint.FromCableNode(nearestCable), out msg);
                ShowToast(msg);
                return;
            }

            if (nearestKind == 3 && nearestBattery != null)
            {
                PowerEndpoint batEp = PowerEndpoint.FromBattery(nearestBattery);
                PowerGridNetworkState state = PowerGridManager.GetNetworkState(batEp);
                if (state != null)
                {
                    if (state.IsTripped)
                    {
                        ShowToast(string.Format("{0} | ⚡ 电网过载跳闸（耗电 {1:0}W > 发电 {2:0}W，请前往发电机/储电模块/甲板电缆合闸）",
                            batEp.GetDisplayName(), state.DemandW, state.GenerationW));
                    }
                    else
                    {
                        int pct = state.GenerationW > 0f ? Mathf.RoundToInt(Mathf.Clamp01(state.LoadRatio) * 100f) : 0;
                        ShowToast(string.Format("{0} | 电网正常：发电 {1:0}W | 耗电 {2:0}W ({3}%)",
                            batEp.GetDisplayName(), state.GenerationW, state.ConsumedW, pct));
                    }
                }
                else
                {
                    ShowToast(batEp.GetDisplayName() + "（未接入电网）");
                }
                return;
            }

            if (nearestKind == 4 && nearestBank != null)
            {
                PowerEndpoint bankEp = PowerEndpoint.FromBatteryBank(nearestBank);
                PowerGridNetworkState state = PowerGridManager.GetNetworkState(bankEp);
                if (state != null && state.IsTripped)
                {
                    string msg;
                    IndustrialNetworkSync.RequestBreakerReset(bankEp, out msg);
                    ShowToast(msg);
                }
                else
                {
                    ShowToast(nearestBank.GetStatusLabel());
                }
                return;
            }

            if (nearestKind == 5 && nearestLamp != null)
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(nearestLamp, "toggle", null, out fb);
                ShowToast(!string.IsNullOrEmpty(fb) ? fb : nearestLamp.GetStatusLabel());
                return;
            }

            if (nearestKind == 6 && nearestEngine != null)
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(nearestEngine, "reverse", null, out fb);
                ShowToast(!string.IsNullOrEmpty(fb) ? fb : nearestEngine.GetStatusLabel());
                return;
            }

            if (nearestKind == 7 && nearestRadar != null)
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(nearestRadar, "toggle", null, out fb);
                ShowToast(!string.IsNullOrEmpty(fb) ? fb : nearestRadar.GetStatusLabel());
                return;
            }

            if (nearestKind == 8 && nearestCannon != null)
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(nearestCannon, "toggle", null, out fb);
                ShowToast(!string.IsNullOrEmpty(fb) ? fb : nearestCannon.GetStatusLabel());
                return;
            }

            if (nearestKind == 9 && nearestTerminal != null)
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(nearestTerminal, "toggle", null, out fb);
                ShowToast(!string.IsNullOrEmpty(fb) ? fb : nearestTerminal.GetStatusLabel());
                return;
            }

            if (nearestKind == 10 && nearestBelt != null)
            {
                string fb;
                IndustrialNetworkSync.RequestConveyorSpanCommand(nearestBelt.SpanId, "cycle_speed", null, out fb);
                ShowToast(!string.IsNullOrEmpty(fb) ? fb : nearestBelt.GetStatusLabel());
                return;
            }

            if (nearestKind == 11 && nearestSplitter != null)
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(nearestSplitter, "cycle_speed", null, out fb);
                ShowToast(!string.IsNullOrEmpty(fb) ? fb : nearestSplitter.GetStatusLabel());
                return;
            }

            if (nearestKind == 12 && nearestHopper != null)
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(nearestHopper, "cycle_speed", null, out fb);
                ShowToast(!string.IsNullOrEmpty(fb) ? fb : nearestHopper.GetStatusLabel());
                return;
            }

            ShowToast("工业扳手：左键调速/换向/查电网/合闸复位 / 右键拆除连接头");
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
                        ? string.Format("已拆除连续传送带并回收物品与 {0} 件物料", refunded.Count)
                        : "已拆除连续传送带并回收到背包");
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
                    ShowToast(string.Format("已拆除 {0} 个电缆连接头并回收到背包", removed));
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
