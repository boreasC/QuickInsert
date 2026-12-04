using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickInsert.UI
{
    /// <summary>
    /// 统一现代清爽 WinForms 视觉主题与基础控件辅助。
    /// </summary>
    internal static class UiTheme
    {
        public static readonly Color PageBack = Color.FromArgb(244, 246, 249);      // #F4F6F9
        public static readonly Color CardBack = Color.White;                        // #FFFFFF
        public static readonly Color CardBorder = Color.FromArgb(226, 232, 240);    // #E2E8F0
        public static readonly Color TextPrimary = Color.FromArgb(15, 23, 42);      // #0F172A
        public static readonly Color TextSecondary = Color.FromArgb(71, 85, 105);   // #475569
        public static readonly Color TextMuted = Color.FromArgb(148, 163, 184);     // #94A3B8

        public static readonly Color AccentBlue = Color.FromArgb(37, 99, 235);      // #2563EB
        public static readonly Color AccentBlueSoft = Color.FromArgb(239, 246, 255);// #EFF6FF
        public static readonly Color AccentGreen = Color.FromArgb(22, 163, 74);     // #16A34A
        public static readonly Color AccentGreenHover = Color.FromArgb(21, 128, 61);// #15803D
        public static readonly Color AccentGreenSoft = Color.FromArgb(220, 252, 231);// #DCFCE7

        public static readonly Color OffButtonBack = Color.FromArgb(51, 65, 85);    // #334155
        public static readonly Color OffButtonHover = Color.FromArgb(30, 41, 59);   // #1E293B

        public static readonly Color SubtleButtonBack = Color.FromArgb(248, 250, 252);
        public static readonly Color SubtleButtonHover = Color.FromArgb(241, 245, 249);

        public static readonly Color DangerText = Color.FromArgb(220, 38, 38);      // #DC2626
        public static readonly Color WarnBack = Color.FromArgb(254, 243, 199);      // #FEF3C7
        public static readonly Color WarnText = Color.FromArgb(146, 64, 14);        // #92400E
        public static readonly Color DisabledBadgeBack = Color.FromArgb(254, 243, 199);
        public static readonly Color DisabledBadgeText = Color.FromArgb(180, 83, 9);

        public static readonly Color FloatBack = Color.FromArgb(24, 24, 27);        // #18181B
        public static readonly Color FloatBorder = Color.FromArgb(63, 63, 70);      // #3F3F46
        public static readonly Color FloatGreenDot = Color.FromArgb(34, 197, 94);   // #22C55E
        public static readonly Color FloatWarnDot = Color.FromArgb(245, 158, 11);   // #F59E0B

        public const string FontFamilyName = "Microsoft YaHei UI";

        public static Font CreateFont(float sizePt, FontStyle style)
        {
            return new Font(FontFamilyName, sizePt, style, GraphicsUnit.Point);
        }

        public static void StyleSecondaryButton(Button btn)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = CardBorder;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.MouseOverBackColor = SubtleButtonHover;
            btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 232, 240);
            btn.BackColor = SubtleButtonBack;
            btn.ForeColor = TextPrimary;
            btn.Cursor = Cursors.Hand;
            btn.UseVisualStyleBackColor = false;
        }

        public static void StylePrimaryButton(Button btn)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 78, 216);
            btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(30, 64, 175);
            btn.BackColor = AccentBlue;
            btn.ForeColor = Color.White;
            btn.Cursor = Cursors.Hand;
            btn.UseVisualStyleBackColor = false;
        }

        public static void StyleFilterTabButton(Button btn, bool active)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.Cursor = Cursors.Hand;
            btn.UseVisualStyleBackColor = false;
            if (active)
            {
                btn.BackColor = AccentBlue;
                btn.ForeColor = Color.White;
                btn.FlatAppearance.BorderColor = AccentBlue;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 78, 216);
            }
            else
            {
                btn.BackColor = SubtleButtonBack;
                btn.ForeColor = TextSecondary;
                btn.FlatAppearance.BorderColor = CardBorder;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.MouseOverBackColor = SubtleButtonHover;
            }
        }
    }

    /// <summary>
    /// 启用双缓冲的 ListView，消除自绘与滚动时的画面闪烁。
    /// </summary>
    internal sealed class DoubleBufferedListView : ListView
    {
        public DoubleBufferedListView()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();
        }
    }

    /// <summary>
    /// 带清爽细边框的卡片面板。
    /// </summary>
    internal sealed class CardPanel : Panel
    {
        public CardPanel()
        {
            DoubleBuffered = true;
            BackColor = UiTheme.CardBack;
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen pen = new Pen(UiTheme.CardBorder, 1f))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }
    }
}
