using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace QuickInsert.Core
{
    /// <summary>
    /// 运行时动态矢量生成系统托盘与窗体图标（零外置 .ico 文件依赖）。
    /// 开启态：翠绿色；关闭态：灰蓝色。
    /// </summary>
    public static class IconFactory
    {
        private static readonly Color ActiveTopColor = Color.FromArgb(34, 197, 94);    // #22C55E
        private static readonly Color ActiveBottomColor = Color.FromArgb(22, 163, 74); // #16A34A
        private static readonly Color InactiveTopColor = Color.FromArgb(100, 116, 139); // #64748B
        private static readonly Color InactiveBottomColor = Color.FromArgb(71, 85, 105); // #475569

        public static Icon CreateStatusIcon(bool active, int size)
        {
            if (size < 16)
            {
                size = 16;
            }

            using (Bitmap bmp = new Bitmap(size, size))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float pad = size * 0.06f;
                RectangleF rect = new RectangleF(pad, pad, size - pad * 2f, size - pad * 2f);
                float radius = size * 0.26f;

                using (GraphicsPath bgPath = CreateRoundedRectPath(rect, radius))
                using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                    rect,
                    active ? ActiveTopColor : InactiveTopColor,
                    active ? ActiveBottomColor : InactiveBottomColor,
                    90f))
                {
                    g.FillPath(bgBrush, bgPath);

                    using (Pen borderPen = new Pen(Color.FromArgb(45, 255, 255, 255), Math.Max(1f, size * 0.04f)))
                    {
                        g.DrawPath(borderPen, bgPath);
                    }
                }

                // 绘制简洁清晰的白色闪电快录符号
                PointF[] bolt = new PointF[]
                {
                    new PointF(size * 0.56f, size * 0.18f),
                    new PointF(size * 0.28f, size * 0.54f),
                    new PointF(size * 0.49f, size * 0.54f),
                    new PointF(size * 0.42f, size * 0.83f),
                    new PointF(size * 0.72f, size * 0.45f),
                    new PointF(size * 0.51f, size * 0.45f)
                };

                using (SolidBrush boltBrush = new SolidBrush(Color.White))
                {
                    g.FillPolygon(boltBrush, bolt);
                }

                // 开启态右下角增加亮白小圆点进一步强化状态辨识
                if (active)
                {
                    float dotSize = size * 0.19f;
                    float dotX = size - dotSize - size * 0.12f;
                    float dotY = size - dotSize - size * 0.12f;
                    using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(240, 253, 244)))
                    {
                        g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon rawIcon = Icon.FromHandle(hIcon))
                    {
                        return (Icon)rawIcon.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        public static GraphicsPath CreateRoundedRectPath(RectangleF bounds, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            if (d <= 0.1f)
            {
                path.AddRectangle(bounds);
                path.CloseFigure();
                return path;
            }

            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
