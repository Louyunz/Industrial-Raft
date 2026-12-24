using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 收集网自动抽料器实体交互区（PowerToggle / FilterBox / OutputHatch），
    /// 每个功能区独立碰撞盒，转发至主节点执行 Action-Only HUD 交互。
    /// </summary>
    public sealed class NetExtractorControlNode : MonoBehaviour, IRaycastable
    {
        public NetExtractorNode ownerNode;
        public string controlId;

        private NetExtractorNode ResolveOwner()
        {
            if (ownerNode == null)
            {
                ownerNode = GetComponentInParent<NetExtractorNode>();
            }
            return ownerNode;
        }

        public void OnRayEnter()
        {
            NetExtractorNode n = ResolveOwner();
            if (n != null) n.HandleControlRayEnter(controlId);
        }

        public void OnIsRayed()
        {
            NetExtractorNode n = ResolveOwner();
            if (n != null) n.HandleControlIsRayed(controlId);
        }

        public void OnRayExit()
        {
            NetExtractorNode n = ResolveOwner();
            if (n != null) n.HandleControlRayExit(controlId);
        }
    }
}
