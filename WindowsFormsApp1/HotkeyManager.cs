using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>可自定义的快捷键动作标识。</summary>
    public enum HotkeyAction
    {
        ToggleWindow,
        NewTab,
        CloseTabOrHide,
        NextTab,
        PrevTab,
        Refresh,
        Reload,
        ToggleMaximize,
        StopLoading,
        DevTools,
        Back,
        Forward,
        Quit,
        ToggleTheme,
        OpenSettings
    }

    /// <summary>单个快捷键动作的描述与默认值。</summary>
    public sealed class HotkeyDef
    {
        public HotkeyAction Id;
        public string Name;
        public string Description;
        public Keys DefaultKeys;
        public bool IsGlobal;
        /// <summary>该动作会与网页/浏览器默认操作重叠，修改时给出提示。</summary>
        public bool WebOverlap;
    }

    /// <summary>冲突检测结果：Blocking 为 true 时阻止保存。</summary>
    public sealed class HotkeyConflict
    {
        public bool Blocking;
        public string Message;
    }

    /// <summary>
    /// 快捷键配置中心：定义、格式化、注册表持久化、冲突检测与匹配。
    /// 注册表键：HKCU\Software\DeepSeekDesktop\Hotkeys\&lt;ActionId&gt;（字符串，如 "Ctrl+Shift+T"）。
    /// </summary>
    public static class HotkeyManager
    {
        private const string REG_PATH = @"Software\DeepSeekDesktop\Hotkeys";

        private static readonly List<HotkeyDef> Defs = new List<HotkeyDef>
        {
            new HotkeyDef { Id = HotkeyAction.ToggleWindow,   Name = "呼出 / 隐藏窗口",   Description = "全局生效，任何界面均可触发",       DefaultKeys = Keys.Alt | Keys.Space,            IsGlobal = true },
            new HotkeyDef { Id = HotkeyAction.NewTab,         Name = "新建标签页",         Description = "打开一个新的 DeepSeek 会话标签",   DefaultKeys = Keys.Control | Keys.T,            WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.CloseTabOrHide, Name = "关闭标签页 / 隐藏",  Description = "多标签时关闭当前标签，否则隐藏窗口", DefaultKeys = Keys.Control | Keys.W,            WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.NextTab,        Name = "下一个标签页",       Description = "向右循环切换标签",                 DefaultKeys = Keys.Control | Keys.Tab,          WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.PrevTab,        Name = "上一个标签页",       Description = "向左循环切换标签",                 DefaultKeys = Keys.Control | Keys.Shift | Keys.Tab, WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.Refresh,        Name = "刷新页面",           Description = "重新加载当前会话",                 DefaultKeys = Keys.F5,                          WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.Reload,         Name = "重新加载（备用）",   Description = "与刷新页面等效",                   DefaultKeys = Keys.Control | Keys.R,            WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.ToggleMaximize, Name = "最大化 / 还原",      Description = "切换主窗口尺寸",                   DefaultKeys = Keys.Control | Keys.D,            WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.StopLoading,    Name = "停止加载",           Description = "仅加载中生效，未加载时交还网页",     DefaultKeys = Keys.Escape,                      WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.DevTools,       Name = "开发者工具",         Description = "打开 WebView2 调试窗口",            DefaultKeys = Keys.F12 },
            new HotkeyDef { Id = HotkeyAction.Back,           Name = "后退",               Description = "返回上一页",                       DefaultKeys = Keys.Alt | Keys.Left,             WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.Forward,        Name = "前进",               Description = "前进到下一页",                     DefaultKeys = Keys.Alt | Keys.Right,            WebOverlap = true },
            new HotkeyDef { Id = HotkeyAction.Quit,           Name = "退出应用",           Description = "关闭气泡、托盘与主窗口",            DefaultKeys = Keys.Control | Keys.Q },
            new HotkeyDef { Id = HotkeyAction.ToggleTheme,    Name = "切换浅色 / 深色",    Description = "同步切换外壳与网页主题",            DefaultKeys = Keys.Control | Keys.Shift | Keys.D },
            new HotkeyDef { Id = HotkeyAction.OpenSettings,   Name = "打开快捷键设置",     Description = "打开本设置窗口",                   DefaultKeys = Keys.Control | Keys.Oemcomma,     WebOverlap = true }
        };

        private static readonly Dictionary<HotkeyAction, Keys> Values = new Dictionary<HotkeyAction, Keys>();

        static HotkeyManager()
        {
            ResetToDefaults();
            Load();
        }

        public static IReadOnlyList<HotkeyDef> Definitions { get { return Defs; } }

        public static HotkeyDef GetDef(HotkeyAction id)
        {
            return Defs.FirstOrDefault(d => d.Id == id);
        }

        public static Keys Get(HotkeyAction id)
        {
            Keys k;
            return Values.TryGetValue(id, out k) ? k : Keys.None;
        }

        public static void Set(HotkeyAction id, Keys keys)
        {
            Values[id] = keys;
        }

        /// <summary>把当前 keyData 映射到已配置的动作；未匹配返回 null。</summary>
        public static HotkeyAction? Match(Keys keyData)
        {
            foreach (var def in Defs)
            {
                if (Values.ContainsKey(def.Id) && Values[def.Id] == keyData)
                    return def.Id;
            }
            return null;
        }

        public static void ResetToDefaults()
        {
            Values.Clear();
            foreach (var def in Defs) Values[def.Id] = def.DefaultKeys;
        }

        public static void Load()
        {
            ResetToDefaults();
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(REG_PATH, false))
                {
                    if (key == null) return;
                    foreach (var def in Defs)
                    {
                        object raw = key.GetValue(def.Id.ToString());
                        string text = raw as string;
                        Keys parsed;
                        if (!string.IsNullOrEmpty(text) && TryParse(text, out parsed) && !IsInvalidBinding(def.Id, parsed, null).Blocking)
                        {
                            Values[def.Id] = parsed;
                        }
                    }
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(REG_PATH))
                {
                    foreach (var def in Defs)
                    {
                        key.SetValue(def.Id.ToString(), Format(Values[def.Id]), RegistryValueKind.String);
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// 校验候选配置中某个动作的按键冲突。
        /// </summary>
        /// <param name="candidate">待保存的完整候选表（用于检测应用内重复）。</param>
        /// <param name="probeGlobal">探测组合键是否被本机其它程序全局注册；返回 true 表示可用。</param>
        /// <param name="ownGlobalKeys">本应用自己已注册的全局热键，探测时应排除。</param>
        public static List<HotkeyConflict> Validate(
            HotkeyAction id,
            Keys keys,
            IDictionary<HotkeyAction, Keys> candidate,
            Func<Keys, bool> probeGlobal = null,
            ISet<Keys> ownGlobalKeys = null)
        {
            var result = new List<HotkeyConflict>();
            var blocking = IsInvalidBinding(id, keys, candidate);
            if (blocking != null) result.Add(blocking);

            Keys vk = keys & Keys.KeyCode;
            bool hasCtrl = (keys & Keys.Control) != 0;
            bool hasAlt = (keys & Keys.Alt) != 0;
            bool hasWin = vk == Keys.LWin || vk == Keys.RWin;

            if (HasModifier(keys) && hasCtrl && hasAlt && !hasWin && vk != Keys.Delete)
            {
                result.Add(new HotkeyConflict
                {
                    Blocking = false,
                    Message = "Ctrl+Alt 组合常被输入法、显卡驱动或系统工具占用，可能触发不稳定。"
                });
            }

            if (probeGlobal != null && !IsEmpty(keys))
            {
                bool isOwn = ownGlobalKeys != null && ownGlobalKeys.Contains(keys);
                if (!isOwn && !probeGlobal(keys))
                {
                    bool isGlobal = GetDef(id) != null && GetDef(id).IsGlobal;
                    result.Add(new HotkeyConflict
                    {
                        Blocking = isGlobal,
                        Message = isGlobal
                            ? "该组合键已被其它程序全局占用，无法注册为全局快捷键，请换一组。"
                            : "该组合键已被其它程序全局注册，在本窗口内可能无法正常触发。"
                    });
                }
            }

            var def = GetDef(id);
            if (def != null && def.WebOverlap && !result.Any(c => c.Blocking))
            {
                result.Add(new HotkeyConflict
                {
                    Blocking = false,
                    Message = "此按键会覆盖浏览器 / 网页的默认行为（如页面查找、刷新、导航），可按习惯改成其它组合。"
                });
            }

            return result;
        }

        /// <summary>硬性冲突：非法按键、系统保留键、应用内重复、会干扰输入框的裸键。</summary>
        private static HotkeyConflict IsInvalidBinding(
            HotkeyAction id, Keys keys, IDictionary<HotkeyAction, Keys> candidate)
        {
            if (IsEmpty(keys) || IsModifierOnly(keys))
                return new HotkeyConflict { Blocking = true, Message = "请按下完整组合键（不能只按 Ctrl / Alt / Shift 等修饰键）。" };

            Keys vk = keys & Keys.KeyCode;
            bool hasCtrl = (keys & Keys.Control) != 0;
            bool hasAlt = (keys & Keys.Alt) != 0;
            bool hasShift = (keys & Keys.Shift) != 0;
            bool hasWin = vk == Keys.LWin || vk == Keys.RWin;

            if (hasWin ||
                (hasCtrl && hasAlt && (vk == Keys.Delete || vk == Keys.Oemtilde)) ||
                (hasAlt && vk == Keys.F4) ||
                (hasAlt && vk == Keys.Tab) ||
                (hasAlt && vk == Keys.Escape) ||
                (hasCtrl && hasShift && vk == Keys.Escape))
            {
                return new HotkeyConflict { Blocking = true, Message = "与 Windows 系统保留快捷键冲突，请更换其它组合。" };
            }

            // 不带修饰键的字母/数字/符号/输入键会占用聊天输入框，禁止设置（Esc 与 F 键除外）
            bool isSpecialKey = vk == Keys.Escape || (vk >= Keys.F1 && vk <= Keys.F24) ||
                                vk == Keys.Left || vk == Keys.Right || vk == Keys.Up || vk == Keys.Down ||
                                vk == Keys.Home || vk == Keys.End || vk == Keys.PageUp || vk == Keys.PageDown ||
                                vk == Keys.Insert || vk == Keys.Delete || vk == Keys.PrintScreen;
            if (!HasModifier(keys) && !isSpecialKey)
            {
                return new HotkeyConflict { Blocking = true, Message = "无修饰键的字母 / 数字 / 输入键会干扰 DeepSeek 输入框打字，请加上 Ctrl / Alt / Shift。" };
            }

            if (candidate != null)
            {
                foreach (var pair in candidate)
                {
                    if (pair.Key != id && pair.Value == keys)
                    {
                        var other = GetDef(pair.Key);
                        return new HotkeyConflict
                        {
                            Blocking = true,
                            Message = "与本应用的「" + (other != null ? other.Name : pair.Key.ToString()) + "」重复，请换一组。"
                        };
                    }
                }
            }

            return null;
        }

        private static bool IsEmpty(Keys keys)
        {
            return (keys & Keys.KeyCode) == Keys.None;
        }

        private static bool IsModifierKey(Keys vk)
        {
            return vk == Keys.ShiftKey || vk == Keys.ControlKey || vk == Keys.Menu ||
                   vk == Keys.LShiftKey || vk == Keys.RShiftKey ||
                   vk == Keys.LControlKey || vk == Keys.RControlKey ||
                   vk == Keys.LMenu || vk == Keys.RMenu ||
                   vk == Keys.LWin || vk == Keys.RWin;
        }

        private static bool IsModifierOnly(Keys keys)
        {
            Keys vk = keys & Keys.KeyCode;
            return IsEmpty(keys) || IsModifierKey(vk) || vk == Keys.Capital || vk == Keys.NumLock || vk == Keys.Scroll;
        }

        private static bool HasModifier(Keys keys)
        {
            Keys vk = keys & Keys.KeyCode;
            return (keys & (Keys.Control | Keys.Alt | Keys.Shift)) != 0 || vk == Keys.LWin || vk == Keys.RWin;
        }

        /// <summary>格式化为规范显示文本，如 "Ctrl+Shift+T"。</summary>
        public static string Format(Keys keyData)
        {
            if (IsModifierOnly(keyData)) return "未设置";
            var parts = new List<string>();
            if ((keyData & Keys.Control) != 0) parts.Add("Ctrl");
            if ((keyData & Keys.Alt) != 0) parts.Add("Alt");
            if ((keyData & Keys.Shift) != 0) parts.Add("Shift");
            Keys vk = keyData & Keys.KeyCode;
            if (vk == Keys.LWin || vk == Keys.RWin) parts.Add("Win");
            string name = KeyName(vk);
            if (string.IsNullOrEmpty(name)) return "未设置";
            parts.Add(name);
            return string.Join("+", parts.ToArray());
        }

        /// <summary>解析规范文本为 Keys 组合。</summary>
        public static bool TryParse(string text, out Keys keys)
        {
            keys = Keys.None;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var parts = text.Split('+');
            foreach (var raw in parts)
            {
                string token = raw.Trim();
                if (token.Length == 0) return false;
                if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("Control", StringComparison.OrdinalIgnoreCase)) { keys |= Keys.Control; continue; }
                if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase)) { keys |= Keys.Alt; continue; }
                if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase)) { keys |= Keys.Shift; continue; }
                if (token.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("LWin", StringComparison.OrdinalIgnoreCase)) { keys |= Keys.LWin; continue; }
                Keys vk = ParseKeyName(token);
                if (vk == Keys.None) return false;
                if ((keys & Keys.KeyCode) != Keys.None) return false; // 已有主键
                keys |= vk;
            }
            return (keys & Keys.KeyCode) != Keys.None;
        }

        private static string KeyName(Keys vk)
        {
            if (vk >= Keys.A && vk <= Keys.Z) return vk.ToString();
            if (vk >= Keys.D0 && vk <= Keys.D9) return vk.ToString().Substring(1);
            if (vk >= Keys.F1 && vk <= Keys.F24) return vk.ToString();
            switch (vk)
            {
                case Keys.Space: return "Space";
                case Keys.Tab: return "Tab";
                case Keys.Enter: return "Enter";
                case Keys.Escape: return "Esc";
                case Keys.Back: return "Backspace";
                case Keys.Delete: return "Del";
                case Keys.Insert: return "Ins";
                case Keys.Left: return "←";
                case Keys.Right: return "→";
                case Keys.Up: return "↑";
                case Keys.Down: return "↓";
                case Keys.Home: return "Home";
                case Keys.End: return "End";
                case Keys.PageUp: return "PgUp";
                case Keys.PageDown: return "PgDn";
                case Keys.LWin: return "Win";
                case Keys.RWin: return "Win";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.OemOpenBrackets: return "[";
                case Keys.OemCloseBrackets: return "]";
                case Keys.OemSemicolon: return ";";
                case Keys.OemQuotes: return "'";
                case Keys.OemBackslash: return "\\";
                case Keys.OemQuestion: return "/";
                default: return vk.ToString();
            }
        }

        private static Keys ParseKeyName(string token)
        {
            if (token.Length == 1)
            {
                char c = char.ToUpperInvariant(token[0]);
                if (c >= 'A' && c <= 'Z') return (Keys)c;
                if (c >= '0' && c <= '9') return (Keys)(48 + (c - '0'));
                switch (c)
                {
                    case ',': return Keys.Oemcomma;
                    case '.': return Keys.OemPeriod;
                    case '-': return Keys.OemMinus;
                    case '=': return Keys.Oemplus;
                    case '[': return Keys.OemOpenBrackets;
                    case ']': return Keys.OemCloseBrackets;
                    case ';': return Keys.OemSemicolon;
                    case '\'': return Keys.OemQuotes;
                    case '\\': return Keys.OemBackslash;
                    case '/': return Keys.OemQuestion;
                }
                return Keys.None;
            }
            if (token.StartsWith("F", StringComparison.OrdinalIgnoreCase))
            {
                int n;
                if (int.TryParse(token.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 24)
                    return (Keys)((int)Keys.F1 + (n - 1));
            }
            switch (token.ToLowerInvariant())
            {
                case "space": return Keys.Space;
                case "tab": return Keys.Tab;
                case "enter": return Keys.Enter;
                case "esc":
                case "escape": return Keys.Escape;
                case "backspace": return Keys.Back;
                case "del":
                case "delete": return Keys.Delete;
                case "ins":
                case "insert": return Keys.Insert;
                case "←":
                case "left": return Keys.Left;
                case "→":
                case "right": return Keys.Right;
                case "↑":
                case "up": return Keys.Up;
                case "↓":
                case "down": return Keys.Down;
                case "home": return Keys.Home;
                case "end": return Keys.End;
                case "pgup":
                case "pageup": return Keys.PageUp;
                case "pgdn":
                case "pagedown": return Keys.PageDown;
                default: return Keys.None;
            }
        }
    }
}
