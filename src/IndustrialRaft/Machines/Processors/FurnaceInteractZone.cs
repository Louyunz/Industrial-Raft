using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public enum FurnaceInteractZoneMode
    {
        All = 0,
        InputOnly = 1,
        OutputOnly = 2
    }

    /// <summary>
    /// 分区交互代理：挂在电弧炉“上方炉体投料区”与“下方冷却取料区”子物体上，
    /// 使玩家瞄准炉体/进料口时专司投料，瞄准下方浇注/滚筒暂存区时专司取产物。
    /// </summary>
    public sealed class FurnaceInteractZone : MonoBehaviour, IRaycastable
    {
        public IndustrialProcessorNode ownerNode;
        public FurnaceInteractZoneMode zoneMode = FurnaceInteractZoneMode.InputOnly;

        public void OnIsRayed()
        {
            if (ownerNode != null)
            {
                ownerNode.HandleZoneRayed(zoneMode);
            }
        }

        public void OnRayEnter()
        {
            if (ownerNode != null)
            {
                ownerNode.OnRayEnter();
            }
        }

        public void OnRayExit()
        {
            if (ownerNode != null)
            {
                ownerNode.OnRayExit();
            }
        }
    }
}
