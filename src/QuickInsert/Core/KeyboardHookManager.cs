using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace QuickInsert.Core
{
    /// <summary>
    /// 全局低级键盘钩子管理器（WH_KEYBOARD_LL）。
    /// 回调内毫秒级返回，绝不执行剪贴板读写或阻塞等待，通过异步事件派发任务。
    /// </summary>
    public sealed class KeyboardHookManager : IDisposable
    {
        private readonly HookDecisionEngine _engine;
        private readonly PhysicalModifierTracker _modifierTracker = new PhysicalModifierTracker();
        private readonly uint _currentProcessId;
        private readonly NativeMethods.LowLevelKeyboardProc _hookProc;
        private Func<bool> _isProgramInjectingProbe;
        private IntPtr _hookHandle = IntPtr.Zero;
        private bool _disposed;

        public event EventHandler ToggleRequested;
        public event Action<string, string> InsertRequested;

        public void SetProgramInjectingProbe(Func<bool> probe)
        {
            _isProgramInjectingProbe = probe;
        }

        public bool IsInstalled
        {
            get { return _hookHandle != IntPtr.Zero; }
        }

        public KeyboardHookManager(HookDecisionEngine engine)
        {
            if (engine == null)
            {
                throw new ArgumentNullException("engine");
            }
            _engine = engine;
            _currentProcessId = (uint)Process.GetCurrentProcess().Id;
            _hookProc = HookCallback;
        }

        public void Install()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("KeyboardHookManager");
            }
            if (_hookHandle != IntPtr.Zero)
            {
                return;
            }

            IntPtr moduleHandle = IntPtr.Zero;
            using (Process curProcess = Process.GetCurrentProcess())
            {
                ProcessModule mainModule = curProcess.MainModule;
                if (mainModule != null)
                {
                    moduleHandle = NativeMethods.GetModuleHandle(mainModule.ModuleName);
                }
            }

            _hookHandle = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_KEYBOARD_LL,
                _hookProc,
                moduleHandle,
                0);

            if (_hookHandle == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                throw new Win32Exception(err, "安装全局键盘钩子 WH_KEYBOARD_LL 失败。");
            }
        }

        public void Uninstall()
        {
            if (_hookHandle != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hookHandle);
                _hookHandle = IntPtr.Zero;
            }
            _modifierTracker.Reset();
            _engine.ResetPressedState();
        }

        public bool IsSelfWindowForeground()
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            if (foreground == IntPtr.Zero)
            {
                return false;
            }
            uint foregroundPid;
            NativeMethods.GetWindowThreadProcessId(foreground, out foregroundPid);
            return foregroundPid == _currentProcessId;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode < 0)
            {
                return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            try
            {
                int msg = wParam.ToInt32();
                bool isKeyDown = (msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN);
                bool isKeyUp = (msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP);

                if (!isKeyDown && !isKeyUp)
                {
                    return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                }

                NativeMethods.KBDLLHOOKSTRUCT hookInfo =
                    (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));

                bool isInjected =
                    (hookInfo.flags & NativeMethods.LLKHF_INJECTED) != 0 ||
                    (hookInfo.flags & NativeMethods.LLKHF_LOWER_IL_INJECTED) != 0;

                // 严格基于非注入物理修饰键事件追踪真实 Ctrl/Alt/Win 状态，
                // 彻底避免 SendCtrlV() 注入的 VK_CONTROL 将紧随其后的物理 A/C/V 误放行成 Ctrl+A 全选替换！
                _modifierTracker.ObserveKeyEvent((int)hookInfo.vkCode, isKeyDown, isKeyUp, isInjected);

                Func<bool> probe = _isProgramInjectingProbe;
                bool isProgramInjecting = probe != null && probe();
                PhysicalModifierState modifiers = _modifierTracker.GetState(NativeMethods.IsKeyPressed, isProgramInjecting);

                KeyboardEventInput input = new KeyboardEventInput
                {
                    VkCode = (int)hookInfo.vkCode,
                    IsKeyDown = isKeyDown,
                    IsKeyUp = isKeyUp,
                    IsInjected = isInjected,
                    IsCtrlDown = modifiers.IsCtrlDown,
                    IsAltDown = modifiers.IsAltDown,
                    IsWinDown = modifiers.IsWinDown,
                    IsSelfForeground = IsSelfWindowForeground()
                };

                HookDecision decision = _engine.Decide(input);

                if (decision.Action == HookAction.ToggleQuickInsert)
                {
                    DispatchToggleAsync();
                    return (IntPtr)1;
                }

                if (decision.Action == HookAction.TriggerInsert)
                {
                    DispatchInsertAsync(decision.KeyId, decision.TextToInsert);
                    return (IntPtr)1;
                }

                if (decision.ShouldSwallow)
                {
                    return (IntPtr)1;
                }
            }
            catch
            {
                // 钩子回调中吞掉意外异常，防止系统卸载全局键盘钩子
            }

            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        private void DispatchToggleAsync()
        {
            EventHandler handler = ToggleRequested;
            if (handler == null)
            {
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    handler(this, EventArgs.Empty);
                }
                catch
                {
                    // 由上层事件订阅者自行处理 UI 异常
                }
            });
        }

        private void DispatchInsertAsync(string keyId, string textToInsert)
        {
            Action<string, string> handler = InsertRequested;
            if (handler == null)
            {
                return;
            }
            // TextInserter.Enqueue 为纯内存入队（微秒级），直接调用即可保持顺序且不阻塞钩子
            handler(keyId, textToInsert);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            Uninstall();
        }
    }
}
