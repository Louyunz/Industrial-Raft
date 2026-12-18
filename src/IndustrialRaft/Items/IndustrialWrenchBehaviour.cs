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
            float nearestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null)
                {
                    continue;
                }
                PrototypeGeneratorAnimator machine = col.GetComponentInParent<PrototypeGeneratorAnimator>();
                if (machine != null && hits[i].distance < nearestDist)
                {
                    nearestDist = hits[i].distance;
                    nearestMachine = machine;
                }
            }

            if (nearestMachine != null)
            {
                if (!nearestMachine.HasFuel)
                {
                    ShowToast("工业原型电机无燃料，请先对准按 E 添加木板或生物燃料");
                    return;
                }

                nearestMachine.CycleSpeedGear();
                ShowToast(nearestMachine.GetStatusLabel());
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Wrench toggled machine: " + nearestMachine.GetStatusLabel());
                }
                return;
            }

            ShowToast("工业扳手：左键调速启停 / 右键拆除设备上的电线");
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
            bool foundTarget = false;
            float bestDist = float.MaxValue;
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
                    }
                }
            }

            if (foundTarget)
            {
                int removed = PowerGridManager.DisconnectAllFrom(targetEndpoint);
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
