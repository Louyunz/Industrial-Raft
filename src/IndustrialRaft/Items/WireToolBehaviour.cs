using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// 铜导线手持与接线工具逻辑：
    /// 左键先后点击两个端点（发电机 / 风力涡轮机电池槽 / 用电器电池槽）完成连线；
    /// 右键取消当前拉线，或拆除准星所指端点上的已连接电线并返还物品。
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
                    ShowToast("请对准目标发电机或用电器电池槽左键连接（右键取消）");
                }
                else
                {
                    ShowToast("电线：对准发电机或用电器电池槽左键选择起点");
                }
                return;
            }

            if (!_hasStartEndpoint)
            {
                _startEndpoint = aimed;
                _hasStartEndpoint = true;
                EnsurePreviewWire();
                ShowToast("已选起点：" + aimed.GetDisplayName() + "（左键选终点 / 右键取消）");
                return;
            }

            if (!_startEndpoint.IsValid)
            {
                CancelSelection();
                return;
            }

            string msg;
            if (PowerGridManager.Connect(_startEndpoint, aimed, out msg))
            {
                if (!Cheat.UseGodMode && _playerNetwork.Inventory != null)
                {
                    _playerNetwork.Inventory.RemoveItem(PluginInfo.ItemNameCopperWire, 1);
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

            // 右键：若正在拉线则取消；否则拆除当前指向端点上的电线并返还
            if (MyInput.GetButtonDown("RMB"))
            {
                if (_hasStartEndpoint)
                {
                    CancelSelection();
                    ShowToast("已取消当前拉线");
                }
                else if (hasAimed)
                {
                    int removed = PowerGridManager.DisconnectAllFrom(aimed);
                    if (removed > 0)
                    {
                        if (!Cheat.UseGodMode && _playerNetwork.Inventory != null)
                        {
                            _playerNetwork.Inventory.AddItem(PluginInfo.ItemNameCopperWire, removed);
                        }
                        ShowToast(string.Format("已拆除 {0} 根电线并返还到背包", removed));
                    }
                    else
                    {
                        ShowToast("该端点当前没有连接的电线");
                    }
                }
            }

            // 更新实时拉线预览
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
                        ? cam.transform.position + cam.transform.forward * 2.5f
                        : _startEndpoint.GetWorldCenter();

                    bool canConnect = hasAimed && !aimed.Equals(_startEndpoint)
                        && Vector3.Distance(_startEndpoint.GetWorldCenter(), aimed.GetWorldCenter()) <= PowerGridManager.MaxWireLength;

                    _previewWire.UpdatePreview(
                        _startEndpoint,
                        hasAimed ? (PowerEndpoint?)aimed : null,
                        fallbackPt,
                        canConnect);
                }
            }

            // 更新屏幕下方操作提示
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
                    prompt = string.Format("左键连接到 [{0}] ({1:0.1}m) / 右键取消", aimed.GetDisplayName(), dist);
                }
                else
                {
                    prompt = string.Format("拉线中：起点 [{0}] -> 请瞄准目标端点 / 右键取消", _startEndpoint.GetDisplayName());
                }
                _playerNetwork.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (hasAimed)
            {
                string extra = PowerGridManager.HasAnyWire(aimed) ? " / 右键拆线" : string.Empty;
                string prompt = string.Format("电线：左键选择起点 [{0}]{1}", aimed.GetDisplayName(), extra);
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
            RaycastHit[] hits = Physics.RaycastAll(ray, 6.0f, mask, QueryTriggerInteraction.Collide);

            Battery nearestBattery = null;
            float nearestBatDist = float.MaxValue;
            PrototypeGeneratorAnimator nearestGen = null;
            float nearestGenDist = float.MaxValue;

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
                if (bat != null && hits[i].distance < nearestBatDist)
                {
                    nearestBatDist = hits[i].distance;
                    nearestBattery = bat;
                }

                PrototypeGeneratorAnimator gen = col.GetComponentInParent<PrototypeGeneratorAnimator>();
                if (gen != null && hits[i].distance < nearestGenDist)
                {
                    nearestGenDist = hits[i].distance;
                    nearestGen = gen;
                }
            }

            if (nearestBattery != null && (nearestGen == null || nearestBatDist <= nearestGenDist))
            {
                endpoint = PowerEndpoint.FromBattery(nearestBattery);
                return true;
            }

            if (nearestGen != null)
            {
                endpoint = PowerEndpoint.FromGenerator(nearestGen);
                return true;
            }

            return false;
        }
    }
}
