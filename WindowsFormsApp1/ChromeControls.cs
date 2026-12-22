using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>双缓冲面板：承载自绘的顶栏 / 标签栏 / 状态栏 / 加载卡片，避免闪烁。</summary>
    public class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
        }
    }

    /// <summary>
    /// 标题栏 / 标签栏用的自绘按钮：支持线性图标字形与胶囊文字按钮。
    /// 对应设计规范 4.1 图标按钮 / 窗口控制 / 主操作按钮。
    /// </summary>
    public class ChromeButton : Control
    {
        private bool hovered;
        private bool pressed;

        private ChromeGlyph glyph;
        private string caption;

        public ChromeGlyph Glyph
        {
            get { return glyph; }
            set { if (glyph != value) { glyph = value; Invalidate(); } }
        }

        public string Caption
        {
            get { return caption; }
            set { if (caption != value) { caption = value; Invalidate(); } }
        }

        public int Radius { get; set; }
        public bool Primary { get; set; }
        public bool CloseStyle { get; set; }

        public bool IsPill { get { return !string.IsNullOrEmpty(Caption); } }

        public ChromeButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Size = new Size(32, 32);
            Radius = 10;
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var p = UiTheme.P;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);

            if (IsPill)
            {
                Color bg;
                if (Primary) bg = (hovered || pressed) ? p.BrandHover : p.Brand;
                else bg = (hovered || pressed) ? p.Hover : p.Surface;

                Gfx.FillRound(g, bg, rect, Height / 2f);
                if (!Primary) Gfx.StrokeRound(g, p.SurfaceBorder, rect, Height / 2f, 1f);

                Color fg = Primary ? Color.White : p.TextPrimary;
                TextRenderer.DrawText(g, Caption, UiFonts.Pill, new Rectangle(0, 0, Width, Height), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                return;
            }

            bool hot = hovered && Enabled;
            Color backdrop = BackColor;
            if (hot)
            {
                backdrop = CloseStyle ? (pressed ? p.DangerHover : p.Danger) : p.Hover;
                Gfx.FillRound(g, backdrop, rect, Radius);
            }
            Color ink = (hot && CloseStyle) ? Color.White : (hot ? p.TextPrimary : p.TextSecondary);
            if (Glyph != ChromeGlyph.None)
            {
                Gfx.Glyph(g, Glyph, new RectangleF(0, 0, Width, Height), ink, backdrop);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovered = false;
            pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (pressed)
            {
                pressed = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }
    }

    /// <summary>
    /// 加载 / 错误状态卡片：暖色圆角卡片 + 官方鲸鱼徽标 + 品牌色旋弧 + 动态省略号。
    /// 对应设计规范 4.8 反馈组件与 5.3 状态覆盖清单。
    /// </summary>
    public class LoadingCard : BufferedPanel
    {
        private readonly Timer timer;
        private float angle;
        private int dotCount;
        private int dotTick;

        public string Caption = "正在加载 DeepSeek";
        public string SubCaption = "";
        public bool IsError = false;
        public bool ShowSpinner = true;

        public LoadingCard()
        {
            Size = new Size(372, 276);
            BackColor = UiTheme.P.Canvas;
            timer = new Timer();
            timer.Interval = 40;
            timer.Tick += Timer_Tick;
        }

        public RectangleF CardRect
        {
            get { return new RectangleF(10f, 8f, Width - 20f, Height - 22f); }
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            if (!Visible || IsError || !ShowSpinner) return;
            angle = (angle + 13f) % 360f;
            dotTick++;
            if (dotTick >= 12)
            {
                dotTick = 0;
                dotCount = (dotCount + 1) % 4;
            }
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                angle = 0f;
                dotTick = 0;
                if (!timer.Enabled) timer.Start();
            }
            else
            {
                timer.Stop();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.P;
            var card = CardRect;

            // 柔和投影 + 卡片底
            Gfx.Shadow(g, card, 24f, p.Shadow, 10, 22);
            Gfx.FillRound(g, p.Surface, card, 24f);
            Gfx.StrokeRound(g, p.SurfaceBorder, card, 24f, 1f);

            float cx = Width / 2f;

            // 官方原版鲸鱼徽标
            const float logo = 64f;
            Gfx.Logo(g, new RectangleF(cx - logo / 2f, card.Y + 30f, logo, logo), p.LogoInk);

            // 主文案 + 动态省略号
            string text = Caption;
            if (!IsError && ShowSpinner) text += new string('.', dotCount);
            Font font = UiFonts.Caption;
            Color ink = IsError ? p.Danger : p.TextPrimary;
            int tw = TextRenderer.MeasureText(g, text, font, new Size(1000, 100), TextFormatFlags.NoPadding).Width;
            float spinnerSlot = (!IsError && ShowSpinner) ? 24f : 0f;
            float textX = cx - (tw + spinnerSlot) / 2f;
            float textY = card.Y + 102f;

            if (spinnerSlot > 0f)
            {
                var arcRect = new RectangleF(textX + 1f, textY + 4f, 15f, 15f);
                using (var pen = new Pen(p.Brand, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(pen, arcRect, angle, 280f);
                }
                textX += spinnerSlot;
            }

            TextRenderer.DrawText(g, text, font,
                new Rectangle((int)Math.Round(textX), (int)Math.Round(textY), tw + 12, 24),
                ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            if (!string.IsNullOrEmpty(SubCaption))
            {
                var subRect = new Rectangle((int)card.X + 22, (int)card.Y + 136, (int)card.Width - 44, 56);
                TextRenderer.DrawText(g, SubCaption, UiFonts.Small, subRect,
                    IsError ? p.TextSecondary : p.TextTertiary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
        }
    }
}
