using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using QuickInsert.Models;

namespace QuickInsert.Core
{
    /// <summary>
    /// 文本插入任务参数。
    /// </summary>
    public sealed class InsertJob
    {
        public string Text { get; set; }
        public InsertMode Mode { get; set; }
        public int ClipboardRestoreDelayMs { get; set; }
        public bool ClickBeforeInsert { get; set; }
        public int ClickFocusDelayMs { get; set; }
    }

    /// <summary>
    /// 异步 STA 文本插入引擎。
    /// 严格 FIFO 单线程串行执行，支持：
    /// 1. 事务式批处理剪贴板保护与连续粘贴读取冷却间隔（杜绝连续快录覆盖剪贴板）；
    /// 2. 单次原子 SendInput Ctrl+V + 注入状态窗口标记（杜绝注入 Ctrl 撞车物理 A 触发全选替换）；
    /// 3. 防双击/三击点击聚焦守卫（同窗口同坐标连续触发自动跳过重复单击）。
    /// </summary>
    public sealed class TextInserter : IDisposable, IInsertBackend
    {
        private static readonly UIntPtr InjectedTag = new UIntPtr(0x51494E53); // "QINS"
        private const int ClipboardRetryCount = 8;
        private const int ClipboardRetryIntervalMs = 15;
        private const int UnicodeBatchLimit = 64;
        private const long InjectionGuardTailMs = 40;

        private readonly object _queueLock = new object();
        private readonly Queue<PasteJobItem> _queue = new Queue<PasteJobItem>();
        private readonly AutoResetEvent _wakeSignal = new AutoResetEvent(false);
        private readonly InsertTransactionCoordinator _coordinator;
        private readonly Thread _workerThread;

        private volatile bool _stopping;
        private bool _disposed;
        private int _activeInjectionCount;
        private long _lastInjectionEndUtcMs;

        // 连续快录批次的剪贴板备份状态（仅在 STA 工作线程内访问）
        private bool _backupHadText;
        private string _backupText;
        private bool _backupHadFileDrop;
        private StringCollection _backupFileDrop;
        private bool _backupWasEmpty;

        public event Action<string> ErrorOccurred;

        /// <summary>
        /// 指示当前是否正处于 SendInput 注入或其极短尾窗内，供 KeyboardHookManager 协同防护。
        /// </summary>
        public bool IsInjectingInput
        {
            get
            {
                if (Volatile.Read(ref _activeInjectionCount) > 0)
                {
                    return true;
                }
                long lastEnd = Interlocked.Read(ref _lastInjectionEndUtcMs);
                if (lastEnd <= 0)
                {
                    return false;
                }
                long elapsed = GetCurrentUtcMs() - lastEnd;
                return elapsed >= 0 && elapsed < InjectionGuardTailMs;
            }
        }

        public TextInserter()
        {
            _coordinator = new InsertTransactionCoordinator(this, new ClickFocusGuard());
            _workerThread = new Thread(WorkerLoop);
            _workerThread.Name = "QuickInsert.TextInserter.STA";
            _workerThread.IsBackground = true;
            _workerThread.SetApartmentState(ApartmentState.STA);
            _workerThread.Start();
        }

        public static string NormalizeLineEndings(string text, bool useCrLf)
        {
            return InsertTransactionCoordinator.NormalizeLineEndings(text, useCrLf);
        }

        public void Enqueue(InsertJob job)
        {
            if (_disposed || _stopping || job == null || string.IsNullOrEmpty(job.Text))
            {
                return;
            }

            PasteJobItem item = new PasteJobItem
            {
                Text = job.Text,
                Mode = job.Mode,
                ClipboardRestoreDelayMs = job.ClipboardRestoreDelayMs,
                ClickBeforeInsert = job.ClickBeforeInsert,
                ClickFocusDelayMs = job.ClickFocusDelayMs
            };

            lock (_queueLock)
            {
                _queue.Enqueue(item);
            }
            _wakeSignal.Set();
        }

        private void WorkerLoop()
        {
            while (!_stopping)
            {
                PasteJobItem nextJob = null;
                lock (_queueLock)
                {
                    if (_queue.Count > 0)
                    {
                        nextJob = _queue.Dequeue();
                    }
                }

                if (nextJob != null)
                {
                    try
                    {
                        _coordinator.ExecuteJob(nextJob);
                    }
                    catch (Exception ex)
                    {
                        RaiseError("文本插入失败：" + ex.Message);
                    }
                    continue;
                }

                if (_coordinator.HasPendingRestore)
                {
                    int waitMs = _coordinator.GetRemainingRestoreWaitMs();
                    if (waitMs > 0)
                    {
                        _wakeSignal.WaitOne(waitMs);
                        continue;
                    }

                    // 再次检查等待期间是否已有新任务到达；若有新任务，保持事务不恢复，直接继续连续插入
                    bool hasMore;
                    lock (_queueLock)
                    {
                        hasMore = _queue.Count > 0;
                    }
                    if (hasMore)
                    {
                        continue;
                    }

                    _coordinator.TryCompletePendingRestore();
                    continue;
                }

                _wakeSignal.WaitOne();
            }

            if (_coordinator.HasPendingRestore)
            {
                _coordinator.TryCompletePendingRestore();
            }
        }

