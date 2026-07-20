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
        private static readonly object _lock = new object();

        private static Image _cachedEmblem = null;

        /// <summary>
        /// 获取 DeepSeek 图标（缓存）
        /// </summary>
        public static Icon GetIcon()
        {
            if (_cachedIcon != null) return _cachedIcon;

            lock (_lock)
            {
                if (_cachedIcon != null) return _cachedIcon;

                try
                {
                    // 图标文件路径（与 exe 同目录）
                    string icoPath = Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,
                        "DeepSeek.ico"
                    );

                    if (File.Exists(icoPath))
                    {
                        _cachedIcon = new Icon(icoPath);
                    }
                    else
                    {
                        // 尝试从解决方案目录加载（开发环境）
                        icoPath = Path.Combine(
                            AppDomain.CurrentDomain.BaseDirectory,
                            @"..\..\..\DeepSeek.ico"
                        );
                        if (File.Exists(icoPath))
                        {
                            _cachedIcon = new Icon(icoPath);
                        }
                        else
                        {
                            return SystemIcons.Application;
                        }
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
    }
}
