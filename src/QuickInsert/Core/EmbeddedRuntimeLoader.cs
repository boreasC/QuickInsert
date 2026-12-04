using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace QuickInsert.Core
{
    /// <summary>
    /// 绿色单文件内嵌资源解包与运行时动态装配器。
    /// 负责在程序最早入口将内嵌的 WebView2 托管程序集、原生 WebView2Loader.dll 以及前端单文件 index.html
    /// 按内容 SHA256 哈希幂等释放并加载，确保 QuickInsert.exe 拷贝至任意目录零外置 DLL 独立运行。
    /// </summary>
    public static class EmbeddedRuntimeLoader
    {
        public const string IndexHtmlResourceName = "QuickInsert.Resources.index.html";
        public const string WebView2CoreResourceName = "QuickInsert.Resources.Microsoft.Web.WebView2.Core.dll";
        public const string WebView2WinFormsResourceName = "QuickInsert.Resources.Microsoft.Web.WebView2.WinForms.dll";
        public const string WebView2LoaderX64ResourceName = "QuickInsert.Resources.WebView2Loader.x64.dll";
        public const string WebView2LoaderX86ResourceName = "QuickInsert.Resources.WebView2Loader.x86.dll";

        private static readonly object SyncRoot = new object();
        private static readonly Dictionary<string, Assembly> LoadedAssemblies =
            new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        private static bool _initialized;
        private static string _extractedLoaderPath;
        private static string _extractedWebRootDir;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetDllDirectory(string lpPathName);

        public static string ExtractedLoaderPath
        {
            get { return _extractedLoaderPath; }
        }

        public static string ExtractedWebRootDir
        {
            get { return _extractedWebRootDir; }
        }

        public static string GetAppLocalDataRoot()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Path.GetTempPath();
            }
            return Path.Combine(localAppData, "QuickInsert");
        }

        public static string GetDefaultWebView2UserDataFolder()
        {
            return Path.Combine(GetAppLocalDataRoot(), "WebView2Data");
        }

        /// <summary>
        /// 必须在引用任何 WebView2 类型之前调用（仅依赖纯 BCL）。
        /// </summary>
        public static void Initialize()
        {
            lock (SyncRoot)
            {
                if (_initialized)
                {
                    return;
                }

                AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbeddedAssembly;
                EnsureNativeWebView2LoaderLoaded(typeof(EmbeddedRuntimeLoader).Assembly, GetAppLocalDataRoot());
                _initialized = true;
            }
        }

        /// <summary>
        /// 按内容 SHA256 前 16 位哈希将内嵌 index.html 释放至本地目录，供 WebView2 虚拟主机映射加载。
        /// </summary>
        public static string ExtractEmbeddedWebApp(Assembly resourceAssembly, string baseLocalDataDir)
        {
            if (resourceAssembly == null)
            {
                resourceAssembly = typeof(EmbeddedRuntimeLoader).Assembly;
            }
            if (string.IsNullOrWhiteSpace(baseLocalDataDir))
            {
                baseLocalDataDir = GetAppLocalDataRoot();
            }

            byte[] htmlBytes = ReadResourceBytes(resourceAssembly, IndexHtmlResourceName);
            if (htmlBytes == null || htmlBytes.Length == 0)
            {
                throw new InvalidOperationException("未在程序集中找到内嵌的前端页面资源：" + IndexHtmlResourceName);
            }

            string hash = ComputeShortHash(htmlBytes);
            string wwwDir = Path.Combine(Path.Combine(baseLocalDataDir, "www"), hash);
            string indexPath = Path.Combine(wwwDir, "index.html");
            WriteBytesIfNeeded(indexPath, htmlBytes);
            _extractedWebRootDir = wwwDir;
            return wwwDir;
        }

        /// <summary>
        /// 将匹配当前进程位宽的原生 WebView2Loader.dll 按哈希释放并预加载进当前进程。
        /// </summary>
        public static string EnsureNativeWebView2LoaderLoaded(Assembly resourceAssembly, string baseLocalDataDir)
        {
            if (resourceAssembly == null)
            {
                resourceAssembly = typeof(EmbeddedRuntimeLoader).Assembly;
            }
            if (string.IsNullOrWhiteSpace(baseLocalDataDir))
            {
                baseLocalDataDir = GetAppLocalDataRoot();
            }

            string resourceName = Environment.Is64BitProcess
                ? WebView2LoaderX64ResourceName
                : WebView2LoaderX86ResourceName;

            byte[] loaderBytes = ReadResourceBytes(resourceAssembly, resourceName);
            if (loaderBytes == null || loaderBytes.Length == 0)
            {
                return null;
            }

            string hash = ComputeShortHash(loaderBytes);
            string archTag = Environment.Is64BitProcess ? "x64" : "x86";
            string runtimeDir = Path.Combine(Path.Combine(baseLocalDataDir, "runtime"), archTag + "-" + hash);
            string loaderPath = Path.Combine(runtimeDir, "WebView2Loader.dll");

            WriteBytesIfNeeded(loaderPath, loaderBytes);

            // 预设置搜索目录并直接 LoadLibrary，使后续 WebView2 P/Invoke 直接复用已加载模块
            SetDllDirectory(runtimeDir);
            LoadLibrary(loaderPath);

            _extractedLoaderPath = loaderPath;
            return loaderPath;
        }

        /// <summary>
        /// 根据托管程序集简单名称映射到内嵌资源名（供 AssemblyResolve 与单元测试调用）。
        /// </summary>
        public static string MapAssemblySimpleNameToResource(string simpleName)
        {
            if (string.IsNullOrWhiteSpace(simpleName))
            {
                return null;
            }

            if (string.Equals(simpleName, "Microsoft.Web.WebView2.Core", StringComparison.OrdinalIgnoreCase))
            {
                return WebView2CoreResourceName;
            }

            if (string.Equals(simpleName, "Microsoft.Web.WebView2.WinForms", StringComparison.OrdinalIgnoreCase))
            {
                return WebView2WinFormsResourceName;
            }

            return null;
        }

        public static string ComputeShortHash(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return "empty";
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(16);
                for (int i = 0; i < 8 && i < digest.Length; i++)
                {
                    sb.Append(digest[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        public static void WriteBytesIfNeeded(string targetPath, byte[] bytes)
        {
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                throw new ArgumentException("目标路径不能为空。", "targetPath");
            }
            if (bytes == null)
            {
                throw new ArgumentNullException("bytes");
            }

            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (File.Exists(targetPath))
            {
                try
                {
                    FileInfo info = new FileInfo(targetPath);
                    if (info.Length == bytes.Length)
                    {
                        return;
                    }
                }
                catch
                {
                    return;
                }
            }

            string tempPath = targetPath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(tempPath, bytes);
                try
                {
                    if (File.Exists(targetPath))
                    {
                        File.Replace(tempPath, targetPath, null, true);
                    }
                    else
                    {
                        File.Move(tempPath, targetPath);
                    }
                }
                catch (IOException)
                {
                    // 若并发实例已写入并锁定该相同哈希路径，直接复用现有文件即可
                    if (!File.Exists(targetPath))
                    {
                        throw;
                    }
                }
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch
                    {
                    }
                }
            }
        }

        public static byte[] ReadResourceBytes(Assembly assembly, string resourceName)
        {
            if (assembly == null || string.IsNullOrEmpty(resourceName))
            {
                return null;
            }

            using (Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    return null;
                }

                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        private static Assembly ResolveEmbeddedAssembly(object sender, ResolveEventArgs args)
        {
            if (args == null || string.IsNullOrWhiteSpace(args.Name))
            {
                return null;
            }

            string simpleName;
            try
            {
                simpleName = new AssemblyName(args.Name).Name;
            }
            catch
            {
                return null;
            }

            string resourceName = MapAssemblySimpleNameToResource(simpleName);
            if (resourceName == null)
            {
                return null;
            }

            lock (SyncRoot)
            {
                Assembly cached;
                if (LoadedAssemblies.TryGetValue(simpleName, out cached))
                {
                    return cached;
                }

                byte[] asmBytes = ReadResourceBytes(typeof(EmbeddedRuntimeLoader).Assembly, resourceName);
                if (asmBytes == null || asmBytes.Length == 0)
                {
                    return null;
                }

                Assembly loaded = Assembly.Load(asmBytes);
                LoadedAssemblies[simpleName] = loaded;
                return loaded;
            }
        }
    }
}
