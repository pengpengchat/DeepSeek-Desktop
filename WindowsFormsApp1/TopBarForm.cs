using Microsoft.Win32;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>
    /// 桌面悬浮气泡（主窗体）。
    /// 渲染方式：WS_EX_LAYERED + UpdateLayeredWindow 逐像素 Alpha 合成。
    /// 不再使用 TransparencyKey / 子控件 / 窗口 Region：整颗气泡先绘制到一张 32bpp 预乘位图，
    /// 再整帧提交给 DWM 原子更新，因此悬停放大动画不会出现"先擦除再重绘"的闪烁，边缘也更平滑。
    /// 鼠标命中由 Windows 按 Alpha 通道判定：透明留白区域自动穿透，只有柔圆本体可交互。
    /// </summary>
    public class TopBarForm : Form
    {
        // ========== 尺寸 ==========
        private const int BUBBLE_SIZE = 56;                 // 柔圆直径
        private const int PAD = 12;                         // 透明画布留白（容纳放大到 1.06 与抗锯齿）
        private const int CANVAS = BUBBLE_SIZE + PAD * 2;   // 80
        private const int MARGIN = 20;
        private const string APP_NAME = "DeepSeek";
        private const string REGISTRY_PATH = @"Software\DeepSeekDesktop";
        private const int HOTKEY_ID = 1;

        // ========== 热键 ==========
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_WIN = 0x0008;
        private const int WM_HOTKEY = 0x0312;

        // ========== Win32 API ==========
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(
            IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int cx;
            public int cy;
            public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const byte AC_SRC_OVER = 0;
        private const byte AC_SRC_ALPHA = 1;
        private const int ULW_ALPHA = 0x00000002;

        // ========== 控件 ==========
        private Form1 mainForm;
        private BubbleTipForm bubbleTip;
        private Timer tipDelay;
        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private bool mainFormVisible = false;

        // ========== 分层窗口画布 ==========
        private Bitmap bubbleBitmap;

        // ========== 拖动 ==========
        private bool isDragging = false;
        private Point dragStartCursor;      // 按下时的屏幕光标位置
        private Point dragStartLocation;    // 按下时的窗口位置

        // ========== 颜色（对应设计规范 2.7 / 4.7：柔圆底 + 官方鲸鱼徽标） ==========
        private static readonly Color COLOR_SOFT = Color.FromArgb(0xEB, 0xEF, 0xFF);   // --brand-soft
        private static readonly Color COLOR_HOVER = Color.FromArgb(0xF5, 0xF7, 0xFF);
        private static readonly Color COLOR_PRESS = Color.FromArgb(0xDD, 0xE4, 0xFF);
        private static readonly Color COLOR_LOGO_INK = Color.FromArgb(0x57, 0x6B, 0xB2); // 官方墨色 #576BB2
        private static readonly Color COLOR_BORDER = Color.FromArgb(64, 77, 107, 254);   // 品牌色 25% 描边
        private static readonly Color COLOR_DOT = Color.FromArgb(0x4D, 0x6B, 0xFE);      // --brand 在线点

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
            this.Size = new Size(CANVAS, CANVAS);
            this.Cursor = Cursors.Hand;
            this.BackColor = COLOR_SOFT; // 仅作设计期底色；实际显示由 UpdateLayeredWindow 提供
            this.Icon = DeepSeekIcon.GetIcon();
            this.SetStyle(ControlStyles.UserPaint |
                          ControlStyles.AllPaintingInWmPaint |
                          ControlStyles.OptimizedDoubleBuffer, true);

            // 悬停动画计时器
            hoverTimer = new Timer { Interval = 20 };
            hoverTimer.Tick += HoverTimer_Tick;
        }

        /// <summary>分层窗口样式：逐像素 Alpha + 不抢焦点 + 不在任务栏/Alt+Tab 出现。</summary>
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        // 所有像素都由 UpdateLayeredWindow 提交，屏蔽 WinForms 自身的背景/绘制，避免任何擦除闪烁
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RenderBubble();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RenderBubble();
        }

        // ========== 浮动气泡 UI ==========
        private void InitializeBubble()
        {
            // ---- 悬停提示：自绘提示卡片 ----
            // 不使用系统 ToolTip（气球队列在异形顶层窗口上会反复触发 MouseEnter/MouseLeave）；
            // BubbleTipForm 不抢焦点、鼠标穿透，延迟 450ms 出现。
            bubbleTip = new BubbleTipForm();
            tipDelay = new Timer { Interval = 450 };
            tipDelay.Tick += TipDelay_Tick;

            // ---- 鼠标事件（气泡本体即窗口，无子控件） ----
            this.MouseDown += Bubble_MouseDown;
            this.MouseMove += Bubble_MouseMove;
            this.MouseUp += Bubble_MouseUp;
            this.MouseClick += Bubble_MouseClick;
            this.MouseEnter += OnBubbleMouseEnter;
            this.MouseLeave += OnBubbleMouseLeave;
            this.MouseCaptureChanged += (s, e) =>
            {
                if (!this.Capture)
                {
                    isPressed = false;
                    isDragging = false;
                    hoverTimer.Start();
                }
            };

            // ---- 系统托盘 ----
            InitializeTray();

            // ---- 屏幕变化 ----
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            ClampToScreen();
        }

        private void OnBubbleMouseEnter(object sender, EventArgs e)
        {
            isHovered = true;
            hoverTimer.Start();
            if (!isDragging && !isPressed && !tipDelay.Enabled)
            {
                tipDelay.Start();
            }
        }

        private void OnBubbleMouseLeave(object sender, EventArgs e)
        {
            // 拖动过程中光标短暂离开窗口不取消悬停态
            if (isDragging || isPressed) return;
            isHovered = false;
            hoverTimer.Start();
            TipHide();
        }

        // ========== 逐像素 Alpha 合成（核心修复：不再闪烁） ==========
        private void RenderBubble()
        {
            if (!IsHandleCreated) return;

            if (bubbleBitmap == null)
            {
                bubbleBitmap = new Bitmap(CANVAS, CANVAS, PixelFormat.Format32bppPArgb);
            }

            using (Graphics g = Graphics.FromImage(bubbleBitmap))
            {
                g.Clear(Color.FromArgb(0, 0, 0, 0));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                float cx = CANVAS / 2f;
                float cy = CANVAS / 2f;
                float s = hoverScale * pressScale;
                float drawSize = BUBBLE_SIZE * s;
                float ox = cx - drawSize / 2f;
                float oy = cy - drawSize / 2f;

                // ---- 柔圆底（--brand-soft）----
                Color bgColor = isPressed ? COLOR_PRESS : (isHovered ? COLOR_HOVER : COLOR_SOFT);
                using (var bgBrush = new SolidBrush(bgColor))
                {
                    g.FillEllipse(bgBrush, ox, oy, drawSize, drawSize);
                }

                // ---- 顶部柔光高光 ----
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(ox, oy, drawSize, drawSize);
                    using (var lg = new LinearGradientBrush(
                        new PointF(0f, oy), new PointF(0f, oy + drawSize),
                        Color.FromArgb(52, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                    {
                        g.FillPath(lg, path);
                    }
                }

                // ---- 外圈细描边（品牌色 25%）----
                using (var borderPen = new Pen(COLOR_BORDER, 1.2f))
                {
                    g.DrawEllipse(borderPen, ox + 0.6f, oy + 0.6f, drawSize - 1.2f, drawSize - 1.2f);
                }

                // ---- DeepSeek 官方原版鲸鱼徽标 ----
                float logoSize = drawSize * 0.60f;
                Gfx.Logo(g,
                    new RectangleF(cx - logoSize / 2f, cy - logoSize / 2f, logoSize, logoSize),
                    COLOR_LOGO_INK);

                // ---- 右下角在线指示点 ----
                // 白色外环 + 品牌蓝圆点。整体位置收在柔圆边缘以内（45° 方向、距圆心 0.25 倍直径），
                // 无需窗口 Region 裁切也不会溢出圆外。
                float d = 9f * s;
                float ring = 1.6f * s;
                float dcx = cx + drawSize * 0.25f;
                float dcy = cy + drawSize * 0.25f;
                using (var ringBrush = new SolidBrush(Color.White))
                {
                    g.FillEllipse(ringBrush, dcx - d / 2f - ring, dcy - d / 2f - ring, d + ring * 2f, d + ring * 2f);
                }
                using (var dotBrush = new SolidBrush(COLOR_DOT))
                {
                    g.FillEllipse(dotBrush, dcx - d / 2f, dcy - d / 2f, d, d);
                }
            }

            PushLayeredBitmap();
        }

        /// <summary>把当前画布整帧提交给分层窗口（单次原子更新，无中间态）。</summary>
        private void PushLayeredBitmap()
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = bubbleBitmap.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);

                SIZE size = new SIZE(bubbleBitmap.Width, bubbleBitmap.Height);
                POINT src = new POINT(0, 0);
                POINT dst = new POINT(this.Left, this.Top);
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = AC_SRC_OVER;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = AC_SRC_ALPHA;

                UpdateLayeredWindow(this.Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
            }
            catch { }
            finally
            {
                if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // ========== 悬停动画 ==========
        private void HoverTimer_Tick(object sender, EventArgs e)
        {
            float target = isHovered ? 1.06f : 1.0f;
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
            float pressTarget = isPressed ? 0.94f : 1.0f;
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

            RenderBubble();
        }

        // ========== 悬停提示卡片 ==========
        private void TipDelay_Tick(object sender, EventArgs e)
        {
            tipDelay.Stop();
            if (bubbleTip == null) return;
            if (!isHovered || isDragging || isPressed) return;
            if (trayMenu != null && trayMenu.Visible) return;

            // 用户正在操作其它窗口时不再弹出（避免提示卡在失焦的桌面上）
            Form active = Form.ActiveForm;
            if (active != null && active != this && active != mainForm) return;

            // 按"柔圆本体"定位提示，而不是含透明留白的窗口矩形
            var bubbleRect = new Rectangle(this.Left + PAD, this.Top + PAD, BUBBLE_SIZE, BUBBLE_SIZE);
            var workArea = Screen.FromControl(this).WorkingArea;
            bubbleTip.ShowNear(bubbleRect, workArea);
        }

        private void TipHide()
        {
            if (tipDelay != null) tipDelay.Stop();
            if (bubbleTip != null && bubbleTip.Visible) bubbleTip.Hide();
        }

        // ========== 鼠标事件（拖动 + 点击区分） ==========
        private void Bubble_MouseDown(object sender, MouseEventArgs e)
        {
            TipHide();
            if (e.Button == MouseButtons.Left)
            {
                isPressed = true;
                isDragging = false;
                dragStartCursor = Cursor.Position;
                dragStartLocation = this.Location;
                hoverTimer.Start();
                RenderBubble();
                this.Capture = true;
            }
        }

        private void Bubble_MouseMove(object sender, MouseEventArgs e)
        {
            if (!isPressed) return;

            Point cur = Cursor.Position;
            int dx = cur.X - dragStartCursor.X;
            int dy = cur.Y - dragStartCursor.Y;

            if (!isDragging && (Math.Abs(dx) > 3 || Math.Abs(dy) > 3))
            {
                isDragging = true;
                TipHide();
            }

            if (isDragging)
            {
                Point target = new Point(dragStartLocation.X + dx, dragStartLocation.Y + dy);
                if (target != this.Location)
                {
                    this.Location = target;
                }
            }
        }

        private void Bubble_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !isPressed) return;

            bool wasDrag = isDragging;
            isPressed = false;
            isDragging = false;
            this.Capture = false;
            hoverTimer.Start();

            if (!wasDrag)
            {
                // 几乎没移动 → 视为点击
                ToggleMainForm();
            }
            else
            {
                ClampToScreen();
                SavePosition();
            }
            RenderBubble();
        }

        private void Bubble_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                TipHide();
                ShowContextMenu(e.Location);
            }
        }

        // ========== 限制在屏幕内 ==========
        private void ClampToScreen()
        {
            Point center = new Point(this.Left + CANVAS / 2, this.Top + CANVAS / 2);
            var area = Screen.FromPoint(center).WorkingArea;
            int x = Math.Max(area.Left - PAD, Math.Min(this.Left, area.Right - BUBBLE_SIZE - PAD));
            int y = Math.Max(area.Top - PAD, Math.Min(this.Top, area.Bottom - BUBBLE_SIZE - PAD));
            if (x != this.Left || y != this.Top)
            {
                this.Location = new Point(x, y);
            }
        }

        // ========== 位置保存/加载（记录的是柔圆本体左上角） ==========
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
                                this.Location = new Point(x - PAD, y - PAD);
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
                primary.Right - BUBBLE_SIZE - MARGIN - PAD,
                primary.Bottom - BUBBLE_SIZE - MARGIN - PAD);
        }

        private void SavePosition()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_PATH))
                {
                    key.SetValue("BubbleX", this.Left + PAD, RegistryValueKind.DWord);
                    key.SetValue("BubbleY", this.Top + PAD, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        // ========== 系统托盘 ==========
        private void InitializeTray()
        {
            trayMenu = new ContextMenuStrip();
            MenuStyler.Apply(trayMenu);

            var showItem = MenuStyler.Item("打开 DeepSeek", (s, e) => ShowMainForm());
            var hotkeyItem = MenuStyler.Item("快捷键设置…", (s, e) => ShowHotkeySettings());
            var aboutItem = MenuStyler.Item("关于", (s, e) => ShowAboutDialog());
            var exitItem = MenuStyler.Item("退出", (s, e) => ExitApplication());
            exitItem.ForeColor = Color.FromArgb(0xE3, 0x5D, 0x5D);

            trayMenu.Items.Add(showItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(hotkeyItem);
            trayMenu.Items.Add(aboutItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(exitItem);

            trayIcon = new NotifyIcon
            {
                Icon = DeepSeekIcon.GetTrayIcon(),
                Text = "DeepSeek 桌面版 | " + GlobalHotkeyHint() + " 呼出",
                ContextMenuStrip = trayMenu,
                Visible = true
            };
            trayIcon.DoubleClick += (s, e) => ShowMainForm();
        }

        // ========== 右键菜单（气泡位置） ==========
        private void ShowContextMenu(Point location)
        {
            var menu = new ContextMenuStrip();
            MenuStyler.Apply(menu);

            var toggleItem = MenuStyler.Item(mainFormVisible ? "隐藏窗口" : "显示窗口", (s, e) => ToggleMainForm());
            toggleItem.Font = new Font(UiFonts.Menu, FontStyle.Bold);

            var hotkeyItem = MenuStyler.Item("快捷键设置…", (s, e) => ShowHotkeySettings());
            var aboutItem = MenuStyler.Item("关于 DeepSeek Desktop", (s, e) => ShowAboutDialog());
            var exitItem = MenuStyler.Item("退出", (s, e) => ExitApplication());
            exitItem.ForeColor = Color.FromArgb(0xE3, 0x5D, 0x5D);

            menu.Items.Add(toggleItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(hotkeyItem);
            menu.Items.Add(aboutItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            menu.Show(this, location);
        }

        private void ShowHotkeySettings()
        {
            TipHide();
            using (var dlg = new HotkeySettingsForm(this))
            {
                dlg.ShowDialog(this);
            }
            UpdateTrayText();
        }

        // ========== 全局热键（读取可自定义配置） ==========
        public Keys CurrentGlobalHotkey
        {
            get { return HotkeyManager.Get(HotkeyAction.ToggleWindow); }
        }

        private void RegisterHotKeyInternal()
        {
            try
            {
                uint mod;
                uint vk;
                ToWin32Hotkey(HotkeyManager.Get(HotkeyAction.ToggleWindow), out mod, out vk);
                if (vk != 0) RegisterHotKey(this.Handle, HOTKEY_ID, mod, vk);
            }
            catch { }
        }

        /// <summary>
        /// 探测组合键能否被本进程注册为全局热键（用于冲突提醒）。
        /// 探测期间临时注销当前热键，结束后立即恢复。
        /// </summary>
        public bool ProbeGlobalHotkey(Keys keys)
        {
            if (!IsHandleCreated) return true;
            uint mod, vk;
            ToWin32Hotkey(keys, out mod, out vk);
            if (vk == 0) return false;
            try
            {
                UnregisterHotKey(this.Handle, HOTKEY_ID);
                bool ok = RegisterHotKey(this.Handle, HOTKEY_ID, mod, vk);
                if (!ok) RegisterHotKeyInternal();
                return ok;
            }
            catch { RegisterHotKeyInternal(); return false; }
        }

        /// <summary>应用新的全局热键；若被其它程序占用则保持旧热键并返回 occupied = true。</summary>
        public bool ApplyGlobalHotkey(Keys keys, out bool occupied)
        {
            occupied = false;
            if (!IsHandleCreated) return true;
            uint mod, vk;
            ToWin32Hotkey(keys, out mod, out vk);
            if (vk == 0) { occupied = true; return false; }
            try
            {
                UnregisterHotKey(this.Handle, HOTKEY_ID);
                if (RegisterHotKey(this.Handle, HOTKEY_ID, mod, vk))
                {
                    UpdateTrayText();
                    return true;
                }
                occupied = Marshal.GetLastWin32Error() == 1408; // ERROR_HOTKEY_ALREADY_REGISTERED
                RegisterHotKeyInternal();
                return false;
            }
            catch { RegisterHotKeyInternal(); occupied = true; return false; }
        }

        private static void ToWin32Hotkey(Keys keys, out uint mod, out uint vk)
        {
            mod = 0;
            if ((keys & Keys.Control) != 0) mod |= MOD_CONTROL;
            if ((keys & Keys.Alt) != 0) mod |= MOD_ALT;
            if ((keys & Keys.Shift) != 0) mod |= MOD_SHIFT;
            Keys code = keys & Keys.KeyCode;
            if (code == Keys.LWin || code == Keys.RWin) { mod |= MOD_WIN; code = Keys.None; }
            vk = (uint)code;
        }

        private string GlobalHotkeyHint()
        {
            return HotkeyManager.Format(HotkeyManager.Get(HotkeyAction.ToggleWindow));
        }

        private void UpdateTrayText()
        {
            if (trayIcon != null)
                trayIcon.Text = "DeepSeek 桌面版 | " + GlobalHotkeyHint() + " 呼出";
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
                "DeepSeek 桌面版 " + AppVersion.Display + "\n\n" +
                "🟦 浮动气泡常驻桌面\n" +
                "⌨️ " + GlobalHotkeyHint() + " 快速呼出（可在设置中修改）\n" +
                "🖱 拖动气泡调整位置\n\n" +
                "基于 WebView2 · 为 Windows 优化\n\n" +
                "操作：\n" +
                "  左键点击气泡 - 切换窗口\n" +
                "  右键点击气泡 - 快捷菜单 / 快捷键设置\n" +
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
                TipHide();
                if (bubbleTip != null && !bubbleTip.IsDisposed) bubbleTip.Close();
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

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            if (bubbleBitmap != null)
            {
                try { bubbleBitmap.Dispose(); } catch { }
                bubbleBitmap = null;
            }
            base.OnFormClosed(e);
        }
    }
}
