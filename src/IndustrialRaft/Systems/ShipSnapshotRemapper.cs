using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// Pure C# 5 helper that remaps an IndustrialRaft ship-scoped snapshot text
    /// from old Block.ObjectIndex values to newly created ObjectIndex values
    /// after cross-world ship reconstruction.
    /// Zero Unity dependencies so it can be unit-tested standalone.
    /// </summary>
    public static class ShipSnapshotRemapper
    {
        public static string RemapSnapshot(
            string snapshotText,
            Dictionary<uint, uint> oldToNew,
            string spanIdSuffix)
        {
            if (string.IsNullOrEmpty(snapshotText))
            {
                return string.Empty;
            }

            string suffix = string.IsNullOrEmpty(spanIdSuffix) ? "xfer" : spanIdSuffix;
            string[] lines = snapshotText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder sb = new StringBuilder(snapshotText.Length + 64);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                if (line.StartsWith("VERSION=", StringComparison.Ordinal))
                {
                    sb.Append(line).Append('\n');
                    continue;
                }

                string[] parts = line.Split('|');
                if (parts.Length < 2)
                {
                    continue;
                }

                string tag = parts[0];
                // Never overwrite destination world's global tech tree unlocks.
                if (tag == "TECH_INIT" || tag == "TECH")
                {
                    continue;
                }

                if (tag == "MACHINE" && parts.Length >= 7)
                {
                    uint oldIdx = ParseUInt(parts[2]);
                    uint newIdx = MapIndex(oldIdx, oldToNew);
                    string kv = parts[6];
                    if (kv.IndexOf("teid=", StringComparison.Ordinal) >= 0)
                    {
                        kv = ResetCationCannonTargetEntity(kv);
                    }
                    sb.Append("MACHINE|")
                      .Append(parts[1]).Append('|')
                      .Append(newIdx.ToString(CultureInfo.InvariantCulture)).Append('|')
                      .Append(parts[3]).Append('|')
                      .Append(parts[4]).Append('|')
                      .Append(parts[5]).Append('|')
                      .Append(kv)
                      .Append('\n');
                    continue;
                }

                if (tag == "LINK" && parts.Length >= 13)
                {
                    uint newIdxA = MapIndex(ParseUInt(parts[2]), oldToNew);
                    uint newIdxB = MapIndex(ParseUInt(parts[8]), oldToNew);
                    sb.Append("LINK|")
                      .Append(parts[1]).Append('|')
                      .Append(newIdxA.ToString(CultureInfo.InvariantCulture)).Append('|')
                      .Append(parts[3]).Append('|')
                      .Append(parts[4]).Append('|')
                      .Append(parts[5]).Append('|')
                      .Append(parts[6]).Append('|')
                      .Append(parts[7]).Append('|')
                      .Append(newIdxB.ToString(CultureInfo.InvariantCulture)).Append('|')
                      .Append(parts[9]).Append('|')
                      .Append(parts[10]).Append('|')
                      .Append(parts[11]).Append('|')
                      .Append(parts[12])
                      .Append('\n');
                    continue;
                }

                if (tag == "MELINK" && parts.Length >= 11)
                {
                    uint newIdxA = MapIndex(ParseUInt(parts[2]), oldToNew);
                    uint newIdxB = MapIndex(ParseUInt(parts[7]), oldToNew);
                    sb.Append("MELINK|")
                      .Append(parts[1]).Append('|')
                      .Append(newIdxA.ToString(CultureInfo.InvariantCulture)).Append('|')
                      .Append(parts[3]).Append('|')
                      .Append(parts[4]).Append('|')
                      .Append(parts[5]).Append('|')
                      .Append(parts[6]).Append('|')
                      .Append(newIdxB.ToString(CultureInfo.InvariantCulture)).Append('|')
                      .Append(parts[8]).Append('|')
                      .Append(parts[9]).Append('|')
                      .Append(parts[10])
                      .Append('\n');
                    continue;
                }

                if (tag == "CONVEYOR" && parts.Length >= 8)
                {
                    string rawSpanId = UnescapeToken(parts[1]);
                    string newSpanId = EscapeToken(rawSpanId + "_" + suffix);
                    string startTok = RemapConveyorAnchorToken(parts[2], oldToNew);
                    string endTok = RemapConveyorAnchorToken(parts[3], oldToNew);
                    sb.Append("CONVEYOR|")
                      .Append(newSpanId).Append('|')
                      .Append(startTok).Append('|')
                      .Append(endTok).Append('|')
                      .Append(parts[4]).Append('|')
                      .Append(parts[5]).Append('|')
                      .Append(parts[6]).Append('|')
                      .Append(parts[7])
                      .Append('\n');
                    continue;
                }

                if (tag == "PLANTGENE" && parts.Length >= 3)
                {
                    uint newIdx = MapIndex(ParseUInt(parts[1]), oldToNew);
                    if (newIdx > 0u)
                    {
                        sb.Append("PLANTGENE|")
                          .Append(newIdx.ToString(CultureInfo.InvariantCulture)).Append('|')
                          .Append(parts[2])
                          .Append('\n');
                    }
                    continue;
                }

                if (tag == "TRIP_INIT")
                {
                    sb.Append(line).Append('\n');
                    continue;
                }

                if (tag == "TRIP" && parts.Length >= 7)
                {
                    uint newIdx = MapIndex(ParseUInt(parts[2]), oldToNew);
                    sb.Append("TRIP|")
                      .Append(parts[1]).Append('|')
                      .Append(newIdx.ToString(CultureInfo.InvariantCulture)).Append('|')
                      .Append(parts[3]).Append('|')
                      .Append(parts[4]).Append('|')
                      .Append(parts[5]).Append('|')
                      .Append(parts[6])
                      .Append('\n');
                    continue;
                }
            }

            return sb.ToString();
        }

        private static string RemapConveyorAnchorToken(string token, Dictionary<uint, uint> oldToNew)
        {
            if (string.IsNullOrEmpty(token))
            {
                return token;
            }
            string[] fields = token.Split(',');
            if (fields.Length < 9)
            {
                return token;
            }
            uint oldIdx = ParseUInt(fields[1]);
            uint newIdx = MapIndex(oldIdx, oldToNew);
            fields[1] = newIdx.ToString(CultureInfo.InvariantCulture);
            return string.Join(",", fields);
        }

        private static string ResetCationCannonTargetEntity(string encodedKv)
        {
            if (string.IsNullOrEmpty(encodedKv))
            {
                return encodedKv;
            }
            string[] pairs = encodedKv.Split(';');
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
                if (string.Equals(k, "teid", StringComparison.Ordinal))
                {
                    pairs[i] = "teid=0";
                }
            }
            return string.Join(";", pairs);
        }

        private static uint MapIndex(uint oldIdx, Dictionary<uint, uint> oldToNew)
        {
            if (oldIdx == 0u || oldToNew == null)
            {
                return 0u;
            }
            uint mapped;
            if (oldToNew.TryGetValue(oldIdx, out mapped))
            {
                return mapped;
            }
            return 0u;
        }

        private static uint ParseUInt(string s)
        {
            uint v;
            return uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0u;
        }

        private static string EscapeToken(string s)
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

        private static string UnescapeToken(string s)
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
    }
}
