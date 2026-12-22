namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 客户端表现层组件契约：订阅逻辑节点状态并驱动渲染/材质/灯光/动画/MFD；
    /// ServerOnly 模式下不会挂载任何 IClientPresenter，实现零 Update() 与零材质实例化开销。
    /// </summary>
    public interface IClientPresenter
    {
        void RefreshImmediate();
    }
}
