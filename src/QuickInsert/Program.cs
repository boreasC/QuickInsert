using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;
using QuickInsert.Core;
using QuickInsert.UI;

namespace QuickInsert
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\QuickInsert_SingleInstance_Mutex_v1";
        private const string ShowInstanceMessageName = "QuickInsert_ShowMainWindow_Message_v1";

        [STAThread]
        private static int Main(string[] args)
        {
            // 严禁在 Main 方法体中直接引用任何 WebView2 类型或含 WebView2 字段的窗体类，
            // 防止 CLR JIT 在 AssemblyResolve 注册前就尝试解析 Microsoft.Web.WebView2.* 程序集。
            EmbeddedRuntimeLoader.Initialize();
            return RunApplication(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunApplication(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool smokeTest = HasArg(args, "--smoke-test");
            string devUrl = GetArgValue(args, "--dev-url");

            if (smokeTest)
            {
                return RunSmokeTest(devUrl);
            }

            uint showMessage = NativeMethods.RegisterWindowMessage(ShowInstanceMessageName);

            bool createdNew;
            using (Mutex singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (showMessage != 0)
                    {
                        NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, showMessage, IntPtr.Zero, IntPtr.Zero);
                    }
                    return 0;
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += OnUiThreadException;
                AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

                ConfigManager configManager = new ConfigManager(ConfigManager.GetDefaultConfigPath());
                using (MainForm mainForm = new MainForm(configManager, showMessage, false, devUrl, null))
                {
                    Application.Run(mainForm);
                }
            }

            return 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunSmokeTest(string devUrl)
        {
            // 使用独立隔离的临时目录与独立 Mutex，绝不干扰用户正在使用的正式实例
            string smokeId = Guid.NewGuid().ToString("N");
            string smokeMutexName = @"Local\QuickInsert_SmokeTest_Mutex_" + smokeId;
            string tempDir = Path.Combine(Path.GetTempPath(), "QuickInsert_Smoke_" + smokeId);
            string tempUserDataDir = Path.Combine(tempDir, "WebView2Data");
            Directory.CreateDirectory(tempDir);

            bool createdNew;
            using (Mutex smokeMutex = new Mutex(true, smokeMutexName, out createdNew))
            {
                try
                {
                    string tempConfigPath = Path.Combine(tempDir, ConfigManager.DefaultConfigFileName);
                    ConfigManager configManager = new ConfigManager(tempConfigPath);

                    using (MainForm form = new MainForm(configManager, 0, true, devUrl, tempUserDataDir))
                    {
                        form.Opacity = 0;
                        form.ShowInTaskbar = false;

                        Exception verificationError = null;
                        form.Shown += async delegate
                        {
                            try
                            {
                                await form.RunSmokeSelfCheckAsync();
                            }
                            catch (Exception ex)
                            {
                                verificationError = ex;
                            }
                            finally
                            {
                                if (!form.IsDisposed)
                                {
                                    form.Close();
                                }
                            }
                        };

                        Application.Run(form);

                        if (verificationError != null)
                        {
                            Console.Error.WriteLine("SMOKE_TEST_FAILED: " + verificationError);
                            return 2;
                        }
                    }

                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("SMOKE_TEST_EXCEPTION: " + ex);
                    return 3;
                }
                finally
                {
                    // 给 WebView2 进程释放文件句柄留极短缓冲再清理临时目录
                    TryDeleteDirectoryWithRetry(tempDir);
                }
            }
        }

        private static void TryDeleteDirectoryWithRetry(string path)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    if (Directory.Exists(path))
                    {
                        Directory.Delete(path, true);
                    }
                    return;
                }
                catch
                {
                    Thread.Sleep(150);
                }
            }
        }

        private static bool HasArg(string[] args, string expected)
        {
            if (args == null)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], expected, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetArgValue(string[] args, string flagName)
        {
            if (args == null || args.Length == 0)
            {
                return null;
            }
            string prefix = flagName + "=";
            for (int i = 0; i < args.Length; i++)
            {
                string current = args[i];
                if (string.IsNullOrWhiteSpace(current))
                {
                    continue;
                }
                if (string.Equals(current, flagName, StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        return args[i + 1].Trim();
                    }
                    return null;
                }
                if (current.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    string val = current.Substring(prefix.Length).Trim();
                    return string.IsNullOrWhiteSpace(val) ? null : val;
                }
            }
            return null;
        }

        private static void OnUiThreadException(object sender, ThreadExceptionEventArgs e)
        {
            MessageBox.Show(
                "QuickInsert 遇到未预期错误：\r\n" + (e.Exception != null ? e.Exception.Message : "未知错误"),
                "QuickInsert 错误",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception;
            if (ex != null)
            {
                MessageBox.Show(
                    "QuickInsert 遇到严重错误即将退出：\r\n" + ex.Message,
                    "QuickInsert 严重错误",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}
