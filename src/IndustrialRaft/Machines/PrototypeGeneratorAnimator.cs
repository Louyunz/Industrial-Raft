using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业原型电机动画与交互控制器：
    /// 1. 放置预览（Ghost）阶段保持静止；
    /// 2. 放置完成后自动启动程序化动画（旋转转子 + 往复活塞 + 发光指示灯）；
    /// 3. 预留 Unity Animator 驱动接口，后续替换为 AssetBundle 动画模型时可直接复用。
    /// </summary>
    public class PrototypeGeneratorAnimator : MonoBehaviour, IRaycastable
    {
        public Transform rotorTransform;
        public Transform pistonTransform;
        public Renderer indicatorRenderer;
        public Animator customAnimator;

        public float baseRotorSpeed = 180f;
        public float pistonAmplitude = 0.14f;
        public float pistonFrequency = 4.5f;

        private bool _isPlaced;
        private int _speedGear = 1; // 0=停止, 1=1x, 2=2x, 3=3x
        private float _animTime;
        private Vector3 _pistonBaseLocalPos;
        private bool _pistonPosCaptured;
        private Material _indicatorMatInstance;
        private bool _isHovered;

        private static readonly float[] GearMultipliers = new float[] { 0f, 1f, 2f, 3f };

        public bool IsRunning
        {
            get { return _isPlaced && _speedGear > 0; }
        }

        public int SpeedGear
        {
            get { return _speedGear; }
        }

        public float SpeedMultiplier
        {
            get { return GearMultipliers[_speedGear]; }
        }

        private void Awake()
        {
            if (pistonTransform != null)
            {
                _pistonBaseLocalPos = pistonTransform.localPosition;
                _pistonPosCaptured = true;
            }
            if (customAnimator == null)
            {
                customAnimator = GetComponentInChildren<Animator>(true);
            }
        }

        public void OnBlockPlacedInterface()
        {
            ActivateMachine();
        }

        public void OnBlockPlaced()
        {
            ActivateMachine();
        }

        private void ActivateMachine()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            if (pistonTransform != null && !_pistonPosCaptured)
            {
                _pistonBaseLocalPos = pistonTransform.localPosition;
                _pistonPosCaptured = true;
            }
            if (indicatorRenderer != null)
            {
                _indicatorMatInstance = indicatorRenderer.material;
            }
            ApplyAnimatorState();
            UpdateIndicatorVisual(0f);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] PrototypeGenerator placed and animation started.");
            }
        }

        public void TogglePower()
        {
            if (!_isPlaced)
            {
                return;
            }
            _speedGear = _speedGear == 0 ? 1 : 0;
            ApplyAnimatorState();
            UpdateIndicatorVisual(0f);
        }

        public int CycleSpeedGear()
        {
            if (!_isPlaced)
            {
                return _speedGear;
            }
            _speedGear = (_speedGear + 1) % GearMultipliers.Length;
            ApplyAnimatorState();
            UpdateIndicatorVisual(0f);
            return _speedGear;
        }

        public string GetStatusLabel()
        {
            if (_speedGear == 0)
            {
                return "工业原型电机 [已停止]";
            }
            return string.Format("工业原型电机 [运行中 {0}x]", _speedGear);
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            float speed = SpeedMultiplier;
            if (speed > 0f)
            {
                _animTime += Time.deltaTime * speed;

                if (rotorTransform != null)
                {
                    rotorTransform.Rotate(Vector3.forward, baseRotorSpeed * speed * Time.deltaTime, Space.Self);
                }

                if (pistonTransform != null)
                {
                    float offset = Mathf.Sin(_animTime * pistonFrequency) * pistonAmplitude;
                    pistonTransform.localPosition = _pistonBaseLocalPos + new Vector3(0f, offset, 0f);
                }

                UpdateIndicatorVisual(_animTime);
            }
        }

        private void ApplyAnimatorState()
        {
            if (customAnimator != null && customAnimator.runtimeAnimatorController != null)
            {
                customAnimator.SetBool("IsRunning", _speedGear > 0);
                customAnimator.SetFloat("Speed", SpeedMultiplier);
            }
        }

        private void UpdateIndicatorVisual(float time)
        {
            if (_indicatorMatInstance == null)
            {
                return;
            }
            Color baseColor;
            if (_speedGear == 0)
            {
                baseColor = new Color(0.75f, 0.16f, 0.16f, 1f);
            }
            else
            {
                float pulse = 0.65f + 0.35f * Mathf.Sin(time * 6f);
                baseColor = new Color(0.15f * pulse, 1.0f * pulse, 0.45f * pulse, 1f);
            }

            _indicatorMatInstance.color = baseColor;
            if (_indicatorMatInstance.HasProperty("_EmissionColor"))
            {
                _indicatorMatInstance.EnableKeyword("_EMISSION");
                _indicatorMatInstance.SetColor("_EmissionColor", baseColor * (_speedGear == 0 ? 0.4f : 1.5f));
            }
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnIsRayed()
        {
            if (!_isPlaced || CanvasHelper.ActiveMenu != MenuType.None)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.canvas == null || localPlayer.canvas.displayTextManager == null)
            {
                return;
            }

            string prompt = GetStatusLabel() + " - 按 E 启停 / 扳手左键调速";
            localPlayer.canvas.displayTextManager.ShowText(prompt, MyInput.Keybinds["Interact"].MainKey, 0, 0, true);

            if (MyInput.GetButtonDown("Interact"))
            {
                TogglePower();
            }
        }

        public void OnRayExit()
        {
            if (!_isHovered)
            {
                return;
            }
            _isHovered = false;
            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer != null && localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
            {
                localPlayer.canvas.displayTextManager.HideDisplayTexts();
            }
        }
    }
}
