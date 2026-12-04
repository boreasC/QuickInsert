using System;
using System.Collections.Generic;
using System.Collections.Specialized;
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
    /// 支持剪贴板保护粘贴（默认，自动备份与延迟恢复原剪贴板）和 Unicode 直接键入两种模式，
    /// 以及可选的「触发前先在鼠标当前位置左键点击聚焦」能力。
    /// </summary>
    public sealed class TextInserter : IDisposable
    {
        private static readonly UIntPtr InjectedTag = new UIntPtr(0x51494E53); // "QINS"
        private const int ClipboardRetryCount = 8;
        private const int ClipboardRetryIntervalMs = 15;
        private const int UnicodeBatchLimit = 64;

        private readonly object _queueLock = new object();
        private readonly Queue<InsertJob> _queue = new Queue<InsertJob>();
        private readonly AutoResetEvent _wakeSignal = new AutoResetEvent(false);
        private readonly Thread _workerThread;
        private volatile bool _stopping;
        private bool _disposed;

        // 连续快录批次的剪贴板备份状态（仅在 STA 工作线程内访问）
        private bool _hasPendingRestore;
        private bool _backupHadText;
        private string _backupText;
        private bool _backupHadFileDrop;
        private StringCollection _backupFileDrop;
        private bool _backupWasEmpty;
        private string _lastInjectedClipboardText;
        private DateTime _restoreDeadlineUtc;

        public event Action<string> ErrorOccurred;

        public TextInserter()
        {
            _workerThread = new Thread(WorkerLoop);
            _workerThread.Name = "QuickInsert.TextInserter.STA";
            _workerThread.IsBackground = true;
            _workerThread.SetApartmentState(ApartmentState.STA);
            _workerThread.Start();
        }

        /// <summary>
        /// 规范化文本换行符。
        /// </summary>
        public static string NormalizeLineEndings(string text, bool useCrLf)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            string unified = text.Replace("\r\n", "\n").Replace("\r", "\n");
            return useCrLf ? unified.Replace("\n", "\r\n") : unified;
        }

        public void Enqueue(InsertJob job)
        {
            if (_disposed || _stopping || job == null || string.IsNullOrEmpty(job.Text))
            {
                return;
            }

            lock (_queueLock)
            {
                _queue.Enqueue(job);
            }
            _wakeSignal.Set();
        }

        private void WorkerLoop()
        {
            while (!_stopping)
            {
                InsertJob nextJob = null;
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
                        ExecuteJob(nextJob);
                    }
                    catch (Exception ex)
                    {
                        RaiseError("文本插入失败：" + ex.Message);
                    }
                    continue;
                }

                if (_hasPendingRestore)
                {
                    int waitMs = (int)(_restoreDeadlineUtc - DateTime.UtcNow).TotalMilliseconds;
                    if (waitMs > 0)
                    {
                        _wakeSignal.WaitOne(waitMs);
                        continue;
                    }

                    // 再次检查等待期间是否已有新任务到达；若有新任务，延后恢复避免竞态
                    bool hasMore;
                    lock (_queueLock)
                    {
                        hasMore = _queue.Count > 0;
                    }
                    if (hasMore)
                    {
                        continue;
                    }

                    TryRestoreClipboardSnapshot();
                    continue;
                }

                _wakeSignal.WaitOne();
            }

            if (_hasPendingRestore)
            {
                TryRestoreClipboardSnapshot();
            }
        }

        private void ExecuteJob(InsertJob job)
        {
            if (job.ClickBeforeInsert)
            {
                SendMouseLeftClick();
                int focusWait = job.ClickFocusDelayMs > 0 ? job.ClickFocusDelayMs : AppConfig.DefaultClickFocusDelayMs;
                Thread.Sleep(focusWait);
            }

            if (job.Mode == InsertMode.UnicodeTyping)
            {
                ExecuteUnicodeTyping(job.Text);
            }
            else
            {
                ExecuteClipboardPaste(job);
            }
        }

        private void ExecuteClipboardPaste(InsertJob job)
        {
            string normalized = NormalizeLineEndings(job.Text, true);

            // 若尚未有挂起的恢复快照，先备份用户当前剪贴板
            if (!_hasPendingRestore)
            {
                CaptureClipboardSnapshot();
            }

            if (!TrySetClipboardTextWithRetry(normalized))
            {
                RaiseError("写入剪贴板失败（剪贴板正被其他程序占用）。");
                return;
            }

            _lastInjectedClipboardText = normalized;
            _hasPendingRestore = true;

            SendCtrlV();

            int delayMs = job.ClipboardRestoreDelayMs >= 30
                ? job.ClipboardRestoreDelayMs
                : AppConfig.DefaultClipboardRestoreDelayMs;
            _restoreDeadlineUtc = DateTime.UtcNow.AddMilliseconds(delayMs);
        }

        private void CaptureClipboardSnapshot()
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

        private void TryRestoreClipboardSnapshot()
        {
            string expectedText = _lastInjectedClipboardText;
            bool hadText = _backupHadText;
            string savedText = _backupText;
            bool hadFiles = _backupHadFileDrop;
            StringCollection savedFiles = _backupFileDrop;
            bool wasEmpty = _backupWasEmpty;

            _hasPendingRestore = false;
            _lastInjectedClipboardText = null;
            _backupHadText = false;
            _backupText = null;
            _backupHadFileDrop = false;
            _backupFileDrop = null;
            _backupWasEmpty = false;

            // 仅在剪贴板仍是本次写入文本时才恢复，防止覆盖用户随后手动复制的内容
            string currentText;
            if (!TryGetClipboardTextWithRetry(out currentText))
            {
                return;
            }
            if (!string.Equals(currentText, expectedText, StringComparison.Ordinal))
            {
                return;
            }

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

        private static bool TrySetClipboardTextWithRetry(string text)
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

        private static bool TryGetClipboardTextWithRetry(out string text)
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

        private static void SendMouseLeftClick()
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

        private static void SendCtrlV()
        {
            NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[4];

            inputs[0] = CreateVirtualKeyInput(NativeMethods.VK_CONTROL, false);
            inputs[1] = CreateVirtualKeyInput(NativeMethods.VK_V, false);
            inputs[2] = CreateVirtualKeyInput(NativeMethods.VK_V, true);
            inputs[3] = CreateVirtualKeyInput(NativeMethods.VK_CONTROL, true);

            NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
        }

        private static void ExecuteUnicodeTyping(string text)
        {
            string normalized = NormalizeLineEndings(text, false);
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
                    // Emoji / 扩展平面字符代理对成对连续放入同一批 SendInput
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

        private static void FlushInputBatch(List<NativeMethods.INPUT> batch)
        {
            NativeMethods.INPUT[] array = batch.ToArray();
            NativeMethods.SendInput((uint)array.Length, array, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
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
