using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>
    /// 加载 DeepSeek 官方图标
    /// </summary>
    public static class DeepSeekIcon
    {
        private static Icon _cachedIcon = null;
        private static Icon _cachedTrayIcon = null;
        private static readonly object _lock = new object();

        private static Image _cachedEmblem = null;
        private static Image _cachedLogo = null;

        /// <summary>定位多尺寸 ICO（与 exe 同目录优先，其次解决方案根目录）。</summary>
        private static string FindIcoPath()
        {
            string icoPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "DeepSeek.ico"
            );
            if (File.Exists(icoPath)) return icoPath;

            // 尝试从解决方案目录加载（开发环境）
            icoPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\DeepSeek.ico"
            );
            if (File.Exists(icoPath)) return icoPath;

            return null;
        }

        /// <summary>
        /// 获取 DeepSeek 图标（缓存）—— 用于窗口图标（标题栏 / Alt+Tab）。
        /// 图标文件为品牌蓝渐变圆角方形 + 白色官方鲸鱼的多尺寸 ICO（16~256）。
        /// </summary>
        public static Icon GetIcon()
        {
            if (_cachedIcon != null) return _cachedIcon;

            lock (_lock)
            {
                if (_cachedIcon != null) return _cachedIcon;

                try
                {
                    string icoPath = FindIcoPath();
                    if (icoPath != null)
                    {
                        _cachedIcon = new Icon(icoPath);
                    }
                    else
                    {
                        return SystemIcons.Application;
                    }
                }
                catch
                {
                    return SystemIcons.Application;
                }

                return _cachedIcon;
            }
        }

        /// <summary>
        /// 获取托盘图标（缓存）：按系统托盘小图标尺寸（随 DPI 为 16/20/24/32px）
        /// 从多尺寸 ICO 中选出精确的一帧，避免 32px 帧被任务栏缩小后发虚。
        /// </summary>
        public static Icon GetTrayIcon()
        {
            if (_cachedTrayIcon != null) return _cachedTrayIcon;

            lock (_lock)
            {
                if (_cachedTrayIcon != null) return _cachedTrayIcon;

                try
                {
                    string icoPath = FindIcoPath();
                    if (icoPath != null)
                    {
                        Size small = SystemInformation.SmallIconSize;
                        _cachedTrayIcon = new Icon(icoPath, small);
                    }
                }
                catch { }

                if (_cachedTrayIcon == null)
                {
                    _cachedTrayIcon = GetIcon();
                }

                return _cachedTrayIcon;
            }
        }

        /// <summary>
        /// 获取 DeepSeek 标志图片（缓存）
        /// </summary>
        public static Image GetEmblemImage()
        {
            if (_cachedEmblem != null) return _cachedEmblem;

            lock (_lock)
            {
                if (_cachedEmblem != null) return _cachedEmblem;

                try
                {
                    string pngPath = Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,
                        "DeepSeek-Emblem.png"
                    );

                    if (File.Exists(pngPath))
                    {
                        _cachedEmblem = Image.FromFile(pngPath);
                    }
                    else
                    {
                        pngPath = Path.Combine(
                            AppDomain.CurrentDomain.BaseDirectory,
                            @"..\..\..\DeepSeek-Emblem.png"
                        );
                        if (File.Exists(pngPath))
                        {
                            _cachedEmblem = Image.FromFile(pngPath);
                        }
                    }
                }
                catch { }

                return _cachedEmblem;
            }
        }

        /// <summary>
        /// 获取 DeepSeek 官方原版鲸鱼徽标（裁切净版 deepseek-logo.png，512×512 透明底）。
        /// 优先使用与 exe 同目录的资源，其次回退到仓库内的 design/assets 目录；
        /// 若都不存在则回退到原始 DeepSeek-Emblem.png。详见设计规范 2.7。
        /// </summary>
        public static Image GetLogoImage()
        {
            if (_cachedLogo != null) return _cachedLogo;

            lock (_lock)
            {
                if (_cachedLogo != null) return _cachedLogo;

                try
                {
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string[] candidates =
                    {
                        Path.Combine(baseDir, "deepseek-logo.png"),
                        Path.Combine(baseDir, @"..\..\..\design\assets\deepseek-logo.png")
                    };

                    for (int i = 0; i < candidates.Length; i++)
                    {
                        if (File.Exists(candidates[i]))
                        {
                            _cachedLogo = Image.FromFile(candidates[i]);
                            return _cachedLogo;
                        }
                    }
                }
                catch { }

                // 回退：原始官方徽标（1200×675，带留白）
                return GetEmblemImage();
            }
        }
    }
}
