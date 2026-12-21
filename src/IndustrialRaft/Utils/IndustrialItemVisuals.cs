using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Utils
{
    public enum IndustrialVisualMeshKind
    {
        None = 0,
        Ingot = 1,
        Glass = 2,
        Ore = 3,
        Dust = 4,
        Slurry = 5,
        Crystal = 6,
        GenericCrate = 7
    }

    /// <summary>
    /// 通用独立 3D 物料模型库（供所有工业加工机、冷却暂存区及未来传送带/分拣器统一复用）：
    /// 1. 金属锭、玻璃、原矿、矿粉/沙子、湿法精矿浆、电解晶均为独立嵌入式 OBJ（底面贴齐 Y=0，居中于原点）；
    /// 2. 所有模型尺寸严格匹配统一传送带内宽标准（0.64m），避免在机器间重复硬编码网格。
    /// </summary>
    public static class IndustrialItemVisuals
    {
        public const float StandardConveyorInnerWidth = 0.64f;
        public const float StandardConveyorOuterWidth = 0.76f;
        public const float StandardConveyorClearHeight = 0.52f;
        public const float StandardConveyorSurfaceY = 0.65f;

        private static readonly Dictionary<IndustrialVisualMeshKind, Mesh> MeshCache =
            new Dictionary<IndustrialVisualMeshKind, Mesh>();

        public static string GetResourceName(IndustrialVisualMeshKind kind)
        {
            switch (kind)
            {
                case IndustrialVisualMeshKind.Ingot:   return "IndustrialRaft.Assets.item_ingot.obj";
                case IndustrialVisualMeshKind.Glass:   return "IndustrialRaft.Assets.item_glass.obj";
                case IndustrialVisualMeshKind.Ore:     return "IndustrialRaft.Assets.item_ore.obj";
                case IndustrialVisualMeshKind.Dust:    return "IndustrialRaft.Assets.item_dust.obj";
                case IndustrialVisualMeshKind.Slurry:  return "IndustrialRaft.Assets.item_slurry.obj";
                case IndustrialVisualMeshKind.Crystal: return "IndustrialRaft.Assets.item_crystal.obj";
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
            if (kind == IndustrialVisualMeshKind.GenericCrate)
            {
                Mesh crate = BuildGenericCrateMesh(0.36f, 0.24f, 0.36f);
                MeshCache[kind] = crate;
                return crate;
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

        public static void ResolveItemAppearance(
            int itemIndex,
            out IndustrialVisualMeshKind meshKind,
            out Color baseColor,
            out float metallic,
            out float smoothness,
            out bool isTransparent)
        {
            meshKind = IndustrialVisualMeshKind.None;
            baseColor = new Color(0.72f, 0.76f, 0.80f, 1f);
            metallic = 0.5f;
            smoothness = 0.5f;
            isTransparent = false;

            if (itemIndex == 0)
            {
                return;
            }

            Item_Base item = ItemManager.GetItemByIndex(itemIndex);
            string uname = item != null ? item.UniqueName : string.Empty;

            if (uname == "MetalIngot")
            {
                meshKind = IndustrialVisualMeshKind.Ingot;
                baseColor = new Color(0.74f, 0.78f, 0.82f, 1f);
                metallic = 0.86f;
                smoothness = 0.74f;
            }
            else if (uname == "CopperIngot")
            {
                meshKind = IndustrialVisualMeshKind.Ingot;
                baseColor = new Color(0.88f, 0.48f, 0.22f, 1f);
                metallic = 0.88f;
                smoothness = 0.76f;
            }
            else if (uname == "TitaniumIngot")
            {
                meshKind = IndustrialVisualMeshKind.Ingot;
                baseColor = new Color(0.84f, 0.88f, 0.95f, 1f);
                metallic = 0.90f;
                smoothness = 0.80f;
            }
            else if (uname == "Glass")
            {
                meshKind = IndustrialVisualMeshKind.Glass;
                baseColor = new Color(0.58f, 0.88f, 0.96f, 0.72f);
                metallic = 0.08f;
                smoothness = 0.90f;
                isTransparent = true;
            }
            else if (uname == "MetalOre")
            {
                meshKind = IndustrialVisualMeshKind.Ore;
                baseColor = new Color(0.46f, 0.48f, 0.52f, 1f);
                metallic = 0.45f;
                smoothness = 0.35f;
            }
            else if (uname == "CopperOre")
            {
                meshKind = IndustrialVisualMeshKind.Ore;
                baseColor = new Color(0.76f, 0.42f, 0.22f, 1f);
                metallic = 0.50f;
                smoothness = 0.38f;
            }
            else if (uname == "TitaniumOre")
            {
                meshKind = IndustrialVisualMeshKind.Ore;
                baseColor = new Color(0.68f, 0.74f, 0.84f, 1f);
                metallic = 0.58f;
                smoothness = 0.45f;
            }
            else if (uname == "Sand")
            {
                meshKind = IndustrialVisualMeshKind.Dust;
                baseColor = new Color(0.86f, 0.78f, 0.56f, 1f);
                metallic = 0.05f;
                smoothness = 0.14f;
            }
            else if (uname == PluginInfo.ItemNameMetalDust)
            {
                meshKind = IndustrialVisualMeshKind.Dust;
                baseColor = new Color(0.48f, 0.50f, 0.54f, 1f);
                metallic = 0.28f;
                smoothness = 0.20f;
            }
            else if (uname == PluginInfo.ItemNameCopperDust)
            {
                meshKind = IndustrialVisualMeshKind.Dust;
                baseColor = new Color(0.84f, 0.48f, 0.22f, 1f);
                metallic = 0.35f;
                smoothness = 0.22f;
            }
            else if (uname == PluginInfo.ItemNameTitaniumDust)
            {
                meshKind = IndustrialVisualMeshKind.Dust;
                baseColor = new Color(0.72f, 0.78f, 0.88f, 1f);
                metallic = 0.38f;
                smoothness = 0.26f;
            }
            else if (uname == PluginInfo.ItemNamePurifiedMetalDust)
            {
                meshKind = IndustrialVisualMeshKind.Slurry;
                baseColor = new Color(0.24f, 0.28f, 0.32f, 1f);
                metallic = 0.15f;
                smoothness = 0.78f;
            }
            else if (uname == PluginInfo.ItemNamePurifiedCopperDust)
            {
                meshKind = IndustrialVisualMeshKind.Slurry;
                baseColor = new Color(0.26f, 0.46f, 0.44f, 1f);
                metallic = 0.15f;
                smoothness = 0.78f;
            }
            else if (uname == PluginInfo.ItemNamePurifiedTitaniumDust)
            {
                meshKind = IndustrialVisualMeshKind.Slurry;
                baseColor = new Color(0.32f, 0.36f, 0.46f, 1f);
                metallic = 0.18f;
                smoothness = 0.80f;
            }
            else if (uname == PluginInfo.ItemNameElectrolyticMetalCrystal)
            {
                meshKind = IndustrialVisualMeshKind.Crystal;
                baseColor = new Color(0.78f, 0.82f, 0.88f, 1f);
                metallic = 0.82f;
                smoothness = 0.82f;
            }
            else if (uname == PluginInfo.ItemNameElectrolyticCopperCrystal)
            {
                meshKind = IndustrialVisualMeshKind.Crystal;
                baseColor = new Color(0.94f, 0.54f, 0.24f, 1f);
                metallic = 0.86f;
                smoothness = 0.84f;
            }
            else if (uname == PluginInfo.ItemNameSpongeTitaniumCrystal)
            {
                meshKind = IndustrialVisualMeshKind.Crystal;
                baseColor = new Color(0.82f, 0.88f, 0.96f, 1f);
                metallic = 0.84f;
                smoothness = 0.86f;
            }
            else if (uname == "Stone")
            {
                meshKind = IndustrialVisualMeshKind.Ore;
                baseColor = new Color(0.56f, 0.56f, 0.54f, 1f);
                metallic = 0.10f;
                smoothness = 0.18f;
            }
            else if (uname == "Clay")
            {
                meshKind = IndustrialVisualMeshKind.Ore;
                baseColor = new Color(0.68f, 0.56f, 0.44f, 1f);
                metallic = 0.06f;
                smoothness = 0.22f;
            }
            else
            {
                // Tier-2 通用工业托盘/货箱回退：任何原版或未来新增物品均可零代码直接上带渲染
                meshKind = IndustrialVisualMeshKind.GenericCrate;
                baseColor = new Color(0.76f, 0.72f, 0.64f, 1f);
                metallic = 0.18f;
                smoothness = 0.32f;
            }
        }

        private static Mesh BuildGenericCrateMesh(float width, float height, float depth)
        {
            float hx = width * 0.5f;
            float hz = depth * 0.5f;
            float y0 = 0f;
            float y1 = height;

            Vector3[] verts = new Vector3[]
            {
                // Front (+Z)
                new Vector3(-hx, y0, hz), new Vector3(hx, y0, hz), new Vector3(hx, y1, hz), new Vector3(-hx, y1, hz),
                // Back (-Z)
                new Vector3(hx, y0, -hz), new Vector3(-hx, y0, -hz), new Vector3(-hx, y1, -hz), new Vector3(hx, y1, -hz),
                // Left (-X)
                new Vector3(-hx, y0, -hz), new Vector3(-hx, y0, hz), new Vector3(-hx, y1, hz), new Vector3(-hx, y1, -hz),
                // Right (+X)
                new Vector3(hx, y0, hz), new Vector3(hx, y0, -hz), new Vector3(hx, y1, -hz), new Vector3(hx, y1, hz),
                // Top (+Y)
                new Vector3(-hx, y1, hz), new Vector3(hx, y1, hz), new Vector3(hx, y1, -hz), new Vector3(-hx, y1, -hz),
                // Bottom (-Y)
                new Vector3(-hx, y0, -hz), new Vector3(hx, y0, -hz), new Vector3(hx, y0, hz), new Vector3(-hx, y0, hz)
            };

            Vector3[] normals = new Vector3[]
            {
                Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
                Vector3.left, Vector3.left, Vector3.left, Vector3.left,
                Vector3.right, Vector3.right, Vector3.right, Vector3.right,
                Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                Vector3.down, Vector3.down, Vector3.down, Vector3.down
            };

            Vector2[] uvs = new Vector2[24];
            for (int f = 0; f < 6; f++)
            {
                int b = f * 4;
                uvs[b + 0] = new Vector2(0f, 0f);
                uvs[b + 1] = new Vector2(1f, 0f);
                uvs[b + 2] = new Vector2(1f, 1f);
                uvs[b + 3] = new Vector2(0f, 1f);
            }

            int[] tris = new int[36];
            for (int f = 0; f < 6; f++)
            {
                int v = f * 4;
                int t = f * 6;
                tris[t + 0] = v + 0;
                tris[t + 1] = v + 2;
                tris[t + 2] = v + 1;
                tris[t + 3] = v + 0;
                tris[t + 4] = v + 3;
                tris[t + 5] = v + 2;
            }

            Mesh mesh = new Mesh();
            mesh.name = "IR_GenericItemCrate";
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 创建一个通用可切换的 3D 物料展示槽位节点（供炉膛、冷却暂存区、传送带统一使用）。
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
            mr.sharedMaterial = ProceduralAssetFactory.CreateSolidMaterial("IR_ItemSlotMat_" + name, Color.gray, 0.5f, 0.5f, Color.black);
            go.SetActive(false);
            return mr;
        }

        /// <summary>
        /// 将通用展示槽位刷新为指定物品的独立 3D 模型与材质（支持热冷却自发光混合）。
        /// </summary>
        public static void ApplyItemToSlot(MeshRenderer slotRenderer, int itemIndex, float heatGlow01 = 0f)
        {
            if (slotRenderer == null)
            {
                return;
            }
            if (itemIndex == 0)
            {
                if (slotRenderer.gameObject.activeSelf)
                {
                    slotRenderer.gameObject.SetActive(false);
                }
                return;
            }

            IndustrialVisualMeshKind kind;
            Color baseCol;
            float metallic;
            float smoothness;
            bool isTrans;
            ResolveItemAppearance(itemIndex, out kind, out baseCol, out metallic, out smoothness, out isTrans);

            Mesh mesh = GetSharedMesh(kind);
            if (mesh == null)
            {
                if (slotRenderer.gameObject.activeSelf)
                {
                    slotRenderer.gameObject.SetActive(false);
                }
                return;
            }

            MeshFilter mf = slotRenderer.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != mesh)
            {
                mf.sharedMesh = mesh;
            }

            if (!slotRenderer.gameObject.activeSelf)
            {
                slotRenderer.gameObject.SetActive(true);
            }

            Material mat = slotRenderer.material;
            if (mat != null)
            {
                if (kind == IndustrialVisualMeshKind.GenericCrate)
                {
                    Item_Base item = ItemManager.GetItemByIndex(itemIndex);
                    Sprite sp = (item != null && item.settings_Inventory != null) ? item.settings_Inventory.Sprite : null;
                    if (sp != null && sp.texture != null && sp.texture.width > 0 && sp.texture.height > 0)
                    {
                        Rect r = sp.textureRect;
                        mat.mainTexture = sp.texture;
                        mat.mainTextureScale = new Vector2(r.width / sp.texture.width, r.height / sp.texture.height);
                        mat.mainTextureOffset = new Vector2(r.x / sp.texture.width, r.y / sp.texture.height);
                        baseCol = Color.white;
                    }
                    else
                    {
                        mat.mainTexture = null;
                        mat.mainTextureScale = Vector2.one;
                        mat.mainTextureOffset = Vector2.zero;
                    }
                }
                else
                {
                    mat.mainTexture = null;
                    mat.mainTextureScale = Vector2.one;
                    mat.mainTextureOffset = Vector2.zero;
                }

                Color hotCol = new Color(1.0f, 0.46f, 0.08f, 1f);
                Color finalBase = heatGlow01 > 0.01f
                    ? Color.Lerp(baseCol, hotCol, heatGlow01 * 0.85f)
                    : baseCol;
                Color finalEmis = heatGlow01 > 0.01f
                    ? hotCol * (heatGlow01 * heatGlow01 * 2.6f)
                    : Color.black;

                if (mat.HasProperty("_Color")) mat.color = finalBase;
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
                if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", finalEmis);
                }
            }
        }
    }
}
