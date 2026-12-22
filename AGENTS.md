# AGENTS.md — DeepSeek Desktop 自动化操作手册

面向 AI Coding / Deployment Agent（Claude Code、WorkBuddy、Cursor、Codex 等）的仓库契约。所有命令均为**非交互、幂等、可静默执行**，输出 `[BUILD]` / `[INSTALL]` 前缀日志与机器可读 JSON。

## 1. 项目约束

| 项 | 值 |
|---|---|
| 技术栈 | .NET Framework **4.8**, WinForms, C# 7.3, WebView2 (`Microsoft.Web.WebView2` 1.0.2739.15) |
| 目标平台 | Windows 10 1809+ / Windows 11，AnyCPU，无需管理员权限 |
| 入口 | `WindowsFormsApp1/Program.cs` → `Form1` + `TopBarForm` 双窗体 |
| 版本来源 | `WindowsFormsApp1/Properties/AssemblyInfo.cs`（`AssemblyInformationalVersion`），UI 统一读 `AppVersion.Display` |
| 发布配置 | `deploy.json`（已配置 `pengpengchat/DeepSeek-Desktop`；fork 后需改为实际仓库） |
| 许可证 | MIT，第三方非官方封装，不得宣称官方归属 |

## 2. 标准命令

在仓库根目录（`powershell -NoProfile -ExecutionPolicy Bypass -Command ...`）执行：

```powershell
# 构建 Release + 打包 + 生成 SHA256SUMS.txt / release-manifest.json / VERSION
.\build.ps1 -Version 1.2.0

# 仅打包已有构建目录（无 MSBuild 环境可用）
.\build.ps1 -FromExisting .\WindowsFormsApp1\bin\Debug -Version 1.2.0 -Configuration Debug

# 从 GitHub Release 静默安装（最新稳定版）
.\install.ps1 -Repo pengpengchat/DeepSeek-Desktop -Silent -ResultJson .\install-result.json

# 从本地 zip 静默安装到指定目录（离线 / 测试 / Agent 沙箱）
.\install.ps1 -FromLocal .\dist\DeepSeekDesktop-1.2.0-win.zip -InstallDir "$env:LOCALAPPDATA\Programs\DeepSeekDesktop" -Silent -NoLaunch -ResultJson .\install-result.json

# 覆盖更新（原子替换，自动结束同目录旧进程）
.\install.ps1 -FromLocal .\dist\DeepSeekDesktop-1.2.0-win.zip -Silent -NoLaunch

# 卸载（默认保留 WebView2 配置与登录态；-PurgeData 彻底清除）
.\install.ps1 -Uninstall -Silent -ResultJson .\uninstall-result.json
```

## 3. 产物与状态文件

| 路径 | 用途 |
|---|---|
| `dist/DeepSeekDesktop-<ver>-win.zip` | 便携发布包（被 `.gitignore` 忽略） |
| `dist/SHA256SUMS.txt` | zip 与内部每个文件的 SHA256 |
| `dist/release-manifest.json` | 机器可读元数据：version / artifact / sha256 / size_bytes / requirements / files |
| `dist/VERSION` | 纯版本号字符串 |
| `<InstallDir>\install.json` | 已安装版本、时间、sha256、repo、install_dir |
| `HKCU\Software\DeepSeekDesktop\Hotkeys` | 用户自定义快捷键（`ActionId` → 规范组合键文本）；冲突检测会阻止重复/系统保留/被占用组合 |
| `%LOCALAPPDATA%\DeepSeekDesktop\WebView2Data` | WebView2 用户数据（**不要删除，除非 -PurgeData**） |
| `%LOCALAPPDATA%\DeepSeekDesktop\logs\crash-*.log` | 崩溃日志，排障必读 |

## 4. 发布流程

1. 更新 `CHANGELOG.md`；如需固定版本号，更新 `AssemblyInfo.cs` 三处版本特性。
2. `git tag v1.2.0 && git push origin v1.2.0`。
3. `.github/workflows/release.yml` 自动：MSBuild Release → `build.ps1` → 注入 `repository` / `release_url` → 校验 SHA256 → `gh release create` 上传 `zip`、`SHA256SUMS.txt`、`release-manifest.json`、`VERSION`。
4. `.github/workflows/ci.yml` 在 PR / 主分支推送时构建并校验校验和。

## 5. 安全护栏（不要绕过）

- `install.ps1` 拒绝将 `InstallDir` 设为盘符根、用户主目录、`SystemRoot` 或 `%LOCALAPPDATA%\Programs` 本身。
- 默认**强制校验 SHA256**；仅当明确信任本地测试包时才使用 `-SkipHashCheck`。
- 原子替换：先解压到安装目录同级的 `.staging-<guid>`，再把旧目录移到 `.backup-<guid>`，成功后删除备份；失败自动回滚。
- 卸载默认**不删除**用户对话/登录态；只有显式 `-PurgeData` 才清理 `%LOCALAPPDATA%\DeepSeekDesktop`。

## 6. 常见坑

| 现象 | 原因与处理 |
|---|---|
| `MSBuild not found` | 需 VS 2022 / BuildTools；本机无法编译时可用 `-FromExisting <dir>` 仅打包，或交给 GitHub Actions 构建 |
| 打包后 WebView2 空白 / 报错 | zip 必须包含 `runtimes\win-*/native/WebView2Loader.dll`，`build.ps1` 会自动收集；手动拷贝时勿遗漏 |
| 下载 Release 报 `No SHA256 checksum` | 确保 Release 包含 `SHA256SUMS.txt` 与 `release-manifest.json`（`release.yml` 已自动上传） |
| `Set-AssemblyVersion` 改动了源文件 | `build.ps1 -Version` 会用 try/finally 恢复原始 `AssemblyInfo.cs`，CI 工作树保持干净 |
| 中文 `.cmd` 脚本 | `编译并启动.cmd` / `启动DeepSeek.cmd` / `刷新图标缓存.cmd` 仅用于本地人工操作；自动化一律用 ASCII 命名的 `build.ps1` / `install.ps1` |
| 任务栏显示旧图标 | Explorer 缓存问题；运行 `刷新图标缓存.cmd` 或 `ie4uinit.exe -show` |
| 修改 C# 后如何验证 | 本仓无单元测试；至少执行 `build.ps1`（CI 会完整编译）；谨慎使用 C# 8+ 语法，目标为 C# 7.3 |

## 7. 完成后自检清单

- [ ] `build.ps1` 生成的 zip 中同时存在 `DeepSeekDesktop.exe`、`DeepSeekDesktop.exe.config`、两个 WebView2 DLL、`runtimes\`、`DeepSeek.ico`、`deepseek-logo.png`
- [ ] `SHA256SUMS.txt` 中 zip 哈希与 `release-manifest.json` 的 `sha256` 一致
- [ ] `install.ps1 -Silent -NoLaunch` 安装成功后 `<InstallDir>\install.json` 中 `version` 非空
- [ ] 重复执行一次安装（覆盖更新）无报错、无残留 `.staging-*` / `.backup-*` 目录
- [ ] `install.ps1 -Uninstall -Silent` 后安装目录与快捷方式已清除
