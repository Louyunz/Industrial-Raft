using System;
using System.Collections.Generic;
using System.Text;
using IndustrialRaft.Core;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 轻量本地化文本加载器（从外置/内嵌资源 zh_CN.txt 懒加载 key=value 语言表）。
    /// 支持 # 注释与 \n / \t / \\ 转义，缺失键或格式异常时安全回退到 fallback，永不抛出异常。
    /// </summary>
    public static class LocalizationStore
    {
        public const string ResourceName = "IndustrialRaft.Assets.zh_CN.txt";

        private static readonly object SyncLock = new object();
        private static bool _loaded;
        private static Dictionary<string, string> _entries;

        public static int EntryCount
        {
            get
            {
                EnsureLoaded();
                return _entries != null ? _entries.Count : 0;
            }
        }

        public static void Reload()
        {
            lock (SyncLock)
            {
                _loaded = false;
                _entries = null;
            }
        }

        public static string Get(string key, string fallback)
        {
            string safeFallback = fallback != null ? fallback : string.Empty;
            if (string.IsNullOrEmpty(key))
            {
                return safeFallback;
            }

            EnsureLoaded();
            if (_entries != null)
            {
                string value;
                if (_entries.TryGetValue(key, out value) && value != null)
                {
                    return value;
                }
            }
            return safeFallback;
        }

        public static string Format(string key, string fallback, params object[] args)
        {
            string template = Get(key, fallback);
            if (args == null || args.Length == 0)
            {
                return template;
            }

            try
            {
                return string.Format(template, args);
            }
            catch
            {
                if (!string.IsNullOrEmpty(fallback) && !string.Equals(template, fallback, StringComparison.Ordinal))
                {
                    try
                    {
                        return string.Format(fallback, args);
                    }
                    catch
                    {
                    }
                }
                return template;
            }
        }

        private static void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            lock (SyncLock)
            {
                if (_loaded)
                {
                    return;
                }

                Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.Ordinal);
                try
                {
                    string rawText = AssetResourceLoader.ReadAllText(ResourceName);
                    if (!string.IsNullOrEmpty(rawText))
                    {
                        ParseIntoDictionary(rawText, dict);
                        if (IndustrialRaftPlugin.Log != null)
                        {
                            IndustrialRaftPlugin.Log.LogInfo(string.Format(
                                "[IndustrialRaft] Localization loaded: {0} entries from {1}",
                                dict.Count, ResourceName));
                        }
                    }
                    else if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning(
                            "[IndustrialRaft] Localization resource not found: " + ResourceName + " (using built-in fallbacks).");
                    }
                }
                catch (Exception ex)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning(
                            "[IndustrialRaft] Failed to load localization '" + ResourceName + "': " + ex.Message);
                    }
                }

                _entries = dict;
                _loaded = true;
            }
        }

        private static void ParseIntoDictionary(string rawText, Dictionary<string, string> dict)
        {
            int len = rawText.Length;
            int lineStart = 0;
            if (len > 0 && rawText[0] == '\uFEFF')
            {
                lineStart = 1;
            }

            while (lineStart < len)
            {
                int lineEnd = rawText.IndexOf('\n', lineStart);
                if (lineEnd < 0)
                {
                    lineEnd = len;
                }

                int effectiveEnd = lineEnd;
                if (effectiveEnd > lineStart && rawText[effectiveEnd - 1] == '\r')
                {
                    effectiveEnd--;
                }

                if (effectiveEnd > lineStart)
                {
                    string line = rawText.Substring(lineStart, effectiveEnd - lineStart);
                    string trimmed = line.TrimStart();
                    if (trimmed.Length > 0 && trimmed[0] != '#')
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0)
                        {
                            string key = line.Substring(0, eq).Trim();
                            if (key.Length > 0)
                            {
                                string val = eq + 1 < line.Length ? line.Substring(eq + 1) : string.Empty;
                                dict[key] = UnescapeValue(val);
                            }
                        }
                    }
                }

                lineStart = lineEnd + 1;
            }
        }

        private static string UnescapeValue(string value)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf('\\') < 0)
            {
                return value;
            }

            StringBuilder sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                if (ch == '\\' && i + 1 < value.Length)
                {
                    char next = value[i + 1];
                    if (next == 'n')
                    {
                        sb.Append('\n');
                        i++;
                        continue;
                    }
                    if (next == 'r')
                    {
                        sb.Append('\r');
                        i++;
                        continue;
                    }
                    if (next == 't')
                    {
                        sb.Append('\t');
                        i++;
                        continue;
                    }
                    if (next == '\\')
                    {
                        sb.Append('\\');
                        i++;
                        continue;
                    }
                }
                sb.Append(ch);
            }
            return sb.ToString();
        }
    }
}
