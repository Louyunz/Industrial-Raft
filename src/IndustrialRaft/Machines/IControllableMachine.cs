namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 通用工业设备控制面板遥测快照，供仪表动画组件与准星交互代理统一读取。
    /// </summary>
    public struct MachineTelemetry
    {
        public string DisplayName;
        public bool IsPlaced;
        public bool IsPowered;
        public bool IsWorking;
        public bool IsTripped;
        public bool IsBreakerClosed;
        public bool IsEStopEngaged;
        public bool IsManualPaused;
        public int OperatingMode;
        public string OperatingModeName;
        public float CurrentPowerW;
        public float RatedPowerW;
        public float LoadRatio;
        public string GaugeLabel;
        public string GaugeReadingText;
    }

    /// <summary>
    /// 所有挂载模块化控制面板（拉闸、急停、档位旋钮、启停键、功率表/指针表）的设备统一实现的契约接口。
    /// 后续翻新电弧炉、洗矿机、电解槽、电动引擎、电池组等设备时，只需实现此接口即可零胶水代码接入面板交互与动画。
    /// </summary>
    public interface IControllableMachine
    {
        MachineTelemetry GetTelemetry();
        string ToggleBreaker();
        string ToggleEmergencyStop();
        string CycleOperatingMode();
        string TriggerStartButton();
        string TriggerStopButton();
    }
}
