using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        /// <summary>
        /// 为工业电弧炉烟囱创建与 Raft 原版熔炉风格一致的烟雾粒子系统：
        /// 优先从原版 Smelter / Electric_Smelter / CookingPot 预制体克隆原版烟雾 ParticleSystem，
        /// 若未找到则回退为原版低多边形/柔边卡通烟团风格的程序化 ParticleSystem。
        /// </summary>
        private static ParticleSystem CreateVanillaStyleChimneySmoke(Transform parent, Vector3 localPos, List<Item_Base> allItems)
        {
            ParticleSystem templateSmoke = null;
            if (allItems != null)
            {
                string[] preferredNames = new string[]
                {
                    "Placeable_Smelter",
                    "Placeable_Electric_Smelter",
                    "Placeable_CookingPot",
                    "Placeable_CookingStand_Smelter",
                    "Placeable_MotorWheel"
                };

                for (int p = 0; p < preferredNames.Length && templateSmoke == null; p++)
                {
                    for (int i = 0; i < allItems.Count; i++)
                    {
                        Item_Base it = allItems[i];
                        if (it == null || it.settings_buildable == null) continue;
                        if (!string.Equals(it.UniqueName, preferredNames[p], StringComparison.OrdinalIgnoreCase)) continue;
                        Block bp = it.settings_buildable.GetBlockPrefab(0);
                        if (bp == null) continue;
                        ParticleSystem[] systems = bp.GetComponentsInChildren<ParticleSystem>(true);
                        for (int s = 0; s < systems.Length; s++)
                        {
                            ParticleSystem ps = systems[s];
                            if (ps == null) continue;
                            string n = ps.name != null ? ps.name.ToLowerInvariant() : string.Empty;
                            if (n.Contains("smoke"))
                            {
                                templateSmoke = ps;
                                break;
                            }
                        }
                        if (templateSmoke == null && systems.Length > 0)
                        {
                            templateSmoke = systems[0];
                        }
                        if (templateSmoke != null) break;
                    }
                }
            }

            if (templateSmoke != null)
            {
                GameObject cloneObj = UnityEngine.Object.Instantiate(templateSmoke.gameObject, parent, false);
                cloneObj.name = "FurnaceChimneySmoke_VanillaClone";
                cloneObj.SetActive(true);
                cloneObj.transform.localPosition = localPos;
                cloneObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                cloneObj.transform.localScale = Vector3.one * 1.15f;

                ParticleSystem[] allPs = cloneObj.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < allPs.Length; i++)
                {
                    allPs[i].gameObject.SetActive(true);
                    var main = allPs[i].main;
                    main.playOnAwake = false;
                    main.loop = true;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    var emis = allPs[i].emission;
                    emis.enabled = true;
                    if (emis.rateOverTimeMultiplier < 1f)
                    {
                        emis.rateOverTimeMultiplier = 7.5f;
                    }
                    ParticleSystemRenderer r = allPs[i].GetComponent<ParticleSystemRenderer>();
                    if (r != null) r.enabled = true;
                    allPs[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }

                ParticleSystem rootPs = cloneObj.GetComponent<ParticleSystem>();
                if (rootPs != null)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Cloned vanilla smoke ParticleSystem from: " + templateSmoke.name);
                    }
                    return rootPs;
                }
            }

            // Fallback：Raft 柔边浅灰卡通烟团 ParticleSystem
            GameObject smokeObj = new GameObject("FurnaceChimneySmoke_Fallback");
            smokeObj.transform.SetParent(parent, false);
            smokeObj.transform.localPosition = localPos;
            smokeObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem psFallback = smokeObj.AddComponent<ParticleSystem>();
            var fbMain = psFallback.main;
            fbMain.playOnAwake = false;
            fbMain.loop = true;
            fbMain.simulationSpace = ParticleSystemSimulationSpace.World;
            fbMain.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.2f);
            fbMain.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
            fbMain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.44f);
            fbMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            fbMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.76f, 0.78f, 0.80f, 0.52f),
                new Color(0.58f, 0.60f, 0.63f, 0.42f));
            fbMain.maxParticles = 48;

            var fbEmis = psFallback.emission;
            fbEmis.rateOverTime = 7.5f;

            var fbShape = psFallback.shape;
            fbShape.shapeType = ParticleSystemShapeType.Cone;
            fbShape.radius = 0.09f;
            fbShape.angle = 12f;

            var fbSize = psFallback.sizeOverLifetime;
            fbSize.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.55f);
            sizeCurve.AddKey(0.45f, 1.35f);
            sizeCurve.AddKey(1f, 2.35f);
            fbSize.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var fbCol = psFallback.colorOverLifetime;
            fbCol.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] {
                    new GradientColorKey(new Color(0.75f, 0.77f, 0.80f), 0f),
                    new GradientColorKey(new Color(0.86f, 0.88f, 0.90f), 1f)
                },
                new GradientAlphaKey[] {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.55f, 0.16f),
                    new GradientAlphaKey(0.32f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            fbCol.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = smokeObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Texture2D puffTex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                for (int y = 0; y < 64; y++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        float nx = (x - 31.5f) / 31.5f;
                        float ny = (y - 31.5f) / 31.5f;
                        float d = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                        float a = d * d * (3f - 2f * d);
                        puffTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                puffTex.Apply();

                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial("IR_SmokeFallbackMat", CreateSoftSteamTexture(), Color.white);
            }

            psFallback.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return psFallback;
        }

        /// <summary>
        /// 为工业洗矿磁选机顶部 5 喷嘴高压喷淋管创建与 Raft 原版风格一致的水花/水雾粒子系统：
        /// 优先从原版 Sprinkler（洒水器）或 MotorWheel（引擎水花）预制体克隆原版水粒子材质与系统，
        /// 显式激活 GameObject、开启 loop 与持续发射率并朝下（-Y）喷淋覆盖磁选转鼓。
        /// </summary>
        private static ParticleSystem CreateVanillaStyleWaterSpray(Transform parent, Vector3 localPos, List<Item_Base> allItems)
        {
            ParticleSystem templateWater = null;
            string sourceLabel = "none";

            if (allItems != null)
            {
                // 1. 优先通过原版 Sprinkler / MotorWheel 组件定位原生水花粒子系统
                for (int i = 0; i < allItems.Count && templateWater == null; i++)
                {
                    Item_Base it = allItems[i];
                    if (it == null || it.settings_buildable == null) continue;
                    Block bp = it.settings_buildable.GetBlockPrefab(0);
                    if (bp == null) continue;

                    Sprinkler spr = bp.GetComponentInChildren<Sprinkler>(true);
                    if (spr != null)
                    {
                        ParticleSystem[] psArr = bp.GetComponentsInChildren<ParticleSystem>(true);
                        if (psArr != null && psArr.Length > 0)
                        {
                            templateWater = psArr[0];
                            sourceLabel = it.UniqueName + "/" + templateWater.name;
                            break;
                        }
                    }
                }

                for (int i = 0; i < allItems.Count && templateWater == null; i++)
                {
                    Item_Base it = allItems[i];
                    if (it == null || it.settings_buildable == null) continue;
                    Block bp = it.settings_buildable.GetBlockPrefab(0);
                    if (bp == null) continue;

                    MotorWheel mw = bp.GetComponentInChildren<MotorWheel>(true);
                    if (mw != null)
                    {
                        ParticleSystem[] psArr = bp.GetComponentsInChildren<ParticleSystem>(true);
                        for (int s = 0; s < psArr.Length; s++)
                        {
                            if (psArr[s] == null) continue;
                            string n = psArr[s].name != null ? psArr[s].name.ToLowerInvariant() : string.Empty;
                            if (n.Contains("water") || n.Contains("splash") || n.Contains("foam"))
                            {
                                templateWater = psArr[s];
                                sourceLabel = it.UniqueName + "/" + templateWater.name;
                                break;
                            }
                        }
                    }
                }
            }

            if (templateWater != null)
            {
                GameObject cloneObj = UnityEngine.Object.Instantiate(templateWater.gameObject, parent, false);
                cloneObj.name = "WasherWaterSpray_VanillaClone";
                cloneObj.SetActive(true);
                cloneObj.transform.localPosition = localPos;
                // Box/Cone 发射方向为局部 +Z，绕 X 轴旋转 +90° 使水流垂直向下喷向磁选转鼓
                cloneObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                cloneObj.transform.localScale = Vector3.one;

                ParticleSystem[] allPs = cloneObj.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < allPs.Length; i++)
                {
                    allPs[i].gameObject.SetActive(true);
                    var main = allPs[i].main;
                    main.playOnAwake = false;
                    main.loop = true;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.72f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                    main.gravityModifier = 0.65f;
                    main.maxParticles = 96;

                    var emis = allPs[i].emission;
                    emis.enabled = true;
                    emis.rateOverTime = 30f;

                    var shape = allPs[i].shape;
                    shape.enabled = true;
                    shape.shapeType = ParticleSystemShapeType.Box;
                    shape.scale = new Vector3(1.22f, 0.08f, 0.06f);

                    ParticleSystemRenderer r = allPs[i].GetComponent<ParticleSystemRenderer>();
                    if (r != null) r.enabled = true;
                    allPs[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }

                ParticleSystem rootPs = cloneObj.GetComponent<ParticleSystem>();
                if (rootPs != null)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Cloned vanilla water spray ParticleSystem from: " + sourceLabel);
                    }
                    return rootPs;
                }
            }

            // Fallback：柔边水花/水雾粒子系统
            GameObject sprayObj = new GameObject("WasherWaterSpray_Fallback");
            sprayObj.transform.SetParent(parent, false);
            sprayObj.transform.localPosition = localPos;
            sprayObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sprayObj.SetActive(true);

            ParticleSystem psFb = sprayObj.AddComponent<ParticleSystem>();
            var fbMain = psFb.main;
            fbMain.playOnAwake = false;
            fbMain.loop = true;
            fbMain.simulationSpace = ParticleSystemSimulationSpace.World;
            fbMain.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.72f);
            fbMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            fbMain.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            fbMain.gravityModifier = 0.65f;
            fbMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.76f, 0.94f, 1.00f, 0.75f),
                new Color(0.55f, 0.86f, 0.96f, 0.55f));
            fbMain.maxParticles = 96;

            var fbEmis = psFb.emission;
            fbEmis.enabled = true;
            fbEmis.rateOverTime = 30f;

            var fbShape = psFb.shape;
            fbShape.enabled = true;
            fbShape.shapeType = ParticleSystemShapeType.Box;
            fbShape.scale = new Vector3(1.22f, 0.08f, 0.06f);

            ParticleSystemRenderer psr = sprayObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Texture2D dropTex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                for (int y = 0; y < 32; y++)
                {
                    for (int x = 0; x < 32; x++)
                    {
                        float nx = (x - 15.5f) / 15.5f;
                        float ny = (y - 15.5f) / 15.5f;
                        float d = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                        dropTex.SetPixel(x, y, new Color(1f, 1f, 1f, d * d));
                    }
                }
                dropTex.Apply();

                psr.sharedMaterial = CreateAlphaBlendedParticleMaterial("IR_WaterDropFallbackMat", dropTex, Color.white);
            }

            psFb.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return psFb;
        }

        private static Material CreateAlphaBlendedParticleMaterial(string matName, Texture2D tex, Color tint)
        {
            // Sprites/Default 在所有 Unity 打包版本中均原生保留且固定开启 SrcAlpha/OneMinusSrcAlpha 透明混合、
            // 关闭深度写入并支持粒子顶点色（startColor / colorOverLifetime），彻底避免 Particles/Standard Unlit
            // 运行时默认不透明或关键字被裁剪导致的“实心方片”问题。
            Shader sh = Shader.Find("Sprites/Default")
                ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended")
                ?? Shader.Find("UI/Default");
            Material mat = new Material(sh);
            mat.name = matName;
            mat.mainTexture = tex;
            mat.color = tint;
            mat.renderQueue = 3000;
            return mat;
        }

        private static Texture2D _cachedSteamTex;
        private static Texture2D CreateSoftSteamTexture()
        {
            if (_cachedSteamTex != null)
            {
                return _cachedSteamTex;
            }
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;

            // 多叶柔和云团（中心主云 + 5 朵偏移副云），外缘严格归零（r >= 0.92），杜绝任何方片边缘
            float[] cx = { 0.00f,  0.22f, -0.24f,  0.14f, -0.16f,  0.02f };
            float[] cy = { 0.00f,  0.14f,  0.10f, -0.20f, -0.16f,  0.26f };
            float[] cr = { 0.62f,  0.42f,  0.44f,  0.40f,  0.38f,  0.36f };
            float[] cw = { 0.85f,  0.55f,  0.52f,  0.48f,  0.46f,  0.44f };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float rOuter = Mathf.Sqrt(nx * nx + ny * ny);
                    if (rOuter >= 0.94f)
                    {
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, 0f));
                        continue;
                    }

                    float puff = 0f;
                    for (int k = 0; k < cx.Length; k++)
                    {
                        float dx = nx - cx[k];
                        float dy = ny - cy[k];
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / cr[k];
                        if (d < 1f)
                        {
                            float s = 1f - d;
                            puff += cw[k] * (s * s * (3f - 2f * s));
                        }
                    }

                    float edgeFade = Mathf.Clamp01((0.94f - rOuter) / 0.24f);
                    edgeFade = edgeFade * edgeFade * (3f - 2f * edgeFade);
                    float a = Mathf.Clamp01(puff * 0.72f) * edgeFade;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _cachedSteamTex = tex;
            return tex;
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

        /// <summary>
        /// 彻底清除原版模板（如小方桌）残留的所有 Collider 与 AdvancedCollision，
        /// 避免出现看不见的超高碰撞盒托起掉落物或误触发 X 移除提示。
        /// </summary>
        private static void StripTemplateColliders(GameObject rootObj, Block block, out int overlapLayer)
        {
            // 放置重叠检测盒（AdvancedCollision）必须放在 Ignore Raycast 层（Layer 2）：
            // AdvancedCollision.IsOverlapping 仅读取 BoxCollider 几何范围执行 OverlapBox，不依赖自身所在层；
            // 若放在 Block 层，其巨型 Trigger 会拦截 Raft 的交互射线，导致机器内部/凹陷处的所有控制台按钮无法触发。
            int ignoreRayLayer = LayerMask.NameToLayer("Ignore Raycast");
            overlapLayer = ignoreRayLayer >= 0 ? ignoreRayLayer : 2;

            AdvancedCollision[] oldOverlaps = rootObj.GetComponentsInChildren<AdvancedCollision>(true);
            for (int i = 0; i < oldOverlaps.Length; i++)
            {
                if (oldOverlaps[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldOverlaps[i]);
                }
            }

            Collider[] oldColliders = rootObj.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < oldColliders.Length; i++)
            {
                if (oldColliders[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldColliders[i]);
                }
            }

            if (block != null)
            {
                block.onoffColliders = new Collider[0];
                block.blockColliders = new BoxCollider[0];
            }
        }

        /// <summary>
        /// 若原版模板原本把 StableComponent 放在 colliderPrefab 里，置空 colliderPrefab 前补一个贴底 GizmoBox，
        /// 保证放置与拆地基时的稳定性检测依然正常。
        /// </summary>
        private static void EnsureFallbackStability(GameObject rootObj, Block block, Transform surfaceFrame)
        {
            if (rootObj == null || block == null)
            {
                return;
            }

            StableComponent existing = rootObj.GetComponentInChildren<StableComponent>(true);
            if (existing != null && existing.requiredGizmoColliders != null && existing.requiredGizmoColliders.Length > 0)
            {
                bool hasValidGizmo = false;
                for (int i = 0; i < existing.requiredGizmoColliders.Length; i++)
                {
                    if (existing.requiredGizmoColliders[i] != null)
                    {
                        hasValidGizmo = true;
                        break;
                    }
                }
                if (hasValidGizmo)
                {
                    block.stableComponent = existing;
                    return;
                }
            }

            if (existing == null)
            {
                existing = rootObj.AddComponent<StableComponent>();
            }

            GameObject gizmoObj = new GameObject("FallbackStableGizmo");
            gizmoObj.transform.SetParent(surfaceFrame != null ? surfaceFrame : rootObj.transform, false);
            gizmoObj.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            gizmoObj.transform.localRotation = Quaternion.identity;

            GizmoBox gizmo = gizmoObj.AddComponent<GizmoBox>();
            gizmo.size = new Vector3(0.22f, 0.12f, 0.22f);

            existing.requireAll = true;
            existing.requiredHitCount = 1;
            existing.requiredGizmoColliders = new GizmoBox[] { gizmo };
            block.stableComponent = existing;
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

        /// <summary>
        /// 标准化可放置建筑 Prefab 构建上下文，封装模板克隆/剥离、Block 通用参数、VisualRoot 与重叠层信息。
        /// </summary>
        internal struct PlaceableBlockPrefabContext
        {
            public GameObject RootObj;
            public Block Block;
            public GameObject VisualRoot;
            public int OverlapLayer;
        }

        /// <summary>
        /// 一键创建已清理原版残留视觉与碰撞体的可放置 Block 预制体骨架：
        /// 新建工业建筑时只需 ~15 行即可完成骨架、碰撞盒、稳定盒与交互区装配。
        /// </summary>
        internal static PlaceableBlockPrefabContext CreateBasePlaceableBlockPrefab(
            Block template,
            Item_Base item,
            string prefabName,
            DPS dpsType,
            bool isRotateable,
            bool forceRotationToQuadDirection,
            Axis perpendicularAxis,
            bool useFallbackFloorStability)
        {
            GameObject rootObj;
            Block block;

            if (template != null)
            {
                rootObj = UnityEngine.Object.Instantiate(template.gameObject, _prefabVault.transform);
                rootObj.name = prefabName;
                block = rootObj.GetComponent<Block>();
                StripTemplateVisuals(rootObj);
            }
            else
            {
                rootObj = new GameObject(prefabName);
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
            block.isRotateable = isRotateable;
            block.canRotateFreely = false;
            block.forceRotationToQuadDirection = forceRotationToQuadDirection;
            block.perpendicularAxis = perpendicularAxis;
            block.rotateAmount = 90f;
            block.snapRotateAmount = 90f;
            block.dpsType = dpsType;

            int overlapLayer;
            StripTemplateColliders(rootObj, block, out overlapLayer);
            RaycastInteractable[] oldRootRays = rootObj.GetComponents<RaycastInteractable>();
            for (int i = 0; i < oldRootRays.Length; i++)
            {
                if (oldRootRays[i] != null) UnityEngine.Object.DestroyImmediate(oldRootRays[i]);
            }
            RaycastInteractable_Redirect[] oldRootRedirs = rootObj.GetComponents<RaycastInteractable_Redirect>();
            for (int i = 0; i < oldRootRedirs.Length; i++)
            {
                if (oldRootRedirs[i] != null) UnityEngine.Object.DestroyImmediate(oldRootRedirs[i]);
            }
            if (useFallbackFloorStability)
            {
                EnsureFallbackStability(rootObj, block, rootObj.transform);
            }
            block.colliderPrefab = null;

            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(rootObj.transform, false);

            PlaceableBlockPrefabContext ctx;
            ctx.RootObj = rootObj;
            ctx.Block = block;
            ctx.VisualRoot = visualRoot;
            ctx.OverlapLayer = overlapLayer;
            return ctx;
        }

        internal static BoxCollider AddSolidBoxCollider(Transform parent, string name, Vector3 center, Vector3 size)
        {
            GameObject colObj = new GameObject(name);
            colObj.transform.SetParent(parent, false);
            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer >= 0) colObj.layer = blockLayer;
            BoxCollider col = colObj.AddComponent<BoxCollider>();
            col.center = center;
            col.size = size;
            return col;
        }

        internal static BoxCollider AddOverlapBox(Transform parent, string name, int overlapLayer, Vector3 center, Vector3 size)
        {
            GameObject overlapObj = new GameObject(name);
            overlapObj.transform.SetParent(parent, false);
            overlapObj.layer = overlapLayer;
            BoxCollider overlapCol = overlapObj.AddComponent<BoxCollider>();
            overlapCol.isTrigger = true;
            overlapCol.center = center;
            overlapCol.size = size;
            overlapObj.AddComponent<AdvancedCollision>();
            return overlapCol;
        }

        internal static void ConfigureStabilityGizmo(GameObject rootObj, Block block, string gizmoName, Vector3 localPos, Vector3 size)
        {
            if (rootObj == null || block == null) return;

            GizmoBox[] oldGizmos = rootObj.GetComponentsInChildren<GizmoBox>(true);
            for (int i = 0; i < oldGizmos.Length; i++)
            {
                if (oldGizmos[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldGizmos[i].gameObject);
                }
            }

            StableComponent stable = rootObj.GetComponent<StableComponent>();
            if (stable == null)
            {
                stable = rootObj.AddComponent<StableComponent>();
            }

            GameObject gizmoObj = new GameObject(gizmoName);
            gizmoObj.transform.SetParent(rootObj.transform, false);
            gizmoObj.transform.localPosition = localPos;
            gizmoObj.transform.localRotation = Quaternion.identity;

            GizmoBox gizmo = gizmoObj.AddComponent<GizmoBox>();
            gizmo.size = size;

            stable.requireAll = true;
            stable.requiredHitCount = 1;
            stable.requiredGizmoColliders = new GizmoBox[] { gizmo };
            block.stableComponent = stable;
        }

        internal static GameObject CreateInteractZone<T>(
            Transform parent,
            string name,
            Vector3 center,
            Vector3 size,
            out T zoneComponent)
            where T : MonoBehaviour, IRaycastable
        {
            GameObject zoneObj = new GameObject(name);
            zoneObj.transform.SetParent(parent, false);
            int interactLayer = RaftGameFacade.InteractLayer;
            if (interactLayer >= 0) zoneObj.layer = interactLayer;

            zoneComponent = zoneObj.AddComponent<T>();

            RaycastInteractable rc = zoneObj.AddComponent<RaycastInteractable>();
            rc.InitRaycastables();

            BoxCollider col = zoneObj.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = center;
            col.size = size;
            return zoneObj;
        }

        internal static void FinalizePlaceableBlockPrefab(Block block, BoxCollider[] solidColliders, Collider[] onOffColliders)
        {
            if (block == null) return;
            block.blockColliders = solidColliders ?? new BoxCollider[0];
            block.onoffColliders = onOffColliders ?? new Collider[0];

            OccupyingComponent occ = block.GetComponent<OccupyingComponent>();
            if (occ != null) occ.FindRenderers();
        }
    }
}
