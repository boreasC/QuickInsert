using System.Collections.Generic;
using QuickInsert.Core;
using QuickInsert.Models;
using Xunit;

namespace QuickInsert.Tests
{
    public sealed class HookDecisionEngineTests
    {
        private const int Vk1 = 0x31;
        private const int Vk2 = 0x32;
        private const int VkA = 0x41;
        private const int VkC = 0x43;
        private const int VkV = 0x56;
        private const int VkNumPad1 = 0x61;
        private const int VkF8 = 0x77;
        private const int VkScrollLock = 0x91;

        private static HookDecisionEngine CreateEngine(
            bool enabled,
            bool mapNumPad = true,
            string toggleHotkey = "F8",
            Dictionary<string, string> mappings = null)
        {
            Dictionary<string, string> active = mappings ?? new Dictionary<string, string>
            {
                { "1", "你好，QuickInsert！" },
                { "A", "第一行\r\n第二行 🚀" },
                { "C", "测试字母 C" },
                { "V", "测试字母 V" }
            };

            TriggerSnapshot snapshot = new TriggerSnapshot(
                enabled,
                KeyCatalog.ResolveToggleHotkeyVk(toggleHotkey),
                mapNumPad,
                active);

            return new HookDecisionEngine(snapshot);
        }

        private static KeyboardEventInput KeyDown(
            int vk,
            bool injected = false,
            bool ctrl = false,
            bool alt = false,
            bool win = false,
            bool selfForeground = false)
        {
            return new KeyboardEventInput
            {
                VkCode = vk,
                IsKeyDown = true,
                IsKeyUp = false,
                IsInjected = injected,
                IsCtrlDown = ctrl,
                IsAltDown = alt,
                IsWinDown = win,
                IsSelfForeground = selfForeground
            };
        }

        private static KeyboardEventInput KeyUp(
            int vk,
            bool injected = false,
            bool ctrl = false,
            bool alt = false,
            bool win = false,
            bool selfForeground = false)
        {
            return new KeyboardEventInput
            {
                VkCode = vk,
                IsKeyDown = false,
                IsKeyUp = true,
                IsInjected = injected,
                IsCtrlDown = ctrl,
                IsAltDown = alt,
                IsWinDown = win,
                IsSelfForeground = selfForeground
            };
        }

        [Fact]
        public void MasterSwitchOff_PassesThroughMappedKeys_ButStillAllowsToggleHotkey()
        {
            HookDecisionEngine engine = CreateEngine(enabled: false);

            HookDecision key1Decision = engine.Decide(KeyDown(Vk1));
            Assert.Equal(HookAction.PassThrough, key1Decision.Action);

            HookDecision f8Down = engine.Decide(KeyDown(VkF8));
            Assert.Equal(HookAction.ToggleQuickInsert, f8Down.Action);
            Assert.True(f8Down.ShouldSwallow);

            // 按住 F8 不放（repeat 防抖）不重复切换
            HookDecision f8Repeat = engine.Decide(KeyDown(VkF8));
            Assert.Equal(HookAction.SwallowOnly, f8Repeat.Action);

            // F8 KeyUp 成对吞掉
            HookDecision f8Up = engine.Decide(KeyUp(VkF8));
            Assert.Equal(HookAction.SwallowOnly, f8Up.Action);
        }

        [Fact]
        public void MasterSwitchOn_InterceptsConfiguredKey_AndPassesThroughUnconfiguredKey()
        {
            HookDecisionEngine engine = CreateEngine(enabled: true);

            HookDecision hit = engine.Decide(KeyDown(Vk1));
            Assert.Equal(HookAction.TriggerInsert, hit.Action);
            Assert.Equal("1", hit.KeyId);
            Assert.Equal("你好，QuickInsert！", hit.TextToInsert);

            // 未配置的按键 "2" 原样放行
            HookDecision miss = engine.Decide(KeyDown(Vk2));
            Assert.Equal(HookAction.PassThrough, miss.Action);

            // 未拦截键的 KeyUp 也原样放行
            HookDecision missUp = engine.Decide(KeyUp(Vk2));
            Assert.Equal(HookAction.PassThrough, missUp.Action);
        }

