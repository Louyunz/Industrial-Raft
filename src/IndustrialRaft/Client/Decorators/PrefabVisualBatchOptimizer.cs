using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace IndustrialRaft.Client.Decorators
{
    /// <summary>
    /// Universal post-decoration optimizer applied to every custom building prefab once at startup:
    /// 1. Merges static leaf sibling MeshRenderers sharing the same (parent, sharedMaterial) into single
    ///    combined meshes (dramatically reducing Draw Calls and shadow-caster submissions across all 40+ buildings);
    /// 2. Protects all transforms referenced by MonoBehaviour fields, CtrlPivot_*/InstPivot_* subtrees,
    ///    known runtime Find() targets, inactive objects, parents with children, and objects with extra components;
    /// 3. Disables ShadowCastingMode on transparent/glow/UI/LED/decal/keycap and tiny detail renderers.
    /// </summary>
    public static class PrefabVisualBatchOptimizer
    {
        public static int TotalBuildingsOptimized;
        public static int TotalBeforeRenderers;
        public static int TotalAfterRenderers;
        public static int TotalMergedGroups;
        public static int TotalShadowCulled;

        private static readonly string[] ProtectedExactNames = new string[]
        {
            "VisualRoot",
            "DynamicArms",
            "RiserGlow",
            "DriveStatusLcd",
            "BusCoreGlow",
            "BusStatusLed",
            "TerminalStatusLcd",
            "TerminalStatusLed",
            "WirelessApCoreGlow",
            "WirelessApBeaconLed",
            "GantryHead",
            "GantryHeadPivot",
            "AssemblyArm",
            "AssemblyArmPivot",
            "ToolSpindlePivot",
            "DriveFlywheelPivot",
            "ProgressBar",
            "ProgressBarPivot",
            "Assm_RecipeScreen",
            "RecipeScreenQuad",
            "Assm_StatusLed",
            "StatusLed",
            "Assm_WorkTipGlow",
            "WorkSparkLight",
            "TurretYawPivot",
            "BarrelPitchPivot",
            "MuzzlePoint",
            "LeftHingePivot",
            "RightHingePivot",
            "YawPivot",
            "PitchPivot",
            "CarriagePivot",
            "SeatPlayerAnchor",
            "DisembarkPoint",
            "Terminal_LiveScreen",
            "Farm_StatusLed",
            "Farm_ChannelLed",
            "ChannelLed",
            "Farm_FilterLed",
            "FilterLed",
            "Farm_ChargingPad",
            "FarmAntennaDishPivot",
            "FarmVentFanPivot",
            "FenceEmitterRingPivot",
            "FenceCrystalPivot",
            "Fence_BeaconCrystal",
            "BeaconCrystal",
            "Fence_BeaconRing",
            "BeaconRing",
            "GeneEditor_LiveScreen",
            "SweepArmPivot",
            "GrabberHead",
            "WinchDrumPivot",
            "ClawLeftPivot",
            "ClawRightPivot",
            "NetExt_StatusLed",
            "NetExt_FilterLed",
            "Deep_ScreenQuad",
            "Shallow_ScreenQuad",
            "ScreenQuad",
            "Deep_StatusLed",
            "Shallow_StatusLed",
            "DrillStringPivot",
            "UpperDrillColumnPivot",
            "TravelingBlockPivot",
            "RotaryTablePivot",
            "CrownSheavePivot",
            "CoolantFanPivot",
            "Deep_CoolantWaterLevel",
            "CoolantWaterLevel",
            "SonarHeadPivot",
            "HarvestBoomPivot",
            "SeparatorDrumPivot",
            "PumpFlywheelPivot",
            "SuctionImpellerPivot"
        };

        private static readonly string[] ProtectedPrefixes = new string[]
        {
            "BayCartridge_",
            "BayLed_",
            "OutRollerPivot_",
            "CtrlPivot_",
            "InstPivot_"
        };

        private static readonly string[] NoShadowTokens = new string[]
        {
            "Led",
            "Glow",
            "Screen",
            "Lcd",
            "Decal",
            "Keycap",
            "TermRed",
            "TermBlue",
            "ChargeBar",
            "ChargeSeg",
            "Beacon",
            "Glass",
            "WaterLiquid",
            "WaterSight",
            "Meniscus",
            "Indicator",
            "Spark",
            "Laser",
            "Hologram",
            "FilterBadge",
            "Preview"
        };

        private static readonly HashSet<string> ProtectedExactSet = BuildExactSet();
        private static readonly Dictionary<Type, FieldInfo[]> ReflectedFieldsCache = new Dictionary<Type, FieldInfo[]>();

        private struct BatchKey : IEquatable<BatchKey>
        {
            public readonly Transform Parent;
            public readonly Material Material;
            public readonly int Layer;

            public BatchKey(Transform parent, Material material, int layer)
            {
                Parent = parent;
                Material = material;
                Layer = layer;
            }

            public bool Equals(BatchKey other)
            {
                return Layer == other.Layer
                    && ReferenceEquals(Parent, other.Parent)
                    && ReferenceEquals(Material, other.Material);
            }

            public override bool Equals(object obj)
            {
                return obj is BatchKey && Equals((BatchKey)obj);
            }

            public override int GetHashCode()
            {
                int h1 = Parent != null ? Parent.GetInstanceID() : 0;
                int h2 = Material != null ? Material.GetInstanceID() : 0;
                return (((h1 * 397) ^ h2) * 397) ^ Layer;
            }
        }

        private sealed class MergeMember
        {
            public GameObject Go;
            public Transform Tf;
            public Mesh Mesh;
            public int Layer;
        }

        private static HashSet<string> BuildExactSet()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ProtectedExactNames.Length; i++)
            {
                set.Add(ProtectedExactNames[i]);
            }
            return set;
        }

        public static void ResetStats()
        {
            TotalBuildingsOptimized = 0;
            TotalBeforeRenderers = 0;
            TotalAfterRenderers = 0;
            TotalMergedGroups = 0;
            TotalShadowCulled = 0;
        }

        public static string FormatStartupSummary()
        {
            return string.Format(
                "PrefabBatch: {0} buildings, renderers {1} -> {2} (mergedGroups={3}, shadowCulled={4})",
                TotalBuildingsOptimized,
                TotalBeforeRenderers,
                TotalAfterRenderers,
                TotalMergedGroups,
                TotalShadowCulled);
        }

        public static void OptimizeBuildingPrefab(GameObject prefabRoot)
        {
            if (prefabRoot == null)
            {
                return;
            }

            MeshRenderer[] initialRenderers = prefabRoot.GetComponentsInChildren<MeshRenderer>(true);
            if (initialRenderers == null || initialRenderers.Length == 0)
            {
                return;
            }

            TotalBuildingsOptimized++;
            TotalBeforeRenderers += initialRenderers.Length;

            try
            {
                HashSet<Transform> protectedTransforms = CollectProtectedTransforms(prefabRoot);
                MergeStaticLeafSiblings(initialRenderers, protectedTransforms);

                MeshRenderer[] finalRenderers = prefabRoot.GetComponentsInChildren<MeshRenderer>(true);
                TotalAfterRenderers += finalRenderers != null ? finalRenderers.Length : 0;
                ApplySmartShadowCulling(prefabRoot.transform, finalRenderers);
            }
            catch (Exception ex)
            {
                ModLog.Warning("[IndustrialRaft] PrefabVisualBatchOptimizer failed on '" + prefabRoot.name + "': " + ex.Message);
                MeshRenderer[] fallback = prefabRoot.GetComponentsInChildren<MeshRenderer>(true);
                TotalAfterRenderers += fallback != null ? fallback.Length : 0;
            }
        }

        private static HashSet<Transform> CollectProtectedTransforms(GameObject prefabRoot)
        {
            HashSet<Transform> protectedSet = new HashSet<Transform>();
            Transform rootTf = prefabRoot.transform;
            protectedSet.Add(rootTf);

            // 1. Protect any Transform referenced by any MonoBehaviour field on the prefab
            MonoBehaviour[] behaviours = prefabRoot.GetComponentsInChildren<MonoBehaviour>(true);
            if (behaviours != null)
            {
                for (int i = 0; i < behaviours.Length; i++)
                {
                    MonoBehaviour mb = behaviours[i];
                    if (mb == null || mb is Block || mb is OccupyingComponent)
                    {
                        continue;
                    }

                    FieldInfo[] fields = GetCachedInstanceFields(mb.GetType());
                    for (int f = 0; f < fields.Length; f++)
                    {
                        object val;
                        try
                        {
                            val = fields[f].GetValue(mb);
                        }
                        catch
                        {
                            continue;
                        }
                        ProtectObjectGraphValue(val, protectedSet, 0, null);
                    }
                }
            }

            // 2. Protect CtrlPivot_*/InstPivot_* subtrees, known Find() names, inactive nodes, parents, extra components
            Transform[] allTransforms = prefabRoot.GetComponentsInChildren<Transform>(true);
            if (allTransforms != null)
            {
                for (int i = 0; i < allTransforms.Length; i++)
                {
                    Transform tf = allTransforms[i];
                    if (tf == null)
                    {
                        continue;
                    }

                    if (tf.childCount > 0 || !tf.gameObject.activeSelf || IsProtectedName(tf.name) || HasProtectedAncestor(tf, rootTf))
                    {
                        protectedSet.Add(tf);
                        continue;
                    }

                    Component[] comps = tf.GetComponents<Component>();
                    if (comps != null && comps.Length > 3)
                    {
                        protectedSet.Add(tf);
                        continue;
                    }
                    if (comps != null)
                    {
                        for (int c = 0; c < comps.Length; c++)
                        {
                            Component comp = comps[c];
                            if (comp != null && !(comp is Transform) && !(comp is MeshFilter) && !(comp is MeshRenderer))
                            {
                                protectedSet.Add(tf);
                                break;
                            }
                        }
                    }
                }
            }

            return protectedSet;
        }

        private static FieldInfo[] GetCachedInstanceFields(Type type)
        {
            FieldInfo[] cached;
            if (ReflectedFieldsCache.TryGetValue(type, out cached))
            {
                return cached;
            }

            List<FieldInfo> collected = new List<FieldInfo>();
            Type cur = type;
            while (cur != null && cur != typeof(MonoBehaviour) && cur != typeof(Component) && cur != typeof(UnityEngine.Object) && cur != typeof(object))
            {
                FieldInfo[] declared = cur.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int i = 0; i < declared.Length; i++)
                {
                    FieldInfo fi = declared[i];
                    if (fi.IsLiteral || fi.IsInitOnly && fi.FieldType.IsValueType)
                    {
                        continue;
                    }
                    Type ft = fi.FieldType;
                    if (ft.IsPrimitive || ft == typeof(string) || ft.IsEnum)
                    {
                        continue;
                    }
                    collected.Add(fi);
                }
                cur = cur.BaseType;
            }

            FieldInfo[] result = collected.ToArray();
            ReflectedFieldsCache[type] = result;
            return result;
        }

        private static void ProtectObjectGraphValue(object val, HashSet<Transform> protectedSet, int depth, HashSet<object> visited)
        {
            if (val == null || depth > 3)
            {
                return;
            }

            Component comp = val as Component;
            if (comp != null)
            {
                if (comp)
                {
                    protectedSet.Add(comp.transform);
                }
                return;
            }

            GameObject go = val as GameObject;
            if (go != null)
            {
                if (go)
                {
                    protectedSet.Add(go.transform);
                }
                return;
            }

            if (val is UnityEngine.Object || val is string)
            {
                return;
            }

            Type t = val.GetType();
            if (t.IsPrimitive || t.IsEnum)
            {
                return;
            }

            if (!t.IsValueType)
            {
                if (visited == null)
                {
                    visited = new HashSet<object>();
                }
                if (!visited.Add(val))
                {
                    return;
                }
            }

            Array arr = val as Array;
            if (arr != null)
            {
                Type elem = t.GetElementType();
                if (elem != null && !elem.IsPrimitive && elem != typeof(string) && !elem.IsEnum)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        ProtectObjectGraphValue(arr.GetValue(i), protectedSet, depth + 1, visited);
                    }
                }
                return;
            }

            IList list = val as IList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    ProtectObjectGraphValue(list[i], protectedSet, depth + 1, visited);
                }
                return;
            }

            // Recurse into custom helper structs/classes (e.g. ControlRig, InstrumentRig)
            if (t.Namespace != null && t.Namespace.StartsWith("IndustrialRaft", StringComparison.Ordinal))
            {
                FieldInfo[] fields = GetCachedInstanceFields(t);
                for (int i = 0; i < fields.Length; i++)
                {
                    object childVal;
                    try
                    {
                        childVal = fields[i].GetValue(val);
                    }
                    catch
                    {
                        continue;
                    }
                    ProtectObjectGraphValue(childVal, protectedSet, depth + 1, visited);
                }
            }
        }

        private static bool IsProtectedName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            if (ProtectedExactSet.Contains(name))
            {
                return true;
            }
            for (int i = 0; i < ProtectedPrefixes.Length; i++)
            {
                if (name.StartsWith(ProtectedPrefixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasProtectedAncestor(Transform tf, Transform rootTf)
        {
            Transform cur = tf.parent;
            while (cur != null && cur != rootTf)
            {
                string n = cur.name;
                if (!string.IsNullOrEmpty(n)
                    && (n.StartsWith("CtrlPivot_", StringComparison.OrdinalIgnoreCase)
                        || n.StartsWith("InstPivot_", StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
                cur = cur.parent;
            }
            return false;
        }

        private static void MergeStaticLeafSiblings(MeshRenderer[] renderers, HashSet<Transform> protectedTransforms)
        {
            Dictionary<BatchKey, List<MergeMember>> groups = new Dictionary<BatchKey, List<MergeMember>>();

            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null)
                {
                    continue;
                }
                Transform tf = mr.transform;
                if (protectedTransforms.Contains(tf) || tf.parent == null)
                {
                    continue;
                }
                Material mat = mr.sharedMaterial;
                if (mat == null)
                {
                    continue;
                }
                MeshFilter mf = tf.GetComponent<MeshFilter>();
                if (mf == null)
                {
                    continue;
                }
                Mesh mesh = mf.sharedMesh;
                if (mesh == null || !mesh.isReadable || mesh.vertexCount <= 0 || mesh.subMeshCount != 1)
                {
                    continue;
                }

                BatchKey key = new BatchKey(tf.parent, mat, tf.gameObject.layer);
                List<MergeMember> list;
                if (!groups.TryGetValue(key, out list))
                {
                    list = new List<MergeMember>(4);
                    groups[key] = list;
                }
                MergeMember m = new MergeMember();
                m.Go = tf.gameObject;
                m.Tf = tf;
                m.Mesh = mesh;
                m.Layer = tf.gameObject.layer;
                list.Add(m);
            }

            foreach (KeyValuePair<BatchKey, List<MergeMember>> kv in groups)
            {
                List<MergeMember> members = kv.Value;
                if (members.Count < 2)
                {
                    continue;
                }

                Mesh combined = BuildCombinedMesh(kv.Key.Material.name, members);
                if (combined == null)
                {
                    continue;
                }

                string safeMatName = SanitizeName(kv.Key.Material.name);
                GameObject batchObj = new GameObject("IR_Batch_" + safeMatName);
                batchObj.layer = members[0].Layer;
                batchObj.transform.SetParent(kv.Key.Parent, false);
                batchObj.transform.localPosition = Vector3.zero;
                batchObj.transform.localRotation = Quaternion.identity;
                batchObj.transform.localScale = Vector3.one;

                MeshFilter bmf = batchObj.AddComponent<MeshFilter>();
                bmf.sharedMesh = combined;

                MeshRenderer bmr = batchObj.AddComponent<MeshRenderer>();
                bmr.sharedMaterial = kv.Key.Material;

                for (int i = 0; i < members.Count; i++)
                {
                    UnityEngine.Object.DestroyImmediate(members[i].Go);
                }

                TotalMergedGroups++;
            }
        }

        private static Mesh BuildCombinedMesh(string matName, List<MergeMember> members)
        {
            int totalVerts = 0;
            int totalTris = 0;
            bool anyNormals = false;
            bool anyUv0 = false;
            bool anyUv2 = false;
            bool anyTangents = false;
            bool allHaveTangents = true;

            for (int i = 0; i < members.Count; i++)
            {
                Mesh m = members[i].Mesh;
                totalVerts += m.vertexCount;
                int[] tris = m.triangles;
                if (tris == null || tris.Length == 0)
                {
                    return null;
                }
                totalTris += tris.Length;
                if (m.normals != null && m.normals.Length == m.vertexCount) anyNormals = true;
                if (m.uv != null && m.uv.Length == m.vertexCount) anyUv0 = true;
                if (m.uv2 != null && m.uv2.Length == m.vertexCount) anyUv2 = true;
                if (m.tangents != null && m.tangents.Length == m.vertexCount) anyTangents = true;
                else allHaveTangents = false;
            }

            if (totalVerts <= 0 || totalTris <= 0)
            {
                return null;
            }

            Vector3[] outVerts = new Vector3[totalVerts];
            Vector3[] outNorms = anyNormals ? new Vector3[totalVerts] : null;
            Vector2[] outUv0 = anyUv0 ? new Vector2[totalVerts] : null;
            Vector2[] outUv2 = anyUv2 ? new Vector2[totalVerts] : null;
            Vector4[] outTangents = (anyTangents && allHaveTangents) ? new Vector4[totalVerts] : null;
            int[] outTris = new int[totalTris];

            int vCursor = 0;
            int tCursor = 0;

            for (int i = 0; i < members.Count; i++)
            {
                MergeMember mem = members[i];
                Mesh m = mem.Mesh;
                int vc = m.vertexCount;

                Matrix4x4 trs = Matrix4x4.TRS(mem.Tf.localPosition, mem.Tf.localRotation, mem.Tf.localScale);
                bool flipWinding = trs.determinant < 0f;
                Matrix4x4 normalMat = trs.inverse.transpose;

                Vector3[] verts = m.vertices;
                Vector3[] norms = outNorms != null ? m.normals : null;
                Vector2[] uv0 = outUv0 != null ? m.uv : null;
                Vector2[] uv2 = outUv2 != null ? m.uv2 : null;
                Vector4[] tangents = outTangents != null ? m.tangents : null;

                bool hasNorm = norms != null && norms.Length == vc;
                bool hasUv0 = uv0 != null && uv0.Length == vc;
                bool hasUv2 = uv2 != null && uv2.Length == vc;
                bool hasTan = tangents != null && tangents.Length == vc;

                for (int v = 0; v < vc; v++)
                {
                    int dst = vCursor + v;
                    outVerts[dst] = trs.MultiplyPoint3x4(verts[v]);
                    if (outNorms != null)
                    {
                        outNorms[dst] = hasNorm ? normalMat.MultiplyVector(norms[v]).normalized : Vector3.up;
                    }
                    if (outUv0 != null)
                    {
                        outUv0[dst] = hasUv0 ? uv0[v] : Vector2.zero;
                    }
                    if (outUv2 != null)
                    {
                        outUv2[dst] = hasUv2 ? uv2[v] : Vector2.zero;
                    }
                    if (outTangents != null && hasTan)
                    {
                        Vector4 tan = tangents[v];
                        Vector3 tv = trs.MultiplyVector(new Vector3(tan.x, tan.y, tan.z));
                        if (tv.sqrMagnitude > 1e-10f)
                        {
                            tv.Normalize();
                        }
                        outTangents[dst] = new Vector4(tv.x, tv.y, tv.z, flipWinding ? -tan.w : tan.w);
                    }
                }

                int[] tris = m.triangles;
                if (!flipWinding)
                {
                    for (int t = 0; t < tris.Length; t++)
                    {
                        outTris[tCursor + t] = tris[t] + vCursor;
                    }
                }
                else
                {
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        outTris[tCursor + t] = tris[t] + vCursor;
                        outTris[tCursor + t + 1] = tris[t + 2] + vCursor;
                        outTris[tCursor + t + 2] = tris[t + 1] + vCursor;
                    }
                }

                vCursor += vc;
                tCursor += tris.Length;
            }

            Mesh result = new Mesh();
            result.name = "IR_BatchMesh_" + SanitizeName(matName);
            if (totalVerts > 65000)
            {
                result.indexFormat = IndexFormat.UInt32;
            }
            result.vertices = outVerts;
            if (outNorms != null)
            {
                result.normals = outNorms;
            }
            if (outUv0 != null)
            {
                result.uv = outUv0;
            }
            if (outUv2 != null)
            {
                result.uv2 = outUv2;
            }
            result.triangles = outTris;
            if (outNorms == null)
            {
                result.RecalculateNormals();
            }
            if (outTangents != null)
            {
                result.tangents = outTangents;
            }
            else if (anyUv0)
            {
                result.RecalculateTangents();
            }
            result.RecalculateBounds();
            return result;
        }

        private static void ApplySmartShadowCulling(Transform rootTf, MeshRenderer[] renderers)
        {
            if (renderers == null)
            {
                return;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null || mr.sharedMaterial == null)
                {
                    continue;
                }
                if (mr.shadowCastingMode == ShadowCastingMode.Off)
                {
                    continue;
                }

                Material mat = mr.sharedMaterial;
                bool disableShadow = false;

                if (mat.renderQueue >= 2450)
                {
                    disableShadow = true;
                }
                else if (HasProtectedAncestor(mr.transform, rootTf))
                {
                    disableShadow = true;
                }
                else if (ContainsNoShadowToken(mr.name) || ContainsNoShadowToken(mat.name))
                {
                    disableShadow = true;
                }
                else
                {
                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        Vector3 sz = mf.sharedMesh.bounds.size;
                        Vector3 sc = mr.transform.lossyScale;
                        Vector3 scaled = new Vector3(
                            Mathf.Abs(sz.x * sc.x),
                            Mathf.Abs(sz.y * sc.y),
                            Mathf.Abs(sz.z * sc.z));
                        if (scaled.magnitude < 0.45f)
                        {
                            disableShadow = true;
                        }
                    }
                }

                if (disableShadow)
                {
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    TotalShadowCulled++;
                }
            }
        }

        private static bool ContainsNoShadowToken(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }
            for (int i = 0; i < NoShadowTokens.Length; i++)
            {
                if (value.IndexOf(NoShadowTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static string SanitizeName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "Mat";
            }
            return name.Replace(' ', '_').Replace('/', '_').Replace('\\', '_');
        }
    }
}
