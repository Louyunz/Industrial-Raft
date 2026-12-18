using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public enum ElectricToolKind
    {
        None = 0,
        Knife = 1,
        Bow = 2,
        Axe = 3,
        Shovel = 4
    }

    /// <summary>
    /// 挂在克隆后的电动工具逻辑节点上，用于补丁高效识别当前激活的电动工具类型。
    /// </summary>
    public class ElectricToolTag : MonoBehaviour
    {
        public ElectricToolKind Kind;
    }

    /// <summary>
    /// 电动工具套装（电动刀、电动弓、电动斧、电动铲）的物品构造、占位模型克隆、高效参数调优与充放电核心系统。
    /// </summary>
    public static class ElectricToolSystem
    {
        public const int KnifeMaxCharge = 120;
        public const int BowMaxCharge = 100;
        public const int AxeMaxCharge = 150;
        public const int ShovelMaxCharge = 120;

        // 充满一把电动工具所需工业电网储能（Wh）
        public const float FullChargeEnergyWh = 15f;

        private static readonly FieldInfo AnimEventConnectionsField =
            typeof(AnimationEventCaller).GetField("connections", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo MeleeDamageField =
            typeof(MeleeWeapon).GetField("damage", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo MeleeRangeField =
            typeof(MeleeWeapon).GetField("attackRange", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo MeleeSphereRadiusField =
            typeof(MeleeWeapon).GetField("sphereRadius", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo BowAnimatorField =
            typeof(ThrowableComponent_Bow).GetField("bowAnimator", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ChargeSpeedField =
            typeof(ChargeMeter).GetField("chargeSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ThrowForceField =
            typeof(ThrowableComponent).GetField("throwForce", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ShovelRangeField =
            typeof(Shovel).GetField("useRange", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ChannelTimeField =
            typeof(UseableItem).GetField("originItemChannelTime", BindingFlags.Instance | BindingFlags.NonPublic);

        public static bool IsElectricTool(Item_Base item)
        {
            return GetToolKind(item) != ElectricToolKind.None;
        }

        public static ElectricToolKind GetToolKind(Item_Base item)
        {
            if (item == null)
            {
                return ElectricToolKind.None;
            }
            switch (item.UniqueIndex)
            {
                case PluginInfo.ItemIndexElectricKnife: return ElectricToolKind.Knife;
                case PluginInfo.ItemIndexElectricBow: return ElectricToolKind.Bow;
                case PluginInfo.ItemIndexElectricAxe: return ElectricToolKind.Axe;
                case PluginInfo.ItemIndexElectricShovel: return ElectricToolKind.Shovel;
                default: return ElectricToolKind.None;
            }
        }

        /// <summary>
        /// 电动工具以 Uses == 1 作为 0% 耗尽阈值（永不因 Uses 归零被原版背包销毁）。
        /// </summary>
        public static bool IsDepleted(ItemInstance inst)
        {
            if (inst == null || !IsElectricTool(inst.baseItem))
            {
                return false;
            }
            return inst.Uses <= 1;
        }

        public static bool NeedsCharge(ItemInstance inst)
        {
            if (inst == null || !IsElectricTool(inst.baseItem))
            {
                return false;
            }
            return inst.Uses < inst.baseItem.MaxUses;
        }

        public static int GetChargePercent(ItemInstance inst)
        {
            if (inst == null || inst.baseItem == null || inst.baseItem.MaxUses <= 1)
            {
                return 0;
            }
            float pct = (inst.Uses - 1f) / (inst.baseItem.MaxUses - 1f);
            return Mathf.Clamp(Mathf.RoundToInt(pct * 100f), 0, 100);
        }

        public static ItemInstance GetHeldElectricTool(Network_Player player, out Slot hotbarSlot)
        {
            hotbarSlot = null;
            if (player == null || player.Inventory == null)
            {
                return null;
            }
            Slot slot = player.Inventory.GetSelectedHotbarSlot();
            if (slot == null || slot.IsEmpty || slot.itemInstance == null || !IsElectricTool(slot.itemInstance.baseItem))
            {
                return null;
            }
            hotbarSlot = slot;
            return slot.itemInstance;
        }

        public static Item_Base BuildElectricToolItem(
            List<Item_Base> allItems,
            ElectricToolKind kind,
            int uniqueIndex,
            string uniqueName,
            string displayName,
            string description,
            int maxCharge,
            string[] vanillaTemplateNames,
            float cooldownMultiplier,
            CostMultiple[] recipeCosts)
        {
            Item_Base template = FindFirstVanilla(allItems, vanillaTemplateNames);

            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = uniqueName;
            item.Initialize(uniqueIndex, uniqueName, maxCharge);

            item.settings_cookable = new ItemInstance_Cookable(1, 1f, new Cost());
            item.settings_consumeable = new ItemInstance_Consumeable(0f, 0f, 0f, 0f, false, new Cost(), FoodType.None, FoodForm.None);
            item.settings_equipment = new ItemInstance_Equipment(EquipSlotType.None);
            item.settings_buildable = new ItemInstance_Buildable(null, false, false, false);

            Sprite icon = CreateElectricToolIcon(kind);
            item.settings_Inventory = new ItemInstance_Inventory(icon, "IR/Item/" + uniqueName, 1);
            item.settings_Inventory.DisplayName = displayName;
            item.settings_Inventory.Description = description;

            if (template != null && template.settings_usable != null)
            {
                ItemInstance_Usable tu = template.settings_usable;
                float cd = Mathf.Max(0.12f, tu.UseButtonCooldown * cooldownMultiplier);
                item.settings_usable = new ItemInstance_Usable(
                    tu.GetUseButtonName(),
                    cd,
                    tu.ConsumeUseAmount,
                    tu.AllowHoldButton(),
                    tu.LockItemDuringCooldown,
                    tu.AnimationOnSelect,
                    tu.AnimationOnUse,
                    tu.ForceAnimationIndex,
                    tu.SetTriggering,
                    tu.IsUsable(),
                    tu.ResetTriggerOnDeselect);
            }
            else
            {
                item.settings_usable = new ItemInstance_Usable(
                    "LMB", 0.3f, 0, true, false,
                    PlayerAnimation.Index_4_HammerAxe, PlayerAnimation.Trigger_ItemHitTrigger,
                    false, false, true, "ItemHitTrigger");
            }

            ItemInstance_Recipe recipe = new ItemInstance_Recipe(CraftingCategory.Tools, true, true, string.Empty, 0);
            recipe.NewCost = recipeCosts;
            item.settings_recipe = recipe;

            return item;
        }

        public static CostMultiple[] BuildToolRecipe(List<Item_Base> allItems, int metalCount, int boltCount, int circuitCount, int batteryCount)
        {
            List<CostMultiple> costs = new List<CostMultiple>();
            AddCost(costs, FindFirstVanilla(allItems, new[] { "MetalIngot", "CopperIngot", "Scrap" }), metalCount);
            AddCost(costs, FindFirstVanilla(allItems, new[] { "Bolt", "Hinge", "Nail" }), boltCount);
            AddCost(costs, FindFirstVanilla(allItems, new[] { "CircuitBoard", "CopperIngot", "Plastic" }), circuitCount);
            AddCost(costs, FindFirstVanilla(allItems, new[] { "Battery", "Plastic" }), batteryCount);
            if (costs.Count == 0)
            {
                AddCost(costs, FindFirstVanilla(allItems, new[] { "Plank" }), 2);
            }
            return costs.ToArray();
        }

        private static void AddCost(List<CostMultiple> list, Item_Base item, int amount)
        {
            if (item != null && amount > 0)
            {
                list.Add(new CostMultiple(new Item_Base[] { item }, amount));
            }
        }

        private static Item_Base FindFirstVanilla(List<Item_Base> allItems, string[] names)
        {
            if (allItems == null || names == null)
            {
                return null;
            }
            for (int n = 0; n < names.Length; n++)
            {
                for (int i = 0; i < allItems.Count; i++)
                {
                    if (allItems[i] != null && allItems[i].UniqueName == names[n])
                    {
                        return allItems[i];
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// 在 UseItemController.Awake 中克隆原版刀/弓/斧/铲连接，绑定动画事件与高效率参数，并染色作为工业临时模型占位。
        /// </summary>
        public static void RegisterElectricToolsOnController(UseItemController controller, Dictionary<string, ItemConnection> dict)
        {
            if (controller == null || dict == null || controller.allConnections == null)
            {
                return;
            }

            RegisterSingleClonedTool(controller, dict, CustomItemRegistry.ElectricKnifeItem, ElectricToolKind.Knife,
                new[] { "Machete" }, typeof(Machete));
            RegisterSingleClonedTool(controller, dict, CustomItemRegistry.ElectricBowItem, ElectricToolKind.Bow,
                new[] { "Bow" }, typeof(ThrowableComponent_Bow));
            RegisterSingleClonedTool(controller, dict, CustomItemRegistry.ElectricAxeItem, ElectricToolKind.Axe,
                new[] { "Axe", "Axe_Stone" }, typeof(Axe));
            RegisterSingleClonedTool(controller, dict, CustomItemRegistry.ElectricShovelItem, ElectricToolKind.Shovel,
                new[] { "Shovel" }, typeof(Shovel));
        }

        private static void RegisterSingleClonedTool(
            UseItemController controller,
            Dictionary<string, ItemConnection> dict,
            Item_Base customItem,
            ElectricToolKind kind,
            string[] templateNames,
            Type requiredComponentType)
        {
            if (customItem == null || dict.ContainsKey(customItem.UniqueName))
            {
                return;
            }

            ItemConnection templateConn = FindTemplateConnection(controller.allConnections, templateNames, requiredComponentType);
            if (templateConn == null || templateConn.obj == null)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] Could not find vanilla tool template for " + customItem.UniqueName);
                }
                return;
            }

            bool wasTemplateActive = templateConn.obj.activeSelf;
            templateConn.obj.SetActive(false);

            GameObject clonedObj = UnityEngine.Object.Instantiate(templateConn.obj, templateConn.obj.transform.parent);
            clonedObj.name = customItem.UniqueName + "_Logic";
            clonedObj.transform.localPosition = templateConn.obj.transform.localPosition;
            clonedObj.transform.localRotation = templateConn.obj.transform.localRotation;
            clonedObj.transform.localScale = templateConn.obj.transform.localScale;
            clonedObj.SetActive(false);

            templateConn.obj.SetActive(wasTemplateActive);

            // 克隆手部骨骼挂点上的所有可视模型并做工业青色临时占位染色
            List<GameObject> clonedVisuals = new List<GameObject>();
            Dictionary<GameObject, GameObject> visualMap = new Dictionary<GameObject, GameObject>();
            if (templateConn.objs != null)
            {
                for (int i = 0; i < templateConn.objs.Count; i++)
                {
                    GameObject srcVis = templateConn.objs[i];
                    if (srcVis == null)
                    {
                        continue;
                    }
                    bool srcActive = srcVis.activeSelf;
                    srcVis.SetActive(false);

                    GameObject cloneVis = UnityEngine.Object.Instantiate(srcVis, srcVis.transform.parent);
                    cloneVis.name = customItem.UniqueName + "_Visual_" + i;
                    cloneVis.transform.localPosition = srcVis.transform.localPosition;
                    cloneVis.transform.localRotation = srcVis.transform.localRotation;
                    cloneVis.transform.localScale = srcVis.transform.localScale;
                    ReplaceWithEmbeddedObjModel(cloneVis, kind);
                    cloneVis.SetActive(false);

                    srcVis.SetActive(srcActive);
                    clonedVisuals.Add(cloneVis);
                    visualMap[srcVis] = cloneVis;
                }
            }
            if (clonedVisuals.Count == 0)
            {
                ReplaceWithEmbeddedObjModel(clonedObj, kind);
            }

            // 重定向引用了手部可视节点内部子物体的组件字段（如 Bow 的 bowAnimator、Shovel 的 shovelHead）
            RemapClonedReferences(clonedObj, templateConn, visualMap, kind);

            // 挂载电动工具标记与高效率参数
            ElectricToolTag tag = clonedObj.AddComponent<ElectricToolTag>();
            tag.Kind = kind;
            ApplyHighEfficiencyTuning(clonedObj, kind);

            // 复制 AnimationEventCaller 动画事件绑定，保证挥刀/砍树/挖宝等帧事件正常触发
            CloneAnimationEventBindings(controller, templateConn.obj, clonedObj);

            ItemConnection conn = new ItemConnection();
            conn.name = customItem.UniqueName;
            conn.inventoryItem = customItem;
            conn.obj = clonedObj;
            conn.objs = clonedVisuals;

            controller.allConnections.Add(conn);
            dict[customItem.UniqueName] = conn;

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Registered electric tool hand connection: " + customItem.UniqueName);
            }
        }

        private static ItemConnection FindTemplateConnection(List<ItemConnection> all, string[] names, Type requiredType)
        {
            for (int n = 0; n < names.Length; n++)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    ItemConnection c = all[i];
                    if (c != null && c.inventoryItem != null && c.inventoryItem.UniqueName == names[n] && c.obj != null)
                    {
                        return c;
                    }
                }
            }
            for (int i = 0; i < all.Count; i++)
            {
                ItemConnection c = all[i];
                if (c != null && c.obj != null && requiredType != null && c.obj.GetComponent(requiredType) != null)
                {
                    return c;
                }
            }
            return null;
        }

        private static void RemapClonedReferences(
            GameObject clonedObj,
            ItemConnection templateConn,
            Dictionary<GameObject, GameObject> visualMap,
            ElectricToolKind kind)
        {
            if (kind == ElectricToolKind.Bow && BowAnimatorField != null)
            {
                ThrowableComponent_Bow bow = clonedObj.GetComponent<ThrowableComponent_Bow>();
                if (bow != null)
                {
                    Animator origAnim = BowAnimatorField.GetValue(bow) as Animator;
                    if (origAnim != null)
                    {
                        foreach (KeyValuePair<GameObject, GameObject> kv in visualMap)
                        {
                            if (origAnim.transform == kv.Key.transform || origAnim.transform.IsChildOf(kv.Key.transform))
                            {
                                Animator clonedAnim = kv.Value.GetComponentInChildren<Animator>(true);
                                if (clonedAnim != null)
                                {
                                    BowAnimatorField.SetValue(bow, clonedAnim);
                                }
                                break;
                            }
                        }
                    }
                }
            }
            else if (kind == ElectricToolKind.Shovel)
            {
                Shovel shovel = clonedObj.GetComponent<Shovel>();
                if (shovel != null && shovel.shovelHead != null)
                {
                    foreach (KeyValuePair<GameObject, GameObject> kv in visualMap)
                    {
                        if (shovel.shovelHead == kv.Key || shovel.shovelHead.transform.IsChildOf(kv.Key.transform))
                        {
                            Transform matched = FindDescendantByName(kv.Value.transform, shovel.shovelHead.name);
                            if (matched != null)
                            {
                                shovel.shovelHead = matched.gameObject;
                            }
                            break;
                        }
                    }
                }
            }
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null) return null;
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform res = FindDescendantByName(root.GetChild(i), targetName);
                if (res != null) return res;
            }
            return null;
        }

        private static void ApplyHighEfficiencyTuning(GameObject clonedObj, ElectricToolKind kind)
        {
            switch (kind)
            {
                case ElectricToolKind.Knife:
                {
                    Machete machete = clonedObj.GetComponent<Machete>();
                    if (machete != null)
                    {
                        if (MeleeDamageField != null) MeleeDamageField.SetValue(machete, 18);
                        if (MeleeRangeField != null) MeleeRangeField.SetValue(machete, 3.8f);
                        if (MeleeSphereRadiusField != null) MeleeSphereRadiusField.SetValue(machete, 0.35f);
                    }
                    break;
                }
                case ElectricToolKind.Bow:
                {
                    ChargeMeter meter = clonedObj.GetComponent<ChargeMeter>();
                    if (meter != null && ChargeSpeedField != null)
                    {
                        float baseSpeed = (float)ChargeSpeedField.GetValue(meter);
                        ChargeSpeedField.SetValue(meter, baseSpeed * 2.6f);
                    }
                    ThrowableComponent tc = clonedObj.GetComponent<ThrowableComponent>();
                    if (tc != null && ThrowForceField != null)
                    {
                        Vector3 baseForce = (Vector3)ThrowForceField.GetValue(tc);
                        ThrowForceField.SetValue(tc, baseForce * 1.45f);
                    }
                    break;
                }
                case ElectricToolKind.Axe:
                {
                    Axe axe = clonedObj.GetComponent<Axe>();
                    if (axe != null)
                    {
                        axe.chopBlockTime = 0.45f; // 原版 2.0s -> 0.45s（4.4 倍速拆块）
                    }
                    break;
                }
                case ElectricToolKind.Shovel:
                {
                    Shovel shovel = clonedObj.GetComponent<Shovel>();
                    if (shovel != null)
                    {
                        if (ShovelRangeField != null) ShovelRangeField.SetValue(shovel, 5.2f);
                        if (ChannelTimeField != null)
                        {
                            float baseTime = (float)ChannelTimeField.GetValue(shovel);
                            ChannelTimeField.SetValue(shovel, Mathf.Max(0.2f, baseTime * 0.35f));
                        }
                    }
                    break;
                }
            }
        }

        private static void CloneAnimationEventBindings(UseItemController controller, GameObject origObj, GameObject clonedObj)
        {
            if (AnimEventConnectionsField == null || controller == null)
            {
                return;
            }

            Network_Player player = controller.GetComponentInParent<Network_Player>();
            Transform searchRoot = player != null ? player.transform : controller.transform.root;
            AnimationEventCaller[] callers = searchRoot.GetComponentsInChildren<AnimationEventCaller>(true);
            for (int c = 0; c < callers.Length; c++)
            {
                List<AnimationConnection> list = AnimEventConnectionsField.GetValue(callers[c]) as List<AnimationConnection>;
                if (list == null)
                {
                    continue;
                }
                int count = list.Count;
                for (int i = 0; i < count; i++)
                {
                    AnimationConnection src = list[i];
                    if (src != null && src.objectReciever == origObj)
                    {
                        AnimationConnection copy = new AnimationConnection();
                        copy.name = src.name + " [Electric]";
                        copy.layerName = src.layerName;
                        copy.stateName = src.stateName;
                        copy.functionName = src.functionName;
                        copy.functionParameter = src.functionParameter;
                        copy.objectReciever = clonedObj;
                        copy.timeOfEvent = src.timeOfEvent;
                        list.Add(copy);
                    }
                }
            }
        }

        private static Dictionary<string, Material> _toolMaterials;

        private static Dictionary<string, Material> GetToolMaterialMap()
        {
            if (_toolMaterials != null)
            {
                return _toolMaterials;
            }
            _toolMaterials = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            _toolMaterials["Mat_HousingRed"]  = ProceduralAssetFactory.CreateSolidMaterial("IR_Tool_Red",      new Color(0.76f, 0.14f, 0.11f), 0.15f, 0.62f, Color.black);
            _toolMaterials["Mat_HousingTeal"] = ProceduralAssetFactory.CreateSolidMaterial("IR_Tool_Teal",     new Color(0.11f, 0.44f, 0.50f), 0.25f, 0.60f, Color.black);
            _toolMaterials["Mat_GripDark"]    = ProceduralAssetFactory.CreateSolidMaterial("IR_Tool_Grip",     new Color(0.12f, 0.13f, 0.15f), 0.05f, 0.28f, Color.black);
            _toolMaterials["Mat_Steel"]       = ProceduralAssetFactory.CreateSolidMaterial("IR_Tool_Steel",    new Color(0.68f, 0.72f, 0.76f), 0.85f, 0.72f, Color.black);
            _toolMaterials["Mat_DarkMetal"]   = ProceduralAssetFactory.CreateSolidMaterial("IR_Tool_DarkMtl",  new Color(0.24f, 0.27f, 0.30f), 0.78f, 0.60f, Color.black);
            _toolMaterials["Mat_Copper"]      = ProceduralAssetFactory.CreateSolidMaterial("IR_Tool_Copper",   new Color(0.82f, 0.45f, 0.20f), 0.88f, 0.74f, Color.black);
            _toolMaterials["Mat_Brass"]       = ProceduralAssetFactory.CreateSolidMaterial("IR_Tool_Brass",    new Color(0.84f, 0.66f, 0.24f), 0.86f, 0.70f, Color.black);
            _toolMaterials["Mat_LedCyan"]     = ProceduralAssetFactory.CreateSolidMaterial("IR_Tool_LedCyan",  new Color(0.12f, 0.94f, 1.00f), 0.00f, 0.85f, new Color(0.12f, 0.94f, 1.00f) * 1.4f);
            return _toolMaterials;
        }

        private static string GetObjResourceName(ElectricToolKind kind)
        {
            switch (kind)
            {
                case ElectricToolKind.Knife:  return "IndustrialRaft.Assets.electric_knife.obj";
                case ElectricToolKind.Bow:    return "IndustrialRaft.Assets.electric_bow.obj";
                case ElectricToolKind.Axe:    return "IndustrialRaft.Assets.electric_axe.obj";
                case ElectricToolKind.Shovel: return "IndustrialRaft.Assets.electric_shovel.obj";
                default: return null;
            }
        }

        private static void ReplaceWithEmbeddedObjModel(GameObject root, ElectricToolKind kind)
        {
            if (root == null) return;
            string resName = GetObjResourceName(kind);
            if (string.IsNullOrEmpty(resName)) return;

            // 隐藏原版占位网格渲染器（保留所有子节点 Transform / Animator / shovelHead 挂点）
            Renderer[] origRenderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < origRenderers.Length; i++)
            {
                Renderer r = origRenderers[i];
                if (r is MeshRenderer || r is SkinnedMeshRenderer)
                {
                    r.enabled = false;
                }
            }

            GameObject meshRoot = new GameObject("ElectricToolMeshRoot");
            meshRoot.layer = root.layer;
            meshRoot.transform.SetParent(root.transform, false);

            // 按 Raft 手部骨骼坐标对齐 4 件现实原型工具的握持朝向与比例
            switch (kind)
            {
                case ElectricToolKind.Knife:
                    meshRoot.transform.localPosition = new Vector3(0f, 0.02f, 0f);
                    meshRoot.transform.localRotation = Quaternion.Euler(-85f, 0f, 0f);
                    meshRoot.transform.localScale = Vector3.one * 1.05f;
                    break;
                case ElectricToolKind.Axe:
                    meshRoot.transform.localPosition = new Vector3(0f, 0.04f, 0f);
                    meshRoot.transform.localRotation = Quaternion.Euler(-82f, 0f, 0f);
                    meshRoot.transform.localScale = Vector3.one * 1.05f;
                    break;
                case ElectricToolKind.Shovel:
                    meshRoot.transform.localPosition = new Vector3(0f, 0.05f, 0f);
                    meshRoot.transform.localRotation = Quaternion.Euler(85f, 0f, 0f);
                    meshRoot.transform.localScale = Vector3.one * 1.0f;
                    break;
                case ElectricToolKind.Bow:
                    meshRoot.transform.localPosition = Vector3.zero;
                    meshRoot.transform.localRotation = Quaternion.identity;
                    meshRoot.transform.localScale = Vector3.one * 1.0f;
                    break;
            }

            Dictionary<string, Material> matMap = GetToolMaterialMap();
            Material fallback = matMap["Mat_DarkMetal"];
            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(resName, meshRoot.transform, matMap, fallback);
            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                if (kv.Value != null)
                {
                    kv.Value.gameObject.layer = root.layer;
                }
            }
        }

        /// <summary>
        /// 随身应急充电：从玩家背包里的原版电池（Battery）向当前手持电动工具转移电量。
        /// </summary>
        public static bool TryRechargeFromInventoryBattery(Network_Player player, out string feedback)
        {
            feedback = string.Empty;
            Slot toolSlot;
            ItemInstance tool = GetHeldElectricTool(player, out toolSlot);
            if (tool == null)
            {
                return false;
            }
            if (!NeedsCharge(tool))
            {
                feedback = "电动工具电量已满（100%）";
                return true;
            }

            List<Slot> allSlots = player.Inventory.allSlots;
            Slot bestBatterySlot = null;
            for (int i = 0; i < allSlots.Count; i++)
            {
                Slot s = allSlots[i];
                if (s != null && !s.IsEmpty && s.itemInstance != null && s.itemInstance.baseItem != null
                    && s.itemInstance.baseItem.UniqueName == "Battery" && s.itemInstance.Uses > 0)
                {
                    bestBatterySlot = s;
                    break;
                }
            }

            if (bestBatterySlot == null)
            {
                feedback = "背包中无可用电池！请对准工业蓄电池组按 E 充电";
                return false;
            }

            int missingToolUses = tool.baseItem.MaxUses - tool.Uses;
            // 原版 1 点电池耐久 ≈ 3 点电动工具电量
            int neededBatteryUses = Mathf.Max(1, Mathf.CeilToInt(missingToolUses / 3f));
            int takenBatteryUses = Mathf.Min(bestBatterySlot.itemInstance.Uses, neededBatteryUses);
            int addedToolUses = Mathf.Min(missingToolUses, takenBatteryUses * 3);

            bestBatterySlot.IncrementUses(-takenBatteryUses);
            toolSlot.IncrementUses(addedToolUses);

            int pct = GetChargePercent(tool);
            feedback = string.Format("⚡ 已从背包电池充能，当前电量 {0}%", pct);
            return true;
        }

        /// <summary>
        /// 生成带闪电标志的工业青色电动工具图标（刀/弓/斧/铲）。
        /// </summary>
        public static Sprite CreateElectricToolIcon(ElectricToolKind kind)
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color clear = new Color(0f, 0f, 0f, 0f);
            Color[] pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

            Color bg = new Color(0.08f, 0.14f, 0.19f, 0.88f);
            Color border = new Color(0.24f, 0.85f, 0.94f, 1f);
            Color steel = new Color(0.74f, 0.88f, 0.94f, 1f);
            Color accent = new Color(0.18f, 0.82f, 0.92f, 1f);
            Color bolt = new Color(1.0f, 0.86f, 0.22f, 1f);

            // 背景圆角块与青色工业边框
            for (int y = 4; y < size - 4; y++)
            {
                for (int x = 4; x < size - 4; x++)
                {
                    bool isBorder = (x <= 5 || x >= size - 6 || y <= 5 || y >= size - 6);
                    pixels[y * size + x] = isBorder ? border : bg;
                }
            }

            // 工具主体轮廓
            switch (kind)
            {
                case ElectricToolKind.Knife:
                    DrawLine(pixels, size, 14, 14, 50, 50, 3, steel);
                    DrawLine(pixels, size, 12, 16, 22, 26, 4, accent);
                    DrawLine(pixels, size, 24, 20, 48, 48, 2, border);
                    break;
                case ElectricToolKind.Bow:
                    DrawLine(pixels, size, 18, 12, 46, 52, 1, steel); // 弦
                    DrawLine(pixels, size, 18, 12, 42, 22, 3, accent);
                    DrawLine(pixels, size, 42, 22, 46, 52, 3, accent);
                    DrawLine(pixels, size, 14, 48, 50, 16, 2, steel); // 箭
                    break;
                case ElectricToolKind.Axe:
                    DrawLine(pixels, size, 16, 12, 48, 52, 3, accent); // 柄
                    DrawRect(pixels, size, 32, 34, 52, 50, steel);     // 斧头
                    DrawRect(pixels, size, 48, 34, 53, 50, border);    // 链锯刃
                    break;
                case ElectricToolKind.Shovel:
                    DrawLine(pixels, size, 14, 14, 40, 40, 3, accent); // 柄
                    DrawRect(pixels, size, 36, 36, 52, 52, steel);     // 铲斗
                    DrawLine(pixels, size, 10, 18, 18, 10, 3, steel);  // T形把
                    break;
            }

            // 右下角黄色闪电徽章
            DrawLine(pixels, size, 52, 24, 46, 15, 2, bolt);
            DrawLine(pixels, size, 46, 15, 53, 15, 2, bolt);
            DrawLine(pixels, size, 53, 15, 47, 7, 2, bolt);

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static void DrawRect(Color[] pixels, int size, int x0, int y0, int x1, int y1, Color c)
        {
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(size - 1, y1); y++)
            {
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(size - 1, x1); x++)
                {
                    pixels[y * size + x] = c;
                }
            }
        }

        private static void DrawLine(Color[] pixels, int size, int x0, int y0, int x1, int y1, int radius, Color c)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) + 1;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                int cx = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
                int cy = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
                DrawRect(pixels, size, cx - radius, cy - radius, cx + radius, cy + radius, c);
            }
        }
    }
}
