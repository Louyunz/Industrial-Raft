using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Decorators
{
    public sealed partial class ClientPrefabVisualDecorator
    {
        private static void DecorateEjectionSeat(GameObject rootObj, List<Item_Base> allItems)
        {
            EjectionSeatNode node = rootObj.GetComponent<EjectionSeatNode>();
            if (node == null)
            {
                return;
            }

            Transform visualRoot = EnsureVisualRoot(rootObj);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.ejection_seat_ao.png",
                "IR_EjectionSeat_AO",
                0.76f);

            Material matWood = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_WoodPlank", new Color(0.45f, 0.30f, 0.18f, 1f), 0.00f, 0.22f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood, 0.88f, 1403, 1.25f),
                aoOverlay);
            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_CastIron", new Color(0.18f, 0.19f, 0.21f, 1f), 0.72f, 0.44f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.48f, 1409, 1.10f),
                aoOverlay);
            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_Steel", new Color(0.38f, 0.40f, 0.43f, 1f), 0.78f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.42f, 1423, 1.18f),
                aoOverlay);
            Material matRust = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_RustScrap", new Color(0.44f, 0.22f, 0.13f, 1f), 0.46f, 0.26f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.72f, 1433, 1.25f),
                aoOverlay);
            Material matConsole = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_Console", new Color(0.16f, 0.18f, 0.17f, 1f), 0.42f, 0.38f,
                    ProceduralAssetFactory.WeatheringStyle.DarkConsole, 0.40f, 1447, 1.20f),
                aoOverlay);
            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_Hazard", new Color(0.76f, 0.54f, 0.14f, 1f), 0.14f, 0.34f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.48f, 1453, 1.40f),
                aoOverlay);
            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_Copper", new Color(0.78f, 0.42f, 0.19f, 1f), 0.86f, 0.58f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.28f, 1471, 1.35f),
                aoOverlay);
            Material matBrass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_Brass", new Color(0.72f, 0.54f, 0.22f, 1f), 0.82f, 0.56f,
                    ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.26f, 1477, 1.35f),
                aoOverlay);
            Material matCeramic = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_Ceramic", new Color(0.82f, 0.78f, 0.70f, 1f), 0.04f, 0.60f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredCeramic, 0.22f, 1483, 1.35f),
                aoOverlay);
            Material matPiston = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Eject_Piston", new Color(0.74f, 0.77f, 0.80f, 1f), 0.90f, 0.74f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 1489, 1.40f),
                aoOverlay);

            // 旧工业金属拨键与发光件（无塑料感）
            Material matBtnRed = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Eject_BtnRed", new Color(0.62f, 0.16f, 0.13f, 1f), 0.36f, 0.36f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.38f, 1493, 1.2f);
            Material matBtnAmber = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Eject_BtnAmber", new Color(0.68f, 0.50f, 0.18f, 1f), 0.72f, 0.46f,
                ProceduralAssetFactory.WeatheringStyle.OxidizedCopper, 0.30f, 1499, 1.2f);
            Material matBtnCyan = ProceduralAssetFactory.CreateWeatheredMaterial(
                "IR_Eject_BtnCyan", new Color(0.26f, 0.40f, 0.45f, 1f), 0.64f, 0.42f,
                ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.34f, 1511, 1.2f);
            Material matStatusLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Eject_StatusLed", new Color(0.20f, 0.90f, 0.45f, 1f), 0.08f, 0.85f, new Color(0.18f, 0.75f, 0.36f, 1f));
            Material matChargeBar = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Eject_ChargeBar", new Color(0.24f, 0.88f, 1.0f, 1f), 0.08f, 0.86f, new Color(0.14f, 0.60f, 0.78f, 1f));
            Material matRailGlow = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Eject_RailGlow", new Color(0.24f, 0.86f, 1.0f, 1f), 0.08f, 0.88f, new Color(0.14f, 0.56f, 0.72f, 1f));
            Material matTermRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Eject_TermRed", new Color(0.86f, 0.18f, 0.16f, 1f), 0.35f, 0.55f, Color.black);
            Material matTermBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Eject_TermBlue", new Color(0.16f, 0.46f, 0.90f, 1f), 0.35f, 0.55f, Color.black);
            Material matSofaFallback = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Eject_SofaFallback", new Color(0.58f, 0.26f, 0.20f, 1f), 0.02f, 0.18f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_WoodPlank"] = matWood;
            matMap["Mat_WoodPlank_Mov"] = matWood;
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_CastIron_Mov"] = matIron;
            matMap["Mat_WeatheredSteel"] = matSteel;
            matMap["Mat_WeatheredSteel_Mov"] = matSteel;
            matMap["Mat_RustScrap"] = matRust;
            matMap["Mat_RustScrap_Mov"] = matRust;
            matMap["Mat_DarkConsole"] = matConsole;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_HazardYellow_Mov"] = matHazard;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_CopperCoil_Mov"] = matCopper;
            matMap["Mat_AgedBrass"] = matBrass;
            matMap["Mat_Ceramic_Mov"] = matCeramic;
            matMap["Mat_PistonSteel_Mov"] = matPiston;
            matMap["Mat_BtnRed"] = matBtnRed;
            matMap["Mat_BtnAmber"] = matBtnAmber;
            matMap["Mat_BtnCyan"] = matBtnCyan;
            matMap["Mat_StatusLed"] = matStatusLed;
            matMap["Mat_ChargeBar"] = matChargeBar;
            matMap["Mat_RailGlow"] = matRailGlow;
            matMap["Mat_RedTerminal"] = matTermRed;
            matMap["Mat_BlueTerminal"] = matTermBlue;
            matMap["Mat_SofaPlaceholder"] = matSofaFallback;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.ejection_seat.obj",
                visualRoot,
                matMap,
                matIron,
                true);

            // 机械枢轴层级：
            // YawPivot (0, 0.42, 0) -> PitchPivot (0, 0.54, 0) [总高 0.96] -> CarriagePivot (0, 0.13, -0.45)
            GameObject yawPivotObj = new GameObject("YawPivot");
            yawPivotObj.transform.SetParent(visualRoot, false);
            yawPivotObj.transform.localPosition = new Vector3(0f, 0.42f, 0f);
            yawPivotObj.transform.localRotation = Quaternion.identity;

            GameObject pitchPivotObj = new GameObject("PitchPivot");
            pitchPivotObj.transform.SetParent(yawPivotObj.transform, false);
            pitchPivotObj.transform.localPosition = new Vector3(0f, 0.54f, 0f);
            pitchPivotObj.transform.localRotation = Quaternion.identity;

            GameObject carriagePivotObj = new GameObject("CarriagePivot");
            carriagePivotObj.transform.SetParent(pitchPivotObj.transform, false);
            carriagePivotObj.transform.localPosition = new Vector3(0f, 0.13f, -0.45f);
            carriagePivotObj.transform.localRotation = Quaternion.identity;

            // 独立挂载 Unity Quad 作为 3D 终端实时 CRT 荧光屏（正面严格朝向 +Z 面向玩家，绝不背面剔除或被外壳遮挡）
            GameObject screenQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screenQuad.name = "Terminal_LiveScreen";
            Collider qCol = screenQuad.GetComponent<Collider>();
            if (qCol != null) UnityEngine.Object.DestroyImmediate(qCol);
            screenQuad.transform.SetParent(visualRoot, false);
            screenQuad.transform.localPosition = new Vector3(1.12f, 1.21f, 0.955f);
            screenQuad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            screenQuad.transform.localScale = new Vector3(0.49f, 0.35f, 1f);
            Renderer screenRend = screenQuad.GetComponent<Renderer>();
            if (screenRend != null)
            {
                Shader unlitShader = Shader.Find("Unlit/Texture");
                Material screenMat = unlitShader != null
                    ? new Material(unlitShader)
                    : ProceduralAssetFactory.CreateSolidMaterial("IR_Eject_LiveScreen", Color.white, 0f, 0.1f, Color.white);
                screenMat.name = "IR_Eject_LiveScreen";
                screenRend.sharedMaterial = screenMat;
                node.screenRenderer = screenRend;
            }

            // 玩家乘坐锚点（位于沙发坐垫正上方，朝向 +Z 顺轨道发射方向）
            GameObject seatAnchorObj = new GameObject("SeatPlayerAnchor");
            seatAnchorObj.transform.SetParent(carriagePivotObj.transform, false);
            seatAnchorObj.transform.localPosition = new Vector3(0f, 0.42f, 0.14f);
            seatAnchorObj.transform.localRotation = Quaternion.identity;

            // 下座安全落点（终端正前方甲板）
            GameObject disembarkObj = new GameObject("DisembarkPoint");
            disembarkObj.transform.SetParent(visualRoot, false);
            disembarkObj.transform.localPosition = new Vector3(1.12f, 0.15f, 1.55f);
            disembarkObj.transform.localRotation = Quaternion.identity;

            Renderer[] chargeBars = new Renderer[4];
            Renderer[] railGlows = new Renderer[8];
            Renderer placeholderSofa = null;

            foreach (KeyValuePair<string, Renderer> kv in parts)
            {
                string pname = kv.Key;
                Renderer rend = kv.Value;
                if (rend == null) continue;

                if (pname.StartsWith("Yaw_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(yawPivotObj.transform, true);
                    if (pname.StartsWith("Yaw_ChargeBar_", StringComparison.OrdinalIgnoreCase))
                    {
                        int idx;
                        if (int.TryParse(pname.Substring("Yaw_ChargeBar_".Length), out idx) && idx >= 0 && idx < chargeBars.Length)
                        {
                            chargeBars[idx] = rend;
                        }
                    }
                }
                else if (pname.StartsWith("Rail_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(pitchPivotObj.transform, true);
                    if (pname.StartsWith("Rail_EmGlow_", StringComparison.OrdinalIgnoreCase))
                    {
                        int idx;
                        if (int.TryParse(pname.Substring("Rail_EmGlow_".Length), out idx) && idx >= 0 && idx < railGlows.Length)
                        {
                            railGlows[idx] = rend;
                        }
                    }
                }
                else if (pname.StartsWith("Carriage_", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(carriagePivotObj.transform, true);
                }
                else if (string.Equals(pname, "Placeholder_Sofa", StringComparison.OrdinalIgnoreCase))
                {
                    rend.transform.SetParent(carriagePivotObj.transform, true);
                    placeholderSofa = rend;
                }
                else if (string.Equals(pname, "Terminal_Screen", StringComparison.OrdinalIgnoreCase))
                {
                    node.screenRenderer = rend;
                }
                else if (string.Equals(pname, "Terminal_StatusLed", StringComparison.OrdinalIgnoreCase))
                {
                    node.statusLedRenderer = rend;
                }
            }

            // 克隆原版单人沙发 (Placeable_Sofa) 视觉网格到弹射滑车上，替换占位轮廓
            bool mountedVanillaSofa = TryMountVanillaSofaVisual(carriagePivotObj.transform, allItems);
            if (mountedVanillaSofa && placeholderSofa != null)
            {
                placeholderSofa.gameObject.SetActive(false);
            }

            node.yawPivot = yawPivotObj.transform;
            node.pitchPivot = pitchPivotObj.transform;
            node.carriagePivot = carriagePivotObj.transform;
            node.seatAnchor = seatAnchorObj.transform;
            node.disembarkPoint = disembarkObj.transform;
            node.chargeBarRenderers = chargeBars;
            node.railGlowRenderers = railGlows;
        }

        /// <summary>
        /// 从原版 Placeable_Sofa 物品预制体中安全克隆纯视觉网格（剥离全部脚本、碰撞体、音效与灯光），
        /// 自动归一化落底并居中安装到弹射滑车平台上。
        /// </summary>
        private static bool TryMountVanillaSofaVisual(Transform carriageParent, List<Item_Base> allItems)
        {
            if (carriageParent == null || allItems == null)
            {
                return false;
            }

            Item_Base sofaItem = ItemRegistryCompat.FindVanillaItem(allItems, "Placeable_Sofa");
            if (sofaItem == null)
            {
                sofaItem = ItemRegistryCompat.FindVanillaItem(allItems, "Placeable_Chair_Basic");
            }
            if (sofaItem == null || sofaItem.settings_buildable == null || !sofaItem.settings_buildable.HasBuildablePrefabs)
            {
                return false;
            }

            Block sofaPrefab = sofaItem.settings_buildable.GetBlockPrefab(0);
            if (sofaPrefab == null)
            {
                return false;
            }

            GameObject mountRoot = new GameObject("VanillaSofaMount");
            mountRoot.transform.SetParent(carriageParent, false);
            mountRoot.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            mountRoot.transform.localRotation = Quaternion.identity;

            GameObject clone = UnityEngine.Object.Instantiate(sofaPrefab.gameObject, mountRoot.transform, false);
            clone.name = "VanillaSofaVisual";
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale = Vector3.one;

            // 彻底剥离交互、物理、脚本与音效，只保留纯渲染网格
            MonoBehaviour[] scripts = clone.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < scripts.Length; i++)
            {
                if (scripts[i] != null) UnityEngine.Object.DestroyImmediate(scripts[i]);
            }
            Collider[] cols = clone.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) UnityEngine.Object.DestroyImmediate(cols[i]);
            }
            AudioSource[] audios = clone.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < audios.Length; i++)
            {
                if (audios[i] != null) UnityEngine.Object.DestroyImmediate(audios[i]);
            }
            Light[] lights = clone.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null) UnityEngine.Object.DestroyImmediate(lights[i]);
            }

            MeshRenderer[] renderers = clone.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                UnityEngine.Object.DestroyImmediate(mountRoot);
                return false;
            }

            // 计算渲染包围盒，将原版沙发居中并落底至滑车顶面，缩放到适配 0.90m 滑车平台
            Bounds combined = new Bounds();
            bool hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null || !mr.enabled) continue;
                mr.gameObject.layer = 0;
                if (!hasBounds)
                {
                    combined = mr.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(mr.bounds);
                }
            }

            if (hasBounds)
            {
                float maxHoriz = Mathf.Max(combined.size.x, combined.size.z);
                float scale = 1.0f;
                if (maxHoriz > 0.92f)
                {
                    scale = 0.86f / maxHoriz;
                }
                clone.transform.localScale = Vector3.one * scale;

                // 重新计算居中落底偏移（转回 mountRoot 本地空间）
                Vector3 localCenter = mountRoot.transform.InverseTransformPoint(combined.center);
                Vector3 localMin = mountRoot.transform.InverseTransformPoint(combined.min);
                clone.transform.localPosition = new Vector3(-localCenter.x * scale, -localMin.y * scale, -localCenter.z * scale);
            }

            return true;
        }
    }
}
