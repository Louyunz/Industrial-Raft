using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.UI
{
    /// <summary>
    /// 按 F8 开关的实时碰撞体与交互体可视化调试层：
    /// - 绿色：IndustrialRaft 机器实体碰撞体（Block / Solid）
    /// - 青色：射线交互区（RaycastInteractable，如投料区/取料区/普通交互盒）
    /// - 橙黄：控制台独立仪表与开关交互体（InstrumentInteractNode）
    /// - 淡紫：放置重叠检测盒（AdvancedCollision OverlapBox，仅极淡线框）
    /// - 左上角 HUD 同步显示准星射线命中的前 4 个碰撞体（按距离排序），便于直接排查遮挡。
    /// </summary>
    public sealed class ColliderDebugOverlay : MonoBehaviour
    {
        private enum EntryKind
        {
            SolidCollider = 0,
            InteractZone = 1,
            InstrumentInteract = 2,
            OverlapTrigger = 3,
            OtherTrigger = 4
        }

        private struct DebugEntry
        {
            public Collider Collider;
            public EntryKind Kind;
        }

        public bool IsEnabled { get; private set; }

        private const float ScanRadius = 16f;
        private const float ScanInterval = 0.25f;

        private readonly List<DebugEntry> _entries = new List<DebugEntry>(128);
        private readonly HashSet<int> _seenIds = new HashSet<int>();
        private float _nextScanTime;
        private int _interactLayer = -1;

        private int _solidCount;
        private int _zoneCount;
        private int _instrumentCount;
        private int _overlapCount;

        private Material _depthMat;
        private Material _xrayMat;
        private GUIStyle _boxStyle;
        private GUIStyle _textStyle;

        private readonly List<string> _crosshairLines = new List<string>(6);

        private static readonly int[,] BoxEdges = new int[,]
        {
            {0, 1}, {1, 2}, {2, 3}, {3, 0},
            {4, 5}, {5, 6}, {6, 7}, {7, 4},
            {0, 4}, {1, 5}, {2, 6}, {3, 7}
        };

        private static readonly int[,] BoxQuads = new int[,]
        {
            {0, 1, 2, 3},
            {7, 6, 5, 4},
            {0, 4, 5, 1},
            {1, 5, 6, 2},
            {2, 6, 7, 3},
            {3, 7, 4, 0}
        };

        private readonly Vector3[] _corners = new Vector3[8];

        public void Toggle()
        {
            SetEnabled(!IsEnabled);
        }

        public void SetEnabled(bool enabled)
        {
            if (IsEnabled == enabled)
            {
                return;
            }
            IsEnabled = enabled;
            if (!IsEnabled)
            {
                _entries.Clear();
                _crosshairLines.Clear();
            }
            else
            {
                _interactLayer = LayerMask.NameToLayer("RaycastInteractable");
                _nextScanTime = 0f;
            }

            RaftGameFacade.ShowToast(
                IsEnabled
                    ? IndustrialRaft.Utils.LocalizationStore.T("hud.debug.collider_enabled")
                    : IndustrialRaft.Utils.LocalizationStore.T("hud.debug.collider_disabled"),
                2);
        }

        private void Update()
        {
            if (!IsEnabled)
            {
                return;
            }

            if (Time.unscaledTime >= _nextScanTime)
            {
                _nextScanTime = Time.unscaledTime + ScanInterval;
                ScanNearbyColliders();
            }
        }

        private void ScanNearbyColliders()
        {
            _entries.Clear();
            _seenIds.Clear();
            _solidCount = 0;
            _zoneCount = 0;
            _instrumentCount = 0;
            _overlapCount = 0;

            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            if (_interactLayer < 0)
            {
                _interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            }

            Collider[] hits = Physics.OverlapSphere(cam.transform.position, ScanRadius, ~0, QueryTriggerInteraction.Collide);
            if (hits == null)
            {
                return;
            }

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy)
                {
                    continue;
                }
                int id = col.GetInstanceID();
                if (!_seenIds.Add(id))
                {
                    continue;
                }

                if (IsInstrumentButtonCollider(col))
                {
                    _entries.Add(new DebugEntry { Collider = col, Kind = EntryKind.InstrumentInteract });
                    _instrumentCount++;
                    continue;
                }

                bool isIrMachine = IsIndustrialRaftObject(col);
                bool isInteractLayer = (_interactLayer >= 0 && col.gameObject.layer == _interactLayer);

                if (isInteractLayer)
                {
                    if (isIrMachine || (col.transform.position - cam.transform.position).sqrMagnitude <= 64f)
                    {
                        _entries.Add(new DebugEntry { Collider = col, Kind = EntryKind.InteractZone });
                        _zoneCount++;
                    }
                    continue;
                }

                if (!isIrMachine)
                {
                    continue;
                }

                if (col.GetComponent<AdvancedCollision>() != null)
                {
                    _entries.Add(new DebugEntry { Collider = col, Kind = EntryKind.OverlapTrigger });
                    _overlapCount++;
                }
                else if (col.isTrigger)
                {
                    _entries.Add(new DebugEntry { Collider = col, Kind = EntryKind.OtherTrigger });
                }
                else
                {
                    _entries.Add(new DebugEntry { Collider = col, Kind = EntryKind.SolidCollider });
                    _solidCount++;
                }
            }
        }

        private static bool IsInstrumentButtonCollider(Collider col)
        {
            if (col == null)
            {
                return false;
            }
            if (col.GetComponent<InstrumentInteractNode>() != null
                || col.GetComponent<RadarTerminalControlNode>() != null
                || col.GetComponent<SupercomputerControlNode>() != null
                || col.GetComponent<EjectionTerminalButtonNode>() != null)
            {
                return true;
            }
            GeneEditorInteractZone geneZone = col.GetComponent<GeneEditorInteractZone>();
            if (geneZone != null
                && (geneZone.zoneKind == GeneEditorZoneKind.BtnExtract
                    || geneZone.zoneKind == GeneEditorZoneKind.BtnSplice
                    || geneZone.zoneKind == GeneEditorZoneKind.BtnSelect
                    || geneZone.zoneKind == GeneEditorZoneKind.BtnErase))
            {
                return true;
            }
            return false;
        }

        private static bool IsIndustrialRaftObject(Collider col)
        {
            if (col == null)
            {
                return false;
            }
            if (col.GetComponentInParent<IndustrialProcessorNode>() != null
                || col.GetComponentInParent<ElectricEngineNode>() != null
                || col.GetComponentInParent<BatteryBankNode>() != null
                || col.GetComponentInParent<CapacitorBankNode>() != null
                || col.GetComponentInParent<IndustrialLampNode>() != null
                || col.GetComponentInParent<ToolChargingStationNode>() != null
                || col.GetComponentInParent<PrototypeGeneratorAnimator>() != null
                || col.GetComponentInParent<DeckCableNode>() != null
                || col.GetComponentInParent<ConveyorBeltSpan>() != null
                || col.GetComponentInParent<ConveyorSplitterNode>() != null
                || col.GetComponentInParent<SmallSprinklerNode>() != null
                || col.GetComponentInParent<RadarTerminalNode>() != null
                || col.GetComponentInParent<PhasedArrayRadarNode>() != null
                || col.GetComponentInParent<EjectionSeatNode>() != null
                || col.GetComponentInParent<GeneEditorNode>() != null
                || col.GetComponentInParent<SupercomputerNode>() != null
                || col.GetComponentInParent<IndustrialDesalinatorNode>() != null
                || col.GetComponentInParent<IndustrialWaterTankNode>() != null)
            {
                return true;
            }
            Transform root = col.transform.root;
            if (root != null && root.name.StartsWith("IR_", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        private void EnsureMaterials()
        {
            if (_depthMat == null)
            {
                Shader shader = Shader.Find("Hidden/Internal-Colored");
                if (shader != null)
                {
                    _depthMat = new Material(shader);
                    _depthMat.hideFlags = HideFlags.HideAndDontSave;
                    _depthMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    _depthMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    _depthMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    _depthMat.SetInt("_ZWrite", 0);
                    _depthMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
                }
            }
            if (_xrayMat == null)
            {
                Shader shader = Shader.Find("Hidden/Internal-Colored");
                if (shader != null)
                {
                    _xrayMat = new Material(shader);
                    _xrayMat.hideFlags = HideFlags.HideAndDontSave;
                    _xrayMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    _xrayMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    _xrayMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    _xrayMat.SetInt("_ZWrite", 0);
                    _xrayMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                }
            }
        }

        private static Color GetBaseColor(EntryKind kind)
        {
            switch (kind)
            {
                case EntryKind.SolidCollider:      return new Color(0.20f, 0.95f, 0.35f, 1f); // 绿：实体碰撞体
                case EntryKind.InteractZone:       return new Color(0.10f, 0.92f, 1.00f, 1f); // 青：交互区
                case EntryKind.InstrumentInteract: return new Color(1.00f, 0.78f, 0.12f, 1f); // 橙黄：面板仪表/开关
                case EntryKind.OverlapTrigger:     return new Color(0.76f, 0.36f, 1.00f, 1f); // 紫：放置重叠盒
                default:                           return new Color(1.00f, 0.30f, 0.65f, 1f); // 品红：其他触发器
            }
        }

        private void OnRenderObject()
        {
            if (!IsEnabled || _entries.Count == 0)
            {
                return;
            }
            Camera cam = Camera.main;
            if (cam == null || Camera.current != cam)
            {
                return;
            }

            EnsureMaterials();
            if (_depthMat == null || _xrayMat == null)
            {
                return;
            }

            GL.PushMatrix();
            GL.LoadProjectionMatrix(cam.projectionMatrix);
            GL.modelview = cam.worldToCameraMatrix;

            // Pass 1: 深度测试半透明填充（实体/交互区/面板控件，不含 OverlapBox）
            _depthMat.SetPass(0);
            GL.Begin(GL.QUADS);
            for (int i = 0; i < _entries.Count; i++)
            {
                DebugEntry e = _entries[i];
                if (e.Collider == null || e.Kind == EntryKind.OverlapTrigger)
                {
                    continue;
                }
                BoxCollider box = e.Collider as BoxCollider;
                if (box == null)
                {
                    continue;
                }
                Color c = GetBaseColor(e.Kind);
                c.a = e.Kind == EntryKind.InstrumentInteract ? 0.22f : 0.11f;
                FillBoxCorners(box);
                DrawBoxQuads(c);
            }
            GL.End();

            // Pass 2: 透视线框（被模型遮挡或埋在内部的碰撞体也能一眼看见）
            _xrayMat.SetPass(0);
            GL.Begin(GL.LINES);
            for (int i = 0; i < _entries.Count; i++)
            {
                DebugEntry e = _entries[i];
                if (e.Collider == null)
                {
                    continue;
                }
                Color c = GetBaseColor(e.Kind);
                c.a = e.Kind == EntryKind.OverlapTrigger ? 0.12f : 0.28f;
                DrawColliderWireframe(e.Collider, c);
            }
            GL.End();

            // Pass 3: 深度测试高亮线框（未被遮挡的外露边界）
            _depthMat.SetPass(0);
            GL.Begin(GL.LINES);
            for (int i = 0; i < _entries.Count; i++)
            {
                DebugEntry e = _entries[i];
                if (e.Collider == null)
                {
                    continue;
                }
                Color c = GetBaseColor(e.Kind);
                c.a = e.Kind == EntryKind.OverlapTrigger ? 0.22f : 0.95f;
                DrawColliderWireframe(e.Collider, c);
            }
            GL.End();

            GL.PopMatrix();
        }

        private void DrawColliderWireframe(Collider col, Color color)
        {
            BoxCollider box = col as BoxCollider;
            if (box != null)
            {
                FillBoxCorners(box);
                DrawBoxEdges(color);
                return;
            }

            SphereCollider sphere = col as SphereCollider;
            if (sphere != null)
            {
                DrawSphereWireframe(sphere, color);
                return;
            }

            // 兜底：Capsule / MeshCollider 绘制世界包围盒
            Bounds b = col.bounds;
            Vector3 c = b.center;
            Vector3 ext = b.extents;
            _corners[0] = new Vector3(c.x - ext.x, c.y - ext.y, c.z - ext.z);
            _corners[1] = new Vector3(c.x + ext.x, c.y - ext.y, c.z - ext.z);
            _corners[2] = new Vector3(c.x + ext.x, c.y - ext.y, c.z + ext.z);
            _corners[3] = new Vector3(c.x - ext.x, c.y - ext.y, c.z + ext.z);
            _corners[4] = new Vector3(c.x - ext.x, c.y + ext.y, c.z - ext.z);
            _corners[5] = new Vector3(c.x + ext.x, c.y + ext.y, c.z - ext.z);
            _corners[6] = new Vector3(c.x + ext.x, c.y + ext.y, c.z + ext.z);
            _corners[7] = new Vector3(c.x - ext.x, c.y + ext.y, c.z + ext.z);
            DrawBoxEdges(color);
        }

        private void FillBoxCorners(BoxCollider box)
        {
            Matrix4x4 m = box.transform.localToWorldMatrix;
            Vector3 c = box.center;
            Vector3 h = box.size * 0.5f;
            _corners[0] = m.MultiplyPoint3x4(new Vector3(c.x - h.x, c.y - h.y, c.z - h.z));
            _corners[1] = m.MultiplyPoint3x4(new Vector3(c.x + h.x, c.y - h.y, c.z - h.z));
            _corners[2] = m.MultiplyPoint3x4(new Vector3(c.x + h.x, c.y - h.y, c.z + h.z));
            _corners[3] = m.MultiplyPoint3x4(new Vector3(c.x - h.x, c.y - h.y, c.z + h.z));
            _corners[4] = m.MultiplyPoint3x4(new Vector3(c.x - h.x, c.y + h.y, c.z - h.z));
            _corners[5] = m.MultiplyPoint3x4(new Vector3(c.x + h.x, c.y + h.y, c.z - h.z));
            _corners[6] = m.MultiplyPoint3x4(new Vector3(c.x + h.x, c.y + h.y, c.z + h.z));
            _corners[7] = m.MultiplyPoint3x4(new Vector3(c.x - h.x, c.y + h.y, c.z + h.z));
        }

        private void DrawBoxEdges(Color color)
        {
            GL.Color(color);
            for (int i = 0; i < 12; i++)
            {
                GL.Vertex(_corners[BoxEdges[i, 0]]);
                GL.Vertex(_corners[BoxEdges[i, 1]]);
            }
        }

        private void DrawBoxQuads(Color color)
        {
            GL.Color(color);
            for (int i = 0; i < 6; i++)
            {
                GL.Vertex(_corners[BoxQuads[i, 0]]);
                GL.Vertex(_corners[BoxQuads[i, 1]]);
                GL.Vertex(_corners[BoxQuads[i, 2]]);
                GL.Vertex(_corners[BoxQuads[i, 3]]);
            }
        }

        private static void DrawSphereWireframe(SphereCollider sphere, Color color)
        {
            Matrix4x4 m = sphere.transform.localToWorldMatrix;
            Vector3 c = sphere.center;
            float r = sphere.radius;
            const int segs = 16;
            GL.Color(color);
            for (int axis = 0; axis < 3; axis++)
            {
                for (int i = 0; i < segs; i++)
                {
                    float a0 = (i / (float)segs) * Mathf.PI * 2f;
                    float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                    Vector3 p0, p1;
                    if (axis == 0)
                    {
                        p0 = new Vector3(c.x + Mathf.Cos(a0) * r, c.y + Mathf.Sin(a0) * r, c.z);
                        p1 = new Vector3(c.x + Mathf.Cos(a1) * r, c.y + Mathf.Sin(a1) * r, c.z);
                    }
                    else if (axis == 1)
                    {
                        p0 = new Vector3(c.x + Mathf.Cos(a0) * r, c.y, c.z + Mathf.Sin(a0) * r);
                        p1 = new Vector3(c.x + Mathf.Cos(a1) * r, c.y, c.z + Mathf.Sin(a1) * r);
                    }
                    else
                    {
                        p0 = new Vector3(c.x, c.y + Mathf.Cos(a0) * r, c.z + Mathf.Sin(a0) * r);
                        p1 = new Vector3(c.x, c.y + Mathf.Cos(a1) * r, c.z + Mathf.Sin(a1) * r);
                    }
                    GL.Vertex(m.MultiplyPoint3x4(p0));
                    GL.Vertex(m.MultiplyPoint3x4(p1));
                }
            }
        }

        private void OnGUI()
        {
            if (!IsEnabled)
            {
                return;
            }

            if (_boxStyle == null)
            {
                _boxStyle = new GUIStyle(GUI.skin.box);
                _boxStyle.alignment = TextAnchor.UpperLeft;
                _boxStyle.normal.textColor = Color.white;
            }
            if (_textStyle == null)
            {
                _textStyle = new GUIStyle(GUI.skin.label);
                _textStyle.fontSize = 13;
                _textStyle.richText = true;
                _textStyle.normal.textColor = Color.white;
            }

            UpdateCrosshairReadout();

            float panelH = 112f + _crosshairLines.Count * 19f;
            Rect rect = new Rect(16f, 16f, 470f, panelH);
            GUI.Box(rect, string.Empty, _boxStyle);

            float y = 22f;
            GUI.Label(new Rect(26f, y, 450f, 22f),
                "<b>木筏重工 碰撞体 & 交互体调试</b>  [在 F8 调试面板中开关]", _textStyle);
            y += 22f;

            GUI.Label(new Rect(26f, y, 450f, 22f),
                string.Format(
                    "<color=#33F259>■ 实体碰撞体({0})</color>  <color=#1AEBFF>■ 交互区({1})</color>  <color=#FFC71F>■ 仪表/开关({2})</color>  <color=#C25CFF>■ 重叠盒({3})</color>",
                    _solidCount, _zoneCount, _instrumentCount, _overlapCount),
                _textStyle);
            y += 24f;

            GUI.Label(new Rect(26f, y, 450f, 20f), "<b>准星射线命中（由近到远，5m 内）：</b>", _textStyle);
            y += 20f;

            if (_crosshairLines.Count == 0)
            {
                GUI.Label(new Rect(26f, y, 450f, 20f), "<color=#AAAAAA>  (无命中)</color>", _textStyle);
            }
            else
            {
                for (int i = 0; i < _crosshairLines.Count; i++)
                {
                    GUI.Label(new Rect(26f, y, 450f, 20f), _crosshairLines[i], _textStyle);
                    y += 19f;
                }
            }
        }

        private void UpdateCrosshairReadout()
        {
            _crosshairLines.Clear();
            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, 5.0f, ~0, QueryTriggerInteraction.Collide);
            if (hits == null || hits.Length == 0)
            {
                return;
            }

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            int shown = 0;
            for (int i = 0; i < hits.Length && shown < 5; i++)
            {
                Collider col = hits[i].collider;
                if (col == null)
                {
                    continue;
                }
                string layerName = LayerMask.LayerToName(col.gameObject.layer);
                if (string.IsNullOrEmpty(layerName))
                {
                    layerName = "L" + col.gameObject.layer;
                }
                string tagColor = "#FFFFFF";
                if (IsInstrumentButtonCollider(col))
                {
                    tagColor = "#FFC71F";
                }
                else if (col.gameObject.layer == _interactLayer)
                {
                    tagColor = "#1AEBFF";
                }
                else if (!col.isTrigger)
                {
                    tagColor = "#33F259";
                }

                _crosshairLines.Add(string.Format(
                    "<color={0}>  {1:0.00}m | [{2}] {3} ({4})</color>",
                    tagColor,
                    hits[i].distance,
                    layerName,
                    col.gameObject.name,
                    col.isTrigger ? "Trigger" : "Solid"));
                shown++;
            }
        }

        private void OnDestroy()
        {
            if (_depthMat != null) Destroy(_depthMat);
            if (_xrayMat != null) Destroy(_xrayMat);
        }
    }
}
