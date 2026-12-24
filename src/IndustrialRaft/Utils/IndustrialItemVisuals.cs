using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using UnityEngine;
using IndustrialRaft.Compat;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 本 Mod 独有中间物料（原版不存在）的独立 3D 网格类型：
    /// 矿粉、湿法精矿浆、电解晶。
    /// 原版物品均直接复用原版 3D 建模（或原版玩家丢弃纸盒回退），不再自建原版物品网格。
    /// </summary>
    public enum IndustrialVisualMeshKind
    {
        None = 0,
        Dust = 1,
        Slurry = 2,
        Crystal = 3,
        AdvancedChip = 4
    }

    /// <summary>
    /// 通用独立 3D 物料展示系统（供所有工业加工机、冷却暂存区、传送带、分拣器、漏斗统一复用）：
    /// 1. 本 Mod 独有中间物（矿粉/精矿浆/电解晶）使用专属独立 OBJ（底面贴齐 Y=0，居中于原点）；
    /// 2. 所有原版物品及可建造/手持物品自动通过 VanillaItemModelResolver 复用原版独立 3D 建模；
    /// 3. 原版无独立 3D 建模的物品自动使用原版玩家丢弃物品的纸盒模型替代；
    /// 4. 通过挂在槽位节点上的 IndustrialItemSlotController 缓存当前物品与热冷却状态，稳态每帧 O(1) 零分配。
    /// </summary>
    public static class IndustrialItemVisuals
    {
        public const float StandardConveyorInnerWidth = 0.64f;
        public const float StandardConveyorOuterWidth = 0.76f;
        public const float StandardConveyorClearHeight = 0.52f;
        public const float StandardConveyorSurfaceY = 0.65f;

        private static readonly Dictionary<IndustrialVisualMeshKind, Mesh> MeshCache =
            new Dictionary<IndustrialVisualMeshKind, Mesh>();

        private static Material _defaultSlotSharedMaterial;

        public static string GetResourceName(IndustrialVisualMeshKind kind)
        {
            switch (kind)
            {
                case IndustrialVisualMeshKind.Dust:         return "IndustrialRaft.Assets.item_dust.obj";
                case IndustrialVisualMeshKind.Slurry:       return "IndustrialRaft.Assets.item_slurry.obj";
                case IndustrialVisualMeshKind.Crystal:      return "IndustrialRaft.Assets.item_crystal.obj";
                case IndustrialVisualMeshKind.AdvancedChip: return "IndustrialRaft.Assets.advanced_chip.obj";
                default: return null;
            }
        }

        public static Mesh GetSharedMesh(IndustrialVisualMeshKind kind)
        {
            if (kind == IndustrialVisualMeshKind.None)
            {
                return null;
            }
            Mesh cached;
            if (MeshCache.TryGetValue(kind, out cached) && cached != null)
            {
                return cached;
            }
            string res = GetResourceName(kind);
            if (string.IsNullOrEmpty(res))
            {
                return null;
            }
            List<ObjMeshLoader.ParsedPart> parts = ObjMeshLoader.LoadFromEmbeddedResource(res);
            if (parts != null && parts.Count > 0 && parts[0].Mesh != null)
            {
                MeshCache[kind] = parts[0].Mesh;
                return parts[0].Mesh;
            }
            return null;
        }

        /// <summary>
        /// 判断指定物品是否为本 Mod 独有且需使用自建 OBJ 的中间物料（矿粉/精矿浆/电解晶）。
        /// 返回 false 表示该物品应交由 VanillaItemModelResolver 复用原版 3D 建模或原版丢弃纸盒。
        /// </summary>
        public static bool TryResolveModCustomAppearance(
            int itemIndex,
            out IndustrialVisualMeshKind meshKind,
            out Color baseColor,
            out float metallic,
            out float smoothness)
        {
            meshKind = IndustrialVisualMeshKind.None;
            baseColor = new Color(0.72f, 0.76f, 0.80f, 1f);
            metallic = 0.5f;
            smoothness = 0.5f;

            if (itemIndex == 0)
            {
                return false;
            }

            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            string uname = item != null ? item.UniqueName : string.Empty;

            if (uname == PluginInfo.ItemNameMetalDust)
            {
                meshKind = IndustrialVisualMeshKind.Dust;
                baseColor = new Color(0.48f, 0.50f, 0.54f, 1f);
                metallic = 0.28f;
                smoothness = 0.20f;
                return true;
            }
            if (uname == PluginInfo.ItemNameCopperDust)
            {
                meshKind = IndustrialVisualMeshKind.Dust;
                baseColor = new Color(0.84f, 0.48f, 0.22f, 1f);
                metallic = 0.35f;
                smoothness = 0.22f;
                return true;
            }
            if (uname == PluginInfo.ItemNameTitaniumDust)
            {
                meshKind = IndustrialVisualMeshKind.Dust;
                baseColor = new Color(0.72f, 0.78f, 0.88f, 1f);
                metallic = 0.38f;
                smoothness = 0.26f;
                return true;
            }
            if (uname == PluginInfo.ItemNamePurifiedMetalDust)
            {
                meshKind = IndustrialVisualMeshKind.Slurry;
                baseColor = new Color(0.24f, 0.28f, 0.32f, 1f);
                metallic = 0.15f;
                smoothness = 0.78f;
                return true;
            }
            if (uname == PluginInfo.ItemNamePurifiedCopperDust)
            {
                meshKind = IndustrialVisualMeshKind.Slurry;
                baseColor = new Color(0.26f, 0.46f, 0.44f, 1f);
                metallic = 0.15f;
                smoothness = 0.78f;
                return true;
            }
            if (uname == PluginInfo.ItemNamePurifiedTitaniumDust)
            {
                meshKind = IndustrialVisualMeshKind.Slurry;
                baseColor = new Color(0.32f, 0.36f, 0.46f, 1f);
                metallic = 0.18f;
                smoothness = 0.80f;
                return true;
            }
            if (uname == PluginInfo.ItemNameElectrolyticMetalCrystal)
            {
                meshKind = IndustrialVisualMeshKind.Crystal;
                baseColor = new Color(0.78f, 0.82f, 0.88f, 1f);
                metallic = 0.82f;
                smoothness = 0.82f;
                return true;
            }
            if (uname == PluginInfo.ItemNameElectrolyticCopperCrystal)
            {
                meshKind = IndustrialVisualMeshKind.Crystal;
                baseColor = new Color(0.94f, 0.54f, 0.24f, 1f);
                metallic = 0.86f;
                smoothness = 0.84f;
                return true;
            }
            if (uname == PluginInfo.ItemNameSpongeTitaniumCrystal)
            {
                meshKind = IndustrialVisualMeshKind.Crystal;
                baseColor = new Color(0.82f, 0.88f, 0.96f, 1f);
                metallic = 0.84f;
                smoothness = 0.86f;
                return true;
            }
            if (uname == PluginInfo.ItemNameAdvancedChip)
            {
                meshKind = IndustrialVisualMeshKind.AdvancedChip;
                baseColor = new Color(0.14f, 0.34f, 0.52f, 1f);
                metallic = 0.65f;
                smoothness = 0.72f;
                return true;
            }

            return false;
        }

        private static Material GetDefaultSlotSharedMaterial()
        {
            if (_defaultSlotSharedMaterial == null)
            {
                _defaultSlotSharedMaterial = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_ItemSlotDefaultSharedMat", Color.gray, 0.5f, 0.5f, Color.black);
            }
            return _defaultSlotSharedMaterial;
        }

        /// <summary>
        /// 创建一个通用可切换的 3D 物料展示槽位节点（供炉膛、冷却暂存区、传送带、分拣器、漏斗统一使用）。
        /// 保持原有 MeshRenderer 返回签名以 100% 兼容全部调用方。
        /// </summary>
        public static MeshRenderer CreateSlotVisual(string name, Transform parent, Vector3 localPos, Quaternion localRot, float scale)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetDefaultSlotSharedMaterial();
            go.AddComponent<IndustrialItemSlotController>();
            go.SetActive(false);
            return mr;
        }

        /// <summary>
        /// 将通用展示槽位刷新为指定物品的独立 3D 模型与材质（支持原版模型复用、纸盒回退及热冷却自发光混合）。
        /// </summary>
        public static void ApplyItemToSlot(MeshRenderer slotRenderer, int itemIndex, float heatGlow01 = 0f)
        {
            if (slotRenderer == null)
            {
                return;
            }

            IndustrialItemSlotController ctrl = slotRenderer.GetComponent<IndustrialItemSlotController>();
            if (ctrl == null)
            {
                ctrl = slotRenderer.gameObject.AddComponent<IndustrialItemSlotController>();
            }
            ctrl.Apply(slotRenderer, itemIndex, heatGlow01);
        }
    }

    /// <summary>
    /// 挂在每个 3D 物料槽位节点上的轻量控制器：
    /// 负责在“本 Mod 自建 OBJ 网格”与“原版 3D 建模 / 原版丢弃纸盒实例”之间无缝切换，
    /// 并缓存当前物品、热冷却步进值与注册表版本，实现稳态每帧 O(1) 零分配刷新。
    /// </summary>
    public sealed class IndustrialItemSlotController : MonoBehaviour
    {
        private static readonly Color HotGlowColor = new Color(1.0f, 0.46f, 0.08f, 1f);

        private int _appliedItemIndex = -1;
        private int _appliedHeatStep = -1;
        private int _appliedRegistryVersion = -1;
        private bool _usingVanillaChild;

        // 本 Mod 自建 OBJ 槽位专属材质（仅在显示矿粉/精矿浆/电解晶时按需创建）
        private Material _customSlotMaterial;

        // 克隆的原版 3D 模型子节点（同物品反复进出槽位时直接复用，避免高频 Instantiate/Destroy）
        private GameObject _vanillaModelInstance;
        private GameObject _vanillaSourceTemplate;
        private int _vanillaInstanceItemIndex;
        private int _vanillaInstanceRegistryVersion = -1;

        // 原版模型热冷却自发光缓存（仅在 heatGlow01 > 0.01f 的电弧炉冷却槽上按需实例化材质，传送带全程保持共享材质）
        private MeshRenderer[] _vanillaRenderers;
        private Material[][] _vanillaOriginalSharedMaterials;
        private Material[][] _vanillaHeatInstancedMaterials;
        private Color[][] _vanillaOriginalColors;
        private bool _vanillaHeatMaterialsActive;

        public void Apply(MeshRenderer slotRenderer, int itemIndex, float heatGlow01)
        {
            if (slotRenderer == null)
            {
                return;
            }

            if (itemIndex == 0)
            {
                _appliedItemIndex = 0;
                _appliedHeatStep = 0;
                if (slotRenderer.gameObject.activeSelf)
                {
                    slotRenderer.gameObject.SetActive(false);
                }
                return;
            }

            float clampedHeat = Mathf.Clamp01(heatGlow01);
            int heatStep = clampedHeat > 0.01f ? Mathf.Max(1, Mathf.RoundToInt(clampedHeat * 50f)) : 0;

            // 先轻量探测原版来源是否已升级（就绪后为纯整数/布尔 O(1) 返回）
            VanillaItemModelResolver.EnsureSourcesScanned();
            int currentRegVer = VanillaItemModelResolver.RegistryVersion;

            // 稳态快速路径：物品、热冷却步进、模型注册表版本均无变化且节点处于激活态
            if (_appliedItemIndex == itemIndex
                && _appliedHeatStep == heatStep
                && (!_usingVanillaChild || _appliedRegistryVersion == currentRegVer)
                && slotRenderer.gameObject.activeSelf)
            {
                return;
            }

            IndustrialVisualMeshKind modKind;
            Color modBaseCol;
            float modMetallic;
            float modSmoothness;
            if (IndustrialItemVisuals.TryResolveModCustomAppearance(
                itemIndex, out modKind, out modBaseCol, out modMetallic, out modSmoothness))
            {
                ApplyModCustomVisual(
                    slotRenderer,
                    itemIndex,
                    modKind,
                    modBaseCol,
                    modMetallic,
                    modSmoothness,
                    clampedHeat,
                    heatStep);
                return;
            }

            ApplyVanillaOrDropboxVisual(slotRenderer, itemIndex, clampedHeat, heatStep, currentRegVer);
        }

        private void ApplyModCustomVisual(
            MeshRenderer slotRenderer,
            int itemIndex,
            IndustrialVisualMeshKind kind,
            Color baseCol,
            float metallic,
            float smoothness,
            float heatGlow01,
            int heatStep)
        {
            Mesh mesh = IndustrialItemVisuals.GetSharedMesh(kind);
            if (mesh == null)
            {
                _appliedItemIndex = 0;
                _appliedHeatStep = 0;
                if (slotRenderer.gameObject.activeSelf)
                {
                    slotRenderer.gameObject.SetActive(false);
                }
                return;
            }

            if (_vanillaModelInstance != null && _vanillaModelInstance.activeSelf)
            {
                _vanillaModelInstance.SetActive(false);
            }

            MeshFilter mf = slotRenderer.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != mesh)
            {
                mf.sharedMesh = mesh;
            }

            if (_customSlotMaterial == null)
            {
                _customSlotMaterial = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_CustomItemSlotMat_" + slotRenderer.name, baseCol, metallic, smoothness, Color.black);
            }
            if (slotRenderer.sharedMaterial != _customSlotMaterial)
            {
                slotRenderer.sharedMaterial = _customSlotMaterial;
            }

            Color finalBase = heatGlow01 > 0.01f
                ? Color.Lerp(baseCol, HotGlowColor, heatGlow01 * 0.85f)
                : baseCol;
            Color finalEmis = heatGlow01 > 0.01f
                ? HotGlowColor * (heatGlow01 * heatGlow01 * 2.6f)
                : Color.black;

            if (_customSlotMaterial.HasProperty("_Color")) _customSlotMaterial.color = finalBase;
            if (_customSlotMaterial.HasProperty("_Metallic")) _customSlotMaterial.SetFloat("_Metallic", metallic);
            if (_customSlotMaterial.HasProperty("_Glossiness")) _customSlotMaterial.SetFloat("_Glossiness", smoothness);
            if (_customSlotMaterial.HasProperty("_EmissionColor"))
            {
                if (heatGlow01 > 0.01f)
                {
                    _customSlotMaterial.EnableKeyword("_EMISSION");
                }
                else
                {
                    _customSlotMaterial.DisableKeyword("_EMISSION");
                }
                _customSlotMaterial.SetColor("_EmissionColor", finalEmis);
            }

            slotRenderer.enabled = true;
            if (!slotRenderer.gameObject.activeSelf)
            {
                slotRenderer.gameObject.SetActive(true);
            }

            _usingVanillaChild = false;
            _appliedItemIndex = itemIndex;
            _appliedHeatStep = heatStep;
        }

        private void ApplyVanillaOrDropboxVisual(
            MeshRenderer slotRenderer,
            int itemIndex,
            float heatGlow01,
            int heatStep,
            int currentRegVer)
        {
            // 若已实例化同物品且注册表未变更，零开销直接复用现有子节点
            bool canReuseExisting = _vanillaModelInstance != null
                && _vanillaInstanceItemIndex == itemIndex
                && _vanillaInstanceRegistryVersion == currentRegVer;

            if (!canReuseExisting)
            {
                bool usedFallbackBox;
                GameObject template = VanillaItemModelResolver.GetOrBuildTemplate(itemIndex, out usedFallbackBox);
                if (template == null)
                {
                    // 极早期场景加载瞬间原版来源与纸盒均未就绪：暂时隐藏并在下一版注册表就绪时自动重绘
                    _appliedItemIndex = -1;
                    _appliedHeatStep = -1;
                    _appliedRegistryVersion = -1;
                    if (slotRenderer.gameObject.activeSelf)
                    {
                        slotRenderer.gameObject.SetActive(false);
                    }
                    return;
                }

                // 若注册表版本号递增但解析出的仍是同一个模板对象，只需刷新版本号，无需销毁重建
                if (_vanillaModelInstance != null
                    && _vanillaInstanceItemIndex == itemIndex
                    && ReferenceEquals(_vanillaSourceTemplate, template))
                {
                    _vanillaInstanceRegistryVersion = currentRegVer;
                    if (!_vanillaModelInstance.activeSelf)
                    {
                        _vanillaModelInstance.SetActive(true);
                    }
                }
                else
                {
                    DestroyVanillaModelInstance();

                    GameObject instance = UnityEngine.Object.Instantiate(template, slotRenderer.transform, false);
                    instance.name = "IR_VanillaItemVisual";
                    instance.transform.localPosition = Vector3.zero;
                    instance.transform.localRotation = Quaternion.identity;
                    instance.transform.localScale = Vector3.one;
                    instance.SetActive(true);

                    _vanillaModelInstance = instance;
                    _vanillaSourceTemplate = template;
                    _vanillaInstanceItemIndex = itemIndex;
                    _vanillaInstanceRegistryVersion = currentRegVer;
                    _vanillaRenderers = instance.GetComponentsInChildren<MeshRenderer>(true);
                    _vanillaOriginalSharedMaterials = null;
                    _vanillaHeatInstancedMaterials = null;
                    _vanillaOriginalColors = null;
                    _vanillaHeatMaterialsActive = false;
                }
            }
            else if (!_vanillaModelInstance.activeSelf)
            {
                _vanillaModelInstance.SetActive(true);
            }

            // 隐藏宿主 MeshRenderer（但保持 slotRenderer.gameObject.activeSelf == true 以兼容过滤预览自旋等调用方）
            if (slotRenderer.enabled)
            {
                slotRenderer.enabled = false;
            }

            ApplyHeatGlowToVanillaInstance(heatGlow01, heatStep);

            if (!slotRenderer.gameObject.activeSelf)
            {
                slotRenderer.gameObject.SetActive(true);
            }

            _usingVanillaChild = true;
            _appliedItemIndex = itemIndex;
            _appliedHeatStep = heatStep;
            _appliedRegistryVersion = currentRegVer;
        }

        private void ApplyHeatGlowToVanillaInstance(float heatGlow01, int heatStep)
        {
            if (_vanillaRenderers == null || _vanillaRenderers.Length == 0)
            {
                return;
            }

            if (heatStep == 0)
            {
                if (_vanillaHeatMaterialsActive)
                {
                    RestoreVanillaSharedMaterials();
                }
                return;
            }

            EnsureVanillaHeatMaterials();
            if (_vanillaHeatInstancedMaterials == null)
            {
                return;
            }

            float tintBlend = heatGlow01 * 0.72f;
            Color emisCol = HotGlowColor * (heatGlow01 * heatGlow01 * 2.2f);

            for (int r = 0; r < _vanillaRenderers.Length; r++)
            {
                MeshRenderer mr = _vanillaRenderers[r];
                if (mr == null) continue;
                Material[] mats = _vanillaHeatInstancedMaterials[r];
                Color[] origCols = _vanillaOriginalColors[r];
                if (mats == null || origCols == null) continue;

                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null) continue;
                    if (mat.HasProperty("_Color"))
                    {
                        mat.color = Color.Lerp(origCols[m], HotGlowColor, tintBlend);
                    }
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", emisCol);
                    }
                }

                if (!_vanillaHeatMaterialsActive)
                {
                    mr.sharedMaterials = mats;
                }
            }

            _vanillaHeatMaterialsActive = true;
        }

        private void EnsureVanillaHeatMaterials()
        {
            if (_vanillaHeatInstancedMaterials != null || _vanillaRenderers == null)
            {
                return;
            }

            int count = _vanillaRenderers.Length;
            _vanillaOriginalSharedMaterials = new Material[count][];
            _vanillaHeatInstancedMaterials = new Material[count][];
            _vanillaOriginalColors = new Color[count][];

            for (int r = 0; r < count; r++)
            {
                MeshRenderer mr = _vanillaRenderers[r];
                if (mr == null) continue;
                Material[] orig = mr.sharedMaterials;
                if (orig == null || orig.Length == 0) continue;

                _vanillaOriginalSharedMaterials[r] = orig;
                Material[] copies = new Material[orig.Length];
                Color[] cols = new Color[orig.Length];

                for (int m = 0; m < orig.Length; m++)
                {
                    if (orig[m] != null)
                    {
                        Material copy = new Material(orig[m]);
                        copies[m] = copy;
                        cols[m] = copy.HasProperty("_Color") ? copy.color : Color.white;
                    }
                    else
                    {
                        cols[m] = Color.white;
                    }
                }

                _vanillaHeatInstancedMaterials[r] = copies;
                _vanillaOriginalColors[r] = cols;
            }
        }

        private void RestoreVanillaSharedMaterials()
        {
            if (!_vanillaHeatMaterialsActive)
            {
                return;
            }
            if (_vanillaRenderers != null && _vanillaOriginalSharedMaterials != null)
            {
                for (int r = 0; r < _vanillaRenderers.Length; r++)
                {
                    if (_vanillaRenderers[r] != null && _vanillaOriginalSharedMaterials[r] != null)
                    {
                        _vanillaRenderers[r].sharedMaterials = _vanillaOriginalSharedMaterials[r];
                    }
                }
            }
            _vanillaHeatMaterialsActive = false;
        }

        private void DestroyVanillaHeatMaterials()
        {
            if (_vanillaHeatInstancedMaterials != null)
            {
                for (int r = 0; r < _vanillaHeatInstancedMaterials.Length; r++)
                {
                    Material[] mats = _vanillaHeatInstancedMaterials[r];
                    if (mats == null) continue;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] != null)
                        {
                            UnityEngine.Object.Destroy(mats[m]);
                        }
                    }
                }
                _vanillaHeatInstancedMaterials = null;
            }
            _vanillaOriginalSharedMaterials = null;
            _vanillaOriginalColors = null;
            _vanillaHeatMaterialsActive = false;
        }

        private void DestroyVanillaModelInstance()
        {
            DestroyVanillaHeatMaterials();
            if (_vanillaModelInstance != null)
            {
                UnityEngine.Object.Destroy(_vanillaModelInstance);
                _vanillaModelInstance = null;
            }
            _vanillaSourceTemplate = null;
            _vanillaRenderers = null;
            _vanillaInstanceItemIndex = 0;
            _vanillaInstanceRegistryVersion = -1;
        }

        private void OnDestroy()
        {
            DestroyVanillaHeatMaterials();
            if (_customSlotMaterial != null)
            {
                UnityEngine.Object.Destroy(_customSlotMaterial);
                _customSlotMaterial = null;
            }
        }
    }
}
