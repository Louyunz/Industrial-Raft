using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines.DigitalStorage;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildDigitalStorageDriveItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameDigitalStorageDrive;
            item.Initialize(PluginInfo.ItemIndexDigitalStorageDrive, PluginInfo.ItemNameDigitalStorageDrive, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameDigitalStorageDrive);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/DigitalStorageDrive",
                ResolveConfiguredStackSize(PluginInfo.ItemNameDigitalStorageDrive));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.digital_storage_drive.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.digital_storage_drive.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateDigitalStorageDrivePrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB", 0.2f, 0, true, false, PlayerAnimation.Index_1_Point, PlayerAnimation.None, false, false, false, string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameDigitalStorageDrive);
            return item;
        }

        private static Item_Base BuildDigitalStorageBusItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameDigitalStorageBus;
            item.Initialize(PluginInfo.ItemIndexDigitalStorageBus, PluginInfo.ItemNameDigitalStorageBus, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameDigitalStorageBus);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/DigitalStorageBus",
                ResolveConfiguredStackSize(PluginInfo.ItemNameDigitalStorageBus));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.digital_storage_bus.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.digital_storage_bus.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateDigitalStorageBusPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB", 0.2f, 0, true, false, PlayerAnimation.Index_1_Point, PlayerAnimation.None, false, false, false, string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameDigitalStorageBus);
            return item;
        }

        private static Item_Base BuildDigitalStorageTerminalItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameDigitalStorageTerminal;
            item.Initialize(PluginInfo.ItemIndexDigitalStorageTerminal, PluginInfo.ItemNameDigitalStorageTerminal, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameDigitalStorageTerminal);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/DigitalStorageTerminal",
                ResolveConfiguredStackSize(PluginInfo.ItemNameDigitalStorageTerminal));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.digital_storage_terminal.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.digital_storage_terminal.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateDigitalStorageTerminalPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB", 0.2f, 0, true, false, PlayerAnimation.Index_1_Point, PlayerAnimation.None, false, false, false, string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameDigitalStorageTerminal);
            return item;
        }

        private static Item_Base BuildDigitalStorageWirelessApItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameDigitalStorageWirelessAp;
            item.Initialize(PluginInfo.ItemIndexDigitalStorageWirelessAp, PluginInfo.ItemNameDigitalStorageWirelessAp, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameDigitalStorageWirelessAp);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/DigitalStorageWirelessAp",
                ResolveConfiguredStackSize(PluginInfo.ItemNameDigitalStorageWirelessAp));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.digital_storage_wireless_ap.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.digital_storage_wireless_ap.desc");

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateDigitalStorageWirelessApPrefab(template, item, allItems);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB", 0.2f, 0, true, false, PlayerAnimation.Index_1_Point, PlayerAnimation.None, false, false, false, string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameDigitalStorageWirelessAp);
            return item;
        }

        private static Item_Base BuildDigitalDataCableItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameDigitalDataCable;
            item.Initialize(PluginInfo.ItemIndexDigitalDataCable, PluginInfo.ItemNameDigitalDataCable, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameDigitalDataCable);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/DigitalDataCable",
                ResolveConfiguredStackSize(PluginInfo.ItemNameDigitalDataCable));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.digital_data_cable.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.digital_data_cable.desc");

            Item_Base floorTemplateItem;
            Block floorTemplate = FindCleanPlaceableTemplate(allItems, out floorTemplateItem);
            if (floorTemplateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, floorTemplateItem);
            }
            Block floorPrefab = CreateDigitalDataCablePrefab(floorTemplate, item, DPS.Floor, allItems);

            List<Block> cablePrefabs = new List<Block>();
            cablePrefabs.Add(floorPrefab);

            Item_Base wallTemplateItem;
            Block wallTemplate = FindWallPlaceableTemplate(allItems, out wallTemplateItem);
            if (wallTemplate != null)
            {
                if (wallTemplateItem != null)
                {
                    RegisterPlacementTemplate(item.UniqueIndex, wallTemplateItem);
                }
                Block wallPrefab = CreateDigitalDataCablePrefab(wallTemplate, item, DPS.Wall, allItems);
                cablePrefabs.Add(wallPrefab);
            }

            item.settings_buildable = new ItemInstance_Buildable(floorPrefab, true, true, false);
            if (GameReflection.BuildableBlockPrefabs != null && cablePrefabs.Count > 1)
            {
                GameReflection.BuildableBlockPrefabs.SetValue(item.settings_buildable, cablePrefabs.ToArray());
            }

            item.settings_usable = new ItemInstance_Usable(
                "LMB", 0.15f, 0, true, false, PlayerAnimation.Index_1_Point, PlayerAnimation.None, false, false, false, string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameDigitalDataCable);
            return item;
        }

        private static Item_Base BuildStorageDiskItem(
            List<Item_Base> allItems,
            int uniqueIndex,
            string uniqueName,
            string localizationKey,
            string locItemId)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = uniqueName;
            item.Initialize(uniqueIndex, uniqueName, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(uniqueName);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                localizationKey,
                ResolveConfiguredStackSize(uniqueName));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item." + locItemId + ".name");
            item.settings_Inventory.Description = LocalizationStore.T("item." + locItemId + ".desc");
            item.settings_recipe = BuildConfiguredRecipe(allItems, uniqueName);
            return item;
        }

        private static Item_Base BuildWirelessStorageTerminalItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameWirelessStorageTerminal;
            item.Initialize(PluginInfo.ItemIndexWirelessStorageTerminal, PluginInfo.ItemNameWirelessStorageTerminal, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameWirelessStorageTerminal);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/WirelessStorageTerminal",
                ResolveConfiguredStackSize(PluginInfo.ItemNameWirelessStorageTerminal));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.wireless_storage_terminal.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.wireless_storage_terminal.desc");

            item.settings_usable = new ItemInstance_Usable(
                "LMB", 0.22f, 0, true, false, PlayerAnimation.Index_32_MetalDetector, PlayerAnimation.None, false, false, false, string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameWirelessStorageTerminal);
            return item;
        }

        private static Item_Base BuildDigitalFiberConnectorItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameDigitalFiberConnector;
            item.Initialize(PluginInfo.ItemIndexDigitalFiberConnector, PluginInfo.ItemNameDigitalFiberConnector, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = RuntimeServices.VisualDecorator.LoadItemIcon(PluginInfo.ItemNameDigitalFiberConnector);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/DigitalFiberConnector",
                ResolveConfiguredStackSize(PluginInfo.ItemNameDigitalFiberConnector));
            item.settings_Inventory.DisplayName = LocalizationStore.T("item.digital_fiber_connector.name");
            item.settings_Inventory.Description = LocalizationStore.T("item.digital_fiber_connector.desc");

            item.settings_usable = new ItemInstance_Usable(
                "LMB", 0.22f, 0, true, false, PlayerAnimation.Index_32_MetalDetector, PlayerAnimation.None, false, false, false, string.Empty);

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameDigitalFiberConnector);
            return item;
        }

        private static Block CreateDigitalStorageDrivePrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_DigitalStorageDrive",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // Pure 6-bay disk rack: bottom Y = 0.14m for deck/data cable pass-through.
            BoxCollider bodyCol = AddSolidBoxCollider(
                rootObj.transform,
                "DigitalStorageDriveBodyCol",
                new Vector3(0f, 1.04f, -0.04f),
                new Vector3(1.12f, 1.80f, 0.88f));

            AddOverlapBox(
                rootObj.transform,
                "DigitalStorageDriveOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 1.04f, 0f),
                new Vector3(1.18f, 1.80f, 1.04f));

            DigitalStorageDriveNode node = rootObj.GetComponent<DigitalStorageDriveNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<DigitalStorageDriveNode>();
            }

            List<Collider> onOffCols = new List<Collider>();
            onOffCols.Add(bodyCol);

            // 6 physical disk bay interact zones (2 cols x 3 rows, bayIndex = 0..5).
            float[] bayXs = new float[] { -0.22f, 0.22f };
            float[] bayYs = new float[] { 1.12f, 0.88f, 0.64f };
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 2; col++)
                {
                    int bayIndex = row * 2 + col;
                    AddDigitalStorageDriveZone(
                        rootObj.transform,
                        node,
                        bayIndex,
                        "Zone_DriveBay_" + bayIndex.ToString(),
                        new Vector3(bayXs[col], bayYs[row], 0.46f),
                        new Vector3(0.38f, 0.20f, 0.18f),
                        onOffCols);
                }
            }

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { bodyCol },
                onOffCols.ToArray());

            return block;
        }

        private static Block CreateDigitalStorageBusPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_DigitalStorageBus",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // Pure 4-side industrial hopper IO hub: bottom Y = 0.14m.
            BoxCollider bodyCol = AddSolidBoxCollider(
                rootObj.transform,
                "DigitalStorageBusBodyCol",
                new Vector3(0f, 0.62f, 0f),
                new Vector3(0.98f, 0.96f, 0.98f));

            AddOverlapBox(
                rootObj.transform,
                "DigitalStorageBusOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.62f, 0f),
                new Vector3(1.06f, 0.96f, 1.06f));

            if (rootObj.GetComponent<DigitalStorageBusNode>() == null)
            {
                rootObj.AddComponent<DigitalStorageBusNode>();
            }

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { bodyCol },
                new Collider[] { bodyCol });

            return block;
        }

        private static Block CreateDigitalStorageTerminalPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_DigitalStorageTerminal",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 1x1 operator console: bottom Y = 0.14m for deck/data cables.
            BoxCollider bodyCol = AddSolidBoxCollider(
                rootObj.transform,
                "DigitalStorageTerminalBodyCol",
                new Vector3(0f, 0.90f, -0.05f),
                new Vector3(1.00f, 1.52f, 0.72f));

            AddOverlapBox(
                rootObj.transform,
                "DigitalStorageTerminalOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.90f, 0f),
                new Vector3(1.06f, 1.52f, 0.86f));

            DigitalStorageTerminalNode node = rootObj.GetComponent<DigitalStorageTerminalNode>();
            if (node == null)
            {
                node = rootObj.AddComponent<DigitalStorageTerminalNode>();
            }

            DigitalStorageTerminalZone zone;
            GameObject zoneObj = CreateInteractZone<DigitalStorageTerminalZone>(
                rootObj.transform,
                "Zone_MeTerminalConsole",
                new Vector3(0f, 1.24f, 0.36f),
                new Vector3(0.92f, 0.76f, 0.30f),
                out zone);
            zone.ownerNode = node;

            BoxCollider zoneCol = zoneObj.GetComponent<BoxCollider>();
            Collider[] onOffCols = zoneCol != null
                ? new Collider[] { bodyCol, zoneCol }
                : new Collider[] { bodyCol };

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { bodyCol },
                onOffCols);

            return block;
        }

        private static Block CreateDigitalStorageWirelessApPrefab(Block template, Item_Base item, List<Item_Base> allItems)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_DigitalStorageWirelessAp",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);
            GameObject rootObj = ctx.RootObj;
            Block block = ctx.Block;
            block.snapsToQuads = true;

            // 1x1 wireless AP transceiver tower: bottom Y = 0.14m.
            BoxCollider bodyCol = AddSolidBoxCollider(
                rootObj.transform,
                "DigitalStorageWirelessApBodyCol",
                new Vector3(0f, 0.66f, 0f),
                new Vector3(0.86f, 1.04f, 0.86f));

            AddOverlapBox(
                rootObj.transform,
                "DigitalStorageWirelessApOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.86f, 0f),
                new Vector3(0.94f, 1.44f, 0.94f));

            if (rootObj.GetComponent<DigitalStorageWirelessApNode>() == null)
            {
                rootObj.AddComponent<DigitalStorageWirelessApNode>();
            }

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { bodyCol },
                new Collider[] { bodyCol });

            return block;
        }

        private static Block CreateDigitalDataCablePrefab(Block template, Item_Base item, DPS targetDps, List<Item_Base> allItems)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = targetDps == DPS.Wall ? "IR_Prefab_MeDataCableWall" : "IR_Prefab_MeDataCable";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject(targetDps == DPS.Wall ? "IR_Prefab_MeDataCableWall" : "IR_Prefab_MeDataCable");
                rootObj.transform.SetParent(_prefabVault.transform, false);
                rootObj.AddComponent<OccupyingComponent>();
                block = rootObj.AddComponent<Block>();
            }

            block.buildableItem = item;
            block.itemToReturnOnDestroy = item;
            block.networkType = NetworkType.None;
            block.networkedBehaviour = null;
            block.networkedIDBehaviour = null;
            block.canBeRemoved = true;
            block.snapsToQuads = (targetDps == DPS.Floor);
            block.isRotateable = false;
            block.canRotateFreely = false;
            block.dpsType = targetDps;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);

            GameObject surfaceFrame = new GameObject("SurfaceFrame");
            surfaceFrame.transform.SetParent(rootObj.transform, false);
            surfaceFrame.transform.localPosition = Vector3.zero;
            surfaceFrame.transform.localRotation = (targetDps == DPS.Wall)
                ? GetSurfaceUpRotationForAxis(block.perpendicularAxis)
                : Quaternion.identity;

            EnsureFallbackStability(rootObj, block, surfaceFrame.transform);
            block.colliderPrefab = null;

            BoxCollider mainCollider = AddSolidBoxCollider(
                surfaceFrame.transform,
                "MeDataCableBodyCollider",
                new Vector3(0f, 0.019f, 0f),
                new Vector3(0.20f, 0.038f, 0.20f));

            AddOverlapBox(
                surfaceFrame.transform,
                "MeDataCableOverlapBox",
                overlapLayer,
                new Vector3(0f, 0.020f, 0f),
                new Vector3(0.20f, 0.040f, 0.20f));

            GameObject interactObj = new GameObject("MeDataCableInteractTrigger");
            interactObj.transform.SetParent(surfaceFrame.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.024f, 0f);
            interactCol.size = new Vector3(0.24f, 0.048f, 0.24f);

            DigitalDataCableNode cableNode = rootObj.AddComponent<DigitalDataCableNode>();
            cableNode.surfaceFrame = surfaceFrame.transform;
            cableNode.interactTriggerObject = interactObj;

            RuntimeServices.VisualDecorator.DecoratePrefab(item.UniqueIndex, rootObj, allItems);

            FinalizePlaceableBlockPrefab(
                block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            return block;
        }

        private static void AddDigitalStorageDriveZone(
            Transform parent,
            DigitalStorageDriveNode owner,
            int bayIndex,
            string zoneName,
            Vector3 center,
            Vector3 size,
            List<Collider> onOffCols)
        {
            DigitalStorageDriveZone zone;
            GameObject zoneObj = CreateInteractZone<DigitalStorageDriveZone>(
                parent,
                zoneName,
                center,
                size,
                out zone);
            zone.ownerNode = owner;
            zone.bayIndex = bayIndex;

            BoxCollider col = zoneObj.GetComponent<BoxCollider>();
            if (col != null)
            {
                onOffCols.Add(col);
            }
        }
    }
}
