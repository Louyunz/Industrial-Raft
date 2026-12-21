using System.Collections.Generic;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Systems.Logistics
{
    /// <summary>
    /// 连续样条传送带程序化 3D 网格构建器：
    /// 沿任意长度（0.5m ~ 10.0m）且含水平拐弯/爬坡的等弧长样条，生成 3 子材质工业传送带实体：
    /// - Submesh 0: 人字纹可滚动橡胶皮带（UV V 按 0.50m 周期连续平铺，弯道/爬坡均无拉伸）
    /// - Submesh 1: 风化重型 C 型槽钢侧梁、9cm 物品护栏与底部托板
    /// - Submesh 2: 航海工业青绿侧饰条
    /// 同时提供轻量预览网格模式与开档式 H 型甲板支撑柱（中部留空，绝不与地面电缆冲突）。
    /// </summary>
    public static class ConveyorSplineMeshBuilder
    {
        private const float BeltHalfW = 0.30f;        // 0.60m 橡胶带面
        private const float InnerHalfW = 0.32f;       // 0.64m 统一内宽标准
        private const float OuterHalfW = 0.38f;       // 0.76m 统一外框标准
        private const float RailTopY = 0.095f;        // 护栏顶面高出皮带 9.5cm
        private const float FrameBotY = -0.105f;      // 槽钢底面低于皮带 10.5cm
        private const float BeltThick = 0.024f;

        private static Material _steelMat;
        private static Material _tealMat;
        private static Material _woodMat;
        private static Material _ironMat;
        private static Material _previewValidMat;
        private static Material _previewInvalidMat;

        public static void EnsureMaterials()
        {
            if (_steelMat == null)
            {
                _steelMat = ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SplineBelt_Steel",
                    new Color(0.42f, 0.45f, 0.48f, 1f),
                    0.50f, 0.46f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal,
                    0.65f, 401, 1.2f);
            }
            if (_tealMat == null)
            {
                _tealMat = ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SplineBelt_Teal",
                    new Color(0.20f, 0.41f, 0.45f, 1f),
                    0.34f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal,
                    0.50f, 409, 1.1f);
            }
            if (_woodMat == null)
            {
                _woodMat = ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SplineBelt_Wood",
                    new Color(0.46f, 0.31f, 0.19f, 1f),
                    0.04f, 0.20f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredWood,
                    0.85f, 419, 1.1f);
            }
            if (_ironMat == null)
            {
                _ironMat = ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_SplineBelt_Iron",
                    new Color(0.21f, 0.23f, 0.26f, 1f),
                    0.62f, 0.42f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal,
                    0.58f, 431, 1.2f);
            }
            if (_previewValidMat == null)
            {
                _previewValidMat = ProceduralAssetFactory.CreateTransparentMaterial(
                    "IR_SplineBelt_PreviewValid",
                    new Color(0.16f, 0.92f, 0.56f, 0.58f),
                    0.60f,
                    new Color(0.10f, 0.55f, 0.32f, 1f));
            }
            if (_previewInvalidMat == null)
            {
                _previewInvalidMat = ProceduralAssetFactory.CreateTransparentMaterial(
                    "IR_SplineBelt_PreviewInvalid",
                    new Color(0.96f, 0.22f, 0.18f, 0.62f),
                    0.50f,
                    new Color(0.60f, 0.10f, 0.08f, 1f));
            }
        }

        public static Material SteelMaterial { get { EnsureMaterials(); return _steelMat; } }
        public static Material TealMaterial { get { EnsureMaterials(); return _tealMat; } }
        public static Material WoodMaterial { get { EnsureMaterials(); return _woodMat; } }
        public static Material IronMaterial { get { EnsureMaterials(); return _ironMat; } }
        public static Material PreviewValidMaterial { get { EnsureMaterials(); return _previewValidMat; } }
        public static Material PreviewInvalidMaterial { get { EnsureMaterials(); return _previewInvalidMat; } }

        public static Mesh BuildSplineMesh(ConveyorPathResult path)
        {
            Mesh mesh = new Mesh();
            mesh.name = "IR_ConveyorSplineMesh";
            if (path == null || path.Samples.Count < 2)
            {
                return mesh;
            }

            List<Vector3> verts = new List<Vector3>(1024);
            List<Vector3> norms = new List<Vector3>(1024);
            List<Vector2> uvs = new List<Vector2>(1024);
            List<int> trisBelt = new List<int>(512);
            List<int> trisSteel = new List<int>(2048);
            List<int> trisTeal = new List<int>(512);

            int n = path.Samples.Count;
            Vector3[] centers = new Vector3[n];
            Vector3[] rights = new Vector3[n];
            Vector3[] ups = new Vector3[n];
            float[] dists = new float[n];

            for (int i = 0; i < n; i++)
            {
                ConveyorPathSample s = path.Samples[i];
                centers[i] = new Vector3(s.Position.X, s.Position.Y, s.Position.Z);
                dists[i] = s.Distance;

                Vector3 tan = new Vector3(s.Tangent.X, s.Tangent.Y, s.Tangent.Z);
                if (tan.sqrMagnitude < 1e-5f) tan = Vector3.forward;
                tan.Normalize();

                // 保持皮带横向严格水平（不随拐弯侧倾，防止物料侧翻）
                Vector3 right = Vector3.Cross(Vector3.up, tan);
                if (right.sqrMagnitude < 1e-5f) right = Vector3.right;
                right.Normalize();
                Vector3 up = Vector3.Cross(tan, right).normalized;

                rights[i] = right;
                ups[i] = up;
            }

            // 1. Submesh 0: 连续人字纹橡胶传送带（顶面 + 两侧薄边）
            AddStrip(verts, norms, uvs, trisBelt, centers, rights, ups, dists,
                -BeltHalfW, 0f, BeltHalfW, 0f, Vector3.up, true, 0.50f);
            AddStrip(verts, norms, uvs, trisBelt, centers, rights, ups, dists,
                BeltHalfW, 0f, BeltHalfW, -BeltThick, Vector3.right, true, 0.50f);
            AddStrip(verts, norms, uvs, trisBelt, centers, rights, ups, dists,
                -BeltHalfW, -BeltThick, -BeltHalfW, 0f, Vector3.left, true, 0.50f);

            // 2. Submesh 1: 左右 C 型槽钢侧梁 + 9.5cm 物品防掉护栏 + 底部钢托板
            // 底部钢托板底面（从 +OuterHalfW 到 -OuterHalfW，确保底面法线朝下、从底部看正常显示做旧钢板贴图）与内托板顶面
            AddStrip(verts, norms, uvs, trisSteel, centers, rights, ups, dists,
                OuterHalfW, FrameBotY, -OuterHalfW, FrameBotY, Vector3.down, false, 1.0f);
            AddStrip(verts, norms, uvs, trisSteel, centers, rights, ups, dists,
                -InnerHalfW, -0.028f, InnerHalfW, -0.028f, Vector3.up, false, 1.0f);

            // 左右双侧护栏与外框
            for (int side = -1; side <= 1; side += 2)
            {
                float xIn = side * InnerHalfW;
                float xOut = side * OuterHalfW;
                if (side < 0)
                {
                    // 左侧护栏（xOut = -0.38, xIn = -0.32）
                    AddStrip(verts, norms, uvs, trisSteel, centers, rights, ups, dists, xOut, RailTopY, xIn, RailTopY, Vector3.up, false, 1.0f);
                    AddStrip(verts, norms, uvs, trisSteel, centers, rights, ups, dists, xIn, RailTopY, xIn, -0.028f, Vector3.right, false, 1.0f);
                    AddStrip(verts, norms, uvs, trisSteel, centers, rights, ups, dists, xOut, FrameBotY, xOut, RailTopY, Vector3.left, false, 1.0f);
                }
                else
                {
                    // 右侧护栏（xIn = +0.32, xOut = +0.38）
                    AddStrip(verts, norms, uvs, trisSteel, centers, rights, ups, dists, xIn, RailTopY, xOut, RailTopY, Vector3.up, false, 1.0f);
                    AddStrip(verts, norms, uvs, trisSteel, centers, rights, ups, dists, xIn, -0.028f, xIn, RailTopY, Vector3.left, false, 1.0f);
                    AddStrip(verts, norms, uvs, trisSteel, centers, rights, ups, dists, xOut, RailTopY, xOut, FrameBotY, Vector3.right, false, 1.0f);
                }
            }

            // 首尾端面封闭盖板
            AddEndCap(verts, norms, uvs, trisSteel, centers[0], rights[0], ups[0], true);
            AddEndCap(verts, norms, uvs, trisSteel, centers[n - 1], rights[n - 1], ups[n - 1], false);

            // 3. Submesh 2: 两侧航海工业青绿加强饰带
            float trimOffset = OuterHalfW + 0.008f;
            AddStrip(verts, norms, uvs, trisTeal, centers, rights, ups, dists,
                -trimOffset, -0.085f, -trimOffset, -0.008f, Vector3.left, false, 1.0f);
            AddStrip(verts, norms, uvs, trisTeal, centers, rights, ups, dists,
                trimOffset, -0.008f, trimOffset, -0.085f, Vector3.right, false, 1.0f);

            mesh.subMeshCount = 3;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(trisBelt, 0);
            mesh.SetTriangles(trisSteel, 1);
            mesh.SetTriangles(trisTeal, 2);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddStrip(
            List<Vector3> verts,
            List<Vector3> norms,
            List<Vector2> uvs,
            List<int> tris,
            Vector3[] centers,
            Vector3[] rights,
            Vector3[] ups,
            float[] dists,
            float xA, float yA,
            float xB, float yB,
            Vector3 localNormalHint,
            bool isBeltUv,
            float uvScale)
        {
            int n = centers.Length;
            int baseIdx = verts.Count;

            for (int i = 0; i < n; i++)
            {
                Vector3 c = centers[i];
                Vector3 r = rights[i];
                Vector3 u = ups[i];

                Vector3 pA = c + r * xA + u * yA;
                Vector3 pB = c + r * xB + u * yB;

                Vector3 nrm = (r * localNormalHint.x + u * localNormalHint.y).normalized;
                if (nrm.sqrMagnitude < 0.01f) nrm = u;

                float v = dists[i] / uvScale;
                verts.Add(pA);
                verts.Add(pB);
                norms.Add(nrm);
                norms.Add(nrm);
                if (isBeltUv)
                {
                    uvs.Add(new Vector2(0f, v));
                    uvs.Add(new Vector2(1f, v));
                }
                else
                {
                    uvs.Add(new Vector2(0f, v));
                    uvs.Add(new Vector2(0.5f, v));
                }
            }

            // 验证几何绕序法线与期望法线 localNormalHint 同向，防止起止点顺序写反导致背面剔除
            // 在本地 (right, up, tan) 基下：Cross(tan, dx*right + dy*up) = (-dy)*right + dx*up
            Vector3 geomLocalNormal = new Vector3(-(yB - yA), xB - xA, 0f);
            bool flipWinding = Vector3.Dot(geomLocalNormal, localNormalHint) < 0f;

            for (int i = 0; i < n - 1; i++)
            {
                int i0 = baseIdx + i * 2;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                int i3 = i0 + 3;

                if (!flipWinding)
                {
                    tris.Add(i0);
                    tris.Add(i2);
                    tris.Add(i1);

                    tris.Add(i1);
                    tris.Add(i2);
                    tris.Add(i3);
                }
                else
                {
                    tris.Add(i0);
                    tris.Add(i1);
                    tris.Add(i2);

                    tris.Add(i1);
                    tris.Add(i3);
                    tris.Add(i2);
                }
            }
        }

        private static void AddEndCap(
            List<Vector3> verts,
            List<Vector3> norms,
            List<Vector2> uvs,
            List<int> tris,
            Vector3 center,
            Vector3 right,
            Vector3 up,
            bool isStart)
        {
            // 主槽钢端面 + 左右护栏端面全部封闭，确保任意视角无镂空
            AddEndCapQuad(verts, norms, uvs, tris, center, right, up, -OuterHalfW, OuterHalfW, FrameBotY, 0.0f, isStart);
            AddEndCapQuad(verts, norms, uvs, tris, center, right, up, -OuterHalfW, -InnerHalfW, 0.0f, RailTopY, isStart);
            AddEndCapQuad(verts, norms, uvs, tris, center, right, up, InnerHalfW, OuterHalfW, 0.0f, RailTopY, isStart);
        }

        private static void AddEndCapQuad(
            List<Vector3> verts,
            List<Vector3> norms,
            List<Vector2> uvs,
            List<int> tris,
            Vector3 center,
            Vector3 right,
            Vector3 up,
            float xMin, float xMax,
            float yMin, float yMax,
            bool isStart)
        {
            Vector3 fwd = Vector3.Cross(right, up).normalized;
            Vector3 nrm = isStart ? -fwd : fwd;
            int b = verts.Count;
            Vector3 p0 = center + right * xMin + up * yMin;
            Vector3 p1 = center + right * xMax + up * yMin;
            Vector3 p2 = center + right * xMax + up * yMax;
            Vector3 p3 = center + right * xMin + up * yMax;

            float uSpan = Mathf.Max(0.1f, (xMax - xMin) / (OuterHalfW * 2f));
            float vSpan = Mathf.Max(0.1f, (yMax - yMin) / 0.25f);
            verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
            norms.Add(nrm); norms.Add(nrm); norms.Add(nrm); norms.Add(nrm);
            uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(uSpan, 0f));
            uvs.Add(new Vector2(uSpan, vSpan)); uvs.Add(new Vector2(0f, vSpan));

            if (isStart)
            {
                tris.Add(b + 0); tris.Add(b + 3); tris.Add(b + 2);
                tris.Add(b + 0); tris.Add(b + 2); tris.Add(b + 1);
            }
            else
            {
                tris.Add(b + 0); tris.Add(b + 2); tris.Add(b + 3);
                tris.Add(b + 0); tris.Add(b + 1); tris.Add(b + 2);
            }
        }

        /// <summary>
        /// 在给定局部位置生成一座开放中空的 H 型工业支撑门架（双脚位于 ±0.34m，中部留空供甲板电缆自由穿行！）。
        /// </summary>
        public static void BuildSupportStanchion(
            Transform parent,
            Vector3 localBeltPos,
            Vector3 localTangent,
            float floorLocalY)
        {
            EnsureMaterials();
            float height = (localBeltPos.y + FrameBotY) - floorLocalY;
            if (height < 0.08f || height > 4.2f)
            {
                return;
            }

            Vector3 flatTan = new Vector3(localTangent.x, 0f, localTangent.z);
            if (flatTan.sqrMagnitude < 0.001f) flatTan = Vector3.forward;
            flatTan.Normalize();

            GameObject root = new GameObject("BeltStanchion");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(localBeltPos.x, floorLocalY, localBeltPos.z);
            root.transform.localRotation = Quaternion.LookRotation(flatTan, Vector3.up);

            int blockLayer = LayerMask.NameToLayer("Block");
            if (blockLayer < 0) blockLayer = 0;

            // 左右双立柱（±0.34m，中心完全留空让甲板电缆自由通行）
            for (int side = -1; side <= 1; side += 2)
            {
                float sx = side * 0.34f;
                // 漂流木垫脚
                CreateNoColliderPart("WoodPad", PrimitiveType.Cube, root.transform,
                    new Vector3(sx, 0.018f, 0f), new Vector3(0.16f, 0.036f, 0.16f), _woodMat);
                // 铸铁底座法兰
                CreateNoColliderPart("IronShoe", PrimitiveType.Cube, root.transform,
                    new Vector3(sx, 0.048f, 0f), new Vector3(0.12f, 0.024f, 0.12f), _ironMat);
                // 槽钢立柱
                float legH = Mathf.Max(0.05f, height - 0.05f);
                CreateNoColliderPart("SteelLeg", PrimitiveType.Cube, root.transform,
                    new Vector3(sx, 0.05f + legH * 0.5f, 0f), new Vector3(0.064f, legH, 0.064f), _steelMat);

                // 立柱实体碰撞箱（底部抬高至 Y >= 0.14m 以上，避开地面 4cm 电缆，同时真实阻挡角色穿柱）
                float colMinY = 0.14f;
                float colH = height - colMinY;
                if (colH > 0.08f)
                {
                    GameObject legColObj = new GameObject(side < 0 ? "StanchionLegCol_L" : "StanchionLegCol_R");
                    legColObj.transform.SetParent(root.transform, false);
                    legColObj.layer = blockLayer;
                    BoxCollider legCol = legColObj.AddComponent<BoxCollider>();
                    legCol.isTrigger = false;
                    legCol.center = new Vector3(sx, colMinY + colH * 0.5f, 0f);
                    legCol.size = new Vector3(0.08f, colH, 0.08f);
                }
            }

            // 高位横梁（位于 Y >= 0.22m 以上，彻底避开甲板 4cm 电缆接线盒！）
            if (height > 0.30f)
            {
                CreateNoColliderPart("CrossBarTop", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, height - 0.04f, 0f), new Vector3(0.64f, 0.045f, 0.045f), _steelMat);
            }
            if (height > 0.48f)
            {
                CreateNoColliderPart("CrossBarMid", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, Mathf.Max(0.24f, height * 0.42f), 0f), new Vector3(0.64f, 0.040f, 0.040f), _steelMat);
            }
        }

        private static void CreateNoColliderPart(string name, PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }
    }
}
