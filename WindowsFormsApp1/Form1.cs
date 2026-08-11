using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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

        // ========== 控件 ==========
        private Panel titleBar;
        private Label titleLabel;
        private Button btnMinimize;
        private Button btnMaximize;
        private Button btnClose;
        private Panel loadingPanel;
        private Label loadingLabel;
        private PictureBox loadingSpinner;
        private NotifyIcon trayIcon;
        private Timer loadingTimer;
        private int loadingDotCount = 0;
        private StatusStrip statusStrip;

        // ========== 分页栏 ==========
        private Panel tabStripPanel;
        private Button btnAddTab;
        private List<ChatTab> tabs = new List<ChatTab>();
        private int activeTabIndex = -1;
        private CoreWebView2Environment webEnv;
        private const int TAB_WIDTH = 180;
        private const int TAB_HEIGHT = 32;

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
            public Label TabLabel;
            public bool IsLoading;
        }

        private ChatTab ActiveTab => (activeTabIndex >= 0 && activeTabIndex < tabs.Count) ? tabs[activeTabIndex] : null;

        // ========== 构造函数 ==========
        public Form1()
        {
            InitializeComponent();
            InitializeCustomComponents();
            LoadSettings();
            _ = AddTab(DEEPSEEK_WEB_URL, true);
            ApplyDarkTitleBar();
            ApplyRoundedCorners();
        }

        // ========== 初始化自定义控件 ==========
        private void InitializeCustomComponents()
        {
            this.Size = new Size(1200, 800);
            this.MinimumSize = new Size(800, 600);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.None;
            this.BackColor = Color.FromArgb(30, 30, 30);
            this.ForeColor = Color.White;
            this.Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 0);
            this.Icon = DeepSeekIcon.GetIcon();
            this.Text = APP_NAME;

            // ---- 标题栏 ----
            titleBar = new Panel
            {
                Height = 40,
                Dock = DockStyle.Top,
                BackColor = Color.FromArgb(25, 25, 25),
                Cursor = Cursors.Default
            };

            // 标题栏图标
            var iconPicture = new PictureBox
            {
                Image = DeepSeekIcon.GetEmblemImage(),
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(12, 8),
                Size = new Size(28, 28),
                BackColor = Color.Transparent
            };

            // 标题文字
            titleLabel = new Label
            {
                Text = "DeepSeek",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                ForeColor = Color.FromArgb(224, 224, 224),
                Location = new Point(44, 8),
                Size = new Size(200, 28),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            // 版本标签
            var versionLabel = new Label
            {
                Text = "Desktop v1.0",
                Font = new Font("Segoe UI", 8F),
                ForeColor = Color.FromArgb(136, 136, 136),
                Location = new Point(155, 13),
                Size = new Size(80, 18),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };

            // ---- 窗口控制按钮 ----
            int btnSize = 40;
            int btnY = 0;

            btnMinimize = CreateTitleBarButton("─", btnSize, btnY);
            btnMinimize.Click += (s, e) => this.WindowState = FormWindowState.Minimized;

            btnMaximize = CreateTitleBarButton("□", btnSize, btnY);
            btnMaximize.Click += (s, e) => ToggleMaximize();

            btnClose = CreateTitleBarButton("✕", btnSize, btnY);
            btnClose.BackColor = Color.FromArgb(214, 64, 64);
            btnClose.FlatAppearance.MouseOverBackColor = Color.FromArgb(224, 88, 88);
            btnClose.Click += (s, e) => this.Hide();

            // 布局按钮
            btnMinimize.Location = new Point(titleBar.Width - btnSize * 3, btnY);
            btnMaximize.Location = new Point(titleBar.Width - btnSize * 2, btnY);
            btnClose.Location = new Point(titleBar.Width - btnSize, btnY);

            titleBar.Resize += (s, e) =>
            {
                btnMinimize.Left = titleBar.Width - btnSize * 3;
                btnMaximize.Left = titleBar.Width - btnSize * 2;
                btnClose.Left = titleBar.Width - btnSize;
            };

            // 标题栏拖动
            titleBar.MouseDown += TitleBar_MouseDown;
            titleBar.MouseMove += TitleBar_MouseMove;
            titleBar.MouseUp += TitleBar_MouseUp;
            titleLabel.MouseDown += TitleBar_MouseDown;
            titleLabel.MouseMove += TitleBar_MouseMove;
            titleLabel.MouseUp += TitleBar_MouseUp;
            iconPicture.MouseDown += TitleBar_MouseDown;
            iconPicture.MouseMove += TitleBar_MouseMove;
            iconPicture.MouseUp += TitleBar_MouseUp;

            // 标题栏双击最大化
            titleBar.DoubleClick += (s, e) => ToggleMaximize();
            titleLabel.DoubleClick += (s, e) => ToggleMaximize();

            titleBar.Controls.Add(iconPicture);
            titleBar.Controls.Add(titleLabel);
            titleBar.Controls.Add(versionLabel);
            titleBar.Controls.Add(btnMinimize);
            titleBar.Controls.Add(btnMaximize);
            titleBar.Controls.Add(btnClose);

            // ---- 加载指示器 ----
            loadingPanel = new Panel
            {
                Size = new Size(200, 100),
                BackColor = Color.FromArgb(40, 40, 40),
                Visible = true
            };

            loadingSpinner = new PictureBox
            {
                Size = new Size(40, 40),
                Location = new Point(80, 15),
                BackColor = Color.Transparent,
                Image = CreateLoadingSpinnerImage(),
                SizeMode = PictureBoxSizeMode.CenterImage
            };

            loadingLabel = new Label
            {
                Text = "正在加载 DeepSeek...",
                Font = new Font("Segoe UI", 10F),
                ForeColor = Color.FromArgb(160, 160, 160),
                Location = new Point(0, 60),
                Width = 200,
                Height = 30,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent
            };

            loadingPanel.Controls.Add(loadingSpinner);
            loadingPanel.Controls.Add(loadingLabel);

            // ---- 状态栏 ----
            statusStrip = new StatusStrip
            {
                BackColor = Color.FromArgb(25, 25, 25),
                ForeColor = Color.FromArgb(140, 140, 140),
                SizingGrip = false
            };

            var statusLabel = new ToolStripStatusLabel("就绪 | 按 Ctrl+R 刷新")
            {
                Font = new Font("Segoe UI", 8F),
                ForeColor = Color.FromArgb(140, 140, 140)
            };

            var versionStatusLabel = new ToolStripStatusLabel("DeepSeek Desktop v1.0")
            {
                Font = new Font("Segoe UI", 8F),
                ForeColor = Color.FromArgb(100, 100, 100),
                Alignment = ToolStripItemAlignment.Right
            };

            statusStrip.Items.Add(statusLabel);
            statusStrip.Items.Add(versionStatusLabel);

            // 加载计时器（点动画）
            loadingTimer = new Timer { Interval = 500 };
            loadingTimer.Tick += (s, e) =>
            {
                loadingDotCount = (loadingDotCount + 1) % 4;
                loadingLabel.Text = "正在加载 DeepSeek" + new string('.', loadingDotCount);
            };
            loadingTimer.Start();

            // ---- 分页栏（标签页）----
            tabStripPanel = new Panel
            {
                Height = 38,
                Dock = DockStyle.Top,
                BackColor = Color.FromArgb(20, 20, 20)
            };

            btnAddTab = CreateTitleBarButton("+", 26, 4);
            btnAddTab.Font = new Font("Segoe UI", 13F, FontStyle.Regular);
            btnAddTab.FlatAppearance.MouseOverBackColor = Color.FromArgb(55, 55, 55);
            btnAddTab.Click += (s, e) => _ = AddTab(DEEPSEEK_WEB_URL, true);

            tabStripPanel.Controls.Add(btnAddTab);
            tabStripPanel.Resize += (s, e) => LayoutTabs();

            // ---- 添加到窗体 ----
            this.Controls.Add(tabStripPanel);
            this.Controls.Add(titleBar);
            this.Controls.Add(loadingPanel);
            this.Controls.Add(statusStrip);

            // WebView 会在初始化完成后添加到控件集合
            this.Resize += Form1_Resize;
        }

        // ========== 创建标题栏按钮 ==========
        private Button CreateTitleBarButton(string text, int size, int y)
        {
            return new Button
            {
                Text = text,
                Font = new Font("Segoe UI", 10F, FontStyle.Regular),
                FlatStyle = FlatStyle.Flat,
                FlatAppearance = { BorderSize = 0, MouseOverBackColor = Color.FromArgb(60, 60, 60) },
                ForeColor = Color.FromArgb(200, 200, 200),
                Size = new Size(size, size),
                Location = new Point(0, y),
                Cursor = Cursors.Hand,
                TabStop = false
            };
        }

        // ========== 创建加载动画图片 ==========
        private Image CreateLoadingSpinnerImage()
        {
            var bmp = new Bitmap(40, 40);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                var pen = new Pen(Color.FromArgb(79, 139, 255), 3);
                pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                // 画一个简单的圆弧作为加载指示器
                g.DrawArc(pen, new Rectangle(4, 4, 32, 32), 0, 300);
            }
            return bmp;
        }

        // ========== 初始化 WebView2 ==========
        private async Task InitializeWebViewAsync()
        {
            try
            {
                // 检查 WebView2 运行时
                var wv2Version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrEmpty(wv2Version))
                {
                    ShowWebViewError("未检测到 WebView2 运行时。\n请安装 Microsoft Edge WebView2 Runtime。");
                    return;
                }

                if (webEnv == null)
                {
                    // 创建用户数据目录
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
                ShowWebViewError($"加载 WebView 失败：{ex.Message}");
            }
        }

        // ========== 新建标签页 ==========
        private async Task AddTab(string url, bool selectTab)
        {
            await InitializeWebViewAsync();
            if (webEnv == null) return;

            var tab = new ChatTab();

            var web = new WebView2
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(30, 30, 30),
                Visible = false
            };
            tab.WebView = web;

            try
            {
                await web.EnsureCoreWebView2Async(webEnv);

                // WebView2 事件
                web.CoreWebView2.NavigationStarting += WebView_NavigationStarting;
                web.CoreWebView2.NavigationCompleted += WebView_NavigationCompleted;
                web.CoreWebView2.SourceChanged += WebView_SourceChanged;
                web.CoreWebView2.NewWindowRequested += WebView_NewWindowRequested;

                // 禁用右键菜单
                web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;

                // 注入自定义 CSS 来优化桌面体验
                web.CoreWebView2.DOMContentLoaded += async (s, e) =>
                {
                    await InjectDesktopOptimizations(web);
                };
            }
            catch (Exception ex)
            {
                ShowWebViewError($"加载 WebView 失败：{ex.Message}");
                return;
            }

            // 创建标签按钮
            CreateTabButton(tab);

            // 添加到窗体
            tabs.Add(tab);
            this.Controls.Add(web);

            if (selectTab)
            {
                activeTabIndex = tabs.Count - 1;
                // 隐藏其他标签页的 WebView，只显示新标签页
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

            // 导航到目标页面
            if (!string.IsNullOrEmpty(url))
            {
                web.CoreWebView2.Navigate(url);
            }
        }

        // ========== 创建标签按钮 ==========
        private void CreateTabButton(ChatTab tab)
        {
            var tabBtn = new Panel
            {
                Width = TAB_WIDTH,
                Height = TAB_HEIGHT,
                Location = new Point(0, 3),
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            tabBtn.Paint += TabButton_Paint;
            tabBtn.MouseDown += (s, e) => SwitchTabByButton(tabBtn);

            var closeBtn = new Button
            {
                Text = "✕",
                Font = new Font("Segoe UI", 8F),
                FlatStyle = FlatStyle.Flat,
                FlatAppearance = { BorderSize = 0, MouseOverBackColor = Color.FromArgb(120, 60, 60) },
                ForeColor = Color.FromArgb(160, 160, 160),
                Size = new Size(18, 18),
                Location = new Point(tabBtn.Width - 22, 7),
                Cursor = Cursors.Hand,
                TabStop = false
            };
            closeBtn.Click += (s, e) => CloseTab(tabBtn);

            var label = new Label
            {
                Text = tab.Title,
                Font = new Font("Segoe UI", 9F),
                ForeColor = Color.FromArgb(200, 200, 200),
                Location = new Point(10, 0),
                Size = new Size(tabBtn.Width - 40, tabBtn.Height),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };
            label.MouseDown += (s, e) => SwitchTabByButton(tabBtn);

            tabBtn.Controls.Add(label);
            tabBtn.Controls.Add(closeBtn);

            tab.TabButton = tabBtn;
            tab.TabLabel = label;
            tabStripPanel.Controls.Add(tabBtn);
        }

        private void TabButton_Paint(object sender, PaintEventArgs e)
        {
            var panel = (Panel)sender;
            var tab = tabs.FirstOrDefault(t => t.TabButton == panel);
            if (tab == null) return;

            bool active = tab == ActiveTab;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            using (var bg = new SolidBrush(active ? Color.FromArgb(38, 38, 38) : Color.FromArgb(22, 22, 22)))
            {
                g.FillRectangle(bg, 0, 0, panel.Width, panel.Height);
            }

            if (active)
            {
                using (var accent = new SolidBrush(Color.FromArgb(79, 139, 255)))
                {
                    g.FillRectangle(accent, 0, 0, panel.Width, 2);
                }
            }
            else
            {
                using (var pen = new Pen(Color.FromArgb(45, 45, 45)))
                {
                    g.DrawLine(pen, 0, 0, 0, panel.Height);
                }
            }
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
            int x = 4;
            foreach (var tab in tabs)
            {
                if (tab.TabButton != null)
                {
                    tab.TabButton.Location = new Point(x, 3);
                    x += tab.TabButton.Width + 2;
                }
            }
            btnAddTab.Location = new Point(Math.Max(tabStripPanel.Width - 32, x + 6), 6);
        }

        // ========== Z 顺序（保证布局正确） ==========
        private void ReorderZOrder()
        {
            int idx = 0;
            var active = ActiveTab;
            if (active?.WebView != null)
            {
                this.Controls.SetChildIndex(active.WebView, idx++);
            }
            if (loadingPanel.Visible)
            {
                // 加载面板应盖在 WebView 之上
                this.Controls.SetChildIndex(loadingPanel, idx++);
            }
            this.Controls.SetChildIndex(statusStrip, idx++);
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
                    tab.WebView.Visible = isActive;
                }
                if (tab.IsLoading && isActive)
                {
                    ShowLoading(true);
                }
            }

            if (active != null && !active.IsLoading)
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
            if (active?.WebView != null)
            {
                active.WebView.Visible = true;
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

        // ========== 注入桌面端优化 CSS ==========
        private async Task InjectDesktopOptimizations(WebView2 targetWebView)
        {
            try
            {
                if (targetWebView?.CoreWebView2 == null) return;

                string script = @"
                    // 桌面端优化
                    const style = document.createElement('style');
                    style.textContent = `
                        /* 优化滚动条 */
                        ::-webkit-scrollbar { width: 8px; }
                        ::-webkit-scrollbar-track { background: transparent; }
                        ::-webkit-scrollbar-thumb { background: rgba(255,255,255,0.15); border-radius: 4px; }
                        ::-webkit-scrollbar-thumb:hover { background: rgba(255,255,255,0.25); }

                        /* 移除移动端限制 */
                        body { max-width: none !important; }

                        /* 桌面端更好的间距 */
                        @media (min-width: 1200px) {
                            .main-container { padding: 0 20px; }
                        }
                    `;
                    document.head.appendChild(style);

                    // 设置窗口标题
                    document.title = 'DeepSeek - Desktop';
                ";
                await targetWebView.CoreWebView2.ExecuteScriptAsync(script);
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
            e.Handled = true; _ = AddTab(e.Uri, true);
        }

        private void UpdateTitleForTab(ChatTab tab)
        {
            try
            {
                if (tab?.WebView?.CoreWebView2 == null) return;

                string pageTitle = tab.WebView.CoreWebView2.DocumentTitle;
                if (!string.IsNullOrEmpty(pageTitle))
                {
                    tab.Title = pageTitle;
                    if (tab.TabLabel != null)
                    {
                        tab.TabLabel.Text = pageTitle.Length > 18 ? pageTitle.Substring(0, 18) + "…" : pageTitle;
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
            if (loading)
            {
                loadingTimer.Start();
                loadingPanel.Visible = true;
                CenterLoadingPanel();
                loadingPanel.BringToFront();
            }
            else
            {
                loadingTimer.Stop();
                loadingPanel.Visible = false;
                var active = ActiveTab;
                if (active?.WebView != null)
                {
                    active.WebView.Visible = true;
                    active.WebView.BringToFront();
                    ReorderZOrder();
                }
            }
        }

        // ========== 显示 WebView 错误 ==========
        private void ShowWebViewError(string message)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action<string>(ShowWebViewError), message);
                return;
            }

            loadingTimer.Stop();
            loadingLabel.Text = "加载失败";
            loadingPanel.Visible = true;

            var errorLabel = new Label
            {
                Text = message,
                Font = new Font("Segoe UI", 9F),
                ForeColor = Color.FromArgb(255, 100, 100),
                Location = new Point(20, 80),
                Width = loadingPanel.Width - 40,
                Height = 60,
                TextAlign = ContentAlignment.TopCenter,
                BackColor = Color.Transparent
            };
            loadingPanel.Controls.Add(errorLabel);

            // 提供安装链接
            var installLink = new LinkLabel
            {
                Text = "下载 WebView2 Runtime",
                Location = new Point(30, 150),
                Width = 200,
                Height = 25,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(79, 139, 255),
                ActiveLinkColor = Color.White,
                LinkBehavior = LinkBehavior.HoverUnderline
            };
            installLink.LinkClicked += (s, e) =>
            {
                Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
            };
            loadingPanel.Controls.Add(installLink);

            // 重试按钮
            var retryBtn = new Button
            {
                Text = "重试",
                Location = new Point(65, 185),
                Size = new Size(70, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(79, 139, 255),
                ForeColor = Color.White,
                FlatAppearance = { BorderSize = 0 },
                Cursor = Cursors.Hand
            };
            retryBtn.Click += (s, e) =>
            {
                loadingPanel.Controls.Clear();
                loadingPanel.Controls.Add(loadingSpinner);
                loadingPanel.Controls.Add(loadingLabel);
                loadingLabel.Text = "正在加载 DeepSeek..."; _ = AddTab(DEEPSEEK_WEB_URL, true);
            };
            loadingPanel.Controls.Add(retryBtn);
        }

        // ========== 公共方法（供顶栏调用） ==========

        /// <summary>
        /// 确保 WebView 已初始化（供顶栏调用）
        /// </summary>
        public void EnsureInitialized()
        {
            // WebView 初始化已在构造函数中启动
            // 如果还没完成，等它完成
            if (!_webViewReady && tabs.Count == 0)
            {
                // 重新尝试初始化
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
                btnMaximize.Text = "□";
            }
            else
            {
                normalWindowSize = this.Size;
                normalWindowLocation = this.Location;
                this.WindowState = FormWindowState.Maximized;
                isMaximized = true;
                btnMaximize.Text = "❐";
            }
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
                    int useDarkMode = 1;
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
                            // 确保窗口在屏幕内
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

        // ========== 加载面板居中（在标签页栏下方的内容区） ==========
        private void CenterLoadingPanel()
        {
            if (loadingPanel == null) return;

            int top = titleBar.Height + (tabStripPanel?.Height ?? 0);
            int bottom = statusStrip?.Height ?? 0;
            int areaHeight = Math.Max(0, this.ClientSize.Height - top - bottom);

            loadingPanel.Left = Math.Max(0, (this.ClientSize.Width - loadingPanel.Width) / 2);
            loadingPanel.Top = top + Math.Max(0, (areaHeight - loadingPanel.Height) / 2);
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

            // 应用真正退出时保存设置并清理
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
                    // 新建标签页
                    _ = AddTab(DEEPSEEK_WEB_URL, true);
                    return true;

                case Keys.Control | Keys.W:
                    // 有多个标签页时关闭当前页，否则隐藏窗口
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
                    // 切换到下一个标签页
                    if (tabs.Count > 1)
                    {
                        SwitchTab((activeTabIndex + 1) % tabs.Count);
                    }
                    return true;

                case Keys.Control | Keys.Shift | Keys.Tab:
                    // 切换到上一个标签页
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
                        loadingTimer.Stop();
                        loadingLabel.Text = "已取消加载";
                    }
                    return true;

                case Keys.Control | Keys.F:
                    // 打开开发者工具
                    if (ActiveTab?.WebView?.CoreWebView2 != null)
                    {
                        ActiveTab.WebView.CoreWebView2.OpenDevToolsWindow();
                    }
                    return true;

                case Keys.Alt | Keys.Left:
                    // 后退
                    if (ActiveTab?.WebView?.CoreWebView2 != null && ActiveTab.WebView.CoreWebView2.CanGoBack)
                    {
                        ActiveTab.WebView.CoreWebView2.GoBack();
                    }
                    return true;

                case Keys.Alt | Keys.Right:
                    // 前进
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

                    if (top && left)       m.Result = (IntPtr)HTTOPLEFT;
                    else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
                    else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
                    else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
                    else if (left)          m.Result = (IntPtr)HTLEFT;
                    else if (right)         m.Result = (IntPtr)HTRIGHT;
                    else if (top)           m.Result = (IntPtr)HTTOP;
                    else if (bottom)        m.Result = (IntPtr)HTBOTTOM;
                }
                return;
            }

            base.WndProc(ref m);
        }

        // ========== 右键菜单 (在标题栏) ==========
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right && e.Y <= titleBar.Height)
            {
                var contextMenu = new ContextMenuStrip();
                contextMenu.BackColor = Color.FromArgb(40, 40, 40);
                contextMenu.ForeColor = Color.White;

                var refreshItem = new ToolStripMenuItem("刷新 (F5)");
                refreshItem.Click += (s, args) =>
                {
                    if (ActiveTab?.WebView?.CoreWebView2 != null)
                        ActiveTab.WebView.CoreWebView2.Navigate(DEEPSEEK_WEB_URL);
                };

                var devToolsItem = new ToolStripMenuItem("开发者工具 (Ctrl+F)");
                devToolsItem.Click += (s, args) =>
                {
                    if (ActiveTab?.WebView?.CoreWebView2 != null)
                        ActiveTab.WebView.CoreWebView2.OpenDevToolsWindow();
                };

                var separator1 = new ToolStripMenuItem("-");

                var minimizeItem = new ToolStripMenuItem("最小化");
                minimizeItem.Click += (s, args) => this.WindowState = FormWindowState.Minimized;

                var toggleMaxItem = new ToolStripMenuItem(isMaximized ? "还原" : "最大化");
                toggleMaxItem.Click += (s, args) => ToggleMaximize();

                var separator2 = new ToolStripMenuItem("-");

                var aboutItem = new ToolStripMenuItem("关于 DeepSeek Desktop");
                aboutItem.Click += (s, args) => ShowAboutDialog();

                contextMenu.Items.Add(refreshItem);
                contextMenu.Items.Add(devToolsItem);
                contextMenu.Items.Add(separator1);
                contextMenu.Items.Add(minimizeItem);
                contextMenu.Items.Add(toggleMaxItem);
                contextMenu.Items.Add(separator2);
                contextMenu.Items.Add(aboutItem);

                contextMenu.Show(this, e.Location);
                return;
            }

            base.OnMouseClick(e);
        }

        // ========== 关于对话框 ==========
        private void ShowAboutDialog()
        {
            string message =
                "DeepSeek 桌面版 v1.0\n\n" +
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
