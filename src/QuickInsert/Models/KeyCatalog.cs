using System;
using System.Collections.Generic;

namespace QuickInsert.Models
{
    /// <summary>
    /// 单个可映射按键的定义。
    /// </summary>
    public sealed class KeyDefinition
    {
        public string KeyId { get; private set; }
        public string DisplayName { get; private set; }
        public int PrimaryVkCode { get; private set; }
        public int NumPadVkCode { get; private set; }
        public bool IsDigit { get; private set; }
        public int SortOrder { get; private set; }

        public KeyDefinition(string keyId, string displayName, int primaryVkCode, int numPadVkCode, bool isDigit, int sortOrder)
        {
            KeyId = keyId;
            DisplayName = displayName;
            PrimaryVkCode = primaryVkCode;
            NumPadVkCode = numPadVkCode;
            IsDigit = isDigit;
            SortOrder = sortOrder;
        }
    }

    /// <summary>
    /// 总开关热键可选项定义。
    /// </summary>
    public sealed class ToggleHotkeyOption
    {
        public string Name { get; private set; }
        public string DisplayText { get; private set; }
        public int VkCode { get; private set; }

        public ToggleHotkeyOption(string name, string displayText, int vkCode)
        {
            Name = name;
            DisplayText = displayText;
            VkCode = vkCode;
        }

        public override string ToString()
        {
            return DisplayText;
        }
    }

    /// <summary>
    /// 36 个标准单键（1–9、0、A–Z）与总开关热键的统一目录。
    /// </summary>
    public static class KeyCatalog
    {
        private static readonly List<KeyDefinition> _allKeys;
        private static readonly Dictionary<string, KeyDefinition> _byId;
        private static readonly Dictionary<int, string> _primaryVkToId;
        private static readonly Dictionary<int, string> _numPadVkToId;
        private static readonly List<ToggleHotkeyOption> _toggleHotkeys;
        private static readonly Dictionary<string, ToggleHotkeyOption> _toggleByName;

        public const string DefaultToggleHotkey = "F8";

        static KeyCatalog()
        {
            _allKeys = new List<KeyDefinition>(36);
            _byId = new Dictionary<string, KeyDefinition>(StringComparer.OrdinalIgnoreCase);
            _primaryVkToId = new Dictionary<int, string>();
            _numPadVkToId = new Dictionary<int, string>();

            int order = 0;

            // 数字 1-9
            for (int d = 1; d <= 9; d++)
            {
                string id = d.ToString();
                RegisterKey(new KeyDefinition(id, id, 0x30 + d, 0x60 + d, true, order++));
            }

            // 数字 0
            RegisterKey(new KeyDefinition("0", "0", 0x30, 0x60, true, order++));

            // 字母 A-Z
            for (char c = 'A'; c <= 'Z'; c++)
            {
                string id = c.ToString();
                RegisterKey(new KeyDefinition(id, id, (int)c, 0, false, order++));
            }

            _toggleHotkeys = new List<ToggleHotkeyOption>
            {
                new ToggleHotkeyOption("F6", "F6", 0x75),
                new ToggleHotkeyOption("F7", "F7", 0x76),
                new ToggleHotkeyOption("F8", "F8（默认）", 0x77),
                new ToggleHotkeyOption("F9", "F9", 0x78),
                new ToggleHotkeyOption("F10", "F10", 0x79),
                new ToggleHotkeyOption("F11", "F11", 0x7A),
                new ToggleHotkeyOption("F12", "F12", 0x7B),
                new ToggleHotkeyOption("ScrollLock", "ScrollLock", 0x91),
                new ToggleHotkeyOption("Pause", "Pause", 0x13)
            };

            _toggleByName = new Dictionary<string, ToggleHotkeyOption>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _toggleHotkeys.Count; i++)
            {
                _toggleByName[_toggleHotkeys[i].Name] = _toggleHotkeys[i];
            }
        }

        private static void RegisterKey(KeyDefinition def)
        {
            _allKeys.Add(def);
            _byId[def.KeyId] = def;
            _primaryVkToId[def.PrimaryVkCode] = def.KeyId;
            if (def.NumPadVkCode != 0)
            {
                _numPadVkToId[def.NumPadVkCode] = def.KeyId;
            }
        }

        public static IList<KeyDefinition> GetAllKeys()
        {
            return _allKeys.AsReadOnly();
        }

        public static IList<ToggleHotkeyOption> GetToggleHotkeys()
        {
            return _toggleHotkeys.AsReadOnly();
        }

        public static bool IsSupportedKeyId(string keyId)
        {
            if (string.IsNullOrEmpty(keyId))
            {
                return false;
            }
            return _byId.ContainsKey(keyId.Trim());
        }

        public static string NormalizeKeyId(string keyId)
        {
            if (string.IsNullOrEmpty(keyId))
            {
                return null;
            }
            KeyDefinition def;
            if (_byId.TryGetValue(keyId.Trim(), out def))
            {
                return def.KeyId;
            }
            return null;
        }

        public static KeyDefinition GetDefinition(string keyId)
        {
            if (string.IsNullOrEmpty(keyId))
            {
                return null;
            }
            KeyDefinition def;
            return _byId.TryGetValue(keyId.Trim(), out def) ? def : null;
        }

        /// <summary>
        /// 将 Windows 虚拟键码解析为标准化键位 ID（1-9, 0, A-Z）。
        /// </summary>
        public static bool TryResolveKeyId(int vkCode, bool mapNumPadDigits, out string keyId)
        {
            if (_primaryVkToId.TryGetValue(vkCode, out keyId))
            {
                return true;
            }

            if (mapNumPadDigits && _numPadVkToId.TryGetValue(vkCode, out keyId))
            {
                return true;
            }

            keyId = null;
            return false;
        }

        public static string NormalizeToggleHotkeyName(string hotkeyName)
        {
            if (!string.IsNullOrEmpty(hotkeyName))
            {
                ToggleHotkeyOption option;
                if (_toggleByName.TryGetValue(hotkeyName.Trim(), out option))
                {
                    return option.Name;
                }
            }
            return DefaultToggleHotkey;
        }

        public static int ResolveToggleHotkeyVk(string hotkeyName)
        {
            string normalized = NormalizeToggleHotkeyName(hotkeyName);
            return _toggleByName[normalized].VkCode;
        }

        public static string GetToggleHotkeyShortLabel(string hotkeyName)
        {
            return NormalizeToggleHotkeyName(hotkeyName);
        }
    }
}
