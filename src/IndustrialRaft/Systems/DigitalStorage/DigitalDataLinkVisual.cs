using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Systems.DigitalStorage
{
    /// <summary>
    /// 3D optical fiber link visual between two IMeNetworkNode endpoints.
    /// Zero meshes/materials created under ServerOnly.
    /// </summary>
    public class DigitalDataLinkVisual : MonoBehaviour
    {
        private const int TubeRadialSegments = 8;
        private const int MainCurveSegments = 16;
        private const float FiberRadius = 0.0115f;
        private const float FerruleRadius = 0.019f;
        private const float FerruleLength = 0.048f;

        private static Material _fiberOnlineMat;
        private static Material _fiberOfflineMat;
        private static Material _fiberTrippedMat;
        private static Material _ferruleMat;
        private static Material _previewValidMat;
        private static Material _previewInvalidMat;

        private MeshFilter _fiberFilter;
        private MeshRenderer _fiberRend;
        private Transform _ferruleA;
        private Transform _ferruleB;
        private MeshRenderer _ferruleARend;
        private MeshRenderer _ferruleBRend;

        private IMeNetworkNode _nodeA;
        private IMeNetworkNode _nodeB;
        private bool _isPreview;
        private bool _isOnline = true;
        private bool _isTripped;
        private Vector3 _lastLocalA;
        private Vector3 _lastLocalB;
        private bool _hasBuiltOnce;
        private List<Vector3> _cachedPts;

        private static void EnsureMaterials()
        {
            if (!RuntimeServices.HasClient)
            {
                return;
            }
            if (_fiberOnlineMat == null)
            {
                _fiberOnlineMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeFiber_Online",
                    new Color(0.08f, 0.85f, 0.98f, 1f),
                    0.15f,
                    0.78f,
                    new Color(0.06f, 0.65f, 0.92f, 1f));
            }
            if (_fiberOfflineMat == null)
            {
                _fiberOfflineMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeFiber_Offline",
                    new Color(0.14f, 0.25f, 0.30f, 1f),
                    0.20f,
                    0.50f,
                    Color.black);
            }
            if (_fiberTrippedMat == null)
            {
                _fiberTrippedMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeFiber_Tripped",
                    new Color(0.95f, 0.22f, 0.16f, 1f),
                    0.15f,
                    0.65f,
                    new Color(0.65f, 0.12f, 0.08f, 1f));
            }
            if (_ferruleMat == null)
            {
                _ferruleMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeFiber_Ferrule",
                    new Color(0.24f, 0.28f, 0.32f, 1f),
                    0.75f,
                    0.62f,
                    Color.black);
            }
            if (_previewValidMat == null)
            {
                _previewValidMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeFiber_PreviewValid",
                    new Color(0.15f, 0.95f, 0.95f, 1f),
                    0.10f,
                    0.65f,
                    new Color(0.08f, 0.72f, 0.82f, 1f));
            }
            if (_previewInvalidMat == null)
            {
                _previewInvalidMat = ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_MeFiber_PreviewInvalid",
                    new Color(0.95f, 0.22f, 0.20f, 1f),
                    0.10f,
                    0.55f,
                    new Color(0.60f, 0.10f, 0.08f, 1f));
            }
        }

        public static DigitalDataLinkVisual CreatePermanent(Transform parent, IMeNetworkNode a, IMeNetworkNode b)
        {
            if (!RuntimeServices.HasClient)
            {
                return null;
            }
            EnsureMaterials();
            GameObject go = new GameObject("IR_MeFiberLink");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
            }

            DigitalDataLinkVisual visual = go.AddComponent<DigitalDataLinkVisual>();
            visual._nodeA = a;
            visual._nodeB = b;
            visual._isPreview = false;
            visual.InitializeParts(false);
            visual.UpdateGeometry(true);
            return visual;
        }

        public static DigitalDataLinkVisual CreatePreview(Transform parent)
        {
            if (!RuntimeServices.HasClient)
            {
                return null;
            }
            EnsureMaterials();
            GameObject go = new GameObject("IR_MeFiberLink_Preview");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
            }

            DigitalDataLinkVisual visual = go.AddComponent<DigitalDataLinkVisual>();
            visual._isPreview = true;
            visual.InitializeParts(true);
            go.SetActive(false);
            return visual;
        }

        public static void DestroyVisual(DigitalDataLinkVisual visual)
        {
            if (visual != null && visual.gameObject != null)
            {
                Destroy(visual.gameObject);
            }
        }

        private void InitializeParts(bool preview)
        {
            GameObject tubeGo = new GameObject("FiberStrand");
            tubeGo.transform.SetParent(transform, false);
            tubeGo.transform.localPosition = Vector3.zero;
            tubeGo.transform.localRotation = Quaternion.identity;
            tubeGo.transform.localScale = Vector3.one;
            _fiberFilter = tubeGo.AddComponent<MeshFilter>();
            _fiberRend = tubeGo.AddComponent<MeshRenderer>();
            _fiberRend.sharedMaterial = preview ? _previewValidMat : _fiberOnlineMat;
            _fiberRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _fiberRend.receiveShadows = false;

            _ferruleA = CreateFerrule("Ferrule_A", preview ? _previewValidMat : _ferruleMat, out _ferruleARend);
            _ferruleB = CreateFerrule("Ferrule_B", preview ? _previewValidMat : _ferruleMat, out _ferruleBRend);
        }

        private Transform CreateFerrule(string childName, Material mat, out MeshRenderer mr)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = childName;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(FerruleRadius * 2f, FerruleLength * 0.5f, FerruleRadius * 2f);
            mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return go.transform;
        }

        public void SetNetworkVisualState(bool online, bool tripped)
        {
            if (_isPreview || !RuntimeServices.HasClient)
            {
                return;
            }
            _isOnline = online;
            _isTripped = tripped;
            EnsureMaterials();
            if (_fiberRend != null)
            {
                if (tripped)
                {
                    _fiberRend.sharedMaterial = _fiberTrippedMat;
                }
                else if (online)
                {
                    _fiberRend.sharedMaterial = _fiberOnlineMat;
                }
                else
                {
                    _fiberRend.sharedMaterial = _fiberOfflineMat;
                }
            }
        }

        public void UpdateGeometry(bool force)
        {
            if (_isPreview || !RuntimeServices.HasClient)
            {
                return;
            }
            if (!DigitalStorageNetworkManager.IsNodeAlive(_nodeA) || !DigitalStorageNetworkManager.IsNodeAlive(_nodeB))
            {
                gameObject.SetActive(false);
                return;
            }
            gameObject.SetActive(true);

            Vector3 worldA;
            Vector3 worldB;
            _nodeA.GetMeFiberAnchorWorldPosition(_nodeB.GetMeCableBaseWorldPosition(), out worldA);
            _nodeB.GetMeFiberAnchorWorldPosition(worldA, out worldB);

            Vector3 localA = transform.InverseTransformPoint(worldA);
            Vector3 localB = transform.InverseTransformPoint(worldB);
            if (!force && _hasBuiltOnce
                && (localA - _lastLocalA).sqrMagnitude < 0.0001f
                && (localB - _lastLocalB).sqrMagnitude < 0.0001f)
            {
                return;
            }

            _lastLocalA = localA;
            _lastLocalB = localB;
            _hasBuiltOnce = true;

            BuildFiberMesh(localA, localB);
        }

        public void UpdatePreview(IMeNetworkNode start, IMeNetworkNode hoverOrNull, Vector3 fallbackWorldPoint, bool validTarget)
        {
            if (!_isPreview || !RuntimeServices.HasClient)
            {
                return;
            }
            if (!DigitalStorageNetworkManager.IsNodeAlive(start))
            {
                gameObject.SetActive(false);
                return;
            }
            gameObject.SetActive(true);
            EnsureMaterials();

            Material mat = validTarget ? _previewValidMat : _previewInvalidMat;
            if (_fiberRend != null) _fiberRend.sharedMaterial = mat;
            if (_ferruleARend != null) _ferruleARend.sharedMaterial = mat;
            if (_ferruleBRend != null) _ferruleBRend.sharedMaterial = mat;

            Vector3 endWorld = fallbackWorldPoint;
            if (DigitalStorageNetworkManager.IsNodeAlive(hoverOrNull))
            {
                hoverOrNull.GetMeFiberAnchorWorldPosition(start.GetMeCableBaseWorldPosition(), out endWorld);
            }

            Vector3 startWorld;
            start.GetMeFiberAnchorWorldPosition(endWorld, out startWorld);

            Vector3 localA = transform.InverseTransformPoint(startWorld);
            Vector3 localB = transform.InverseTransformPoint(endWorld);
            BuildFiberMesh(localA, localB);
        }

        private void BuildFiberMesh(Vector3 localA, Vector3 localB)
        {
            if (_cachedPts == null)
            {
                _cachedPts = new List<Vector3>(MainCurveSegments + 1);
            }
            _cachedPts.Clear();

            Vector3 delta = localB - localA;
            float dist = delta.magnitude;
            if (dist < 0.01f)
            {
                if (_fiberFilter != null && _fiberFilter.sharedMesh != null)
                {
                    _fiberFilter.sharedMesh.Clear();
                }
                return;
            }

            // Gentle upward clearance arc so fiber doesn't clip downward through floors.
            float sag = Mathf.Clamp(dist * 0.06f, 0.04f, 0.45f);
            float highY = Mathf.Max(localA.y, localB.y);
            Vector3 mid = (localA + localB) * 0.5f;
            float controlY = dist > 2.2f ? (highY + sag * 0.5f) : (mid.y + sag * 0.35f);
            Vector3 ctrl = new Vector3(mid.x, controlY, mid.z);

            for (int i = 0; i <= MainCurveSegments; i++)
            {
                float t = (float)i / (float)MainCurveSegments;
                float u = 1f - t;
                Vector3 p = u * u * localA + 2f * u * t * ctrl + t * t * localB;
                _cachedPts.Add(p);
            }

            if (_fiberFilter != null)
            {
                Mesh mesh = _fiberFilter.sharedMesh;
                if (mesh == null)
                {
                    mesh = new Mesh();
                    mesh.name = "IR_MeFiberTube";
                    mesh.hideFlags = HideFlags.HideAndDontSave;
                    _fiberFilter.sharedMesh = mesh;
                }
                RebuildTubeMesh(mesh, _cachedPts, FiberRadius, TubeRadialSegments);
            }

            if (_ferruleA != null && _cachedPts.Count >= 2)
            {
                Vector3 dirA = (_cachedPts[1] - _cachedPts[0]);
                if (dirA.sqrMagnitude > 0.00001f)
                {
                    _ferruleA.localPosition = localA + dirA.normalized * (FerruleLength * 0.4f);
                    _ferruleA.localRotation = Quaternion.FromToRotation(Vector3.up, dirA.normalized);
                }
            }
            if (_ferruleB != null && _cachedPts.Count >= 2)
            {
                Vector3 dirB = (_cachedPts[_cachedPts.Count - 2] - _cachedPts[_cachedPts.Count - 1]);
                if (dirB.sqrMagnitude > 0.00001f)
                {
                    _ferruleB.localPosition = localB + dirB.normalized * (FerruleLength * 0.4f);
                    _ferruleB.localRotation = Quaternion.FromToRotation(Vector3.up, dirB.normalized);
                }
            }
        }

        private static void RebuildTubeMesh(Mesh mesh, List<Vector3> pts, float radius, int radial)
        {
            int rings = pts.Count;
            int vertsPerRing = radial + 1;
            Vector3[] verts = new Vector3[rings * vertsPerRing];
            Vector3[] norms = new Vector3[rings * vertsPerRing];
            int[] tris = new int[(rings - 1) * radial * 6];

            Vector3 prevNormal = Vector3.up;
            for (int r = 0; r < rings; r++)
            {
                Vector3 tangent;
                if (r == 0)
                {
                    tangent = pts[1] - pts[0];
                }
                else if (r == rings - 1)
                {
                    tangent = pts[r] - pts[r - 1];
                }
                else
                {
                    tangent = pts[r + 1] - pts[r - 1];
                }
                if (tangent.sqrMagnitude < 0.000001f)
                {
                    tangent = Vector3.forward;
                }
                tangent.Normalize();

                Vector3 upRef = (Mathf.Abs(Vector3.Dot(tangent, prevNormal)) > 0.92f) ? Vector3.right : prevNormal;
                if (Mathf.Abs(Vector3.Dot(tangent, upRef)) > 0.92f)
                {
                    upRef = Vector3.forward;
                }
                Vector3 binormal = Vector3.Cross(tangent, upRef).normalized;
                Vector3 normal = Vector3.Cross(binormal, tangent).normalized;
                prevNormal = normal;

                int baseVert = r * vertsPerRing;
                for (int s = 0; s <= radial; s++)
                {
                    float ang = (float)s / (float)radial * Mathf.PI * 2f;
                    Vector3 dir = Mathf.Cos(ang) * normal + Mathf.Sin(ang) * binormal;
                    verts[baseVert + s] = pts[r] + dir * radius;
                    norms[baseVert + s] = dir;
                }
            }

            int ti = 0;
            for (int r = 0; r < rings - 1; r++)
            {
                int rowA = r * vertsPerRing;
                int rowB = (r + 1) * vertsPerRing;
                for (int s = 0; s < radial; s++)
                {
                    tris[ti++] = rowA + s;
                    tris[ti++] = rowB + s;
                    tris[ti++] = rowA + s + 1;

                    tris[ti++] = rowA + s + 1;
                    tris[ti++] = rowB + s;
                    tris[ti++] = rowB + s + 1;
                }
            }

            mesh.Clear();
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (_fiberFilter != null && _fiberFilter.sharedMesh != null)
            {
                Destroy(_fiberFilter.sharedMesh);
            }
        }
    }
}
