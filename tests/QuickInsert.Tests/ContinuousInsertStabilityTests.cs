using System;
using System.Collections.Generic;
using QuickInsert.Core;
using QuickInsert.Models;
using Xunit;

namespace QuickInsert.Tests
{
    /// <summary>
    /// 专项回归测试：验证“多次连续按键输入内容被替换”Bug 的全部 3 个根因已彻底修复。
    /// </summary>
    public sealed class ContinuousInsertStabilityTests
    {
        private sealed class FakeInsertBackend : IInsertBackend
        {
            public long NowUtcMs = 10000;
            public string CurrentClipboard = "用户原有的剪贴板内容";
            public string CapturedBackup;
            public int CaptureCount;
            public int RestoreCount;
            public int MouseClickCount;
            public CursorWindowContext CursorContext = new CursorWindowContext
            {
                CursorX = 500,
                CursorY = 400,
                ForegroundHwnd = 0x1001,
                DoubleClickTimeMs = 500,
                DoubleClickDx = 4,
                DoubleClickDy = 4
            };
            public long? PostClickSwitchHwnd;

            public readonly List<string> Events = new List<string>();
            public readonly List<string> PastedTexts = new List<string>();
            public readonly List<long> PasteTimestampsMs = new List<long>();
            public readonly List<int> SleepHistoryMs = new List<int>();

            public long GetNowUtcMs()
            {
                return NowUtcMs;
            }

            public void Sleep(int milliseconds)
            {
                SleepHistoryMs.Add(milliseconds);
                NowUtcMs += milliseconds;
                Events.Add("sleep:" + milliseconds);
            }

            public CursorWindowContext GetCursorWindowContext()
            {
                return CursorContext;
            }

            public void SendMouseLeftClick()
            {
                MouseClickCount++;
                Events.Add("click:" + CursorContext.CursorX + "," + CursorContext.CursorY);
                if (PostClickSwitchHwnd.HasValue)
                {
                    CursorContext.ForegroundHwnd = PostClickSwitchHwnd.Value;
                    PostClickSwitchHwnd = null;
                }
            }

            public void CaptureClipboardSnapshot()
            {
                CaptureCount++;
                CapturedBackup = CurrentClipboard;
                Events.Add("capture:" + CapturedBackup);
            }

            public bool TrySetClipboardText(string text)
            {
                CurrentClipboard = text;
                Events.Add("set:" + text);
                return true;
            }

            public bool TryGetClipboardText(out string text)
            {
                text = CurrentClipboard;
                return text != null;
            }

            public void RestoreClipboardSnapshot()
            {
                RestoreCount++;
                CurrentClipboard = CapturedBackup;
                Events.Add("restore:" + CurrentClipboard);
            }

            public void SendCtrlV()
            {
                PastedTexts.Add(CurrentClipboard);
                PasteTimestampsMs.Add(NowUtcMs);
                Events.Add("paste:" + CurrentClipboard);
            }

            public void ExecuteUnicodeTyping(string text)
            {
                Events.Add("unicode:" + text);
            }

            public void OnError(string message)
            {
                Events.Add("error:" + message);
            }
        }

