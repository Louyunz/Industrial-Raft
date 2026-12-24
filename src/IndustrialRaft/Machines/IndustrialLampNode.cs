using System;
using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Config;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 航海工业铁笼电灯（90006）：
    /// 1. 使用 Blender 建模的 Raft 风格航海铁笼立灯模型（拼接木底座 + 铸铁鹅颈管 + 搪瓷灯罩 + 防护铁丝笼 + 梨形爱迪生灯泡）；
    /// 2. 额定功率 15W，开启并通电时消耗电网电力并点亮暖金色点光源与发光钨丝；
    /// 3. 支持紧邻甲板电缆自动并网，也支持电缆连接头接入底座红/蓝接线柱；
    /// 4. 对准按 E 开关电灯（电网跳闸时按 E 可直接合闸复位）。
    /// </summary>
    public class IndustrialLampNode : MonoBehaviour, IRaycastable, IStatefulMachine, IWrenchInteractable, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.IndustrialLamp; } }
        public bool IsPowerNodePlaced { get { return IsPlaced; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return IsDemandingPower ? RatedPowerW : 0f; } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return transform.position + Vector3.up * 0.14f; }
        public Vector3 GetPowerCableBaseWorldPosition() { return PowerNodeGeometry.GetDefaultCableBasePosition(transform); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = transform;
            Vector3 baseOrigin = t.position + t.up * 0.070f + t.forward * 0.175f;
            posRed = baseOrigin - t.right * 0.036f;
            posBlue = baseOrigin + t.right * 0.036f;
            posJunction = baseOrigin + t.forward * 0.085f - t.up * 0.015f;
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }

        public const string TypeId = "LAMP";

        public static float RatedPowerW
        {
            get
            {
                IndustrialLampConfig cfg = GameConfigStore.GetIndustrialLampConfig();
                return cfg != null ? cfg.RatedPowerW : 0f;
            }
        }

        public static float LitLightIntensity
        {
            get
            {
                IndustrialLampConfig cfg = GameConfigStore.GetIndustrialLampConfig();
                return cfg != null ? cfg.LitLightIntensity : 0f;
            }
        }

        public Light pointLight;
        public Renderer bulbRenderer;
        public Renderer filamentRenderer;
        public Renderer shadeInnerRenderer;
        public Renderer indicatorRenderer;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _switchOn = true;
        private bool _isPowered;
        private bool _isGridTripped;

        private bool _isHovered;
        private bool _audioInitialized;
        private bool _lastAudioSwitchOn;

        public event Action OnVisualStateChanged;

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public bool IsSwitchOn
        {
            get { return _switchOn; }
        }

        public bool IsPowered
        {
            get { return _isPowered; }
        }

        public bool IsDemandingPower
        {
            get { return _isPlaced && _switchOn; }
        }

        public bool IsLit
        {
            get { return _isPlaced && _switchOn && _isPowered && !_isGridTripped; }
        }

        public bool IsGridTripped
        {
            get { return _isGridTripped; }
        }

        public void OnBlockPlacedInterface()
        {
            ActivateLamp();
        }

        public void OnBlockPlaced()
        {
            ActivateLamp();
        }

        private void ActivateLamp()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;

            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterNode(this);
            MachineStateRegistry.Register(this);

            if (RuntimeServices.HasClient)
            {
                IndustrialLampVisualPresenter presenter = gameObject.GetComponent<IndustrialLampVisualPresenter>();
                if (presenter == null)
                {
                    presenter = gameObject.AddComponent<IndustrialLampVisualPresenter>();
                }
                presenter.Bind(this);
            }

            _lastAudioSwitchOn = _switchOn;
            NotifyVisualStateChanged();
            SyncLampAudio(true);

            ModLog.Info("[IndustrialRaft] IndustrialLamp placed.");
        }

        private void OnDestroy()
        {
            RuntimeServices.Audio.ReleaseMachineAudio(this);
            if (_isPlaced)
            {
                MachineStateRegistry.Unregister(this);
                PowerGridManager.UnregisterNode(this);
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;
            if (changed)
            {
                NotifyVisualStateChanged();
            }
        }

        public void ToggleSwitch()
        {
            if (!_isPlaced)
            {
                return;
            }
            _switchOn = !_switchOn;
            PowerGridManager.RecalculatePowerGrid(0f);
            NotifyVisualStateChanged();
        }

        public void RestoreState(bool switchOn)
        {
            _switchOn = switchOn;
            NotifyVisualStateChanged();
        }

        private void NotifyVisualStateChanged()
        {
            Action handler = OnVisualStateChanged;
            if (handler != null)
            {
                handler();
            }
            if (_isPlaced && _audioInitialized)
            {
                SyncLampAudio(false);
            }
        }

        private void SyncLampAudio(bool immediateOnLoad)
        {
            if (!_isPlaced)
            {
                return;
            }
            if (_audioInitialized && !immediateOnLoad && _switchOn != _lastAudioSwitchOn)
            {
                string clip = _switchOn ? "lamp_toggle_on.wav" : "lamp_toggle_off.wav";
                RuntimeServices.Audio.PlayOneShot3D(clip, transform.position, 0.72f, 1.2f, 10.0f, 0.03f);
            }
            _lastAudioSwitchOn = _switchOn;
            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "lamp_ballast_hum.wav",
                IsLit,
                immediateOnLoad || !_audioInitialized,
                "LAMP",
                2,
                0.28f,
                0.8f,
                4.5f);
            _audioInitialized = true;
        }

        public string MachineTypeId { get { return TypeId; } }

        public Transform MachineTransform { get { return transform; } }

        public void WriteState(Dictionary<string, string> data)
        {
            data["on"] = StateCodec.FormatBool(_switchOn);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            bool on = StateCodec.GetBool(data, "on", _switchOn);
            RestoreState(on);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command == "toggle")
            {
                ToggleSwitch();
                return true;
            }
            return false;
        }

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }
            int mask = LayerMasks.MASK_RaycastInteractable.value;
            if (mask != 0)
            {
                for (int layer = 0; layer < 32; layer++)
                {
                    if ((mask & (1 << layer)) != 0)
                    {
                        interactTriggerObject.layer = layer;
                        return;
                    }
                }
            }
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnIsRayed()
        {
            if (!_isPlaced || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }

            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null)
            {
                return;
            }

            if (localPlayer.PlayerItemManager != null && localPlayer.PlayerItemManager.useItemController != null)
            {
                Item_Base inHand = localPlayer.PlayerItemManager.useItemController.GetCurrentItemInHand();
                if (inHand != null && inHand.UniqueName == PluginInfo.ItemNameCableConnector)
                {
                    return;
                }
            }

            string prompt = _switchOn
                ? LocalizationStore.T("hud.lamp.prompt_off")
                : LocalizationStore.T("hud.lamp.prompt_on");
            IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                string fb;
                IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
            }
        }

        public bool IsWrenchTargetActive
        {
            get { return _isPlaced; }
        }

        public bool HandleWrenchLeftClick(out string toastMessage)
        {
            string fb;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out fb);
            toastMessage = null;
            return true;
        }

        public void OnRayExit()
        {
            if (!_isHovered)
            {
                return;
            }
            _isHovered = false;
            RaftGameFacade.HideHud();
        }
    }
}
