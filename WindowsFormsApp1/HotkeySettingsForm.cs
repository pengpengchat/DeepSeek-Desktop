using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>
    /// 快捷键设置窗口：逐项录制新组合键，实时进行冲突检测（本应用重复 / 系统保留 /
    /// 其它程序全局占用 / 网页输入干扰），并保存到注册表立即生效。
    /// </summary>
    public sealed class HotkeySettingsForm : Form
    {
        private readonly TopBarForm topBar;
        private readonly Dictionary<HotkeyAction, Keys> draft = new Dictionary<HotkeyAction, Keys>();
        private readonly Dictionary<HotkeyAction, KeyCapButton> buttons = new Dictionary<HotkeyAction, KeyCapButton>();
        private readonly Dictionary<HotkeyAction, HotkeyRow> rows = new Dictionary<HotkeyAction, HotkeyRow>();

        private HotkeyAction? capturing = null;
        private BufferedPanel banner;
        private Label bannerText;
        private ChromeButton btnReset;
        private ChromeButton btnCancel;
        private ChromeButton btnSave;
        private BodyPanel body;
        private ToolTip tip;

        private const int ROW_H = 48;
        private const int ROW_GAP = 6;
        private const int MARGIN = 22;
        private const int HEADER_H = 82;
        private const int BANNER_H = 58;
        private const int FOOTER_H = 68;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        public HotkeySettingsForm(TopBarForm topBar)
        {
            this.topBar = topBar;
            foreach (var def in HotkeyManager.Definitions)
                draft[def.Id] = HotkeyManager.Get(def.Id);

            BuildUi();
            ApplyTheme();
            RefreshBanner("点击右侧键帽后按下新组合键；Esc 取消录制，Delete 恢复该项默认。", BannerKind.Info);
        }

        private void BuildUi()
        {
            var p = UiTheme.P;
            Text = "快捷键设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            BackColor = p.Canvas;
            Font = UiFonts.Body;
            ClientSize = new Size(640, 660);

            tip = new ToolTip { ShowAlways = true, InitialDelay = 350, AutoPopDelay = 3500 };

            // 顶部说明
            var header = new BufferedPanel { Dock = DockStyle.Top, Height = HEADER_H, BackColor = p.ChromeBg };
            header.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Gfx.Logo(g, new RectangleF(MARGIN, 20, 30, 30), p.LogoInk);
                TextRenderer.DrawText(g, "快捷键设置", UiFonts.Caption,
                    new Rectangle(MARGIN + 40, 14, 260, 28), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, "支持人工修改与冲突提醒 · 全局快捷键立即生效", UiFonts.Small,
                    new Rectangle(MARGIN + 40, 44, 480, 22), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (var pen = new Pen(p.ChromeBorder))
                    g.DrawLine(pen, 0, HEADER_H - 1, header.Width, HEADER_H - 1);
            };

            // 底部操作栏
            var footer = new BufferedPanel { Dock = DockStyle.Bottom, Height = FOOTER_H, BackColor = p.ChromeBg };
            footer.Paint += (s, e) =>
            {
                using (var pen = new Pen(p.ChromeBorder))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            btnSave = new ChromeButton { Caption = "保存并应用", Primary = true, Size = new Size(124, 36), BackColor = p.ChromeBg };
            btnCancel = new ChromeButton { Caption = "取消", Size = new Size(78, 36), BackColor = p.ChromeBg };
            btnReset = new ChromeButton { Caption = "恢复默认", Size = new Size(96, 36), BackColor = p.ChromeBg };
            btnSave.Click += (s, e) => SaveAndClose();
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            btnReset.Click += (s, e) => ResetAll();
            tip.SetToolTip(btnReset, "把所有快捷键恢复为出厂默认组合");

            footer.Controls.Add(btnSave);
            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnReset);

            // 冲突提示条
            banner = new BufferedPanel { Dock = DockStyle.Bottom, Height = BANNER_H, BackColor = p.Canvas, Padding = new Padding(MARGIN, 8, MARGIN, 8) };
            banner.Paint += Banner_Paint;
            bannerText = new Label
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Font = UiFonts.Small,
                ForeColor = p.TextSecondary,
                AutoEllipsis = false
            };
            banner.Controls.Add(bannerText);

            // 可滚动列表
            body = new BodyPanel { Dock = DockStyle.Fill, BackColor = p.Canvas, AutoScroll = true };
            int y = MARGIN;
            foreach (var def in HotkeyManager.Definitions)
            {
                var row = new HotkeyRow(def, draft[def.Id]);
                row.Location = new Point(MARGIN, y);
                row.Width = ClientSize.Width - MARGIN * 2 - 18; // 留出滚动条
                rows[def.Id] = row;
                buttons[def.Id] = row.KeyButton;
                body.Controls.Add(row);
                y += ROW_H + ROW_GAP;
            }
            body.Controls.Add(new BufferedPanel { Height = 8, Width = 1, Location = new Point(0, y), TabStop = false });

            Controls.Add(body);
            Controls.Add(banner);
            Controls.Add(footer);
            Controls.Add(header);

            foreach (var def in HotkeyManager.Definitions)
                buttons[def.Id].Click += (s, e) => BeginCapture(def.Id);

            UiTheme.Changed += OnThemeChanged;
            HandleCreated += (s, e) => ApplyTheme();
            Shown += (s, e) => { LayoutFooter(); Focus(); };
            Resize += (s, e) => { LayoutFooter(); foreach (var def in HotkeyManager.Definitions) rows[def.Id].Width = ClientSize.Width - MARGIN * 2 - 18; };
            FormClosing += (s, e) => UiTheme.Changed -= OnThemeChanged;
        }

        private void LayoutFooter()
        {
            int right = ClientSize.Width - MARGIN;
            btnSave.Location = new Point(right - btnSave.Width, (FOOTER_H - btnSave.Height) / 2);
            btnCancel.Location = new Point(btnSave.Left - btnCancel.Width - 8, btnSave.Top);
            btnReset.Location = new Point(MARGIN, btnSave.Top);
        }

        private void ApplyTheme()
        {
            if (IsHandleCreated)
            {
                try
                {
                    int dark = UiTheme.IsDark ? 1 : 0;
                    DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                }
                catch { }
            }
            var p = UiTheme.P;
            BackColor = p.Canvas;
            bannerText.ForeColor = p.TextSecondary;
            banner.Invalidate();
            btnSave.BackColor = p.ChromeBg;
            btnCancel.BackColor = p.ChromeBg;
            btnReset.BackColor = p.ChromeBg;
            foreach (var row in rows.Values)
            {
                row.ApplyTheme();
                row.Invalidate();
            }
            Invalidate();
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action(ApplyTheme)); return; }
            ApplyTheme();
        }

        private enum BannerKind { Info, Warning, Error }
        private BannerKind bannerKind = BannerKind.Info;

        private void RefreshBanner(string message, BannerKind kind)
        {
            bannerKind = kind;
            bannerText.Text = message;
            banner.Invalidate();
        }

        private void Banner_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.P;
            Color bg, border, ink;
            if (bannerKind == BannerKind.Error)
            {
                bg = Color.FromArgb(28, p.Danger);
                border = Color.FromArgb(110, p.Danger);
                ink = p.Danger;
            }
            else if (bannerKind == BannerKind.Warning)
            {
                bg = Color.FromArgb(26, p.TintInk[3]);
                border = Color.FromArgb(90, p.TintInk[3]);
                ink = p.TintInk[3];
            }
            else
            {
                bg = p.Chip;
                border = p.ChromeBorder;
                ink = p.TextSecondary;
            }
            var rect = new RectangleF(MARGIN, 6f, banner.Width - MARGIN * 2, BANNER_H - 12f);
            Gfx.FillRound(g, bg, rect, 10f);
            Gfx.StrokeRound(g, border, rect, 10f, 1f);
            bannerText.ForeColor = ink;
        }

        private void BeginCapture(HotkeyAction id)
        {
            if (capturing.HasValue)
            {
                buttons[capturing.Value].Caption = HotkeyManager.Format(draft[capturing.Value]);
                buttons[capturing.Value].Active = false;
                buttons[capturing.Value].Primary = false;
                rows[capturing.Value].Invalidate();
            }
            capturing = id;
            buttons[id].Caption = "请按键…";
            buttons[id].Active = true;
            buttons[id].Primary = true;
            rows[id].Invalidate();
            var def = HotkeyManager.GetDef(id);
            RefreshBanner("正在录制「" + (def != null ? def.Name : id.ToString()) + "」：请按下新组合键，Esc 取消，Delete 恢复默认。", BannerKind.Info);
            Focus();
        }

        private void EndCapture()
        {
            if (!capturing.HasValue) return;
            var id = capturing.Value;
            buttons[id].Caption = HotkeyManager.Format(draft[id]);
            buttons[id].Active = false;
            buttons[id].Primary = false;
            rows[id].Invalidate();
            capturing = null;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (capturing.HasValue)
            {
                var id = capturing.Value;
                if (keyData == Keys.Escape)
                {
                    EndCapture();
                    RefreshBanner("已取消录制。", BannerKind.Info);
                    return true;
                }
                if (keyData == Keys.Delete)
                {
                    var def = HotkeyManager.GetDef(id);
                    draft[id] = def.DefaultKeys;
                    EndCapture();
                    RefreshBanner("「" + def.Name + "」已恢复默认：" + HotkeyManager.Format(def.DefaultKeys), BannerKind.Info);
                    return true;
                }

                var conflicts = HotkeyManager.Validate(id, keyData, draft, ProbeGlobal, OwnGlobalKeys());
                if (conflicts.Any(c => c.Blocking))
                {
                    RefreshBanner("⚠ 冲突：" + conflicts.First(c => c.Blocking).Message, BannerKind.Error);
                    return true;
                }

                draft[id] = keyData;
                EndCapture();
                var warnings = conflicts.Where(c => !c.Blocking).ToList();
                if (warnings.Count > 0)
                {
                    RefreshBanner("⚠ 提醒：" + string.Join(" ", warnings.Select(w => w.Message).ToArray()), BannerKind.Warning);
                }
                else
                {
                    RefreshBanner("已设置「" + HotkeyManager.GetDef(id).Name + "」为 " + HotkeyManager.Format(keyData) + "，点击「保存并应用」生效。", BannerKind.Info);
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool ProbeGlobal(Keys keys)
        {
            return topBar == null || topBar.ProbeGlobalHotkey(keys);
        }

        private ISet<Keys> OwnGlobalKeys()
        {
            var set = new HashSet<Keys>();
            if (topBar != null) set.Add(topBar.CurrentGlobalHotkey);
            return set;
        }

        private void ResetAll()
        {
            if (capturing.HasValue) EndCapture();
            foreach (var def in HotkeyManager.Definitions)
            {
                draft[def.Id] = def.DefaultKeys;
                buttons[def.Id].Caption = HotkeyManager.Format(def.DefaultKeys);
                rows[def.Id].Invalidate();
            }
            RefreshBanner("已恢复全部默认快捷键，点击「保存并应用」生效。", BannerKind.Info);
        }

        private void SaveAndClose()
        {
            if (capturing.HasValue) EndCapture();

            // 全量校验，防止保存后出现重复项
            foreach (var def in HotkeyManager.Definitions)
            {
                var conflicts = HotkeyManager.Validate(def.Id, draft[def.Id], draft, ProbeGlobal, OwnGlobalKeys());
                var blocking = conflicts.FirstOrDefault(c => c.Blocking);
                if (blocking != null)
                {
                    buttons[def.Id].Active = true;
                    rows[def.Id].Invalidate();
                    RefreshBanner("⚠ 「" + def.Name + "」存在冲突：" + blocking.Message, BannerKind.Error);
                    return;
                }
            }

            Keys oldGlobal = HotkeyManager.Get(HotkeyAction.ToggleWindow);
            Keys newGlobal = draft[HotkeyAction.ToggleWindow];
            bool occupied;
            if (topBar != null && !topBar.ApplyGlobalHotkey(newGlobal, out occupied))
            {
                draft[HotkeyAction.ToggleWindow] = oldGlobal;
                buttons[HotkeyAction.ToggleWindow].Caption = HotkeyManager.Format(oldGlobal);
                rows[HotkeyAction.ToggleWindow].Invalidate();
                RefreshBanner("⚠ 全局快捷键 " + HotkeyManager.Format(newGlobal) + " 已被其它程序占用，请更换后重试。", BannerKind.Error);
                return;
            }

            foreach (var def in HotkeyManager.Definitions)
                HotkeyManager.Set(def.Id, draft[def.Id]);
            HotkeyManager.Save();

            int warnings = 0;
            foreach (var def in HotkeyManager.Definitions)
            {
                if (HotkeyManager.Validate(def.Id, draft[def.Id], draft, null, null).Any(c => !c.Blocking))
                    warnings++;
            }
            if (warnings > 0)
            {
                MessageBox.Show(this,
                    "快捷键已保存并生效。\n\n有 " + warnings + " 项与浏览器 / 系统常用组合存在重叠提醒，可随时在「快捷键设置」中调整。",
                    "快捷键已更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        // ========== 自定义行与键帽按钮 ==========
        private sealed class BodyPanel : BufferedPanel
        {
            public BodyPanel()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.OptimizedDoubleBuffer, true);
            }
        }

        private sealed class KeyCapButton : ChromeButton
        {
            public bool Active;
        }

        private sealed class HotkeyRow : BufferedPanel
        {
            private readonly HotkeyDef def;
            public readonly KeyCapButton KeyButton;
            private bool hovered;

            public HotkeyRow(HotkeyDef definition, Keys initial)
            {
                def = definition;
                Height = ROW_H;
                Cursor = Cursors.Default;
                SetStyle(ControlStyles.Selectable, false);
                KeyButton = new KeyCapButton
                {
                    Caption = HotkeyManager.Format(initial),
                    Size = new Size(148, 30),
                    BackColor = UiTheme.P.Surface,
                    Active = false
                };
                Controls.Add(KeyButton);
                MouseEnter += (s, e) => { hovered = true; Invalidate(); };
                MouseLeave += (s, e) => { hovered = false; Invalidate(); };
                Resize += (s, e) => KeyButton.Location = new Point(Width - KeyButton.Width - 14, (Height - KeyButton.Height) / 2);
                KeyButton.Location = new Point(Width - KeyButton.Width - 14, (Height - KeyButton.Height) / 2);
            }

            public void ApplyTheme()
            {
                KeyButton.BackColor = UiTheme.P.Surface;
                KeyButton.Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = UiTheme.P;
                var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                Gfx.FillRound(g, hovered ? p.Hover : p.Surface, rect, 12f);
                Gfx.StrokeRound(g, p.SurfaceBorder, rect, 12f, 1f);

                // 全局快捷键标记
                if (def.IsGlobal)
                {
                    Gfx.FillRound(g, p.BrandSoft, new RectangleF(12f, 14f, 42f, 20f), 7f);
                    TextRenderer.DrawText(g, "全局", UiFonts.Chip, new Rectangle(12, 14, 42, 20), p.BrandSoftText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }

                int textX = def.IsGlobal ? 62 : 14;
                TextRenderer.DrawText(g, def.Name, UiFonts.SmallBold,
                    new Rectangle(textX, 5, Width - textX - 174, 20), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, def.Description, UiFonts.Chip,
                    new Rectangle(textX, 25, Width - textX - 174, 18), p.TextTertiary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                if (KeyButton.Active)
                    Gfx.StrokeRound(g, p.Brand, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 12f, 1.5f);
            }
        }
    }
}