        [Fact]
        public void RootCause1_ContinuousClipboardPastes_EnforceSettleIntervalAndSingleFinalRestore()
        {
            FakeInsertBackend backend = new FakeInsertBackend();
            InsertTransactionCoordinator coordinator = new InsertTransactionCoordinator(backend);

            // 模拟用户极速连按 3 个键（0ms 连续进入队列）
            PasteJobItem job1 = new PasteJobItem { Text = "第一段", Mode = InsertMode.ClipboardPaste, ClipboardRestoreDelayMs = 150 };
            PasteJobItem job2 = new PasteJobItem { Text = "第二段", Mode = InsertMode.ClipboardPaste, ClipboardRestoreDelayMs = 150 };
            PasteJobItem job3 = new PasteJobItem { Text = "第三段", Mode = InsertMode.ClipboardPaste, ClipboardRestoreDelayMs = 150 };

            coordinator.ExecuteJob(job1);
            coordinator.ExecuteJob(job2);
            coordinator.ExecuteJob(job3);

            // 1. 仅在首条任务前备份了一次原始剪贴板，连续任务间绝不重复备份或中途恢复
            Assert.Equal(1, backend.CaptureCount);
            Assert.Equal(0, backend.RestoreCount);
            Assert.Equal("用户原有的剪贴板内容", backend.CapturedBackup);

            // 2. 3 次粘贴全部按严格 FIFO 顺序执行，且相邻粘贴间隔 >= MinPasteSettleIntervalMs（目标窗口有充足时间读取剪贴板）
            Assert.Equal(new[] { "第一段", "第二段", "第三段" }, backend.PastedTexts);
            Assert.True(backend.PasteTimestampsMs[1] - backend.PasteTimestampsMs[0] >= InsertTransactionCoordinator.MinPasteSettleIntervalMs);
            Assert.True(backend.PasteTimestampsMs[2] - backend.PasteTimestampsMs[1] >= InsertTransactionCoordinator.MinPasteSettleIntervalMs);

            // 3. 尚未到恢复延迟前，仍有剩余等待时间
            Assert.True(coordinator.HasPendingRestore);
            Assert.Equal(150, coordinator.GetRemainingRestoreWaitMs());

            // 4. 等待完整恢复延迟且队列清空后，一次性恢复最初备份的原始剪贴板
            backend.NowUtcMs += 150;
            Assert.Equal(0, coordinator.GetRemainingRestoreWaitMs());
            Assert.True(coordinator.TryCompletePendingRestore());
            Assert.Equal(1, backend.RestoreCount);
            Assert.Equal("用户原有的剪贴板内容", backend.CurrentClipboard);
            Assert.False(coordinator.HasPendingRestore);
        }

        [Fact]
        public void RootCause1_RestoreSkipped_WhenUserManuallyCopiedNewClipboardContent()
        {
            FakeInsertBackend backend = new FakeInsertBackend();
            InsertTransactionCoordinator coordinator = new InsertTransactionCoordinator(backend);

            coordinator.ExecuteJob(new PasteJobItem
            {
                Text = "快录文本",
                Mode = InsertMode.ClipboardPaste,
                ClipboardRestoreDelayMs = 120
            });

            // 模拟用户随后手动 Ctrl+C 复制了别的内容
            backend.CurrentClipboard = "用户新复制的内容";
            backend.NowUtcMs += 200;

            Assert.False(coordinator.TryCompletePendingRestore());
            Assert.Equal(0, backend.RestoreCount);
            Assert.Equal("用户新复制的内容", backend.CurrentClipboard);
        }

        [Fact]
        public void RootCause2_InjectedCtrlDuringPaste_NeverCausesPhysicalKeyAToPassThroughAsCtrlA()
        {
            PhysicalModifierTracker tracker = new PhysicalModifierTracker();
            Dictionary<string, string> mappings = new Dictionary<string, string>
            {
                { "1", "第一段内容" },
                { "A", "第二段内容" }
            };
            HookDecisionEngine engine = new HookDecisionEngine(
                new TriggerSnapshot(true, KeyCatalog.ResolveToggleHotkeyVk("F8"), true, mappings));

            // 模拟 TextInserter 正在 SendInput 注入 Ctrl Down（LLKHF_INJECTED = true）
            tracker.ObserveKeyEvent(PhysicalModifierTracker.VkControl, isKeyDown: true, isKeyUp: false, isInjected: true);

            // 此时系统全局 GetAsyncKeyState(VK_CONTROL) 会返回 true（因注入的 Ctrl 尚未弹起）
            Func<int, bool> fakeAsyncProbeReturningInjectedCtrl = vk => PhysicalModifierTracker.IsCtrlVk(vk);

            // 用户在极短窗口内按下物理键 A（!isInjected）
            PhysicalModifierState state = tracker.GetState(fakeAsyncProbeReturningInjectedCtrl, isProgramInjecting: true);
            Assert.False(state.IsCtrlDown);

            HookDecision decision = engine.Decide(new KeyboardEventInput
            {
                VkCode = 0x41, // 'A'
                IsKeyDown = true,
                IsKeyUp = false,
                IsInjected = false,
                IsCtrlDown = state.IsCtrlDown,
                IsAltDown = state.IsAltDown,
                IsWinDown = state.IsWinDown,
                IsSelfForeground = false
            });

            // 必须作为单键快录被拦截并插入第二段内容，绝不能放行成 Ctrl+A 全选替换！
            Assert.Equal(HookAction.TriggerInsert, decision.Action);
            Assert.Equal("A", decision.KeyId);
            Assert.Equal("第二段内容", decision.TextToInsert);
        }

