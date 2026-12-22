using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    public partial class Form1 : Form
    {
        // ========== DeepSeek API 配置 ==========
        private const string DEEPSEEK_WEB_URL = "https://chat.deepseek.com/";
        private const string REGISTRY_PATH = @"Software\DeepSeekDesktop";
        private const string APP_NAME = "DeepSeek";

        // ========== 界面尺寸（对应设计规范 3. 布局与空间规划） ==========
        private const int TITLEBAR_HEIGHT = 50;
        private const int TABSTRIP_HEIGHT = 46;
        private const int STATUSBAR_HEIGHT = 30;
        private const int TAB_WIDTH = 178;
        private const int TAB_HEIGHT = 34;
        private const int WIN_BTN_SIZE = 32;

        // ========== 控件 ==========
        private BufferedPanel titleBar;
        private BufferedPanel tabStripPanel;
        private BufferedPanel statusBar;
        private ChromeButton btnMinimize;
        private ChromeButton btnMaximize;
        private ChromeButton btnClose;
        private ChromeButton btnTheme;
        private ChromeButton btnAddTab;
        private LoadingCard loadingCard;
        private ToolTip tip;
        private NotifyIcon trayIcon;

        // ========== 分页栏 ==========
        private List<ChatTab> tabs = new List<ChatTab>();
        private int activeTabIndex = -1;
        private CoreWebView2Environment webEnv;

        // ========== 窗口状态 ==========
        private bool isMaximized = false;
        private Size normalWindowSize;
        private Point normalWindowLocation;
        private bool isLoading = true;
        private bool _webViewReady = false;

        // ========== 顶栏控制的公共状态 ==========
        internal bool IsExplicitlyClosing { get; set; } = false;

        // ========== 自定义标题栏拖动 ==========
        private bool isDragging = false;
        private Point dragStartPoint;

        // ========== DLL 导入 - 窗口圆角 ==========
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;
        private const int DWMWCP_ROUND_SMALL = 4;

        // ========== 标签页数据 ==========
        private class ChatTab
        {
            public string Title = "新标签页";
            public WebView2 WebView;
            public Panel TabButton;
            public bool IsLoading;
            public int Accent;
            public bool Hover;
            public bool CloseHover;
        }

        private ChatTab ActiveTab => (activeTabIndex >= 0 && activeTabIndex < tabs.Count) ? tabs[activeTabIndex] : null;

        // ========== 构造函数 ==========
        public Form1()
        {
            InitializeComponent();
            LoadThemePreference();
            InitializeCustomComponents();
            LoadSettings();
            _ = AddTab(DEEPSEEK_WEB_URL, true);
            ApplyDarkTitleBar();
            ApplyRoundedCorners();
        }

        // ========== 读取主题偏好（0 浅色 / 1 深色） ==========
        private void LoadThemePreference()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(REGISTRY_PATH, false))
                {
                    if (key != null)
                    {
                        int dark = (int)key.GetValue("ThemeDark", 0);
                        UiTheme.SetDark(dark == 1);
                    }
                }
            }
            catch { }
        }

        // ========== 初始化自定义控件 ==========
        private void InitializeCustomComponents()
        {
            var p = UiTheme.P;

            this.Size = new Size(1200, 800);
            this.MinimumSize = new Size(900, 600);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.None;
            this.BackColor = p.Canvas;
            this.ForeColor = p.TextPrimary;
            this.Font = UiFonts.Body;
            this.Icon = DeepSeekIcon.GetIcon();
            this.Text = APP_NAME;

            tip = new ToolTip
            {
                ShowAlways = true,
                AutoPopDelay = 4000,
                InitialDelay = 350,
                ReshowDelay = 150
            };

            // ---- 标题栏 ----
            titleBar = new BufferedPanel
            {
                Height = TITLEBAR_HEIGHT,
                Dock = DockStyle.Top,
                BackColor = p.ChromeBg,
                Cursor = Cursors.Default
            };
            titleBar.Paint += TitleBar_Paint;
            titleBar.MouseDown += TitleBar_MouseDown;
            titleBar.MouseMove += TitleBar_MouseMove;
            titleBar.MouseUp += TitleBar_MouseUp;
            titleBar.DoubleClick += (s, e) => ToggleMaximize();
            titleBar.Resize += (s, e) => LayoutTitleBarButtons();

            // 主题切换按钮（月亮 / 太阳）
            btnTheme = new ChromeButton
            {
                Glyph = ChromeGlyph.Moon,
                Size = new Size(WIN_BTN_SIZE, WIN_BTN_SIZE),
                BackColor = p.ChromeBg
            };
            btnTheme.Click += (s, e) => ToggleTheme();
            tip.SetToolTip(btnTheme, "切换浅色 / 深色外观");

            // 窗口控制按钮
            btnMinimize = new ChromeButton
            {
                Glyph = ChromeGlyph.Minimize,
                Size = new Size(WIN_BTN_SIZE, WIN_BTN_SIZE),
                BackColor = p.ChromeBg
            };
            btnMinimize.Click += (s, e) => this.WindowState = FormWindowState.Minimized;
            tip.SetToolTip(btnMinimize, "最小化");

            btnMaximize = new ChromeButton
            {
                Glyph = ChromeGlyph.Maximize,
                Size = new Size(WIN_BTN_SIZE, WIN_BTN_SIZE),
                BackColor = p.ChromeBg
            };
            btnMaximize.Click += (s, e) => ToggleMaximize();
            tip.SetToolTip(btnMaximize, "最大化 / 还原 (Ctrl+D)");

            btnClose = new ChromeButton
            {
                Glyph = ChromeGlyph.Close,
                Size = new Size(WIN_BTN_SIZE, WIN_BTN_SIZE),
                BackColor = p.ChromeBg,
                CloseStyle = true
            };
            btnClose.Click += (s, e) => this.Hide();
            tip.SetToolTip(btnClose, "隐藏到系统托盘");

            titleBar.Controls.Add(btnTheme);
            titleBar.Controls.Add(btnMinimize);
            titleBar.Controls.Add(btnMaximize);
            titleBar.Controls.Add(btnClose);

            // ---- 标签栏 ----
            tabStripPanel = new BufferedPanel
            {
                Height = TABSTRIP_HEIGHT,
                Dock = DockStyle.Top,
                BackColor = p.ChromeBg
            };
            tabStripPanel.Paint += TabStrip_Paint;
            tabStripPanel.Resize += (s, e) => LayoutTabs();

            btnAddTab = new ChromeButton
            {
                Glyph = ChromeGlyph.Plus,
                Size = new Size(30, 30),
                Radius = 10,
                BackColor = p.ChromeBg
            };
            btnAddTab.Click += (s, e) => { _ = AddTab(DEEPSEEK_WEB_URL, true); };
            tip.SetToolTip(btnAddTab, "新建标签页 (Ctrl+T)");

            tabStripPanel.Controls.Add(btnAddTab);

            // ---- 状态栏 ----
            statusBar = new BufferedPanel
            {
                Height = STATUSBAR_HEIGHT,
                Dock = DockStyle.Bottom,
                BackColor = p.ChromeBg
            };
            statusBar.Paint += StatusBar_Paint;

            // ---- 加载卡片 ----
            loadingCard = new LoadingCard
            {
                Visible = true,
                SubCaption = "正在连接 chat.deepseek.com"
            };

            // ---- 添加到窗体（顺序即停靠顺序：状态栏 → 顶栏 → 标签栏） ----
            this.Controls.Add(tabStripPanel);
            this.Controls.Add(titleBar);
            this.Controls.Add(loadingCard);
            this.Controls.Add(statusBar);

            UiTheme.Changed += OnThemeChanged;
            this.Resize += Form1_Resize;

            LayoutTitleBarButtons();
        }

        // ========== 标题栏按钮布局 ==========
        private void LayoutTitleBarButtons()
        {
            if (titleBar == null || btnClose == null) return;
            int y = (titleBar.Height - WIN_BTN_SIZE) / 2;
            int right = titleBar.Width - 10;
            btnClose.Location = new Point(right - WIN_BTN_SIZE, y);
            btnMaximize.Location = new Point(btnClose.Left - WIN_BTN_SIZE - 4, y);
            btnMinimize.Location = new Point(btnMaximize.Left - WIN_BTN_SIZE - 4, y);
            btnTheme.Location = new Point(btnMinimize.Left - WIN_BTN_SIZE - 14, y);
        }

        // ========== 绘制标题栏：官方徽标 + 字标 + 版本胶囊 ==========
        private void TitleBar_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.P;
            int cy = titleBar.Height / 2;

            // 官方鲸鱼徽标
            const float logo = 28f;
            Gfx.Logo(g, new RectangleF(16f, cy - logo / 2f, logo, logo), p.LogoInk);

            // 字标
            float brandX = 16f + logo + 8f;
            TextRenderer.DrawText(g, "DeepSeek", UiFonts.Brand,
                new Rectangle((int)brandX, 0, 160, titleBar.Height), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            int brandW = TextRenderer.MeasureText(g, "DeepSeek", UiFonts.Brand, new Size(1000, 100), TextFormatFlags.NoPadding).Width;

            // 版本胶囊
            string chip = "Desktop " + AppVersion.Display;
            int chipW = TextRenderer.MeasureText(g, chip, UiFonts.Chip, new Size(1000, 100), TextFormatFlags.NoPadding).Width;
            var chipRect = new RectangleF(brandX + brandW + 12f, cy - 10f, chipW + 16f, 20f);
            Gfx.FillRound(g, p.Chip, chipRect, 10f);
            TextRenderer.DrawText(g, chip, UiFonts.Chip,
                new Rectangle((int)chipRect.X, (int)chipRect.Y, (int)chipRect.Width, (int)chipRect.Height), p.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            // 底部分割线
            using (var pen = new Pen(p.ChromeBorder))
            {
                g.DrawLine(pen, 0, titleBar.Height - 1, titleBar.Width, titleBar.Height - 1);
            }
        }

        // ========== 绘制标签栏底部分割线 ==========
        private void TabStrip_Paint(object sender, PaintEventArgs e)
        {
            using (var pen = new Pen(UiTheme.P.ChromeBorder))
            {
                e.Graphics.DrawLine(pen, 0, tabStripPanel.Height - 1, tabStripPanel.Width, tabStripPanel.Height - 1);
            }
        }

        // ========== 绘制状态栏 ==========
        private void StatusBar_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            var p = UiTheme.P;
            using (var pen = new Pen(p.ChromeBorder))
            {
                g.DrawLine(pen, 0, 0, statusBar.Width, 0);
            }
            TextRenderer.DrawText(g, "就绪 · 按 Ctrl+R 刷新", UiFonts.Status,
                new Rectangle(16, 1, 360, statusBar.Height - 1), p.TextTertiary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "DeepSeek Desktop " + AppVersion.Display, UiFonts.Status,
                new Rectangle(statusBar.Width - 336, 1, 320, statusBar.Height - 1), p.TextTertiary,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        // ========== 初始化 WebView2 ==========
        private async Task InitializeWebViewAsync()
        {
            try
            {
                var wv2Version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrEmpty(wv2Version))
                {
                    ShowWebViewError("未检测到 WebView2 运行时。\n请安装 Microsoft Edge WebView2 Runtime。");
                    return;
                }

                if (webEnv == null)
                {
                    string userDataFolder = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "DeepSeekDesktop",
                        "WebView2Data"
                    );
                    Directory.CreateDirectory(userDataFolder);

                    webEnv = await CoreWebView2Environment.CreateAsync(
                        browserExecutableFolder: null,
                        userDataFolder: userDataFolder
                    );
                }
            }
            catch (Exception ex)
            {
                ShowWebViewError("加载 WebView 失败：" + ex.Message);
            }
        }

        // ========== 新建标签页 ==========
        private async Task AddTab(string url, bool selectTab)
        {
            await InitializeWebViewAsync();
            if (webEnv == null) return;

            var tab = new ChatTab();
            tab.Accent = tabs.Count;

            var web = new WebView2
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.P.Canvas,
                Visible = false
            };
            tab.WebView = web;

            try
            {
                await web.EnsureCoreWebView2Async(webEnv);

                // 让站点配色跟随桌面端主题（浅色 / 深色）
                try
                {
                    web.CoreWebView2.Profile.PreferredColorScheme = UiTheme.IsDark
                        ? CoreWebView2PreferredColorScheme.Dark
                        : CoreWebView2PreferredColorScheme.Light;
                }
                catch { }

                web.CoreWebView2.NavigationStarting += WebView_NavigationStarting;
                web.CoreWebView2.NavigationCompleted += WebView_NavigationCompleted;
                web.CoreWebView2.SourceChanged += WebView_SourceChanged;
                web.CoreWebView2.NewWindowRequested += WebView_NewWindowRequested;

                web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;

                // 注入桌面端皮肤（与设计系统一致的滚动条 / 选区 / 焦点环）
                web.CoreWebView2.DOMContentLoaded += async (s, e) =>
                {
                    await InjectDesktopOptimizations(web);
                };
            }
            catch (Exception ex)
            {
                ShowWebViewError("加载 WebView 失败：" + ex.Message);
                return;
            }

            // 创建标签按钮
            CreateTabButton(tab);

            tabs.Add(tab);
            this.Controls.Add(web);

            if (selectTab)
            {
                activeTabIndex = tabs.Count - 1;
                foreach (var t in tabs)
                {
                    if (t != tab && t.WebView != null)
                    {
                        t.WebView.Visible = false;
                    }
                }
                if (tab.IsLoading)
                {
                    ShowLoading(true);
                }
            }

            LayoutTabs();
            ReorderZOrder();
            UpdateAllTabButtons();
            _webViewReady = true;

            if (!string.IsNullOrEmpty(url))
            {
                web.CoreWebView2.Navigate(url);
            }
        }

        // ========== 创建标签按钮（圆角卡片，自绘） ==========
        private void CreateTabButton(ChatTab tab)
        {
            var tabPanel = new BufferedPanel
            {
                Width = TAB_WIDTH,
                Height = TAB_HEIGHT,
                Location = new Point(8, (TABSTRIP_HEIGHT - TAB_HEIGHT) / 2),
                Cursor = Cursors.Default,
                BackColor = UiTheme.P.ChromeBg,
                Tag = tab
            };
            tabPanel.Paint += TabItem_Paint;
            tabPanel.MouseMove += TabItem_MouseMove;
            tabPanel.MouseLeave += TabItem_MouseLeave;
            tabPanel.MouseClick += TabItem_MouseClick;

            tab.TabButton = tabPanel;
            tabStripPanel.Controls.Add(tabPanel);
        }

        // ========== 绘制单个标签 ==========
        private void TabItem_Paint(object sender, PaintEventArgs e)
        {
            var panel = (Panel)sender;
            var tab = panel.Tag as ChatTab;
            if (tab == null) return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.P;
            bool active = tab == ActiveTab;

            var rect = new RectangleF(0.5f, 1.5f, panel.Width - 1f, panel.Height - 3f);
            if (active)
            {
                Gfx.Shadow(g, rect, 12f, p.Shadow, 4, 12);
                Gfx.FillRound(g, p.Active, rect, 12f);
                Gfx.StrokeRound(g, p.SurfaceBorder, rect, 12f, 1f);
            }
            else if (tab.Hover)
            {
                Gfx.FillRound(g, p.Hover, rect, 12f);
            }

            // 会话类型图标：柔和色圆角块 + 对话气泡
            int tintCount = p.TintBg.Length;
            int tint = ((tab.Accent % tintCount) + tintCount) % tintCount;
            var tile = new RectangleF(10f, (panel.Height - 20f) / 2f, 20f, 20f);
            Gfx.FillRound(g, p.TintBg[tint], tile, 7f);
            Gfx.Glyph(g, ChromeGlyph.Chat, tile, p.TintInk[tint], p.TintBg[tint]);

            // 标题
            var textRect = new Rectangle(36, 0, panel.Width - 36 - 30, panel.Height - 2);
            TextRenderer.DrawText(g, tab.Title, active ? UiFonts.TabBold : UiFonts.Tab, textRect,
                active ? p.TextPrimary : p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // 关闭按钮（激活或悬停时显示）
            if (active || tab.Hover)
            {
                var closeRect = new RectangleF(panel.Width - 29f, (panel.Height - 20f) / 2f, 20f, 20f);
                if (tab.CloseHover)
                {
                    Gfx.FillRound(g, active ? p.Hover : p.Surface, closeRect, 7f);
                }
                Gfx.Glyph(g, ChromeGlyph.Close, closeRect, tab.CloseHover ? p.TextPrimary : p.TextTertiary, p.Surface);
            }
        }

        private void TabItem_MouseMove(object sender, MouseEventArgs e)
        {
            var panel = (Panel)sender;
            var tab = panel.Tag as ChatTab;
            if (tab == null) return;
            bool closeHover = e.X >= panel.Width - 32 && e.X <= panel.Width - 4;
            if (!tab.Hover || tab.CloseHover != closeHover)
            {
                tab.Hover = true;
                tab.CloseHover = closeHover;
                panel.Cursor = closeHover ? Cursors.Hand : Cursors.Default;
                panel.Invalidate();
            }
        }

        private void TabItem_MouseLeave(object sender, EventArgs e)
        {
            var panel = (Panel)sender;
            var tab = panel.Tag as ChatTab;
            if (tab == null) return;
            if (tab.Hover || tab.CloseHover)
            {
                tab.Hover = false;
                tab.CloseHover = false;
                panel.Cursor = Cursors.Default;
                panel.Invalidate();
            }
        }

        private void TabItem_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            var panel = (Panel)sender;
            var tab = panel.Tag as ChatTab;
            if (tab == null) return;
            if (e.X >= panel.Width - 32 && e.X <= panel.Width - 4)
            {
                CloseTab(panel);
                return;
            }
            SwitchTabByButton(panel);
        }

        private void SwitchTabByButton(Panel tabBtn)
        {
            int index = tabs.FindIndex(t => t.TabButton == tabBtn);
            if (index >= 0)
            {
                SwitchTab(index);
            }
        }

        // ========== 标签页布局 ==========
        private void LayoutTabs()
        {
            int x = 8;
            foreach (var tab in tabs)
            {
                if (tab.TabButton != null)
                {
                    tab.TabButton.Location = new Point(x, (TABSTRIP_HEIGHT - TAB_HEIGHT) / 2);
                    x += TAB_WIDTH + 4;
                }
            }
            if (btnAddTab != null)
            {
                int addX = Math.Min(x + 4, Math.Max(8, tabStripPanel.Width - 42));
                btnAddTab.Location = new Point(addX, (TABSTRIP_HEIGHT - 30) / 2);
            }
        }

        // ========== Z 顺序（保证布局正确） ==========
        private void ReorderZOrder()
        {
            int idx = 0;
            var active = ActiveTab;
            if (active != null && active.WebView != null)
            {
                this.Controls.SetChildIndex(active.WebView, idx++);
            }
            if (loadingCard.Visible)
            {
                this.Controls.SetChildIndex(loadingCard, idx++);
            }
            this.Controls.SetChildIndex(statusBar, idx++);
            this.Controls.SetChildIndex(tabStripPanel, idx++);
            this.Controls.SetChildIndex(titleBar, idx++);
        }

        // ========== 切换标签页 ==========
        private void SwitchTab(int index)
        {
            if (index < 0 || index >= tabs.Count || index == activeTabIndex)
            {
                return;
            }

            activeTabIndex = index;
            var active = ActiveTab;

            foreach (var tab in tabs)
            {
                bool isActive = tab == active;
                if (tab.WebView != null)
                {
                    tab.WebView.Visible = isActive && !tab.IsLoading;
                }
            }

            if (active != null && active.IsLoading)
            {
                ShowLoading(true);
            }
            else
            {
                ShowLoading(false);
            }

            ReorderZOrder();
            UpdateAllTabButtons();
            UpdateWindowTitle();
        }

        // ========== 关闭标签页 ==========
        private void CloseTab(Panel tabBtn)
        {
            int index = tabs.FindIndex(t => t.TabButton == tabBtn);
            if (index < 0) return;

            // 至少保留一个标签页
            if (tabs.Count <= 1)
            {
                return;
            }

            var tab = tabs[index];
            int newActive = activeTabIndex;

            if (index < activeTabIndex)
            {
                newActive--;
            }
            else if (index == activeTabIndex)
            {
                newActive = Math.Min(index, tabs.Count - 2);
            }

            tabs.RemoveAt(index);
            tabStripPanel.Controls.Remove(tab.TabButton);
            tab.TabButton.Dispose();
            this.Controls.Remove(tab.WebView);
            tab.WebView.Dispose();

            activeTabIndex = newActive;
            var active = ActiveTab;
            if (active != null && active.WebView != null)
            {
                active.WebView.Visible = !active.IsLoading;
            }
            if (active != null && active.IsLoading)
            {
                ShowLoading(true);
            }

            LayoutTabs();
            ReorderZOrder();
            UpdateAllTabButtons();
            UpdateWindowTitle();
        }

        // ========== 更新所有标签按钮样式 ==========
        private void UpdateAllTabButtons()
        {
            foreach (var tab in tabs)
            {
                if (tab.TabButton != null)
                {
                    tab.TabButton.Invalidate();
                }
            }
        }

        // ========== 注入桌面端皮肤（与设计系统一致） ==========
        private string BuildSkinCss()
        {
            return @"
::selection { background: rgba(77, 107, 254, .18) !important; }
::-webkit-scrollbar { width: 8px; height: 8px; }
::-webkit-scrollbar-track { background: transparent; }
::-webkit-scrollbar-thumb { background: rgba(42, 41, 39, .16); border-radius: 99px; border: 2px solid transparent; background-clip: content-box; }
::-webkit-scrollbar-thumb:hover { background: rgba(42, 41, 39, .28); border: 2px solid transparent; background-clip: content-box; }
body { max-width: none !important; }
:where(a, button, input, textarea, [role='button'], [tabindex]):focus-visible { outline: 2px solid #4D6BFE !important; outline-offset: 2px; }
@media (prefers-color-scheme: dark) {
  ::selection { background: rgba(109, 134, 255, .35) !important; }
  ::-webkit-scrollbar-thumb { background: rgba(255, 255, 255, .16); border: 2px solid transparent; background-clip: content-box; }
  ::-webkit-scrollbar-thumb:hover { background: rgba(255, 255, 255, .26); border: 2px solid transparent; background-clip: content-box; }
  :where(a, button, input, textarea, [role='button'], [tabindex]):focus-visible { outline-color: #6D86FF !important; }
}
";
        }

        private string BuildSkinScript()
        {
            string css = BuildSkinCss()
                .Replace("\\", "\\\\")
                .Replace("`", "\\`")
                .Replace("${", "\\${");
            return "(function(){var id='dsd-skin';var el=document.getElementById(id);" +
                   "if(!el){el=document.createElement('style');el.id=id;document.head.appendChild(el);}" +
                   "el.textContent=`" + css + "`;})();";
        }

        private async Task InjectDesktopOptimizations(WebView2 targetWebView)
        {
            try
            {
                if (targetWebView == null || targetWebView.CoreWebView2 == null) return;
                await targetWebView.CoreWebView2.ExecuteScriptAsync(BuildSkinScript());
            }
            catch { }
        }

        // ========== WebView 事件 ==========
        private ChatTab FindTabByCoreWebView2(CoreWebView2 core)
        {
            if (core == null) return null;
            return tabs.FirstOrDefault(t => t.WebView != null && t.WebView.CoreWebView2 == core);
        }

        private void WebView_NavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            var tab = FindTabByCoreWebView2(sender as CoreWebView2);
            if (tab == null) return;
            tab.IsLoading = true;
            if (tab == ActiveTab)
            {
                ShowLoading(true);
            }
        }

        private void WebView_NavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            var tab = FindTabByCoreWebView2(sender as CoreWebView2);
            if (tab == null) return;
            tab.IsLoading = false;
            if (tab == ActiveTab)
            {
                ShowLoading(false);
            }
            if (e.IsSuccess)
            {
                UpdateTitleForTab(tab);
            }
        }

        private void WebView_SourceChanged(object sender, CoreWebView2SourceChangedEventArgs e)
        {
            var tab = FindTabByCoreWebView2(sender as CoreWebView2);
            if (tab != null)
            {
                UpdateTitleForTab(tab);
            }
        }

        private void WebView_NewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            // 新窗口请求 → 打开新标签页
            e.Handled = true;
            _ = AddTab(e.Uri, true);
        }

        private void UpdateTitleForTab(ChatTab tab)
        {
            try
            {
                if (tab == null || tab.WebView == null || tab.WebView.CoreWebView2 == null) return;

                string pageTitle = tab.WebView.CoreWebView2.DocumentTitle;
                if (!string.IsNullOrEmpty(pageTitle))
                {
                    tab.Title = pageTitle;
                    if (tab.TabButton != null)
                    {
                        tab.TabButton.Invalidate();
                    }
                }

                if (tab == ActiveTab)
                {
                    UpdateWindowTitle();
                }
            }
            catch { }
        }

        private void UpdateWindowTitle()
        {
            var active = ActiveTab;
            if (active != null && !string.IsNullOrEmpty(active.Title))
            {
                this.Text = active.Title;
            }
        }

        // ========== 加载指示器 ==========
        private void ShowLoading(bool loading)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action<bool>(ShowLoading), loading);
                return;
            }

            isLoading = loading;
            var active = ActiveTab;
            if (loading)
            {
                if (loadingCard.IsError) ResetLoadingCard();
                loadingCard.Caption = "正在加载 DeepSeek";
                loadingCard.SubCaption = "正在连接 chat.deepseek.com";
                loadingCard.ShowSpinner = true;
                loadingCard.Visible = true;
                CenterLoadingPanel();
                loadingCard.BringToFront();
                if (active != null && active.WebView != null)
                {
                    // 避免 WebView2 盖住加载卡片（airspace）
                    active.WebView.Visible = false;
                }
            }
            else
            {
                loadingCard.Visible = false;
                if (active != null && active.WebView != null)
                {
                    active.WebView.Visible = true;
                    active.WebView.BringToFront();
                    ReorderZOrder();
                }
            }
        }

        // ========== 重置加载卡片为正常态 ==========
        private void ResetLoadingCard()
        {
            loadingCard.Controls.Clear();
            loadingCard.IsError = false;
            loadingCard.ShowSpinner = true;
            loadingCard.Caption = "正在加载 DeepSeek";
            loadingCard.SubCaption = "正在连接 chat.deepseek.com";
            loadingCard.Invalidate();
        }

        // ========== 显示 WebView 错误（主题化错误卡片） ==========
        private void ShowWebViewError(string message)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action<string>(ShowWebViewError), message);
                return;
            }

            var p = UiTheme.P;
            loadingCard.IsError = true;
            loadingCard.ShowSpinner = false;
            loadingCard.Caption = "加载失败";
            loadingCard.SubCaption = message;
            loadingCard.Controls.Clear();

            const int btnH = 36;
            const int retryW = 96;
            const int linkW = 190;
            const int gap = 10;
            int startX = (loadingCard.Width - (retryW + gap + linkW)) / 2;
            int btnY = loadingCard.Height - 64;

            var retryBtn = new ChromeButton
            {
                Caption = "重试",
                Primary = true,
                Size = new Size(retryW, btnH),
                Location = new Point(startX, btnY),
                BackColor = p.Surface
            };
            retryBtn.Click += (s, a) =>
            {
                ResetLoadingCard();
                _ = AddTab(DEEPSEEK_WEB_URL, true);
            };

            var linkBtn = new ChromeButton
            {
                Caption = "下载 WebView2 Runtime",
                Size = new Size(linkW, btnH),
                Location = new Point(startX + retryW + gap, btnY),
                BackColor = p.Surface
            };
            linkBtn.Click += (s, a) =>
            {
                try { Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703"); } catch { }
            };

            loadingCard.Controls.Add(retryBtn);
            loadingCard.Controls.Add(linkBtn);
            loadingCard.Invalidate();

            loadingCard.Visible = true;
            CenterLoadingPanel();
            loadingCard.BringToFront();
        }

        // ========== 主题切换 ==========
        private void ToggleTheme()
        {
            bool dark = !UiTheme.IsDark;
            UiTheme.SetDark(dark);
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_PATH))
                {
                    key.SetValue("ThemeDark", dark ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<object, EventArgs>(OnThemeChanged), sender, e);
                return;
            }
            ApplyThemeToControls();
            ApplyDarkTitleBar();
        }

        private void ApplyThemeToControls()
        {
            var p = UiTheme.P;
            this.BackColor = p.Canvas;
            this.ForeColor = p.TextPrimary;

            titleBar.BackColor = p.ChromeBg;
            titleBar.Invalidate();
            tabStripPanel.BackColor = p.ChromeBg;
            tabStripPanel.Invalidate();
            statusBar.BackColor = p.ChromeBg;
            statusBar.Invalidate();
            loadingCard.BackColor = p.Canvas;
            loadingCard.Invalidate();

            var chromeButtons = new Control[] { btnMinimize, btnMaximize, btnClose, btnTheme, btnAddTab };
            for (int i = 0; i < chromeButtons.Length; i++)
            {
                chromeButtons[i].BackColor = p.ChromeBg;
                chromeButtons[i].Invalidate();
            }
            btnTheme.Glyph = UiTheme.IsDark ? ChromeGlyph.Sun : ChromeGlyph.Moon;

            foreach (Control c in loadingCard.Controls)
            {
                c.BackColor = p.Surface;
                c.Invalidate();
            }

            foreach (var tab in tabs)
            {
                if (tab.TabButton != null)
                {
                    tab.TabButton.BackColor = p.ChromeBg;
                    tab.TabButton.Invalidate();
                }
                if (tab.WebView != null)
                {
                    tab.WebView.BackColor = p.Canvas;
                    try
                    {
                        if (tab.WebView.CoreWebView2 != null)
                        {
                            tab.WebView.CoreWebView2.Profile.PreferredColorScheme = UiTheme.IsDark
                                ? CoreWebView2PreferredColorScheme.Dark
                                : CoreWebView2PreferredColorScheme.Light;
                        }
                    }
                    catch { }
                }
            }
        }

        // ========== 公共方法（供顶栏调用） ==========

        /// <summary>
        /// 确保 WebView 已初始化（供顶栏调用）
        /// </summary>
        public void EnsureInitialized()
        {
            if (!_webViewReady && tabs.Count == 0)
            {
                _ = AddTab(DEEPSEEK_WEB_URL, true);
            }
        }

        /// <summary>
        /// 应用退出前保存设置（供顶栏调用）
        /// </summary>
        public void SaveSettingsBeforeExit()
        {
            IsExplicitlyClosing = true;
            SaveSettings();
        }

        // ========== 窗口操作 ==========
        private void ToggleMaximize()
        {
            if (isMaximized)
            {
                this.WindowState = FormWindowState.Normal;
                this.Bounds = normalWindowSize.IsEmpty ? new Rectangle(100, 100, 1200, 800) :
                    new Rectangle(normalWindowLocation, normalWindowSize);
                isMaximized = false;
                btnMaximize.Glyph = ChromeGlyph.Maximize;
            }
            else
            {
                normalWindowSize = this.Size;
                normalWindowLocation = this.Location;
                this.WindowState = FormWindowState.Maximized;
                isMaximized = true;
                btnMaximize.Glyph = ChromeGlyph.Restore;
            }
            btnMaximize.Invalidate();
        }

        // ========== 标题栏拖动 ==========
        private void TitleBar_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                isDragging = true;
                dragStartPoint = new Point(e.X, e.Y);
            }
        }

        private void TitleBar_MouseMove(object sender, MouseEventArgs e)
        {
            if (isDragging && !isMaximized)
            {
                this.Location = new Point(
                    this.Location.X + e.X - dragStartPoint.X,
                    this.Location.Y + e.Y - dragStartPoint.Y
                );
            }
        }

        private void TitleBar_MouseUp(object sender, MouseEventArgs e)
        {
            isDragging = false;
        }

        // ========== Dark Title Bar (Windows 11) ==========
        private void ApplyDarkTitleBar()
        {
            try
            {
                if (Environment.OSVersion.Version.Major >= 10)
                {
                    int useDarkMode = UiTheme.IsDark ? 1 : 0;
                    DwmSetWindowAttribute(this.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDarkMode, sizeof(int));
                }
            }
            catch { }
        }

        // ========== 圆角窗口 (Windows 11) ==========
        private void ApplyRoundedCorners()
        {
            try
            {
                if (Environment.OSVersion.Version.Major >= 10)
                {
                    int cornerPref = DWMWCP_ROUND_SMALL;
                    DwmSetWindowAttribute(this.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));
                }
            }
            catch { }
        }

        // ========== 加载/保存设置 ==========
        private void LoadSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(REGISTRY_PATH, false))
                {
                    if (key != null)
                    {
                        int x = (int)key.GetValue("WindowX", -1);
                        int y = (int)key.GetValue("WindowY", -1);
                        int w = (int)key.GetValue("WindowWidth", 0);
                        int h = (int)key.GetValue("WindowHeight", 0);
                        bool maximized = (int)key.GetValue("Maximized", 0) == 1;

                        if (w > 0 && h > 0 && x >= 0 && y >= 0)
                        {
                            var bounds = new Rectangle(x, y, w, h);
                            bool isOnScreen = false;
                            foreach (var screen in Screen.AllScreens)
                            {
                                if (screen.WorkingArea.IntersectsWith(bounds))
                                {
                                    isOnScreen = true;
                                    break;
                                }
                            }

                            if (isOnScreen)
                            {
                                this.StartPosition = FormStartPosition.Manual;
                                this.Location = new Point(x, y);
                                this.Size = new Size(w, h);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_PATH))
                {
                    if (this.WindowState == FormWindowState.Normal)
                    {
                        key.SetValue("WindowX", this.Location.X, RegistryValueKind.DWord);
                        key.SetValue("WindowY", this.Location.Y, RegistryValueKind.DWord);
                        key.SetValue("WindowWidth", this.Size.Width, RegistryValueKind.DWord);
                        key.SetValue("WindowHeight", this.Size.Height, RegistryValueKind.DWord);
                    }
                    else
                    {
                        key.SetValue("WindowX", normalWindowLocation.X, RegistryValueKind.DWord);
                        key.SetValue("WindowY", normalWindowLocation.Y, RegistryValueKind.DWord);
                        key.SetValue("WindowWidth", normalWindowSize.Width, RegistryValueKind.DWord);
                        key.SetValue("WindowHeight", normalWindowSize.Height, RegistryValueKind.DWord);
                    }
                    key.SetValue("Maximized", this.WindowState == FormWindowState.Maximized ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        // ========== 窗体事件 ==========
        private void Form1_Resize(object sender, EventArgs e)
        {
            CenterLoadingPanel();
        }

        // ========== 加载卡片居中（在标签栏下方的内容区） ==========
        private void CenterLoadingPanel()
        {
            if (loadingCard == null) return;

            int top = titleBar.Height + tabStripPanel.Height;
            int bottom = statusBar.Height;
            int areaHeight = Math.Max(0, this.ClientSize.Height - top - bottom);

            loadingCard.Left = Math.Max(0, (this.ClientSize.Width - loadingCard.Width) / 2);
            loadingCard.Top = top + Math.Max(0, (areaHeight - loadingCard.Height) / 2);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 用户点击关闭 → 仅隐藏窗口（顶栏仍在运行）
            if (e.CloseReason == CloseReason.UserClosing && !IsExplicitlyClosing)
            {
                e.Cancel = true;
                this.Hide();
                return;
            }

            SaveSettings();

            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
                trayIcon = null;
            }

            foreach (var tab in tabs)
            {
                if (tab.WebView != null)
                {
                    tab.WebView.Dispose();
                }
            }
            tabs.Clear();

            base.OnFormClosing(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Form1_Resize(null, null);
        }

        // ========== 快捷键支持 ==========
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.F5:
                case Keys.Control | Keys.R:
                    if (ActiveTab?.WebView?.CoreWebView2 != null)
                    {
                        ActiveTab.WebView.CoreWebView2.Navigate(DEEPSEEK_WEB_URL);
                    }
                    return true;

                case Keys.Control | Keys.T:
                    _ = AddTab(DEEPSEEK_WEB_URL, true);
                    return true;

                case Keys.Control | Keys.W:
                    if (tabs.Count > 1)
                    {
                        CloseTab(ActiveTab?.TabButton);
                    }
                    else
                    {
                        this.Hide();
                    }
                    return true;

                case Keys.Control | Keys.Tab:
                    if (tabs.Count > 1)
                    {
                        SwitchTab((activeTabIndex + 1) % tabs.Count);
                    }
                    return true;

                case Keys.Control | Keys.Shift | Keys.Tab:
                    if (tabs.Count > 1)
                    {
                        SwitchTab((activeTabIndex - 1 + tabs.Count) % tabs.Count);
                    }
                    return true;

                case Keys.Control | Keys.Q:
                    IsExplicitlyClosing = true;
                    Application.Exit();
                    return true;

                case Keys.Control | Keys.D:
                    ToggleMaximize();
                    return true;

                case Keys.Escape:
                    if (isLoading)
                    {
                        try
                        {
                            var core = ActiveTab?.WebView?.CoreWebView2;
                            if (core != null) core.Stop();
                        }
                        catch { }
                        loadingCard.ShowSpinner = false;
                        loadingCard.Caption = "已取消加载";
                        loadingCard.SubCaption = "按 F5 重新加载";
                        loadingCard.Invalidate();
                    }
                    return true;

                case Keys.Control | Keys.F:
                    if (ActiveTab?.WebView?.CoreWebView2 != null)
                    {
                        ActiveTab.WebView.CoreWebView2.OpenDevToolsWindow();
                    }
                    return true;

                case Keys.Alt | Keys.Left:
                    if (ActiveTab?.WebView?.CoreWebView2 != null && ActiveTab.WebView.CoreWebView2.CanGoBack)
                    {
                        ActiveTab.WebView.CoreWebView2.GoBack();
                    }
                    return true;

                case Keys.Alt | Keys.Right:
                    if (ActiveTab?.WebView?.CoreWebView2 != null && ActiveTab.WebView.CoreWebView2.CanGoForward)
                    {
                        ActiveTab.WebView.CoreWebView2.GoForward();
                    }
                    return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ========== 窗口边缘调整大小（无边框模式） ==========
        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            const int HTCLIENT = 1;
            const int HTLEFT = 10;
            const int HTRIGHT = 11;
            const int HTTOP = 12;
            const int HTTOPLEFT = 13;
            const int HTTOPRIGHT = 14;
            const int HTBOTTOM = 15;
            const int HTBOTTOMLEFT = 16;
            const int HTBOTTOMRIGHT = 17;
            const int BORDER = 6;

            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if (m.Result == (IntPtr)HTCLIENT)
                {
                    int x = (short)(m.LParam.ToInt32() & 0xFFFF);
                    int y = (short)((m.LParam.ToInt32() >> 16) & 0xFFFF);
                    Point clientPoint = this.PointToClient(new Point(x, y));

                    bool left = clientPoint.X <= BORDER;
                    bool right = clientPoint.X >= ClientSize.Width - BORDER;
                    bool top = clientPoint.Y <= BORDER;
                    bool bottom = clientPoint.Y >= ClientSize.Height - BORDER;

                    if (top && left) m.Result = (IntPtr)HTTOPLEFT;
                    else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
                    else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
                    else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
                    else if (left) m.Result = (IntPtr)HTLEFT;
                    else if (right) m.Result = (IntPtr)HTRIGHT;
                    else if (top) m.Result = (IntPtr)HTTOP;
                    else if (bottom) m.Result = (IntPtr)HTBOTTOM;
                }
                return;
            }

            base.WndProc(ref m);
        }

        // ========== 右键菜单（标题栏） ==========
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right && e.Y <= titleBar.Height)
            {
                var menu = new ContextMenuStrip();
                MenuStyler.Apply(menu);

                menu.Items.Add(MenuStyler.Item("刷新 (F5)", (s, a) =>
                {
                    if (ActiveTab?.WebView?.CoreWebView2 != null)
                        ActiveTab.WebView.CoreWebView2.Navigate(DEEPSEEK_WEB_URL);
                }));
                menu.Items.Add(MenuStyler.Item("新建标签页 (Ctrl+T)", (s, a) => { _ = AddTab(DEEPSEEK_WEB_URL, true); }));
                menu.Items.Add(MenuStyler.Item("开发者工具 (Ctrl+F)", (s, a) =>
                {
                    if (ActiveTab?.WebView?.CoreWebView2 != null)
                        ActiveTab.WebView.CoreWebView2.OpenDevToolsWindow();
                }));
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(MenuStyler.Item("最小化", (s, a) => this.WindowState = FormWindowState.Minimized));
                menu.Items.Add(MenuStyler.Item(isMaximized ? "还原" : "最大化", (s, a) => ToggleMaximize()));
                menu.Items.Add(MenuStyler.Item(UiTheme.IsDark ? "切换到浅色外观" : "切换到深色外观", (s, a) => ToggleTheme()));
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(MenuStyler.Item("关于 DeepSeek Desktop", (s, a) => ShowAboutDialog()));

                menu.Show(this, e.Location);
                return;
            }

            base.OnMouseClick(e);
        }

        // ========== 关于对话框 ==========
        private void ShowAboutDialog()
        {
            string message =
                "DeepSeek 桌面版 " + AppVersion.Display + "\n\n" +
                "基于 WebView2 的 DeepSeek AI 聊天客户端\n" +
                "为 Windows 桌面优化的原生体验\n\n" +
                "快捷键：\n" +
                "  Alt+Space   - 全局呼出/隐藏\n" +
                "  Ctrl+T      - 新建标签页\n" +
                "  Ctrl+Tab    - 切换标签页\n" +
                "  Ctrl+W      - 关闭当前标签页/窗口\n" +
                "  F5 / Ctrl+R - 刷新页面\n" +
                "  Alt+←/→    - 后退/前进\n" +
                "  Ctrl+Q      - 退出应用\n" +
                "  Ctrl+D      - 切换最大化\n" +
                "  Ctrl+F      - 开发者工具\n\n" +
                "DeepSeek Desktop — 让 AI 更贴近桌面";

            MessageBox.Show(message, "关于 DeepSeek Desktop",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
