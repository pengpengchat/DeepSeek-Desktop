using System;
using System.Reflection;

namespace WindowsFormsApp1
{
    /// <summary>
    /// 统一版本入口：从程序集元数据读取，避免界面各处硬编码版本号。
    /// 发布流水线（build.ps1 / release.yml）会同步 AssemblyInfo.cs 中的版本。
    /// </summary>
    internal static class AppVersion
    {
        public static string Raw
        {
            get
            {
                try
                {
                    var asm = Assembly.GetExecutingAssembly();
                    var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                    if (info != null && !string.IsNullOrWhiteSpace(info.InformationalVersion))
                    {
                        // 去掉可能的 +build metadata 后缀
                        return info.InformationalVersion.Split('+')[0].Trim();
                    }

                    var ver = asm.GetName().Version;
                    if (ver != null) return ver.ToString(3);
                }
                catch { }

                return "1.0.0";
            }
        }

        public static string Display
        {
            get { return "v" + Raw; }
        }
    }
}
