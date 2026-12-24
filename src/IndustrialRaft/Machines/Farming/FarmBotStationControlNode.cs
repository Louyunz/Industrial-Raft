using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 农田机器人基站实体交互区（PowerToggle / SeedHatch / OutputHatch / FilterBox / ChannelButton），
    /// 每个功能区独立碰撞盒，转发至 FarmBotStationNode 执行 Action-Only HUD 交互。
    /// </summary>
    public sealed class FarmBotStationControlNode : MonoBehaviour, IRaycastable
    {
        public FarmBotStationNode ownerNode;
        public string controlId;

        private FarmBotStationNode ResolveOwner()
        {
            if (ownerNode == null)
            {
                ownerNode = GetComponentInParent<FarmBotStationNode>();
            }
            return ownerNode;
        }

        public void OnRayEnter()
        {
            FarmBotStationNode n = ResolveOwner();
            if (n != null) n.HandleControlRayEnter(controlId);
        }

        public void OnIsRayed()
        {
            FarmBotStationNode n = ResolveOwner();
            if (n != null) n.HandleControlIsRayed(controlId);
        }

        public void OnRayExit()
        {
            FarmBotStationNode n = ResolveOwner();
            if (n != null) n.HandleControlRayExit(controlId);
        }
    }
}