        private static long GetCurrentUtcMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        // ==================== IInsertBackend 实现 ====================

        long IInsertBackend.GetNowUtcMs()
        {
            return GetCurrentUtcMs();
        }

        void IInsertBackend.Sleep(int milliseconds)
        {
            if (milliseconds > 0)
            {
                Thread.Sleep(milliseconds);
            }
        }

        CursorWindowContext IInsertBackend.GetCursorWindowContext()
        {
            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt))
            {
                Point fallback = Cursor.Position;
                pt.X = fallback.X;
                pt.Y = fallback.Y;
            }

            IntPtr fg = NativeMethods.GetForegroundWindow();
            uint dblTime = NativeMethods.GetDoubleClickTime();
            int dx = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXDOUBLECLK);
            int dy = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYDOUBLECLK);

            return new CursorWindowContext
            {
                CursorX = pt.X,
                CursorY = pt.Y,
                ForegroundHwnd = fg.ToInt64(),
                DoubleClickTimeMs = dblTime > 0 ? (int)dblTime : 500,
                DoubleClickDx = dx > 0 ? dx : 4,
                DoubleClickDy = dy > 0 ? dy : 4
            };
        }

        void IInsertBackend.SendMouseLeftClick()
        {
            NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[2];

            inputs[0].type = NativeMethods.INPUT_MOUSE;
            inputs[0].U.mi.dwFlags = NativeMethods.MOUSEEVENTF_LEFTDOWN;
            inputs[0].U.mi.dwExtraInfo = InjectedTag;

            inputs[1].type = NativeMethods.INPUT_MOUSE;
            inputs[1].U.mi.dwFlags = NativeMethods.MOUSEEVENTF_LEFTUP;
            inputs[1].U.mi.dwExtraInfo = InjectedTag;

            NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
        }

        void IInsertBackend.CaptureClipboardSnapshot()
        {
            _backupHadText = false;
            _backupText = null;
            _backupHadFileDrop = false;
            _backupFileDrop = null;
            _backupWasEmpty = false;

            for (int i = 0; i < ClipboardRetryCount; i++)
            {
                try
                {
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                    {
                        _backupHadText = true;
                        _backupText = Clipboard.GetText(TextDataFormat.UnicodeText);
                        return;
                    }
                    if (Clipboard.ContainsFileDropList())
                    {
                        StringCollection files = Clipboard.GetFileDropList();
                        if (files != null && files.Count > 0)
                        {
                            StringCollection clone = new StringCollection();
                            for (int f = 0; f < files.Count; f++)
                            {
                                clone.Add(files[f]);
                            }
                            _backupHadFileDrop = true;
                            _backupFileDrop = clone;
                            return;
                        }
                    }

                    IDataObject dataObj = Clipboard.GetDataObject();
                    if (dataObj == null || dataObj.GetFormats().Length == 0)
                    {
                        _backupWasEmpty = true;
                    }
                    return;
                }
                catch
                {
                    Thread.Sleep(ClipboardRetryIntervalMs);
                }
            }
        }

        bool IInsertBackend.TrySetClipboardText(string text)
        {
            for (int i = 0; i < ClipboardRetryCount; i++)
            {
                try
                {
                    Clipboard.SetText(text, TextDataFormat.UnicodeText);
                    return true;
                }
                catch
                {
                    Thread.Sleep(ClipboardRetryIntervalMs);
                }
            }
            return false;
        }

        bool IInsertBackend.TryGetClipboardText(out string text)
        {
            for (int i = 0; i < ClipboardRetryCount; i++)
            {
                try
                {
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                    {
                        text = Clipboard.GetText(TextDataFormat.UnicodeText);
                        return true;
                    }
                    text = null;
                    return false;
                }
                catch
                {
                    Thread.Sleep(ClipboardRetryIntervalMs);
                }
            }
            text = null;
            return false;
        }

        void IInsertBackend.RestoreClipboardSnapshot()
        {
            bool hadText = _backupHadText;
            string savedText = _backupText;
            bool hadFiles = _backupHadFileDrop;
            StringCollection savedFiles = _backupFileDrop;
            bool wasEmpty = _backupWasEmpty;

            _backupHadText = false;
            _backupText = null;
            _backupHadFileDrop = false;
            _backupFileDrop = null;
            _backupWasEmpty = false;

            for (int i = 0; i < ClipboardRetryCount; i++)
            {
                try
                {
                    if (hadText)
                    {
                        if (!string.IsNullOrEmpty(savedText))
                        {
                            Clipboard.SetText(savedText, TextDataFormat.UnicodeText);
                        }
                        else
                        {
                            Clipboard.Clear();
                        }
                    }
                    else if (hadFiles && savedFiles != null && savedFiles.Count > 0)
                    {
                        Clipboard.SetFileDropList(savedFiles);
                    }
                    else if (wasEmpty)
                    {
                        Clipboard.Clear();
                    }
                    return;
                }
                catch
                {
                    Thread.Sleep(ClipboardRetryIntervalMs);
                }
            }
        }

        void IInsertBackend.SendCtrlV()
        {
            // 合并 Ctrl Down + V Down + V Up + Ctrl Up 为单次原子 SendInput 数组调用（中间零 Sleep）
            NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[4];

            inputs[0] = CreateVirtualKeyInput(NativeMethods.VK_CONTROL, false);
            inputs[1] = CreateVirtualKeyInput(NativeMethods.VK_V, false);
            inputs[2] = CreateVirtualKeyInput(NativeMethods.VK_V, true);
            inputs[3] = CreateVirtualKeyInput(NativeMethods.VK_CONTROL, true);

            Interlocked.Increment(ref _activeInjectionCount);
            try
            {
                NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
            }
            finally
            {
                Interlocked.Exchange(ref _lastInjectionEndUtcMs, GetCurrentUtcMs());
                Interlocked.Decrement(ref _activeInjectionCount);
            }
        }

        void IInsertBackend.ExecuteUnicodeTyping(string normalized)
        {
            if (string.IsNullOrEmpty(normalized))
            {
                return;
            }

            List<NativeMethods.INPUT> batch = new List<NativeMethods.INPUT>(UnicodeBatchLimit + 4);
            int length = normalized.Length;
            int i = 0;

            while (i < length)
            {
                char ch = normalized[i];
                if (ch == '\n')
                {
                    batch.Add(CreateVirtualKeyInput(NativeMethods.VK_RETURN, false));
                    batch.Add(CreateVirtualKeyInput(NativeMethods.VK_RETURN, true));
                    i++;
                }
                else if (ch == '\t')
                {
                    batch.Add(CreateVirtualKeyInput(NativeMethods.VK_TAB, false));
                    batch.Add(CreateVirtualKeyInput(NativeMethods.VK_TAB, true));
                    i++;
                }
                else if (char.IsHighSurrogate(ch) && i + 1 < length && char.IsLowSurrogate(normalized[i + 1]))
                {
                    char high = ch;
                    char low = normalized[i + 1];
                    batch.Add(CreateUnicodeInput(high, false));
                    batch.Add(CreateUnicodeInput(high, true));
                    batch.Add(CreateUnicodeInput(low, false));
                    batch.Add(CreateUnicodeInput(low, true));
                    i += 2;
                }
                else
                {
                    batch.Add(CreateUnicodeInput(ch, false));
                    batch.Add(CreateUnicodeInput(ch, true));
                    i++;
                }

                if (batch.Count >= UnicodeBatchLimit)
                {
                    FlushInputBatch(batch);
                    Thread.Sleep(5);
                }
            }

            if (batch.Count > 0)
            {
                FlushInputBatch(batch);
            }
        }

        void IInsertBackend.OnError(string message)
        {
            RaiseError(message);
        }

        private void FlushInputBatch(List<NativeMethods.INPUT> batch)
        {
            NativeMethods.INPUT[] array = batch.ToArray();
            Interlocked.Increment(ref _activeInjectionCount);
            try
            {
                NativeMethods.SendInput((uint)array.Length, array, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
            }
            finally
            {
                Interlocked.Exchange(ref _lastInjectionEndUtcMs, GetCurrentUtcMs());
                Interlocked.Decrement(ref _activeInjectionCount);
            }
            batch.Clear();
        }

        private static NativeMethods.INPUT CreateVirtualKeyInput(int vkCode, bool keyUp)
        {
            NativeMethods.INPUT input = new NativeMethods.INPUT();
            input.type = NativeMethods.INPUT_KEYBOARD;
            input.U.ki.wVk = (ushort)vkCode;
            input.U.ki.wScan = 0;
            input.U.ki.dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0;
            input.U.ki.dwExtraInfo = InjectedTag;
            return input;
        }

        private static NativeMethods.INPUT CreateUnicodeInput(char ch, bool keyUp)
        {
            NativeMethods.INPUT input = new NativeMethods.INPUT();
            input.type = NativeMethods.INPUT_KEYBOARD;
            input.U.ki.wVk = 0;
            input.U.ki.wScan = (ushort)ch;
            input.U.ki.dwFlags = keyUp
                ? (NativeMethods.KEYEVENTF_UNICODE | NativeMethods.KEYEVENTF_KEYUP)
                : NativeMethods.KEYEVENTF_UNICODE;
            input.U.ki.dwExtraInfo = InjectedTag;
            return input;
        }

        private void RaiseError(string message)
        {
            Action<string> handler = ErrorOccurred;
            if (handler != null)
            {
                handler(message);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _stopping = true;
            _wakeSignal.Set();

            if (_workerThread != null && _workerThread.IsAlive)
            {
                _workerThread.Join(1000);
            }
            _wakeSignal.Dispose();
        }
    }
}
