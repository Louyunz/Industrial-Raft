using System;
using System.Collections.Generic;
using System.Text;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 统一本地化加载与查询中心（全局唯一负责翻译文件加载、缓存与缺失告警）。
    /// 支持 # 注释与 \n / \r / \t / \\ 转义。
    /// 错误处理策略：若缺少对应翻译文件或翻译条目，直接返回原始键名并在日志中记录（按 key 去重防止每帧刷屏）。
    /// </summary>
    public static class LocalizationStore
    {
        public const string ResourceName = "IndustrialRaft.Assets.zh_CN.txt";

        private static readonly object SyncLock = new object();
        private static Func<string, string> _textReader;
        private static Action<string> _logError;
        private static Action<string> _logInfo;
        private static bool _loaded;
        private static bool _fileMissing;
        private static Dictionary<string, string> _entries;
        private static readonly HashSet<string> LoggedMissingKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> LoggedFormatErrorKeys = new HashSet<string>(StringComparer.Ordinal);

        public static bool IsFileMissing
        {
            get
            {
                EnsureLoaded();
                return _fileMissing;
            }
        }

        public static int EntryCount
        {
            get
            {
                EnsureLoaded();
                return _entries != null ? _entries.Count : 0;
            }
        }

        /// <summary>
        /// 统一注入资源读取器与日志通道（运行时由 GameConfigRuntime 绑定，单元测试可注入桩函数）。
        /// </summary>
        public static void ConfigureProviders(
            Func<string, string> textReader,
            Action<string> logError,
            Action<string> logInfo)
        {
            lock (SyncLock)
            {
                _textReader = textReader;
                _logError = logError;
                _logInfo = logInfo;
                _loaded = false;
                _fileMissing = false;
                _entries = null;
                LoggedMissingKeys.Clear();
                LoggedFormatErrorKeys.Clear();
            }
        }

        public static void Reload()
        {
            lock (SyncLock)
            {
                _loaded = false;
                _fileMissing = false;
                _entries = null;
                LoggedMissingKeys.Clear();
                LoggedFormatErrorKeys.Clear();
            }
            EnsureLoaded();
        }

        public static bool HasKey(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            EnsureLoaded();
            lock (SyncLock)
            {
                return _entries != null && _entries.ContainsKey(key);
            }
        }

        /// <summary>
        /// 按键获取本地化文本；若翻译文件或条目缺失，记录日志并直接返回原始键名。
        /// </summary>
        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                LogMissingKeyOnce("<empty>");
                return string.Empty;
            }

            EnsureLoaded();
            string value = null;
            bool found;
            lock (SyncLock)
            {
                found = _entries != null && _entries.TryGetValue(key, out value) && value != null;
            }

            if (found)
            {
                return value;
            }

            LogMissingKeyOnce(key);
            return key;
        }

        /// <summary>
        /// 按键获取本地化模板并格式化；若翻译文件/条目缺失或格式化失败，记录日志并直接返回原始键名。
        /// </summary>
        public static string T(string key, params object[] args)
        {
            if (string.IsNullOrEmpty(key))
            {
                LogMissingKeyOnce("<empty>");
                return string.Empty;
            }

            EnsureLoaded();
            string template = null;
            bool found;
            lock (SyncLock)
            {
                found = _entries != null && _entries.TryGetValue(key, out template) && template != null;
            }

            if (!found)
            {
                LogMissingKeyOnce(key);
                return key;
            }

            if (args == null || args.Length == 0)
            {
                return template;
            }

            try
            {
                return string.Format(template, args);
            }
            catch (Exception ex)
            {
                LogFormatErrorOnce(key, ex.Message);
                return key;
            }
        }

        /// <summary>
        /// 兼容旧调用签名；缺失时不再使用硬编码 fallback，统一返回原始键名并记录日志。
        /// </summary>
        public static string Get(string key, string fallback)
        {
            return T(key);
        }

        /// <summary>
        /// 兼容旧调用签名；缺失或格式化失败时不再使用硬编码 fallback，统一返回原始键名并记录日志。
        /// </summary>
        public static string Format(string key, string fallback, params object[] args)
        {
            return T(key, args);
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
                _fileMissing = false;

                try
                {
                    if (_textReader == null)
                    {
                        _fileMissing = true;
                        EmitError("[IndustrialRaft.Localization] Localization text reader is not configured; cannot load '"
                            + ResourceName + "' (raw keys will be displayed in-game).");
                    }
                    else
                    {
                        string rawText = _textReader(ResourceName);
                        if (rawText != null)
                        {
                            ParseIntoDictionary(rawText, dict);
                            EmitInfo(string.Format(
                                "[IndustrialRaft.Localization] Loaded {0} localization entries from {1}",
                                dict.Count, ResourceName));
                        }
                        else
                        {
                            _fileMissing = true;
                            EmitError("[IndustrialRaft.Localization] Missing localization file: '"
                                + ResourceName + "' (raw keys will be displayed in-game).");
                        }
                    }
                }
                catch (Exception ex)
                {
                    _fileMissing = true;
                    EmitError("[IndustrialRaft.Localization] Failed to load localization file '"
                        + ResourceName + "': " + ex.Message + " (raw keys will be displayed in-game).");
                }

                _entries = dict;
                _loaded = true;
            }
        }

        private static void LogMissingKeyOnce(string key)
        {
            bool shouldLog;
            bool fileMissing;
            lock (SyncLock)
            {
                shouldLog = LoggedMissingKeys.Add(key);
                fileMissing = _fileMissing;
            }

            if (!shouldLog)
            {
                return;
            }

            if (fileMissing)
            {
                EmitError("[IndustrialRaft.Localization] Missing localization entry '" + key
                    + "' (localization file '" + ResourceName + "' is missing).");
            }
            else
            {
                EmitError("[IndustrialRaft.Localization] Missing localization entry '" + key
                    + "' in '" + ResourceName + "'.");
            }
        }

        private static void LogFormatErrorOnce(string key, string errorMessage)
        {
            bool shouldLog;
            lock (SyncLock)
            {
                shouldLog = LoggedFormatErrorKeys.Add(key);
            }

            if (shouldLog)
            {
                EmitError("[IndustrialRaft.Localization] Failed to format localization entry '"
                    + key + "' in '" + ResourceName + "': " + errorMessage);
            }
        }

        private static void EmitError(string message)
        {
            Action<string> logger = _logError;
            if (logger != null)
            {
                logger(message);
            }
        }

        private static void EmitInfo(string message)
        {
            Action<string> logger = _logInfo;
            if (logger != null)
            {
                logger(message);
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
