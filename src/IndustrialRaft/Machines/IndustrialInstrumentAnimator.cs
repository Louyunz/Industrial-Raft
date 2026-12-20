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
    /// 从 Blender 导出的嵌入式 *_instruments.txt 清单自动为指针表、功率表、拉闸开关、
    /// 旋钮开关、急停与启停按钮创建精确枢轴，并根据设备供电/运行/跳闸/负载状态平滑驱动。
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

        public List<InstrumentRig> rigs = new List<InstrumentRig>();
        private float _animTime;

        /// <summary>
        /// 从嵌入式资源清单绑定所有可动仪表部件（在 prefab 构建阶段调用一次即可）。
        /// </summary>
        public int BindFromManifestResource(
            string manifestResourceName,
            Transform visualRoot,
            Dictionary<string, Renderer> parts)
        {
            if (visualRoot == null || parts == null || string.IsNullOrEmpty(manifestResourceName))
            {
                return 0;
            }

            string text = ReadEmbeddedText(manifestResourceName);
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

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
                    boundCount++;
                }
            }

            return boundCount;
        }

        /// <summary>
        /// 每帧由宿主设备调用，根据供电/工作/跳闸/负载比例驱动所有仪表动画。
        /// </summary>
        public void UpdateInstruments(bool isPowered, bool isWorking, bool isTripped, float loadRatio, float dt)
        {
            if (rigs == null || rigs.Count == 0)
            {
                return;
            }

            _animTime += dt;
            float clampedLoad = Mathf.Clamp01(loadRatio);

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
                        // 0 deg = 正中上方；-38 deg = 左侧零位；+26 deg = 额定工作负载；+40 deg = 跳闸过载红区
                        if (isTripped)
                        {
                            target = 39f + Mathf.Sin(_animTime * 28f + rig.PhaseOffset) * 2.2f;
                            smoothSpeed = 14f;
                        }
                        else if (isWorking)
                        {
                            float flutter = Mathf.Sin(_animTime * 9.5f + rig.PhaseOffset) * 2.4f
                                + Mathf.Sin(_animTime * 21.0f + rig.PhaseOffset) * 1.1f;
                            target = Mathf.Lerp(10f, 30f, clampedLoad) + flutter;
                            smoothSpeed = 7.5f;
                        }
                        else if (isPowered)
                        {
                            target = -26f + Mathf.Sin(_animTime * 2.2f + rig.PhaseOffset) * 0.8f;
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
                        // 0 deg = 正中上方；-108 deg = 左下零位；+55~+88 deg = 工作压力/转速；+112 deg = 红区过压
                        if (isTripped)
                        {
                            target = 112f + Mathf.Sin(_animTime * 24f + rig.PhaseOffset) * 3.0f;
                            smoothSpeed = 12f;
                        }
                        else if (isWorking)
                        {
                            float vib = Mathf.Sin(_animTime * 13.0f + rig.PhaseOffset) * 3.8f
                                + Mathf.Sin(_animTime * 5.2f + rig.PhaseOffset) * 2.2f;
                            target = Mathf.Lerp(32f, 82f, clampedLoad) + vib;
                            smoothSpeed = 6.5f;
                        }
                        else if (isPowered)
                        {
                            target = -68f + Mathf.Sin(_animTime * 2.6f + rig.PhaseOffset) * 1.2f;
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
                        // 0 deg = 合闸推上；+74 deg = 拉闸断开/跳闸弹下
                        target = (isPowered && !isTripped) ? 0f : 74f;
                        smoothSpeed = 12f;
                        break;
                    }

                    case InstrumentKind.RotarySwitch:
                    {
                        // 0 deg = 运行 (+45度位)；-45 deg = 待机 (0度位)；-90 deg = 停机/断电 (-45度位)
                        if (isWorking)
                        {
                            target = 0f;
                        }
                        else if (isPowered && !isTripped)
                        {
                            target = -45f;
                        }
                        else
                        {
                            target = -90f;
                        }
                        smoothSpeed = 11f;
                        break;
                    }

                    case InstrumentKind.EStopButton:
                    {
                        // 跳闸时拍下 0.014m，正常时弹出
                        target = isTripped ? 0.014f : 0f;
                        smoothSpeed = 14f;
                        break;
                    }

                    case InstrumentKind.StartButton:
                    {
                        // 运行时微按下 0.005m
                        target = isWorking ? 0.005f : 0f;
                        smoothSpeed = 12f;
                        break;
                    }

                    case InstrumentKind.StopButton:
                    {
                        // 跳闸或断电时微按下 0.006m
                        target = (!isPowered || isTripped) ? 0.006f : 0f;
                        smoothSpeed = 12f;
                        break;
                    }
                }

                float t = 1f - Mathf.Exp(-smoothSpeed * Mathf.Max(0.0001f, dt));
                rig.CurrentValue = Mathf.Lerp(rig.CurrentValue, target, t);
                ApplyRigTransform(rig);
            }
        }

        private static float GetInitialValue(InstrumentKind kind)
        {
            switch (kind)
            {
                case InstrumentKind.PowerNeedle: return -38f;
                case InstrumentKind.RoundNeedle: return -108f;
                case InstrumentKind.KnifeBreaker: return 74f;
                case InstrumentKind.RotarySwitch: return -90f;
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
                return null;
            }
            using (StreamReader reader = new StreamReader(stream))
            {
                return reader.ReadToEnd();
            }
        }
    }
}
