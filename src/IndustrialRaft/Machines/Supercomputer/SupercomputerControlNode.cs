using IndustrialRaft.Compat;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Systems.TechTree;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 超级计算机单个实体交互区（主科技树大屏 / 电源开关 / 切换按键 / 开始取消键 / 电路板料仓 / 冷却水加注口）的射线代理。
    /// 仿照相控阵雷达终端（RadarTerminalControlNode）：零 2D 弹窗 UI，全部操作直接在 3D 屏幕与物理按键上按 E / Shift+E 完成。
    /// </summary>
    public sealed class SupercomputerControlNode : MonoBehaviour, IRaycastable
    {
        public string controlId;
        public SupercomputerNode ownerComputer;

        private bool _isHovered;

        private SupercomputerNode ResolveOwner()
        {
            if (ownerComputer != null)
            {
                return ownerComputer;
            }
            ownerComputer = GetComponentInParent<SupercomputerNode>();
            return ownerComputer;
        }

        public void OnIsRayed()
        {
            if (RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }

            SupercomputerNode owner = ResolveOwner();
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (owner == null || !owner.IsPlaced || localPlayer == null)
            {
                return;
            }

            _isHovered = true;
            UpdateHudPrompt(owner, localPlayer);

            if (RaftGameFacade.IsButtonDown("Interact"))
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (controlId == "TechTreeScreen")
                {
                    HandleTechTreeScreenClick(owner, shiftHeld);
                }
                else if (controlId == "ChipBay")
                {
                    owner.HandleChipBayInteract(localPlayer, shiftHeld);
                }
                else if (controlId == "WaterInlet")
                {
                    owner.HandleWaterInletInteract(localPlayer, shiftHeld);
                }
                else
                {
                    owner.HandleControlInteract(controlId, shiftHeld);
                }
            }
        }

        private void UpdateHudPrompt(SupercomputerNode owner, Network_Player localPlayer)
        {
            if (controlId == "PowerToggle")
            {
                RaftGameFacade.ShowInteractPrompt(
                    LocalizationStore.T(owner.IsSwitchOn ? "hud.supercomputer.power_off" : "hud.supercomputer.power_on"),
                    localPlayer);
                return;
            }

            if (controlId == "ChipBay")
            {
                Item_Base held = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
                if (held != null
                    && TechTreeCatalog.IsSupportedChipItem(held.UniqueName)
                    && owner.CanAcceptChipItem(held.UniqueName))
                {
                    string boardName = RaftGameFacade.GetItemDisplayName(held);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.insert_board", boardName), localPlayer);
                    return;
                }
                string takeChipName;
                int takeCount;
                if (owner.TryResolveTakeableChip(out takeChipName, out takeCount))
                {
                    string boardAmount = RaftGameFacade.FormatItemAmount(takeChipName, takeCount);
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.take_board", boardAmount), localPlayer);
                    return;
                }
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (controlId == "WaterInlet")
            {
                Item_Base held = RaftGameFacade.GetSelectedHotbarItem(localPlayer);
                FluidContainerSpec spec;
                if (held != null
                    && FluidContainerCatalog.TryGetSpec(held.UniqueName, out spec)
                    && owner.CanAcceptWater(spec.Kind))
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.add_water"), localPlayer);
                    return;
                }
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (!owner.IsScreenInteractive)
            {
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            if (controlId == "TechTreeScreen")
            {
                TechNodeDefinition hovered;
                if (TryRaycastTechNode(owner, out hovered) && hovered != null)
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.select_node"), localPlayer);
                }
                else
                {
                    RaftGameFacade.HideHud(localPlayer);
                }
                return;
            }

            if (controlId == "PanUp")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.pan_up"), localPlayer);
                return;
            }

            if (controlId == "PanDown")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.pan_down"), localPlayer);
                return;
            }

            if (controlId == "PanLeft")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.pan_left"), localPlayer);
                return;
            }

            if (controlId == "PanRight")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.pan_right"), localPlayer);
                return;
            }

            if (controlId == "NodePrev")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.node_prev"), localPlayer);
                return;
            }

            if (controlId == "NodeNext")
            {
                RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.node_next"), localPlayer);
                return;
            }

            if (controlId == "StartCancel")
            {
                if (owner.HasActiveResearch)
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.cancel_research"), localPlayer);
                }
                else if (owner.CanStartSelectedResearch)
                {
                    RaftGameFacade.ShowInteractPrompt(LocalizationStore.T("hud.supercomputer.start_research"), localPlayer);
                }
                else
                {
                    RaftGameFacade.HideHud(localPlayer);
                }
                return;
            }

            RaftGameFacade.HideHud(localPlayer);
        }

        private bool TryRaycastTechNode(SupercomputerNode owner, out TechNodeDefinition hitNode)
        {
            hitNode = null;
            Camera cam = Helper.MainCamera;
            BoxCollider box = GetComponent<BoxCollider>();
            if (cam == null || box == null || owner == null)
            {
                return false;
            }

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            RaycastHit hit;
            if (!box.Raycast(ray, out hit, 6.0f))
            {
                return false;
            }

            // 面向控制台 (+Z 朝向玩家) 时，玩家视野右侧对应本地 -X，顶部对应 +Y
            Vector3 localHit = transform.InverseTransformPoint(hit.point) - box.center;
            float halfW = Mathf.Max(0.05f, box.size.x * 0.5f);
            float halfH = Mathf.Max(0.05f, box.size.y * 0.5f);
            float normX = Mathf.Clamp01(0.5f - (localHit.x / (halfW * 2f)));
            float normY = Mathf.Clamp01(0.5f + (localHit.y / (halfH * 2f)));
            return SupercomputerLogic.TryHitTestNode(normX, normY, owner.PanX, owner.PanY, out hitNode);
        }

        private void HandleTechTreeScreenClick(SupercomputerNode owner, bool shiftHeld)
        {
            TechNodeDefinition hitNode;
            if (TryRaycastTechNode(owner, out hitNode) && hitNode != null)
            {
                owner.HandleScreenNodeClick(hitNode.Id, shiftHeld);
            }
        }

        public void OnRayEnter()
        {
            _isHovered = true;
        }

        public void OnRayExit()
        {
            if (_isHovered)
            {
                _isHovered = false;
                Network_Player localPlayer = RaftGameFacade.LocalPlayer;
                if (localPlayer != null)
                {
                    RaftGameFacade.HideHud(localPlayer);
                }
            }
        }
    }
}
