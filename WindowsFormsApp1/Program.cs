using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    static class Program
    {
        private static Mutex mutex = null;

        /// <summary>
        /// 应用程序的主入口点。
        /// </summary>
        [STAThread]
        static void Main()
        {
            // 单实例检查
            string mutexName = "DeepSeekDesktopSingleInstance";

            try
            {
                mutex = new Mutex(true, mutexName, out bool createdNew);

                if (!createdNew)
                {
                    ActivateExistingInstance();
                    return;
                }
            }
            catch
            {
                // Mutex 创建失败，继续运行
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            // 全局异常处理
            Application.ThreadException += (sender, args) =>
            {
                ShowError("应用程序错误", args.Exception);
            };

            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
            {
                ShowError("未处理的异常", args.ExceptionObject as Exception);
            };

            try
            {
                // ---- 双窗体架构 ----
                // 先创建主窗口（隐式初始化 WebView2，但不显示）
                var mainForm = new Form1();

                // 创建顶栏（传入主窗口引用），顶栏作为主窗体运行
                var topBar = new TopBarForm(mainForm);
                mainForm.TopBar = topBar;

                // 运行顶栏（Application.Run 以顶栏为主窗体）
                Application.Run(topBar);
            }
            catch (Exception ex)
            {
                ShowError("启动失败", ex);
            }
            finally
            {
                if (mutex != null)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                    mutex.Dispose();
                }
            }
        }

        /// <summary>
        /// 激活已存在的实例
        /// </summary>
        private static void ActivateExistingInstance()
        {
            try
            {
                var currentProcess = Process.GetCurrentProcess();
                var processes = Process.GetProcessesByName(currentProcess.ProcessName)
                    .Where(p => p.Id != currentProcess.Id)
                    .ToList();

                foreach (var process in processes)
                {
                    IntPtr mainWindow = process.MainWindowHandle;
                    if (mainWindow != IntPtr.Zero)
                    {
                        ShowWindow(mainWindow, SW_RESTORE);
                        SetForegroundWindow(mainWindow);
                        FlashWindow(mainWindow, true);
                        return;
                    }
                }

                MessageBox.Show(
                    "DeepSeek 桌面版已经在运行。\n请检查屏幕顶部的顶栏或系统托盘。",
                    "DeepSeek Desktop",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
            }
            catch
            {
                // 静默失败
            }
        }

        /// <summary>
        /// 崩溃日志目录：%LOCALAPPDATA%\DeepSeekDesktop\logs
        /// </summary>
        private static string LogDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DeepSeekDesktop", "logs");
            }
        }

        /// <summary>
        /// 将异常写入本地日志，便于用户反馈与远程排障；失败时返回 null。
        /// </summary>
        private static string WriteCrashLog(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                string file = Path.Combine(
                    LogDirectory,
                    "crash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");

                var sb = new StringBuilder();
                sb.AppendLine("DeepSeek Desktop " + AppVersion.Display);
                sb.AppendLine("Time: " + DateTime.Now.ToString("o"));
                sb.AppendLine("OS: " + Environment.OSVersion);
                sb.AppendLine("CLR: " + Environment.Version);
                sb.AppendLine("Exception: " + ex);
                File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
                return file;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 显示错误信息并落盘崩溃日志
        /// </summary>
        private static void ShowError(string title, Exception ex)
        {
            if (ex == null) return;

            string logPath = WriteCrashLog(ex);
            string message = $"发生了一个错误：\n\n{ex.Message}\n\n" +
                             $"详细信息：\n{ex.StackTrace}";

            if (!string.IsNullOrEmpty(logPath))
            {
                message += $"\n\n错误日志已保存：\n{logPath}";
            }

            try
            {
                MessageBox.Show(
                    message,
                    title,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
            catch
            {
                // 最后的 fallback
            }
        }

        // ========== Win32 API ==========
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool FlashWindow(IntPtr hWnd, bool bInvert);

        private const int SW_RESTORE = 9;
    }
}
