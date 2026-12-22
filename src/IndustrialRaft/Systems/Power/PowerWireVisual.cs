using System.Collections.Generic;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 末端电缆连接头的 3D 实体管状建模组件：
    /// 1. 仅在电池座 / 发电机端生成红（+）/ 蓝（-）双极接线夹 + 黑色分线套管；
    /// 2. 甲板电缆接线盒端以黑色密封套管直连盒顶；
    /// 3. 主电缆采用防穿板安全弧线，绝不向下穿模到楼下甲板。
    /// </summary>
    public class PowerWireVisual : MonoBehaviour
    {
        private const int TubeRadialSegments = 8;
        private const int LeadCurveSegments = 10;
        private const int MainCableSegments = 20;

        private const float LeadRadius = 0.0075f;
        private const float MainCableRadius = 0.0145f;
        private const float SleeveRadius = 0.020f;
        private const float SleeveLength = 0.056f;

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

        private Vector3 _lastLocalJuncA;
        private Vector3 _lastLocalJuncB;
        private bool _hasBuiltOnce;
        private List<Vector3> _cachedMainPts;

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
            GameObject go = new GameObject("IR_PowerConnector");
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
            GameObject go = new GameObject("IR_PowerConnector_Preview");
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

            _lugRedA = CreateCylinderPart("TerminalLug_RedA", preview ? _previewAimMat : _copperMat, 0.015f, 0.028f, out _lugRedARend);
            _lugBlueA = CreateCylinderPart("TerminalLug_BlueA", preview ? _previewAimMat : _copperMat, 0.015f, 0.028f, out _lugBlueARend);
            _lugRedB = CreateCylinderPart("TerminalLug_RedB", preview ? _previewAimMat : _copperMat, 0.015f, 0.028f, out _lugRedBRend);
            _lugBlueB = CreateCylinderPart("TerminalLug_BlueB", preview ? _previewAimMat : _copperMat, 0.015f, 0.028f, out _lugBlueBRend);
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

            Vector3 centerA = _endpointA.GetWorldCenter();
            Vector3 centerB = _endpointB.GetWorldCenter();

            Vector3 wRedA, wBlueA, wJuncA, wExitA;
            Vector3 wRedB, wBlueB, wJuncB, wExitB;
            _endpointA.GetTerminalPositions(centerB, out wRedA, out wBlueA, out wJuncA, out wExitA);
            _endpointB.GetTerminalPositions(centerA, out wRedB, out wBlueB, out wJuncB, out wExitB);

            Vector3 redA = transform.InverseTransformPoint(wRedA);
            Vector3 blueA = transform.InverseTransformPoint(wBlueA);
            Vector3 juncA = transform.InverseTransformPoint(wJuncA);
            Vector3 exitA = transform.InverseTransformDirection(wExitA).normalized;

            Vector3 redB = transform.InverseTransformPoint(wRedB);
            Vector3 blueB = transform.InverseTransformPoint(wBlueB);
            Vector3 juncB = transform.InverseTransformPoint(wJuncB);
            Vector3 exitB = transform.InverseTransformDirection(wExitB).normalized;

            if (!forceRebuild && _hasBuiltOnce
                && (juncA - _lastLocalJuncA).sqrMagnitude < 0.000004f
                && (juncB - _lastLocalJuncB).sqrMagnitude < 0.000004f)
            {
                return;
            }

            _lastLocalJuncA = juncA;
            _lastLocalJuncB = juncB;
            _hasBuiltOnce = true;

            BuildFullCableGeometry(
                _endpointA.HasDualLeads, _endpointA.Kind != PowerEndpointKind.Battery, redA, blueA, juncA, exitA,
                true, _endpointB.HasDualLeads, _endpointB.Kind != PowerEndpointKind.Battery, redB, blueB, juncB, exitB);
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

            Vector3 targetRef = (hoverEndpoint.HasValue && hoverEndpoint.Value.IsValid && !hoverEndpoint.Value.Equals(startEndpoint))
                ? hoverEndpoint.Value.GetWorldCenter()
                : fallbackWorldPoint;

            Vector3 wRedA, wBlueA, wJuncA, wExitA;
            startEndpoint.GetTerminalPositions(targetRef, out wRedA, out wBlueA, out wJuncA, out wExitA);

            Vector3 redA = transform.InverseTransformPoint(wRedA);
            Vector3 blueA = transform.InverseTransformPoint(wBlueA);
            Vector3 juncA = transform.InverseTransformPoint(wJuncA);
            Vector3 exitA = transform.InverseTransformDirection(wExitA).normalized;

            if (hoverEndpoint.HasValue && hoverEndpoint.Value.IsValid && !hoverEndpoint.Value.Equals(startEndpoint))
            {
                Vector3 wRedB, wBlueB, wJuncB, wExitB;
                hoverEndpoint.Value.GetTerminalPositions(startEndpoint.GetWorldCenter(), out wRedB, out wBlueB, out wJuncB, out wExitB);
                Vector3 redB = transform.InverseTransformPoint(wRedB);
                Vector3 blueB = transform.InverseTransformPoint(wBlueB);
                Vector3 juncB = transform.InverseTransformPoint(wJuncB);
                Vector3 exitB = transform.InverseTransformDirection(wExitB).normalized;

                BuildFullCableGeometry(
                    startEndpoint.HasDualLeads, startEndpoint.Kind != PowerEndpointKind.Battery, redA, blueA, juncA, exitA,
                    true, hoverEndpoint.Value.HasDualLeads, hoverEndpoint.Value.Kind != PowerEndpointKind.Battery, redB, blueB, juncB, exitB);
            }
            else
            {
                Vector3 targetLocal = transform.InverseTransformPoint(fallbackWorldPoint);
                Vector3 fallbackDir = (juncA - targetLocal).sqrMagnitude > 0.0001f ? (juncA - targetLocal).normalized : Vector3.up;
                BuildFullCableGeometry(
                    startEndpoint.HasDualLeads, startEndpoint.Kind != PowerEndpointKind.Battery, redA, blueA, juncA, exitA,
                    false, false, false, targetLocal, targetLocal, targetLocal, fallbackDir);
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

        private void BuildFullCableGeometry(
            bool dualLeadsA, bool showLugsA, Vector3 redA, Vector3 blueA, Vector3 juncA, Vector3 exitA,
            bool hasEndB, bool dualLeadsB, bool showLugsB, Vector3 redB, Vector3 blueB, Vector3 juncB, Vector3 exitB)
        {
            // A 端
            PlaceCylinder(_sleeveA, juncA, exitA);
            SetDualEndVisible(true, dualLeadsA, showLugsA);
            if (dualLeadsA)
            {
                if (showLugsA)
                {
                    PlaceCylinder(_lugRedA, redA, Vector3.up);
                    PlaceCylinder(_lugBlueA, blueA, Vector3.up);
                }

                Vector3 mergeA = juncA + exitA * 0.015f;
                BuildTubeMesh(_redLeadAFilter.sharedMesh, SampleLeadCurve(redA, mergeA, exitA, LeadCurveSegments), LeadRadius, TubeRadialSegments);
                BuildTubeMesh(_blueLeadAFilter.sharedMesh, SampleLeadCurve(blueA, mergeA, exitA, LeadCurveSegments), LeadRadius, TubeRadialSegments);
            }

            // B 端
            if (_sleeveB != null) _sleeveB.gameObject.SetActive(hasEndB);
            SetDualEndVisible(false, hasEndB && dualLeadsB, hasEndB && dualLeadsB && showLugsB);
            if (hasEndB)
            {
                PlaceCylinder(_sleeveB, juncB, exitB);
                if (dualLeadsB)
                {
                    if (showLugsB)
                    {
                        PlaceCylinder(_lugRedB, redB, Vector3.up);
                        PlaceCylinder(_lugBlueB, blueB, Vector3.up);
                    }

                    Vector3 mergeB = juncB + exitB * 0.015f;
                    BuildTubeMesh(_redLeadBFilter.sharedMesh, SampleLeadCurve(redB, mergeB, exitB, LeadCurveSegments), LeadRadius, TubeRadialSegments);
                    BuildTubeMesh(_blueLeadBFilter.sharedMesh, SampleLeadCurve(blueB, mergeB, exitB, LeadCurveSegments), LeadRadius, TubeRadialSegments);
                }
            }

            // 黑色主电缆：防穿板安全弧线（保证不掉到甲板下方）
            List<Vector3> mainPts = SampleSafeBridgeCurve(juncA, exitA, juncB, exitB, MainCableSegments);
            _cachedMainPts = mainPts;
            BuildTubeMesh(_mainCableFilter.sharedMesh, mainPts, MainCableRadius, TubeRadialSegments);
        }

        /// <summary>
        /// 检测视线射线是否命中该悬空连接线（用于万用表对着飞线测电，无需额外物理碰撞体）。
        /// </summary>
        public bool TryHitRay(Ray ray, float maxRayDist, float hitRadius, out float rayDist)
        {
            rayDist = float.MaxValue;
            if (_isPreview || _cachedMainPts == null || _cachedMainPts.Count < 2)
            {
                return false;
            }

            float hitRadiusSq = hitRadius * hitRadius;
            bool hit = false;
            Vector3 prevWorld = transform.TransformPoint(_cachedMainPts[0]);
            for (int i = 1; i < _cachedMainPts.Count; i++)
            {
                Vector3 currWorld = transform.TransformPoint(_cachedMainPts[i]);
                float segDistSq;
                float tRay;
                if (RaySegmentClosestDistanceSq(ray, prevWorld, currWorld, maxRayDist, out segDistSq, out tRay))
                {
                    if (segDistSq <= hitRadiusSq && tRay < rayDist)
                    {
                        rayDist = tRay;
                        hit = true;
                    }
                }
                prevWorld = currWorld;
            }
            return hit;
        }

        private static bool RaySegmentClosestDistanceSq(
            Ray ray, Vector3 segA, Vector3 segB, float maxRayDist, out float distSq, out float rayT)
        {
            Vector3 u = ray.direction;
            Vector3 v = segB - segA;
            Vector3 w = ray.origin - segA;
            float a = Vector3.Dot(u, u);
            float b = Vector3.Dot(u, v);
            float c = Vector3.Dot(v, v);
            float d = Vector3.Dot(u, w);
            float e = Vector3.Dot(v, w);
            float denom = a * c - b * b;

            float sc;
            float tc;
            if (denom < 1e-6f)
            {
                sc = 0f;
                tc = c > 1e-6f ? Mathf.Clamp01(e / c) : 0f;
            }
            else
            {
                sc = (b * e - c * d) / denom;
                tc = (a * e - b * d) / denom;
                if (sc < 0f)
                {
                    sc = 0f;
                    tc = c > 1e-6f ? Mathf.Clamp01(e / c) : 0f;
                }
                else if (sc > maxRayDist)
                {
                    sc = maxRayDist;
                    tc = c > 1e-6f ? Mathf.Clamp01((e + b * sc) / c) : 0f;
                }
                else
                {
                    if (tc < 0f)
                    {
                        tc = 0f;
                        sc = Mathf.Clamp(-d / a, 0f, maxRayDist);
                    }
                    else if (tc > 1f)
                    {
                        tc = 1f;
                        sc = Mathf.Clamp((b - d) / a, 0f, maxRayDist);
                    }
                }
            }

            Vector3 pRay = ray.origin + u * sc;
            Vector3 pSeg = segA + v * tc;
            distSq = (pRay - pSeg).sqrMagnitude;
            rayT = sc;
            return sc >= 0f && sc <= maxRayDist;
        }

        private void SetDualEndVisible(bool isEndA, bool visible, bool showLugs)
        {
            if (isEndA)
            {
                if (_redLeadARend != null) _redLeadARend.enabled = visible;
                if (_blueLeadARend != null) _blueLeadARend.enabled = visible;
                if (_lugRedA != null) _lugRedA.gameObject.SetActive(visible && showLugs);
                if (_lugBlueA != null) _lugBlueA.gameObject.SetActive(visible && showLugs);
            }
            else
            {
                if (_redLeadBRend != null) _redLeadBRend.enabled = visible;
                if (_blueLeadBRend != null) _blueLeadBRend.enabled = visible;
                if (_lugRedB != null) _lugRedB.gameObject.SetActive(visible && showLugs);
                if (_lugBlueB != null) _lugBlueB.gameObject.SetActive(visible && showLugs);
            }
        }

        private static void PlaceCylinder(Transform t, Vector3 position, Vector3 axisDir)
        {
            if (t == null) return;
            t.localPosition = position;
            t.localRotation = Quaternion.FromToRotation(Vector3.up, axisDir.sqrMagnitude > 0.0001f ? axisDir.normalized : Vector3.up);
        }

        private static List<Vector3> SampleLeadCurve(Vector3 start, Vector3 mergePoint, Vector3 sleeveDir, int segments)
        {
            List<Vector3> pts = new List<Vector3>(segments + 1);
            float len = Vector3.Distance(start, mergePoint);
            Vector3 p0 = start;
            Vector3 p3 = mergePoint;
            // 控制点1：紧贴槽口水平引出，避免向上拱高
            Vector3 p1 = Vector3.Lerp(start, mergePoint, 0.35f) + Vector3.up * 0.008f;
            // 控制点2：严格对齐套管反向轴线，使红蓝线进入套管前贴合并拢
            Vector3 p2 = mergePoint - sleeveDir * Mathf.Min(len * 0.45f, 0.06f);

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                pts.Add(EvaluateCubicBezier(p0, p1, p2, p3, t));
            }
            return pts;
        }

        /// <summary>
        /// 低矮贴合防穿板曲线：主缆平滑从电池座侧缘落向甲板电缆接线盒，
        /// 绝不向上拱起悬浮，也不会掉破最低端所在的甲板高度。
        /// </summary>
        private static List<Vector3> SampleSafeBridgeCurve(Vector3 start, Vector3 startDir, Vector3 end, Vector3 endDir, int segments)
        {
            List<Vector3> pts = new List<Vector3>(segments + 1);
            float dist = Vector3.Distance(start, end);
            float handleLen = Mathf.Clamp(dist * 0.18f, 0.05f, 0.25f);
            float floorY = Mathf.Min(start.y, end.y);

            Vector3 p0 = start;
            Vector3 p1 = start + startDir * handleLen;
            Vector3 p2 = end + endDir * handleLen;
            Vector3 p3 = end;

            // 控制点只防穿板，不再人为抬高
            if (p1.y < floorY) p1.y = floorY;
            if (p2.y < floorY) p2.y = floorY;

            // 若两端存在明显高度差，让中段呈自然垂落而不是向上拱起
            float heightDiff = Mathf.Abs(start.y - end.y);
            if (heightDiff > 0.20f)
            {
                float midLowY = floorY + heightDiff * 0.22f;
                if (start.y > end.y)
                {
                    p1.y = Mathf.Min(p1.y, start.y - 0.02f);
                    p2.y = Mathf.Min(p2.y, midLowY);
                }
                else
                {
                    p2.y = Mathf.Min(p2.y, end.y - 0.02f);
                    p1.y = Mathf.Min(p1.y, midLowY);
                }
            }

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                Vector3 pt = EvaluateCubicBezier(p0, p1, p2, p3, t);
                if (i > 0 && i < segments && pt.y < floorY)
                {
                    pt.y = floorY;
                }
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

        private static void BuildTubeMesh(Mesh mesh, List<Vector3> points, float radius, int radialSegments)
        {
            if (mesh == null || points == null || points.Count < 2)
            {
                return;
            }

            int ringCount = points.Count;
            int vertsPerRing = radialSegments + 1;
            int sideVertCount = ringCount * vertsPerRing;
            int totalVertCount = sideVertCount + 2;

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
                if (i == 0) tangent = (points[1] - points[0]).normalized;
                else if (i == ringCount - 1) tangent = (points[i] - points[i - 1]).normalized;
                else tangent = (points[i + 1] - points[i - 1]).normalized;

                if (tangent.sqrMagnitude < 0.0001f) tangent = prevTangent;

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

            for (int j = 0; j < radialSegments; j++)
            {
                triangles[tIdx++] = startCapCenterIdx;
                triangles[tIdx++] = j + 1;
                triangles[tIdx++] = j;
            }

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
