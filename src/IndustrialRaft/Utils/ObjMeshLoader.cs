using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 轻量级嵌入式 Wavefront OBJ 网格加载器：
    /// 负责将 Blender 导出的三角化 OBJ 按对象分组（o）与材质名（usemtl）重建为 Unity 子 MeshRenderer，
    /// 并自动完成右手系到 Unity 左手系的 X 轴镜像与三角形绕序修正。
    /// </summary>
    public static class ObjMeshLoader
    {
        public class ParsedPart
        {
            public string ObjectName;
            public string MaterialName;
            public Mesh Mesh;
            public Mesh TileableUv0Mesh;
        }

        private static readonly Dictionary<string, List<ParsedPart>> Cache =
            new Dictionary<string, List<ParsedPart>>(StringComparer.OrdinalIgnoreCase);

        public static List<ParsedPart> LoadFromEmbeddedResource(string resourceName, bool tileableUv0WithAtlasUv1 = false)
        {
            string cacheKey = tileableUv0WithAtlasUv1 ? (resourceName + "|tileable_uv0") : resourceName;
            List<ParsedPart> cached;
            if (Cache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            string text = AssetResourceLoader.ReadAllText(resourceName);
            if (text == null)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogError("[IndustrialRaft] OBJ asset not found: " + resourceName);
                }
                return new List<ParsedPart>();
            }

            List<ParsedPart> parts = ParseObjText(text, tileableUv0WithAtlasUv1);
            Cache[cacheKey] = parts;
            return parts;
        }

        public static Dictionary<string, Renderer> InstantiateParts(
            string resourceName,
            Transform parent,
            Dictionary<string, Material> materialMap,
            Material fallbackMaterial,
            bool tileableUv0WithAtlasUv1 = false)
        {
            Dictionary<string, Renderer> result = new Dictionary<string, Renderer>(StringComparer.OrdinalIgnoreCase);
            List<ParsedPart> parts = LoadFromEmbeddedResource(resourceName, tileableUv0WithAtlasUv1);

            for (int i = 0; i < parts.Count; i++)
            {
                ParsedPart part = parts[i];
                if (part.Mesh == null)
                {
                    continue;
                }

                GameObject child = new GameObject(part.ObjectName);
                child.transform.SetParent(parent, false);
                child.transform.localPosition = Vector3.zero;
                child.transform.localRotation = Quaternion.identity;
                child.transform.localScale = Vector3.one;

                Material mat = null;
                if (materialMap != null && !string.IsNullOrEmpty(part.MaterialName))
                {
                    materialMap.TryGetValue(part.MaterialName, out mat);
                }
                Material chosenMat = mat != null ? mat : fallbackMaterial;

                // 仅当最终绑定的材质实际启用了 UV1 接触 AO 叠加（_UVSec=1 + _DetailAlbedoMap）时，
                // 才使用 UV0=世界尺度平铺 / UV1=AO图集 的网格；
                // 所有动态/专属 UV0 材质（冷却液水柱、雷达控制台按钮文字、MFD 屏幕、滚动皮带、警示贴花等）一律原样保留 OBJ 原始 UV0！
                bool useTileableUv0 = tileableUv0WithAtlasUv1
                    && part.TileableUv0Mesh != null
                    && chosenMat != null
                    && chosenMat.HasProperty("_UVSec")
                    && chosenMat.GetFloat("_UVSec") > 0.5f
                    && chosenMat.HasProperty("_DetailAlbedoMap")
                    && chosenMat.GetTexture("_DetailAlbedoMap") != null;

                MeshFilter mf = child.AddComponent<MeshFilter>();
                mf.sharedMesh = useTileableUv0 ? part.TileableUv0Mesh : part.Mesh;

                MeshRenderer mr = child.AddComponent<MeshRenderer>();
                mr.sharedMaterial = chosenMat;

                result[part.ObjectName] = mr;
            }

            return result;
        }

        private class PartBuilder
        {
            public string ObjectName;
            public string MaterialName;
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();
            public readonly Dictionary<long, int> VertexKeyMap = new Dictionary<long, int>();
        }

        private static List<ParsedPart> ParseObjText(string text, bool tileableUv0WithAtlasUv1)
        {
            List<Vector3> rawVerts = new List<Vector3>(2048);
            List<Vector3> rawNormals = new List<Vector3>(2048);
            List<Vector2> rawUvs = new List<Vector2>(2048);

            List<PartBuilder> builders = new List<PartBuilder>();
            PartBuilder current = null;

            string currentObjName = "MeshPart";
            string currentMatName = string.Empty;

            using (StringReader sr = new StringReader(text))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.Length < 2 || line[0] == '#')
                    {
                        continue;
                    }

                    if (line.StartsWith("v "))
                    {
                        string[] p = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length >= 4)
                        {
                            // Blender 右手系 -> Unity 左手系：翻转 X
                            float x = -ParseFloat(p[1]);
                            float y = ParseFloat(p[2]);
                            float z = ParseFloat(p[3]);
                            rawVerts.Add(new Vector3(x, y, z));
                        }
                    }
                    else if (line.StartsWith("vn "))
                    {
                        string[] p = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length >= 4)
                        {
                            float x = -ParseFloat(p[1]);
                            float y = ParseFloat(p[2]);
                            float z = ParseFloat(p[3]);
                            rawNormals.Add(new Vector3(x, y, z));
                        }
                    }
                    else if (line.StartsWith("vt "))
                    {
                        string[] p = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length >= 3)
                        {
                            float u = ParseFloat(p[1]);
                            float v = ParseFloat(p[2]);
                            rawUvs.Add(new Vector2(u, v));
                        }
                    }
                    else if (line.StartsWith("o "))
                    {
                        currentObjName = line.Substring(2).Trim();
                        current = null;
                    }
                    else if (line.StartsWith("usemtl "))
                    {
                        currentMatName = line.Substring(7).Trim();
                        current = null;
                    }
                    else if (line.StartsWith("f "))
                    {
                        if (current == null)
                        {
                            current = new PartBuilder();
                            current.ObjectName = currentObjName;
                            current.MaterialName = currentMatName;
                            builders.Add(current);
                        }

                        string[] tokens = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        int faceVertCount = tokens.Length - 1;
                        if (faceVertCount < 3)
                        {
                            continue;
                        }

                        int[] indices = new int[faceVertCount];
                        for (int i = 0; i < faceVertCount; i++)
                        {
                            indices[i] = ResolveVertex(current, tokens[i + 1], rawVerts, rawNormals, rawUvs);
                        }

                        // 三角扇切分 + 翻转绕序 (0, i+1, i) 匹配 X 轴镜像
                        for (int i = 1; i < faceVertCount - 1; i++)
                        {
                            current.Triangles.Add(indices[0]);
                            current.Triangles.Add(indices[i + 1]);
                            current.Triangles.Add(indices[i]);
                        }
                    }
                }
            }

            List<ParsedPart> results = new List<ParsedPart>(builders.Count);
            for (int i = 0; i < builders.Count; i++)
            {
                PartBuilder b = builders[i];
                if (b.Triangles.Count == 0)
                {
                    continue;
                }

                // 为所有网格生成无拉伸 1m=1UV 的世界尺度盒式投影 UV（按三角面法线主轴划分，杜绝曲面跨越 45° 轴界时拉伸）
                // - 无自带 UV 的模型：直接作为 UV0 使用
                // - 自带烘焙图集 UV 的模型：UV0 保留烘焙图集，UV1 自动装载 1m=1UV 供 Unity Standard Detail Map 高频平铺使用
                List<Vector2> worldBoxUv1 = BuildStretchFreeBoxUvs(b);

                Mesh mesh = new Mesh();
                mesh.name = b.ObjectName;
                if (b.Vertices.Count > 65000)
                {
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                }
                mesh.SetVertices(b.Vertices);
                if (b.Normals.Count == b.Vertices.Count)
                {
                    mesh.SetNormals(b.Normals);
                }
                mesh.SetTriangles(b.Triangles, 0);
                if (b.Normals.Count != b.Vertices.Count)
                {
                    mesh.RecalculateNormals();
                }

                Mesh tileableMesh = null;
                if (rawUvs.Count > 0 && b.Uvs.Count == b.Vertices.Count)
                {
                    // 标准网格：原样保留 OBJ 原始 UV0（用于水柱、按钮文字、屏幕、皮带、贴花等专属 UV 材质）
                    mesh.SetUVs(0, b.Uvs);
                    mesh.SetUVs(1, worldBoxUv1);

                    // 若调用方启用了双 UV 平铺+AO 管线，再构建一份 UV0=世界尺度平铺 / UV1=AO图集 的配对网格，
                    // 在 InstantiateParts 中根据材质是否真正挂载了 UV1 AO 叠加自动选用
                    if (tileableUv0WithAtlasUv1)
                    {
                        tileableMesh = new Mesh();
                        tileableMesh.name = b.ObjectName + "_TileableUV0";
                        if (b.Vertices.Count > 65000)
                        {
                            tileableMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                        }
                        tileableMesh.SetVertices(b.Vertices);
                        if (b.Normals.Count == b.Vertices.Count)
                        {
                            tileableMesh.SetNormals(b.Normals);
                        }
                        tileableMesh.SetTriangles(b.Triangles, 0);
                        if (b.Normals.Count != b.Vertices.Count)
                        {
                            tileableMesh.RecalculateNormals();
                        }
                        tileableMesh.SetUVs(0, worldBoxUv1);
                        tileableMesh.SetUVs(1, b.Uvs);
                        tileableMesh.RecalculateTangents();
                        tileableMesh.RecalculateBounds();
                    }
                }
                else
                {
                    mesh.SetUVs(0, worldBoxUv1);
                    mesh.SetUVs(1, worldBoxUv1);
                }

                mesh.RecalculateTangents();
                mesh.RecalculateBounds();

                ParsedPart part = new ParsedPart();
                part.ObjectName = b.ObjectName;
                part.MaterialName = b.MaterialName;
                part.Mesh = mesh;
                part.TileableUv0Mesh = tileableMesh;
                results.Add(part);
            }

            return results;
        }

        private static int ResolveVertex(
            PartBuilder builder,
            string token,
            List<Vector3> rawVerts,
            List<Vector3> rawNormals,
            List<Vector2> rawUvs)
        {
            int vi = 0;
            int ti = 0;
            int ni = 0;

            string[] parts = token.Split('/');
            if (parts.Length >= 1 && parts[0].Length > 0)
            {
                int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out vi);
            }
            if (parts.Length >= 2 && parts[1].Length > 0)
            {
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ti);
            }
            if (parts.Length >= 3 && parts[2].Length > 0)
            {
                int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ni);
            }

            int vIdx = vi > 0 ? (vi - 1) : (vi < 0 ? rawVerts.Count + vi : -1);
            int tIdx = ti > 0 ? (ti - 1) : (ti < 0 ? rawUvs.Count + ti : -1);
            int nIdx = ni > 0 ? (ni - 1) : (ni < 0 ? rawNormals.Count + ni : -1);

            long key = ((long)(vIdx + 1) << 40) ^ ((long)(tIdx + 1) << 20) ^ (long)(nIdx + 1);
            int existing;
            if (builder.VertexKeyMap.TryGetValue(key, out existing))
            {
                return existing;
            }

            int newIdx = builder.Vertices.Count;
            builder.Vertices.Add(vIdx >= 0 && vIdx < rawVerts.Count ? rawVerts[vIdx] : Vector3.zero);
            builder.Uvs.Add(tIdx >= 0 && tIdx < rawUvs.Count ? rawUvs[tIdx] : Vector2.zero);
            builder.Normals.Add(nIdx >= 0 && nIdx < rawNormals.Count ? rawNormals[nIdx] : Vector3.up);
            builder.VertexKeyMap[key] = newIdx;
            return newIdx;
        }

        private static List<Vector2> BuildStretchFreeBoxUvs(PartBuilder b)
        {
            int origVertCount = b.Vertices.Count;
            List<Vector2> uv1 = new List<Vector2>(origVertCount);
            int[] assignedAxis = new int[origVertCount];
            for (int i = 0; i < origVertCount; i++)
            {
                uv1.Add(Vector2.zero);
                assignedAxis[i] = -1;
            }

            Dictionary<long, int> splitCache = null;
            bool hasNormals = b.Normals.Count == origVertCount;
            bool hasUvs = b.Uvs.Count == origVertCount;

            for (int t = 0; t + 2 < b.Triangles.Count; t += 3)
            {
                int i0 = b.Triangles[t];
                int i1 = b.Triangles[t + 1];
                int i2 = b.Triangles[t + 2];

                Vector3 v0 = b.Vertices[i0];
                Vector3 v1 = b.Vertices[i1];
                Vector3 v2 = b.Vertices[i2];
                Vector3 fn = Vector3.Cross(v1 - v0, v2 - v0);

                int axis;
                float ax = Mathf.Abs(fn.x);
                float ay = Mathf.Abs(fn.y);
                float az = Mathf.Abs(fn.z);
                if (ax + ay + az < 1e-10f && hasNormals)
                {
                    Vector3 n = b.Normals[i0];
                    ax = Mathf.Abs(n.x);
                    ay = Mathf.Abs(n.y);
                    az = Mathf.Abs(n.z);
                }

                if (ay >= ax && ay >= az)
                {
                    axis = 0; // Y 主轴 -> (x, z)
                }
                else if (ax >= ay && ax >= az)
                {
                    axis = 1; // X 主轴 -> (z, y)
                }
                else
                {
                    axis = 2; // Z 主轴 -> (x, y)
                }

                for (int k = 0; k < 3; k++)
                {
                    int vi = b.Triangles[t + k];
                    Vector3 v = b.Vertices[vi];
                    Vector2 proj = ProjectBoxUv(v, axis);

                    if (vi < origVertCount && assignedAxis[vi] == -1)
                    {
                        assignedAxis[vi] = axis;
                        uv1[vi] = proj;
                    }
                    else if (vi < origVertCount && assignedAxis[vi] == axis)
                    {
                        // 已绑定同投影轴，直接复用顶点
                    }
                    else
                    {
                        if (splitCache == null)
                        {
                            splitCache = new Dictionary<long, int>(64);
                        }
                        long key = ((long)vi << 2) | (uint)axis;
                        int dupIdx;
                        if (!splitCache.TryGetValue(key, out dupIdx))
                        {
                            dupIdx = b.Vertices.Count;
                            b.Vertices.Add(v);
                            if (hasNormals)
                            {
                                b.Normals.Add(b.Normals[vi]);
                            }
                            if (hasUvs)
                            {
                                b.Uvs.Add(b.Uvs[vi]);
                            }
                            uv1.Add(proj);
                            splitCache[key] = dupIdx;
                        }
                        b.Triangles[t + k] = dupIdx;
                    }
                }
            }

            return uv1;
        }

        private static Vector2 ProjectBoxUv(Vector3 v, int axis)
        {
            if (axis == 0)
            {
                return new Vector2(v.x, v.z);
            }
            if (axis == 1)
            {
                return new Vector2(v.z, v.y);
            }
            return new Vector2(v.x, v.y);
        }

        private static float ParseFloat(string s)
        {
            float val;
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out val))
            {
                return val;
            }
            return 0f;
        }
    }
}
