using System;
using System.Collections.Generic;
using System.Threading;
using QuickInsert.Models;

namespace QuickInsert.Core
{
    public struct CursorWindowContext
    {
        public int CursorX;
        public int CursorY;
        public long ForegroundHwnd;
        public int DoubleClickTimeMs;
        public int DoubleClickDx;
        public int DoubleClickDy;
    }

    public sealed class PasteJobItem
    {
        public string Text { get; set; }
        public InsertMode Mode { get; set; }
        public int ClipboardRestoreDelayMs { get; set; }
        public bool ClickBeforeInsert { get; set; }
        public int ClickFocusDelayMs { get; set; }
    }

    /// <summary>
    /// 文本插入底层平台操作抽象，供 TextInserter 真实 Win32 实现与单元测试共享同一套 FIFO 事务协调逻辑。
    /// </summary>
    public interface IInsertBackend
    {
        long GetNowUtcMs();
        void Sleep(int milliseconds);
        CursorWindowContext GetCursorWindowContext();
        void SendMouseLeftClick();
        void CaptureClipboardSnapshot();
        bool TrySetClipboardText(string text);
        bool TryGetClipboardText(out string text);
        void RestoreClipboardSnapshot();
        void SendCtrlV();
        void ExecuteUnicodeTyping(string text);
        void OnError(string message);
    }

    /// <summary>
    /// 串行 FIFO 插入事务协调器：
    /// 1. 保证连续多次剪贴板粘贴之间存在足够的粘贴读取冷却间隔（PasteSettleIntervalMs），杜绝后一条瞬间覆盖前一条剪贴板；
    /// 2. 批处理事务式剪贴板保护：仅在队列从空闲进入首条粘贴前备份原剪贴板，连续任务间绝不恢复，仅在队列完全清空并超过恢复延迟后一次性恢复；
    /// 3. 集成 ClickFocusGuard，连续同窗口同坐标触发时自动跳过重复左键点击，杜绝 Windows 双击选词/三击选行替换。
    /// </summary>
    public sealed class InsertTransactionCoordinator
    {
        public const int MinPasteSettleIntervalMs = 85;
        public const int MaxPasteSettleIntervalMs = 140;

        private readonly IInsertBackend _backend;
        private readonly ClickFocusGuard _clickFocusGuard;

        private bool _hasPendingRestore;
        private string _lastInjectedClipboardText;
        private long _lastPasteSentUtcMs;
        private long _restoreDeadlineUtcMs;

        public bool HasPendingRestore
        {
            get { return _hasPendingRestore; }
        }

        public long RestoreDeadlineUtcMs
        {
            get { return _restoreDeadlineUtcMs; }
        }

        public InsertTransactionCoordinator(IInsertBackend backend, ClickFocusGuard clickFocusGuard = null)
        {
            if (backend == null)
            {
                throw new ArgumentNullException("backend");
            }
            _backend = backend;
            _clickFocusGuard = clickFocusGuard ?? new ClickFocusGuard();
        }

        public static string NormalizeLineEndings(string text, bool useCrLf)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            string unified = text.Replace("\r\n", "\n").Replace("\r", "\n");
            return useCrLf ? unified.Replace("\n", "\r\n") : unified;
        }

        public static int ComputePasteSettleMs(int configuredRestoreDelayMs)
        {
            int delay = configuredRestoreDelayMs >= 30
                ? configuredRestoreDelayMs
                : AppConfig.DefaultClipboardRestoreDelayMs;
            if (delay < MinPasteSettleIntervalMs)
            {
                return MinPasteSettleIntervalMs;
            }
            if (delay > MaxPasteSettleIntervalMs)
            {
                return MaxPasteSettleIntervalMs;
            }
            return delay;
        }

