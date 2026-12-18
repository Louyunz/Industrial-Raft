using IndustrialRaft.Core;
using IndustrialRaft.Machines;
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

            Camera cam = _playerNetwork.Camera != null ? _playerNetwork.Camera : Camera.main;
            if (cam == null)
            {
                return;
            }

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, 5f))
            {
                PrototypeGeneratorAnimator machine = hit.collider.GetComponentInParent<PrototypeGeneratorAnimator>();
                if (machine != null)
                {
                    machine.CycleSpeedGear();
                    ShowToast(machine.GetStatusLabel());
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Wrench toggled machine: " + machine.GetStatusLabel());
                    }
                    return;
                }
            }

            ShowToast("工业扳手：对准工业机器左键可切换转速与启停");
        }

        private void ShowToast(string text)
        {
            _toastText = text;
            _toastTimer = 2.0f;
            if (_playerNetwork != null && _playerNetwork.canvas != null && _playerNetwork.canvas.displayTextManager != null)
            {
                _playerNetwork.canvas.displayTextManager.ShowText(_toastText, 2, false, 0);
            }
        }

        private void Update()
        {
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
