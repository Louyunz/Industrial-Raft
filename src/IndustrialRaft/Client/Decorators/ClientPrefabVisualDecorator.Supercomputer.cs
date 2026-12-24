using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Fluids;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private const string SupercomputerObjResource = "IndustrialRaft.Assets.supercomputer.obj";
        private const string SupercomputerAoResource = "IndustrialRaft.Assets.supercomputer_ao.png";

        private static void DecorateSupercomputer(GameObject rootObj)
        {
            SupercomputerNode node = rootObj.GetComponent<SupercomputerNode>();
            if (node == null)
            {
                return;
            }

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            // 若外部/内嵌已提供 Blender 建模资产 supercomputer.obj，则自动加载高模并按约定名称绑定屏显与指示灯；
            // 否则构建干净可读的 2×2 工业主控机柜占位视觉，确保模型交付前即可完整进游戏测试全部功能。
            if (AssetResourceLoader.Exists(SupercomputerObjResource))
            {
                DecorateSupercomputerFromObj(visualRoot, node);
            }
            else
            {
                DecorateSupercomputerPlaceholder(visualRoot, node);
            }
        }

        private static void DecorateSupercomputerFromObj(Transform visualRoot, SupercomputerNode node)
        {
            Texture2D aoOverlay = AssetResourceLoader.Exists(SupercomputerAoResource)
                ? ProceduralAssetFactory.LoadBakedAoDetailTexture(SupercomputerAoResource, "IR_Supercomputer_AO", 0.76f)
                : null;

            Material matIron = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SupComp_CastIron", new Color(0.16f, 0.19f, 0.22f, 1f), 0.74f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.40f, 1801, 1.15f),
                aoOverlay);
            Material matHull = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SupComp_Hull", new Color(0.18f, 0.24f, 0.30f, 1f), 0.32f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.28f, 1811, 1.18f),
                aoOverlay);
            Material matCeramic = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SupComp_Ceramic", new Color(0.76f, 0.78f, 0.78f, 1f), 0.08f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.18f, 1823, 1.20f),
                aoOverlay);
            Material matSteel = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SupComp_Steel", new Color(0.64f, 0.68f, 0.72f, 1f), 0.86f, 0.68f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.18f, 1831, 1.25f),
                aoOverlay);
            Material matCopper = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SupComp_Copper", new Color(0.78f, 0.44f, 0.20f, 1f), 0.86f, 0.62f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.24f, 1847, 1.28f),
                aoOverlay);
            Material matPipeBlue = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SupComp_PipeBlue", new Color(0.16f, 0.44f, 0.72f, 1f), 0.36f, 0.52f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.26f, 1861, 1.20f),
                aoOverlay);
            Material matHazard = WrapOptionalAo(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SupComp_Hazard", new Color(0.84f, 0.62f, 0.14f, 1f), 0.14f, 0.42f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.32f, 1867, 1.35f),
                aoOverlay);

            Material matMainScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_MainScreen", new Color(0.04f, 0.08f, 0.11f, 1f), 0.04f, 0.30f, Color.black);
            Material matDetailScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_DetailScreen", new Color(0.04f, 0.08f, 0.11f, 1f), 0.04f, 0.30f, Color.black);
            Material matLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_StatusLed", new Color(0.18f, 0.94f, 0.56f, 1f), 0.08f, 0.85f, new Color(0.12f, 0.72f, 0.40f, 1f));
            Material matComputeLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_ComputeLed", new Color(0.18f, 0.86f, 1f, 1f), 0.08f, 0.85f, new Color(0.12f, 0.68f, 0.86f, 1f));
            Material matCoolant = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_Coolant", new Color(0.16f, 0.72f, 0.94f, 1f), 0.05f, 0.85f, new Color(0.08f, 0.42f, 0.62f, 1f));
            Material matGlass = CreateTranslucentGlassMaterial("IR_SupComp_Glass", new Color(0.70f, 0.90f, 0.96f, 0.24f));

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_Hull"] = matHull;
            matMap["Mat_LabCeramic"] = matCeramic;
            matMap["Mat_SteelBright"] = matSteel;
            matMap["Mat_Copper"] = matCopper;
            matMap["Mat_PipeBlue"] = matPipeBlue;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_MainScreen"] = matMainScreen;
            matMap["Mat_DetailScreen"] = matDetailScreen;
            matMap["Mat_StatusLed"] = matLed;
            matMap["Mat_ComputeLed"] = matComputeLed;
            matMap["Mat_CoolantLiquid"] = matCoolant;
            matMap["Mat_Glass"] = matGlass;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                SupercomputerObjResource,
                visualRoot,
                matMap,
                matIron,
                aoOverlay != null);

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string pname = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (string.Equals(pname, "Screen_Main", StringComparison.OrdinalIgnoreCase))
                {
                    node.mainScreenRenderer = rend;
                }
                else if (string.Equals(pname, "Screen_Detail", StringComparison.OrdinalIgnoreCase))
                {
                    node.detailScreenRenderer = rend;
                }
                else if (string.Equals(pname, "Status_Led", StringComparison.OrdinalIgnoreCase))
                {
                    node.statusLedRenderer = rend;
                }
                else if (string.Equals(pname, "Compute_Led", StringComparison.OrdinalIgnoreCase))
                {
                    node.computeLedRenderer = rend;
                }
                else if (string.Equals(pname, "Coolant_Level", StringComparison.OrdinalIgnoreCase))
                {
                    RebaseMeshToBottomCenter(rend);
                    node.waterLevelTransform = rend.transform;
                }
            }

            // 兜底：若 OBJ 尚未包含屏幕平面，自动补齐标准坐标屏幕 Quad 确保科技树可见可点
            if (node.mainScreenRenderer == null)
            {
                node.mainScreenRenderer = CreateScreenQuad(
                    visualRoot, "Screen_Main_Fallback",
                    new Vector3(0.28f, 1.56f, 0.65f), new Vector2(1.28f, 0.80f), matMainScreen);
            }
            if (node.detailScreenRenderer == null)
            {
                node.detailScreenRenderer = CreateScreenQuad(
                    visualRoot, "Screen_Detail_Fallback",
                    new Vector3(-0.76f, 1.56f, 0.65f), new Vector2(0.64f, 0.80f), matDetailScreen);
            }
        }

        private static void DecorateSupercomputerPlaceholder(Transform visualRoot, SupercomputerNode node)
        {
            Material matBody = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_PlaceholderBody", new Color(0.18f, 0.22f, 0.26f, 1f), 0.55f, 0.45f, Color.black);
            Material matTrim = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_PlaceholderTrim", new Color(0.32f, 0.36f, 0.42f, 1f), 0.70f, 0.55f, Color.black);
            Material matDesk = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_PlaceholderDesk", new Color(0.24f, 0.28f, 0.32f, 1f), 0.45f, 0.42f, Color.black);
            Material matPipeBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_PlaceholderPipe", new Color(0.14f, 0.46f, 0.78f, 1f), 0.35f, 0.55f, Color.black);
            Material matConveyorFrame = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_PlaceholderConv", new Color(0.76f, 0.58f, 0.16f, 1f), 0.30f, 0.45f, Color.black);
            Material matBtnPower = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_BtnPower", new Color(0.78f, 0.20f, 0.18f, 1f), 0.25f, 0.45f, Color.black);
            Material matBtnNav = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_BtnNav", new Color(0.20f, 0.54f, 0.72f, 1f), 0.25f, 0.45f, Color.black);
            Material matBtnStart = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_BtnStart", new Color(0.18f, 0.68f, 0.34f, 1f), 0.25f, 0.45f, Color.black);
            Material matChipBay = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_ChipBay", new Color(0.16f, 0.44f, 0.32f, 1f), 0.35f, 0.50f, Color.black);
            Material matMainScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_MainScreen", new Color(0.04f, 0.08f, 0.11f, 1f), 0.04f, 0.30f, Color.black);
            Material matDetailScreen = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_DetailScreen", new Color(0.04f, 0.08f, 0.11f, 1f), 0.04f, 0.30f, Color.black);
            Material matStatusLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_StatusLed", new Color(0.18f, 0.94f, 0.56f, 1f), 0.08f, 0.85f, new Color(0.12f, 0.72f, 0.40f, 1f));
            Material matComputeLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_ComputeLed", new Color(0.18f, 0.86f, 1f, 1f), 0.08f, 0.85f, new Color(0.12f, 0.68f, 0.86f, 1f));
            Material matCoolant = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_SupComp_Coolant", new Color(0.16f, 0.72f, 0.94f, 1f), 0.05f, 0.85f, new Color(0.08f, 0.42f, 0.62f, 1f));

            // 1. 底座与机柜主机架（2×2 占位）
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Mainframe_Base",
                new Vector3(0f, 0.10f, -0.10f), new Vector3(2.56f, 0.20f, 2.28f), matTrim);
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Mainframe_Rack",
                new Vector3(0f, 1.18f, -0.32f), new Vector3(2.44f, 2.02f, 1.80f), matBody);
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Console_Desk",
                new Vector3(0f, 0.56f, 0.78f), new Vector3(2.38f, 0.72f, 0.54f), matDesk);

            // 2. 双联屏外框与可渲染屏幕面（+Z 朝向玩家）
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Screen_Bezel",
                new Vector3(-0.08f, 1.56f, 0.60f), new Vector3(2.16f, 0.92f, 0.08f), matTrim);
            node.mainScreenRenderer = CreateScreenQuad(
                visualRoot, "Screen_Main",
                new Vector3(0.28f, 1.56f, 0.65f), new Vector2(1.28f, 0.80f), matMainScreen);
            node.detailScreenRenderer = CreateScreenQuad(
                visualRoot, "Screen_Detail",
                new Vector3(-0.76f, 1.56f, 0.65f), new Vector2(0.64f, 0.80f), matDetailScreen);

            // 3. 实体控制按钮与电路板料仓
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Btn_PowerToggle",
                new Vector3(0.92f, 0.96f, 0.96f), new Vector3(0.14f, 0.08f, 0.14f), matBtnPower);
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Btn_PanUp",
                new Vector3(0.48f, 0.96f, 0.78f), new Vector3(0.10f, 0.06f, 0.09f), matBtnNav);
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Btn_PanDown",
                new Vector3(0.48f, 0.96f, 1.02f), new Vector3(0.10f, 0.06f, 0.09f), matBtnNav);
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Btn_PanLeft",
                new Vector3(0.62f, 0.96f, 0.90f), new Vector3(0.10f, 0.06f, 0.09f), matBtnNav);
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Btn_PanRight",
                new Vector3(0.34f, 0.96f, 0.90f), new Vector3(0.10f, 0.06f, 0.09f), matBtnNav);
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Btn_StartCancel",
                new Vector3(-0.02f, 0.96f, 0.96f), new Vector3(0.24f, 0.09f, 0.16f), matBtnStart);
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Chip_FeederBay",
                new Vector3(-0.68f, 0.98f, 0.90f), new Vector3(0.48f, 0.16f, 0.28f), matChipBay);

            // 4. 状态指示灯与液冷视窗液位柱
            node.statusLedRenderer = CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Status_Led",
                new Vector3(1.06f, 1.92f, 0.63f), new Vector3(0.08f, 0.08f, 0.04f), matStatusLed);
            node.computeLedRenderer = CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "Compute_Led",
                new Vector3(1.06f, 1.78f, 0.63f), new Vector3(0.08f, 0.08f, 0.04f), matComputeLed);
            Renderer coolantRend = CreatePrimitivePart(visualRoot, PrimitiveType.Cylinder, "Coolant_Level",
                new Vector3(1.12f, 1.24f, 0.42f), new Vector3(0.14f, 0.42f, 0.14f), matCoolant);
            node.waterLevelTransform = coolantRend.transform;

            // 5. 左侧 -X 标准传送带接口框（中心 Y = 0.65m，内宽 0.64m，外宽 0.76m）
            CreatePrimitivePart(visualRoot, PrimitiveType.Cube, "AutoPort_Frame",
                new Vector3(-1.28f, IndustrialItemVisuals.StandardConveyorSurfaceY + 0.20f, 0f),
                new Vector3(0.14f, 0.56f, IndustrialItemVisuals.StandardConveyorOuterWidth), matConveyorFrame);

            // 6. 后置 -Z 标准蓝色水管法兰（(+0.75, 0.14, -1.36)）
            GameObject pipeFlange = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pipeFlange.name = "WaterInlet_Flange";
            pipeFlange.transform.SetParent(visualRoot, false);
            pipeFlange.transform.localPosition = new Vector3(
                WaterInletGeometry.SupercomputerInletAnchorX,
                WaterInletGeometry.SupercomputerInletFlangeY,
                -1.36f);
            pipeFlange.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            pipeFlange.transform.localScale = new Vector3(0.24f, 0.16f, 0.24f);
            UnityEngine.Object.DestroyImmediate(pipeFlange.GetComponent<Collider>());
            pipeFlange.GetComponent<Renderer>().sharedMaterial = matPipeBlue;
        }

        private static void RebaseMeshToBottomCenter(Renderer rend)
        {
            if (rend == null) return;
            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            Mesh src = mf.sharedMesh;
            Bounds bounds = src.bounds;
            Vector3 pivot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            Vector3[] verts = src.vertices;
            if (verts == null || verts.Length == 0) return;

            Mesh rebased = UnityEngine.Object.Instantiate(src);
            rebased.name = src.name + "_BottomPivot";
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] -= pivot;
            }
            rebased.vertices = verts;
            rebased.RecalculateBounds();
            mf.sharedMesh = rebased;
            rend.transform.localPosition += pivot;
        }

        private static Material WrapOptionalAo(Material mat, Texture2D aoOverlay)
        {
            if (aoOverlay == null)
            {
                return mat;
            }
            return ProceduralAssetFactory.ApplyBakedAoOverlay(mat, aoOverlay);
        }

        private static Renderer CreatePrimitivePart(
            Transform parent,
            PrimitiveType type,
            string name,
            Vector3 localPos,
            Vector3 localScale,
            Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.DestroyImmediate(col);
            }
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = mat;
            }
            return rend;
        }

        private static Renderer CreateScreenQuad(
            Transform parent,
            string name,
            Vector3 localPos,
            Vector2 size,
            Material mat)
        {
            // Unity 内置 Quad 正面法线朝 -Z，旋转 Y=180° 使正面法线朝 +Z（面向站在前方的玩家）
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.DestroyImmediate(col);
            }
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = mat;
            }
            return rend;
        }
    }
}
