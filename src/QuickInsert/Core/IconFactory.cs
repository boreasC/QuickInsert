using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;

namespace QuickInsert.Core
{
    /// <summary>
    /// 运行时应用与托盘图标工厂：
    /// 优先使用内嵌自定义头像图标（Assets\app-icon.png），开启快录态在右下角叠加清晰翠绿状态灯，
    /// 关闭态展示清爽原图标；若内嵌资源不可用则自动回退到动态矢量图标。
    /// </summary>
    public static class IconFactory
    {
        private const string EmbeddedIconResourceName = "QuickInsert.Resources.app-icon.png";

        private static readonly Color ActiveTopColor = Color.FromArgb(34, 197, 94);
        private static readonly Color ActiveBottomColor = Color.FromArgb(22, 163, 74);
        private static readonly Color InactiveTopColor = Color.FromArgb(100, 116, 139);
        private static readonly Color InactiveBottomColor = Color.FromArgb(71, 85, 105);

        private static readonly object ImageLock = new object();
        private static byte[] _cachedIconPngBytes;
        private static bool _iconLookupDone;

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
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);

                byte[] pngBytes = LoadEmbeddedIconPngBytes();
                if (pngBytes != null && pngBytes.Length > 0)
                {
                    DrawCustomAppIcon(g, pngBytes, active, size);
                }
                else
                {
                    DrawFallbackVectorIcon(g, active, size);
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

        private static byte[] LoadEmbeddedIconPngBytes()
        {
            lock (ImageLock)
            {
                if (_iconLookupDone)
                {
                    return _cachedIconPngBytes;
                }
                _iconLookupDone = true;

                try
                {
                    Assembly asm = typeof(IconFactory).Assembly;
                    using (Stream stream = asm.GetManifestResourceStream(EmbeddedIconResourceName))
                    {
                        if (stream != null)
                        {
                            using (MemoryStream ms = new MemoryStream())
                            {
                                stream.CopyTo(ms);
                                _cachedIconPngBytes = ms.ToArray();
                            }
                        }
                    }
                }
                catch
                {
                    _cachedIconPngBytes = null;
                }

                return _cachedIconPngBytes;
            }
        }

        private static void DrawCustomAppIcon(Graphics g, byte[] pngBytes, bool active, int size)
        {
            using (MemoryStream ms = new MemoryStream(pngBytes))
            using (Image baseImg = Image.FromStream(ms))
            {
                g.DrawImage(baseImg, new Rectangle(0, 0, size, size));
            }

            // 开启单键快录态：在右下角叠加鲜明翠绿状态指示灯（带白边高对比，16px 托盘同样清晰可辨）
            if (active)
            {
                float dotSize = Math.Max(6f, size * 0.34f);
                float ringPad = Math.Max(1.2f, size * 0.06f);
                float x = size - dotSize - ringPad * 0.5f;
                float y = size - dotSize - ringPad * 0.5f;

                using (SolidBrush ringBrush = new SolidBrush(Color.White))
                using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(16, 185, 129)))
                {
                    g.FillEllipse(ringBrush, x - ringPad, y - ringPad, dotSize + ringPad * 2f, dotSize + ringPad * 2f);
                    g.FillEllipse(dotBrush, x, y, dotSize, dotSize);
                }
            }
        }

        private static void DrawFallbackVectorIcon(Graphics g, bool active, int size)
        {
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
