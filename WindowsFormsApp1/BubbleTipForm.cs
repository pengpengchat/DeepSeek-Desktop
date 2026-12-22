using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>
    /// 悬浮气泡的自绘悬停提示卡片。
    /// 替代系统原生 ToolTip：原生气球提示在异形顶层窗口上会触发 MouseLeave/MouseEnter 循环，
    /// 表现为鼠标悬停时提示反复出现又消失（闪烁）；本窗口不抢焦点、鼠标穿透（WS_EX_TRANSPARENT），
    /// 显示后不会干扰气泡的悬停状态，也永远不会拦截点击。
    /// 视觉对应设计规范 4.7 悬浮气泡：暖色表面、圆角 14px、键帽 + 说明列表，深浅主题自动跟随。
    /// </summary>
    public class BubbleTipForm : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int CS_DROPSHADOW = 0x00020000;

        private const int TIP_W = 276;
        private const int TIP_H = 178;
        private const int RADIUS = 14;
        private const int PAD_X = 16;
        private const int CHIP_COL_W = 88;
        private const int CHIP_H = 22;
        private const int ROWS_Y = 52;
        private const int ROW_H = 29;

        private static readonly string[][] Rows =
        {
            new[] { "Alt + Space", "呼出 / 隐藏窗口" },
            new[] { "左键单击", "切换窗口" },
            new[] { "右键单击", "打开菜单" },
            new[] { "按住拖动", "移动气泡" }
        };

        public BubbleTipForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;   // 悬浮气泡本身是置顶的，提示卡片也必须置顶，否则会被主窗口遮住
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(TIP_W, TIP_H);
            BackColor = UiTheme.P.Surface;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateRegion();
            UiTheme.Changed += OnThemeChanged;
        }

        /// <summary>显示时不激活窗口（配合 WS_EX_NOACTIVATE，避免气泡因失活而收回 / 闪烁）。</summary>
        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE;
                cp.ClassStyle |= CS_DROPSHADOW;
                return cp;
            }
        }

        private void UpdateRegion()
        {
            using (GraphicsPath path = Gfx.RoundRect(new RectangleF(0f, 0f, Width, Height), RADIUS))
            {
                this.Region = new Region(path);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // 句柄创建后再套一次圆角裁剪，保证 Region 在窗口上生效（无边框窗在部分系统上会重置区域）
            UpdateRegion();
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            BackColor = UiTheme.P.Surface;
            Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            UiTheme.Changed -= OnThemeChanged;
            base.OnFormClosed(e);
        }

        /// <summary>
        /// 在气泡旁边显示提示：优先正上方；上方放不下时依次改为下方 / 左侧 / 右侧，
        /// 最后夹在屏幕工作区内，保证提示始终完整可见。
        /// </summary>
        public void ShowNear(Rectangle bubble, Rectangle workArea)
        {
            const int gap = 12;
            const int margin = 6;

            int x = bubble.Left + (bubble.Width - Width) / 2;
            int y = bubble.Top - Height - gap;

            if (y < workArea.Top + margin)
            {
                int below = bubble.Bottom + gap;
                if (below + Height <= workArea.Bottom - margin)
                {
                    y = below;
                }
                else
                {
                    x = bubble.Left - Width - gap;
                    if (x < workArea.Left + margin)
                    {
                        x = bubble.Right + gap;
                    }
                    y = bubble.Top + (bubble.Height - Height) / 2;
                }
            }

            x = Math.Max(workArea.Left + margin, Math.Min(x, workArea.Right - Width - margin));
            y = Math.Max(workArea.Top + margin, Math.Min(y, workArea.Bottom - Height - margin));
            Location = new Point(x, y);
            BackColor = UiTheme.P.Surface;

            if (!Visible) Show();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Palette p = UiTheme.P;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(p.Surface);

            // ---- 外描边 ----
            var border = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Gfx.StrokeRound(g, p.SurfaceBorder, border, RADIUS - 0.5f, 1f);

            // ---- 头部：官方徽标 + 标题 + 版本胶囊 ----
            Gfx.Logo(g, new RectangleF(PAD_X, 14f, 20f, 20f), p.LogoInk);

            TextRenderer.DrawText(g, "DeepSeek 桌面版", UiFonts.TabBold,
                new Rectangle(PAD_X + 27, 13, 172, 22), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            string ver = AppVersion.Display;
            Size verSize = TextRenderer.MeasureText(g, ver, UiFonts.SmallBold, new Size(100, 24), TextFormatFlags.NoPadding);
            int pillW = verSize.Width + 14;
            int pillH = 18;
            int pillX = Width - PAD_X - pillW;
            int pillY = 15;
            Gfx.FillRound(g, p.Chip, new RectangleF(pillX, pillY, pillW, pillH), 9f);
            Gfx.StrokeRound(g, p.SurfaceBorder, new RectangleF(pillX, pillY, pillW, pillH), 9f, 1f);
            TextRenderer.DrawText(g, ver, UiFonts.SmallBold,
                new Rectangle(pillX, pillY, pillW, pillH), p.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            // ---- 分隔线（1px 实心矩形，保持像素锐利） ----
            using (var line = new SolidBrush(p.SurfaceBorder))
            {
                g.FillRectangle(line, PAD_X, 43, Width - PAD_X * 2, 1);
            }

            // ---- 快捷键说明行：键帽 + 文案 ----
            for (int i = 0; i < Rows.Length; i++)
            {
                int rowY = ROWS_Y + i * ROW_H;
                string chipText = Rows[i][0];
                string label = Rows[i][1];

                Size chipSize = TextRenderer.MeasureText(g, chipText, UiFonts.SmallBold, new Size(220, 30), TextFormatFlags.NoPadding);
                int chipW = Math.Min(CHIP_COL_W, Math.Max(44, chipSize.Width + 16));
                float chipX = PAD_X + (CHIP_COL_W - chipW) / 2f;
                float chipY = rowY + (ROW_H - CHIP_H) / 2f;

                var chipRectF = new RectangleF(chipX, chipY, chipW, CHIP_H);
                Gfx.FillRound(g, p.Chip, chipRectF, 7f);
                Gfx.StrokeRound(g, p.SurfaceBorder, chipRectF, 7f, 1f);

                var chipRect = new Rectangle((int)Math.Round(chipX), (int)Math.Round(chipY), chipW, CHIP_H);
                TextRenderer.DrawText(g, chipText, UiFonts.SmallBold, chipRect, p.TextSecondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                int labelX = PAD_X + CHIP_COL_W + 8;
                TextRenderer.DrawText(g, label, UiFonts.Menu,
                    new Rectangle(labelX, rowY, Width - labelX - PAD_X, ROW_H), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
