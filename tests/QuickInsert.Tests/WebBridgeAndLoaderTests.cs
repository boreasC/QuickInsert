using System;
using System.IO;
using System.Text;
using QuickInsert.Core;
using QuickInsert.Models;
using Xunit;

namespace QuickInsert.Tests
{
    public sealed class WebBridgeAndLoaderTests
    {
        private sealed class FakeBridgeHost : IWebBridgeHost
        {
            public AppConfig Config = AppConfig.CreateDefault();
            public bool FastInsertEnabled;
            public bool IsEditingPaused = false;
            public string Theme = "light";
            public bool ReadyCalled;
            public string LastReadyTheme;
            public int? SavedFloatX;
            public int? SavedFloatY;

            public BridgeInitState GetInitialState()
            {
                return new BridgeInitState
                {
                    Config = Config,
                    FastInsertEnabled = FastInsertEnabled,
                    IsEditingPaused = IsEditingPaused,
                    ConfigFilePath = @"C:\Temp\quickinsert.config.json",
                    Theme = Theme
                };
            }

            public void OnFrontendReady(string theme)
            {
                ReadyCalled = true;
                LastReadyTheme = theme;
                Theme = theme;
            }

            public bool SetFastInsertEnabled(bool enabled)
            {
                FastInsertEnabled = enabled;
                return FastInsertEnabled;
            }

            public bool ToggleFastInsert()
            {
                FastInsertEnabled = !FastInsertEnabled;
                return FastInsertEnabled;
            }

            public AppConfig SaveConfig(AppConfig config)
            {
                config.Normalize();
                Config = config;
                return Config;
            }

            public string SetTheme(string theme)
            {
                Theme = theme;
                return Theme;
            }

            public AppConfig SetLaunchAtStartup(bool enabled)
            {
                Config.LaunchAtStartup = enabled;
                return Config;
            }

            public BridgeDemoResult LoadDemoPreset()
            {
                PresetGroup demo = ConfigManager.CreateDemoPreset(Config.Presets);
                Config.Presets.Add(demo);
                Config.ActivePresetId = demo.Id;
                return new BridgeDemoResult
                {
                    Config = Config,
                    DemoPreset = demo
                };
            }

            public BridgeImportResult ImportConfig()
            {
                return new BridgeImportResult { Cancelled = true };
            }

            public BridgeExportResult ExportConfig(AppConfig config)
            {
                return new BridgeExportResult
                {
                    Cancelled = false,
                    FileName = "quickinsert.config.json",
                    Message = "已导出配置文件 quickinsert.config.json"
                };
            }

            public string OpenConfigFolder()
            {
                return "已在资源管理器中定位配置文件";
            }

            public void SaveFloatPosition(int x, int y)
            {
                SavedFloatX = x;
                SavedFloatY = y;
            }
        }

        [Fact]
        public void WebBridge_InitAndReadyHandshake_ReturnsConfigAndMarksReady()
        {
            FakeBridgeHost host = new FakeBridgeHost();
            WebBridge bridge = new WebBridge(host);

            string initRes = bridge.HandleRequestJson("{\"id\":\"req1\",\"type\":\"app:init\"}");
            Assert.Contains("\"id\":\"req1\"", initRes);
            Assert.Contains("\"ok\":true", initRes);
            Assert.Contains("\"runtime\":\"webview2\"", initRes);
            Assert.Contains("\"toggleHotkey\":\"F8\"", initRes);

            string readyRes = bridge.HandleRequestJson("{\"id\":\"req2\",\"type\":\"ready\",\"payload\":{\"theme\":\"dark\"}}");
            Assert.True(host.ReadyCalled);
            Assert.Equal("dark", host.LastReadyTheme);
            Assert.Contains("\"ok\":true", readyRes);
            Assert.Contains("\"ready\":true", readyRes);
        }

