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
    /// 电磁复合弓程序化拉弓动画：直接绑定原版弓 Animator 驱动的弓弦骨骼（vanillaStringBone，
    /// 由原版动画剪辑与人物左手 1:1 严格同步），确保 3 点 V 形弓弦、搭箭位置与人物拉弦手
    /// 在第一/第三人称下 100% 精准贴合零穿模，并按实际拉距弯曲上下复合弓片与增强电磁导轨辉光。
    /// </summary>
    public class ElectricBowAnimator : MonoBehaviour
    {
        public ChargeMeter chargeMeter;
        public Animator bowAnimator;
        public Transform meshRoot;
        public Transform upperLimbPivot;
        public Transform lowerLimbPivot;
        public Transform upperStringAnchor;
        public Transform lowerStringAnchor;
        public Transform vanillaStringBone;
        public Transform drawingHandTransform;
        public LineRenderer stringLine;
        public Renderer ledRenderer;
        public Vector3 baseLocalPos;

        private float _smoothCharge;
        private float _prevTarget;
        private float _twangTime = 10f;
        private bool _capturedRestBone;
        private Vector3 _restBoneLocalPos;
        private Material _ledMatInstance;
        private Material _stringMatInstance;
        private static readonly Color BaseCyan = new Color(0.12f, 0.94f, 1.00f);

        private void Awake()
        {
            if (chargeMeter == null)
            {
                chargeMeter = GetComponent<ChargeMeter>();
            }
            if (bowAnimator != null)
            {
                bowAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            ResolveDrawingHand();
        }

        private void ResolveDrawingHand()
        {
            if (drawingHandTransform != null)
            {
                return;
            }
            Network_Player player = GetComponentInParent<Network_Player>();
            if (player == null)
            {
                return;
            }
            if (player.Animator != null && player.Animator.anim != null && player.Animator.anim.isHuman)
            {
                Transform leftHand = player.Animator.anim.GetBoneTransform(HumanBodyBones.LeftHand);
                Transform rightHand = player.Animator.anim.GetBoneTransform(HumanBodyBones.RightHand);
                if (leftHand != null && rightHand != null)
                {
                    drawingHandTransform = transform.IsChildOf(rightHand) ? leftHand : rightHand;
                    return;
                }
            }
            // Generic 骨骼兜底：按骨骼名查找 LeftHandParent / LeftHand / Hand_L
            Transform[] all = player.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name;
                if (n.IndexOf("LeftHand", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Hand_L", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("L_Hand", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (!transform.IsChildOf(all[i]))
                    {
                        drawingHandTransform = all[i];
                        return;
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (meshRoot == null)
            {
                return;
            }
            if (bowAnimator != null && bowAnimator.cullingMode != AnimatorCullingMode.AlwaysAnimate)
            {
                bowAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            if (drawingHandTransform == null)
            {
                ResolveDrawingHand();
            }

            float target = (chargeMeter != null) ? Mathf.Clamp01(chargeMeter.ChargeNormal) : 0f;
            if (_prevTarget > 0.15f && target <= 0.01f)
            {
                _twangTime = 0f;
            }
            _prevTarget = target;

            float speed = (target > _smoothCharge) ? 16f : 32f;
            _smoothCharge = Mathf.MoveTowards(_smoothCharge, target, Time.deltaTime * speed);
            _twangTime += Time.deltaTime;

            // 放箭后 0.28s 内的阻尼回弹余振
            float twang = (_twangTime < 0.28f)
                ? Mathf.Sin(_twangTime * 68f) * Mathf.Exp(-_twangTime * 12f)
                : 0f;

            // 先读取上下弓弦端点（meshRoot 局部坐标）
            Vector3 topPt = (upperStringAnchor != null)
                ? meshRoot.InverseTransformPoint(upperStringAnchor.position)
                : new Vector3(0f, 0.385f, 0.205f);
            Vector3 botPt = (lowerStringAnchor != null)
                ? meshRoot.InverseTransformPoint(lowerStringAnchor.position)
                : new Vector3(0f, -0.385f, 0.205f);
            Vector3 restMid = (topPt + botPt) * 0.5f;

            // 优先使用原版弓 Animator 驱动的弓弦骨骼（与人物左手 1:1 严格对齐），其次使用左手骨骼
            Vector3 midPt = restMid;
            float pullAmount = 0f;

            if (vanillaStringBone != null)
            {
                Vector3 boneLocal = meshRoot.InverseTransformPoint(vanillaStringBone.position);
                if (!_capturedRestBone && target <= 0.01f)
                {
                    _restBoneLocalPos = boneLocal;
                    _capturedRestBone = true;
                }
                Vector3 delta = _capturedRestBone ? (boneLocal - _restBoneLocalPos) : Vector3.zero;
                float bonePullDist = delta.magnitude;
                if (bonePullDist > 0.005f)
                {
                    // 直接叠加原版弓弦骨骼的真实位移，1:1 贴合人物拉弦手与箭尾
                    midPt = restMid + delta;
                    pullAmount = Mathf.Clamp01(bonePullDist / 0.34f);
                }
                else if (Mathf.Abs(twang) > 0.001f)
                {
                    midPt = new Vector3(restMid.x, restMid.y, restMid.z + twang * 0.04f);
                }
            }
            else if (_smoothCharge > 0.005f)
            {
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_smoothCharge * 1.8f));
                if (drawingHandTransform != null)
                {
                    Vector3 handLocal = meshRoot.InverseTransformPoint(drawingHandTransform.position);
                    handLocal.z = Mathf.Clamp(handLocal.z, restMid.z, restMid.z + 0.38f);
                    handLocal.x = Mathf.Clamp(handLocal.x, -0.14f, 0.14f);
                    handLocal.y = Mathf.Clamp(handLocal.y, -0.18f, 0.18f);
                    midPt = Vector3.Lerp(restMid, handLocal, blend);
                }
                else
                {
                    midPt = new Vector3(0f, 0f, restMid.z + _smoothCharge * 0.24f);
                }
                pullAmount = Mathf.Clamp01((midPt.z - restMid.z) / 0.28f);
            }
            else if (Mathf.Abs(twang) > 0.001f)
            {
                midPt = new Vector3(0f, 0f, restMid.z + twang * 0.04f);
            }

            // 1. 按实际拉距弯曲上下复合弓片（与原版拉弦骨骼同步）
            float flexDeg = pullAmount * 14f + twang * 4.0f;
            if (upperLimbPivot != null)
            {
                upperLimbPivot.localRotation = Quaternion.Euler(-flexDeg, 0f, 0f);
            }
            if (lowerLimbPivot != null)
            {
                lowerLimbPivot.localRotation = Quaternion.Euler(flexDeg, 0f, 0f);
            }

            // 弓片弯曲后刷新一次上下锚点，确保弓弦与滑轮 100% 贴合不脱节
            if (upperStringAnchor != null) topPt = meshRoot.InverseTransformPoint(upperStringAnchor.position);
            if (lowerStringAnchor != null) botPt = meshRoot.InverseTransformPoint(lowerStringAnchor.position);

            // 2. 更新 3 点 V 形弓弦
            if (stringLine != null)
            {
                stringLine.SetPosition(0, topPt);
                stringLine.SetPosition(1, midPt);
                stringLine.SetPosition(2, botPt);

                if (_stringMatInstance == null)
                {
                    _stringMatInstance = stringLine.material;
                }
                if (_stringMatInstance != null && _stringMatInstance.HasProperty("_EmissionColor"))
                {
                    _stringMatInstance.SetColor("_EmissionColor", BaseCyan * (_smoothCharge * 1.8f));
                }
            }

            // 3. 满充能电磁高频微震（不强行偏移弓身 Z，保持弓把紧贴右手）
            Vector3 offset = Vector3.zero;
            if (_smoothCharge > 0.65f)
            {
                float amp = (_smoothCharge - 0.65f) * 0.005f;
                offset.x = Mathf.Sin(Time.time * 75f) * amp;
                offset.y = Mathf.Cos(Time.time * 88f) * amp;
            }
            meshRoot.localPosition = baseLocalPos + offset;

            // 4. 电磁导轨青色 LED 随蓄力增强自发光
            if (ledRenderer != null)
            {
                if (_ledMatInstance == null)
                {
                    _ledMatInstance = ledRenderer.material;
                }
                if (_ledMatInstance != null && _ledMatInstance.HasProperty("_EmissionColor"))
                {
                    _ledMatInstance.SetColor("_EmissionColor", BaseCyan * (1.2f + _smoothCharge * 4.2f));
                }
            }
        }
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
        private static readonly FieldInfo ThrowableModelEnablerField =
            typeof(ThrowableComponent).GetField("throwableModelEnabler", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo BarGradientField =
            typeof(Item_Base).GetField("barGradient", BindingFlags.Instance | BindingFlags.NonPublic);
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
            if (BarGradientField != null)
            {
                BarGradientField.SetValue(item, CreateElectricChargeGradient());
            }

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
                // 注意 ItemInstance_Usable 构造参数顺序：
                // (useButtonName, useButtonCooldown, consumeUseAmount, isUsable, allowHoldButton,
                //  animationOnSelect, animationOnUse, forceAnimationIndex, setTriggering, lockDuringCooldown, resetTrigger)
                item.settings_usable = new ItemInstance_Usable(
                    tu.GetUseButtonName(),
                    cd,
                    tu.ConsumeUseAmount,
                    tu.IsUsable(),
                    tu.AllowHoldButton(),
                    tu.AnimationOnSelect,
                    tu.AnimationOnUse,
                    tu.ForceAnimationIndex,
                    tu.SetTriggering,
                    tu.LockItemDuringCooldown,
                    tu.ResetTriggerOnDeselect);
            }
            else
            {
                item.settings_usable = new ItemInstance_Usable(
                    "LMB", 0.3f, 0, true, true,
                    PlayerAnimation.Index_4_HammerAxe, PlayerAnimation.Trigger_ItemHitTrigger,
                    false, false, false, "ItemHitTrigger");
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

            // 克隆手部骨骼挂点上的所有可视模型并替换为嵌入式 Blender 原型 OBJ
            ItemObjectEnabler origArrowEnabler = null;
            if (kind == ElectricToolKind.Bow && ThrowableModelEnablerField != null)
            {
                ThrowableComponent origTc = templateConn.obj.GetComponent<ThrowableComponent>();
                if (origTc != null)
                {
                    origArrowEnabler = ThrowableModelEnablerField.GetValue(origTc) as ItemObjectEnabler;
                }
            }

            List<GameObject> clonedVisuals = new List<GameObject>();
            Dictionary<GameObject, GameObject> visualMap = new Dictionary<GameObject, GameObject>();
            bool replacedAnyVisual = false;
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

                    // 弓的 arrow 挂点（ItemObjectEnabler）保留原版箭矢渲染，仅替换弓身可视节点
                    bool isArrowHolder = (kind == ElectricToolKind.Bow) &&
                        ((origArrowEnabler != null && (origArrowEnabler.gameObject == srcVis || origArrowEnabler.transform.IsChildOf(srcVis.transform)))
                         || srcVis.GetComponentInChildren<ItemObjectEnabler>(true) != null);
                    if (!isArrowHolder)
                    {
                        ReplaceWithEmbeddedObjModel(cloneVis, kind);
                        replacedAnyVisual = true;
                    }
                    cloneVis.SetActive(false);

                    srcVis.SetActive(srcActive);
                    clonedVisuals.Add(cloneVis);
                    visualMap[srcVis] = cloneVis;
                }
            }
            if (!replacedAnyVisual)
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
            if (kind == ElectricToolKind.Bow)
            {
                ThrowableComponent_Bow bow = clonedObj.GetComponent<ThrowableComponent_Bow>();
                if (bow != null)
                {
                    if (BowAnimatorField != null)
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
                    if (ThrowableModelEnablerField != null)
                    {
                        ItemObjectEnabler origEnabler = ThrowableModelEnablerField.GetValue(bow) as ItemObjectEnabler;
                        Transform handAnchor = null;
                        if (origEnabler != null)
                        {
                            // 若 enabler 本身在 visualMap 的克隆节点中，直接重定向到克隆版 enabler
                            foreach (KeyValuePair<GameObject, GameObject> kv in visualMap)
                            {
                                if (origEnabler.transform == kv.Key.transform || origEnabler.transform.IsChildOf(kv.Key.transform))
                                {
                                    ItemObjectEnabler clonedEnabler = kv.Value.GetComponentInChildren<ItemObjectEnabler>(true);
                                    if (clonedEnabler != null)
                                    {
                                        ThrowableModelEnablerField.SetValue(bow, clonedEnabler);
                                        origEnabler = clonedEnabler;
                                    }
                                    handAnchor = kv.Value.transform;
                                    break;
                                }
                            }

                            // 检查 enabler 的每个箭矢模型引用：若指向未激活的旧 visual，则重定向到克隆 visual；
                            // 若挂在外部左手骨骼上，确保其渲染器启用并记录左手骨骼作为拉弦手锚点！
                            ItemModelConnection[] arrowConns = origEnabler.GetObjectConnections();
                            if (arrowConns != null)
                            {
                                for (int i = 0; i < arrowConns.Length; i++)
                                {
                                    ItemModelConnection ac = arrowConns[i];
                                    if (ac == null || ac.model == null)
                                    {
                                        continue;
                                    }
                                    foreach (KeyValuePair<GameObject, GameObject> kv in visualMap)
                                    {
                                        if (ac.model == kv.Key || ac.model.transform.IsChildOf(kv.Key.transform))
                                        {
                                            Transform matched = FindDescendantByName(kv.Value.transform, ac.model.name);
                                            if (matched != null)
                                            {
                                                ac.model = matched.gameObject;
                                            }
                                            break;
                                        }
                                    }
                                    // 确保箭矢模型本身的 Renderer 全部处于启用状态
                                    Renderer[] arrowRenderers = ac.model.GetComponentsInChildren<Renderer>(true);
                                    for (int rIdx = 0; rIdx < arrowRenderers.Length; rIdx++)
                                    {
                                        if (arrowRenderers[rIdx] != null)
                                        {
                                            arrowRenderers[rIdx].enabled = true;
                                        }
                                    }
                                    if (handAnchor == null && ac.model.transform.parent != null && !ac.model.transform.IsChildOf(clonedObj.transform))
                                    {
                                        handAnchor = ac.model.transform.parent;
                                    }
                                }
                            }

                            if (IndustrialRaftPlugin.Log != null)
                            {
                                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                                    "[IndustrialRaft] Bow arrow enabler='{0}' (parent='{1}'), conns={2}, handAnchor='{3}'",
                                    origEnabler.name,
                                    origEnabler.transform.parent != null ? origEnabler.transform.parent.name : "null",
                                    arrowConns != null ? arrowConns.Length : 0,
                                    handAnchor != null ? handAnchor.name : "null"));
                            }
                        }

                        ElectricBowAnimator bowAnim = clonedObj.GetComponentInChildren<ElectricBowAnimator>(true);
                        if (bowAnim != null && handAnchor != null)
                        {
                            bowAnim.drawingHandTransform = handAnchor;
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

        private static Gradient CreateElectricChargeGradient()
        {
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.95f, 0.22f, 0.18f), 0.0f),
                    new GradientColorKey(new Color(0.98f, 0.78f, 0.16f), 0.35f),
                    new GradientColorKey(new Color(0.18f, 0.88f, 0.98f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, 1f)
                });
            return g;
        }

        private static void ReplaceWithEmbeddedObjModel(GameObject root, ElectricToolKind kind)
        {
            if (root == null) return;
            string resName = GetObjResourceName(kind);
            if (string.IsNullOrEmpty(resName)) return;

            // 对弓仅保留 throwableModelEnabler.GetObjectConnections() 里的箭矢模型，
            // 其余原版弓身网格（SkinnedMeshRenderer / MeshRenderer）全部隐藏，避免原版弓叠加显示！
            // 注意：此时 root 处于 SetActive(false)，必须用 GetComponent<ThrowableComponent>() 而非 GetComponentInParent！
            List<Transform> preservedArrowRoots = null;
            Transform vanillaStringBone = null;
            Animator vanillaBowAnimator = null;
            if (kind == ElectricToolKind.Bow)
            {
                ThrowableComponent tc = root.GetComponent<ThrowableComponent>();
                if (tc != null)
                {
                    if (BowAnimatorField != null)
                    {
                        vanillaBowAnimator = BowAnimatorField.GetValue(tc) as Animator;
                        if (vanillaBowAnimator != null)
                        {
                            vanillaBowAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                        }
                    }
                    if (ThrowableModelEnablerField != null)
                    {
                        ItemObjectEnabler modelEnabler = ThrowableModelEnablerField.GetValue(tc) as ItemObjectEnabler;
                        if (modelEnabler != null)
                        {
                            ItemModelConnection[] arrowConns = modelEnabler.GetObjectConnections();
                            if (arrowConns != null && arrowConns.Length > 0)
                            {
                                preservedArrowRoots = new List<Transform>(arrowConns.Length);
                                for (int a = 0; a < arrowConns.Length; a++)
                                {
                                    if (arrowConns[a] != null && arrowConns[a].model != null)
                                    {
                                        preservedArrowRoots.Add(arrowConns[a].model.transform);
                                    }
                                }
                            }
                        }
                    }
                }

                // 查找原版弓 SkinnedMeshRenderer 的弓弦骨骼（用于 1:1 驱动动态弓弦拉距与人物左手对齐）
                SkinnedMeshRenderer smr = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (smr != null && smr.bones != null && smr.bones.Length > 0)
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    Transform bestByZ = null;
                    float bestZ = float.MinValue;
                    for (int b = 0; b < smr.bones.Length; b++)
                    {
                        Transform bone = smr.bones[b];
                        if (bone == null) continue;
                        if (sb.Length > 0) sb.Append(", ");
                        sb.Append(bone.name);
                        if (bone.name.IndexOf("string", StringComparison.OrdinalIgnoreCase) >= 0
                            || bone.name.IndexOf("cord", StringComparison.OrdinalIgnoreCase) >= 0
                            || bone.name.IndexOf("nock", StringComparison.OrdinalIgnoreCase) >= 0
                            || bone.name.IndexOf("mid", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            vanillaStringBone = bone;
                        }
                        Vector3 lp = root.transform.InverseTransformPoint(bone.position);
                        if (lp.z > bestZ)
                        {
                            bestZ = lp.z;
                            bestByZ = bone;
                        }
                    }
                    if (vanillaStringBone == null)
                    {
                        vanillaStringBone = bestByZ;
                    }
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogInfo(string.Format(
                            "[IndustrialRaft] Bow SMR bones=[{0}], pickedStringBone='{1}'",
                            sb.ToString(), vanillaStringBone != null ? vanillaStringBone.name : "null"));
                    }
                }
            }

            bool hasOrigBounds = false;
            Vector3 minPt = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxPt = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            Renderer[] origRenderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < origRenderers.Length; i++)
            {
                Renderer r = origRenderers[i];
                bool isArrowMesh = false;
                if (preservedArrowRoots != null)
                {
                    for (int a = 0; a < preservedArrowRoots.Count; a++)
                    {
                        Transform ar = preservedArrowRoots[a];
                        if (ar != null && (r.transform == ar || r.transform.IsChildOf(ar)))
                        {
                            isArrowMesh = true;
                            break;
                        }
                    }
                }
                if (isArrowMesh)
                {
                    continue;
                }
                Mesh m = null;
                if (r is MeshRenderer)
                {
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf != null) m = mf.sharedMesh;
                }
                else if (r is SkinnedMeshRenderer)
                {
                    m = ((SkinnedMeshRenderer)r).sharedMesh;
                }

                if (m != null)
                {
                    Bounds b = m.bounds;
                    Vector3 c = b.center;
                    Vector3 e = b.extents;
                    Matrix4x4 mat = root.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        for (int sy = -1; sy <= 1; sy += 2)
                        {
                            for (int sz = -1; sz <= 1; sz += 2)
                            {
                                Vector3 corner = mat.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                                minPt = Vector3.Min(minPt, corner);
                                maxPt = Vector3.Max(maxPt, corner);
                                hasOrigBounds = true;
                            }
                        }
                    }
                }

                if (r is MeshRenderer || r is SkinnedMeshRenderer)
                {
                    r.enabled = false;
                }
            }

            Vector3 origCenter = hasOrigBounds ? (minPt + maxPt) * 0.5f : Vector3.zero;
            Vector3 origSize = hasOrigBounds ? (maxPt - minPt) : Vector3.zero;
            Vector3 rs = root.transform.localScale;
            float invScaleX = Mathf.Abs(rs.x) > 1e-4f ? (1f / rs.x) : 1f;
            float invScaleY = Mathf.Abs(rs.y) > 1e-4f ? (1f / rs.y) : 1f;
            float invScaleZ = Mathf.Abs(rs.z) > 1e-4f ? (1f / rs.z) : 1f;
            Vector3 unitComp = new Vector3(invScaleX, invScaleY, invScaleZ);

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Mounted {0} on {1} (localScale={2}, origCenter={3}, origSize={4}, preservedArrows={5})",
                    kind, root.name, rs, origCenter, origSize, preservedArrowRoots != null ? preservedArrowRoots.Count : 0));
            }

            GameObject meshRoot = new GameObject("ElectricToolMeshRoot");
            meshRoot.layer = root.layer;
            meshRoot.transform.SetParent(root.transform, false);

            // 依据实测原版包围盒对齐 4 件工具的朝向与尺寸：
            // - Knife : 原版沿 +Y (0.70m)、刃口朝 +Z -> Euler(85, 180, 0)
            // - Axe   : 原版沿 +Y (0.55m)、刃口朝 +X -> Euler(82, -90, 0)
            // - Shovel: 原版沿 +Z (1.52m, center.z=+0.73) -> Euler(0, 180, 0) 使 -Z 铲头对齐 +Z
            // - Bow   : 原版沿 Y (1.20m)、弓把朝 -Z、弓弦朝 +Z -> identity + 1.55x 缩放
            switch (kind)
            {
                case ElectricToolKind.Knife:
                    meshRoot.transform.localPosition = new Vector3(0f, 0.02f, 0f);
                    meshRoot.transform.localRotation = Quaternion.Euler(85f, 180f, 0f);
                    meshRoot.transform.localScale = unitComp * 1.05f;
                    break;
                case ElectricToolKind.Axe:
                    meshRoot.transform.localPosition = new Vector3(0f, 0.04f, 0f);
                    meshRoot.transform.localRotation = Quaternion.Euler(82f, -90f, 0f);
                    meshRoot.transform.localScale = unitComp * 1.05f;
                    break;
                case ElectricToolKind.Shovel:
                    meshRoot.transform.localPosition = new Vector3(0f, 0f, 0.16f);
                    meshRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    meshRoot.transform.localScale = unitComp * 1.35f;
                    break;
                case ElectricToolKind.Bow:
                    meshRoot.transform.localPosition = new Vector3(0f, 0f, -0.04f);
                    meshRoot.transform.localRotation = Quaternion.identity;
                    meshRoot.transform.localScale = unitComp * 1.35f;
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

            // 为电磁复合弓挂载动态拉弦、弓片弯曲与充能动画组件
            if (kind == ElectricToolKind.Bow)
            {
                // 隐藏静态主弦与两根不参与变形的静态副缆，避免出现“三根弦/悬空黑线”
                string[] hideStaticStrings = { "Bow_String", "Bow_Cable1", "Bow_Cable2" };
                for (int s = 0; s < hideStaticStrings.Length; s++)
                {
                    Renderer sr;
                    if (parts.TryGetValue(hideStaticStrings[s], out sr) && sr != null)
                    {
                        sr.enabled = false;
                    }
                }

                // 在上下弓片槽位置建立铰链枢轴，把弓片和滑轮挂进去以实现真实的拉弓弯曲动画
                GameObject upPivot = new GameObject("Bow_UpperLimbPivot");
                upPivot.layer = root.layer;
                upPivot.transform.SetParent(meshRoot.transform, false);
                upPivot.transform.localPosition = new Vector3(0f, 0.272f, -0.008f);

                GameObject dnPivot = new GameObject("Bow_LowerLimbPivot");
                dnPivot.layer = root.layer;
                dnPivot.transform.SetParent(meshRoot.transform, false);
                dnPivot.transform.localPosition = new Vector3(0f, -0.272f, -0.008f);

                string[] upPartNames = { "Bow_LimbUp_-1", "Bow_LimbUp_1", "Bow_CamUp", "Bow_CamUpHub" };
                for (int i = 0; i < upPartNames.Length; i++)
                {
                    Renderer r;
                    if (parts.TryGetValue(upPartNames[i], out r) && r != null)
                    {
                        r.transform.SetParent(upPivot.transform, true);
                    }
                }
                string[] dnPartNames = { "Bow_LimbDn_-1", "Bow_LimbDn_1", "Bow_CamDn", "Bow_CamDnHub" };
                for (int i = 0; i < dnPartNames.Length; i++)
                {
                    Renderer r;
                    if (parts.TryGetValue(dnPartNames[i], out r) && r != null)
                    {
                        r.transform.SetParent(dnPivot.transform, true);
                    }
                }

                GameObject upAnchor = new GameObject("Bow_UpperStringAnchor");
                upAnchor.transform.SetParent(upPivot.transform, false);
                upAnchor.transform.localPosition = new Vector3(0f, 0.385f - 0.272f, 0.205f - (-0.008f));

                GameObject dnAnchor = new GameObject("Bow_LowerStringAnchor");
                dnAnchor.transform.SetParent(dnPivot.transform, false);
                dnAnchor.transform.localPosition = new Vector3(0f, -0.385f - (-0.272f), 0.205f - (-0.008f));

                GameObject dynStrObj = new GameObject("Bow_DynamicString");
                dynStrObj.layer = root.layer;
                dynStrObj.transform.SetParent(meshRoot.transform, false);
                LineRenderer lr = dynStrObj.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 3;
                lr.startWidth = 0.012f;
                lr.endWidth = 0.012f;
                lr.sharedMaterial = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Bow_StringMat", new Color(0.76f, 0.86f, 0.92f), 0.35f, 0.65f, new Color(0.05f, 0.35f, 0.42f));
                lr.SetPosition(0, new Vector3(0f, 0.385f, 0.205f));
                lr.SetPosition(1, new Vector3(0f, 0.000f, 0.205f));
                lr.SetPosition(2, new Vector3(0f, -0.385f, 0.205f));

                Renderer ledRen;
                parts.TryGetValue("Bow_EMLed", out ledRen);

                ElectricBowAnimator bowAnim = root.AddComponent<ElectricBowAnimator>();
                bowAnim.chargeMeter = root.GetComponent<ChargeMeter>();
                bowAnim.bowAnimator = vanillaBowAnimator;
                bowAnim.vanillaStringBone = vanillaStringBone;
                bowAnim.meshRoot = meshRoot.transform;
                bowAnim.upperLimbPivot = upPivot.transform;
                bowAnim.lowerLimbPivot = dnPivot.transform;
                bowAnim.upperStringAnchor = upAnchor.transform;
                bowAnim.lowerStringAnchor = dnAnchor.transform;
                bowAnim.stringLine = lr;
                bowAnim.ledRenderer = ledRen;
                bowAnim.baseLocalPos = meshRoot.transform.localPosition;
            }
        }

        /// <summary>
        /// 在工具充电站感应槽内实例化电动工具的 3D 展示模型。
        /// </summary>
        public static void PopulateToolPreviewModel(ElectricToolKind kind, Transform parent)
        {
            if (parent == null || kind == ElectricToolKind.None)
            {
                return;
            }
            string resName = GetObjResourceName(kind);
            if (string.IsNullOrEmpty(resName))
            {
                return;
            }
            Dictionary<string, Material> matMap = GetToolMaterialMap();
            Material fallback = matMap["Mat_DarkMetal"];
            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(resName, parent, matMap, fallback);
            if (kind == ElectricToolKind.Bow)
            {
                string[] hideStatic = { "Bow_Cable1", "Bow_Cable2" };
                for (int i = 0; i < hideStatic.Length; i++)
                {
                    Renderer r;
                    if (parts.TryGetValue(hideStatic[i], out r) && r != null)
                    {
                        r.enabled = false;
                    }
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
                feedback = "背包中无可用电池！请将工具放入工具充电站充电";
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
