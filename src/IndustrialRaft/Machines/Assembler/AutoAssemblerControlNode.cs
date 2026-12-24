using UnityEngine;

namespace IndustrialRaft.Machines
{
    public sealed class AutoAssemblerControlNode : MonoBehaviour, IRaycastable
    {
        public AutoAssemblerNode ownerAssembler;
        public string controlId = string.Empty;

        private AutoAssemblerNode ResolveOwner()
        {
            if (ownerAssembler == null)
            {
                ownerAssembler = GetComponentInParent<AutoAssemblerNode>();
            }
            return ownerAssembler;
        }

        public void OnRayEnter()
        {
            AutoAssemblerNode owner = ResolveOwner();
            if (owner != null)
            {
                owner.HandleControlRayEnter(controlId);
            }
        }

        public void OnIsRayed()
        {
            AutoAssemblerNode owner = ResolveOwner();
            if (owner != null)
            {
                owner.HandleControlIsRayed(controlId, transform);
            }
        }

        public void OnRayExit()
        {
            AutoAssemblerNode owner = ResolveOwner();
            if (owner != null)
            {
                owner.HandleControlRayExit(controlId);
            }
        }
    }
}