        [Fact]
        public void WebBridge_ToggleSaveThemeDemoAndPosition_UpdateHostCorrectly()
        {
            FakeBridgeHost host = new FakeBridgeHost();
            WebBridge bridge = new WebBridge(host);

            string enableRes = bridge.HandleRequestJson("{\"id\":\"1\",\"type\":\"setActive\",\"payload\":{\"active\":true}}");
            Assert.True(host.FastInsertEnabled);
            Assert.Contains("\"fastInsertEnabled\":true", enableRes);

            string toggleRes = bridge.HandleRequestJson("{\"id\":\"2\",\"type\":\"toggleActive\"}");
            Assert.False(host.FastInsertEnabled);
            Assert.Contains("\"fastInsertEnabled\":false", toggleRes);

            string themeRes = bridge.HandleRequestJson("{\"id\":\"3\",\"type\":\"setTheme\",\"payload\":{\"theme\":\"DARK\"}}");
            Assert.Equal("dark", host.Theme);
            Assert.Contains("\"theme\":\"dark\"", themeRes);

            string invalidThemeRes = bridge.HandleRequestJson("{\"id\":\"4\",\"type\":\"setTheme\",\"payload\":{\"theme\":\"unknown\"}}");
            Assert.Equal("light", host.Theme);
            Assert.Contains("\"theme\":\"light\"", invalidThemeRes);

            string demoRes = bridge.HandleRequestJson("{\"id\":\"5\",\"type\":\"loadDemoPreset\"}");
            Assert.Equal(2, host.Config.Presets.Count);
            Assert.Contains("\"demoPreset\":", demoRes);

            string posRes = bridge.HandleRequestJson("{\"id\":\"6\",\"type\":\"float:savePosition\",\"payload\":{\"x\":1280,\"y\":640}}");
            Assert.Contains("\"ok\":true", posRes);
            Assert.Equal(1280, host.SavedFloatX);
            Assert.Equal(640, host.SavedFloatY);
        }

        [Fact]
        public void WebBridge_UnsupportedOrInvalidJson_ReturnsErrorEnvelope()
        {
            FakeBridgeHost host = new FakeBridgeHost();
            WebBridge bridge = new WebBridge(host);

            string unknownRes = bridge.HandleRequestJson("{\"id\":\"err1\",\"type\":\"nonexistent:op\"}");
            Assert.Contains("\"id\":\"err1\"", unknownRes);
            Assert.Contains("\"ok\":false", unknownRes);
            Assert.Contains("不支持的 Bridge 操作类型", unknownRes);

            string brokenRes = bridge.HandleRequestJson("{not-valid-json");
            Assert.Contains("\"ok\":false", brokenRes);
        }

        [Fact]
        public void WebBridge_SerializeStateChangedEvent_ProducesExpectedEventJson()
        {
            string evt = WebBridge.SerializeStateChangedEvent(true, false, null, "状态已同步", "dark");
            Assert.Contains("\"event\":\"state:changed\"", evt);
            Assert.Contains("\"fastInsertEnabled\":true", evt);
            Assert.Contains("\"theme\":\"dark\"", evt);
            Assert.Contains("状态已同步", evt);
        }

        [Fact]
        public void EmbeddedRuntimeLoader_ResourceMappingHashAndIdempotentWrite_WorkCorrectly()
        {
            Assert.Equal(
                EmbeddedRuntimeLoader.WebView2CoreResourceName,
                EmbeddedRuntimeLoader.MapAssemblySimpleNameToResource("Microsoft.Web.WebView2.Core"));
            Assert.Equal(
                EmbeddedRuntimeLoader.WebView2WinFormsResourceName,
                EmbeddedRuntimeLoader.MapAssemblySimpleNameToResource("Microsoft.Web.WebView2.WinForms"));
            Assert.Null(EmbeddedRuntimeLoader.MapAssemblySimpleNameToResource("System.Windows.Forms"));

            byte[] sample = Encoding.UTF8.GetBytes("QuickInsert-LiquidGlass-Check");
            string h1 = EmbeddedRuntimeLoader.ComputeShortHash(sample);
            string h2 = EmbeddedRuntimeLoader.ComputeShortHash(sample);
            Assert.Equal(16, h1.Length);
            Assert.Equal(h1, h2);

            string tempDir = Path.Combine(Path.GetTempPath(), "QuickInsert_LoaderTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                string filePath = Path.Combine(tempDir, "nested", "asset.bin");
                EmbeddedRuntimeLoader.WriteBytesIfNeeded(filePath, sample);
                Assert.True(File.Exists(filePath));
                Assert.Equal(sample, File.ReadAllBytes(filePath));

                // 再次写入相同内容应幂等跳过且无临时文件残留
                EmbeddedRuntimeLoader.WriteBytesIfNeeded(filePath, sample);
                Assert.Single(Directory.GetFiles(Path.GetDirectoryName(filePath)));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }
    }
}
