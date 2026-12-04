using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using QuickInsert.Models;

namespace QuickInsert.Core
{
    /// <summary>
    /// 配置加载结果与告警信息。
    /// </summary>
    public sealed class ConfigLoadResult
    {
        public AppConfig Config { get; set; }
        public bool CreatedDefault { get; set; }
        public bool RecoveredFromCorruption { get; set; }
        public string BackupFilePath { get; set; }
        public string WarningMessage { get; set; }
    }

    /// <summary>
    /// JSON 配置文件读写管理（零第三方依赖、UTF-8 原子写入、损坏自动备份兜底）。
    /// </summary>
    public sealed class ConfigManager
    {
        public const string DefaultConfigFileName = "quickinsert.config.json";
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public string ConfigFilePath { get; private set; }

        public ConfigManager(string configFilePath)
        {
            if (string.IsNullOrWhiteSpace(configFilePath))
            {
                throw new ArgumentException("配置文件路径不能为空。", "configFilePath");
            }
            ConfigFilePath = Path.GetFullPath(configFilePath);
        }

        public static string GetDefaultConfigPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, DefaultConfigFileName);
        }

        public ConfigLoadResult Load()
        {
            ConfigLoadResult result = new ConfigLoadResult();

            if (!File.Exists(ConfigFilePath))
            {
                AppConfig fresh = AppConfig.CreateDefault();
                result.Config = fresh;
                result.CreatedDefault = true;
                Save(fresh);
                return result;
            }

            try
            {
                string json = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                AppConfig loaded = DeserializeJson(json);
                if (loaded == null)
                {
                    throw new InvalidDataException("配置文件内容为空。");
                }
                loaded.Normalize();
                result.Config = loaded;
                return result;
            }
            catch (Exception ex)
            {
                string backupPath = BackupCorruptFile(ConfigFilePath);
                AppConfig fallback = AppConfig.CreateDefault();
                Save(fallback);

                result.Config = fallback;
                result.RecoveredFromCorruption = true;
                result.BackupFilePath = backupPath;
                result.WarningMessage = string.Format(
                    "检测到配置文件损坏（{0}），已自动备份至 {1} 并恢复默认配置。",
                    ex.Message,
                    Path.GetFileName(backupPath ?? ConfigFilePath));
                return result;
            }
        }

        public void Save(AppConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }
            config.Normalize();
            WriteAtomicJson(ConfigFilePath, SerializeJson(config));
        }

        public void ExportToFile(AppConfig config, string destinationPath)
        {
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }
            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                throw new ArgumentException("导出路径不能为空。", "destinationPath");
            }
            config.Normalize();
            WriteAtomicJson(Path.GetFullPath(destinationPath), SerializeJson(config));
        }

        public AppConfig ImportFromFile(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                throw new FileNotFoundException("未找到指定的配置导入文件。", sourcePath);
            }

            string json = File.ReadAllText(sourcePath, Encoding.UTF8);
            AppConfig imported = DeserializeJson(json);
            if (imported == null)
            {
                throw new InvalidDataException("导入文件不是有效的 QuickInsert 配置。");
            }
            imported.Normalize();
            return imported;
        }

        public static string SerializeJson(AppConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }

            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppConfig));
            using (MemoryStream ms = new MemoryStream())
            {
                using (XmlDictionaryWriter writer = JsonReaderWriterFactory.CreateJsonWriter(
                    ms,
                    Utf8NoBom,
                    false,
                    true,
                    "  "))
                {
                    serializer.WriteObject(writer, config);
                    writer.Flush();
                }
                return Utf8NoBom.GetString(ms.ToArray());
            }
        }

        public static AppConfig DeserializeJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            byte[] bytes = Utf8NoBom.GetBytes(json);
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppConfig));
            using (MemoryStream ms = new MemoryStream(bytes))
            {
                return (AppConfig)serializer.ReadObject(ms);
            }
        }

        /// <summary>
        /// 创建一个包含中文、多行文本、花样符号与 Emoji 的演示预设，不修改用户已有预设。
        /// </summary>
        public static PresetGroup CreateDemoPreset(IList<PresetGroup> existingPresets)
        {
            HashSet<string> usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (existingPresets != null)
            {
                for (int i = 0; i < existingPresets.Count; i++)
                {
                    if (existingPresets[i] != null && !string.IsNullOrWhiteSpace(existingPresets[i].Name))
                    {
                        usedNames.Add(existingPresets[i].Name.Trim());
                    }
                }
            }

            string baseName = "演示预设";
            string finalName = baseName;
            int suffix = 2;
            while (usedNames.Contains(finalName))
            {
                finalName = string.Format("{0} ({1})", baseName, suffix);
                suffix++;
            }

            PresetGroup demo = new PresetGroup();
            demo.Id = Guid.NewGuid().ToString("N");
            demo.Name = finalName;

            demo.SetMapping("1", "客服问候（多行中文）", "您好！感谢您的咨询，请问有什么可以帮到您？\r\n这边已收到您的消息，正在为您优先核实处理。", true);
            demo.SetMapping("2", "收到确认（带 Emoji）", "收到啦 ✅ 马上为您安排处理，请稍候片刻 🚀", true);
            demo.SetMapping("3", "花样分割签名", "✦━━━━━━━━━━━━━━✦\r\n  ★ 𝑄𝑢𝑖𝑐𝑘𝐼𝑛𝑠𝑒𝑟𝑡 · 效率快录 ★\r\n✦━━━━━━━━━━━━━━✦", true);
            demo.SetMapping("4", "会议纪要模板", "【会议同步】\r\n1. 当前进展：\r\n2. 风险与阻塞：\r\n3. 下一步计划：", true);
            demo.SetMapping("A", "感谢结束语", "非常感谢您的耐心等待与支持，祝您生活愉快！🌟", true);
            demo.SetMapping("Q", "稍后回复提示", "不好意思，目前正在处理紧急事项，预计 10 分钟后第一时间回复您 🙏", true);

            return demo;
        }

        private static void WriteAtomicJson(string targetPath, string jsonContent)
        {
            string directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = targetPath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                byte[] bytes = Utf8NoBom.GetBytes(jsonContent);
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }

                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Replace(tempPath, targetPath, null, true);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        File.Copy(tempPath, targetPath, true);
                        File.Delete(tempPath);
                    }
                    catch (IOException)
                    {
                        File.Copy(tempPath, targetPath, true);
                        File.Delete(tempPath);
                    }
                }
                else
                {
                    File.Move(tempPath, targetPath);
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
                        // 忽略临时文件清理失败
                    }
                }
            }
        }

        private static string BackupCorruptFile(string sourcePath)
        {
            try
            {
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string backupPath = string.Format("{0}.corrupt.{1}.bak", sourcePath, stamp);
                if (File.Exists(sourcePath))
                {
                    File.Copy(sourcePath, backupPath, true);
                }
                return backupPath;
            }
            catch
            {
                return null;
            }
        }
    }
}
