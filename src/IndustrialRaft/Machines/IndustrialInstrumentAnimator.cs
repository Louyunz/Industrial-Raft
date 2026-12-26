using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 通用工业仪表与控制件联动动画组件：
    /// 1. 从 Blender 导出的嵌入式 *_instruments.txt 清单自动为指针表、功率表、拉闸开关、
    ///    旋钮开关、急停与启停按钮创建精确枢轴；
    /// 2. 自动为每个仪表/开关生成 RaycastInteractable 交互代理（InstrumentInteractNode），无需手写碰撞体；
    /// 3. 每帧根据 IControllableMachine.GetTelemetry() 平滑驱动所有仪表与开关动画。
    /// </summary>
    public class IndustrialInstrumentAnimator : MonoBehaviour
    {
        public enum InstrumentKind
        {
            PowerNeedle = 0,
            RoundNeedle = 1,
            KnifeBreaker = 2,
            RotarySwitch = 3,
            EStopButton = 4,
            StartButton = 5,
            StopButton = 6
        }

        [Serializable]
        public class InstrumentRig
        {
            public InstrumentKind Kind;
            public Transform Pivot;
            public Vector3 LocalAxis;
            public Vector3 BaseLocalPos;
            public float CurrentValue;
            public float PhaseOffset;
        }

        public string manifestResourceName;
        [NonSerialized]
        public List<InstrumentRig> rigs = new List<InstrumentRig>();

        private static readonly Dictionary<string, string> ManifestTextCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private float _animTime;
        private bool _runtimeResolved;

        private void Awake()
        {
            ResolveRuntimeRigs();
        }

        /// <summary>
        /// 运行时在克隆后的真实建筑实例上重新解析本实例 VisualRoot 下的 InstPivot_* 子节点，
        /// 彻底规避 Unity Object.Instantiate 对动态程序集嵌套 List 序列化/Transform 重映射失效的问题。
        /// </summary>
        public void ResolveRuntimeRigs()
        {
            if (_runtimeResolved)
            {
                return;
            }
            if (string.IsNullOrEmpty(manifestResourceName))
            {
                return;
            }

            Transform visualRoot = transform.Find("VisualRoot");
            if (visualRoot == null)
            {
                return;
            }

            string text = ReadEmbeddedText(manifestResourceName);
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            if (rigs == null)
            {
                rigs = new List<InstrumentRig>();
            }
            rigs.Clear();

            int idx = 0;
            using (StringReader sr = new StringReader(text))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0 || line[0] == '#')
                    {
                        continue;
                    }

                    string[] cols = line.Split('|');
                    if (cols.Length < 4)
                    {
                        continue;
                    }

                    InstrumentKind kind;
                    if (!TryParseKind(cols[0].Trim(), out kind))
                    {
                        continue;
                    }

                    Vector3 pivotPos;
                    Vector3 axisDir;
                    if (!TryParseVector3(cols[2], out pivotPos) || !TryParseVector3(cols[3], out axisDir))
                    {
                        continue;
                    }
                    if (axisDir.sqrMagnitude < 1e-6f)
                    {
                        axisDir = Vector3.forward;
                    }
                    else
                    {
                        axisDir.Normalize();
                    }

                    Transform pivot = visualRoot.Find("InstPivot_" + kind + "_" + idx);
                    if (pivot == null)
                    {
                        continue;
                    }

                    InstrumentRig rig = new InstrumentRig();
                    rig.Kind = kind;
                    rig.Pivot = pivot;
                    rig.LocalAxis = axisDir;
                    rig.BaseLocalPos = pivotPos;
                    rig.CurrentValue = GetInitialValue(kind);
                    rig.PhaseOffset = idx * 1.73f;
                    rigs.Add(rig);

                    ApplyRigTransform(rig);
                    idx++;
                }
            }

            _runtimeResolved = rigs.Count > 0;
        }

        /// <summary>
        /// 从嵌入式资源清单绑定所有可动仪表部件，并自动生成对应 RaycastInteractable 交互碰撞体。
        /// </summary>
        public int BindFromManifestResource(
            string resourceName,
            Transform visualRoot,
            Dictionary<string, Renderer> parts,
            MonoBehaviour ownerMachine = null)
        {
            if (visualRoot == null || parts == null || string.IsNullOrEmpty(resourceName))
            {
                return 0;
            }

            manifestResourceName = resourceName;
            string text = ReadEmbeddedText(resourceName);
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            int interactLayer = LayerMask.NameToLayer("RaycastInteractable");
            int boundCount = 0;

            using (StringReader sr = new StringReader(text))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0 || line[0] == '#')
                    {
                        continue;
                    }

                    string[] cols = line.Split('|');
                    if (cols.Length < 4)
                    {
                        continue;
                    }

                    InstrumentKind kind;
                    if (!TryParseKind(cols[0].Trim(), out kind))
                    {
                        continue;
                    }

                    Vector3 pivotPos;
                    Vector3 axisDir;
                    if (!TryParseVector3(cols[2], out pivotPos) || !TryParseVector3(cols[3], out axisDir))
                    {
                        continue;
                    }
                    if (axisDir.sqrMagnitude < 1e-6f)
                    {
                        axisDir = Vector3.forward;
                    }
                    else
                    {
                        axisDir.Normalize();
                    }

                    string[] partNames = cols[1].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    List<Transform> matched = new List<Transform>();
                    for (int i = 0; i < partNames.Length; i++)
                    {
                        Renderer r;
                        if (parts.TryGetValue(partNames[i].Trim(), out r) && r != null)
                        {
                            matched.Add(r.transform);
                        }
                    }

                    if (matched.Count == 0)
                    {
                        continue;
                    }

                    GameObject pivotObj = new GameObject("InstPivot_" + kind + "_" + boundCount);
                    pivotObj.transform.SetParent(visualRoot, false);
                    pivotObj.transform.localPosition = pivotPos;
                    pivotObj.transform.localRotation = Quaternion.identity;
                    pivotObj.transform.localScale = Vector3.one;

                    for (int i = 0; i < matched.Count; i++)
                    {
                        Transform child = matched[i];
                        child.SetParent(pivotObj.transform, false);
                        child.localPosition = -pivotPos;
                        child.localRotation = Quaternion.identity;
                    }

                    InstrumentRig rig = new InstrumentRig();
                    rig.Kind = kind;
                    rig.Pivot = pivotObj.transform;
                    rig.LocalAxis = axisDir;
                    rig.BaseLocalPos = pivotPos;
                    rig.CurrentValue = GetInitialValue(kind);
                    rig.PhaseOffset = boundCount * 1.73f;
                    rigs.Add(rig);

                    ApplyRigTransform(rig);

                    // 自动生成紧贴该仪表/开关的独立射线交互触发器
                    CreateInteractProxy(visualRoot, kind, boundCount, pivotPos, axisDir, ownerMachine, interactLayer);

                    boundCount++;
                }
            }

            return boundCount;
        }

        private static void CreateInteractProxy(
            Transform visualRoot,
            InstrumentKind kind,
            int index,
            Vector3 pivotPos,
            Vector3 axisDir,
            MonoBehaviour ownerMachine,
            int interactLayer)
        {
            GameObject proxyObj = new GameObject("InstInteract_" + kind + "_" + index);
            proxyObj.transform.SetParent(visualRoot, false);

            Vector3 outNormal = ComputeOutwardNormal(kind, axisDir);
            Quaternion proxyRot = Quaternion.LookRotation(outNormal, Vector3.up);

            Vector3 localOffset;
            Vector3 boxSize;
            GetInteractBoxSpec(kind, out localOffset, out boxSize);

            // 沿控件自身外凸法线方向向外大幅延伸碰撞盒，玩家站在机器外围即可舒适瞄准交互
            proxyObj.transform.localPosition = pivotPos + proxyRot * localOffset;
            proxyObj.transform.localRotation = proxyRot;
            proxyObj.transform.localScale = Vector3.one;
            if (interactLayer >= 0)
            {
                proxyObj.layer = interactLayer;
            }

            BoxCollider col = proxyObj.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = Vector3.zero;
            col.size = boxSize;

            InstrumentInteractNode interactNode = proxyObj.AddComponent<InstrumentInteractNode>();
            interactNode.instrumentKind = kind;
            interactNode.ownerBehaviour = ownerMachine;

            RaycastInteractable ray = proxyObj.AddComponent<RaycastInteractable>();
            ray.InitRaycastables();
        }

        /// <summary>
        /// 根据清单导出的旋转/按压轴，反推出该零件面向玩家的外凸法线方向（Unity 局部空间）。
        /// </summary>
        private static Vector3 ComputeOutwardNormal(InstrumentKind kind, Vector3 axisDir)
        {
            Vector3 n;
            switch (kind)
            {
                case InstrumentKind.PowerNeedle:
                case InstrumentKind.RoundNeedle:
                case InstrumentKind.RotarySwitch:
                    n = axisDir;
                    break;

                case InstrumentKind.EStopButton:
                case InstrumentKind.StartButton:
                case InstrumentKind.StopButton:
                    // 按钮的 axisDir 是向内按压方向，取反即为向外法线
                    n = -axisDir;
                    break;

                case InstrumentKind.KnifeBreaker:
                    // 拉闸手柄的 axisDir 为横向转轴，与 Up 叉乘即为拉杆向外伸出的方向
                    n = Vector3.Cross(Vector3.up, axisDir);
                    if (n.sqrMagnitude < 1e-4f)
                    {
                        n = Vector3.right;
                    }
                    break;

                default:
                    n = Vector3.forward;
                    break;
            }
            return n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.forward;
        }

        private static void GetInteractBoxSpec(
            InstrumentKind kind,
            out Vector3 localOffset,
            out Vector3 boxSize)
        {
            // 在 proxyRot 局部坐标系下：+Z 为指向玩家的外凸方向，+Y 为向上，+X 为横向
            switch (kind)
            {
                case InstrumentKind.PowerNeedle:
                    // 方形功率表枢轴在表盘偏下，向上偏移覆盖全表盘，并沿外法线向外延伸 0.24m
                    localOffset = new Vector3(0f, 0.032f, 0.11f);
                    boxSize = new Vector3(0.145f, 0.145f, 0.26f);
                    break;

                case InstrumentKind.RoundNeedle:
                    localOffset = new Vector3(0f, 0.0f, 0.11f);
                    boxSize = new Vector3(0.140f, 0.140f, 0.26f);
                    break;

                case InstrumentKind.KnifeBreaker:
                    // 拉闸手柄沿外伸方向推出 0.16m、总深 0.34m，站在侧面走廊即可顺手拉闸
                    localOffset = new Vector3(0f, 0.02f, 0.15f);
                    boxSize = new Vector3(0.180f, 0.260f, 0.34f);
                    break;

                case InstrumentKind.RotarySwitch:
                    localOffset = new Vector3(0f, 0.0f, 0.12f);
                    boxSize = new Vector3(0.115f, 0.115f, 0.26f);
                    break;

                case InstrumentKind.EStopButton:
                    localOffset = new Vector3(0f, 0.0f, 0.13f);
                    boxSize = new Vector3(0.140f, 0.140f, 0.28f);
                    break;

                case InstrumentKind.StartButton:
                case InstrumentKind.StopButton:
                    // 启停双键上下间距 ~0.06m，高度保持 0.055m 防遮挡，但外凸深度拉长到 0.26m
                    localOffset = new Vector3(0f, 0.0f, 0.12f);
                    boxSize = new Vector3(0.095f, 0.055f, 0.26f);
                    break;

                default:
                    localOffset = new Vector3(0f, 0.0f, 0.10f);
                    boxSize = new Vector3(0.11f, 0.11f, 0.24f);
                    break;
            }
        }

        /// <summary>
        /// 推荐入口：每帧直接读取设备遥测快照，统一驱动所有仪表与开关动画。
        /// </summary>
        public void UpdateInstruments(MachineTelemetry telemetry, float dt)
        {
            if (!_runtimeResolved)
            {
                ResolveRuntimeRigs();
            }
            if (rigs == null || rigs.Count == 0)
            {
                return;
            }

            Camera cam = Helper.MainCamera;
            if (cam != null && (cam.transform.position - transform.position).sqrMagnitude > 784f)
            {
                return;
            }

            _animTime += dt;
            float clampedLoad = Mathf.Clamp01(telemetry.LoadRatio);
            float powerRatio = telemetry.RatedPowerW > 0.01f
                ? Mathf.Clamp(telemetry.CurrentPowerW / telemetry.RatedPowerW, 0f, 1.8f)
                : 0f;

            for (int i = 0; i < rigs.Count; i++)
            {
                InstrumentRig rig = rigs[i];
                if (rig == null || rig.Pivot == null)
                {
                    continue;
                }

                float target = 0f;
                float smoothSpeed = 6f;

                switch (rig.Kind)
                {
                    case InstrumentKind.PowerNeedle:
                    {
                        // -38 deg = 0W 左侧零位；+20 deg = 额定 1.0x 功率；+34 deg = 超频 1.65x；+40 deg = 跳闸红区
                        if (telemetry.IsTripped)
                        {
                            target = 39f + Mathf.Sin(_animTime * 28f + rig.PhaseOffset) * 2.2f;
                            smoothSpeed = 14f;
                        }
                        else if (telemetry.IsWorking && powerRatio > 0.01f)
                        {
                            float flutter = Mathf.Sin(_animTime * 9.5f + rig.PhaseOffset) * 2.2f
                                + Mathf.Sin(_animTime * 21.0f + rig.PhaseOffset) * 1.0f;
                            float baseAngle = Mathf.Lerp(-32f, 34f, Mathf.Clamp01(powerRatio / 1.65f));
                            target = baseAngle + flutter;
                            smoothSpeed = 7.5f;
                        }
                        else if (telemetry.IsPowered && telemetry.IsBreakerClosed && !telemetry.IsEStopEngaged)
                        {
                            target = -28f + Mathf.Sin(_animTime * 2.2f + rig.PhaseOffset) * 0.7f;
                            smoothSpeed = 5.5f;
                        }
                        else
                        {
                            target = -38f;
                            smoothSpeed = 5.0f;
                        }
                        break;
                    }

                    case InstrumentKind.RoundNeedle:
                    {
                        // -108 deg = 左下零位；+25~+96 deg = 工作负载/转速；+112 deg = 红区过载
                        if (telemetry.IsTripped)
                        {
                            target = 112f + Mathf.Sin(_animTime * 24f + rig.PhaseOffset) * 3.0f;
                            smoothSpeed = 12f;
                        }
                        else if (telemetry.IsWorking)
                        {
                            float vib = Mathf.Sin(_animTime * 13.0f + rig.PhaseOffset) * 3.5f
                                + Mathf.Sin(_animTime * 5.2f + rig.PhaseOffset) * 2.0f;
                            float modeBoost = telemetry.OperatingMode == 2 ? 18f : (telemetry.OperatingMode == 0 ? -18f : 0f);
                            target = Mathf.Clamp(Mathf.Lerp(26f, 78f, clampedLoad) + modeBoost + vib, -40f, 106f);
                            smoothSpeed = 6.5f;
                        }
                        else if (telemetry.IsPowered && telemetry.IsBreakerClosed && !telemetry.IsEStopEngaged)
                        {
                            target = -72f + Mathf.Sin(_animTime * 2.6f + rig.PhaseOffset) * 1.0f;
                            smoothSpeed = 4.5f;
                        }
                        else
                        {
                            target = -108f;
                            smoothSpeed = 4.0f;
                        }
                        break;
                    }

                    case InstrumentKind.KnifeBreaker:
                    {
                        // 0 deg = 合闸推上；+74 deg = 拉闸断开或跳闸弹下
                        target = (telemetry.IsBreakerClosed && !telemetry.IsTripped) ? 0f : 74f;
                        smoothSpeed = 12f;
                        break;
                    }

                    case InstrumentKind.RotarySwitch:
                    {
                        // -90 deg = 节能档(0)；-45 deg = 标准档(1)；0 deg = 超频档(2)
                        int mode = Mathf.Clamp(telemetry.OperatingMode, 0, 2);
                        target = mode == 0 ? -90f : (mode == 1 ? -45f : 0f);
                        smoothSpeed = 12f;
                        break;
                    }

                    case InstrumentKind.EStopButton:
                    {
                        // 急停拍下或电网跳闸时压下 0.014m，正常弹出
                        target = (telemetry.IsEStopEngaged || telemetry.IsTripped) ? 0.014f : 0f;
                        smoothSpeed = 14f;
                        break;
                    }

                    case InstrumentKind.StartButton:
                    {
                        // 运行中微按下 0.005m
                        target = telemetry.IsWorking ? 0.005f : 0f;
                        smoothSpeed = 12f;
                        break;
                    }

                    case InstrumentKind.StopButton:
                    {
                        // 手动暂停、急停或主闸断开时微按下 0.006m
                        target = (telemetry.IsManualPaused || telemetry.IsEStopEngaged || !telemetry.IsBreakerClosed) ? 0.006f : 0f;
                        smoothSpeed = 12f;
                        break;
                    }
                }

                float prevVal = rig.CurrentValue;
                float t = 1f - Mathf.Exp(-smoothSpeed * Mathf.Max(0.0001f, dt));
                rig.CurrentValue = Mathf.Lerp(rig.CurrentValue, target, t);
                if (Mathf.Abs(rig.CurrentValue - prevVal) >= 0.0005f)
                {
                    ApplyRigTransform(rig);
                }
            }
        }

        /// <summary>
        /// 兼容旧版 5 参数调用入口。
        /// </summary>
        public void UpdateInstruments(bool isPowered, bool isWorking, bool isTripped, float loadRatio, float dt)
        {
            MachineTelemetry t = new MachineTelemetry();
            t.IsPlaced = true;
            t.IsPowered = isPowered;
            t.IsWorking = isWorking;
            t.IsTripped = isTripped;
            t.IsBreakerClosed = isPowered && !isTripped;
            t.OperatingMode = isWorking ? 2 : (isPowered ? 1 : 0);
            t.RatedPowerW = 100f;
            t.CurrentPowerW = isWorking ? 100f : 0f;
            t.LoadRatio = loadRatio;
            UpdateInstruments(t, dt);
        }

        private static float GetInitialValue(InstrumentKind kind)
        {
            switch (kind)
            {
                case InstrumentKind.PowerNeedle: return -38f;
                case InstrumentKind.RoundNeedle: return -108f;
                case InstrumentKind.KnifeBreaker: return 0f;
                case InstrumentKind.RotarySwitch: return -45f;
                default: return 0f;
            }
        }

        private static void ApplyRigTransform(InstrumentRig rig)
        {
            if (rig == null || rig.Pivot == null)
            {
                return;
            }

            if (rig.Kind == InstrumentKind.EStopButton
                || rig.Kind == InstrumentKind.StartButton
                || rig.Kind == InstrumentKind.StopButton)
            {
                rig.Pivot.localPosition = rig.BaseLocalPos + rig.LocalAxis * rig.CurrentValue;
                rig.Pivot.localRotation = Quaternion.identity;
            }
            else
            {
                rig.Pivot.localPosition = rig.BaseLocalPos;
                rig.Pivot.localRotation = Quaternion.AngleAxis(rig.CurrentValue, rig.LocalAxis);
            }
        }

        private static bool TryParseKind(string s, out InstrumentKind kind)
        {
            try
            {
                kind = (InstrumentKind)Enum.Parse(typeof(InstrumentKind), s, true);
                return true;
            }
            catch
            {
                kind = InstrumentKind.PowerNeedle;
                return false;
            }
        }

        private static bool TryParseVector3(string csv, out Vector3 v)
        {
            v = Vector3.zero;
            if (string.IsNullOrEmpty(csv))
            {
                return false;
            }
            string[] p = csv.Split(',');
            if (p.Length < 3)
            {
                return false;
            }
            float x, y, z;
            if (!float.TryParse(p[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !float.TryParse(p[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                || !float.TryParse(p[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out z))
            {
                return false;
            }
            v = new Vector3(x, y, z);
            return true;
        }

        private static string ReadEmbeddedText(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName))
            {
                return null;
            }
            string cached;
            if (ManifestTextCache.TryGetValue(resourceName, out cached))
            {
                return cached;
            }
            string text = IndustrialRaft.Utils.AssetResourceLoader.ReadAllText(resourceName);
            ManifestTextCache[resourceName] = text;
            return text;
        }
    }
}
