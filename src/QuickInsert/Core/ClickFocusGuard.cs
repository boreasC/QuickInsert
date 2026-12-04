using System;

namespace QuickInsert.Core
{
    /// <summary>
    /// 「触发前点击鼠标聚焦」防双击/三击选词替换守卫。
    /// 当用户在同一前台窗口、同一鼠标坐标（双击容差内）连续按键快录时，
    /// 跳过重复的左键单击，防止 Windows 将短时间连续左键单击识别为双击选词或三击选整行
    /// 而导致紧随其后的粘贴替换刚插入的文本。
    /// </summary>
    public sealed class ClickFocusGuard
    {
        public const int MinContinuousWindowMs = 1200;
        public const int DoubleClickSafetyMarginMs = 250;
        public const int MinSpatialTolerancePx = 8;

        private bool _hasRecord;
        private long _lastClickTimeMs;
        private long _lastActivityTimeMs;
        private int _lastX;
        private int _lastY;
        private long _lastForegroundHwnd;

        /// <summary>
        /// 判断本次插入是否应该执行模拟鼠标左键单击；若处于同窗口同坐标连续快录窗口期则返回 false 跳过点击。
        /// </summary>
        public bool ShouldClick(
            long nowUtcMs,
            int cursorX,
            int cursorY,
            long foregroundHwnd,
            int systemDoubleClickTimeMs,
            int systemDoubleClickDx,
            int systemDoubleClickDy)
        {
            int safeDblClickMs = systemDoubleClickTimeMs > 0 ? systemDoubleClickTimeMs : 500;
            int continuousWindowMs = Math.Max(safeDblClickMs + DoubleClickSafetyMarginMs, MinContinuousWindowMs);
            int tolX = Math.Max(Math.Abs(systemDoubleClickDx), MinSpatialTolerancePx);
            int tolY = Math.Max(Math.Abs(systemDoubleClickDy), MinSpatialTolerancePx);

            if (_hasRecord)
            {
                bool sameWindow = foregroundHwnd != 0 && foregroundHwnd == _lastForegroundHwnd;
                bool sameSpot = Math.Abs(cursorX - _lastX) <= tolX && Math.Abs(cursorY - _lastY) <= tolY;
                long sinceActivityMs = nowUtcMs - _lastActivityTimeMs;
                long sinceClickMs = nowUtcMs - _lastClickTimeMs;

                // 条件 1：同一窗口 + 同一位置 + 仍处于连续快录活跃窗口期 → 焦点已在目标输入框，跳过重复点击
                if (sameWindow && sameSpot && sinceActivityMs >= 0 && sinceActivityMs < continuousWindowMs)
                {
                    _lastActivityTimeMs = nowUtcMs;
                    return false;
                }

                // 条件 2：绝对双击底线防护 — 即使窗口句柄短暂未知，只要仍在系统双击时间窗口内且鼠标未移动也绝不补点触发双击
                if (sameSpot && sinceClickMs >= 0 && sinceClickMs <= safeDblClickMs + DoubleClickSafetyMarginMs)
                {
                    _lastActivityTimeMs = nowUtcMs;
                    return false;
                }
            }

            _hasRecord = true;
            _lastClickTimeMs = nowUtcMs;
            _lastActivityTimeMs = nowUtcMs;
            _lastX = cursorX;
            _lastY = cursorY;
            _lastForegroundHwnd = foregroundHwnd;
            return true;
        }

        /// <summary>
        /// 点击聚焦并等待焦点切换生效后，用最新前台窗口句柄刷新记录，避免首次跨窗口点击后误判窗口切换。
        /// </summary>
        public void UpdateForegroundAfterClick(long foregroundHwnd, long nowUtcMs)
        {
            if (!_hasRecord)
            {
                return;
            }
            if (foregroundHwnd != 0)
            {
                _lastForegroundHwnd = foregroundHwnd;
            }
            _lastActivityTimeMs = nowUtcMs;
        }

        public void Reset()
        {
            _hasRecord = false;
            _lastClickTimeMs = 0;
            _lastActivityTimeMs = 0;
            _lastX = 0;
            _lastY = 0;
            _lastForegroundHwnd = 0;
        }
    }
}
