using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 工业控制面板独立零件的射线交互代理（由 IndustrialInstrumentAnimator 自动挂载，无需手写碰撞体）。
    /// 支持拉闸开关、急停按钮、档位旋钮、启停双键的按 E 操作，以及功率表/圆形表的准星实时读数。
    /// </summary>
    public sealed class InstrumentInteractNode : MonoBehaviour, IRaycastable
    {
        public IndustrialInstrumentAnimator.InstrumentKind instrumentKind;
        public MonoBehaviour ownerBehaviour;

        private IControllableMachine _cachedOwner;
        private bool _isHovered;
        private string _feedbackMessage;
        private float _feedbackTimer;

        private IControllableMachine ResolveOwner()
        {
            if (_cachedOwner != null)
            {
                return _cachedOwner;
            }
            if (ownerBehaviour != null)
            {
                _cachedOwner = ownerBehaviour as IControllableMachine;
                if (_cachedOwner != null)
                {
                    return _cachedOwner;
                }
            }

            MonoBehaviour[] parents = GetComponentsInParent<MonoBehaviour>(true);
            for (int i = 0; i < parents.Length; i++)
            {
                IControllableMachine cm = parents[i] as IControllableMachine;
                if (cm != null)
                {
                    _cachedOwner = cm;
                    ownerBehaviour = parents[i];
                    return cm;
                }
            }
            return null;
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

            IControllableMachine owner = ResolveOwner();
            if (owner == null)
            {
                return;
            }

            MachineTelemetry t = owner.GetTelemetry();
            if (!t.IsPlaced)
            {
                return;
            }

            Network_Player localPlayer = ComponentManager<Network_Player>.Value;
            if (localPlayer == null || localPlayer.canvas == null || localPlayer.canvas.displayTextManager == null)
            {
                return;
            }

            _isHovered = true;

            if (MyInput.GetButtonDown("Interact"))
            {
                string fb = ExecuteInteraction(owner);
                if (!string.IsNullOrEmpty(fb))
                {
                    _feedbackMessage = fb;
                    _feedbackTimer = 1.6f;
                    t = owner.GetTelemetry();
                }
            }

            if (!string.IsNullOrEmpty(_feedbackMessage))
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowPlainPrompt(_feedbackMessage, localPlayer);
                return;
            }

            bool hasInteractKey;
            string prompt = BuildPrompt(t, out hasInteractKey);
            if (hasInteractKey)
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            }
            else
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowPlainPrompt(prompt, localPlayer);
            }
        }

        private string ExecuteInteraction(IControllableMachine owner)
        {
            switch (instrumentKind)
            {
                case IndustrialInstrumentAnimator.InstrumentKind.KnifeBreaker:
                    return owner.ToggleBreaker();
                case IndustrialInstrumentAnimator.InstrumentKind.EStopButton:
                    return owner.ToggleEmergencyStop();
                case IndustrialInstrumentAnimator.InstrumentKind.RotarySwitch:
                    return owner.CycleOperatingMode();
                case IndustrialInstrumentAnimator.InstrumentKind.StartButton:
                    return owner.TriggerStartButton();
                case IndustrialInstrumentAnimator.InstrumentKind.StopButton:
                    return owner.TriggerStopButton();
                default:
                    return null;
            }
        }

        private string BuildPrompt(MachineTelemetry t, out bool hasInteractKey)
        {
            hasInteractKey = false;
            string title = string.IsNullOrEmpty(t.DisplayName) ? LocalizationStore.T("hud.common.machine_default") : t.DisplayName;
            switch (instrumentKind)
            {
                case IndustrialInstrumentAnimator.InstrumentKind.KnifeBreaker:
                    hasInteractKey = true;
                    if (t.IsTripped)
                    {
                        return t.IsBreakerClosed
                            ? LocalizationStore.T("hud.instrument.breaker_tripped_closed", title)
                            : LocalizationStore.T("hud.instrument.breaker_tripped_open", title);
                    }
                    return t.IsBreakerClosed
                        ? LocalizationStore.T("hud.instrument.breaker_closed", title)
                        : LocalizationStore.T("hud.instrument.breaker_open", title);

                case IndustrialInstrumentAnimator.InstrumentKind.EStopButton:
                    hasInteractKey = true;
                    return t.IsEStopEngaged
                        ? LocalizationStore.T("hud.instrument.estop_engaged", title)
                        : LocalizationStore.T("hud.instrument.estop_normal", title);

                case IndustrialInstrumentAnimator.InstrumentKind.RotarySwitch:
                    hasInteractKey = true;
                    return LocalizationStore.T(
                        "hud.instrument.rotary",
                        title,
                        string.IsNullOrEmpty(t.OperatingModeName) ? LocalizationStore.T("hud.instrument.mode_default") : t.OperatingModeName);

                case IndustrialInstrumentAnimator.InstrumentKind.StartButton:
                    if (t.IsEStopEngaged)
                    {
                        return LocalizationStore.T("hud.instrument.start_estop", title);
                    }
                    if (!t.IsBreakerClosed)
                    {
                        return LocalizationStore.T("hud.instrument.start_breaker_open", title);
                    }
                    hasInteractKey = true;
                    return t.IsManualPaused
                        ? LocalizationStore.T("hud.instrument.start_paused", title)
                        : LocalizationStore.T("hud.instrument.start_ready", title,
                            t.IsWorking ? LocalizationStore.T("hud.instrument.state_working") : LocalizationStore.T("hud.instrument.state_standby"));

                case IndustrialInstrumentAnimator.InstrumentKind.StopButton:
                    if (t.IsManualPaused)
                    {
                        return LocalizationStore.T("hud.instrument.stop_paused", title);
                    }
                    hasInteractKey = true;
                    return LocalizationStore.T("hud.instrument.stop_active", title,
                        t.IsWorking ? LocalizationStore.T("hud.instrument.state_working") : LocalizationStore.T("hud.instrument.state_standby"));

                case IndustrialInstrumentAnimator.InstrumentKind.PowerNeedle:
                {
                    string status = t.IsTripped ? LocalizationStore.T("hud.instrument.meter_tripped")
                        : (!t.IsBreakerClosed ? LocalizationStore.T("hud.instrument.meter_breaker_open")
                        : (t.IsEStopEngaged ? LocalizationStore.T("hud.instrument.meter_estop")
                        : (t.IsManualPaused ? LocalizationStore.T("hud.instrument.meter_paused")
                        : (t.IsWorking ? LocalizationStore.T("hud.instrument.meter_working")
                        : (t.IsPowered ? LocalizationStore.T("hud.instrument.meter_standby") : LocalizationStore.T("hud.instrument.meter_unpowered"))))));
                    return LocalizationStore.T(
                        "hud.instrument.power_meter",
                        title, status, t.CurrentPowerW, t.RatedPowerW);
                }

                case IndustrialInstrumentAnimator.InstrumentKind.RoundNeedle:
                {
                    string gLabel = string.IsNullOrEmpty(t.GaugeLabel) ? LocalizationStore.T("hud.instrument.gauge_default") : t.GaugeLabel;
                    string gVal = string.IsNullOrEmpty(t.GaugeReadingText)
                        ? string.Format("{0}%", Mathf.RoundToInt(Mathf.Clamp01(t.LoadRatio) * 100f))
                        : t.GaugeReadingText;
                    return LocalizationStore.T(
                        "hud.instrument.round_meter",
                        title, gLabel, gVal,
                        string.IsNullOrEmpty(t.OperatingModeName) ? LocalizationStore.T("hud.instrument.mode_default") : t.OperatingModeName);
                }

                default:
                    return title;
            }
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
                Network_Player localPlayer = ComponentManager<Network_Player>.Value;
                if (localPlayer != null && localPlayer.canvas != null && localPlayer.canvas.displayTextManager != null)
                {
                    localPlayer.canvas.displayTextManager.HideDisplayTexts();
                }
            }
        }
    }
}
