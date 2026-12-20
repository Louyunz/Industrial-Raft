using IndustrialRaft.Compat;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 军用相控阵雷达终端（CIC 控制台）单个物理按钮 / 旋钮 / 武器保险护罩 / MFD 边框软键 / 主 PPI 雷达屏的独立射线交互代理。
    /// 完全取代 2D 弹窗 UI：玩家在 3D 场景中直接准星对准控制台上的各个实体控件按 E（部分旋钮支持 Shift+E 反向）进行操控。
    /// </summary>
    public sealed class RadarTerminalControlNode : MonoBehaviour, IRaycastable
    {
        public string controlId;
        public RadarTerminalNode ownerTerminal;

        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        private RadarTerminalNode ResolveOwner()
        {
            if (ownerTerminal != null)
            {
                return ownerTerminal;
            }
            ownerTerminal = GetComponentInParent<RadarTerminalNode>();
            return ownerTerminal;
        }

        private void Update()
        {
            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= Time.deltaTime;
                if (_feedbackTimer <= 0f)
                {
                    _feedbackMessage = null;
                }
            }
        }

        public void OnIsRayed()
        {
            if (CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            RadarTerminalNode owner = ResolveOwner();
            if (owner == null || !owner.IsPlaced)
            {
                return;
            }

            _isHovered = true;

            if (MyInput.GetButtonDown("Interact"))
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                string fb;
                if (controlId == "PpiScreen")
                {
                    fb = HandlePpiScreenRaycastClick(owner, shiftHeld);
                }
                else if (controlId == "LeftScreen")
                {
                    fb = HandleAuxScreenRaycastClick(owner, true, shiftHeld);
                }
                else if (controlId == "RightScreen")
                {
                    fb = HandleAuxScreenRaycastClick(owner, false, shiftHeld);
                }
                else
                {
                    fb = owner.HandleControlInteract(controlId, shiftHeld);
                }

                if (!string.IsNullOrEmpty(fb))
                {
                    _feedbackMessage = fb;
                    _feedbackTimer = 1.9f;
                }
            }

            string prompt = !string.IsNullOrEmpty(_feedbackMessage)
                ? _feedbackMessage
                : owner.GetControlPrompt(controlId);
            if (!string.IsNullOrEmpty(prompt))
            {
                RaftGameFacade.ShowToast(prompt, 2);
            }
        }

        private string HandlePpiScreenRaycastClick(RadarTerminalNode owner, bool shiftHeld)
        {
            Camera cam = Helper.MainCamera;
            Collider col = GetComponent<Collider>();
            if (cam != null && col != null)
            {
                Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
                RaycastHit hit;
                if (col.Raycast(ray, out hit, 6.0f))
                {
                    // 将命中点转换到屏幕交互盒本地坐标（中心 0，宽 0.64m，高 0.54m）
                    // 注意：面向控制台 (+Z 朝向玩家) 时，玩家视野右侧对应控制台本地 -X，顶部对应 +Y
                    Vector3 localHit = transform.InverseTransformPoint(hit.point);
                    float nx = Mathf.Clamp(-localHit.x / 0.30f, -1f, 1f);
                    float nz = Mathf.Clamp(localHit.y / 0.25f, -1f, 1f);
                    return owner.HandlePpiScreenClick(nx, nz, shiftHeld);
                }
            }
            return owner.HandleControlInteract("TargetNext", shiftHeld);
        }

        private string HandleAuxScreenRaycastClick(RadarTerminalNode owner, bool isLeftScreen, bool shiftHeld)
        {
            float normY = 0.5f; // 0 = 屏幕顶部, 1 = 屏幕底部
            Camera cam = Helper.MainCamera;
            Collider col = GetComponent<Collider>();
            if (cam != null && col != null)
            {
                Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
                RaycastHit hit;
                if (col.Raycast(ray, out hit, 6.0f))
                {
                    Vector3 localHit = transform.InverseTransformPoint(hit.point);
                    // 副屏高 0.46m -> y in [-0.23, +0.23]
                    normY = Mathf.Clamp01(0.5f - (localHit.y / 0.44f));
                }
            }
            return isLeftScreen
                ? owner.HandleLeftScreenClick(normY, shiftHeld)
                : owner.HandleRightScreenClick(normY, shiftHeld);
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnRayExit()
        {
            if (_isHovered)
            {
                _isHovered = false;
                RaftGameFacade.HideHud();
            }
        }
    }
}
