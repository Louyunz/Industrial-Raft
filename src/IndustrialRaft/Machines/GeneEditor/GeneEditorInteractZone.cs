using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems.Genetics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    public enum GeneEditorZoneKind
    {
        SpecimenChamber = 0,
        DiskDrive = 1,
        BtnExtract = 2,
        BtnSplice = 3,
        BtnSelect = 4,
        BtnErase = 5
    }

    /// <summary>
    /// 转基因编辑器 3D 物理交互区代理：
    /// 严格遵循 Action-Only 极简 HUD 原则（仅展示当前可执行操作，仅放入/拾取类带物品名，无括号/无状态栏）。
    /// </summary>
    public sealed class GeneEditorInteractZone : MonoBehaviour, IRaycastable
    {
        public GeneEditorNode ownerNode;
        public GeneEditorZoneKind zoneKind;

        private bool _showingPrompt;

        public void OnRayEnter()
        {
        }

        public void OnIsRayed()
        {
            if (ownerNode == null || !ownerNode.IsPlaced)
            {
                HidePromptIfNeeded();
                return;
            }
            if (CanvasHelper.ActiveMenu != MenuType.None || PlayerItemManager.IsBusy)
            {
                HidePromptIfNeeded();
                return;
            }
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer == null || !Helper.LocalPlayerIsWithinDistance(transform.position, Player.UseDistance))
            {
                HidePromptIfNeeded();
                return;
            }

            string prompt = ResolvePrompt(localPlayer);
            if (string.IsNullOrEmpty(prompt))
            {
                HidePromptIfNeeded();
                return;
            }

            RaftGameFacade.ShowInteractPrompt(prompt, localPlayer);
            _showingPrompt = true;

            if (MyInput.GetButtonDown("Interact"))
            {
                ownerNode.HandleZoneInteract(zoneKind, localPlayer);
            }
        }

        public void OnRayExit()
        {
            HidePromptIfNeeded();
        }

        private void OnDisable()
        {
            HidePromptIfNeeded();
        }

        private void HidePromptIfNeeded()
        {
            if (!_showingPrompt)
            {
                return;
            }
            _showingPrompt = false;
            RaftGameFacade.HideHud(RaftGameFacade.LocalPlayer);
        }

        private string ResolvePrompt(Network_Player localPlayer)
        {
            if (ownerNode.IsWorking)
            {
                return null;
            }

            ItemInstance held = GetHeldItem(localPlayer);
            switch (zoneKind)
            {
                case GeneEditorZoneKind.SpecimenChamber:
                    if (ownerNode.HasSpecimen)
                    {
                        string spName = ResolveItemDisplayName(ownerNode.SpecimenUniqueName);
                        return LocalizationStore.T("hud.gene_editor.take_specimen", spName);
                    }
                    if (held != null && PlantGeneCatalog.IsSupportedPlant(held.UniqueName))
                    {
                        string heldName = ResolveItemDisplayName(held.UniqueName);
                        return LocalizationStore.T("hud.gene_editor.insert_specimen", heldName);
                    }
                    return null;

                case GeneEditorZoneKind.DiskDrive:
                    if (ownerNode.HasDisk)
                    {
                        string diskName = ResolveItemDisplayName(PluginInfo.ItemNameGeneDataDisk);
                        return LocalizationStore.T("hud.gene_editor.eject_disk", diskName);
                    }
                    if (held != null && string.Equals(held.UniqueName, PluginInfo.ItemNameGeneDataDisk, System.StringComparison.OrdinalIgnoreCase))
                    {
                        string diskName = ResolveItemDisplayName(PluginInfo.ItemNameGeneDataDisk);
                        return LocalizationStore.T("hud.gene_editor.insert_disk", diskName);
                    }
                    return null;

                case GeneEditorZoneKind.BtnExtract:
                    return ownerNode.CanExtractNow() ? LocalizationStore.T("hud.gene_editor.extract") : null;

                case GeneEditorZoneKind.BtnSplice:
                    return ownerNode.CanSpliceNow() ? LocalizationStore.T("hud.gene_editor.splice") : null;

                case GeneEditorZoneKind.BtnSelect:
                    return LocalizationStore.T(ownerNode.SwitchOn ? "hud.gene_editor.power_off" : "hud.gene_editor.power_on");

                case GeneEditorZoneKind.BtnErase:
                    return ownerNode.HasDisk && ownerNode.DiskTraitCount > 0
                        ? LocalizationStore.T("hud.gene_editor.erase")
                        : null;

                default:
                    return null;
            }
        }

        private static string ResolveItemDisplayName(string uniqueName)
        {
            if (string.IsNullOrEmpty(uniqueName))
            {
                return string.Empty;
            }
            Item_Base item = ItemManager.GetItemByName(uniqueName);
            if (item != null && item.settings_Inventory != null && !string.IsNullOrEmpty(item.settings_Inventory.DisplayName))
            {
                return item.settings_Inventory.DisplayName;
            }
            PlantGeneProfile profile = PlantGeneCatalog.GetPlantProfile(uniqueName);
            if (profile != null && !string.IsNullOrEmpty(profile.DisplayNameZh))
            {
                return profile.DisplayNameZh;
            }
            return uniqueName;
        }

        private static ItemInstance GetHeldItem(Network_Player localPlayer)
        {
            if (localPlayer == null || localPlayer.Inventory == null)
            {
                return null;
            }
            Slot slot = localPlayer.Inventory.GetSelectedHotbarSlot();
            if (slot == null || slot.IsEmpty || slot.itemInstance == null || !slot.itemInstance.Valid)
            {
                return null;
            }
            return slot.itemInstance;
        }
    }
}
