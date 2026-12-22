using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    public static partial class CustomItemRegistry
    {
        private static Item_Base BuildSmallSprinklerItem(List<Item_Base> allItems)
        {
            Item_Base item = ScriptableObject.CreateInstance<Item_Base>();
            item.name = PluginInfo.ItemNameSmallSprinkler;
            item.Initialize(PluginInfo.ItemIndexSmallSprinkler, PluginInfo.ItemNameSmallSprinkler, 1);

            InitDefaultEmptySettings(item);

            Sprite icon = ProceduralAssetFactory.LoadItemIcon(PluginInfo.ItemNameSmallSprinkler);
            item.settings_Inventory = new ItemInstance_Inventory(
                icon,
                "IR/Item/SmallSprinkler",
                ResolveConfiguredStackSize(PluginInfo.ItemNameSmallSprinkler));
            item.settings_Inventory.DisplayName = "小型洒水器";
            item.settings_Inventory.Description = "工业 5×5 正方形区域自动洒水器（水电双供：喷洒 30W / 待机 5W，仅限淡水）。支持后方 -Z 接入原版淡水管网或手持淡水容器按 E 灌水。";

            Item_Base templateItem;
            Block template = FindCleanPlaceableTemplate(allItems, out templateItem);
            if (templateItem != null)
            {
                RegisterPlacementTemplate(item.UniqueIndex, templateItem);
            }
            Block customPrefab = CreateSmallSprinklerPrefab(template, item);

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

            item.settings_recipe = BuildConfiguredRecipe(allItems, PluginInfo.ItemNameSmallSprinkler);
            return item;
        }

        private static Block CreateSmallSprinklerPrefab(Block template, Item_Base item)
        {
            PlaceableBlockPrefabContext ctx = CreateBasePlaceableBlockPrefab(
                template,
                item,
                "IR_Prefab_SmallSprinkler",
                DPS.Floor,
                true,
                false,
                Axis.Y,
                true);

            ctx.VisualRoot.transform.localPosition = Vector3.zero;
            ctx.VisualRoot.transform.localRotation = Quaternion.identity;

            Texture2D sprinklerAoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.small_sprinkler_ao.png",
                "IR_Sprinkler_ContactAO_Overlay",
                0.74f);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.72f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.44f, 401, 1.15f),
                sprinklerAoOverlay);
            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_WoodTrim", new Color(0.45f, 0.30f, 0.18f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.85f, 419, 1.25f),
                sprinklerAoOverlay);
            Material matHull = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_Hull", new Color(0.18f, 0.42f, 0.47f, 1f), 0.20f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.30f, 431, 1.15f),
                sprinklerAoOverlay);
            Material matDark = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_DarkHardware", new Color(0.15f, 0.17f, 0.20f, 1f), 0.65f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 439, 1.20f),
                sprinklerAoOverlay);
            Material matPipeBlue = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_WaterInletBlue", new Color(0.18f, 0.48f, 0.68f, 1f), 0.24f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 443, 1.20f),
                sprinklerAoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_Brass", new Color(0.80f, 0.62f, 0.24f, 1f), 0.86f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.16f, 449, 1.35f),
                sprinklerAoOverlay);
            Material matBrassMoving = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Sprinkler_BrassMoving", new Color(0.84f, 0.66f, 0.26f, 1f), 0.88f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.12f, 457, 1.35f),
                sprinklerAoOverlay);

            // 动态指示灯、前置液位水柱与接线端子不叠加 UV1 AO
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Sprinkler_StatusLed", new Color(0.55f, 0.14f, 0.14f, 1f), 0.08f, 0.86f, new Color(0.20f, 0.04f, 0.04f, 1f));
            Material matWater = ProceduralAssetFactory.CreateTransparentMaterial(
                "IR_Sprinkler_WaterFill", new Color(0.16f, 0.72f, 0.94f, 0.82f), 0.84f, new Color(0.04f, 0.24f, 0.34f, 1f));
            Material matTermRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Sprinkler_RedTerminal", new Color(0.86f, 0.18f, 0.15f, 1f), 0.40f, 0.62f, Color.black);
            Material matTermBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Sprinkler_BlueTerminal", new Color(0.16f, 0.44f, 0.88f, 1f), 0.40f, 0.62f, Color.black);

            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_WoodTrim"] = matWood;
            matMap["Mat_Hull"] = matHull;
            matMap["Mat_DarkHardware"] = matDark;
            matMap["Mat_WaterInletBlue"] = matPipeBlue;
            matMap["Mat_Brass"] = matBrass;
            matMap["Mat_BrassMoving"] = matBrassMoving;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_SightGlass"] = matWater;
            matMap["Mat_RedTerminal"] = matTermRed;
            matMap["Mat_BlueTerminal"] = matTermBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.small_sprinkler.obj",
                ctx.VisualRoot.transform,
                matMap,
                matIron,
                true);

            // 物理碰撞盒与重叠检测盒底部保持 >= 0.14m，避免与 0.04m 高甲板电缆同格冲突
            BoxCollider mainCollider = AddSolidBoxCollider(
                ctx.RootObj.transform,
                "SmallSprinklerBodyCollider",
                new Vector3(0f, 0.62f, 0f),
                new Vector3(0.62f, 0.96f, 0.62f));

            AddOverlapBox(
                ctx.RootObj.transform,
                "SmallSprinklerOverlapBox",
                ctx.OverlapLayer,
                new Vector3(0f, 0.56f, 0f),
                new Vector3(0.58f, 0.84f, 0.58f));

            SmallSprinklerNode sprinklerNode = ctx.RootObj.AddComponent<SmallSprinklerNode>();

            Transform sprayParent = ctx.RootObj.transform;
            Renderer tmpRend;
            if (parts.TryGetValue("Sprinkler_NozzleHead", out tmpRend) && tmpRend != null)
            {
                sprinklerNode.rotorTransform = tmpRend.transform;
                sprayParent = tmpRend.transform;
            }
            if (parts.TryGetValue("Sprinkler_StatusLed", out tmpRend) && tmpRend != null)
            {
                sprinklerNode.statusLedRenderer = tmpRend;
            }
            if (parts.TryGetValue("Sprinkler_WaterColumn", out tmpRend) && tmpRend != null)
            {
                RecenterMeshToLocalBounds(tmpRend);
                sprinklerNode.waterLevelTransform = tmpRend.transform;
            }

            ParticleSystem[] spraySystems = CreateSmallSprinklerSprayRig(sprayParent);
            sprinklerNode.sprayParticleSystems = spraySystems;
            sprinklerNode.waterParticles = spraySystems != null && spraySystems.Length > 0 ? spraySystems[0] : null;

            RaycastInteractable raycast = ctx.RootObj.GetComponent<RaycastInteractable>();
            if (raycast == null)
            {
                raycast = ctx.RootObj.AddComponent<RaycastInteractable>();
            }
            raycast.InitRaycastables();

            GameObject interactObj = new GameObject("SmallSprinklerInteractTrigger");
            interactObj.transform.SetParent(ctx.RootObj.transform, false);
            interactObj.transform.localPosition = Vector3.zero;
            int interactLayer = RaftGameFacade.InteractLayer;
            if (interactLayer >= 0)
            {
                interactObj.layer = interactLayer;
            }
            BoxCollider interactCol = interactObj.AddComponent<BoxCollider>();
            interactCol.isTrigger = true;
            interactCol.center = new Vector3(0f, 0.62f, 0f);
            interactCol.size = new Vector3(0.72f, 1.18f, 0.78f);
            RaycastInteractable_Redirect redirect = interactObj.AddComponent<RaycastInteractable_Redirect>();
            redirect.SetRaycastInteractableTarget(raycast);
            sprinklerNode.interactTriggerObject = interactObj;

            FinalizePlaceableBlockPrefab(
                ctx.Block,
                new BoxCollider[] { mainCollider },
                new Collider[] { mainCollider, interactCol });

            if (IndustrialRaftPlugin.Log != null)
            {
                IndustrialRaftPlugin.Log.LogInfo(string.Format(
                    "[IndustrialRaft] Built SmallSprinkler prefab (template={0}, dpsType={1}, meshParts={2}, spraySystems={3})",
                    template != null ? template.name : "none",
                    ctx.Block.dpsType,
                    parts.Count,
                    spraySystems != null ? spraySystems.Length : 0));
            }

            return ctx.Block;
        }

        private static void RecenterMeshToLocalBounds(Renderer rend)
        {
            if (rend == null)
            {
                return;
            }
            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
            {
                return;
            }

            Mesh src = mf.sharedMesh;
            Vector3 center = src.bounds.center;
            Vector3[] verts = src.vertices;
            if (verts == null || verts.Length == 0)
            {
                return;
            }

            Mesh centered = UnityEngine.Object.Instantiate(src);
            centered.name = src.name + "_Centered";
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] -= center;
            }
            centered.vertices = verts;
            centered.RecalculateBounds();
            mf.sharedMesh = centered;
            rend.transform.localPosition = center;
        }

        private static Texture2D _cachedWaterDropTex;
        private static Texture2D _cachedWaterMistTex;

        private static Texture2D GetOrCreateWaterDropTexture()
        {
            if (_cachedWaterDropTex != null)
            {
                return _cachedWaterDropTex;
            }
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float d = Mathf.Clamp01(1f - r);
                    float alpha = d * d * (3f - 2f * d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            _cachedWaterDropTex = tex;
            return tex;
        }

        private static Texture2D GetOrCreateWaterMistTexture()
        {
            if (_cachedWaterMistTex != null)
            {
                return _cachedWaterMistTex;
            }
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float d = Mathf.Clamp01(1f - r);
                    float alpha = d * d * d * 0.65f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            _cachedWaterMistTex = tex;
            return tex;
        }

        /// <summary>
        /// 构建随顶部 4 臂黄铜喷头同步旋转的洒水粒子组：
        /// - 4 股主水柱射流（挂于各喷嘴尖端，StretchedBillboard 拉伸水丝 + 重力抛物线覆盖 5x5 区域）
        /// - 1 层细腻雾化水雾（增强灌溉湿润空气感）
        /// </summary>
        private static ParticleSystem[] CreateSmallSprinklerSprayRig(Transform nozzleHeadTransform)
        {
            Material jetMat = CreateAlphaBlendedParticleMaterial(
                "IR_SmallSprinklerJetMat",
                GetOrCreateWaterDropTexture(),
                Color.white);
            Material mistMat = CreateAlphaBlendedParticleMaterial(
                "IR_SmallSprinklerMistMat",
                GetOrCreateWaterMistTexture(),
                Color.white);

            List<ParticleSystem> systems = new List<ParticleSystem>(5);

            // 对应 generate_small_sprinkler.py 中 4 根斜向喷臂的喷嘴尖端位置：
            // Blender (cos*0.235, sin*0.235, 1.370) -> Unity (-cos*0.235, 1.370, -sin*0.235)
            // 仰角约 32 度（朝外水平 0.848，朝上 0.530）
            const float tipRadius = 0.235f;
            const float tipHeight = 1.370f;
            const float launchElevationDeg = 32f;

            for (int i = 0; i < 4; i++)
            {
                float rad = (i * 90f + 45f) * Mathf.Deg2Rad;
                float ca = Mathf.Cos(rad);
                float sa = Mathf.Sin(rad);
                Vector3 localPos = new Vector3(-ca * tipRadius, tipHeight, -sa * tipRadius);
                Vector3 outwardHoriz = new Vector3(-ca, 0f, -sa).normalized;
                float elevRad = launchElevationDeg * Mathf.Deg2Rad;
                Vector3 shootDir = (outwardHoriz * Mathf.Cos(elevRad) + Vector3.up * Mathf.Sin(elevRad)).normalized;

                GameObject jetObj = new GameObject("SmallSprinklerNozzleJet_" + i);
                jetObj.transform.SetParent(nozzleHeadTransform, false);
                jetObj.transform.localPosition = localPos;
                jetObj.transform.localRotation = Quaternion.LookRotation(shootDir, Vector3.up);
                jetObj.SetActive(true);

                ParticleSystem ps = jetObj.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.62f, 0.84f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(4.1f, 5.1f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.065f, 0.115f);
                main.gravityModifier = 0.95f;
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.86f, 0.97f, 1.00f, 0.88f),
                    new Color(0.46f, 0.84f, 0.98f, 0.72f));
                main.maxParticles = 96;

                var emis = ps.emission;
                emis.enabled = true;
                emis.rateOverTime = 52f;

                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.radius = 0.015f;
                shape.angle = 7.5f;

                var colOverLife = ps.colorOverLifetime;
                colOverLife.enabled = true;
                Gradient grad = new Gradient();
                grad.SetKeys(
                    new GradientColorKey[]
                    {
                        new GradientColorKey(new Color(0.92f, 0.98f, 1.00f), 0f),
                        new GradientColorKey(new Color(0.56f, 0.88f, 1.00f), 1f)
                    },
                    new GradientAlphaKey[]
                    {
                        new GradientAlphaKey(0.92f, 0f),
                        new GradientAlphaKey(0.75f, 0.65f),
                        new GradientAlphaKey(0f, 1f)
                    });
                colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

                var sizeOverLife = ps.sizeOverLifetime;
                sizeOverLife.enabled = true;
                AnimationCurve sizeCurve = new AnimationCurve();
                sizeCurve.AddKey(0f, 0.75f);
                sizeCurve.AddKey(0.35f, 1.0f);
                sizeCurve.AddKey(1f, 0.55f);
                sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

                ParticleSystemRenderer psr = jetObj.GetComponent<ParticleSystemRenderer>();
                if (psr != null)
                {
                    psr.renderMode = ParticleSystemRenderMode.Stretch;
                    psr.velocityScale = 0.055f;
                    psr.lengthScale = 1.65f;
                    psr.sharedMaterial = jetMat;
                }

                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                systems.Add(ps);
            }

            // 顶部细腻雾化水雾层
            GameObject mistObj = new GameObject("SmallSprinklerMistHalo");
            mistObj.transform.SetParent(nozzleHeadTransform, false);
            mistObj.transform.localPosition = new Vector3(0f, 1.40f, 0f);
            mistObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            mistObj.SetActive(true);

            ParticleSystem mistPs = mistObj.AddComponent<ParticleSystem>();
            var mMain = mistPs.main;
            mMain.playOnAwake = false;
            mMain.loop = true;
            mMain.simulationSpace = ParticleSystemSimulationSpace.World;
            mMain.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f);
            mMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            mMain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
            mMain.gravityModifier = 0.28f;
            mMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.84f, 0.96f, 1.00f, 0.34f),
                new Color(0.62f, 0.90f, 0.98f, 0.20f));
            mMain.maxParticles = 64;

            var mEmis = mistPs.emission;
            mEmis.enabled = true;
            mEmis.rateOverTime = 24f;

            var mShape = mistPs.shape;
            mShape.enabled = true;
            mShape.shapeType = ParticleSystemShapeType.Cone;
            mShape.radius = 0.16f;
            mShape.angle = 78f;

            var mCol = mistPs.colorOverLifetime;
            mCol.enabled = true;
            Gradient mGrad = new Gradient();
            mGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.88f, 0.97f, 1.00f), 0f),
                    new GradientColorKey(new Color(0.70f, 0.92f, 1.00f), 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.42f, 0.22f),
                    new GradientAlphaKey(0.22f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            mCol.color = new ParticleSystem.MinMaxGradient(mGrad);

            var mSize = mistPs.sizeOverLifetime;
            mSize.enabled = true;
            AnimationCurve mCurve = new AnimationCurve();
            mCurve.AddKey(0f, 0.65f);
            mCurve.AddKey(0.55f, 1.35f);
            mCurve.AddKey(1f, 1.95f);
            mSize.size = new ParticleSystem.MinMaxCurve(1f, mCurve);

            ParticleSystemRenderer mPsr = mistObj.GetComponent<ParticleSystemRenderer>();
            if (mPsr != null)
            {
                mPsr.renderMode = ParticleSystemRenderMode.Billboard;
                mPsr.sharedMaterial = mistMat;
            }

            mistPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            systems.Add(mistPs);

            return systems.ToArray();
        }
    }
}
