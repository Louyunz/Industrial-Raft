using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// Client handheld behaviour stub for IR_Tool_DigitalFiberConnector.
    /// Actual raycasting, preview, and linking run in DigitalFiberConnectionController.
    /// </summary>
    public sealed class DigitalFiberToolBehaviour : MonoBehaviour
    {
        public bool IsSelected { get; private set; }

        public void OnSelect()
        {
            IsSelected = true;
        }

        public void OnDeSelect()
        {
            IsSelected = false;
        }

        public void OnUse()
        {
        }
    }
}
