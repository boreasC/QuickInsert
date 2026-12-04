using System;
using System.Collections.Generic;
using QuickInsert.Models;

namespace QuickInsert.Core
{
    /// <summary>
    /// 键盘钩子决策结果类型。
    /// </summary>
    public enum HookAction
    {
        /// <summary>
        /// 原样放行按键事件。
        /// </summary>
        PassThrough = 0,

        /// <summary>
        /// 吞掉该按键事件，不触发额外动作（用于 repeat 防抖与 KeyUp 成对吞掉）。
        /// </summary>
        SwallowOnly = 1,

        /// <summary>
        /// 吞掉热键并异步切换全局单键快录总开关。
        /// </summary>
        ToggleQuickInsert = 2,

        /// <summary>
        /// 吞掉单键并异步插入目标文本。
        /// </summary>
        TriggerInsert = 3
    }

    /// <summary>
    /// 传给决策引擎的标准化按键输入（与 Win32 API 解耦，便于单元测试）。
    /// </summary>
    public struct KeyboardEventInput
    {
        public int VkCode;
        public bool IsKeyDown;
        public bool IsKeyUp;
        public bool IsInjected;
        public bool IsCtrlDown;
        public bool IsAltDown;
        public bool IsWinDown;
        public bool IsSelfForeground;
    }

    /// <summary>
    /// 决策引擎返回结果。
    /// </summary>
    public sealed class HookDecision
    {
        public static readonly HookDecision PassThroughDecision = new HookDecision(HookAction.PassThrough, null, null);
        public static readonly HookDecision SwallowOnlyDecision = new HookDecision(HookAction.SwallowOnly, null, null);
        public static readonly HookDecision ToggleDecision = new HookDecision(HookAction.ToggleQuickInsert, null, null);

        public HookAction Action { get; private set; }
        public string KeyId { get; private set; }
        public string TextToInsert { get; private set; }

        public bool ShouldSwallow
        {
            get { return Action != HookAction.PassThrough; }
        }

        private HookDecision(HookAction action, string keyId, string textToInsert)
        {
            Action = action;
            KeyId = keyId;
            TextToInsert = textToInsert;
        }

        public static HookDecision Insert(string keyId, string textToInsert)
        {
            return new HookDecision(HookAction.TriggerInsert, keyId, textToInsert);
        }
    }

    /// <summary>
    /// 不可变运行时快照，供低级键盘钩子线程零锁快速读取。
    /// </summary>
    public sealed class TriggerSnapshot
    {
        public bool QuickInsertEnabled { get; private set; }
        public int ToggleHotkeyVk { get; private set; }
        public bool MapNumPadDigits { get; private set; }
        public Dictionary<string, string> ActiveMappings { get; private set; }

