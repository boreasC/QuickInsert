using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace QuickInsert.Models
{
    /// <summary>
    /// 文本插入引擎工作模式。
    /// </summary>
    public enum InsertMode
    {
        /// <summary>
        /// 剪贴板保护粘贴（默认）：备份原文本 → 写入目标文本 → Ctrl+V → 延迟自动恢复。
        /// </summary>
        ClipboardPaste = 0,

        /// <summary>
        /// Unicode 直接键入（SendInput + KEYEVENTF_UNICODE）。
        /// </summary>
        UnicodeTyping = 1
    }

    /// <summary>
    /// 单个按键的文本映射项。
    /// </summary>
    [DataContract]
    public sealed class KeyMapping
    {
        [DataMember(Name = "key", Order = 1)]
        public string Key { get; set; }

        [DataMember(Name = "label", Order = 2)]
        public string Label { get; set; }

        [DataMember(Name = "content", Order = 3)]
        public string Content { get; set; }

        [DataMember(Name = "enabled", Order = 4)]
        public bool Enabled { get; set; }

        public KeyMapping()
        {
            Key = string.Empty;
            Label = string.Empty;
            Content = string.Empty;
            Enabled = true;
        }

        public KeyMapping Clone()
        {
            return new KeyMapping
            {
                Key = Key ?? string.Empty,
                Label = Label ?? string.Empty,
                Content = Content ?? string.Empty,
                Enabled = Enabled
            };
        }

        public bool HasEffectiveContent()
        {
            return !string.IsNullOrEmpty(Content);
        }

        public bool IsActiveForTrigger()
        {
            return Enabled && !string.IsNullOrEmpty(Content);
        }
    }

    /// <summary>
    /// 一组可随时切换的预设映射方案。
    /// </summary>
    [DataContract]
    public sealed class PresetGroup
    {
        [DataMember(Name = "id", Order = 1)]
        public string Id { get; set; }

        [DataMember(Name = "name", Order = 2)]
        public string Name { get; set; }

        [DataMember(Name = "mappings", Order = 3)]
        public List<KeyMapping> Mappings { get; set; }

        public PresetGroup()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "默认预设";
            Mappings = new List<KeyMapping>();
        }

        public KeyMapping FindMapping(string keyId)
        {
            string normalized = KeyCatalog.NormalizeKeyId(keyId);
            if (normalized == null || Mappings == null)
            {
                return null;
            }

            for (int i = 0; i < Mappings.Count; i++)
            {
                KeyMapping item = Mappings[i];
                if (item != null && string.Equals(item.Key, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return item;
                }
            }
            return null;
        }

        public void SetMapping(string keyId, string label, string content, bool enabled)
        {
            string normalized = KeyCatalog.NormalizeKeyId(keyId);
            if (normalized == null)
            {
                return;
            }

            if (Mappings == null)
            {
                Mappings = new List<KeyMapping>();
            }

            string safeLabel = label ?? string.Empty;
            string safeContent = content ?? string.Empty;

            KeyMapping existing = FindMapping(normalized);
            if (string.IsNullOrEmpty(safeLabel) && string.IsNullOrEmpty(safeContent))
            {
                if (existing != null)
                {
                    Mappings.Remove(existing);
                }
                return;
            }

            if (existing == null)
            {
                existing = new KeyMapping();
                existing.Key = normalized;
                Mappings.Add(existing);
            }

            existing.Key = normalized;
            existing.Label = safeLabel;
            existing.Content = safeContent;
            existing.Enabled = enabled;
            SortMappings();
        }

        public void ClearMapping(string keyId)
        {
            KeyMapping existing = FindMapping(keyId);
            if (existing != null && Mappings != null)
            {
                Mappings.Remove(existing);
            }
        }

        public int CountConfigured()
        {
            if (Mappings == null)
            {
                return 0;
            }
            int count = 0;
            for (int i = 0; i < Mappings.Count; i++)
            {
                if (Mappings[i] != null && Mappings[i].HasEffectiveContent())
                {
                    count++;
                }
            }
            return count;
        }

        public int CountActive()
        {
            if (Mappings == null)
            {
                return 0;
            }
            int count = 0;
            for (int i = 0; i < Mappings.Count; i++)
            {
                if (Mappings[i] != null && Mappings[i].IsActiveForTrigger())
                {
                    count++;
                }
            }
            return count;
        }

        public Dictionary<string, string> BuildActiveLookup()
        {
            Dictionary<string, string> lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (Mappings == null)
            {
                return lookup;
            }
            for (int i = 0; i < Mappings.Count; i++)
            {
                KeyMapping item = Mappings[i];
                if (item == null || !item.IsActiveForTrigger())
                {
                    continue;
                }
                string normalized = KeyCatalog.NormalizeKeyId(item.Key);
                if (normalized != null)
                {
                    lookup[normalized] = item.Content;
                }
            }
            return lookup;
        }

        public PresetGroup Clone(string newName)
        {
            PresetGroup copy = new PresetGroup();
            copy.Id = Guid.NewGuid().ToString("N");
            copy.Name = string.IsNullOrWhiteSpace(newName) ? (Name + " 副本") : newName.Trim();
            copy.Mappings = new List<KeyMapping>();
            if (Mappings != null)
            {
                for (int i = 0; i < Mappings.Count; i++)
                {
                    if (Mappings[i] != null)
                    {
                        copy.Mappings.Add(Mappings[i].Clone());
                    }
                }
            }
            copy.SortMappings();
            return copy;
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(Id))
            {
                Id = Guid.NewGuid().ToString("N");
            }
            if (string.IsNullOrWhiteSpace(Name))
            {
                Name = "未命名预设";
            }
            else
            {
                Name = Name.Trim();
            }

            List<KeyMapping> clean = new List<KeyMapping>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Mappings != null)
            {
                for (int i = 0; i < Mappings.Count; i++)
                {
                    KeyMapping item = Mappings[i];
                    if (item == null)
                    {
                        continue;
                    }
                    string normalizedKey = KeyCatalog.NormalizeKeyId(item.Key);
                    if (normalizedKey == null || seen.Contains(normalizedKey))
                    {
                        continue;
                    }
                    string safeLabel = item.Label ?? string.Empty;
                    string safeContent = item.Content ?? string.Empty;
                    if (string.IsNullOrEmpty(safeLabel) && string.IsNullOrEmpty(safeContent))
                    {
                        continue;
                    }
                    seen.Add(normalizedKey);
                    clean.Add(new KeyMapping
                    {
                        Key = normalizedKey,
                        Label = safeLabel,
                        Content = safeContent,
                        Enabled = item.Enabled
                    });
                }
            }

            Mappings = clean;
            SortMappings();
        }

        public void SortMappings()
        {
            if (Mappings == null || Mappings.Count <= 1)
            {
                return;
            }
            Mappings.Sort(delegate (KeyMapping a, KeyMapping b)
            {
                KeyDefinition da = KeyCatalog.GetDefinition(a != null ? a.Key : null);
                KeyDefinition db = KeyCatalog.GetDefinition(b != null ? b.Key : null);
                int oa = da != null ? da.SortOrder : int.MaxValue;
                int ob = db != null ? db.SortOrder : int.MaxValue;
                return oa.CompareTo(ob);
            });
        }

        public override string ToString()
        {
            return Name ?? "默认预设";
        }
    }

    /// <summary>
    /// 应用程序持久化根配置模型（对应 quickinsert.config.json）。
    /// </summary>
    [DataContract]
    public sealed class AppConfig
    {
        public const int CurrentSchemaVersion = 1;
        public const int DefaultClipboardRestoreDelayMs = 150;
        public const int DefaultClickFocusDelayMs = 50;

        [DataMember(Name = "version", Order = 1)]
        public int Version { get; set; }

        [DataMember(Name = "toggleHotkey", Order = 2)]
        public string ToggleHotkey { get; set; }

        [DataMember(Name = "insertMode", Order = 3)]
        public string InsertModeName { get; set; }

        [DataMember(Name = "clipboardRestoreDelayMs", Order = 4)]
        public int ClipboardRestoreDelayMs { get; set; }

        [DataMember(Name = "clickBeforeInsert", Order = 5)]
        public bool ClickBeforeInsert { get; set; }

        [DataMember(Name = "clickFocusDelayMs", Order = 6)]
        public int ClickFocusDelayMs { get; set; }

        [DataMember(Name = "mapNumPadDigits", Order = 7)]
        public bool MapNumPadDigits { get; set; }

        [DataMember(Name = "showFloatingIndicator", Order = 8)]
        public bool ShowFloatingIndicator { get; set; }

        [DataMember(Name = "minimizeToTrayOnClose", Order = 9)]
        public bool MinimizeToTrayOnClose { get; set; }

        [DataMember(Name = "launchAtStartup", Order = 10)]
        public bool LaunchAtStartup { get; set; }

        [DataMember(Name = "floatX", Order = 11)]
        public int? FloatX { get; set; }

        [DataMember(Name = "floatY", Order = 12)]
        public int? FloatY { get; set; }

        [DataMember(Name = "activePresetId", Order = 13)]
        public string ActivePresetId { get; set; }

        [DataMember(Name = "presets", Order = 14)]
        public List<PresetGroup> Presets { get; set; }

        public AppConfig()
        {
            Version = CurrentSchemaVersion;
            ToggleHotkey = KeyCatalog.DefaultToggleHotkey;
            InsertModeName = InsertMode.ClipboardPaste.ToString();
            ClipboardRestoreDelayMs = DefaultClipboardRestoreDelayMs;
            ClickBeforeInsert = false;
            ClickFocusDelayMs = DefaultClickFocusDelayMs;
            MapNumPadDigits = true;
            ShowFloatingIndicator = true;
            MinimizeToTrayOnClose = true;
            LaunchAtStartup = false;
            FloatX = null;
            FloatY = null;
            Presets = new List<PresetGroup>();
        }

        public static AppConfig CreateDefault()
        {
            AppConfig cfg = new AppConfig();
            PresetGroup defaultPreset = new PresetGroup();
            defaultPreset.Id = "default";
            defaultPreset.Name = "默认预设";
            cfg.Presets.Add(defaultPreset);
            cfg.ActivePresetId = defaultPreset.Id;
            return cfg;
        }

        public InsertMode GetInsertMode()
        {
            if (string.Equals(InsertModeName, InsertMode.UnicodeTyping.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return InsertMode.UnicodeTyping;
            }
            return InsertMode.ClipboardPaste;
        }

        public void SetInsertMode(InsertMode mode)
        {
            InsertModeName = mode.ToString();
        }

        public PresetGroup GetActivePreset()
        {
            if (Presets == null || Presets.Count == 0)
            {
                Normalize();
            }

            for (int i = 0; i < Presets.Count; i++)
            {
                if (string.Equals(Presets[i].Id, ActivePresetId, StringComparison.OrdinalIgnoreCase))
                {
                    return Presets[i];
                }
            }

            ActivePresetId = Presets[0].Id;
            return Presets[0];
        }

        /// <summary>
        /// 规范化反序列化后的配置字段，防止缺省值或越界值引发异常。
        /// </summary>
        public void Normalize()
        {
            if (Version <= 0)
            {
                Version = CurrentSchemaVersion;
            }

            ToggleHotkey = KeyCatalog.NormalizeToggleHotkeyName(ToggleHotkey);
            InsertModeName = GetInsertMode().ToString();

            if (ClipboardRestoreDelayMs < 30 || ClipboardRestoreDelayMs > 3000)
            {
                ClipboardRestoreDelayMs = DefaultClipboardRestoreDelayMs;
            }

            if (ClickFocusDelayMs < 10 || ClickFocusDelayMs > 1000)
            {
                ClickFocusDelayMs = DefaultClickFocusDelayMs;
            }

            if (Presets == null)
            {
                Presets = new List<PresetGroup>();
            }

            List<PresetGroup> validPresets = new List<PresetGroup>();
            HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Presets.Count; i++)
            {
                PresetGroup group = Presets[i];
                if (group == null)
                {
                    continue;
                }
                group.Normalize();
                if (seenIds.Contains(group.Id))
                {
                    group.Id = Guid.NewGuid().ToString("N");
                }
                seenIds.Add(group.Id);
                validPresets.Add(group);
            }

            if (validPresets.Count == 0)
            {
                PresetGroup fallback = new PresetGroup();
                fallback.Id = "default";
                fallback.Name = "默认预设";
                validPresets.Add(fallback);
            }

            Presets = validPresets;

            bool foundActive = false;
            for (int i = 0; i < Presets.Count; i++)
            {
                if (string.Equals(Presets[i].Id, ActivePresetId, StringComparison.OrdinalIgnoreCase))
                {
                    ActivePresetId = Presets[i].Id;
                    foundActive = true;
                    break;
                }
            }
            if (!foundActive)
            {
                ActivePresetId = Presets[0].Id;
            }
        }
    }
}
