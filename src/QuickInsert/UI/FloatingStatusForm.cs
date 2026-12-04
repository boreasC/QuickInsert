using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using QuickInsert.Core;

namespace QuickInsert.UI
{
    /// <summary>
    /// 单键快录开启时在屏幕右下角展示的无焦点置顶迷你浮标。
    /// 使用 WS_EX_NOACTIVATE + SW_SHOWNOACTIVATE，点击和拖拽均绝不抢占目标输入窗口焦点。
    /// </summary>
    public sealed class FloatingStatusForm : Form
    {
        private readonly Font _textFont;
        private string _displayText = "快录开启 · 默认预设 · F8关闭";
        private bool _isEditingPaused;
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
            DoubleBuffered = true;
            BackColor = UiTheme.FloatBack;
            Cursor = Cursors.SizeAll;
            Opacity = 0.94;

            _textFont = UiTheme.CreateFont(9.5f, FontStyle.Bold);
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

        public void UpdateStatus(string presetName, string hotkeyLabel, bool isEditingPaused)
        {
            string safePreset = string.IsNullOrWhiteSpace(presetName) ? "默认预设" : presetName.Trim();
            if (safePreset.Length > 14)
            {
                safePreset = safePreset.Substring(0, 14) + "…";
            }
            string safeHotkey = string.IsNullOrWhiteSpace(hotkeyLabel) ? "F8" : hotkeyLabel.Trim();

            _isEditingPaused = isEditingPaused;
            _displayText = isEditingPaused
                ? string.Format("快录暂停(编辑中) · {0} · {1}关闭", safePreset, safeHotkey)
                : string.Format("快录开启 · {0} · {1}关闭", safePreset, safeHotkey);

            int oldRight = Right;
            RecalculateBounds();

            // 若停靠在默认位置，宽度变化时保持右边缘对齐不越界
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

        private void MoveToDefaultBottomRight()
        {
            Rectangle area = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.WorkingArea
                : new Rectangle(0, 0, 1280, 720);

            int marginX = 18;
            int marginY = 16;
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
            Size textSize = TextRenderer.MeasureText(_displayText, _textFont);
            int targetWidth = Math.Max(220, textSize.Width + 44);
            int targetHeight = Math.Max(34, textSize.Height + 16);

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

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float radius = rect.Height / 2f;

            using (GraphicsPath path = IconFactory.CreateRoundedRectPath(rect, radius))
            using (SolidBrush bg = new SolidBrush(UiTheme.FloatBack))
            using (Pen border = new Pen(UiTheme.FloatBorder, 1.2f))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }

            // 状态圆点
            float dotSize = 10f;
            float dotX = 14f;
            float dotY = (Height - dotSize) / 2f;
            Color dotColor = _isEditingPaused ? UiTheme.FloatWarnDot : UiTheme.FloatGreenDot;
            using (SolidBrush dotBrush = new SolidBrush(dotColor))
            {
                g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
            }

            Rectangle textRect = new Rectangle(30, 0, Width - 38, Height);
            TextRenderer.DrawText(
                g,
                _displayText,
                _textFont,
                textRect,
                Color.White,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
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
                if (_textFont != null)
                {
                    _textFont.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
