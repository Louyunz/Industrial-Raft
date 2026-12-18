using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 固定在木筏甲板上的工业电缆建筑节点：
    /// 1. 吸附到 1.5m 甲板网格并平贴甲板表面，自带金属卡扣，绝不穿模到楼下；
    /// 2. 自动检测前后左右与上下层的相邻甲板电缆或发电机，动态拼接 3D 圆柱电缆段；
    /// 3. 中心接线盒带实时通电指示灯（通电=青绿，无电=暗红），并可作为末端连接头的接线起点。
    /// </summary>
    public class DeckCableNode : MonoBehaviour
    {
        public GameObject armPosX;
        public GameObject armNegX;
        public GameObject armPosZ;
        public GameObject armNegZ;
        public GameObject armPosY;
        public GameObject armNegY;
        public Renderer indicatorRenderer;
        public GameObject interactTriggerObject;

        private bool _isPlaced;
        private bool _isPowered;
        private Material _indicatorMatInstance;

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public bool IsPowered
        {
            get { return _isPowered; }
        }

        public Vector3 GetLocalGridPosition()
        {
            if (SingletonGeneric<GameManager>.Singleton != null && SingletonGeneric<GameManager>.Singleton.lockedPivot != null)
            {
                return SingletonGeneric<GameManager>.Singleton.lockedPivot.InverseTransformPoint(transform.position);
            }
            return transform.localPosition;
        }

        public Vector3 GetJunctionWorldPosition()
        {
            return transform.position + transform.up * 0.075f;
        }

        public void OnBlockPlaced()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;

            if (indicatorRenderer != null)
            {
                _indicatorMatInstance = indicatorRenderer.material;
            }

            EnsureInteractTriggerLayer();
            PowerGridManager.RegisterCableNode(this);
            UpdateIndicatorVisual();
        }

        private void OnDestroy()
        {
            if (_isPlaced)
            {
                PowerGridManager.UnregisterCableNode(this);
            }
        }

        public void SetPowered(bool powered)
        {
            if (_isPowered == powered && _indicatorMatInstance != null)
            {
                return;
            }
            _isPowered = powered;
            UpdateIndicatorVisual();
        }

        public void RefreshConnections(bool posX, bool negX, bool posZ, bool negZ, bool posY, bool negY)
        {
            // 若在世界坐标系或旋转后的本地坐标系下，将方向映射到本地臂
            if (armPosX != null) armPosX.SetActive(posX);
            if (armNegX != null) armNegX.SetActive(negX);
            if (armPosZ != null) armPosZ.SetActive(posZ);
            if (armNegZ != null) armNegZ.SetActive(negZ);
            if (armPosY != null) armPosY.SetActive(posY);
            if (armNegY != null) armNegY.SetActive(negY);
        }

        private void UpdateIndicatorVisual()
        {
            if (_indicatorMatInstance == null)
            {
                return;
            }

            Color c = _isPowered
                ? new Color(0.12f, 0.96f, 0.62f, 1f)
                : new Color(0.60f, 0.14f, 0.14f, 1f);

            _indicatorMatInstance.color = c;
            if (_indicatorMatInstance.HasProperty("_EmissionColor"))
            {
                _indicatorMatInstance.EnableKeyword("_EMISSION");
                _indicatorMatInstance.SetColor("_EmissionColor", c * (_isPowered ? 1.4f : 0.3f));
            }
        }

        private void EnsureInteractTriggerLayer()
        {
            if (interactTriggerObject == null)
            {
                return;
            }
            int mask = LayerMasks.MASK_RaycastInteractable.value;
            if (mask != 0)
            {
                for (int layer = 0; layer < 32; layer++)
                {
                    if ((mask & (1 << layer)) != 0)
                    {
                        interactTriggerObject.layer = layer;
                        return;
                    }
                }
            }
        }
    }
}