        [Fact]
        public void ModifierKeys_CtrlAltWin_NeverIntercepted()
        {
            HookDecisionEngine engine = CreateEngine(enabled: true);

            // Ctrl+C / Ctrl+V 必须原样放行
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(VkC, ctrl: true)).Action);
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(VkV, ctrl: true)).Action);

            // Alt+A / Win+1 / Ctrl+F8 全部原样放行
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(VkA, alt: true)).Action);
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(Vk1, win: true)).Action);
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(VkF8, ctrl: true)).Action);
        }

        [Fact]
        public void InjectedEvents_AlwaysPassThrough_ToPreventLoop()
        {
            HookDecisionEngine engine = CreateEngine(enabled: true);

            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(Vk1, injected: true)).Action);
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyUp(Vk1, injected: true)).Action);
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(VkV, injected: true)).Action);
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(VkF8, injected: true)).Action);
        }

        [Fact]
        public void SelfWindowForeground_PausesSingleKeyInterception_ButAllowsToggleHotkey()
        {
            HookDecisionEngine engine = CreateEngine(enabled: true);

            // 本程序主窗体在前台时，单键放行以便安全编辑配置
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(Vk1, selfForeground: true)).Action);
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(VkA, selfForeground: true)).Action);

            // 全局总开关热键仍然允许切换
            Assert.Equal(HookAction.ToggleQuickInsert, engine.Decide(KeyDown(VkF8, selfForeground: true)).Action);
            Assert.Equal(HookAction.SwallowOnly, engine.Decide(KeyUp(VkF8, selfForeground: true)).Action);
        }

        [Fact]
        public void KeyRepeatDebounce_AndPairedKeyUpSwallow_WorkDeterministically()
        {
            HookDecisionEngine engine = CreateEngine(enabled: true);

            // 第一次按下触发插入
            HookDecision first = engine.Decide(KeyDown(VkA));
            Assert.Equal(HookAction.TriggerInsert, first.Action);
            Assert.Equal("第一行\r\n第二行 🚀", first.TextToInsert);

            // 按住不放导致的连续 KeyDown 只吞掉不重复触发
            Assert.Equal(HookAction.SwallowOnly, engine.Decide(KeyDown(VkA)).Action);
            Assert.Equal(HookAction.SwallowOnly, engine.Decide(KeyDown(VkA)).Action);

            // 松开时成对吞掉 KeyUp
            Assert.Equal(HookAction.SwallowOnly, engine.Decide(KeyUp(VkA)).Action);

            // 多余的 KeyUp 不再吞掉
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyUp(VkA)).Action);

            // 松开后再次按下可重新触发
            HookDecision again = engine.Decide(KeyDown(VkA));
            Assert.Equal(HookAction.TriggerInsert, again.Action);
        }

        [Fact]
        public void NumPadMapping_RespectsMapNumPadDigitsFlag()
        {
            HookDecisionEngine enabledNumPad = CreateEngine(enabled: true, mapNumPad: true);
            HookDecision hit = enabledNumPad.Decide(KeyDown(VkNumPad1));
            Assert.Equal(HookAction.TriggerInsert, hit.Action);
            Assert.Equal("1", hit.KeyId);
            Assert.Equal("你好，QuickInsert！", hit.TextToInsert);
            Assert.Equal(HookAction.SwallowOnly, enabledNumPad.Decide(KeyUp(VkNumPad1)).Action);

            HookDecisionEngine disabledNumPad = CreateEngine(enabled: true, mapNumPad: false);
            Assert.Equal(HookAction.PassThrough, disabledNumPad.Decide(KeyDown(VkNumPad1)).Action);
        }

        [Fact]
        public void DisabledMappingInPreset_IsNotIntercepted_AndCustomHotkeyWorks()
        {
            AppConfig cfg = AppConfig.CreateDefault();
            cfg.ToggleHotkey = "ScrollLock";
            PresetGroup preset = cfg.GetActivePreset();
            preset.SetMapping("1", "禁用项", "不会触发", false);
            preset.SetMapping("2", "启用项", "正常触发", true);

            HookDecisionEngine engine = new HookDecisionEngine(TriggerSnapshot.FromConfig(cfg, true));

            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(Vk1)).Action);

            HookDecision hit2 = engine.Decide(KeyDown(Vk2));
            Assert.Equal(HookAction.TriggerInsert, hit2.Action);
            Assert.Equal("正常触发", hit2.TextToInsert);

            // 默认 F8 不再作为热键，ScrollLock 成为总开关热键
            Assert.Equal(HookAction.PassThrough, engine.Decide(KeyDown(VkF8)).Action);
            Assert.Equal(HookAction.ToggleQuickInsert, engine.Decide(KeyDown(VkScrollLock)).Action);
        }
    }
}
