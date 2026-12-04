using System;
using System.IO;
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
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool smokeTest = HasArg(args, "--smoke-test");
            if (smokeTest)
            {
                return RunSmokeTest();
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
                using (MainForm mainForm = new MainForm(configManager, showMessage, false))
                {
                    Application.Run(mainForm);
                }
            }

            return 0;
        }

        private static int RunSmokeTest()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "QuickInsert_Smoke_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string tempConfigPath = Path.Combine(tempDir, ConfigManager.DefaultConfigFileName);
                ConfigManager configManager = new ConfigManager(tempConfigPath);

                using (MainForm form = new MainForm(configManager, 0, true))
                {
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;

                    Exception verificationError = null;
                    form.Shown += delegate
                    {
                        try
                        {
                            form.RunSmokeSelfCheck();
                        }
                        catch (Exception ex)
                        {
                            verificationError = ex;
                        }
                        finally
                        {
                            form.Close();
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
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch
                {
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
