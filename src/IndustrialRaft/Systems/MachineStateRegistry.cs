using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// Culture 无关的状态编解码工具，供所有 IStatefulMachine、持久化与网络同步层共用。
    /// </summary>
    public static class StateCodec
    {
        public static string FormatFloat(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        public static string FormatInt(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public static string FormatUInt(uint value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public static string FormatBool(bool value)
        {
            return value ? "1" : "0";
        }

        public static float GetFloat(Dictionary<string, string> data, string key, float fallback)
        {
            string raw;
            float parsed;
            if (data != null && data.TryGetValue(key, out raw)
                && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return fallback;
        }

        public static int GetInt(Dictionary<string, string> data, string key, int fallback)
        {
            string raw;
            int parsed;
            if (data != null && data.TryGetValue(key, out raw)
                && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return fallback;
        }

        public static uint GetUInt(Dictionary<string, string> data, string key, uint fallback)
        {
            string raw;
            uint parsed;
            if (data != null && data.TryGetValue(key, out raw)
                && uint.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return fallback;
        }

        public static string GetString(Dictionary<string, string> data, string key, string fallback)
        {
            string raw;
            if (data != null && data.TryGetValue(key, out raw))
            {
                return raw ?? string.Empty;
            }
            return fallback;
        }

        public static bool GetBool(Dictionary<string, string> data, string key, bool fallback)
        {
            string raw;
            if (data != null && data.TryGetValue(key, out raw))
            {
                if (raw == "1" || string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                if (raw == "0" || string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return fallback;
        }

        public static string EscapeToken(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }
            return s.Replace("%", "%25")
                .Replace("|", "%7C")
                .Replace(";", "%3B")
                .Replace("=", "%3D")
                .Replace("\r", "%0D")
                .Replace("\n", "%0A");
        }

        public static string UnescapeToken(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }
            return s.Replace("%0A", "\n")
                .Replace("%0D", "\r")
                .Replace("%3D", "=")
                .Replace("%3B", ";")
                .Replace("%7C", "|")
                .Replace("%25", "%");
        }

        public static string EncodeKV(Dictionary<string, string> data)
        {
            if (data == null || data.Count == 0)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            bool first = true;
            foreach (KeyValuePair<string, string> kv in data)
            {
                if (!first)
                {
                    sb.Append(';');
                }
                first = false;
                sb.Append(EscapeToken(kv.Key));
                sb.Append('=');
                sb.Append(EscapeToken(kv.Value));
            }
            return sb.ToString();
        }

        public static Dictionary<string, string> DecodeKV(string encoded)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(encoded))
            {
                return result;
            }

            string[] pairs = encoded.Split(';');
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i];
                if (string.IsNullOrEmpty(pair))
                {
                    continue;
                }
                int eq = pair.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }
                string k = UnescapeToken(pair.Substring(0, eq));
                string v = UnescapeToken(pair.Substring(eq + 1));
                result[k] = v;
            }
            return result;
        }
    }

    /// <summary>
    /// 全局有状态机器注册表：解耦具体机器类与持久化/联机同步系统。
    /// </summary>
    public static class MachineStateRegistry
    {
        public const float FallbackPositionTolerance = 0.28f;

        private static readonly List<IStatefulMachine> Machines = new List<IStatefulMachine>();

        public static void Register(IStatefulMachine machine)
        {
            if (machine == null || Machines.Contains(machine))
            {
                return;
            }
            Machines.Add(machine);
        }

        public static void Unregister(IStatefulMachine machine)
        {
            if (machine == null)
            {
                return;
            }
            Machines.Remove(machine);
        }

        public static void Clear()
        {
            Machines.Clear();
        }

        public static List<IStatefulMachine> GetSnapshot()
        {
            List<IStatefulMachine> result = new List<IStatefulMachine>(Machines.Count);
            for (int i = Machines.Count - 1; i >= 0; i--)
            {
                IStatefulMachine m = Machines[i];
                UnityEngine.Object unityObj = m as UnityEngine.Object;
                if (m == null || unityObj == null || m.MachineTransform == null)
                {
                    Machines.RemoveAt(i);
                    continue;
                }
                if (m.IsPlaced)
                {
                    result.Add(m);
                }
            }
            return result;
        }

        public static uint GetBlockObjectIndex(Transform t)
        {
            if (t == null)
            {
                return 0u;
            }
            Block block = t.GetComponentInParent<Block>();
            return block != null ? block.ObjectIndex : 0u;
        }

        /// <summary>
        /// 按类型 + Block.ObjectIndex 精准匹配机器，未命中时回退至木筏局部坐标最近匹配。
        /// </summary>
        public static IStatefulMachine FindMachine(string machineTypeId, uint blockObjectIndex, Vector3 raftLocalPos)
        {
            if (string.IsNullOrEmpty(machineTypeId))
            {
                return null;
            }

            List<IStatefulMachine> snapshot = GetSnapshot();

            if (blockObjectIndex > 0u)
            {
                for (int i = 0; i < snapshot.Count; i++)
                {
                    IStatefulMachine m = snapshot[i];
                    if (string.Equals(m.MachineTypeId, machineTypeId, StringComparison.Ordinal)
                        && GetBlockObjectIndex(m.MachineTransform) == blockObjectIndex)
                    {
                        return m;
                    }
                }
            }

            IStatefulMachine best = null;
            float bestDistSq = FallbackPositionTolerance * FallbackPositionTolerance;
            for (int i = 0; i < snapshot.Count; i++)
            {
                IStatefulMachine m = snapshot[i];
                if (!string.Equals(m.MachineTypeId, machineTypeId, StringComparison.Ordinal))
                {
                    continue;
                }
                Vector3 localPos = PowerGridManager.GetRaftLocalPosition(m.MachineTransform.position);
                float dSq = (localPos - raftLocalPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = m;
                }
            }
            return best;
        }
    }
}
