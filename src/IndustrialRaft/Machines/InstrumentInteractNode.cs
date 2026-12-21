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

            string prompt = !string.IsNullOrEmpty(_feedbackMessage)
                ? _feedbackMessage
                : BuildPrompt(t);
            localPlayer.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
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

        private string BuildPrompt(MachineTelemetry t)
        {
            string title = string.IsNullOrEmpty(t.DisplayName) ? "工业设备" : t.DisplayName;
            switch (instrumentKind)
            {
                case IndustrialInstrumentAnimator.InstrumentKind.KnifeBreaker:
                    if (t.IsTripped)
                    {
                        return t.IsBreakerClosed
                            ? string.Format("{0} · 主电源闸 [⚡ 电网跳闸 | 本机已合闸] | 按 E 断开本机电源（电网合闸请至发电机/电缆）", title)
                            : string.Format("{0} · 主电源闸 [⚡ 电网跳闸 | 本机已断开] | 按 E 合上本机闸（电网合闸请至发电机/电缆）", title);
                    }
                    return t.IsBreakerClosed
                        ? string.Format("{0} · 主电源闸 [已合闸] | 按 E 断开电源", title)
                        : string.Format("{0} · 主电源闸 [已断开] | 按 E 合闸通电", title);

                case IndustrialInstrumentAnimator.InstrumentKind.EStopButton:
                    return t.IsEStopEngaged
                        ? string.Format("{0} · 急停按钮 [⛔ 已锁死] | 按 E 旋起复位", title)
                        : string.Format("{0} · 急停按钮 [正常] | 按 E 拍下急停", title);

                case IndustrialInstrumentAnimator.InstrumentKind.RotarySwitch:
                    return string.Format(
                        "{0} · 档位旋钮 [{1}] | 按 E 切换档位（节能 / 标准 / 超频）",
                        title,
                        string.IsNullOrEmpty(t.OperatingModeName) ? "标准 1.0x" : t.OperatingModeName);

                case IndustrialInstrumentAnimator.InstrumentKind.StartButton:
                    if (t.IsEStopEngaged)
                    {
                        return string.Format("{0} · 启动键 [⛔ 急停锁死中] | 请先复位急停按钮", title);
                    }
                    if (!t.IsBreakerClosed)
                    {
                        return string.Format("{0} · 启动键 [主闸已断开] | 请先合上主电源闸", title);
                    }
                    return t.IsManualPaused
                        ? string.Format("{0} · 启动键 [已暂停] | 按 E 恢复运行", title)
                        : string.Format("{0} · 启动键 [{1}] | 按 E 确认启动", title, t.IsWorking ? "运行中" : "待机");

                case IndustrialInstrumentAnimator.InstrumentKind.StopButton:
                    return t.IsManualPaused
                        ? string.Format("{0} · 停止键 [已暂停 0W] | 按启动键恢复", title)
                        : string.Format("{0} · 停止键 [{1}] | 按 E 暂停设备", title, t.IsWorking ? "运行中" : "待机");

                case IndustrialInstrumentAnimator.InstrumentKind.PowerNeedle:
                {
                    string status = t.IsTripped ? "过载跳闸"
                        : (!t.IsBreakerClosed ? "主闸断开"
                        : (t.IsEStopEngaged ? "急停锁死"
                        : (t.IsManualPaused ? "手动暂停"
                        : (t.IsWorking ? "带载运行"
                        : (t.IsPowered ? "通电待机" : "未通电")))));
                    return string.Format(
                        "{0} · 功率表 [{1}] | 实时功率：{2:0}W / 额定 {3:0}W",
                        title, status, t.CurrentPowerW, t.RatedPowerW);
                }

                case IndustrialInstrumentAnimator.InstrumentKind.RoundNeedle:
                {
                    string gLabel = string.IsNullOrEmpty(t.GaugeLabel) ? "机械负载" : t.GaugeLabel;
                    string gVal = string.IsNullOrEmpty(t.GaugeReadingText)
                        ? string.Format("{0}%", Mathf.RoundToInt(Mathf.Clamp01(t.LoadRatio) * 100f))
                        : t.GaugeReadingText;
                    return string.Format(
                        "{0} · {1}表 [{2}] | 档位：{3}",
                        title, gLabel, gVal,
                        string.IsNullOrEmpty(t.OperatingModeName) ? "标准 1.0x" : t.OperatingModeName);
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
