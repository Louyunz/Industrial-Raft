using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// 自定义物品与建筑注册中心：
    /// 负责创建、缓存并将自定义 Item_Base 注入到 ItemManager.allAvailableItems 中。
    /// </summary>
    public static class CustomItemRegistry
    {
        private static readonly FieldInfo AllAvailableItemsField =
            typeof(ItemManager).GetField("allAvailableItems", BindingFlags.Static | BindingFlags.NonPublic);

        private static GameObject _prefabVault;
        private static Item_Base _wrenchItem;
        private static Item_Base _generatorItem;
        private static Item_Base _powerCableItem;
        private static Item_Base _cableConnectorItem;
        private static bool _initialized;

        // 自定义建筑 UniqueIndex -> 对应的原版放置规则模板 Item_Base（用于 SO_BlockQuadType / SO_BlockCollisionMask 白名单代理）
        private static readonly Dictionary<int, Item_Base> PlacementTemplateByIndex = new Dictionary<int, Item_Base>();

        public static bool TryGetPlacementTemplate(Item_Base customItem, out Item_Base templateItem)
        {
            templateItem = null;
            if (customItem == null)
            {
                return false;
            }
            return PlacementTemplateByIndex.TryGetValue(customItem.UniqueIndex, out templateItem) && templateItem != null;
        }

        public static Item_Base WrenchItem
        {
            get { return _wrenchItem; }
        }

        public static Item_Base GeneratorItem
        {
            get { return _generatorItem; }
        }

        public static Item_Base PowerCableItem
        {
            get { return _powerCableItem; }
        }

        public static Item_Base CableConnectorItem
        {
            get { return _cableConnectorItem; }
        }

        public static void EnsureRegistered()
        {
            if (AllAvailableItemsField == null)
            {
                return;
            }

            List<Item_Base> allItems = AllAvailableItemsField.GetValue(null) as List<Item_Base>;
            if (allItems == null || allItems.Count == 0)
            {
                return;
            }

            if (!_initialized)
            {
                CreateCustomItems(allItems);
                _initialized = true;
            }

            InjectItemIfMissing(allItems, _wrenchItem);
            InjectItemIfMissing(allItems, _generatorItem);
            InjectItemIfMissing(allItems, _powerCableItem);
            InjectItemIfMissing(allItems, _cableConnectorItem);
            RefreshLocalization();
        }

        public static void RefreshLocalization()
        {
            if (_wrenchItem != null && _wrenchItem.settings_Inventory != null)
            {
                _wrenchItem.settings_Inventory.DisplayName = "工业扳手";
                _wrenchItem.settings_Inventory.Description = "工业化基础工具。左键切换工业机器转速与启停，右键拆除设备上的电缆连接头。";
            }

            if (_generatorItem != null && _generatorItem.settings_Inventory != null)
            {
                _generatorItem.settings_Inventory.DisplayName = "工业原型电机";
                _generatorItem.settings_Inventory.Description = "需要燃料驱动的工业发电机原型。放置后默认静止，按 E 添加木板或生物燃料启动，紧邻甲板电缆可自动并网供电。";
            }

            if (_powerCableItem != null && _powerCableItem.settings_Inventory != null)
            {
                _powerCableItem.settings_Inventory.DisplayName = "甲板电缆";
                _powerCableItem.settings_Inventory.Description = "固定在木筏甲板上的工业电缆建筑。相邻铺设会自动拼接成电网并自动接入紧邻的发电机，带实时通电指示灯。";
            }

            if (_cableConnectorItem != null && _cableConnectorItem.settings_Inventory != null)
            {
                _cableConnectorItem.settings_Inventory.DisplayName = "电缆连接头";
                _cableConnectorItem.settings_Inventory.Description = "末端双极接线头。手持后左键依次点击甲板电缆接线盒和附近的电池充电座即可接入供电，右键取消或拆除。";
            }
        }

        private static void InjectItemIfMissing(List<Item_Base> list, Item_Base item)
        {
            if (item == null)
            {
                return;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].UniqueIndex == item.UniqueIndex)
                {
                    return;
                }
            }
            list.Add(item);
        }

        private static void EnsurePrefabVault()
        {
            if (_prefabVault != null)
            {
                return;
            }
            _prefabVault = new GameObject("IndustrialRaft_PrefabVault");
            _prefabVault.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_prefabVault);
        }

        private static Item_Base FindVanillaItem(List<Item_Base> allItems, string uniqueName)
        {
            for (int i = 0; i < allItems.Count; i++)
            {
                if (allItems[i] != null && allItems[i].UniqueName == uniqueName)
                {
                    return allItems[i];
                }
            }
            return null;
        }

        private static Block FindCleanPlaceableTemplate(List<Item_Base> allItems, out Item_Base templateItem)
        {
            templateItem = null;
            string[] preferred = new string[]
            {
                "Placeable_Table_Square_Small",
                "Placeable_Table_Basic",
                "Placeable_Chair_Stool_Small",
                "Placeable_Bookpile",
                "Placeable_Clock_Basic"
            };

            for (int i = 0; i < preferred.Length; i++)
            {
                Item_Base candidate = FindVanillaItem(allItems, preferred[i]);
                if (candidate != null && candidate.settings_buildable != null && candidate.settings_buildable.HasBuildablePrefabs)
                {
                    Block prefab = candidate.settings_buildable.GetBlockPrefab(DPS.Floor);
                    if (prefab == null)
                    {
                        prefab = candidate.settings_buildable.GetBlockPrefab(0);
                    }
                    if (prefab != null && prefab.GetType() == typeof(Block) && prefab.dpsType == DPS.Floor)
                    {
                        templateItem = candidate;
                        return prefab;
                    }
                }
            }

            for (int i = 0; i < allItems.Count; i++)
            {
                Item_Base candidate = allItems[i];
                if (candidate != null
                    && candidate.settings_buildable != null
                    && candidate.settings_buildable.Placeable
                    && candidate.settings_buildable.HasBuildablePrefabs)
                {
                    Block prefab = candidate.settings_buildable.GetBlockPrefab(DPS.Floor);
                    if (prefab != null && prefab.GetType() == typeof(Block))
                    {
                        templateItem = candidate;
                        return prefab;
                    }
                }
            }

            return null;
        }

        private static void CreateCustomItems(List<Item_Base> allItems)
        {
            EnsurePrefabVault();

            Item_Base plank = FindVanillaItem(allItems, "Plank");
            Item_Base plastic = FindVanillaItem(allItems, "Plastic");
            Item_Base thatch = FindVanillaItem(allItems, "Thatch");
            Item_Base copperIngot = FindVanillaItem(allItems, "CopperIngot");

            _wrenchItem = BuildWrenchItem(plank, plastic);
            _generatorItem = BuildPrototypeGeneratorItem(allItems, plank, plastic);
            _powerCableItem = BuildPowerCableItem(allItems, thatch, copperIngot);
            _cableConnectorItem = BuildCableConnectorItem(thatch, copperIngot);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(
                    string.Format("[IndustrialRaft] Registered custom items: {0} ({1}), {2} ({3}), {4} ({5}), {6} ({7})",
                        PluginInfo.ItemNameWrench, PluginInfo.ItemIndexWrench,
                        PluginInfo.ItemNamePrototypeGenerator, PluginInfo.ItemIndexPrototypeGenerator,
                        PluginInfo.ItemNamePowerCable, PluginInfo.ItemIndexPowerCable,
                        PluginInfo.ItemNameCableConnector, PluginInfo.ItemIndexCableConnector));
            }
        }

        private static CostMultiple[] BuildSimpleCost(Item_Base plank, int plankCount, Item_Base plastic, int plasticCount)
        {
            List<CostMultiple> costs = new List<CostMultiple>();
            if (plank != null && plankCount > 0)
            {
                costs.Add(new CostMultiple(new Item_Base[] { plank }, plankCount));
            }
            if (plastic != null && plasticCount > 0)
            {
                costs.Add(new CostMultiple(new Item_Base[] { plastic }, plasticCount));
            }
            return costs.ToArray();
        }

        private static void InitDefaultEmptySettings(Item_Base item)
        {
            item.settings_cookable = new ItemInstance_Cookable(1, 1f, new Cost());
            item.settings_consumeable = new ItemInstance_Consumeable(0f, 0f, 0f, 0f, false, new Cost(), FoodType.None, FoodForm.None);
            item.settings_equipment = new ItemInstance_Equipment(EquipSlotType.None);
            item.settings_buildable = new ItemInstance_Buildable(null, false, false, false);
            item.settings_usable = new ItemInstance_Usable(string.Empty, 0.25f, 0, false, false, PlayerAnimation.None, PlayerAnimation.None, false, false, false, string.Empty);
        }

        private static Item_Base BuildWrenchItem(Item_Base plank, Item_Base plastic)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameWrench;
            item.Initialize(PluginInfo.ItemIndexWrench, PluginInfo.ItemNameWrench, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateWrenchIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/IndustrialWrench", 1);
            item.settings_Inventory.DisplayName = "工业扳手";
            item.settings_Inventory.Description = "工业化基础工具。手持后对准工业机器左键可切换转速挡位与启停。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.35f,
                0,
                true,
                false,
                PlayerAnimation.Index_4_HammerAxe,
                PlayerAnimation.Trigger_ItemHitTrigger,
                false,
                false,
                false,
                "ItemHitTrigger");

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Tools, true, true, string.Empty, 0);
            recipe.NewCost = BuildSimpleCost(plank, 1, plastic, 1);
            item.settings_recipe = recipe;

            return item;
        }

        private static Item_Base BuildPrototypeGeneratorItem(List<Item_Base> allItems, Item_Base plank, Item_Base plastic)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNamePrototypeGenerator;
            item.Initialize(PluginInfo.ItemIndexPrototypeGenerator, PluginInfo.ItemNamePrototypeGenerator, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateGeneratorIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PrototypeGenerator", 5);
            item.settings_Inventory.DisplayName = "工业原型电机";
            item.settings_Inventory.Description = "带实时运转动画的测试用工业建筑。放置后自动运转，按 E 启停，用工业扳手左键调速。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                PlacementTemplateByIndex[item.UniqueIndex] = templateItem;
            }
            Block customPrefab = CreatePrototypeGeneratorPrefab(template, item);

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

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = BuildSimpleCost(plank, 2, plastic, 2);
            item.settings_recipe = recipe;

            return item;
        }

        private static Item_Base BuildPowerCableItem(List<Item_Base> allItems, Item_Base thatch, Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNamePowerCable;
            item.Initialize(PluginInfo.ItemIndexPowerCable, PluginInfo.ItemNamePowerCable, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateCopperWireIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/PowerCable", 20);
            item.settings_Inventory.DisplayName = "甲板电缆";
            item.settings_Inventory.Description = "固定在木筏甲板上的工业电缆建筑。相邻铺设会自动拼接成电网并自动接入紧邻的发电机，带实时通电指示灯。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                PlacementTemplateByIndex[item.UniqueIndex] = templateItem;
            }
            Block customPrefab = CreateDeckCablePrefab(template, item);

            item.settings_buildable = new ItemInstance_Buildable(customPrefab, true, true, false);
            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.15f,
                0,
                true,
                false,
                PlayerAnimation.Index_1_Point,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = BuildSimpleCost(thatch, 2, copperIngot, 1);
            item.settings_recipe = recipe;

            return item;
        }

        private static Item_Base BuildCableConnectorItem(Item_Base thatch, Item_Base copperIngot)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameCableConnector;
            item.Initialize(PluginInfo.ItemIndexCableConnector, PluginInfo.ItemNameCableConnector, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.CreateCopperWireIcon();
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/CableConnector", 20);
            item.settings_Inventory.DisplayName = "电缆连接头";
            item.settings_Inventory.Description = "末端双极接线头。手持后左键依次点击甲板电缆接线盒和附近的电池充电座即可接入供电，右键取消或拆除。";

            item.settings_usable = new ItemInstance_Usable(
                "LMB",
                0.25f,
                0,
                true,
                false,
                PlayerAnimation.Index_5_HoldItem,
                PlayerAnimation.None,
                false,
                false,
                false,
                string.Empty);

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Resources, true, true, string.Empty, 0);
            recipe.NewCost = BuildSimpleCost(thatch, 1, copperIngot, 1);
            item.settings_recipe = recipe;

            return item;
        }

        private static Block CreateDeckCablePrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_DeckCable";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_DeckCable");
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
            block.snapsToQuads = true;
            block.isRotateable = false;
            block.canRotateFreely = false;
            block.dpsType = DPS.Floor;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;

            Material boxMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Box", new Color(0.18f, 0.20f, 0.24f, 1f), 0.55f, 0.45f, Color.black);
            Material cableMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Rubber", new Color(0.09f, 0.10f, 0.11f, 1f), 0.10f, 0.35f, Color.black);
            Material clampMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Clamp", new Color(0.62f, 0.66f, 0.70f, 1f), 0.80f, 0.65f, Color.black);
            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_DeckCable_Led", new Color(0.60f, 0.14f, 0.14f, 1f), 0.10f, 0.80f, new Color(0.25f, 0.05f, 0.05f, 1f));

            // 中心贴地接线盒与固定底板（高 0.075m，踩上去不卡脚，绝不穿模到楼下）
            CreateVisualPart("BaseFlange", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.012f, 0f), new Vector3(0.32f, 0.024f, 0.32f), Quaternion.identity, clampMat);
            CreateVisualPart("JunctionBox", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.042f, 0f), new Vector3(0.22f, 0.060f, 0.22f), Quaternion.identity, boxMat);
            CreateVisualPart("TopGland", PrimitiveType.Cylinder, visualRoot.transform,
                new Vector3(0f, 0.076f, 0f), new Vector3(0.075f, 0.016f, 0.075f), Quaternion.identity, cableMat);
            GameObject ledObj = CreateVisualPart("PowerIndicator", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0.065f, 0.076f, 0.065f), new Vector3(0.048f, 0.014f, 0.048f), Quaternion.identity, ledMat);

            // 6 方向自动拼接电缆臂（水平臂长 0.75m 刚好衔接 1.5m 格距，带金属压片卡扣）
            GameObject armPosX = CreateHorizontalCableArm("Arm_PosX", visualRoot.transform, Vector3.right, cableMat, clampMat);
            GameObject armNegX = CreateHorizontalCableArm("Arm_NegX", visualRoot.transform, Vector3.left, cableMat, clampMat);
            GameObject armPosZ = CreateHorizontalCableArm("Arm_PosZ", visualRoot.transform, Vector3.forward, cableMat, clampMat);
            GameObject armNegZ = CreateHorizontalCableArm("Arm_NegZ", visualRoot.transform, Vector3.back, cableMat, clampMat);
            GameObject armPosY = CreateVerticalCableArm("Arm_PosY", visualRoot.transform, 1f, cableMat, clampMat);
            GameObject armNegY = CreateVerticalCableArm("Arm_NegY", visualRoot.transform, -1f, cableMat, clampMat);

            armPosX.SetActive(false);
            armNegX.SetActive(false);
            armPosZ.SetActive(false);
            armNegZ.SetActive(false);
            armPosY.SetActive(false);
            armNegY.SetActive(false);

            // 低矮主碰撞体与独立交互碰撞体
            BoxCollider mainCollider = rootObj.GetComponent<BoxCollider>();
            if (mainCollider == null)
            {
                mainCollider = rootObj.AddComponent<BoxCollider>();
            }
            mainCollider.center = new Vector3(0f, 0.05f, 0f);
            mainCollider.size = new Vector3(0.40f, 0.10f, 0.40f);

            GameObject interactObj = new GameObject("CableInteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.08f, 0f);
            interactCol.size = new Vector3(0.48f, 0.18f, 0.48f);

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            DeckCableNode cableNode = rootObj.AddComponent<DeckCableNode>();
            cableNode.armPosX = armPosX;
            cableNode.armNegX = armNegX;
            cableNode.armPosZ = armPosZ;
            cableNode.armNegZ = armNegZ;
            cableNode.armPosY = armPosY;
            cableNode.armNegY = armNegY;
            cableNode.indicatorRenderer = ledObj.GetComponent<Renderer>();
            cableNode.interactTriggerObject = interactObj;

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            return block;
        }

        private static GameObject CreateHorizontalCableArm(string name, Transform parent, Vector3 dir, Material cableMat, Material clampMat)
        {
            GameObject arm = new GameObject(name);
            arm.transform.SetParent(parent, false);
            arm.transform.localPosition = Vector3.zero;

            // 电缆管长 0.76m（略多 1cm 防止接缝）
            Quaternion cylRot = (Mathf.Abs(dir.x) > 0.5f)
                ? Quaternion.Euler(0f, 0f, 90f)
                : Quaternion.Euler(90f, 0f, 0f);

            CreateVisualPart("CableTube", PrimitiveType.Cylinder, arm.transform,
                dir * 0.38f + new Vector3(0f, 0.032f, 0f),
                new Vector3(0.052f, 0.38f, 0.052f),
                cylRot,
                cableMat);

            // 两个贴合甲板的金属压片固定卡扣
            Vector3 clampScale = (Mathf.Abs(dir.x) > 0.5f)
                ? new Vector3(0.045f, 0.068f, 0.11f)
                : new Vector3(0.11f, 0.068f, 0.045f);

            CreateVisualPart("Clamp_Inner", PrimitiveType.Cube, arm.transform,
                dir * 0.28f + new Vector3(0f, 0.034f, 0f), clampScale, Quaternion.identity, clampMat);
            CreateVisualPart("Clamp_Outer", PrimitiveType.Cube, arm.transform,
                dir * 0.60f + new Vector3(0f, 0.034f, 0f), clampScale, Quaternion.identity, clampMat);

            return arm;
        }

        private static GameObject CreateVerticalCableArm(string name, Transform parent, float signY, Material cableMat, Material clampMat)
        {
            GameObject arm = new GameObject(name);
            arm.transform.SetParent(parent, false);
            arm.transform.localPosition = Vector3.zero;

            float halfLen = 0.62f;
            CreateVisualPart("VerticalTube", PrimitiveType.Cylinder, arm.transform,
                new Vector3(0f, signY * halfLen, 0f),
                new Vector3(0.052f, halfLen, 0.052f),
                Quaternion.identity,
                cableMat);

            CreateVisualPart("VerticalCollar", PrimitiveType.Cylinder, arm.transform,
                new Vector3(0f, signY * 0.25f, 0f),
                new Vector3(0.075f, 0.03f, 0.075f),
                Quaternion.identity,
                clampMat);

            return arm;
        }

        private static Block CreatePrototypeGeneratorPrefab(Block template, Item_Base item)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = "IR_Prefab_PrototypeGenerator";
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject("IR_Prefab_PrototypeGenerator");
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
            block.isRotateable = true;
            block.canRotateFreely = false;
            block.rotateAmount = 90f;
            // 必须设为 DPS.Floor，否则瞄准木筏地板/地基（DPS.Floor）时 GetBlockPrefab 会返回 null 导致虚影隐藏且无法放置
            block.dpsType = DPS.Floor;

            // 构建工业原型电机多部件模型与动画节点
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;

            Material baseMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Base", new Color(0.20f, 0.23f, 0.27f, 1f), 0.55f, 0.45f, Color.black);
            Material bodyMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Body", new Color(0.24f, 0.44f, 0.58f, 1f), 0.45f, 0.55f, Color.black);
            Material rotorMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Rotor", new Color(0.95f, 0.62f, 0.12f, 1f), 0.65f, 0.60f, Color.black);
            Material pistonMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Piston", new Color(0.78f, 0.82f, 0.86f, 1f), 0.75f, 0.70f, Color.black);
            Material ledMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Mat_Led", new Color(0.18f, 0.96f, 0.44f, 1f), 0.10f, 0.85f, new Color(0.18f, 0.96f, 0.44f, 1f));

            // 1. 底座
            CreateVisualPart("BasePlate", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.08f, 0f), new Vector3(1.15f, 0.16f, 1.15f), Quaternion.identity, baseMat);

            // 2. 主机箱
            CreateVisualPart("MainHousing", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.52f, 0f), new Vector3(0.86f, 0.72f, 0.86f), Quaternion.identity, bodyMat);

            // 3. 旋转转子（安装在正面，围绕局部 Z 轴高速旋转）
            GameObject rotorPivot = new GameObject("RotorPivot");
            rotorPivot.transform.SetParent(visualRoot.transform, false);
            rotorPivot.transform.localPosition = new Vector3(0f, 0.54f, 0.48f);

            CreateVisualPart("RotorHub", PrimitiveType.Cylinder, rotorPivot.transform,
                Vector3.zero, new Vector3(0.24f, 0.08f, 0.24f), Quaternion.Euler(90f, 0f, 0f), baseMat);

            CreateVisualPart("RotorBladeHorizontal", PrimitiveType.Cube, rotorPivot.transform,
                Vector3.zero, new Vector3(0.68f, 0.12f, 0.06f), Quaternion.identity, rotorMat);

            CreateVisualPart("RotorBladeVertical", PrimitiveType.Cube, rotorPivot.transform,
                Vector3.zero, new Vector3(0.12f, 0.68f, 0.06f), Quaternion.identity, rotorMat);

            // 4. 顶部往复活塞
            GameObject pistonPivot = new GameObject("PistonPivot");
            pistonPivot.transform.SetParent(visualRoot.transform, false);
            pistonPivot.transform.localPosition = new Vector3(0f, 1.02f, 0f);

            CreateVisualPart("PistonRod", PrimitiveType.Cylinder, pistonPivot.transform,
                Vector3.zero, new Vector3(0.16f, 0.24f, 0.16f), Quaternion.identity, pistonMat);

            CreateVisualPart("PistonCap", PrimitiveType.Cube, pistonPivot.transform,
                new Vector3(0f, 0.24f, 0f), new Vector3(0.46f, 0.10f, 0.46f), Quaternion.identity, rotorMat);

            // 5. 运行状态指示灯
            GameObject ledObj = CreateVisualPart("StatusIndicator", PrimitiveType.Sphere, visualRoot.transform,
                new Vector3(0.32f, 0.94f, 0.32f), new Vector3(0.16f, 0.16f, 0.16f), Quaternion.identity, ledMat);

            // 配置交互与主物理碰撞体
            BoxCollider mainCollider = rootObj.GetComponent<BoxCollider>();
            if (mainCollider == null)
            {
                mainCollider = rootObj.AddComponent<BoxCollider>();
            }
            mainCollider.center = new Vector3(0f, 0.62f, 0f);
            mainCollider.size = new Vector3(1.10f, 1.24f, 1.10f);

            // 挂载动画与射线交互组件
            PrototypeGeneratorAnimator animator = rootObj.GetComponent<PrototypeGeneratorAnimator>();
            if (animator == null)
            {
                animator = rootObj.AddComponent<PrototypeGeneratorAnimator>();
            }
            animator.rotorTransform = rotorPivot.transform;
            animator.pistonTransform = pistonPivot.transform;
            animator.indicatorRenderer = ledObj.GetComponent<Renderer>();

            RaycastInteractable raycast = rootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = rootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            // 创建位于 RaycastInteractable 层的独立交互碰撞体，确保 Helper.FindInteractable 能稳定命中
            GameObject interactObj = new GameObject("InteractTrigger");
            interactObj.transform.SetParent(rootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            interactObj.transform.localRotation = Quaternion.identity;
            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.62f, 0f);
            interactCol.size = new Vector3(1.16f, 1.30f, 1.16f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            animator.interactTriggerObject = interactObj;

            block.onoffColliders = new Collider[] { mainCollider, interactCol };
            block.blockColliders = new BoxCollider[] { mainCollider };

            OccupyingComponent occ = rootObj.GetComponent<OccupyingComponent>();
            if (occ != null)
            {
                occ.FindRenderers();
            }

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built PrototypeGenerator prefab (template={0}, dpsType={1}, renderers={2})",
                    template != null ? template.name : "none",
                    block.dpsType,
                    occ != null && occ.renderers != null ? occ.renderers.Length : 0));
            }

            return block;
        }

        private static void StripTemplateVisuals(GameObject rootObj)
        {
            // 移除根节点上原有 MeshRenderer / MeshFilter，保留 Block 与框架组件
            MeshRenderer rootMr = rootObj.GetComponent<MeshRenderer>();
            if (rootMr != null)
            {
                UnityEngine.Object.DestroyImmediate(rootMr);
            }
            MeshFilter rootMf = rootObj.GetComponent<MeshFilter>();
            if (rootMf != null)
            {
                UnityEngine.Object.DestroyImmediate(rootMf);
            }

            // 保留挂有 AdvancedCollision / StableComponent / GizmoBox 的子节点（稳定性检测依赖 GizmoBox），清理其余旧模型子节点
            List<GameObject> toDestroy = new List<GameObject>();
            for (int i = 0; i < rootObj.transform.childCount; i++)
            {
                Transform child = rootObj.transform.GetChild(i);
                bool keepChild = child.GetComponentInChildren<AdvancedCollision>(true) != null
                    || child.GetComponentInChildren<StableComponent>(true) != null
                    || child.GetComponentInChildren<GizmoBox>(true) != null;

                if (!keepChild)
                {
                    toDestroy.Add(child.gameObject);
                }
                else
                {
                    // 如果保留节点本身带有渲染器，移除渲染器但保留碰撞/稳定性组件
                    Renderer[] childRends = child.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < childRends.Length; r++)
                    {
                        UnityEngine.Object.DestroyImmediate(childRends[r]);
                    }
                    MeshFilter[] childFilters = child.GetComponentsInChildren<MeshFilter>(true);
                    for (int f = 0; f < childFilters.Length; f++)
                    {
                        UnityEngine.Object.DestroyImmediate(childFilters[f]);
                    }
                }
            }

            for (int i = 0; i < toDestroy.Count; i++)
            {
                UnityEngine.Object.DestroyImmediate(toDestroy[i]);
            }
        }

        private static GameObject CreateVisualPart(
            string name,
            PrimitiveType primitiveType,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Quaternion localRot,
            Material material)
        {
            GameObject part = GameObject.CreatePrimitive(primitiveType);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = localRot;
            part.transform.localScale = localScale;

            Collider col = part.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.DestroyImmediate(col);
            }

            Renderer rend = part.GetComponent<Renderer>();
            if (rend != null && material != null)
            {
                rend.sharedMaterial = material;
            }
            return part;
        }

        public static GameObject CreateWrenchVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
        {
            GameObject visualRoot = new GameObject("IR_WrenchVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            Material handleMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Wrench_Handle", new Color(0.88f, 0.40f, 0.12f, 1f), 0.15f, 0.45f, Color.black);
            Material steelMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Wrench_Steel", new Color(0.76f, 0.82f, 0.88f, 1f), 0.80f, 0.65f, Color.black);

            // 握把
            CreateVisualPart("Handle", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, -0.08f, 0f), new Vector3(0.045f, 0.24f, 0.032f), Quaternion.identity, handleMat);

            // 金属颈部
            CreateVisualPart("Shaft", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.12f, 0f), new Vector3(0.036f, 0.22f, 0.022f), Quaternion.identity, steelMat);

            // C 型钳头（底梁 + 左右钳爪）
            CreateVisualPart("JawBase", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0f, 0.24f, 0f), new Vector3(0.12f, 0.04f, 0.028f), Quaternion.identity, steelMat);
            CreateVisualPart("JawLeft", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(-0.045f, 0.29f, 0f), new Vector3(0.032f, 0.09f, 0.028f), Quaternion.identity, steelMat);
            CreateVisualPart("JawRight", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0.045f, 0.29f, 0f), new Vector3(0.032f, 0.09f, 0.028f), Quaternion.identity, steelMat);

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        public static GameObject CreateWrenchHandObject(Transform parent, int layer, bool includeFallbackVisual)
        {
            GameObject root = new GameObject("IR_Hand_IndustrialWrench");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            IndustrialWrenchBehaviour behaviour = root.AddComponent<IndustrialWrenchBehaviour>();

            if (includeFallbackVisual)
            {
                GameObject visualRoot = CreateWrenchVisualModel(
                    root.transform,
                    new Vector3(0.32f, -0.26f, 0.58f),
                    Quaternion.Euler(14f, -22f, 18f),
                    layer);
                visualRoot.SetActive(true);
                behaviour.visualRoot = visualRoot.transform;
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }

        public static GameObject CreateWireVisualModel(Transform parent, Vector3 localPos, Quaternion localRot, int layer)
        {
            GameObject visualRoot = new GameObject("IR_WireVisual");
            visualRoot.transform.SetParent(parent, false);
            visualRoot.transform.localPosition = localPos;
            visualRoot.transform.localRotation = localRot;
            visualRoot.transform.localScale = Vector3.one;

            Material blackMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Black", new Color(0.10f, 0.11f, 0.13f, 1f), 0.15f, 0.35f, Color.black);
            Material copperMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Copper", new Color(0.88f, 0.50f, 0.22f, 1f), 0.85f, 0.70f, Color.black);
            Material redMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Red", new Color(0.92f, 0.18f, 0.18f, 1f), 0.10f, 0.45f, Color.black);
            Material blueMat = ProceduralAssetFactory.CreateSolidMaterial("IR_WireHand_Blue", new Color(0.18f, 0.48f, 0.96f, 1f), 0.10f, 0.45f, Color.black);

            // 线圈主体
            CreateVisualPart("SpoolCore", PrimitiveType.Cylinder, visualRoot.transform,
                Vector3.zero, new Vector3(0.12f, 0.04f, 0.12f), Quaternion.Euler(90f, 0f, 0f), blackMat);
            CreateVisualPart("CopperRing", PrimitiveType.Cylinder, visualRoot.transform,
                Vector3.zero, new Vector3(0.08f, 0.045f, 0.08f), Quaternion.Euler(90f, 0f, 0f), copperMat);

            // 伸出的红/蓝线头
            CreateVisualPart("RedLead", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(-0.03f, 0.09f, 0f), new Vector3(0.016f, 0.10f, 0.016f), Quaternion.Euler(0f, 0f, 18f), redMat);
            CreateVisualPart("BlueLead", PrimitiveType.Cube, visualRoot.transform,
                new Vector3(0.03f, 0.09f, 0f), new Vector3(0.016f, 0.10f, 0.016f), Quaternion.Euler(0f, 0f, -18f), blueMat);

            ProceduralAssetFactory.SetLayerRecursively(visualRoot, layer);
            visualRoot.SetActive(false);
            return visualRoot;
        }

        public static GameObject CreateWireHandObject(Transform parent, int layer, bool includeFallbackVisual)
        {
            GameObject root = new GameObject("IR_Hand_CopperWire");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            root.AddComponent<WireToolBehaviour>();

            if (includeFallbackVisual)
            {
                GameObject visualRoot = CreateWireVisualModel(
                    root.transform,
                    new Vector3(0.28f, -0.22f, 0.50f),
                    Quaternion.Euler(10f, -15f, 0f),
                    layer);
                visualRoot.SetActive(true);
            }

            ProceduralAssetFactory.SetLayerRecursively(root, layer);
            root.SetActive(false);
            return root;
        }
    }
}
