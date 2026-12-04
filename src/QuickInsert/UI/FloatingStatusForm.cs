using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using QuickInsert.Core;

namespace QuickInsert.UI
{
    /// <summary>
    /// 单键快录开启时在屏幕右下角展示的 iOS 27 液态玻璃风格无焦点置顶迷你浮标。
    /// 使用 WS_EX_NOACTIVATE + SW_SHOWNOACTIVATE，点击和拖拽均绝不抢占目标输入窗口焦点，
    /// 支持跟随主界面浅色/暗夜液态玻璃主题实时切换。
    /// </summary>
    public sealed class FloatingStatusForm : Form
    {
        private readonly Font _stateFont;
        private readonly Font _presetFont;
        private readonly Font _hotkeyFont;

        private string _stateText = "快录已开启";
        private string _presetText = "默认预设";
        private string _hotkeyText = "F8 关闭";

        private bool _isEditingPaused;
        private bool _isDarkTheme;
        private bool _dragging;
        private Point _dragStartMouseScreen;
        private Point _dragStartFormLocation;
        private bool _hasSavedPosition;

        public event Action<Point> PositionCommitted;

        public FloatingStatusForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            Cursor = Cursors.SizeAll;
            Opacity = 0.96;

            _stateFont = new Font("Microsoft YaHei UI", 9.25f, FontStyle.Bold);
            _presetFont = new Font("Microsoft YaHei UI", 9.25f, FontStyle.Regular);
            _hotkeyFont = new Font("Consolas", 8.75f, FontStyle.Bold);

            BackColor = Color.FromArgb(242, 247, 255);
            RecalculateBounds();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_NOACTIVATE
                            | NativeMethods.WS_EX_TOOLWINDOW
                            | NativeMethods.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // 鼠标点击/拖动浮标时不激活窗口，保持当前输入目标的焦点不被打断
            if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(NativeMethods.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        public void SetTheme(bool isDark)
        {
            if (_isDarkTheme == isDark)
            {
                return;
            }
            _isDarkTheme = isDark;
            BackColor = _isDarkTheme
                ? Color.FromArgb(22, 32, 52)
                : Color.FromArgb(242, 247, 255);
            Invalidate();
        }

        public void UpdateStatus(string presetName, string hotkeyLabel, bool isEditingPaused)
        {
            string safePreset = string.IsNullOrWhiteSpace(presetName) ? "默认预设" : presetName.Trim();
            if (safePreset.Length > 14)
            {
                safePreset = safePreset.Substring(0, 14) + "…";
            }
            string safeHotkey = string.IsNullOrWhiteSpace(hotkeyLabel) ? "F8" : hotkeyLabel.Trim();

            _isEditingPaused = isEditingPaused;
            _stateText = isEditingPaused ? "快录暂停(编辑中)" : "快录已开启";
            _presetText = safePreset;
            _hotkeyText = safeHotkey + " 关闭";

            int oldRight = Right;
            RecalculateBounds();

            if (!_hasSavedPosition)
            {
                MoveToDefaultBottomRight();
            }
            else
            {
                EnsureOnScreen(oldRight - Width, Top);
            }

            Invalidate();
        }

        public void ApplySavedPosition(int? x, int? y)
        {
            if (x.HasValue && y.HasValue && IsPointVisibleOnAnyScreen(new Rectangle(x.Value, y.Value, Width, Height)))
            {
                _hasSavedPosition = true;
                Location = new Point(x.Value, y.Value);
            }
            else
            {
                _hasSavedPosition = false;
                MoveToDefaultBottomRight();
            }
        }

        public void ShowNoActivate()
        {
            if (!IsHandleCreated)
            {
                CreateHandle();
            }
            if (!_hasSavedPosition)
            {
                MoveToDefaultBottomRight();
            }
            else if (!IsPointVisibleOnAnyScreen(Bounds))
            {
                _hasSavedPosition = false;
                MoveToDefaultBottomRight();
            }

            NativeMethods.ShowWindow(Handle, NativeMethods.SW_SHOWNOACTIVATE);
            Visible = true;
            Invalidate();
        }

        public void HideSafely()
        {
            if (Visible)
            {
                Hide();
            }
        }

        private float GetDpiScale()
        {
            try
            {
                int dpi = DeviceDpi;
                if (dpi >= 96)
                {
                    return dpi / 96f;
                }
            }
            catch
            {
            }
            return 1f;
        }

        private int ScalePx(float basePx)
        {
            return (int)Math.Round(basePx * GetDpiScale());
        }

        private void MoveToDefaultBottomRight()
        {
            Rectangle area = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.WorkingArea
                : new Rectangle(0, 0, 1280, 720);

            int marginX = ScalePx(18);
            int marginY = ScalePx(16);
            Location = new Point(
                Math.Max(area.Left, area.Right - Width - marginX),
                Math.Max(area.Top, area.Bottom - Height - marginY));
        }

        private void EnsureOnScreen(int desiredX, int desiredY)
        {
            Rectangle proposed = new Rectangle(desiredX, desiredY, Width, Height);
            if (IsPointVisibleOnAnyScreen(proposed))
            {
                Location = new Point(desiredX, desiredY);
            }
            else
            {
                MoveToDefaultBottomRight();
            }
        }

        private static bool IsPointVisibleOnAnyScreen(Rectangle rect)
        {
            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                Rectangle intersect = Rectangle.Intersect(screens[i].WorkingArea, rect);
                if (intersect.Width >= 40 && intersect.Height >= 20)
                {
                    return true;
                }
            }
            return false;
        }