        [Fact]
        public void RootCause2_RealPhysicalCtrlStillPassesThroughCtrlA_AndStaleKeyPrunedWhenReleased()
        {
            PhysicalModifierTracker tracker = new PhysicalModifierTracker();

            // 用户真实按下物理左 Ctrl
            tracker.ObserveKeyEvent(PhysicalModifierTracker.VkLControl, isKeyDown: true, isKeyUp: false, isInjected: false);
            PhysicalModifierState held = tracker.GetState(vk => vk == PhysicalModifierTracker.VkLControl, isProgramInjecting: false);
            Assert.True(held.IsCtrlDown);

            // 正常收到物理左 Ctrl 松开
            tracker.ObserveKeyEvent(PhysicalModifierTracker.VkLControl, isKeyDown: false, isKeyUp: true, isInjected: false);
            PhysicalModifierState released = tracker.GetState(vk => false, isProgramInjecting: false);
            Assert.False(released.IsCtrlDown);

            // 极端场景：物理左 Ctrl 按下后因切到提权窗口丢了 KeyUp，非注入期兜底探针检测到系统已松开时自动清理
            tracker.ObserveKeyEvent(PhysicalModifierTracker.VkLControl, isKeyDown: true, isKeyUp: false, isInjected: false);
            PhysicalModifierState pruned = tracker.GetState(vk => false, isProgramInjecting: false);
            Assert.False(pruned.IsCtrlDown);
        }

        [Fact]
        public void RootCause3_ClickFocusGuard_SkipsRepeatClicksAtSameSpotToPreventDoubleClickReplacement()
        {
            FakeInsertBackend backend = new FakeInsertBackend();
            // 模拟第 1 次点击将前台焦点从旧窗口 0x1001 切换到目标输入框窗口 0x2002
            backend.PostClickSwitchHwnd = 0x2002;
            InsertTransactionCoordinator coordinator = new InsertTransactionCoordinator(backend);

            PasteJobItem makeJob(string text) => new PasteJobItem
            {
                Text = text,
                Mode = InsertMode.ClipboardPaste,
                ClipboardRestoreDelayMs = 150,
                ClickBeforeInsert = true,
                ClickFocusDelayMs = 50
            };

            // 第 1 次触发：必须发送一次单击聚焦并更新为新窗口 0x2002
            coordinator.ExecuteJob(makeJob("甲"));
            Assert.Equal(1, backend.MouseClickCount);
            Assert.Equal(0x2002, backend.CursorContext.ForegroundHwnd);

            // 200ms 后同坐标连按第 2 次、第 3 次（含 2px 手抖在容差内）：必须跳过点击，避免触发 Windows 双击/三击选词替换
            backend.NowUtcMs += 200;
            backend.CursorContext.CursorX = 502;
            backend.CursorContext.CursorY = 399;
            coordinator.ExecuteJob(makeJob("乙"));
            Assert.Equal(1, backend.MouseClickCount);

            backend.NowUtcMs += 800; // 距上次点击已过 1000ms，但仍在同窗口连续活跃窗口内
            coordinator.ExecuteJob(makeJob("丙"));
            Assert.Equal(1, backend.MouseClickCount);

            // 当鼠标明显移动到另一个输入框坐标后，必须重新执行单击聚焦
            backend.NowUtcMs += 200;
            backend.CursorContext.CursorX = 760;
            backend.CursorContext.CursorY = 400;
            coordinator.ExecuteJob(makeJob("丁"));
            Assert.Equal(2, backend.MouseClickCount);

            // 当用户切到另一个前台窗口 0x3003 后（即便坐标未动且已超过系统双击时间），必须重新单击聚焦
            backend.NowUtcMs += 900;
            backend.CursorContext.ForegroundHwnd = 0x3003;
            coordinator.ExecuteJob(makeJob("戊"));
            Assert.Equal(3, backend.MouseClickCount);

            Assert.Equal(new[] { "甲", "乙", "丙", "丁", "戊" }, backend.PastedTexts);
        }
    }
}
