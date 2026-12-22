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
        private static Item_Base BuildOreCrusherItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameOreCrusher;
            item.Initialize(PluginInfo.ItemIndexOreCrusher, PluginInfo.ItemNameOreCrusher, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameOreCrusher);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/OreCrusher", ResolveConfiguredStackSize(PluginInfo.ItemNameOreCrusher));
            item.settings_Inventory.DisplayName = "工业粉碎机";
            item.settings_Inventory.Description = "3×2 重型颚式工业矿石粉碎机（工作负载 80W，空闲 0W 待机）。可将金属/铜/钛原矿粉碎为双倍矿粉（25% 伴生沙子），也可将石头粉碎为沙子或从废料回收金属矿粉。对准右侧进料槽或破碎主机按 E 投料（Shift+E 批量），对准左侧出料滚筒台按 E 领取产物。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateOreCrusherPrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameOreCrusher);
            return item;
        }

        private static Block CreateOreCrusherPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_OreCrusher",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            GameObject bodyColObj = new GameObject("CrusherBodyCollider");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;

            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.14f, 0f);
            colBase.size = new Vector3(3.96f, 0.28f, 2.64f);

            BoxCollider colInletFeeder = bodyColObj.AddComponent<BoxCollider>();
            colInletFeeder.center = new Vector3(-1.32f, 0.96f, -0.08f);
            colInletFeeder.size = new Vector3(1.36f, 1.32f, 0.88f);

            BoxCollider colMainCrusher = bodyColObj.AddComponent<BoxCollider>();
            colMainCrusher.center = new Vector3(-0.02f, 1.28f, -0.16f);
            colMainCrusher.size = new Vector3(1.36f, 2.00f, 1.28f);

            BoxCollider colFlywheel = bodyColObj.AddComponent<BoxCollider>();
            colFlywheel.center = new Vector3(0.20f, 1.88f, 0.50f);
            colFlywheel.size = new Vector3(1.04f, 1.04f, 0.22f);

            BoxCollider colMotor = bodyColObj.AddComponent<BoxCollider>();
            colMotor.center = new Vector3(-1.06f, 0.78f, -0.86f);
            colMotor.size = new Vector3(0.84f, 1.00f, 0.84f);

            BoxCollider colOutletBed = bodyColObj.AddComponent<BoxCollider>();
            colOutletBed.center = new Vector3(1.24f, 0.80f, -0.16f);
            colOutletBed.size = new Vector3(1.52f, 0.96f, 0.84f);

            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(1.36f, 0.72f, 1.04f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            AddOverlapBox(
                rootObj.transform,
                "CrusherOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.14f, 0f),
                new Vector3(3.84f, 2.28f, 2.52f));

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.OreCrusher;
            node.machineTypeId = "CRSH";
            node.displayName = "工业粉碎机";

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-1.98f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.08f),
                Vector3.left);
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(1.98f, IndustrialItemVisuals.StandardConveyorSurfaceY, -0.16f),
                Vector3.right);

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            GameObject inputZoneObj = new GameObject("CrusherInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0) inputZoneObj.layer = interactLayer;
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputFeeder = inputZoneObj.AddComponent<BoxCollider>();
            interactInputFeeder.isTrigger = true;
            interactInputFeeder.center = new Vector3(-1.38f, 1.06f, -0.08f);
            interactInputFeeder.size = new Vector3(1.32f, 1.48f, 1.00f);

            BoxCollider interactInputJaw = inputZoneObj.AddComponent<BoxCollider>();
            interactInputJaw.isTrigger = true;
            interactInputJaw.center = new Vector3(-0.08f, 1.32f, -0.12f);
            interactInputJaw.size = new Vector3(1.32f, 2.12f, 1.34f);

            GameObject outputZoneObj = new GameObject("CrusherOutputInteractZone");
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
            interactOutputBay.center = new Vector3(1.35f, 0.84f, -0.16f);
            interactOutputBay.size = new Vector3(1.42f, 1.12f, 0.96f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { colBase, colInletFeeder, colMainCrusher, colFlywheel, colMotor, colOutletBed, colConsole },
                new Collider[]
                {
                    colBase, colInletFeeder, colMainCrusher, colFlywheel, colMotor, colOutletBed, colConsole,
                    interactInputFeeder, interactInputJaw, interactOutputBay
                });

            return block;
        }

        private static Item_Base BuildElectricArcFurnaceItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameElectricArcFurnace;
            item.Initialize(PluginInfo.ItemIndexElectricArcFurnace, PluginInfo.ItemNameElectricArcFurnace, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameElectricArcFurnace);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/ElectricArcFurnace", ResolveConfiguredStackSize(PluginInfo.ItemNameElectricArcFurnace));
            item.settings_Inventory.DisplayName = "工业电弧炉";
            item.settings_Inventory.Description = "三相石墨电极高温电弧冶炼炉（工作负载 140W，空闲 0W 待机）。无需木板燃料，可高速冶炼金属/铜/钛矿粉或原矿为金属锭，并可快速将沙子烧制成玻璃。对准炉体按 E 投料（Shift+E 批量），对准下方取料区按 E 领取产物。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateElectricArcFurnacePrefab(template, item, allItems);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameElectricArcFurnace);
            return item;
        }

        private static Block CreateElectricArcFurnacePrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_ElectricArcFurnace",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;

            GameObject bodyColObj = new GameObject("FurnaceBodyColliders");
            bodyColObj.transform.SetParent(rootObj.transform, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) bodyColObj.layer = blockLayer;

            BoxCollider colBase = bodyColObj.AddComponent<BoxCollider>();
            colBase.center = new Vector3(0f, 0.21f, 0f);
            colBase.size = new Vector3(3.96f, 0.42f, 2.64f);

            BoxCollider colDrum = bodyColObj.AddComponent<BoxCollider>();
            colDrum.center = new Vector3(-0.52f, 1.24f, -0.30f);
            colDrum.size = new Vector3(1.76f, 1.66f, 1.76f);

            BoxCollider colMast = bodyColObj.AddComponent<BoxCollider>();
            colMast.center = new Vector3(-0.52f, 2.02f, -1.04f);
            colMast.size = new Vector3(0.76f, 3.24f, 0.64f);

            BoxCollider colTransformer = bodyColObj.AddComponent<BoxCollider>();
            colTransformer.center = new Vector3(1.18f, 1.12f, -0.46f);
            colTransformer.size = new Vector3(1.30f, 1.44f, 1.20f);

            BoxCollider colTrack = bodyColObj.AddComponent<BoxCollider>();
            colTrack.center = new Vector3(0.435f, 0.64f, 0.88f);
            colTrack.size = new Vector3(2.98f, 0.48f, 0.78f);

            BoxCollider colCutter = bodyColObj.AddComponent<BoxCollider>();
            colCutter.center = new Vector3(-0.06f, 1.06f, 0.88f);
            colCutter.size = new Vector3(0.24f, 0.96f, 0.88f);

            BoxCollider colConsole = bodyColObj.AddComponent<BoxCollider>();
            colConsole.center = new Vector3(-1.50f, 0.84f, 0.86f);
            colConsole.size = new Vector3(0.56f, 0.88f, 0.34f);

            BoxCollider colInlet = bodyColObj.AddComponent<BoxCollider>();
            colInlet.center = new Vector3(-1.62f, 1.72f, -0.30f);
            colInlet.size = new Vector3(0.78f, 0.70f, 0.82f);

            AddOverlapBox(
                rootObj.transform,
                "FurnaceOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.25f, 0f),
                new Vector3(3.84f, 2.50f, 2.52f));

            IndustrialProcessorNode node = rootObj.AddComponent<IndustrialProcessorNode>();
            node.machineKind = ProcessorMachineKind.ElectricArcFurnace;
            node.machineTypeId = "EFRC";
            node.displayName = "工业电弧炉";

            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainIn",
                "main_in",
                AutomationPortDirection.Input,
                AutomationTransportMedium.SolidBelt,
                new Vector3(-1.94f, 1.78f, -0.30f),
                Vector3.left);
            AutomationPortNode.AttachTo(
                rootObj.transform,
                "AutoPort_MainOut",
                "main_out",
                AutomationPortDirection.Output,
                AutomationTransportMedium.SolidBelt,
                new Vector3(1.94f, IndustrialItemVisuals.StandardConveyorSurfaceY, 0.88f),
                Vector3.right);

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");

            GameObject inputZoneObj = new GameObject("FurnaceInputInteractZone");
            inputZoneObj.transform.SetParent(rootObj.transform, false);
            inputZoneObj.transform.localPosition = Vector3.zero;
            if (interactLayer >= 0) inputZoneObj.layer = interactLayer;
            FurnaceInteractZone inputZone = inputZoneObj.AddComponent<FurnaceInteractZone>();
            inputZone.ownerNode = node;
            inputZone.zoneMode = FurnaceInteractZoneMode.InputOnly;
            RaycastInteractable inputRaycast = inputZoneObj.AddComponent<RaycastInteractable>();
            inputRaycast.InitRaycastables();

            BoxCollider interactInputDrum = inputZoneObj.AddComponent<BoxCollider>();
            interactInputDrum.isTrigger = true;
            interactInputDrum.center = new Vector3(-0.56f, 1.72f, -0.36f);
            interactInputDrum.size = new Vector3(2.44f, 2.56f, 1.60f);

            BoxCollider interactInputChute = inputZoneObj.AddComponent<BoxCollider>();
            interactInputChute.isTrigger = true;
            interactInputChute.center = new Vector3(-1.72f, 1.56f, -0.26f);
            interactInputChute.size = new Vector3(1.16f, 1.72f, 1.32f);

            GameObject outputZoneObj = new GameObject("FurnaceOutputInteractZone");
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
            interactOutputBay.center = new Vector3(0.56f, 0.72f, 0.90f);
            interactOutputBay.size = new Vector3(2.66f, 1.04f, 0.84f);

            node.interactTriggerObject = inputZoneObj;
            node.secondaryInteractTriggerObject = outputZoneObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { colBase, colDrum, colMast, colTransformer, colTrack, colCutter, colConsole, colInlet },
                new Collider[]
                {
                    colBase, colDrum, colMast, colTransformer, colTrack, colCutter, colConsole, colInlet,
                    interactInputDrum, interactInputChute, interactOutputBay
                });

            return block;
        }
    }
}
