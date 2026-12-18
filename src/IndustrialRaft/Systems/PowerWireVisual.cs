using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 单条电线的 3D 可视化组件：
    /// 两端各生成红（+）/ 蓝（-）双极引线接入电池槽或发电机电极，
    /// 并在汇合点之间绘制自然下垂的黑色主电缆。
    /// </summary>
    public class PowerWireVisual : MonoBehaviour
    {
        private const int LeadSegments = 7;
        private const int MainCableSegments = 18;
        private const float LeadWidth = 0.018f;
        private const float MainCableWidth = 0.032f;

        private static Material _blackMat;
        private static Material _redMat;
        private static Material _blueMat;
        private static Material _previewMat;

        private LineRenderer _redLeadA;
        private LineRenderer _blueLeadA;
        private LineRenderer _redLeadB;
        private LineRenderer _blueLeadB;
        private LineRenderer _mainCable;

        private PowerEndpoint _endpointA;
        private PowerEndpoint _endpointB;
        private bool _isPreview;

        private static void EnsureMaterials()
        {
            if (_blackMat == null)
            {
                _blackMat = ProceduralAssetFactory.CreateLineMaterial("IR_Wire_Black", new Color(0.08f, 0.09f, 0.10f, 1f));
            }
            if (_redMat == null)
            {
                _redMat = ProceduralAssetFactory.CreateLineMaterial("IR_Wire_Red", new Color(0.92f, 0.16f, 0.16f, 1f));
            }
            if (_blueMat == null)
            {
                _blueMat = ProceduralAssetFactory.CreateLineMaterial("IR_Wire_Blue", new Color(0.16f, 0.46f, 0.96f, 1f));
            }
            if (_previewMat == null)
            {
                _previewMat = ProceduralAssetFactory.CreateLineMaterial("IR_Wire_Preview", new Color(0.20f, 0.92f, 0.96f, 0.85f));
            }
        }

        public static PowerWireVisual CreatePermanent(Transform parent, PowerEndpoint a, PowerEndpoint b)
        {
            EnsureMaterials();
            GameObject go = new GameObject("IR_PowerWire");
            if (parent != null)
            {
                go.transform.SetParent(parent, true);
            }

            PowerWireVisual visual = go.AddComponent<PowerWireVisual>();
            visual._endpointA = a;
            visual._endpointB = b;
            visual._isPreview = false;
            visual.InitializeRenderers(false);
            visual.UpdateGeometry();
            return visual;
        }

        public static PowerWireVisual CreatePreview(Transform parent)
        {
            EnsureMaterials();
            GameObject go = new GameObject("IR_PowerWire_Preview");
            if (parent != null)
            {
                go.transform.SetParent(parent, true);
            }

            PowerWireVisual visual = go.AddComponent<PowerWireVisual>();
            visual._isPreview = true;
            visual.InitializeRenderers(true);
            go.SetActive(false);
            return visual;
        }

        private void InitializeRenderers(bool preview)
        {
            _redLeadA = CreateSubLine("LeadA_Red", preview ? _previewMat : _redMat, LeadWidth, LeadSegments);
            _blueLeadA = CreateSubLine("LeadA_Blue", preview ? _previewMat : _blueMat, LeadWidth, LeadSegments);
            _redLeadB = CreateSubLine("LeadB_Red", preview ? _previewMat : _redMat, LeadWidth, LeadSegments);
            _blueLeadB = CreateSubLine("LeadB_Blue", preview ? _previewMat : _blueMat, LeadWidth, LeadSegments);
            _mainCable = CreateSubLine("MainCable_Black", preview ? _previewMat : _blackMat, MainCableWidth, MainCableSegments);
        }

        private LineRenderer CreateSubLine(string childName, Material mat, float width, int segmentCount)
        {
            GameObject child = new GameObject(childName);
            child.transform.SetParent(transform, false);
            LineRenderer lr = child.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.sharedMaterial = mat;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.numCapVertices = 4;
            lr.numCornerVertices = 4;
            lr.positionCount = segmentCount;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        private void LateUpdate()
        {
            if (!_isPreview)
            {
                UpdateGeometry();
            }
        }

        public void UpdateGeometry()
        {
            if (!_endpointA.IsValid || !_endpointB.IsValid)
            {
                return;
            }

            Vector3 redA, blueA, juncA;
            Vector3 redB, blueB, juncB;
            _endpointA.GetTerminalPositions(out redA, out blueA, out juncA);
            _endpointB.GetTerminalPositions(out redB, out blueB, out juncB);

            SetLeadsVisible(true, true);
            DrawArc(_redLeadA, redA, juncA, 0.04f);
            DrawArc(_blueLeadA, blueA, juncA, 0.04f);
            DrawArc(_redLeadB, redB, juncB, 0.04f);
            DrawArc(_blueLeadB, blueB, juncB, 0.04f);

            float dist = Vector3.Distance(juncA, juncB);
            float sag = Mathf.Clamp(dist * 0.18f, 0.08f, 0.65f);
            DrawSaggingCable(_mainCable, juncA, juncB, sag);
        }

        public void UpdatePreview(PowerEndpoint startEndpoint, PowerEndpoint? hoverEndpoint, Vector3 fallbackWorldPoint, bool validTarget)
        {
            if (!startEndpoint.IsValid)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            Color tint = validTarget ? new Color(0.20f, 0.96f, 0.45f, 0.90f) : new Color(0.95f, 0.72f, 0.16f, 0.85f);
            if (_previewMat != null)
            {
                _previewMat.color = tint;
            }

            Vector3 redA, blueA, juncA;
            startEndpoint.GetTerminalPositions(out redA, out blueA, out juncA);
            DrawArc(_redLeadA, redA, juncA, 0.04f);
            DrawArc(_blueLeadA, blueA, juncA, 0.04f);

            Vector3 targetJunc;
            if (hoverEndpoint.HasValue && hoverEndpoint.Value.IsValid && !hoverEndpoint.Value.Equals(startEndpoint))
            {
                Vector3 redB, blueB;
                hoverEndpoint.Value.GetTerminalPositions(out redB, out blueB, out targetJunc);
                SetLeadsVisible(true, true);
                DrawArc(_redLeadB, redB, targetJunc, 0.04f);
                DrawArc(_blueLeadB, blueB, targetJunc, 0.04f);
            }
            else
            {
                targetJunc = fallbackWorldPoint;
                SetLeadsVisible(true, false);
            }

            float dist = Vector3.Distance(juncA, targetJunc);
            float sag = Mathf.Clamp(dist * 0.15f, 0.06f, 0.55f);
            DrawSaggingCable(_mainCable, juncA, targetJunc, sag);
        }

        private void SetLeadsVisible(bool showA, bool showB)
        {
            if (_redLeadA != null) _redLeadA.enabled = showA;
            if (_blueLeadA != null) _blueLeadA.enabled = showA;
            if (_redLeadB != null) _redLeadB.enabled = showB;
            if (_blueLeadB != null) _blueLeadB.enabled = showB;
        }

        private static void DrawArc(LineRenderer lr, Vector3 start, Vector3 end, float drop)
        {
            if (lr == null)
            {
                return;
            }
            int count = lr.positionCount;
            Vector3 control = (start + end) * 0.5f + Vector3.down * drop;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count - 1);
                float u = 1f - t;
                Vector3 pt = (u * u * start) + (2f * u * t * control) + (t * t * end);
                lr.SetPosition(i, pt);
            }
        }

        private static void DrawSaggingCable(LineRenderer lr, Vector3 start, Vector3 end, float sag)
        {
            if (lr == null)
            {
                return;
            }
            int count = lr.positionCount;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count - 1);
                Vector3 pt = Vector3.Lerp(start, end, t);
                // 抛物线下垂曲线，两端为 0，中点最大下垂
                float droop = 4f * t * (1f - t) * sag;
                pt.y -= droop;
                lr.SetPosition(i, pt);
            }
        }
    }
}
