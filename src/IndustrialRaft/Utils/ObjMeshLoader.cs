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
        }

        private static readonly Dictionary<string, List<ParsedPart>> Cache =
            new Dictionary<string, List<ParsedPart>>(StringComparer.OrdinalIgnoreCase);

        public static List<ParsedPart> LoadFromEmbeddedResource(string resourceName)
        {
            List<ParsedPart> cached;
            if (Cache.TryGetValue(resourceName, out cached))
            {
                return cached;
            }

            Assembly asm = Assembly.GetExecutingAssembly();
            Stream stream = asm.GetManifestResourceStream(resourceName);
            if (stream == null)
            {
                string[] allNames = asm.GetManifestResourceNames();
                for (int i = 0; i < allNames.Length; i++)
                {
                    if (allNames[i].EndsWith(resourceName, StringComparison.OrdinalIgnoreCase))
                    {
                        stream = asm.GetManifestResourceStream(allNames[i]);
                        break;
                    }
                }
            }

            if (stream == null)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogError("[IndustrialRaft] Embedded OBJ resource not found: " + resourceName);
                }
                return new List<ParsedPart>();
            }

            string text;
            using (StreamReader reader = new StreamReader(stream))
            {
                text = reader.ReadToEnd();
            }

            List<ParsedPart> parts = ParseObjText(text);
            Cache[resourceName] = parts;
            return parts;
        }

        public static Dictionary<string, Renderer> InstantiateParts(
            string resourceName,
            Transform parent,
            Dictionary<string, Material> materialMap,
            Material fallbackMaterial)
        {
            Dictionary<string, Renderer> result = new Dictionary<string, Renderer>(StringComparer.OrdinalIgnoreCase);
            List<ParsedPart> parts = LoadFromEmbeddedResource(resourceName);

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

                MeshFilter mf = child.AddComponent<MeshFilter>();
                mf.sharedMesh = part.Mesh;

                MeshRenderer mr = child.AddComponent<MeshRenderer>();
                Material mat = null;
                if (materialMap != null && !string.IsNullOrEmpty(part.MaterialName))
                {
                    materialMap.TryGetValue(part.MaterialName, out mat);
                }
                mr.sharedMaterial = mat != null ? mat : fallbackMaterial;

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

        private static List<ParsedPart> ParseObjText(string text)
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

                Mesh mesh = new Mesh();
                mesh.name = b.ObjectName;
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

                if (rawUvs.Count > 0 && b.Uvs.Count == b.Vertices.Count)
                {
                    mesh.SetUVs(0, b.Uvs);
                }
                else
                {
                    // 自动按面法线主轴生成 1m=1UV 的无拉伸盒式投影 UV，确保法线贴图与做旧贴图在所有网格上正常生效
                    Vector3[] norms = mesh.normals;
                    List<Vector2> autoUvs = new List<Vector2>(b.Vertices.Count);
                    for (int vi = 0; vi < b.Vertices.Count; vi++)
                    {
                        Vector3 v = b.Vertices[vi];
                        Vector3 n = (norms != null && vi < norms.Length) ? norms[vi] : Vector3.up;
                        float ax = Mathf.Abs(n.x);
                        float ay = Mathf.Abs(n.y);
                        float az = Mathf.Abs(n.z);
                        if (ay >= ax && ay >= az)
                        {
                            autoUvs.Add(new Vector2(v.x, v.z));
                        }
                        else if (ax >= ay && ax >= az)
                        {
                            autoUvs.Add(new Vector2(v.z, v.y));
                        }
                        else
                        {
                            autoUvs.Add(new Vector2(v.x, v.y));
                        }
                    }
                    mesh.SetUVs(0, autoUvs);
                }

                mesh.RecalculateTangents();
                mesh.RecalculateBounds();

                ParsedPart part = new ParsedPart();
                part.ObjectName = b.ObjectName;
                part.MaterialName = b.MaterialName;
                part.Mesh = mesh;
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
