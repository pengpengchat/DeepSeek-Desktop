using Microsoft.Win32;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    public class TopBarForm : Form
    {
        // ========== 常量 ==========
        private const int BUBBLE_SIZE = 52;
        private const int MARGIN = 20;
        private const string APP_NAME = "DeepSeek";
        private const string REGISTRY_PATH = @"Software\DeepSeekDesktop";
        private const int HOTKEY_ID = 1;

        // ========== 热键 ==========
        private const uint MOD_ALT = 0x0001;
        private const uint VK_SPACE = 0x20;
        private const int WM_HOTKEY = 0x0312;

        // ========== Win32 API ==========
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND_SMALL = 4;

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int leftWidth, rightWidth, topHeight, bottomHeight;
            public MARGINS(int left, int right, int top, int bottom)
            { leftWidth = left; rightWidth = right; topHeight = top; bottomHeight = bottom; }
        }

        // ========== 控件 ==========
        private Form1 mainForm;
        private Panel bubblePanel;
        private PictureBox iconPicture;
        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private bool mainFormVisible = false;

        // ========== 拖动 ==========
        private bool isDragging = false;
        private Point dragStart;

        // ========== 颜色 ==========
        private static readonly Color COLOR_NORMAL = Color.FromArgb(45, 45, 51);
        private static readonly Color COLOR_HOVER = Color.FromArgb(58, 58, 66);
        private static readonly Color COLOR_PRESS = Color.FromArgb(38, 38, 46);
        private static readonly Color COLOR_ACCENT = Color.FromArgb(79, 139, 255);
        private static readonly Color COLOR_SHADOW = Color.FromArgb(60, 0, 0, 0);

        // ========== 悬停/点击动画状态 ==========
        private Timer hoverTimer;
        private float hoverScale = 1.0f;
        private float pressScale = 1.0f;
        private bool isHovered = false;
        private bool isPressed = false;

        // ========== 构造函数 ==========
        public TopBarForm(Form1 main)
        {
            mainForm = main;
            mainFormVisible = false;

            // 必须在 InitializeComponent 之前注册 HandleCreated
            // 因为 InitializeComponent 会访问 this.Handle 触发 HandleCreated
            this.HandleCreated += (s, e) => RegisterHotKeyInternal();

            InitializeComponent();
            InitializeBubble();
            LoadPosition();

            mainForm.FormClosed += (s, e) => { mainFormVisible = false; };
        }

        // ========== 初始化 ==========
        private void InitializeComponent()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.StartPosition = FormStartPosition.Manual;
            this.Text = APP_NAME;
            this.Size = new Size(BUBBLE_SIZE, BUBBLE_SIZE);
            this.MinimumSize = this.Size;
            this.MaximumSize = this.Size;
            this.BackColor = Color.Black;
            this.TransparencyKey = Color.Black; // 黑色做透明色
            this.Icon = DeepSeekIcon.GetIcon();
            this.SetStyle(ControlStyles.AllPaintingInWmPaint |
                          ControlStyles.UserPaint |
                          ControlStyles.OptimizedDoubleBuffer |
                          ControlStyles.ResizeRedraw, true);

            // 让窗口不抢焦点
            int exStyle = GetWindowLong(this.Handle, GWL_EXSTYLE);
            SetWindowLong(this.Handle, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

            // 应用深色模式 + 圆角
            try
            {
                int useDark = 1;
                DwmSetWindowAttribute(this.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
                int corner = DWMWCP_ROUND_SMALL;
                DwmSetWindowAttribute(this.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
            }
            catch { }

            // 悬停动画计时器
            hoverTimer = new Timer { Interval = 20 };
            hoverTimer.Tick += HoverTimer_Tick;
        }

        // ========== 浮动气泡 UI ==========
        private void InitializeBubble()
        {
            // ---- 气泡面板 ----
            bubblePanel = new Panel
            {
                Size = new Size(BUBBLE_SIZE, BUBBLE_SIZE),
                Location = new Point(0, 0),
                BackColor = COLOR_NORMAL,
                Cursor = Cursors.Hand
            };
            bubblePanel.Paint += BubblePanel_Paint;

            // ---- 图标（必须先创建，后续控件可能引用它） ----
            iconPicture = new PictureBox
            {
                Image = DeepSeekIcon.GetEmblemImage(),
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(BUBBLE_SIZE, BUBBLE_SIZE),
                Location = new Point(0, 0),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };

            // ---- 工具提示（Alt+Space 提示） ----
            var toolTip = new ToolTip
            {
                ShowAlways = true,
                AutoPopDelay = 5000,
                InitialDelay = 300,
                ReshowDelay = 200,
                ToolTipTitle = "DeepSeek 桌面版",
                IsBalloon = true
            };
            toolTip.SetToolTip(bubblePanel, "Alt+Space 快速呼出\n左键点击切换窗口\n右键点击打开菜单\n拖动可调整位置");

            // ---- 事件 ----
            bubblePanel.MouseDown += Bubble_MouseDown;
            bubblePanel.MouseMove += Bubble_MouseMove;
            bubblePanel.MouseUp += Bubble_MouseUp;
            bubblePanel.MouseClick += Bubble_MouseClick;
            bubblePanel.MouseEnter += (s, e) => { isHovered = true; hoverTimer.Start(); };
            bubblePanel.MouseLeave += (s, e) => { isHovered = false; hoverTimer.Start(); };

            iconPicture.MouseDown += Bubble_MouseDown;
            iconPicture.MouseMove += Bubble_MouseMove;
            iconPicture.MouseUp += Bubble_MouseUp;
            iconPicture.MouseClick += Bubble_MouseClick;
            iconPicture.MouseEnter += (s, e) => { isHovered = true; hoverTimer.Start(); };
            iconPicture.MouseLeave += (s, e) => { isHovered = false; hoverTimer.Start(); };

            // ---- 组装 ----
            bubblePanel.Controls.Add(iconPicture);
            this.Controls.Add(bubblePanel);

            // 设置圆形区域
            SetCircularRegion();

            // ---- 系统托盘 ----
            InitializeTray();

            // ---- 屏幕变化 ----
            SystemEvents.DisplaySettingsChanged += (s, e) => ClampToScreen();
        }

        private void SetCircularRegion()
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(0, 0, BUBBLE_SIZE, BUBBLE_SIZE);
                this.Region = new Region(path);
            }
        }

        // ========== 绘制气泡 ==========
        private void BubblePanel_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            int size = BUBBLE_SIZE;
            float s = hoverScale * pressScale;
            float offset = (size - size * s) / 2f;
            float drawSize = size * s;

            // ---- 阴影 ----
            using (var shadowPath = new GraphicsPath())
            {
                shadowPath.AddEllipse(offset + 2, offset + 3, drawSize, drawSize);
                using (var shadowBrush = new PathGradientBrush(shadowPath))
                {
                    shadowBrush.CenterColor = Color.FromArgb(40, 0, 0, 0);
                    shadowBrush.SurroundColors = new[] { Color.Transparent };
                    g.FillEllipse(shadowBrush, offset + 2, offset + 3, drawSize, drawSize);
                }
            }

            // ---- 主圆 ----
            Color bgColor = isPressed ? COLOR_PRESS : (isHovered ? COLOR_HOVER : COLOR_NORMAL);
            using (var bgBrush = new SolidBrush(bgColor))
            {
                g.FillEllipse(bgBrush, offset, offset, drawSize, drawSize);
            }

            // ---- 底部光晕（玻璃质感） ----
            using (var glowPath = new GraphicsPath())
            {
                glowPath.AddEllipse(offset + 4, offset + 4, drawSize - 8, drawSize / 2);
                using (var glowBrush = new LinearGradientBrush(
                    new PointF(0, offset + 4), new PointF(0, offset + drawSize / 2),
                    Color.FromArgb(60, 255, 255, 255), Color.Transparent))
                {
                    g.FillEllipse(glowBrush, offset + 4, offset + 4, drawSize - 8, drawSize / 2 - 2);
                }
            }

            // ---- 边框 ----
            using (var borderPen = new Pen(Color.FromArgb(80, 255, 255, 255), 1f))
            {
                g.DrawEllipse(borderPen, offset, offset, drawSize, drawSize);
            }

            // ---- 内圈光晕（玻璃质感） ----
            float glowInset = drawSize * 0.08f;
            using (var innerGlowPath = new GraphicsPath())
            {
                innerGlowPath.AddEllipse(offset + glowInset, offset + glowInset, drawSize - glowInset * 2, drawSize - glowInset * 2);
                using (var innerBrush = new PathGradientBrush(innerGlowPath))
                {
                    innerBrush.CenterColor = Color.FromArgb(24, 79, 139, 255);
                    innerBrush.SurroundColors = new[] { Color.Transparent };
                    g.FillEllipse(innerBrush, offset + glowInset, offset + glowInset, drawSize - glowInset * 2, drawSize - glowInset * 2);
                }
            }

            // ---- DeepSeek 标志图标 ----
            float iconSize = drawSize * 0.55f;
            var emblem = DeepSeekIcon.GetEmblemImage();
            if (emblem != null)
            {
                g.DrawImage(emblem,
                    offset + (drawSize - iconSize) / 2f,
                    offset + (drawSize - iconSize) / 2f,
                    iconSize, iconSize);
            }

            // ---- 底部小蓝点（在线指示） ----
            using (var dotBrush = new SolidBrush(COLOR_ACCENT))
            {
                g.FillEllipse(dotBrush, size - 14, size - 14, 8, 8);
            }
        }

        // ========== 悬停动画 ==========
        private void HoverTimer_Tick(object sender, EventArgs e)
        {
            float target = isHovered ? 1.08f : 1.0f;
            float speed = 0.04f;
            bool animating = false;

            if (Math.Abs(hoverScale - target) > 0.005f)
            {
                hoverScale += (target - hoverScale) * speed;
                animating = true;
            }
            else
            {
                hoverScale = target;
            }

            // 点击回弹动画
            float pressTarget = isPressed ? 0.92f : 1.0f;
            float pressSpeed = isPressed ? 0.12f : 0.08f;
            if (Math.Abs(pressScale - pressTarget) > 0.005f)
            {
                pressScale += (pressTarget - pressScale) * pressSpeed;
                animating = true;
            }
            else
            {
                pressScale = pressTarget;
            }

            if (!animating)
                hoverTimer.Stop();

            bubblePanel.Invalidate();
        }

        // ========== 鼠标事件（拖动 + 点击区分） ==========
        private void Bubble_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                isDragging = true;
                isPressed = true;
                dragStart = e.Location;
                hoverTimer.Start();
                bubblePanel.Invalidate();
            }
        }

        private void Bubble_MouseMove(object sender, MouseEventArgs e)
        {
            if (isDragging)
            {
                int dx = e.X - dragStart.X;
                int dy = e.Y - dragStart.Y;
                if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3)
                {
                    this.Location = new Point(this.Left + dx, this.Top + dy);
                }
            }
        }

        private void Bubble_MouseUp(object sender, MouseEventArgs e)
        {
            if (isDragging && e.Button == MouseButtons.Left)
            {
                isDragging = false;
                isPressed = false;
                hoverTimer.Start();

                // 几乎没移动 → 视为点击
                if (Math.Abs(e.X - dragStart.X) <= 5 && Math.Abs(e.Y - dragStart.Y) <= 5)
                {
                    ToggleMainForm();
                }
                else
                {
                    ClampToScreen();
                    SavePosition();
                }
                bubblePanel.Invalidate();
            }
        }

        private void Bubble_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                ShowContextMenu(e.Location);
            }
        }

        // ========== 限制在屏幕内 ==========
        private void ClampToScreen()
        {
            var screen = Screen.FromPoint(this.Location).WorkingArea;
            int x = Math.Max(screen.Left, Math.Min(this.Left, screen.Right - BUBBLE_SIZE));
            int y = Math.Max(screen.Top, Math.Min(this.Top, screen.Bottom - BUBBLE_SIZE));
            this.Location = new Point(x, y);
        }

        // ========== 位置保存/加载 ==========
        private void LoadPosition()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(REGISTRY_PATH, false))
                {
                    if (key != null)
                    {
                        int x = (int)key.GetValue("BubbleX", -1);
                        int y = (int)key.GetValue("BubbleY", -1);
                        if (x >= 0 && y >= 0)
                        {
                            bool onScreen = false;
                            foreach (var screen in Screen.AllScreens)
                            {
                                var area = screen.WorkingArea;
                                if (x >= area.Left - 20 && x <= area.Right - BUBBLE_SIZE + 20 &&
                                    y >= area.Top - 20 && y <= area.Bottom - BUBBLE_SIZE + 20)
                                {
                                    onScreen = true; break;
                                }
                            }
                            if (onScreen)
                            {
                                this.Location = new Point(x, y);
                                return;
                            }
                        }
                    }
                }
            }
            catch { }

            // 默认右下角
            var primary = Screen.PrimaryScreen.WorkingArea;
            this.Location = new Point(
                primary.Right - BUBBLE_SIZE - MARGIN,
                primary.Bottom - BUBBLE_SIZE - MARGIN);
        }

        private void SavePosition()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_PATH))
                {
                    key.SetValue("BubbleX", this.Location.X, RegistryValueKind.DWord);
                    key.SetValue("BubbleY", this.Location.Y, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        // ========== 系统托盘 ==========
        private void InitializeTray()
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.BackColor = Color.FromArgb(40, 40, 40);
            trayMenu.ForeColor = Color.White;

            var showItem = new ToolStripMenuItem("打开 DeepSeek");
            showItem.Click += (s, e) => ShowMainForm();

            var separator1 = new ToolStripMenuItem("-");

            var aboutItem = new ToolStripMenuItem("关于");
            aboutItem.Click += (s, e) => ShowAboutDialog();

            var separator2 = new ToolStripMenuItem("-");

            var exitItem = new ToolStripMenuItem("退出");
            exitItem.ForeColor = Color.FromArgb(255, 120, 120);
            exitItem.Click += (s, e) => ExitApplication();

            trayMenu.Items.Add(showItem);
            trayMenu.Items.Add(separator1);
            trayMenu.Items.Add(aboutItem);
            trayMenu.Items.Add(separator2);
            trayMenu.Items.Add(exitItem);

            trayIcon = new NotifyIcon
            {
                Icon = DeepSeekIcon.GetIcon(),
                Text = "DeepSeek 桌面版 | 点击气泡或 Alt+Space",
                ContextMenuStrip = trayMenu,
                Visible = true
            };
            trayIcon.DoubleClick += (s, e) => ShowMainForm();
        }

        // ========== 右键菜单（气泡位置） ==========
        private void ShowContextMenu(Point location)
        {
            var menu = new ContextMenuStrip();
            menu.BackColor = Color.FromArgb(40, 40, 40);
            menu.ForeColor = Color.White;
            menu.ShowImageMargin = false;

            var toggleItem = new ToolStripMenuItem(mainFormVisible ? "隐藏窗口" : "显示窗口");
            toggleItem.Click += (s, e) => ToggleMainForm();
            toggleItem.Font = new Font("Segoe UI", 9F, FontStyle.Bold);

            var separator1 = new ToolStripMenuItem("-");

            var aboutItem = new ToolStripMenuItem("关于 DeepSeek Desktop");
            aboutItem.Click += (s, e) => ShowAboutDialog();

            var separator2 = new ToolStripMenuItem("-");

            var exitItem = new ToolStripMenuItem("退出");
            exitItem.ForeColor = Color.FromArgb(255, 120, 120);
            exitItem.Click += (s, e) => ExitApplication();

            menu.Items.Add(toggleItem);
            menu.Items.Add(separator1);
            menu.Items.Add(aboutItem);
            menu.Items.Add(separator2);
            menu.Items.Add(exitItem);

            menu.Show(this, location);
        }

        // ========== 全局热键 ==========
        private void RegisterHotKeyInternal()
        {
            try
            {
                RegisterHotKey(this.Handle, HOTKEY_ID, MOD_ALT, VK_SPACE);
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                ToggleMainForm();
                return;
            }
            base.WndProc(ref m);
        }

        // ========== 切换主窗口 ==========
        private void ToggleMainForm()
        {
            if (mainFormVisible && mainForm.Visible)
                HideMainForm();
            else
                ShowMainForm();
        }

        private void ShowMainForm()
        {
            if (mainForm == null || mainForm.IsDisposed) return;

            mainForm.EnsureInitialized();

            var screen = Screen.FromPoint(this.Location).WorkingArea;
            int w = Math.Min(1100, screen.Width - 40);
            int h = Math.Min(750, screen.Height - 40);
            int x = screen.Left + (screen.Width - w) / 2;
            int y = screen.Top + (screen.Height - h) / 2;

            mainForm.StartPosition = FormStartPosition.Manual;
            mainForm.Location = new Point(x, y);
            mainForm.Size = new Size(w, h);

            mainForm.Show();
            mainForm.Activate();
            mainForm.BringToFront();
            mainFormVisible = true;
        }

        private void HideMainForm()
        {
            if (mainForm == null || mainForm.IsDisposed) return;
            mainForm.Hide();
            mainFormVisible = false;
        }

        // ========== 关于 ==========
        private void ShowAboutDialog()
        {
            string msg =
                "DeepSeek 桌面版 v1.0\n\n" +
                "🟦 浮动气泡常驻桌面\n" +
                "⌨️ Alt+Space 快速呼出\n" +
                "🖱 拖动气泡调整位置\n\n" +
                "基于 WebView2 · 为 Windows 优化\n\n" +
                "快捷键：\n" +
                "  Alt+Space   - 显示/隐藏窗口\n" +
                "  左键点击气泡 - 切换窗口\n" +
                "  右键点击气泡 - 快捷菜单\n" +
                "  拖拽气泡     - 调整位置";

            MessageBox.Show(msg, "关于 DeepSeek Desktop",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ========== 退出 ==========
        private void ExitApplication()
        {
            try
            {
                SavePosition();
                trayIcon.Visible = false;
                trayIcon.Dispose();
                UnregisterHotKey(this.Handle, HOTKEY_ID);
                if (mainForm != null && !mainForm.IsDisposed)
                {
                    mainForm.SaveSettingsBeforeExit();
                    mainForm.Close();
                }
                Application.Exit();
            }
            catch
            {
                Environment.Exit(0);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                this.Hide();
                return;
            }
            ExitApplication();
            base.OnFormClosing(e);
        }
    }
}
