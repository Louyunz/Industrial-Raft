using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildOreWasherItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameOreWasher;
            item.Initialize(PluginInfo.ItemIndexOreWasher, PluginInfo.ItemNameOreWasher, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameOreWasher);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/OreWasher", ResolveConfiguredStackSize(PluginInfo.ItemNameOreWasher));
            item.settings_Inventory.DisplayName = "工业洗矿磁选机";
            item.settings_Inventory.Description = "3×3 湿法调浆与永磁筒式磁选机组（工作负载 100W，空闲 0W 待机）。将 2 份矿粉经调浆、湿式磁选与脱水刮板洗选为 3 份湿法精矿浆（附带黏土/沙子/金属矿粉副产物，供化学电解槽提纯至 4 倍产出），也可将 2 份沙子水洗淘出 1 份黏土。对准右侧投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateOreWasherPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameOreWasher);
            return item;
        }

        private static Block CreateOreWasherPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_OreWasher",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            GameObject bodyColObj = new GameObject("WasherBodyColliders");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;

            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.18f, 0f);
            colBase.size = new Vector3(4.20f, 0.36f, 4.20f);

            BoxCollider colMixTank = bodyColObj.AddComponent<BoxCollider>();
            colMixTank.center = new Vector3(-1.12f, 1.24f, 0.20f);
            colMixTank.size = new Vector3(1.38f, 1.82f, 1.38f);

            BoxCollider colInletChute = bodyColObj.AddComponent<BoxCollider>();
            colInletChute.center = new Vector3(-1.92f, 0.91f, 0.20f);
            colInletChute.size = new Vector3(0.46f, 0.66f, 0.82f);

            BoxCollider colPump = bodyColObj.AddComponent<BoxCollider>();
            colPump.center = new Vector3(-1.16f, 0.98f, -1.38f);
            colPump.size = new Vector3(1.38f, 1.28f, 0.92f);

            BoxCollider colDrumGantry = bodyColObj.AddComponent<BoxCollider>();
            colDrumGantry.center = new Vector3(0.10f, 1.56f, -0.34f);
            colDrumGantry.size = new Vector3(2.12f, 2.44f, 1.26f);

            BoxCollider colClarifier = bodyColObj.AddComponent<BoxCollider>();
            colClarifier.center = new Vector3(1.42f, 1.18f, -1.30f);
            colClarifier.size = new Vector3(1.16f, 1.66f, 1.16f);

            BoxCollider colBasin = bodyColObj.AddComponent<BoxCollider>();
            colBasin.center = new Vector3(0.10f, 0.78f, 1.05f);
            colBasin.size = new Vector3(1.02f, 0.88f, 0.84f);

            BoxCollider colOutletBed = bodyColObj.AddComponent<BoxCollider>();
            colOutletBed.center = new Vector3(1.36f, 0.82f, 1.05f);
            colOutletBed.size = new Vector3(1.56f, 0.92f, 0.82f);

            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(-1.32f, 0.78f, 1.46f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            AddOverlapBox(
                rootObj.transform,
                "WasherOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.35f, 0f),
                new Vector3(4.08f, 2.70f, 4.08f));

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.OreWasher;
            node.machineTypeId = "WASH";
            node.displayName = "工业洗矿磁选机";

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.20f),
                Vector3.left);
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.05f),
                Vector3.right);

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            GameObject inputZoneObj = new GameObject("WasherInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0) inputZoneObj.layer = interactLayer;
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputTank = inputZoneObj.AddComponent<BoxCollider>();
            interactInputTank.isTrigger = true;
            interactInputTank.center = new Vector3(-1.35f, 1.32f, -0.05f);
            interactInputTank.size = new Vector3(1.80f, 1.96f, 1.24f);

            BoxCollider interactInputDrum = inputZoneObj.AddComponent<BoxCollider>();
            interactInputDrum.isTrigger = true;
            interactInputDrum.center = new Vector3(0.10f, 1.92f, -0.35f);
            interactInputDrum.size = new Vector3(2.20f, 1.76f, 1.44f);

            GameObject outputZoneObj = new GameObject("WasherOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0) outputZoneObj.layer = interactLayer;
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            interactOutputBay.center = new Vector3(0.88f, 0.90f, 1.14f);
            interactOutputBay.size = new Vector3(2.64f, 1.16f, 1.02f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { colBase, colMixTank, colInletChute, colPump, colDrumGantry, colClarifier, colBasin, colOutletBed, colConsole },
                new Collider[]
                {
                    colBase, colMixTank, colInletChute, colPump, colDrumGantry, colClarifier, colBasin, colOutletBed, colConsole,
                    interactInputTank, interactInputDrum, interactOutputBay
                });

            return block;
        }

        private static Item_Base BuildChemicalElectrolyzerItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameChemicalElectrolyzer;
            item.Initialize(PluginInfo.ItemIndexChemicalElectrolyzer, PluginInfo.ItemNameChemicalElectrolyzer, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameChemicalElectrolyzer);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ChemicalElectrolyzer", ResolveConfiguredStackSize(PluginInfo.ItemNameChemicalElectrolyzer));
            item.settings_Inventory.DisplayName = "工业化学电解槽";
            item.settings_Inventory.Description = "3×3 高功率直流电化学精炼与氯碱电解机组（工作负载 180W，空闲 0W 待机）。将 3 份湿法精矿浆经酸浸溶料、阴极电积、桁车吊运与液压剥片精炼为 4 份电解晶/海绵钛（实现 4 倍矿石产出并伴生爆炸粉末/金属矿粉），也可将 4 份沙子配合卤水电解制取爆炸粉末。对准右侧酸浸投料口按 E 投料（Shift+E 批量），对准左侧出料区按 E 领取成品。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateChemicalElectrolyzerPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.2f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameChemicalElectrolyzer);
            return item;
        }

        private static Block CreateChemicalElectrolyzerPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_ChemicalElectrolyzer",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            GameObject bodyColObj = new GameObject("ElectrolyzerBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;

            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.17f, 0f);
            colBase.size = new Vector3(4.20f, 0.34f, 4.20f);

            BoxCollider colLeachTank = bodyColObj.AddComponent<BoxCollider>();
            colLeachTank.center = new Vector3(-1.34f, 1.12f, 0.18f);
            colLeachTank.size = new Vector3(1.24f, 1.56f, 1.24f);

            BoxCollider colInletChute = bodyColObj.AddComponent<BoxCollider>();
            colInletChute.center = new Vector3(-1.98f, 0.92f, 0.18f);
            colInletChute.size = new Vector3(0.36f, 0.68f, 0.84f);

            BoxCollider colRectifier = bodyColObj.AddComponent<BoxCollider>();
            colRectifier.center = new Vector3(-1.22f, 1.12f, -1.42f);
            colRectifier.size = new Vector3(1.26f, 1.56f, 1.12f);

            BoxCollider colBathAndGantry = bodyColObj.AddComponent<BoxCollider>();
            colBathAndGantry.center = new Vector3(0.10f, 1.60f, -0.18f);
            colBathAndGantry.size = new Vector3(2.04f, 2.52f, 1.54f);

            BoxCollider colScrubber = bodyColObj.AddComponent<BoxCollider>();
            colScrubber.center = new Vector3(1.52f, 1.60f, -1.34f);
            colScrubber.size = new Vector3(1.02f, 2.52f, 1.02f);

            BoxCollider colStripper = bodyColObj.AddComponent<BoxCollider>();
            colStripper.center = new Vector3(0.10f, 0.84f, 1.08f);
            colStripper.size = new Vector3(1.08f, 0.98f, 0.88f);

            BoxCollider colOutletBed = bodyColObj.AddComponent<BoxCollider>();
            colOutletBed.center = new Vector3(1.36f, 0.86f, 1.08f);
            colOutletBed.size = new Vector3(1.54f, 0.92f, 0.86f);

            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(-1.32f, 0.78f, 1.48f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            AddOverlapBox(
                rootObj.transform,
                "ElectrolyzerOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.44f, 0f),
                new Vector3(4.08f, 2.88f, 4.08f));

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.ChemicalElectrolyzer;
            node.machineTypeId = "ELEC";
            node.displayName = "工业化学电解槽";

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.18f),
                Vector3.left);
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(2.10f, IndustrialItemVisuals.StandardConveyorSurfaceY, 1.08f),
                Vector3.right);

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            GameObject inputZoneObj = new GameObject("ElecInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0) inputZoneObj.layer = interactLayer;
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputLeach = inputZoneObj.AddComponent<BoxCollider>();
            interactInputLeach.isTrigger = true;
            interactInputLeach.center = new Vector3(-1.38f, 1.24f, 0.08f);
            interactInputLeach.size = new Vector3(1.76f, 1.88f, 1.24f);

            BoxCollider interactInputBath = inputZoneObj.AddComponent<BoxCollider>();
            interactInputBath.isTrigger = true;
            interactInputBath.center = new Vector3(0.10f, 1.58f, -0.22f);
            interactInputBath.size = new Vector3(2.16f, 2.28f, 1.44f);

            GameObject outputZoneObj = new GameObject("ElecOutputInteractZone");
            outputZoneObj.transform.SetParent(rootObj.transform, false);
            outputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0) outputZoneObj.layer = interactLayer;
            FurnaceInteractZone outputZone = outputZoneObj.AddComponent<FurnaceInteractZone>();
            outputZone.ownerNode = node;
            outputZone.zoneMode = FurnaceInteractZoneMode.OutputOnly;
            RaycastInteractable outputRaycast = outputZoneObj.AddComponent<RaycastInteractable>();
            outputRaycast.InitRaycastables();

            BoxCollider interactOutputBay = outputZoneObj.AddComponent<BoxCollider>();
            interactOutputBay.isTrigger = true;
            interactOutputBay.center = new Vector3(0.86f, 0.92f, 1.12f);
            interactOutputBay.size = new Vector3(2.64f, 1.16f, 0.98f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { colBase, colLeachTank, colInletChute, colRectifier, colBathAndGantry, colScrubber, colStripper, colOutletBed, colConsole },
                new Collider[]
                {
                    colBase, colLeachTank, colInletChute, colRectifier, colBathAndGantry, colScrubber, colStripper, colOutletBed, colConsole,
                    interactInputLeach, interactInputBath, interactOutputBay
                });

            return block;
        }
    }
}
