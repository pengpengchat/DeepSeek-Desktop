using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>
    /// 运行时调色板 —— 与 design/tokens.css 的浅色 / 深色两套 token 一一对应。
    /// </summary>
    public sealed class Palette
    {
        public bool IsDark;
        public Color ChromeBg;        // 顶栏 / 标签栏 / 状态栏  --bg-sidebar
        public Color ChromeBorder;    // --border-subtle
        public Color Canvas;          // --bg-canvas
        public Color Surface;         // --bg-surface
        public Color SurfaceBorder;   // --border-subtle
        public Color Hover;           // --bg-hover
        public Color Active;          // --bg-active
        public Color Chip;            // --bg-chip
        public Color TextPrimary;
        public Color TextSecondary;
        public Color TextTertiary;
        public Color Brand;
        public Color BrandHover;
        public Color BrandSoft;
        public Color BrandSoftText;
        public Color LogoInk;         // 官方鲸鱼墨色（浅色原版 #576BB2 / 深色提亮 #8496F0）
        public Color Danger;
        public Color DangerHover;
        public Color Shadow;          // 阴影基色（alpha 由调用方控制）
        public Color[] TintBg;        // 会话类型图标底色（brand / peach / mint / butter / lilac）
        public Color[] TintInk;
    }

    /// <summary>
    /// 主题管理：默认浅色（暖米色亲和风），可在标题栏切换深色；
    /// 切换时通过 Changed 事件通知各控件重绘并同步 WebView 配色。
    /// </summary>
    public static class UiTheme
    {
        public static Palette P { get; private set; }
        public static bool IsDark { get { return P.IsDark; } }
        public static event EventHandler Changed;

        static UiTheme()
        {
            P = Build(false);
        }

        public static void SetDark(bool dark)
        {
            if (P.IsDark == dark) return;
            P = Build(dark);
            var handler = Changed;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        public static void Toggle()
        {
            SetDark(!P.IsDark);
        }

        private static Color Hex(int rgb)
        {
            return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }

        public static Palette Build(bool dark)
        {
            var p = new Palette();
            p.IsDark = dark;
            if (!dark)
            {
                // ---------- Light（对应 design/tokens.css [data-theme="light"]）----------
                p.ChromeBg = Hex(0xF3EFE7);
                p.ChromeBorder = Hex(0xE8E3D8);
                p.Canvas = Hex(0xFAF8F3);
                p.Surface = Hex(0xFFFFFF);
                p.SurfaceBorder = Hex(0xE8E3D8);
                p.Hover = Hex(0xE9E4D9);
                p.Active = Hex(0xFFFFFF);
                p.Chip = Hex(0xF6F2EA);
                p.TextPrimary = Hex(0x2A2927);
                p.TextSecondary = Hex(0x6B6760);
                p.TextTertiary = Hex(0x7E786E);
                p.Brand = Hex(0x4D6BFE);
                p.BrandHover = Hex(0x3D5AF0);
                p.BrandSoft = Hex(0xEBEFFF);
                p.BrandSoftText = Hex(0x3F5AE0);
                p.LogoInk = Hex(0x576BB2);
                p.Danger = Hex(0xE35D5D);
                p.DangerHover = Hex(0xCF4B4B);
                p.Shadow = Hex(0x2A2927);
                p.TintBg = new[] { Hex(0xEBEFFF), Hex(0xFFEFE4), Hex(0xE4F6EF), Hex(0xFFF5D8), Hex(0xF0EBFF) };
                p.TintInk = new[] { Hex(0x3F5AE0), Hex(0xB85A1C), Hex(0x1C8160), Hex(0x8F6400), Hex(0x6446BE) };
            }
            else
            {
                // ---------- Dark（对应 design/tokens.css [data-theme="dark"]）----------
                p.ChromeBg = Hex(0x1B1D22);
                p.ChromeBorder = Hex(0x2D3037);
                p.Canvas = Hex(0x17181C);
                p.Surface = Hex(0x212329);
                p.SurfaceBorder = Hex(0x2D3037);
                p.Hover = Hex(0x2B2E35);
                p.Active = Hex(0x2F323A);
                p.Chip = Hex(0x2A2D34);
                p.TextPrimary = Hex(0xF1EFEA);
                p.TextSecondary = Hex(0xA9A69E);
                p.TextTertiary = Hex(0x908D85);
                p.Brand = Hex(0x6D86FF);
                p.BrandHover = Hex(0x8299FF);
                p.BrandSoft = Hex(0x232B4D);
                p.BrandSoftText = Hex(0xA3B4FF);
                p.LogoInk = Hex(0x8496F0);
                p.Danger = Hex(0xF07878);
                p.DangerHover = Hex(0xFF8E8E);
                p.Shadow = Hex(0x000000);
                p.TintBg = new[] { Hex(0x232B4D), Hex(0x34271F), Hex(0x1E3029), Hex(0x302B1B), Hex(0x2B2542) };
                p.TintInk = new[] { Hex(0xA3B4FF), Hex(0xFFBE99), Hex(0x82DEBB), Hex(0xF2CC72), Hex(0xBFAEFF) };
            }
            return p;
        }
    }

    /// <summary>
    /// 图标字形（矢量绘制，避免字体符号在 Windows 上发虚或错位）。
    /// </summary>
    public enum ChromeGlyph
    {
        None,
        Minimize,
        Maximize,
        Restore,
        Close,
        Sun,
        Moon,
        Plus,
        Chat,
        Settings
    }

    /// <summary>
    /// GDI+ 绘制助手：圆角矩形、柔和投影、官方徽标着色、线性图标字形。
    /// </summary>
    public static class Gfx
    {
        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float rad = Math.Min(radius, Math.Min(r.Width, r.Height) / 2f);
            if (rad <= 0.05f)
            {
                path.AddRectangle(r);
                return path;
            }
            float d = rad * 2f;
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, Color color, RectangleF r, float radius)
        {
            using (var path = RoundRect(r, radius))
            using (var brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void StrokeRound(Graphics g, Color color, RectangleF r, float radius, float width)
        {
            using (var path = RoundRect(r, radius))
            using (var pen = new Pen(color, width) { Alignment = PenAlignment.Center })
            {
                g.DrawPath(pen, path);
            }
        }

        /// <summary>
        /// 逐层外扩的柔和投影（暖色低对比，符合设计规范「禁止纯黑硬投影」）。
        /// </summary>
        public static void Shadow(Graphics g, RectangleF r, float radius, Color tint, int spread, int alpha)
        {
            for (int e = spread; e >= 1; e--)
            {
                float k = (float)e / spread;
                int a = (int)(alpha * (1f - k) * (1f - k));
                if (a <= 0) continue;
                var rr = new RectangleF(r.X - e, r.Y - e + 1f, r.Width + e * 2f, r.Height + e * 2f);
                FillRound(g, Color.FromArgb(a, tint), rr, radius + e);
            }
        }

        /// <summary>
        /// 绘制 DeepSeek 官方原版鲸鱼徽标（assets/deepseek-logo.png），并按墨色着色。
        /// 源墨色为 #576BB2（87,107,178），用颜色矩阵等比映射到目标 tint，alpha 抗锯齿保持不变。
        /// </summary>
        public static void Logo(Graphics g, RectangleF box, Color tint)
        {
            var img = DeepSeekIcon.GetLogoImage();
            if (img == null) return;

            var oldInterp = g.InterpolationMode;
            var oldOffset = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            try
            {
                var cm = new ColorMatrix(new[]
                {
                    new[] { tint.R / 87f, 0f, 0f, 0f, 0f },
                    new[] { 0f, tint.G / 107f, 0f, 0f, 0f },
                    new[] { 0f, 0f, tint.B / 178f, 0f, 0f },
                    new[] { 0f, 0f, 0f, 1f, 0f },
                    new[] { 0f, 0f, 0f, 0f, 1f }
                });
                using (var attr = new ImageAttributes())
                {
                    attr.SetColorMatrix(cm);
                    var dest = new Rectangle((int)Math.Round(box.X), (int)Math.Round(box.Y), (int)Math.Round(box.Width), (int)Math.Round(box.Height));
                    g.DrawImage(img, dest, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, attr);
                }
            }
            catch { }
            finally
            {
                g.InterpolationMode = oldInterp;
                g.PixelOffsetMode = oldOffset;
            }
        }

        /// <summary>
        /// 绘制线性图标字形。box 为字形居中所在的区域，backdrop 用于 Restore 图标的"挖空"底色。
        /// </summary>
        public static void Glyph(Graphics g, ChromeGlyph kind, RectangleF box, Color ink, Color backdrop)
        {
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;
            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                switch (kind)
                {
                    case ChromeGlyph.Minimize:
                        {
                            using (var pen = new Pen(ink, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                g.DrawLine(pen, cx - 5.5f, cy, cx + 5.5f, cy);
                            break;
                        }
                    case ChromeGlyph.Maximize:
                        {
                            StrokeRound(g, ink, new RectangleF(cx - 5f, cy - 5f, 10f, 10f), 2.4f, 1.35f);
                            break;
                        }
                    case ChromeGlyph.Restore:
                        {
                            StrokeRound(g, ink, new RectangleF(cx - 6f, cy - 4.5f, 8.5f, 8.5f), 2.2f, 1.35f);
                            FillRound(g, backdrop, new RectangleF(cx - 3.2f, cy - 6f, 9.2f, 9f), 2.4f);
                            StrokeRound(g, ink, new RectangleF(cx - 3.2f, cy - 6f, 9.2f, 9f), 2.4f, 1.35f);
                            break;
                        }
                    case ChromeGlyph.Close:
                        {
                            using (var pen = new Pen(ink, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            {
                                g.DrawLine(pen, cx - 4.6f, cy - 4.6f, cx + 4.6f, cy + 4.6f);
                                g.DrawLine(pen, cx + 4.6f, cy - 4.6f, cx - 4.6f, cy + 4.6f);
                            }
                            break;
                        }
                    case ChromeGlyph.Sun:
                        {
                            using (var pen = new Pen(ink, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            {
                                g.DrawEllipse(pen, cx - 3.1f, cy - 3.1f, 6.2f, 6.2f);
                                for (int i = 0; i < 8; i++)
                                {
                                    double a = Math.PI / 4.0 * i;
                                    float x1 = cx + (float)Math.Cos(a) * 5.3f;
                                    float y1 = cy + (float)Math.Sin(a) * 5.3f;
                                    float x2 = cx + (float)Math.Cos(a) * 6.9f;
                                    float y2 = cy + (float)Math.Sin(a) * 6.9f;
                                    g.DrawLine(pen, x1, y1, x2, y2);
                                }
                            }
                            break;
                        }
                    case ChromeGlyph.Moon:
                        {
                            using (var path = new GraphicsPath())
                            {
                                path.FillMode = FillMode.Alternate;
                                path.AddEllipse(cx - 5.7f, cy - 5.7f, 11.4f, 11.4f);
                                path.AddEllipse(cx - 2.4f, cy - 7.4f, 10.6f, 10.6f);
                                using (var brush = new SolidBrush(ink))
                                    g.FillPath(brush, path);
                            }
                            break;
                        }
                    case ChromeGlyph.Plus:
                        {
                            using (var pen = new Pen(ink, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            {
                                g.DrawLine(pen, cx - 5.2f, cy, cx + 5.2f, cy);
                                g.DrawLine(pen, cx, cy - 5.2f, cx, cy + 5.2f);
                            }
                            break;
                        }
                    case ChromeGlyph.Chat:
                        {
                            FillRound(g, ink, new RectangleF(cx - 5.5f, cy - 4.9f, 11f, 8.6f), 3f);
                            using (var path = new GraphicsPath())
                            {
                                path.AddPolygon(new[]
                                {
                                    new PointF(cx - 3.8f, cy + 2.4f),
                                    new PointF(cx - 4.8f, cy + 6.1f),
                                    new PointF(cx - 0.6f, cy + 3.4f)
                                });
                                using (var brush = new SolidBrush(ink))
                                    g.FillPath(brush, path);
                            }
                            break;
                        }
                    case ChromeGlyph.Settings:
                        {
                            // 齿轮：外圈 8 齿 + 中心镂空，1.3px 线性描边
                            using (var pen = new Pen(ink, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            {
                                for (int i = 0; i < 8; i++)
                                {
                                    double a = Math.PI / 4.0 * i;
                                    float x1 = cx + (float)Math.Cos(a) * 5.4f;
                                    float y1 = cy + (float)Math.Sin(a) * 5.4f;
                                    float x2 = cx + (float)Math.Cos(a) * 7.1f;
                                    float y2 = cy + (float)Math.Sin(a) * 7.1f;
                                    g.DrawLine(pen, x1, y1, x2, y2);
                                }
                                g.DrawEllipse(pen, cx - 4.6f, cy - 4.6f, 9.2f, 9.2f);
                                g.DrawEllipse(pen, cx - 1.9f, cy - 1.9f, 3.8f, 3.8f);
                            }
                            break;
                        }
                }
            }
            finally
            {
                g.SmoothingMode = oldMode;
            }
        }
    }

    /// <summary>
    /// 字体表（与设计规范字号一一对应，px → pt 换算：pt = px × 0.75）。
    /// </summary>
    public static class UiFonts
    {
        private static readonly string Family = ResolveFamily();

        private static string ResolveFamily()
        {
            string[] candidates = { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" };
            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    using (var probe = new FontFamily(candidates[i]))
                    {
                        return candidates[i];
                    }
                }
                catch { }
            }
            return "Segoe UI";
        }

        public static readonly Font Brand = new Font(Family, 11.25f, FontStyle.Bold, GraphicsUnit.Point);      // ≈15px 字标
        public static readonly Font Chip = new Font(Family, 8f, FontStyle.Regular, GraphicsUnit.Point);          // ≈10.7px 版本胶囊
        public static readonly Font Tab = new Font(Family, 9.75f, FontStyle.Regular, GraphicsUnit.Point);        // ≈13px 标签
        public static readonly Font TabBold = new Font(Family, 9.75f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Status = new Font(Family, 8.25f, FontStyle.Regular, GraphicsUnit.Point);     // ≈11px 状态栏
        public static readonly Font Caption = new Font(Family, 11.25f, FontStyle.Bold, GraphicsUnit.Point);      // ≈15px 主文案
        public static readonly Font Body = new Font(Family, 9.75f, FontStyle.Regular, GraphicsUnit.Point);       // ≈13px 正文
        public static readonly Font Small = new Font(Family, 8.5f, FontStyle.Regular, GraphicsUnit.Point);       // ≈11.3px 辅助
        public static readonly Font SmallBold = new Font(Family, 8.5f, FontStyle.Bold, GraphicsUnit.Point);       // ≈11.3px 键帽 / 版本胶囊
        public static readonly Font Pill = new Font(Family, 9f, FontStyle.Bold, GraphicsUnit.Point);             // ≈12px 胶囊按钮
        public static readonly Font Menu = new Font(Family, 9.5f, FontStyle.Regular, GraphicsUnit.Point);        // ≈12.7px 菜单
    }

    /// <summary>
    /// 右键菜单 / 托盘菜单主题化：暖色表面、圆角高亮、Win11 圆角窗口。
    /// </summary>
    public static class MenuStyler
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        public static void Apply(ContextMenuStrip menu)
        {
            var p = UiTheme.P;
            menu.BackColor = p.Surface;
            menu.ForeColor = p.TextPrimary;
            menu.Font = UiFonts.Menu;
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = false;
            menu.Padding = new Padding(0, 4, 0, 4);
            menu.RenderMode = ToolStripRenderMode.Professional;
            menu.Renderer = new ThemeMenuRenderer();
            menu.HandleCreated -= Menu_HandleCreated;
            menu.HandleCreated += Menu_HandleCreated;
        }

        private static void Menu_HandleCreated(object sender, EventArgs e)
        {
            try
            {
                var ctrl = sender as Control;
                if (ctrl == null) return;
                int pref = DWMWCP_ROUND;
                DwmSetWindowAttribute(ctrl.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch { }
        }

        public static ToolStripMenuItem Item(string text, EventHandler onClick)
        {
            var item = new ToolStripMenuItem(text);
            item.ForeColor = UiTheme.P.TextPrimary;
            item.Padding = new Padding(4, 3, 4, 3);
            if (onClick != null) item.Click += onClick;
            return item;
        }
    }

    public sealed class ThemeColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return UiTheme.P.Surface; } }
        public override Color MenuBorder { get { return UiTheme.P.ChromeBorder; } }
        public override Color MenuItemBorder { get { return UiTheme.P.Surface; } }
        public override Color MenuItemSelected { get { return UiTheme.P.Hover; } }
        public override Color ImageMarginGradientBegin { get { return UiTheme.P.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return UiTheme.P.Surface; } }
        public override Color ImageMarginGradientEnd { get { return UiTheme.P.Surface; } }
        public override Color SeparatorDark { get { return UiTheme.P.ChromeBorder; } }
        public override Color SeparatorLight { get { return UiTheme.P.ChromeBorder; } }
    }

    public sealed class ThemeMenuRenderer : ToolStripProfessionalRenderer
    {
        public ThemeMenuRenderer() : base(new ThemeColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(UiTheme.P.Surface);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var g = e.Graphics;
            using (var pen = new Pen(UiTheme.P.ChromeBorder))
            {
                g.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var g = e.Graphics;
            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                var r = new RectangleF(3f, 1f, e.Item.Width - 6f, e.Item.Height - 2f);
                Color bg = (e.Item.Selected && e.Item.Enabled) ? UiTheme.P.Hover : UiTheme.P.Surface;
                Gfx.FillRound(g, bg, r, 8f);
            }
            finally
            {
                g.SmoothingMode = oldMode;
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var g = e.Graphics;
            using (var pen = new Pen(UiTheme.P.ChromeBorder))
            {
                g.DrawLine(pen, 12, e.Item.Height / 2, e.Item.Width - 12, e.Item.Height / 2);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.Enabled) e.TextColor = e.Item.ForeColor;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = UiTheme.P.TextSecondary;
            base.OnRenderArrow(e);
        }
    }
}
