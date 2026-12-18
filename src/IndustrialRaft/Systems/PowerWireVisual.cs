using System.Collections.Generic;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 单条电线的 3D 实体管状建模组件：
    /// 1. 使用程序化 3D 圆柱管状 Mesh（受光照与阴影）替代平面 LineRenderer；
    /// 2. 两端电极处生成铜质接线端子，红（+）/ 蓝（-）双极线平滑并拢并钻入黑色分线套管；
    /// 3. 黑色分线套管将正负极两线与黑色主电缆在视觉与几何上严丝合缝地合并为一体。
    /// </summary>
    public class PowerWireVisual : MonoBehaviour
    {
        private const int TubeRadialSegments = 8;
        private const int LeadCurveSegments = 10;
        private const int MainCableSegments = 22;

        private const float LeadRadius = 0.0095f;
        private const float MainCableRadius = 0.0185f;
        private const float SleeveRadius = 0.025f;
        private const float SleeveLength = 0.078f;

        private static Material _blackMat;
        private static Material _sleeveMat;
        private static Material _redMat;
        private static Material _blueMat;
        private static Material _copperMat;
        private static Material _previewValidMat;
        private static Material _previewAimMat;

        private MeshFilter _redLeadAFilter;
        private MeshFilter _blueLeadAFilter;
        private MeshFilter _redLeadBFilter;
        private MeshFilter _blueLeadBFilter;
        private MeshFilter _mainCableFilter;

        private MeshRenderer _redLeadARend;
        private MeshRenderer _blueLeadARend;
        private MeshRenderer _redLeadBRend;
        private MeshRenderer _blueLeadBRend;
        private MeshRenderer _mainCableRend;

        private Transform _sleeveA;
        private Transform _sleeveB;
        private Transform _lugRedA;
        private Transform _lugBlueA;
        private Transform _lugRedB;
        private Transform _lugBlueB;

        private MeshRenderer _sleeveARend;
        private MeshRenderer _sleeveBRend;
        private MeshRenderer _lugRedARend;
        private MeshRenderer _lugBlueARend;
        private MeshRenderer _lugRedBRend;
        private MeshRenderer _lugBlueBRend;

        private PowerEndpoint _endpointA;
        private PowerEndpoint _endpointB;
        private bool _isPreview;

        private Vector3 _lastLocalRedA;
        private Vector3 _lastLocalBlueA;
        private Vector3 _lastLocalJuncA;
        private Vector3 _lastLocalRedB;
        private Vector3 _lastLocalBlueB;
        private Vector3 _lastLocalJuncB;
        private bool _hasBuiltOnce;

        private static void EnsureMaterials()
        {
            if (_blackMat == null)
            {
                _blackMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cable_Black", new Color(0.11f, 0.12f, 0.13f, 1f), 0.08f, 0.38f, Color.black);
            }
            if (_sleeveMat == null)
            {
                _sleeveMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cable_Sleeve", new Color(0.06f, 0.07f, 0.08f, 1f), 0.12f, 0.45f, Color.black);
            }
            if (_redMat == null)
            {
                _redMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cable_Red", new Color(0.88f, 0.15f, 0.15f, 1f), 0.08f, 0.42f, Color.black);
            }
            if (_blueMat == null)
            {
                _blueMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cable_Blue", new Color(0.14f, 0.44f, 0.94f, 1f), 0.08f, 0.42f, Color.black);
            }
            if (_copperMat == null)
            {
                _copperMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cable_Copper", new Color(0.90f, 0.54f, 0.22f, 1f), 0.85f, 0.72f, Color.black);
            }
            if (_previewValidMat == null)
            {
                _previewValidMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cable_PreviewValid", new Color(0.18f, 0.95f, 0.45f, 1f), 0.10f, 0.50f, new Color(0.10f, 0.55f, 0.25f, 1f));
            }
            if (_previewAimMat == null)
            {
                _previewAimMat = ProceduralAssetFactory.CreateSolidMaterial("IR_Cable_PreviewAim", new Color(0.95f, 0.72f, 0.16f, 1f), 0.10f, 0.50f, new Color(0.55f, 0.40f, 0.08f, 1f));
            }
        }

        public static PowerWireVisual CreatePermanent(Transform parent, PowerEndpoint a, PowerEndpoint b)
        {
            EnsureMaterials();
            GameObject go = new GameObject("IR_PowerWire");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
            }

            PowerWireVisual visual = go.AddComponent<PowerWireVisual>();
            visual._endpointA = a;
            visual._endpointB = b;
            visual._isPreview = false;
            visual.InitializeParts(false);
            visual.UpdateGeometry(true);
            return visual;
        }

        public static PowerWireVisual CreatePreview(Transform parent)
        {
            EnsureMaterials();
            GameObject go = new GameObject("IR_PowerWire_Preview");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
            }

            PowerWireVisual visual = go.AddComponent<PowerWireVisual>();
            visual._isPreview = true;
            visual.InitializeParts(true);
            go.SetActive(false);
            return visual;
        }

        private void InitializeParts(bool preview)
        {
            CreateTubePart("LeadA_Red", preview ? _previewAimMat : _redMat, out _redLeadAFilter, out _redLeadARend);
            CreateTubePart("LeadA_Blue", preview ? _previewAimMat : _blueMat, out _blueLeadAFilter, out _blueLeadARend);
            CreateTubePart("LeadB_Red", preview ? _previewAimMat : _redMat, out _redLeadBFilter, out _redLeadBRend);
            CreateTubePart("LeadB_Blue", preview ? _previewAimMat : _blueMat, out _blueLeadBFilter, out _blueLeadBRend);
            CreateTubePart("MainCable_Black", preview ? _previewAimMat : _blackMat, out _mainCableFilter, out _mainCableRend);

            _sleeveA = CreateCylinderPart("JunctionSleeve_A", preview ? _previewAimMat : _sleeveMat, SleeveRadius, SleeveLength, out _sleeveARend);
            _sleeveB = CreateCylinderPart("JunctionSleeve_B", preview ? _previewAimMat : _sleeveMat, SleeveRadius, SleeveLength, out _sleeveBRend);

            _lugRedA = CreateCylinderPart("TerminalLug_RedA", preview ? _previewAimMat : _copperMat, 0.015f, 0.032f, out _lugRedARend);
            _lugBlueA = CreateCylinderPart("TerminalLug_BlueA", preview ? _previewAimMat : _copperMat, 0.015f, 0.032f, out _lugBlueARend);
            _lugRedB = CreateCylinderPart("TerminalLug_RedB", preview ? _previewAimMat : _copperMat, 0.015f, 0.032f, out _lugRedBRend);
            _lugBlueB = CreateCylinderPart("TerminalLug_BlueB", preview ? _previewAimMat : _copperMat, 0.015f, 0.032f, out _lugBlueBRend);
        }

        private void CreateTubePart(string childName, Material mat, out MeshFilter mf, out MeshRenderer mr)
        {
            GameObject child = new GameObject(childName);
            child.transform.SetParent(transform, false);
            child.transform.localPosition = Vector3.zero;
            child.transform.localRotation = Quaternion.identity;
            child.transform.localScale = Vector3.one;

            mf = child.AddComponent<MeshFilter>();
            mf.sharedMesh = new Mesh();
            mf.sharedMesh.name = childName + "_Mesh";

            mr = child.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
        }

        private Transform CreateCylinderPart(string childName, Material mat, float radius, float length, out MeshRenderer mr)
        {
            GameObject child = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            child.name = childName;
            child.transform.SetParent(transform, false);
            // Unity 默认 Cylinder 高度为 2、直径为 1，按半径和长度缩放
            child.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);

            Collider col = child.GetComponent<Collider>();
            if (col != null)
            {
                DestroyImmediate(col);
            }

            mr = child.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                mr.receiveShadows = true;
            }
            return child.transform;
        }

        private void OnDestroy()
        {
            DestroyMesh(_redLeadAFilter);
            DestroyMesh(_blueLeadAFilter);
            DestroyMesh(_redLeadBFilter);
            DestroyMesh(_blueLeadBFilter);
            DestroyMesh(_mainCableFilter);
        }

        private static void DestroyMesh(MeshFilter mf)
        {
            if (mf != null && mf.sharedMesh != null)
            {
                Destroy(mf.sharedMesh);
            }
        }

        private void LateUpdate()
        {
            if (!_isPreview)
            {
                UpdateGeometry(false);
            }
        }

        public void UpdateGeometry(bool forceRebuild)
        {
            if (!_endpointA.IsValid || !_endpointB.IsValid)
            {
                return;
            }

            Vector3 wRedA, wBlueA, wJuncA;
            Vector3 wRedB, wBlueB, wJuncB;
            _endpointA.GetTerminalPositions(out wRedA, out wBlueA, out wJuncA);
            _endpointB.GetTerminalPositions(out wRedB, out wBlueB, out wJuncB);

            Vector3 redA = transform.InverseTransformPoint(wRedA);
            Vector3 blueA = transform.InverseTransformPoint(wBlueA);
            Vector3 juncA = transform.InverseTransformPoint(wJuncA);
            Vector3 redB = transform.InverseTransformPoint(wRedB);
            Vector3 blueB = transform.InverseTransformPoint(wBlueB);
            Vector3 juncB = transform.InverseTransformPoint(wJuncB);

            // 若端点在本地坐标系（lockedPivot）下未移动，跳过网格重建以节省性能
            if (!forceRebuild && _hasBuiltOnce
                && (redA - _lastLocalRedA).sqrMagnitude < 0.000004f
                && (blueA - _lastLocalBlueA).sqrMagnitude < 0.000004f
                && (juncA - _lastLocalJuncA).sqrMagnitude < 0.000004f
                && (redB - _lastLocalRedB).sqrMagnitude < 0.000004f
                && (blueB - _lastLocalBlueB).sqrMagnitude < 0.000004f
                && (juncB - _lastLocalJuncB).sqrMagnitude < 0.000004f)
            {
                return;
            }

            _lastLocalRedA = redA;
            _lastLocalBlueA = blueA;
            _lastLocalJuncA = juncA;
            _lastLocalRedB = redB;
            _lastLocalBlueB = blueB;
            _lastLocalJuncB = juncB;
            _hasBuiltOnce = true;

            SetEndBVisible(true);
            BuildFullCableGeometry(redA, blueA, juncA, redB, blueB, juncB, true);
        }

        public void UpdatePreview(PowerEndpoint startEndpoint, PowerEndpoint? hoverEndpoint, Vector3 fallbackWorldPoint, bool validTarget)
        {
            if (!startEndpoint.IsValid)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            ApplyPreviewMaterial(validTarget ? _previewValidMat : _previewAimMat);

            Vector3 wRedA, wBlueA, wJuncA;
            startEndpoint.GetTerminalPositions(out wRedA, out wBlueA, out wJuncA);

            Vector3 redA = transform.InverseTransformPoint(wRedA);
            Vector3 blueA = transform.InverseTransformPoint(wBlueA);
            Vector3 juncA = transform.InverseTransformPoint(wJuncA);

            if (hoverEndpoint.HasValue && hoverEndpoint.Value.IsValid && !hoverEndpoint.Value.Equals(startEndpoint))
            {
                Vector3 wRedB, wBlueB, wJuncB;
                hoverEndpoint.Value.GetTerminalPositions(out wRedB, out wBlueB, out wJuncB);
                Vector3 redB = transform.InverseTransformPoint(wRedB);
                Vector3 blueB = transform.InverseTransformPoint(wBlueB);
                Vector3 juncB = transform.InverseTransformPoint(wJuncB);

                SetEndBVisible(true);
                BuildFullCableGeometry(redA, blueA, juncA, redB, blueB, juncB, true);
            }
            else
            {
                Vector3 targetLocal = transform.InverseTransformPoint(fallbackWorldPoint);
                SetEndBVisible(false);
                BuildFullCableGeometry(redA, blueA, juncA, targetLocal, targetLocal, targetLocal, false);
            }
        }

        private void ApplyPreviewMaterial(Material mat)
        {
            if (_redLeadARend != null) _redLeadARend.sharedMaterial = mat;
            if (_blueLeadARend != null) _blueLeadARend.sharedMaterial = mat;
            if (_redLeadBRend != null) _redLeadBRend.sharedMaterial = mat;
            if (_blueLeadBRend != null) _blueLeadBRend.sharedMaterial = mat;
            if (_mainCableRend != null) _mainCableRend.sharedMaterial = mat;
            if (_sleeveARend != null) _sleeveARend.sharedMaterial = mat;
            if (_sleeveBRend != null) _sleeveBRend.sharedMaterial = mat;
            if (_lugRedARend != null) _lugRedARend.sharedMaterial = mat;
            if (_lugBlueARend != null) _lugBlueARend.sharedMaterial = mat;
            if (_lugRedBRend != null) _lugRedBRend.sharedMaterial = mat;
            if (_lugBlueBRend != null) _lugBlueBRend.sharedMaterial = mat;
        }

        private void SetEndBVisible(bool visible)
        {
            if (_redLeadBRend != null) _redLeadBRend.enabled = visible;
            if (_blueLeadBRend != null) _blueLeadBRend.enabled = visible;
            if (_sleeveB != null) _sleeveB.gameObject.SetActive(visible);
            if (_lugRedB != null) _lugRedB.gameObject.SetActive(visible);
            if (_lugBlueB != null) _lugBlueB.gameObject.SetActive(visible);
        }

        private void BuildFullCableGeometry(
            Vector3 redA, Vector3 blueA, Vector3 juncA,
            Vector3 redB, Vector3 blueB, Vector3 juncB,
            bool hasEndB)
        {
            Vector3 midA = (redA + blueA) * 0.5f;
            Vector3 dirA = (juncA - midA);
            dirA = dirA.sqrMagnitude > 0.0001f ? dirA.normalized : Vector3.down;

            Vector3 dirB = Vector3.down;
            if (hasEndB)
            {
                Vector3 midB = (redB + blueB) * 0.5f;
                dirB = (juncB - midB);
                dirB = dirB.sqrMagnitude > 0.0001f ? dirB.normalized : Vector3.down;
            }

            // 1. 放置 A 端分线套管与铜质电极端子
            PlaceSleeve(_sleeveA, juncA, dirA);
            PlaceLug(_lugRedA, redA, (juncA - redA).normalized);
            PlaceLug(_lugBlueA, blueA, (juncA - blueA).normalized);

            // 红/蓝两线从电极出发，沿平滑三次贝塞尔曲线并拢并深入分线套管内部（juncA + dirA * 0.015f），确保与黑线严丝合缝合并
            Vector3 mergeA = juncA + dirA * 0.015f;
            List<Vector3> ptsRedA = SampleLeadCurve(redA, mergeA, dirA, LeadCurveSegments);
            List<Vector3> ptsBlueA = SampleLeadCurve(blueA, mergeA, dirA, LeadCurveSegments);
            BuildTubeMesh(_redLeadAFilter.sharedMesh, ptsRedA, LeadRadius, TubeRadialSegments);
            BuildTubeMesh(_blueLeadAFilter.sharedMesh, ptsBlueA, LeadRadius, TubeRadialSegments);

            // 2. B 端分线套管与电极端子
            Vector3 cableEndB = juncB;
            if (hasEndB)
            {
                PlaceSleeve(_sleeveB, juncB, dirB);
                PlaceLug(_lugRedB, redB, (juncB - redB).normalized);
                PlaceLug(_lugBlueB, blueB, (juncB - blueB).normalized);

                Vector3 mergeB = juncB + dirB * 0.015f;
                List<Vector3> ptsRedB = SampleLeadCurve(redB, mergeB, dirB, LeadCurveSegments);
                List<Vector3> ptsBlueB = SampleLeadCurve(blueB, mergeB, dirB, LeadCurveSegments);
                BuildTubeMesh(_redLeadBFilter.sharedMesh, ptsRedB, LeadRadius, TubeRadialSegments);
                BuildTubeMesh(_blueLeadBFilter.sharedMesh, ptsBlueB, LeadRadius, TubeRadialSegments);
                cableEndB = juncB;
            }

            // 3. 黑色主电缆：直接从 A 端分线套管中心出发，平滑过渡到 B 端分线套管中心
            List<Vector3> mainPts = SampleMainCableCurve(juncA, dirA, cableEndB, hasEndB ? dirB : (juncA - cableEndB).normalized, MainCableSegments);
            BuildTubeMesh(_mainCableFilter.sharedMesh, mainPts, MainCableRadius, TubeRadialSegments);
        }

        private static void PlaceSleeve(Transform sleeve, Vector3 position, Vector3 axisDir)
        {
            if (sleeve == null)
            {
                return;
            }
            sleeve.localPosition = position;
            sleeve.localRotation = Quaternion.FromToRotation(Vector3.up, axisDir.sqrMagnitude > 0.0001f ? axisDir.normalized : Vector3.down);
        }

        private static void PlaceLug(Transform lug, Vector3 position, Vector3 axisDir)
        {
            if (lug == null)
            {
                return;
            }
            lug.localPosition = position;
            lug.localRotation = Quaternion.FromToRotation(Vector3.up, axisDir.sqrMagnitude > 0.0001f ? axisDir.normalized : Vector3.down);
        }

        /// <summary>
        /// 三次贝塞尔曲线：红/蓝引线在电极处自然伸出，并在进入黑色分线套管前平滑并拢至与套管轴线平行。
        /// </summary>
        private static List<Vector3> SampleLeadCurve(Vector3 start, Vector3 mergePoint, Vector3 sleeveDir, int segments)
        {
            List<Vector3> pts = new List<Vector3>(segments + 1);
            float len = Vector3.Distance(start, mergePoint);
            Vector3 p0 = start;
            Vector3 p3 = mergePoint;
            // 控制点1：沿电极向下/外略微伸出
            Vector3 p1 = Vector3.Lerp(start, mergePoint, 0.38f) + sleeveDir * (len * 0.12f);
            // 控制点2：严格落在分线套管轴线的反向延长线上，使红蓝线在进入套管前贴合并拢
            Vector3 p2 = mergePoint - sleeveDir * Mathf.Min(len * 0.48f, 0.09f);

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                pts.Add(EvaluateCubicBezier(p0, p1, p2, p3, t));
            }
            return pts;
        }

        /// <summary>
        /// 黑色主电缆曲线：首尾切线顺着分线套管轴线伸出，中段叠加自然重力下垂。
        /// </summary>
        private static List<Vector3> SampleMainCableCurve(Vector3 start, Vector3 startDir, Vector3 end, Vector3 endDir, int segments)
        {
            List<Vector3> pts = new List<Vector3>(segments + 1);
            float dist = Vector3.Distance(start, end);
            float handleLen = Mathf.Clamp(dist * 0.22f, 0.08f, 0.45f);
            float sag = Mathf.Clamp(dist * 0.18f, 0.07f, 0.65f);

            Vector3 p0 = start;
            Vector3 p1 = start + startDir * handleLen;
            Vector3 p2 = end + endDir * handleLen;
            Vector3 p3 = end;

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                Vector3 pt = EvaluateCubicBezier(p0, p1, p2, p3, t);
                // 叠加额外重力悬垂（两端为 0，中点最大）
                pt.y -= 4f * t * (1f - t) * sag;
                pts.Add(pt);
            }
            return pts;
        }

        private static Vector3 EvaluateCubicBezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float u = 1f - t;
            float tt = t * t;
            float uu = u * u;
            return (uu * u * p0) + (3f * uu * t * p1) + (3f * u * tt * p2) + (tt * t * p3);
        }

        /// <summary>
        /// 沿空间点集生成连续无扭转的 3D 圆柱管状 Mesh（Parallel Transport Frame + 首尾封口）。
        /// </summary>
        private static void BuildTubeMesh(Mesh mesh, List<Vector3> points, float radius, int radialSegments)
        {
            if (mesh == null || points == null || points.Count < 2)
            {
                return;
            }

            int ringCount = points.Count;
            int vertsPerRing = radialSegments + 1;
            int sideVertCount = ringCount * vertsPerRing;
            int totalVertCount = sideVertCount + 2; // 额外 2 个中心顶点用于首尾封口

            Vector3[] vertices = new Vector3[totalVertCount];
            Vector3[] normals = new Vector3[totalVertCount];
            Vector2[] uvs = new Vector2[totalVertCount];

            Vector3 prevTangent = (points[1] - points[0]).normalized;
            if (prevTangent.sqrMagnitude < 0.0001f)
            {
                prevTangent = Vector3.forward;
            }

            Vector3 upRef = Mathf.Abs(Vector3.Dot(prevTangent, Vector3.up)) > 0.92f ? Vector3.right : Vector3.up;
            Vector3 normal = Vector3.Cross(prevTangent, upRef).normalized;
            Vector3 binormal = Vector3.Cross(prevTangent, normal).normalized;

            for (int i = 0; i < ringCount; i++)
            {
                Vector3 tangent;
                if (i == 0)
                {
                    tangent = (points[1] - points[0]).normalized;
                }
                else if (i == ringCount - 1)
                {
                    tangent = (points[i] - points[i - 1]).normalized;
                }
                else
                {
                    tangent = (points[i + 1] - points[i - 1]).normalized;
                }

                if (tangent.sqrMagnitude < 0.0001f)
                {
                    tangent = prevTangent;
                }

                if (i > 0)
                {
                    Quaternion rot = Quaternion.FromToRotation(prevTangent, tangent);
                    normal = (rot * normal).normalized;
                    binormal = Vector3.Cross(tangent, normal).normalized;
                }
                prevTangent = tangent;

                float vCoord = (float)i / (ringCount - 1);
                for (int j = 0; j <= radialSegments; j++)
                {
                    float uCoord = (float)j / radialSegments;
                    float angle = uCoord * Mathf.PI * 2f;
                    Vector3 radialDir = (Mathf.Cos(angle) * normal) + (Mathf.Sin(angle) * binormal);

                    int idx = i * vertsPerRing + j;
                    vertices[idx] = points[i] + radialDir * radius;
                    normals[idx] = radialDir;
                    uvs[idx] = new Vector2(uCoord, vCoord);
                }
            }

            // 首尾封口中心点
            int startCapCenterIdx = sideVertCount;
            int endCapCenterIdx = sideVertCount + 1;
            Vector3 startTan = (points[1] - points[0]).normalized;
            Vector3 endTan = (points[ringCount - 1] - points[ringCount - 2]).normalized;

            vertices[startCapCenterIdx] = points[0];
            normals[startCapCenterIdx] = -startTan;
            uvs[startCapCenterIdx] = new Vector2(0.5f, 0f);

            vertices[endCapCenterIdx] = points[ringCount - 1];
            normals[endCapCenterIdx] = endTan;
            uvs[endCapCenterIdx] = new Vector2(0.5f, 1f);

            int sideTriCount = (ringCount - 1) * radialSegments * 2;
            int capTriCount = radialSegments * 2;
            int[] triangles = new int[(sideTriCount + capTriCount) * 3];
            int tIdx = 0;

            // 管壁三角形
            for (int i = 0; i < ringCount - 1; i++)
            {
                for (int j = 0; j < radialSegments; j++)
                {
                    int cur = i * vertsPerRing + j;
                    int next = (i + 1) * vertsPerRing + j;

                    triangles[tIdx++] = cur;
                    triangles[tIdx++] = next;
                    triangles[tIdx++] = cur + 1;

                    triangles[tIdx++] = cur + 1;
                    triangles[tIdx++] = next;
                    triangles[tIdx++] = next + 1;
                }
            }

            // 起点封口
            for (int j = 0; j < radialSegments; j++)
            {
                triangles[tIdx++] = startCapCenterIdx;
                triangles[tIdx++] = j + 1;
                triangles[tIdx++] = j;
            }

            // 终点封口
            int lastRingOffset = (ringCount - 1) * vertsPerRing;
            for (int j = 0; j < radialSegments; j++)
            {
                triangles[tIdx++] = endCapCenterIdx;
                triangles[tIdx++] = lastRingOffset + j;
                triangles[tIdx++] = lastRingOffset + j + 1;
            }

            mesh.Clear();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }
    }
}
