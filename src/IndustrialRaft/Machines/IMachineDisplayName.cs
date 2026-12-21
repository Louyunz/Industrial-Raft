namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 为物流网络、端口提示与调试工具提供统一设备可读名称的轻量接口。
    /// </summary>
    public interface IMachineDisplayName
    {
        string MachineDisplayName { get; }
    }
}
