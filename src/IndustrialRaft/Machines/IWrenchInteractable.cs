namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 支持工业扳手左键交互（调速、换向、开关、查电网、合闸复位等）的设备统一契约。
    /// 新增工业设备只需实现此接口即可自动接入 IndustrialWrenchBehaviour，无需修改扳手分发代码。
    /// </summary>
    public interface IWrenchInteractable
    {
        bool IsWrenchTargetActive { get; }
        bool HandleWrenchLeftClick(out string toastMessage);
    }
}