        public TriggerSnapshot(
            bool quickInsertEnabled,
            int toggleHotkeyVk,
            bool mapNumPadDigits,
            Dictionary<string, string> activeMappings)
        {
            QuickInsertEnabled = quickInsertEnabled;
            ToggleHotkeyVk = toggleHotkeyVk;
            MapNumPadDigits = mapNumPadDigits;
            ActiveMappings = activeMappings != null
                ? new Dictionary<string, string>(activeMappings, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public static TriggerSnapshot FromConfig(AppConfig config, bool quickInsertEnabled)
        {
            if (config == null)
            {
                return new TriggerSnapshot(
                    quickInsertEnabled,
                    KeyCatalog.ResolveToggleHotkeyVk(KeyCatalog.DefaultToggleHotkey),
                    true,
                    null);
            }

            PresetGroup activePreset = config.GetActivePreset();
            Dictionary<string, string> lookup = activePreset != null
                ? activePreset.BuildActiveLookup()
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            return new TriggerSnapshot(
                quickInsertEnabled,
                KeyCatalog.ResolveToggleHotkeyVk(config.ToggleHotkey),
                config.MapNumPadDigits,
                lookup);
        }
    }

    /// <summary>
    /// 单键快录核心触发决策引擎。
    /// 保证所有防坑规则：注入放行、Ctrl/Alt/Win 修饰键放行、自身前台暂停、
    /// 仅拦截当前预设已配置且启用的键、KeyUp 成对吞掉、Repeat 防抖。
    /// </summary>
    public sealed class HookDecisionEngine
    {
        private readonly object _stateLock = new object();
        private readonly HashSet<int> _suppressedVkCodes = new HashSet<int>();
        private volatile TriggerSnapshot _snapshot;

        public HookDecisionEngine(TriggerSnapshot initialSnapshot)
        {
            _snapshot = initialSnapshot ?? new TriggerSnapshot(
                false,
                KeyCatalog.ResolveToggleHotkeyVk(KeyCatalog.DefaultToggleHotkey),
                true,
                null);
        }

        public TriggerSnapshot CurrentSnapshot
        {
            get { return _snapshot; }
        }

        public void UpdateSnapshot(TriggerSnapshot snapshot)
        {
            if (snapshot != null)
            {
                _snapshot = snapshot;
            }
        }

        public void ResetPressedState()
        {
            lock (_stateLock)
            {
                _suppressedVkCodes.Clear();
            }
        }

        public HookDecision Decide(KeyboardEventInput input)
        {
            // 1. 严禁拦截注入按键事件，彻底杜绝 SendInput 粘贴/键入造成死循环
            if (input.IsInjected)
            {
                return HookDecision.PassThroughDecision;
            }

            // 2. 处理 KeyUp：若该物理键在按下时被拦截，必须成对吞掉对应的 KeyUp
            if (input.IsKeyUp)
            {
                bool wasSuppressed;
                lock (_stateLock)
                {
                    wasSuppressed = _suppressedVkCodes.Remove(input.VkCode);
                }
                return wasSuppressed ? HookDecision.SwallowOnlyDecision : HookDecision.PassThroughDecision;
            }

            // 非 KeyDown/KeyUp 事件直接放行
            if (!input.IsKeyDown)
            {
                return HookDecision.PassThroughDecision;
            }

            // 3. Repeat 防抖：如果该物理键此前已被拦截且尚未抬起，吞掉自动连发且不重复触发
            lock (_stateLock)
            {
                if (_suppressedVkCodes.Contains(input.VkCode))
                {
                    return HookDecision.SwallowOnlyDecision;
                }
            }

            // 4. 修饰键保护：按住 Ctrl / Alt / Win 时绝不拦截，保证系统及应用快捷键完全正常
            if (input.IsCtrlDown || input.IsAltDown || input.IsWinDown)
            {
                return HookDecision.PassThroughDecision;
            }

            TriggerSnapshot snap = _snapshot;

            // 5. 全局总开关热键（任何窗口下无修饰键按下均可启停总开关）
            if (snap.ToggleHotkeyVk != 0 && input.VkCode == snap.ToggleHotkeyVk)
            {
                lock (_stateLock)
                {
                    _suppressedVkCodes.Add(input.VkCode);
                }
                return HookDecision.ToggleDecision;
            }

            // 6. 总开关关闭时，所有单键一律放行
            if (!snap.QuickInsertEnabled)
            {
                return HookDecision.PassThroughDecision;
            }

            // 7. QuickInsert 自身主窗口处于前台焦点时自动暂停单键拦截，确保编辑配置安全
            if (input.IsSelfForeground)
            {
                return HookDecision.PassThroughDecision;
            }

            // 8. 映射键位解析（1-9, 0, A-Z 以及可选小键盘 0-9）
            string keyId;
            if (!KeyCatalog.TryResolveKeyId(input.VkCode, snap.MapNumPadDigits, out keyId))
            {
                return HookDecision.PassThroughDecision;
            }

            // 9. 仅拦截当前激活预设中已配置且已启用的键位
            string content;
            if (!snap.ActiveMappings.TryGetValue(keyId, out content) || string.IsNullOrEmpty(content))
            {
                return HookDecision.PassThroughDecision;
            }

            lock (_stateLock)
            {
                _suppressedVkCodes.Add(input.VkCode);
            }

            return HookDecision.Insert(keyId, content);
        }
    }
}
