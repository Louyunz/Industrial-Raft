using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 高性能嵌入式/外置 Wavefront OBJ 网格加载器：
    /// 1. 零分配 ASCII 字节流解析（消除百万级 string.Split 临时对象与 GC 停顿）；
    /// 2. 紧凑二进制磁盘缓存（.irmesh），按源文件大小与修改时间自动失效校验，跳过重复解析与盒式 UV 拆分；
    /// 3. 懒加载双 UV 网格构建（InstantiateParts 仅构建并计算实际命中的标准或平铺 UV0 Mesh 的切线，切线计算与网格内存减半）；
    /// 4. 自动完成 Blender 右手系到 Unity 左手系的 X 轴镜像与三角形绕序修正。
    /// </summary>
    public static class ObjMeshLoader
    {
        private const uint MeshCacheMagic = 0x48534D49u; // "IMSH"
        private const int MeshCacheVersion = 1;

        public static long ObjLoadTotalMs;
        public static long MeshBuildTotalMs;
        public static int ObjCacheHits;
        public static int ObjCacheMisses;
        public static int MeshesBuiltCount;

        public static void ResetStartupProfilingStats()
        {
            ObjLoadTotalMs = 0;
            MeshBuildTotalMs = 0;
            ObjCacheHits = 0;
            ObjCacheMisses = 0;
            MeshesBuiltCount = 0;
        }

        public class ParsedPart
        {
            public string ObjectName;
            public string MaterialName;

            internal Vector3[] Vertices;
            internal Vector3[] Normals;
            internal Vector2[] RawUvs;
            internal Vector2[] WorldBoxUv1;
            internal int[] Triangles;
            internal bool HasNormals;
            internal bool HasRawUvs;

            private Mesh _standardMesh;
            private Mesh _tileableUv0Mesh;

            internal bool HasGeometry
            {
                get { return Triangles != null && Triangles.Length > 0 && Vertices != null && Vertices.Length > 0; }
            }

            internal bool HasTileableUv0Support
            {
                get { return HasRawUvs && RawUvs != null && RawUvs.Length == (Vertices != null ? Vertices.Length : 0); }
            }

            public Mesh Mesh
            {
                get
                {
                    if (_standardMesh == null && HasGeometry)
                    {
                        _standardMesh = BuildUnityMesh(false);
                    }
                    return _standardMesh;
                }
            }

            public Mesh TileableUv0Mesh
            {
                get
                {
                    if (_tileableUv0Mesh == null && HasGeometry && HasTileableUv0Support)
                    {
                        _tileableUv0Mesh = BuildUnityMesh(true);
                    }
                    return _tileableUv0Mesh;
                }
            }

            private Mesh BuildUnityMesh(bool swapUv0ToWorldBox)
            {
                Stopwatch sw = Stopwatch.StartNew();

                Mesh mesh = new Mesh();
                mesh.name = swapUv0ToWorldBox ? (ObjectName + "_TileableUV0") : ObjectName;
                if (Vertices.Length > 65000)
                {
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                }
                mesh.vertices = Vertices;
                if (HasNormals && Normals != null && Normals.Length == Vertices.Length)
                {
                    mesh.normals = Normals;
                }
                mesh.triangles = Triangles;
                if (!HasNormals || Normals == null || Normals.Length != Vertices.Length)
                {
                    mesh.RecalculateNormals();
                }

                if (HasRawUvs && RawUvs != null && RawUvs.Length == Vertices.Length)
                {
                    if (swapUv0ToWorldBox)
                    {
                        mesh.uv = WorldBoxUv1;
                        mesh.uv2 = RawUvs;
                    }
                    else
                    {
                        mesh.uv = RawUvs;
                        mesh.uv2 = WorldBoxUv1;
                    }
                }
                else
                {
                    mesh.uv = WorldBoxUv1;
                    mesh.uv2 = WorldBoxUv1;
                }

                mesh.RecalculateTangents();
                mesh.RecalculateBounds();

                sw.Stop();
                MeshBuildTotalMs += sw.ElapsedMilliseconds;
                MeshesBuiltCount++;
                return mesh;
            }
        }

        private static readonly Dictionary<string, List<ParsedPart>> Cache =
            new Dictionary<string, List<ParsedPart>>(StringComparer.OrdinalIgnoreCase);

        public static List<ParsedPart> LoadFromEmbeddedResource(string resourceName, bool tileableUv0WithAtlasUv1 = false)
        {
            List<ParsedPart> cached;
            if (Cache.TryGetValue(resourceName, out cached))
            {
                return cached;
            }

            Stopwatch sw = Stopwatch.StartNew();

            long sourceLength;
            long sourceTicks;
            bool hasExternalInfo = AssetResourceLoader.TryGetExternalFileInfo(resourceName, out sourceLength, out sourceTicks);
            string cachePath = hasExternalInfo ? BuildMeshCachePath(resourceName) : null;

            List<ParsedPart> parts;
            if (hasExternalInfo && TryLoadMeshCache(cachePath, sourceLength, sourceTicks, out parts))
            {
                ObjCacheHits++;
                Cache[resourceName] = parts;
                sw.Stop();
                ObjLoadTotalMs += sw.ElapsedMilliseconds;
                return parts;
            }

            ObjCacheMisses++;
            byte[] rawBytes = AssetResourceLoader.ReadAllBytes(resourceName);
            if (rawBytes == null || rawBytes.Length == 0)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogError("[IndustrialRaft] OBJ asset not found: " + resourceName);
                }
                return new List<ParsedPart>();
            }

            parts = ParseObjBytes(rawBytes);

            if (hasExternalInfo && !string.IsNullOrEmpty(cachePath))
            {
                SaveMeshCache(cachePath, sourceLength, sourceTicks, parts);
            }

            Cache[resourceName] = parts;
            sw.Stop();
            ObjLoadTotalMs += sw.ElapsedMilliseconds;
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
                if (!part.HasGeometry)
                {
                    continue;
                }

                Material mat = null;
                if (materialMap != null && !string.IsNullOrEmpty(part.MaterialName))
                {
                    materialMap.TryGetValue(part.MaterialName, out mat);
                }
                Material chosenMat = mat != null ? mat : fallbackMaterial;

                // 仅当最终绑定的材质实际启用了 UV1 接触 AO 叠加（_UVSec=1 + _DetailAlbedoMap）时，
                // 才按需构建并使用 UV0=世界尺度平铺 / UV1=AO图集 的网格；
                // 所有动态/专属 UV0 材质（冷却液水柱、雷达控制台按钮文字、MFD 屏幕、滚动皮带、警示贴花等）一律原样保留 OBJ 原始 UV0！
                bool useTileableUv0 = tileableUv0WithAtlasUv1
                    && part.HasTileableUv0Support
                    && chosenMat != null
                    && chosenMat.HasProperty("_UVSec")
                    && chosenMat.GetFloat("_UVSec") > 0.5f
                    && chosenMat.HasProperty("_DetailAlbedoMap")
                    && chosenMat.GetTexture("_DetailAlbedoMap") != null;

                Mesh chosenMesh = useTileableUv0 ? part.TileableUv0Mesh : part.Mesh;
                if (chosenMesh == null)
                {
                    continue;
                }

                GameObject child = new GameObject(part.ObjectName);
                child.transform.SetParent(parent, false);
                child.transform.localPosition = Vector3.zero;
                child.transform.localRotation = Quaternion.identity;
                child.transform.localScale = Vector3.one;

                MeshFilter mf = child.AddComponent<MeshFilter>();
                mf.sharedMesh = chosenMesh;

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
            public readonly List<Vector3> Vertices = new List<Vector3>(1024);
            public readonly List<Vector3> Normals = new List<Vector3>(1024);
            public readonly List<Vector2> Uvs = new List<Vector2>(1024);
            public readonly List<int> Triangles = new List<int>(2048);
            public readonly Dictionary<long, int> VertexKeyMap = new Dictionary<long, int>(1024);
        }

        private static string BuildMeshCachePath(string resourceName)
        {
            string cacheDir = AssetResourceLoader.GetCacheDirectory();
            if (string.IsNullOrEmpty(cacheDir))
            {
                return null;
            }

            string fileName = resourceName;
            if (fileName.StartsWith(AssetResourceLoader.ResourcePrefix, StringComparison.OrdinalIgnoreCase))
            {
                fileName = fileName.Substring(AssetResourceLoader.ResourcePrefix.Length);
            }
            string stem = Path.GetFileNameWithoutExtension(fileName);
            if (string.IsNullOrEmpty(stem))
            {
                stem = "mesh";
            }

            // 简单 FNV-1a 32-bit 哈希防止重名冲突
            uint h = 2166136261u;
            for (int i = 0; i < resourceName.Length; i++)
            {
                h ^= (byte)char.ToLowerInvariant(resourceName[i]);
                h *= 16777619u;
            }

            return Path.Combine(cacheDir, "mesh_" + stem + "_" + h.ToString("x8") + ".irmesh");
        }

        private static bool TryLoadMeshCache(
            string cachePath,
            long expectedSourceLength,
            long expectedSourceTicks,
            out List<ParsedPart> parts)
        {
            parts = null;
            if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
            {
                return false;
            }

            try
            {
                byte[] raw = File.ReadAllBytes(cachePath);
                if (raw == null || raw.Length < 28)
                {
                    return false;
                }

                using (MemoryStream ms = new MemoryStream(raw, false))
                using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
                {
                    if (br.ReadUInt32() != MeshCacheMagic) return false;
                    if (br.ReadInt32() != MeshCacheVersion) return false;
                    if (br.ReadInt64() != expectedSourceLength) return false;
                    if (br.ReadInt64() != expectedSourceTicks) return false;

                    int partCount = br.ReadInt32();
                    if (partCount < 0 || partCount > 10000)
                    {
                        return false;
                    }

                    List<ParsedPart> loaded = new List<ParsedPart>(partCount);
                    for (int p = 0; p < partCount; p++)
                    {
                        ParsedPart part = new ParsedPart();
                        part.ObjectName = br.ReadString();
                        part.MaterialName = br.ReadString();
                        byte flags = br.ReadByte();
                        part.HasNormals = (flags & 1) != 0;
                        part.HasRawUvs = (flags & 2) != 0;

                        int vCount = br.ReadInt32();
                        int tCount = br.ReadInt32();
                        if (vCount <= 0 || tCount <= 0)
                        {
                            return false;
                        }

                        Vector3[] verts = new Vector3[vCount];
                        for (int i = 0; i < vCount; i++)
                        {
                            verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                        }
                        part.Vertices = verts;

                        if (part.HasNormals)
                        {
                            Vector3[] norms = new Vector3[vCount];
                            for (int i = 0; i < vCount; i++)
                            {
                                norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                            }
                            part.Normals = norms;
                        }

                        if (part.HasRawUvs)
                        {
                            Vector2[] rawUvs = new Vector2[vCount];
                            for (int i = 0; i < vCount; i++)
                            {
                                rawUvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                            }
                            part.RawUvs = rawUvs;
                        }

                        Vector2[] boxUvs = new Vector2[vCount];
                        for (int i = 0; i < vCount; i++)
                        {
                            boxUvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                        }
                        part.WorldBoxUv1 = boxUvs;

                        int[] tris = new int[tCount];
                        byte[] triBytes = br.ReadBytes(tCount * 4);
                        if (triBytes == null || triBytes.Length != tCount * 4)
                        {
                            return false;
                        }
                        Buffer.BlockCopy(triBytes, 0, tris, 0, triBytes.Length);
                        part.Triangles = tris;

                        loaded.Add(part);
                    }

                    parts = loaded;
                    return true;
                }
            }
            catch
            {
                parts = null;
                return false;
            }
        }

        private static void SaveMeshCache(
            string cachePath,
            long sourceLength,
            long sourceTicks,
            List<ParsedPart> parts)
        {
            if (string.IsNullOrEmpty(cachePath) || parts == null)
            {
                return;
            }

            try
            {
                using (MemoryStream ms = new MemoryStream(65536))
                using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
                {
                    bw.Write(MeshCacheMagic);
                    bw.Write(MeshCacheVersion);
                    bw.Write(sourceLength);
                    bw.Write(sourceTicks);
                    bw.Write(parts.Count);

                    for (int p = 0; p < parts.Count; p++)
                    {
                        ParsedPart part = parts[p];
                        bw.Write(part.ObjectName ?? "MeshPart");
                        bw.Write(part.MaterialName ?? string.Empty);

                        byte flags = 0;
                        if (part.HasNormals && part.Normals != null && part.Normals.Length == part.Vertices.Length)
                        {
                            flags |= 1;
                        }
                        if (part.HasRawUvs && part.RawUvs != null && part.RawUvs.Length == part.Vertices.Length)
                        {
                            flags |= 2;
                        }
                        bw.Write(flags);

                        int vCount = part.Vertices.Length;
                        int tCount = part.Triangles.Length;
                        bw.Write(vCount);
                        bw.Write(tCount);

                        for (int i = 0; i < vCount; i++)
                        {
                            Vector3 v = part.Vertices[i];
                            bw.Write(v.x);
                            bw.Write(v.y);
                            bw.Write(v.z);
                        }

                        if ((flags & 1) != 0)
                        {
                            for (int i = 0; i < vCount; i++)
                            {
                                Vector3 n = part.Normals[i];
                                bw.Write(n.x);
                                bw.Write(n.y);
                                bw.Write(n.z);
                            }
                        }

                        if ((flags & 2) != 0)
                        {
                            for (int i = 0; i < vCount; i++)
                            {
                                Vector2 uv = part.RawUvs[i];
                                bw.Write(uv.x);
                                bw.Write(uv.y);
                            }
                        }

                        for (int i = 0; i < vCount; i++)
                        {
                            Vector2 uv1 = part.WorldBoxUv1[i];
                            bw.Write(uv1.x);
                            bw.Write(uv1.y);
                        }

                        byte[] triBytes = new byte[tCount * 4];
                        Buffer.BlockCopy(part.Triangles, 0, triBytes, 0, triBytes.Length);
                        bw.Write(triBytes);
                    }

                    bw.Flush();
                    string tmpPath = cachePath + ".tmp";
                    File.WriteAllBytes(tmpPath, ms.ToArray());
                    if (File.Exists(cachePath))
                    {
                        File.Delete(cachePath);
                    }
                    File.Move(tmpPath, cachePath);
                }
            }
            catch
            {
                // 缓存写入失败不影响正常运行
            }
        }

        private static List<ParsedPart> ParseObjBytes(byte[] data)
        {
            List<Vector3> rawVerts = new List<Vector3>(4096);
            List<Vector3> rawNormals = new List<Vector3>(4096);
            List<Vector2> rawUvs = new List<Vector2>(4096);

            List<PartBuilder> builders = new List<PartBuilder>();
            PartBuilder current = null;

            string currentObjName = "MeshPart";
            string currentMatName = string.Empty;

            int[] faceIndices = new int[16];
            int len = data.Length;
            int pos = 0;

            // 跳过 UTF-8 BOM（如有）
            if (len >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            {
                pos = 3;
            }

            while (pos < len)
            {
                int lineStart = pos;
                while (pos < len && data[pos] != (byte)'\n' && data[pos] != (byte)'\r')
                {
                    pos++;
                }
                int lineEnd = pos;
                // 跳过换行符
                while (pos < len && (data[pos] == (byte)'\r' || data[pos] == (byte)'\n'))
                {
                    pos++;
                }

                int lineLen = lineEnd - lineStart;
                if (lineLen < 2)
                {
                    continue;
                }

                byte b0 = data[lineStart];
                if (b0 == (byte)'#')
                {
                    continue;
                }

                byte b1 = data[lineStart + 1];

                if (b0 == (byte)'v')
                {
                    if (b1 == (byte)' ' || b1 == (byte)'\t')
                    {
                        int p = lineStart + 2;
                        float x, y, z;
                        if (TryParseFastFloat(data, ref p, lineEnd, out x)
                            && TryParseFastFloat(data, ref p, lineEnd, out y)
                            && TryParseFastFloat(data, ref p, lineEnd, out z))
                        {
                            // Blender 右手系 -> Unity 左手系：翻转 X
                            rawVerts.Add(new Vector3(-x, y, z));
                        }
                    }
                    else if (b1 == (byte)'n' && lineLen >= 3 && (data[lineStart + 2] == (byte)' ' || data[lineStart + 2] == (byte)'\t'))
                    {
                        int p = lineStart + 3;
                        float x, y, z;
                        if (TryParseFastFloat(data, ref p, lineEnd, out x)
                            && TryParseFastFloat(data, ref p, lineEnd, out y)
                            && TryParseFastFloat(data, ref p, lineEnd, out z))
                        {
                            rawNormals.Add(new Vector3(-x, y, z));
                        }
                    }
                    else if (b1 == (byte)'t' && lineLen >= 3 && (data[lineStart + 2] == (byte)' ' || data[lineStart + 2] == (byte)'\t'))
                    {
                        int p = lineStart + 3;
                        float u, v;
                        if (TryParseFastFloat(data, ref p, lineEnd, out u)
                            && TryParseFastFloat(data, ref p, lineEnd, out v))
                        {
                            rawUvs.Add(new Vector2(u, v));
                        }
                    }
                }
                else if (b0 == (byte)'f' && (b1 == (byte)' ' || b1 == (byte)'\t'))
                {
                    if (current == null)
                    {
                        current = new PartBuilder();
                        current.ObjectName = currentObjName;
                        current.MaterialName = currentMatName;
                        builders.Add(current);
                    }

                    int p = lineStart + 2;
                    int faceVertCount = 0;
                    int vi, ti, ni;
                    while (TryParseFaceToken(data, ref p, lineEnd, out vi, out ti, out ni))
                    {
                        if (faceVertCount == faceIndices.Length)
                        {
                            Array.Resize(ref faceIndices, faceIndices.Length * 2);
                        }
                        faceIndices[faceVertCount++] = ResolveVertex(current, vi, ti, ni, rawVerts, rawNormals, rawUvs);
                    }

                    if (faceVertCount >= 3)
                    {
                        // 三角扇切分 + 翻转绕序 (0, i+1, i) 匹配 X 轴镜像
                        for (int i = 1; i < faceVertCount - 1; i++)
                        {
                            current.Triangles.Add(faceIndices[0]);
                            current.Triangles.Add(faceIndices[i + 1]);
                            current.Triangles.Add(faceIndices[i]);
                        }
                    }
                }
                else if (b0 == (byte)'o' && (b1 == (byte)' ' || b1 == (byte)'\t'))
                {
                    currentObjName = Encoding.UTF8.GetString(data, lineStart + 2, lineEnd - (lineStart + 2)).Trim();
                    current = null;
                }
                else if (b0 == (byte)'u' && lineLen >= 7
                    && data[lineStart + 1] == (byte)'s'
                    && data[lineStart + 2] == (byte)'e'
                    && data[lineStart + 3] == (byte)'m'
                    && data[lineStart + 4] == (byte)'t'
                    && data[lineStart + 5] == (byte)'l'
                    && (data[lineStart + 6] == (byte)' ' || data[lineStart + 6] == (byte)'\t'))
                {
                    currentMatName = Encoding.UTF8.GetString(data, lineStart + 7, lineEnd - (lineStart + 7)).Trim();
                    current = null;
                }
            }

            bool hasRawNormals = rawNormals.Count > 0;
            bool hasRawUvs = rawUvs.Count > 0;

            List<ParsedPart> results = new List<ParsedPart>(builders.Count);
            for (int i = 0; i < builders.Count; i++)
            {
                PartBuilder b = builders[i];
                if (b.Triangles.Count == 0)
                {
                    continue;
                }

                // 为所有网格生成无拉伸 1m=1UV 的世界尺度盒式投影 UV（按三角面法线主轴划分，杜绝曲面跨越 45° 轴界时拉伸）
                List<Vector2> worldBoxUv1 = BuildStretchFreeBoxUvs(b);

                ParsedPart part = new ParsedPart();
                part.ObjectName = b.ObjectName;
                part.MaterialName = b.MaterialName;
                part.Vertices = b.Vertices.ToArray();
                part.HasNormals = hasRawNormals && b.Normals.Count == b.Vertices.Count;
                part.Normals = part.HasNormals ? b.Normals.ToArray() : null;
                part.HasRawUvs = hasRawUvs && b.Uvs.Count == b.Vertices.Count;
                part.RawUvs = part.HasRawUvs ? b.Uvs.ToArray() : null;
                part.WorldBoxUv1 = worldBoxUv1.ToArray();
                part.Triangles = b.Triangles.ToArray();
                results.Add(part);
            }

            return results;
        }

        private static bool TryParseFastFloat(byte[] data, ref int pos, int end, out float value)
        {
            while (pos < end && (data[pos] == (byte)' ' || data[pos] == (byte)'\t'))
            {
                pos++;
            }
            if (pos >= end)
            {
                value = 0f;
                return false;
            }

            bool neg = false;
            byte c = data[pos];
            if (c == (byte)'-')
            {
                neg = true;
                pos++;
            }
            else if (c == (byte)'+')
            {
                pos++;
            }

            double acc = 0.0;
            bool hasDigits = false;
            while (pos < end)
            {
                int d = data[pos] - (byte)'0';
                if ((uint)d > 9u)
                {
                    break;
                }
                acc = acc * 10.0 + d;
                hasDigits = true;
                pos++;
            }

            if (pos < end && data[pos] == (byte)'.')
            {
                pos++;
                double frac = 0.1;
                while (pos < end)
                {
                    int d = data[pos] - (byte)'0';
                    if ((uint)d > 9u)
                    {
                        break;
                    }
                    acc += d * frac;
                    frac *= 0.1;
                    hasDigits = true;
                    pos++;
                }
            }

            if (!hasDigits)
            {
                value = 0f;
                return false;
            }

            if (pos < end && (data[pos] == (byte)'e' || data[pos] == (byte)'E'))
            {
                pos++;
                bool expNeg = false;
                if (pos < end)
                {
                    if (data[pos] == (byte)'-')
                    {
                        expNeg = true;
                        pos++;
                    }
                    else if (data[pos] == (byte)'+')
                    {
                        pos++;
                    }
                }
                int exp = 0;
                while (pos < end)
                {
                    int d = data[pos] - (byte)'0';
                    if ((uint)d > 9u)
                    {
                        break;
                    }
                    exp = exp * 10 + d;
                    pos++;
                }
                if (exp != 0)
                {
                    acc *= Math.Pow(10.0, expNeg ? -exp : exp);
                }
            }

            value = (float)(neg ? -acc : acc);
            return true;
        }

        private static int ParseSignedIntSegment(byte[] data, ref int pos, int tokenEnd)
        {
            if (pos >= tokenEnd)
            {
                return 0;
            }
            bool neg = false;
            if (data[pos] == (byte)'-')
            {
                neg = true;
                pos++;
            }
            else if (data[pos] == (byte)'+')
            {
                pos++;
            }
            int acc = 0;
            while (pos < tokenEnd)
            {
                int d = data[pos] - (byte)'0';
                if ((uint)d > 9u)
                {
                    break;
                }
                acc = acc * 10 + d;
                pos++;
            }
            return neg ? -acc : acc;
        }

        private static bool TryParseFaceToken(byte[] data, ref int pos, int lineEnd, out int vi, out int ti, out int ni)
        {
            vi = 0;
            ti = 0;
            ni = 0;

            while (pos < lineEnd && (data[pos] == (byte)' ' || data[pos] == (byte)'\t'))
            {
                pos++;
            }
            if (pos >= lineEnd)
            {
                return false;
            }

            int tokenEnd = pos;
            while (tokenEnd < lineEnd && data[tokenEnd] != (byte)' ' && data[tokenEnd] != (byte)'\t')
            {
                tokenEnd++;
            }

            int p = pos;
            vi = ParseSignedIntSegment(data, ref p, tokenEnd);
            if (p < tokenEnd && data[p] == (byte)'/')
            {
                p++;
                ti = ParseSignedIntSegment(data, ref p, tokenEnd);
                if (p < tokenEnd && data[p] == (byte)'/')
                {
                    p++;
                    ni = ParseSignedIntSegment(data, ref p, tokenEnd);
                }
            }

            pos = tokenEnd;
            return true;
        }

        private static int ResolveVertex(
            PartBuilder builder,
            int vi,
            int ti,
            int ni,
            List<Vector3> rawVerts,
            List<Vector3> rawNormals,
            List<Vector2> rawUvs)
        {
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
    }
}