        private void RecalculateBounds()
        {
            TextFormatFlags measureFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            Size stateSize = TextRenderer.MeasureText(_stateText, _stateFont, Size.Empty, measureFlags);
            Size sepSize = TextRenderer.MeasureText("·", _presetFont, Size.Empty, measureFlags);
            Size presetSize = TextRenderer.MeasureText(_presetText, _presetFont, Size.Empty, measureFlags);
            Size hotkeySize = TextRenderer.MeasureText(_hotkeyText, _hotkeyFont, Size.Empty, measureFlags);

            int leftPad = ScalePx(14);
            int dotArea = ScalePx(18);
            int gap = ScalePx(7);
            int badgePadX = ScalePx(16);
            int rightPad = ScalePx(12);

            int targetWidth = leftPad + dotArea + stateSize.Width + gap + sepSize.Width + gap + presetSize.Width + gap + hotkeySize.Width + badgePadX + rightPad;
            int minWidth = ScalePx(240);
            if (targetWidth < minWidth)
            {
                targetWidth = minWidth;
            }

            int maxTextH = Math.Max(stateSize.Height, Math.Max(presetSize.Height, hotkeySize.Height));
            int targetHeight = Math.Max(ScalePx(38), maxTextH + ScalePx(18));

            if (Width != targetWidth || Height != targetHeight)
            {
                Size = new Size(targetWidth, targetHeight);
                UpdateRoundedRegion();
            }
        }

