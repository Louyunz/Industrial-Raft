using IndustrialRaft.Utils;
using UnityEngine;
using IndustrialRaft.Compat;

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

        public void OnIsRayed()
        {
            if (RaftGameFacade.IsAnyMenuOpen)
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

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                bool prevBreaker = t.IsBreakerClosed;
                bool prevEStop = t.IsEStopEngaged;
                ExecuteInteraction(owner);
                t = owner.GetTelemetry();
                PlayInstrumentFeedbackAudio(prevBreaker, prevEStop, t);
            }

            bool hasInteractKey;
            string prompt = BuildPrompt(t, out hasInteractKey);
            if (hasInteractKey && !string.IsNullOrEmpty(prompt))
            {
                IndustrialRaft.Compat.RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            }
            else
            {
                IndustrialRaft.Compat.RaftGameFacade.HideHud(localPlayer);
            }
        }

        private void PlayInstrumentFeedbackAudio(bool prevBreaker, bool prevEStop, MachineTelemetry after)
        {
            Vector3 pos = transform.position;
            switch (instrumentKind)
            {
                case IndustrialInstrumentAnimator.InstrumentKind.KnifeBreaker:
                    if (after.IsBreakerClosed != prevBreaker)
                    {
                        IndustrialRaft.Core.RuntimeServices.Audio.PlayOneShot3D(
                            after.IsBreakerClosed ? "shared_breaker_close.wav" : "shared_breaker_open.wav",
                            pos, 0.85f, 2.0f, 22.0f, 0.025f);
                    }
                    break;
                case IndustrialInstrumentAnimator.InstrumentKind.EStopButton:
                    if (after.IsEStopEngaged != prevEStop)
                    {
                        IndustrialRaft.Core.RuntimeServices.Audio.PlayOneShot3D(
                            after.IsEStopEngaged ? "shared_estop_press.wav" : "shared_estop_reset.wav",
                            pos, 0.78f, 1.5f, 16.0f, 0.02f);
                    }
                    break;
                case IndustrialInstrumentAnimator.InstrumentKind.RotarySwitch:
                case IndustrialInstrumentAnimator.InstrumentKind.StartButton:
                case IndustrialInstrumentAnimator.InstrumentKind.StopButton:
                    IndustrialRaft.Core.RuntimeServices.Audio.PlayOneShot3D(
                        "shared_rotary_click.wav",
                        pos, 0.65f, 1.2f, 12.0f, 0.03f);
                    break;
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
            switch (instrumentKind)
            {
                case IndustrialInstrumentAnimator.InstrumentKind.KnifeBreaker:
                    hasInteractKey = true;
                    return t.IsBreakerClosed
                        ? LocalizationStore.T("hud.instrument.breaker_closed")
                        : LocalizationStore.T("hud.instrument.breaker_open");

                case IndustrialInstrumentAnimator.InstrumentKind.EStopButton:
                    hasInteractKey = true;
                    return t.IsEStopEngaged
                        ? LocalizationStore.T("hud.instrument.estop_engaged")
                        : LocalizationStore.T("hud.instrument.estop_normal");

                case IndustrialInstrumentAnimator.InstrumentKind.RotarySwitch:
                    hasInteractKey = true;
                    return LocalizationStore.T("hud.instrument.rotary");

                case IndustrialInstrumentAnimator.InstrumentKind.StartButton:
                    if (t.IsEStopEngaged || !t.IsBreakerClosed)
                    {
                        return null;
                    }
                    hasInteractKey = true;
                    return LocalizationStore.T("hud.instrument.start_ready");

                case IndustrialInstrumentAnimator.InstrumentKind.StopButton:
                    if (t.IsManualPaused)
                    {
                        return null;
                    }
                    hasInteractKey = true;
                    return LocalizationStore.T("hud.instrument.stop_active");

                case IndustrialInstrumentAnimator.InstrumentKind.PowerNeedle:
                case IndustrialInstrumentAnimator.InstrumentKind.RoundNeedle:
                default:
                    return null;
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
