# DeepSeek Desktop

[![CI](https://github.com/pengpengchat/DeepSeek-Desktop/actions/workflows/ci.yml/badge.svg)](https://github.com/pengpengchat/DeepSeek-Desktop/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/pengpengchat/DeepSeek-Desktop?label=release)](https://github.com/pengpengchat/DeepSeek-Desktop/releases)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4)](https://www.microsoft.com/windows)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

一个基于 **WinForms + WebView2** 的 Windows 桌面壳，把 [chat.deepseek.com](https://chat.deepseek.com) 包装成随时可呼出的原生窗口：悬浮气泡、全局快捷键、标签页、浅/深色主题、自定义标题栏。

> **声明**：本项目是**第三方非官方**桌面封装，不托管、不代理、不修改 DeepSeek 任何服务；所有对话与账号均由官方站点提供，"DeepSeek" 商标归其权利人所有。

---

## 下载与安装（普通用户）

### 方式 A：一键安装脚本（推荐）

在 PowerShell 中运行（**无需管理员权限**，自动校验 SHA256、创建开始菜单快捷方式、检测并安装 WebView2 运行时）：

```powershell
irm "https://raw.githubusercontent.com/pengpengchat/DeepSeek-Desktop/main/install.ps1" | iex
```

指定版本 + 桌面快捷方式：

```powershell
.\install.ps1 -Version 1.2.0 -AddDesktopShortcut
```

### 方式 B：下载便携包（Releases → Assets）

1. 打开 [Releases](https://github.com/pengpengchat/DeepSeek-Desktop/releases)，下载 `DeepSeekDesktop-<版本>-win.zip`
2. 解压到任意文件夹（**务必保留 `runtimes\` 目录与 exe 同级**）
3. 双击 `DeepSeekDesktop.exe` 即可；可用 `SHA256SUMS.txt` 校验完整性

> 首次运行若提示缺少 WebView2，安装 [Microsoft Edge WebView2 Runtime (Evergreen)](https://go.microsoft.com/fwlink/p/?LinkId=2124703)；一键安装脚本会自动处理。

---

## AI Agent 一键部署

面向 Claude Code / WorkBuddy / Cursor / Codex 等自动化 Agent，全部命令**非交互、可静默、输出结构化结果**：

```powershell
# 安装到默认目录 %LOCALAPPDATA%\Programs\DeepSeekDesktop
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -Repo pengpengchat/DeepSeek-Desktop -Silent -ResultJson .\install-result.json

# 指定版本 / 目录 / 开机自启
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -Repo pengpengchat/DeepSeek-Desktop -Version 1.2.0 -Silent -AddStartup -NoLaunch

# 离线 / 内网：从本地 zip 安装
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -FromLocal .\dist\DeepSeekDesktop-1.2.0-win.zip -Silent -NoLaunch

# 卸载（默认保留对话与登录态；加 -PurgeData 一并清除）
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -Uninstall -Silent
```

- 安装状态写入 `<InstallDir>\install.json`，`-ResultJson` 输出机器可读结果（status / version / sha256 / exe）。
- 打包与校验：`powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Version 1.2.0`
- 完整 Agent 操作规范见 **[AGENTS.md](AGENTS.md)**。

> **Fork 到自己的仓库后**，请把 `deploy.json` 中的 `repo` 和本 README 徽章/链接里的 `pengpengchat/DeepSeek-Desktop` 替换为你的仓库路径；Release 工作流会自动把真实仓库地址写入 `release-manifest.json`。

---

## 界面预览（实机截图）

| 浅色主界面 · 单行合并顶栏 | 深色主界面 | 快捷键设置 · 冲突提醒 |
|---|---|---|
| ![浅色主界面](docs/screenshots/main-light.png) | ![深色主界面](docs/screenshots/main-dark.png) | ![快捷键设置](docs/screenshots/hotkeys-dark.png) |

> 以上为 **Windows 实机截图**，展示客户端外壳（合并顶栏、标签页、主题切换、快捷键设置）。
> 中间内容区直接嵌入官方 [chat.deepseek.com](https://chat.deepseek.com)，对话列表与页面外观由官方站点渲染，随网络与登录状态变化；加载失败时会显示重试卡片。
> `design/prototype.html` 与 `design/设计系统规范.md` 是早期视觉探索稿，**不代表正式客户端外观**。

---

## 功能

- **悬浮气泡**：56px 柔圆底 + DeepSeek 官方鲸鱼徽标，可拖动、悬停放大，分层窗口渲染无闪烁
- **单行合并顶栏**：品牌区、标签页、设置与窗口控制同处一行，网页内容区更高
- **可自定义快捷键**：支持人工修改，实时检测应用内重复、Windows 系统保留键、其它程序全局占用及网页输入干扰，并给出冲突提醒；配置保存在 `HKCU\Software\DeepSeekDesktop\Hotkeys`
- **系统托盘**：关闭窗口仅最小化到托盘，右键可打开菜单、快捷键设置或退出
- **标签页**：多会话标签、彩色标识、新建/切换/关闭
- **主题**：标题栏一键切换浅色/深色并记忆，网页配色跟随
- **WebView2 优雅降级**：未安装运行时给出明确提示与官方下载入口
- **崩溃日志**：异常自动落盘到 `%LOCALAPPDATA%\DeepSeekDesktop\logs\`

### 默认快捷键（均可修改）

点击顶栏齿轮、右键气泡/标题栏，或按 `Ctrl + ,` 打开「快捷键设置」；点击键帽后按下新组合即可录制，`Esc` 取消、`Delete` 恢复该项默认。

| 按键 | 功能 |
|---|---|
| `Alt + Space` | 全局显示 / 隐藏窗口（可改为其它组合） |
| `Ctrl + T` | 新建标签页 |
| `Ctrl + Tab` / `Ctrl + Shift + Tab` | 下一个 / 上一个标签页 |
| `Ctrl + W` | 关闭当前标签页 / 隐藏窗口 |
| `F5` / `Ctrl + R` | 刷新页面 |
| `Alt + ←/→` | 后退 / 前进 |
| `Ctrl + D` | 最大化 / 还原 |
| `Esc` | 停止加载（加载完成后交还网页） |
| `F12` | 开发者工具 |
| `Ctrl + Shift + D` | 切换浅色 / 深色 |
| `Ctrl + ,` | 打开快捷键设置 |
| `Ctrl + Q` | 退出应用 |

---

## 从源码构建

**环境要求**：Windows 10/11、Visual Studio 2022 或 Build Tools（含 MSBuild + .NET Framework 4.8 目标包）。

```powershell
# 一键构建 Release + 打包 + 生成校验和与 manifest
.\build.ps1 -Version 1.2.0

# 产物在 dist/：
#   DeepSeekDesktop-1.2.0-win.zip
#   SHA256SUMS.txt
#   release-manifest.json
#   VERSION
```

也可打开 `WindowsFormsApp1.sln` 按 F6 生成，或使用 `编译并启动.cmd` 本地调试。

技术栈：.NET Framework 4.8 · WinForms · WebView2 (Microsoft.Web.WebView2 1.0.2739.15) · Win32 P/Invoke · GDI+。

---

## 发布新版本

1. 同步 `CHANGELOG.md` 与 `WindowsFormsApp1/Properties/AssemblyInfo.cs` 版本号（或使用 `build.ps1 -Version x.y.z` 临时覆盖）
2. 提交并打 tag：`git tag v1.2.0 && git push origin v1.2.0`
3. GitHub Actions `release.yml` 自动构建 Release、打包、生成 `SHA256SUMS.txt` 与 `release-manifest.json`，并创建 GitHub Release 上传全部资产
4. 每个 PR / 主分支推送由 `ci.yml` 自动做构建与校验和验证

---

## 隐私与故障排查

- **隐私**：客户端仅嵌入官方页面，不读取、不上传、不存储你的对话内容；登录态与缓存由 WebView2 保存在本机 `%LOCALAPPDATA%\DeepSeekDesktop\WebView2Data`。
- **任务栏仍显示旧图标**：运行根目录 `刷新图标缓存.cmd`，或在任务管理器中重启「Windows 资源管理器」。
- **页面空白 / 加载失败**：确认已安装 WebView2 Evergreen Runtime；按 `F12` 打开 DevTools 查看，或在 `%LOCALAPPDATA%\DeepSeekDesktop\logs\` 查看崩溃日志。
- **快捷键不生效 / 与别的软件冲突**：打开「快捷键设置」查看红色冲突提示，换一组未被占用的组合；全局快捷键会以系统级 `RegisterHotKey` 实时探测占用情况。
- **校验失败**：`Get-FileHash <zip> -Algorithm SHA256` 与 `SHA256SUMS.txt` 比对；不一致请重新下载。

---

## Project Structure

```
├── build.ps1                       # 非交互构建 / 打包 / 校验和 / manifest
├── install.ps1                     # 一键安装 / 更新 / 卸载（支持 Agent 静默模式）
├── deploy.json                     # 仓库与默认安装路径配置
├── AGENTS.md                       # AI Agent 仓库操作手册
├── WindowsFormsApp1/               # WinForms 源码（.NET Framework 4.8）
│   ├── Program.cs / Form1.cs / TopBarForm.cs / BubbleTipForm.cs
│   ├── HotkeyManager.cs / HotkeySettingsForm.cs
│   ├── UiTheme.cs / ChromeControls.cs / DeepSeekIcon.cs / AppVersion.cs
│   └── Properties/AssemblyInfo.cs  # 版本号单一来源
├── docs/screenshots/               # 客户端实机截图（README 预览）
├── design/                         # 设计规范、token、可交互原型（概念稿）
├── .github/workflows/              # CI 与自动 Release
└── LICENSE                         # MIT
```

## License

[MIT](LICENSE) © 2026 DeepSeekDesktop contributors