        private void UpdateRoundedRegion()
        {
            float radius = Height / 2f;
            using (GraphicsPath path = IconFactory.CreateRoundedRectPath(new RectangleF(0, 0, Width, Height), radius))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null)
                {
                    old.Dispose();
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF outerRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float radius = outerRect.Height / 2f;

            // iOS 27 液态玻璃双层渐变胶囊 + 镜面折射高光
            Color bgTop = _isDarkTheme ? Color.FromArgb(35, 49, 78) : Color.FromArgb(250, 253, 255);
            Color bgBottom = _isDarkTheme ? Color.FromArgb(18, 26, 44) : Color.FromArgb(232, 241, 252);
            Color borderColor = _isDarkTheme ? Color.FromArgb(88, 255, 255, 255) : Color.FromArgb(185, 198, 218);
            Color innerSpecTop = _isDarkTheme ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(220, 255, 255, 255);

            using (GraphicsPath capsulePath = IconFactory.CreateRoundedRectPath(outerRect, radius))
            using (LinearGradientBrush bgBrush = new LinearGradientBrush(outerRect, bgTop, bgBottom, 90f))
            {
                g.FillPath(bgBrush, capsulePath);

                // 上半部镜面玻璃光泽层
                Region savedClip = g.Clip;
                g.SetClip(capsulePath);
                RectangleF shineRect = new RectangleF(0, 0, Width, Height * 0.48f);
                using (LinearGradientBrush shineBrush = new LinearGradientBrush(
                    shineRect,
                    _isDarkTheme ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(145, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255),
                    90f))
                {
                    g.FillRectangle(shineBrush, shineRect);
                }
                g.Clip = savedClip;

                // 内高光折射边 + 清晰外描边
                RectangleF innerRect = new RectangleF(1.5f, 1.5f, Width - 3f, Height - 3f);
                using (GraphicsPath innerPath = IconFactory.CreateRoundedRectPath(innerRect, Math.Max(1f, innerRect.Height / 2f)))
                using (Pen innerPen = new Pen(innerSpecTop, 1f))
                using (Pen borderPen = new Pen(borderColor, 1.2f))
                {
                    g.DrawPath(innerPen, innerPath);
                    g.DrawPath(borderPen, capsulePath);
                }
            }

            // 指示光点（含柔和外光晕）
            float dotSize = ScalePx(9);
            float haloSize = ScalePx(17);
            float dotCenterX = ScalePx(18);
            float dotCenterY = Height / 2f;

            Color dotColor = _isEditingPaused
                ? (_isDarkTheme ? Color.FromArgb(251, 191, 36) : Color.FromArgb(245, 158, 11))
                : (_isDarkTheme ? Color.FromArgb(34, 211, 150) : Color.FromArgb(16, 185, 129));
            Color haloColor = Color.FromArgb(_isDarkTheme ? 58 : 48, dotColor);

            using (SolidBrush haloBrush = new SolidBrush(haloColor))
            using (SolidBrush dotBrush = new SolidBrush(dotColor))
            {
                g.FillEllipse(haloBrush, dotCenterX - haloSize / 2f, dotCenterY - haloSize / 2f, haloSize, haloSize);
                g.FillEllipse(dotBrush, dotCenterX - dotSize / 2f, dotCenterY - dotSize / 2f, dotSize, dotSize);
            }

            // 三段文字排布：状态 + · + 预设名 + 热键药丸
            TextFormatFlags drawFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            int cursorX = ScalePx(32);
            int gap = ScalePx(7);

            Color stateColor = _isEditingPaused
                ? (_isDarkTheme ? Color.FromArgb(252, 211, 77) : Color.FromArgb(180, 83, 9))
                : (_isDarkTheme ? Color.FromArgb(94, 234, 212) : Color.FromArgb(4, 120, 87));
            Color sepColor = _isDarkTheme ? Color.FromArgb(127, 145, 178) : Color.FromArgb(132, 148, 174);
            Color presetColor = _isDarkTheme ? Color.FromArgb(242, 246, 255) : Color.FromArgb(16, 25, 43);

            Size stateSize = TextRenderer.MeasureText(_stateText, _stateFont, Size.Empty, drawFlags);
            TextRenderer.DrawText(g, _stateText, _stateFont, new Rectangle(cursorX, 0, stateSize.Width + 2, Height), stateColor, drawFlags);
            cursorX += stateSize.Width + gap;

            Size sepSize = TextRenderer.MeasureText("·", _presetFont, Size.Empty, drawFlags);
            TextRenderer.DrawText(g, "·", _presetFont, new Rectangle(cursorX, 0, sepSize.Width + 2, Height), sepColor, drawFlags);
            cursorX += sepSize.Width + gap;

            Size presetSize = TextRenderer.MeasureText(_presetText, _presetFont, Size.Empty, drawFlags);
            TextRenderer.DrawText(g, _presetText, _presetFont, new Rectangle(cursorX, 0, presetSize.Width + 2, Height), presetColor, drawFlags);
            cursorX += presetSize.Width + gap;

            // 热键小药丸徽章
            Size hotkeySize = TextRenderer.MeasureText(_hotkeyText, _hotkeyFont, Size.Empty, drawFlags);
            int badgePadX = ScalePx(8);
            int badgeH = Math.Min(Height - ScalePx(12), hotkeySize.Height + ScalePx(8));
            int badgeW = hotkeySize.Width + badgePadX * 2;
            RectangleF badgeRect = new RectangleF(cursorX, (Height - badgeH) / 2f, badgeW, badgeH);

            Color badgeBg = _isDarkTheme ? Color.FromArgb(48, 255, 255, 255) : Color.FromArgb(22, 16, 36, 72);
            Color badgeBorder = _isDarkTheme ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(32, 16, 36, 72);
            Color badgeText = _isDarkTheme ? Color.FromArgb(215, 226, 244) : Color.FromArgb(67, 81, 106);

            using (GraphicsPath badgePath = IconFactory.CreateRoundedRectPath(badgeRect, badgeH / 2f))
            using (SolidBrush badgeBrush = new SolidBrush(badgeBg))
            using (Pen badgePen = new Pen(badgeBorder, 1f))
            {
                g.FillPath(badgeBrush, badgePath);
                g.DrawPath(badgePen, badgePath);
            }

            TextRenderer.DrawText(
                g,
                _hotkeyText,
                _hotkeyFont,
                Rectangle.Round(badgeRect),
                badgeText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragStartMouseScreen = Cursor.Position;
                _dragStartFormLocation = Location;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                Point current = Cursor.Position;
                int dx = current.X - _dragStartMouseScreen.X;
                int dy = current.Y - _dragStartMouseScreen.Y;
                Location = new Point(_dragStartFormLocation.X + dx, _dragStartFormLocation.Y + dy);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging && e.Button == MouseButtons.Left)
            {
                _dragging = false;
                Capture = false;
                _hasSavedPosition = true;
                Action<Point> handler = PositionCommitted;
                if (handler != null)
                {
                    handler(Location);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_stateFont != null) _stateFont.Dispose();
                if (_presetFont != null) _presetFont.Dispose();
                if (_hotkeyFont != null) _hotkeyFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
