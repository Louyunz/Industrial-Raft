using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using IndustrialRaft.Core;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 统一资源加载器（外置 Assets 目录优先，内嵌 Manifest 资源兜底）：
    /// 1. 优先从插件同级 <c>Assets/</c>（或 <c>IndustrialRaft/Assets/</c>）目录按文件名索引加载，
    ///    使主 DLL 保持轻量（&lt; 1 MB），且修改模型/贴图/音频无需重新编译代码；
    /// 2. 若外置目录不存在对应文件（例如以 <c>-EmbedAssets</c> 打包的单文件 DLL），
    ///    自动回退到 <see cref="Assembly.GetManifestResourceStream(string)"/>。
    /// </summary>
    public static class AssetResourceLoader
    {
        public const string ResourcePrefix = "IndustrialRaft.Assets.";

        private static readonly object IndexLock = new object();
        private static bool _indexBuilt;
        private static string _externalAssetsRoot;
        private static string _cacheDirectory;
        private static Dictionary<string, string> _externalFileIndex;

        public static string ExternalAssetsRoot
        {
            get
            {
                EnsureIndex();
                return _externalAssetsRoot;
            }
        }

        public static int ExternalAssetCount
        {
            get
            {
                EnsureIndex();
                return _externalFileIndex != null ? _externalFileIndex.Count : 0;
            }
        }

        public static void ResetIndex()
        {
            lock (IndexLock)
            {
                _indexBuilt = false;
                _externalAssetsRoot = null;
                _cacheDirectory = null;
                _externalFileIndex = null;
            }
        }

        /// <summary>
        /// 获取运行时二进制缓存目录（位于插件同级 Cache/ 目录，独立于 Assets/ 之外，避免被构建脚本清理）。
        /// 若插件目录不可写则自动回退到系统临时目录。
        /// </summary>
        public static string GetCacheDirectory()
        {
            if (!string.IsNullOrEmpty(_cacheDirectory))
            {
                return _cacheDirectory;
            }

            lock (IndexLock)
            {
                if (!string.IsNullOrEmpty(_cacheDirectory))
                {
                    return _cacheDirectory;
                }

                string candidate = null;
                try
                {
                    string asmLocation = Assembly.GetExecutingAssembly().Location;
                    string pluginDir = !string.IsNullOrEmpty(asmLocation) ? Path.GetDirectoryName(asmLocation) : null;
                    if (!string.IsNullOrEmpty(pluginDir))
                    {
                        candidate = Path.Combine(pluginDir, "Cache");
                        if (!Directory.Exists(candidate))
                        {
                            Directory.CreateDirectory(candidate);
                        }
                        _cacheDirectory = candidate;
                        return _cacheDirectory;
                    }
                }
                catch (Exception ex)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] Failed to create plugin Cache dir '" + candidate + "', falling back to temp: " + ex.Message);
                    }
                }

                try
                {
                    string fallback = Path.Combine(Path.GetTempPath(), "IndustrialRaftCache");
                    if (!Directory.Exists(fallback))
                    {
                        Directory.CreateDirectory(fallback);
                    }
                    _cacheDirectory = fallback;
                    return _cacheDirectory;
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// 查询外置资源文件的文件大小与最后修改时间（UTC Ticks），供二进制缓存自动失效校验使用。
        /// </summary>
        public static bool TryGetExternalFileInfo(string resourceName, out long length, out long lastWriteUtcTicks)
        {
            length = 0;
            lastWriteUtcTicks = 0;

            string filePath;
            if (!TryResolveExternalFilePath(resourceName, out filePath))
            {
                return false;
            }

            try
            {
                FileInfo fi = new FileInfo(filePath);
                if (!fi.Exists)
                {
                    return false;
                }
                length = fi.Length;
                lastWriteUtcTicks = fi.LastWriteTimeUtc.Ticks;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool Exists(string resourceName)
        {
            using (Stream stream = OpenStream(resourceName))
            {
                return stream != null;
            }
        }

        public static Stream OpenStream(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName))
            {
                return null;
            }

            string filePath;
            if (TryResolveExternalFilePath(resourceName, out filePath))
            {
                try
                {
                    return File.OpenRead(filePath);
                }
                catch (Exception ex)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning(
                            "[IndustrialRaft] Failed to open external asset '" + filePath + "', falling back to embedded: " + ex.Message);
                    }
                }
            }

            return OpenEmbeddedStream(resourceName);
        }

        public static string ReadAllText(string resourceName)
        {
            using (Stream stream = OpenStream(resourceName))
            {
                if (stream == null)
                {
                    return null;
                }
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        public static byte[] ReadAllBytes(string resourceName)
        {
            using (Stream stream = OpenStream(resourceName))
            {
                if (stream == null)
                {
                    return null;
                }
                if (stream.CanSeek)
                {
                    long len = stream.Length;
                    if (len >= 0 && len <= int.MaxValue)
                    {
                        byte[] buffer = new byte[(int)len];
                        int offset = 0;
                        while (offset < buffer.Length)
                        {
                            int n = stream.Read(buffer, offset, buffer.Length - offset);
                            if (n <= 0)
                            {
                                break;
                            }
                            offset += n;
                        }
                        if (offset == buffer.Length)
                        {
                            return buffer;
                        }
                    }
                }

                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        private static bool TryResolveExternalFilePath(string resourceName, out string fullPath)
        {
            fullPath = null;
            EnsureIndex();
            if (_externalFileIndex == null || _externalFileIndex.Count == 0)
            {
                return false;
            }

            string fileName = ExtractFileName(resourceName);
            if (string.IsNullOrEmpty(fileName))
            {
                return false;
            }

            string candidate;
            if (_externalFileIndex.TryGetValue(fileName, out candidate) && File.Exists(candidate))
            {
                fullPath = candidate;
                return true;
            }

            return false;
        }

        private static string ExtractFileName(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName))
            {
                return null;
            }
            if (resourceName.StartsWith(ResourcePrefix, StringComparison.OrdinalIgnoreCase))
            {
                return resourceName.Substring(ResourcePrefix.Length);
            }
            return Path.GetFileName(resourceName);
        }

        private static void EnsureIndex()
        {
            if (_indexBuilt)
            {
                return;
            }

            lock (IndexLock)
            {
                if (_indexBuilt)
                {
                    return;
                }

                _externalFileIndex = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _externalAssetsRoot = null;

                try
                {
                    string asmLocation = Assembly.GetExecutingAssembly().Location;
                    string pluginDir = !string.IsNullOrEmpty(asmLocation) ? Path.GetDirectoryName(asmLocation) : null;
                    if (!string.IsNullOrEmpty(pluginDir))
                    {
                        string[] candidateRoots = new string[]
                        {
                            Path.Combine(pluginDir, "Assets"),
                            Path.Combine(Path.Combine(pluginDir, "IndustrialRaft"), "Assets")
                        };

                        for (int i = 0; i < candidateRoots.Length; i++)
                        {
                            string root = candidateRoots[i];
                            if (!Directory.Exists(root))
                            {
                                continue;
                            }

                            _externalAssetsRoot = root;
                            string[] files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
                            for (int f = 0; f < files.Length; f++)
                            {
                                string path = files[f];
                                string name = Path.GetFileName(path);
                                if (!string.IsNullOrEmpty(name) && !_externalFileIndex.ContainsKey(name))
                                {
                                    _externalFileIndex[name] = path;
                                }
                            }
                            break;
                        }
                    }

                    if (IndustrialRaftPlugin.Log != null)
                    {
                        if (!string.IsNullOrEmpty(_externalAssetsRoot))
                        {
                            IndustrialRaftPlugin.Log.LogInfo(string.Format(
                                "[IndustrialRaft] External assets indexed: {0} files from '{1}'",
                                _externalFileIndex.Count,
                                _externalAssetsRoot));
                        }
                        else
                        {
                            IndustrialRaftPlugin.Log.LogInfo(
                                "[IndustrialRaft] No external Assets directory found; using embedded assembly resources.");
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] Failed to index external assets: " + ex.Message);
                    }
                }

                _indexBuilt = true;
            }
        }

        private static Stream OpenEmbeddedStream(string resourceName)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            Stream stream = asm.GetManifestResourceStream(resourceName);
            if (stream != null)
            {
                return stream;
            }

            string[] allNames = asm.GetManifestResourceNames();
            for (int i = 0; i < allNames.Length; i++)
            {
                if (allNames[i].EndsWith(resourceName, StringComparison.OrdinalIgnoreCase))
                {
                    return asm.GetManifestResourceStream(allNames[i]);
                }
            }

            return null;
        }
    }
}
