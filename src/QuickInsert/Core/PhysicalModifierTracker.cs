using System;
using System.Collections.Generic;

namespace QuickInsert.Core
{
    public struct PhysicalModifierState
    {
        public bool IsCtrlDown;
        public bool IsAltDown;
        public bool IsWinDown;
    }

    /// <summary>
    /// 基于非注入（!LLKHF_INJECTED）物理按键事件精确跟踪真实 Ctrl / Alt / Win 修饰键状态。
    /// 彻底避免 TextInserter 注入 Ctrl+V 时，GetAsyncKeyState(VK_CONTROL) 将用户紧接着按下的物理 A/C/V
    /// 误判为组合快捷键（如 Ctrl+A 全选导致后续粘贴覆盖全部已输入内容）。
    /// </summary>
    public sealed class PhysicalModifierTracker
    {
        public const int VkControl = 0x11;
        public const int VkLControl = 0xA2;
        public const int VkRControl = 0xA3;
        public const int VkMenu = 0x12;
        public const int VkLMenu = 0xA4;
        public const int VkRMenu = 0xA5;
        public const int VkLWin = 0x5B;
        public const int VkRWin = 0x5C;

        private readonly object _lock = new object();
        private readonly HashSet<int> _pressedCtrl = new HashSet<int>();
        private readonly HashSet<int> _pressedAlt = new HashSet<int>();
        private readonly HashSet<int> _pressedWin = new HashSet<int>();

        public static bool IsCtrlVk(int vkCode)
        {
            return vkCode == VkControl || vkCode == VkLControl || vkCode == VkRControl;
        }

        public static bool IsAltVk(int vkCode)
        {
            return vkCode == VkMenu || vkCode == VkLMenu || vkCode == VkRMenu;
        }

        public static bool IsWinVk(int vkCode)
        {
            return vkCode == VkLWin || vkCode == VkRWin;
        }

        public static bool IsTrackedModifierVk(int vkCode)
        {
            return IsCtrlVk(vkCode) || IsAltVk(vkCode) || IsWinVk(vkCode);
        }

        /// <summary>
        /// 处理钩子收到的按键事件：仅更新非注入物理修饰键状态，忽略所有注入事件。
        /// </summary>
        public void ObserveKeyEvent(int vkCode, bool isKeyDown, bool isKeyUp, bool isInjected)
        {
            if (isInjected || !IsTrackedModifierVk(vkCode))
            {
                return;
            }

            lock (_lock)
            {
                HashSet<int> bucket = GetBucket(vkCode);
                if (bucket == null)
                {
                    return;
                }

                if (isKeyDown)
                {
                    bucket.Add(vkCode);
                }
                else if (isKeyUp)
                {
                    bucket.Remove(vkCode);
                    // 兜底：若松开通用虚拟码，同步清理左右对应码，反之若左右均松开也清理通用码
                    if (vkCode == VkControl)
                    {
                        bucket.Clear();
                    }
                    else if (vkCode == VkMenu)
                    {
                        bucket.Clear();
                    }
                }
            }
        }

        /// <summary>
        /// 获取当前真实物理修饰键状态。
        /// 仅在非程序注入窗口内，允许通过 asyncKeyPressedProbe 清理“已记录按下但系统实际已松开”的滞留键
        /// （例如用户在提权 UAC 窗口松开物理 Ctrl 导致低级钩子错过 KeyUp）；
        /// 绝不反向根据系统异步键态把注入的 Ctrl 错认为物理按下。
        /// </summary>
        public PhysicalModifierState GetState(Func<int, bool> asyncKeyPressedProbe, bool isProgramInjecting)
        {
            lock (_lock)
            {
                if (!isProgramInjecting && asyncKeyPressedProbe != null)
                {
                    PruneReleasedStaleKeys(_pressedCtrl, asyncKeyPressedProbe);
                    PruneReleasedStaleKeys(_pressedAlt, asyncKeyPressedProbe);
                    PruneReleasedStaleKeys(_pressedWin, asyncKeyPressedProbe);
                }

                return new PhysicalModifierState
                {
                    IsCtrlDown = _pressedCtrl.Count > 0,
                    IsAltDown = _pressedAlt.Count > 0,
                    IsWinDown = _pressedWin.Count > 0
                };
            }
        }

        public void Reset()
        {
            lock (_lock)
            {
                _pressedCtrl.Clear();
                _pressedAlt.Clear();
                _pressedWin.Clear();
            }
        }

        private HashSet<int> GetBucket(int vkCode)
        {
            if (IsCtrlVk(vkCode)) return _pressedCtrl;
            if (IsAltVk(vkCode)) return _pressedAlt;
            if (IsWinVk(vkCode)) return _pressedWin;
            return null;
        }

        private static void PruneReleasedStaleKeys(HashSet<int> bucket, Func<int, bool> isKeyDownProbe)
        {
            if (bucket.Count == 0)
            {
                return;
            }

            List<int> stale = null;
            foreach (int vk in bucket)
            {
                if (!isKeyDownProbe(vk))
                {
                    if (stale == null)
                    {
                        stale = new List<int>();
                    }
                    stale.Add(vk);
                }
            }

            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                {
                    bucket.Remove(stale[i]);
                }
            }
        }
    }
}