        /// <summary>
        /// 在单线程 STA 上按顺序执行一条插入任务。
        /// </summary>
        public void ExecuteJob(PasteJobItem job)
        {
            if (job == null || string.IsNullOrEmpty(job.Text))
            {
                return;
            }

            if (job.ClickBeforeInsert)
            {
                CursorWindowContext ctx = _backend.GetCursorWindowContext();
                long nowMs = _backend.GetNowUtcMs();
                bool shouldClick = _clickFocusGuard.ShouldClick(
                    nowMs,
                    ctx.CursorX,
                    ctx.CursorY,
                    ctx.ForegroundHwnd,
                    ctx.DoubleClickTimeMs,
                    ctx.DoubleClickDx,
                    ctx.DoubleClickDy);

                if (shouldClick)
                {
                    _backend.SendMouseLeftClick();
                    int focusWait = job.ClickFocusDelayMs > 0
                        ? job.ClickFocusDelayMs
                        : AppConfig.DefaultClickFocusDelayMs;
                    _backend.Sleep(focusWait);

                    CursorWindowContext postCtx = _backend.GetCursorWindowContext();
                    _clickFocusGuard.UpdateForegroundAfterClick(postCtx.ForegroundHwnd, _backend.GetNowUtcMs());
                }
            }

            if (job.Mode == InsertMode.UnicodeTyping)
            {
                _backend.ExecuteUnicodeTyping(NormalizeLineEndings(job.Text, false));
                return;
            }

            ExecuteClipboardPaste(job);
        }

        private void ExecuteClipboardPaste(PasteJobItem job)
        {
            string normalized = NormalizeLineEndings(job.Text, true);
            int restoreDelayMs = job.ClipboardRestoreDelayMs >= 30
                ? job.ClipboardRestoreDelayMs
                : AppConfig.DefaultClipboardRestoreDelayMs;

            // 连续粘贴冷却间隔保护：若前一次 Ctrl+V 刚发出，等待目标窗口完成剪贴板读取后再覆盖下一条文本
            if (_hasPendingRestore && _lastPasteSentUtcMs > 0)
            {
                int settleMs = ComputePasteSettleMs(restoreDelayMs);
                long elapsedMs = _backend.GetNowUtcMs() - _lastPasteSentUtcMs;
                int remainingMs = settleMs - (int)elapsedMs;
                if (remainingMs > 0)
                {
                    _backend.Sleep(remainingMs);
                }
            }

            // 事务式保护：仅在本批次第一条任务前备份原始剪贴板
            if (!_hasPendingRestore)
            {
                _backend.CaptureClipboardSnapshot();
            }

            if (!_backend.TrySetClipboardText(normalized))
            {
                _backend.OnError("写入剪贴板失败（剪贴板正被其他程序占用）。");
                return;
            }

            _lastInjectedClipboardText = normalized;
            _hasPendingRestore = true;

            _backend.SendCtrlV();

            long sentNowMs = _backend.GetNowUtcMs();
            _lastPasteSentUtcMs = sentNowMs;
            _restoreDeadlineUtcMs = sentNowMs + restoreDelayMs;
        }

        /// <summary>
        /// 返回距离下一次剪贴板恢复还需等待的毫秒数；若无挂起恢复返回 -1，若已到期返回 0。
        /// </summary>
        public int GetRemainingRestoreWaitMs()
        {
            if (!_hasPendingRestore)
            {
                return -1;
            }
            long diff = _restoreDeadlineUtcMs - _backend.GetNowUtcMs();
            return diff > 0 ? (int)diff : 0;
        }

        /// <summary>
        /// 当队列已空且超过恢复延迟后调用，一次性恢复最初备份的原剪贴板（前提：剪贴板内容未被用户改写）。
        /// </summary>
        public bool TryCompletePendingRestore()
        {
            if (!_hasPendingRestore)
            {
                return false;
            }

            string expectedText = _lastInjectedClipboardText;
            _hasPendingRestore = false;
            _lastInjectedClipboardText = null;
            _lastPasteSentUtcMs = 0;
            _restoreDeadlineUtcMs = 0;

            string currentText;
            if (!_backend.TryGetClipboardText(out currentText))
            {
                return false;
            }
            if (!string.Equals(currentText, expectedText, StringComparison.Ordinal))
            {
                return false;
            }

            _backend.RestoreClipboardSnapshot();
            return true;
        }
    }
}
