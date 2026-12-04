using System;
using System.IO;
using QuickInsert.Core;
using QuickInsert.Models;
using Xunit;

namespace QuickInsert.Tests
{
    public sealed class ConfigManagerTests : IDisposable
    {
        private readonly string _tempDir;

        public ConfigManagerTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "QuickInsert_Tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDir))
                {
                    Directory.Delete(_tempDir, true);
                }
            }
            catch
            {
            }
        }

        [Fact]
        public void FirstLoad_CreatesCleanDefaultConfigWithNoForcedMappings()
        {
            string path = Path.Combine(_tempDir, ConfigManager.DefaultConfigFileName);
            ConfigManager manager = new ConfigManager(path);

            ConfigLoadResult result = manager.Load();

            Assert.True(result.CreatedDefault);
            Assert.False(result.RecoveredFromCorruption);
            Assert.True(File.Exists(path));
            Assert.Equal("F8", result.Config.ToggleHotkey);
            Assert.Equal(InsertMode.ClipboardPaste, result.Config.GetInsertMode());
            Assert.False(result.Config.ClickBeforeInsert);
            Assert.True(result.Config.MapNumPadDigits);
            Assert.True(result.Config.ShowFloatingIndicator);
            Assert.Single(result.Config.Presets);
            Assert.Equal(0, result.Config.GetActivePreset().CountConfigured());
        }

        [Fact]
        public void JsonRoundTrip_PreservesChineseMultilineFancySymbolsAndEmojisLosslessly()
        {
            string path = Path.Combine(_tempDir, ConfigManager.DefaultConfigFileName);
            ConfigManager manager = new ConfigManager(path);

            AppConfig cfg = AppConfig.CreateDefault();
            cfg.ToggleHotkey = "Pause";
            cfg.SetInsertMode(InsertMode.UnicodeTyping);
            cfg.ClipboardRestoreDelayMs = 240;
            cfg.ClickBeforeInsert = true;
            cfg.MapNumPadDigits = false;
            cfg.FloatX = 1234;
            cfg.FloatY = 678;

            string fancyText = "你好世界！\r\n✦★ 𝑄𝑢𝑖𝑐𝑘𝐼𝑛𝑠𝑒𝑟𝑡 · 花样字体 ★✦\r\nEmoji 测试：✅🚀🌟🙏👨‍👩‍👧‍👦";
            cfg.GetActivePreset().SetMapping("1", "综合测试", fancyText, true);
            cfg.GetActivePreset().SetMapping("Z", "已禁用项", "备用文本", false);

            PresetGroup second = new PresetGroup { Name = "客服话术" };
            second.SetMapping("A", "问候", "您好，请问有什么可以帮您？", true);
            cfg.Presets.Add(second);
            cfg.ActivePresetId = second.Id;

            manager.Save(cfg);

            // 确认原子写不残留临时文件
            string[] tmpFiles = Directory.GetFiles(_tempDir, "*.tmp.*");
            Assert.Empty(tmpFiles);

            ConfigLoadResult reloaded = manager.Load();
            Assert.False(reloaded.RecoveredFromCorruption);
            Assert.Equal("Pause", reloaded.Config.ToggleHotkey);
            Assert.Equal(InsertMode.UnicodeTyping, reloaded.Config.GetInsertMode());
            Assert.Equal(240, reloaded.Config.ClipboardRestoreDelayMs);
            Assert.True(reloaded.Config.ClickBeforeInsert);
            Assert.False(reloaded.Config.MapNumPadDigits);
            Assert.Equal(1234, reloaded.Config.FloatX);
            Assert.Equal(678, reloaded.Config.FloatY);
            Assert.Equal(2, reloaded.Config.Presets.Count);
            Assert.Equal("客服话术", reloaded.Config.GetActivePreset().Name);

            KeyMapping m1 = reloaded.Config.Presets[0].FindMapping("1");
            Assert.NotNull(m1);
            Assert.Equal("综合测试", m1.Label);
            Assert.Equal(fancyText, m1.Content);
            Assert.True(m1.Enabled);

            KeyMapping mZ = reloaded.Config.Presets[0].FindMapping("Z");
            Assert.NotNull(mZ);
            Assert.False(mZ.Enabled);
        }

        [Fact]
        public void CorruptConfigFile_IsBackedUpAndRecoveredGracefully()
        {
            string path = Path.Combine(_tempDir, ConfigManager.DefaultConfigFileName);
            File.WriteAllText(path, "{ broken json !!! [not valid");

            ConfigManager manager = new ConfigManager(path);
            ConfigLoadResult result = manager.Load();

            Assert.True(result.RecoveredFromCorruption);
            Assert.NotNull(result.Config);
            Assert.NotNull(result.BackupFilePath);
            Assert.True(File.Exists(result.BackupFilePath));
            Assert.Contains("broken json", File.ReadAllText(result.BackupFilePath));

            // 恢复后的配置文件应可正常再次读取
            ConfigLoadResult secondLoad = manager.Load();
            Assert.False(secondLoad.RecoveredFromCorruption);
            Assert.Equal("F8", secondLoad.Config.ToggleHotkey);
        }

        [Fact]
        public void ExportAndImport_AndDemoPreset_WorkProperly()
        {
            string configPath = Path.Combine(_tempDir, ConfigManager.DefaultConfigFileName);
            string exportPath = Path.Combine(_tempDir, "exported.json");
            ConfigManager manager = new ConfigManager(configPath);

            AppConfig cfg = AppConfig.CreateDefault();
            PresetGroup demo1 = ConfigManager.CreateDemoPreset(cfg.Presets);
            cfg.Presets.Add(demo1);
            PresetGroup demo2 = ConfigManager.CreateDemoPreset(cfg.Presets);
            cfg.Presets.Add(demo2);

            Assert.Equal("演示预设", demo1.Name);
            Assert.Equal("演示预设 (2)", demo2.Name);
            Assert.True(demo1.CountActive() >= 5);

            // 测试复制预设
            PresetGroup cloned = demo1.Clone("我的自定义副本");
            Assert.NotEqual(demo1.Id, cloned.Id);
            Assert.Equal("我的自定义副本", cloned.Name);
            Assert.Equal(demo1.Mappings.Count, cloned.Mappings.Count);

            cfg.Presets.Add(cloned);
            manager.ExportToFile(cfg, exportPath);

            AppConfig imported = manager.ImportFromFile(exportPath);
            Assert.Equal(4, imported.Presets.Count);
            Assert.Equal("我的自定义副本", imported.Presets[3].Name);
        }
    }
}
