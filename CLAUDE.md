# CLAUDE.md

Guidance for Claude Code (and other coding agents) working in this repository.
For automated install / deployment contracts, see **[AGENTS.md](AGENTS.md)**.

## Build & Run

```powershell
# Preferred: build + portable package + checksums + manifest
.\build.ps1 -Version 1.2.0

# Build only (Debug / Release) via MSBuild
msbuild WindowsFormsApp1\WindowsFormsApp1.csproj -p:Configuration=Release -t:Restore,Build

# Local debug launch (human use)
.\编译并启动.cmd
```

**Requirements:** Visual Studio 2022 / Build Tools with .NET Framework 4.8 targeting pack. NuGet auto-restores `Microsoft.Web.WebView2` 1.0.2739.15. End-user runtime requirement: Microsoft Edge WebView2 Runtime (Evergreen).

## Architecture

Target: **.NET Framework 4.8, WinForms, AnyCPU, C# 7.3** (not .NET Core/.NET 5+).

```
Program.Main()
 ├─ new Form1()            — Chat window (created, hidden until summoned)
 ├─ new TopBarForm(Form1)  — Floating bubble; runs as Application.Run main form
 └─ Application.Run(topBar)
```

| File | Role |
|---|---|
| `Program.cs` | Entry, single-instance Mutex, global exception handlers, crash log to `%LOCALAPPDATA%\DeepSeekDesktop\logs\`, Win32 activation |
| `Form1.cs` | Chat window: WebView2 tabs in a single merged top bar (52px), status bar, loading/error card, theme switching, customizable shortcut dispatch, Registry-persisted window position, cosmetic skin CSS injection |
| `TopBarForm.cs` | Floating bubble rendered via `WS_EX_LAYERED` + `UpdateLayeredWindow` (32bpp premultiplied alpha, no `TransparencyKey`, no child panels) — layered rendering eliminates hover flicker; configurable global hotkey with live `RegisterHotKey` probing; tray icon & menus |
| `HotkeyManager.cs` | 15 customizable hotkey actions, canonical formatting/parsing, Registry persistence, conflict validation (in-app duplicate, system reserved, bare-key input collision, external global hotkey occupation, web shortcut overlap) |
| `HotkeySettingsForm.cs` | Hotkey editor with key-cap recording, real-time conflict banner, reset-to-defaults, immediate apply |
| `BubbleTipForm.cs` | Self-drawn hover tip card (`WS_EX_NOACTIVATE + WS_EX_TRANSPARENT`, 450ms delay, mouse-transparent) replacing the flickering native balloon ToolTip |
| `UiTheme.cs` | `Palette` (light/dark), `UiTheme`, `Gfx` (round rect, shadows, official whale logo), `UiFonts`, `MenuStyler` |
| `ChromeControls.cs` | `BufferedPanel`, `ChromeButton`, `LoadingCard` |
| `DeepSeekIcon.cs` | Icon loader: `GetIcon()` (app/tray ICO), `GetTrayIcon()` (DPI-matched frame), `GetLogoImage()` / `GetEmblemImage()` |
| `AppVersion.cs` | Single version source read from `AssemblyInformationalVersionAttribute` (do not hardcode `v1.0` in UI) |
| `Properties/AssemblyInfo.cs` | Assembly metadata & version; stamped temporarily by `build.ps1 -Version` |

### Patterns

- **Win32 P/Invoke**: `RegisterHotKey`/`UnregisterHotKey`, `DwmSetWindowAttribute`, `ShowWindow`/`SetForegroundWindow`/`FlashWindow`, `UpdateLayeredWindow`, `WS_EX_NOACTIVATE`/`WS_EX_TRANSPARENT`.
- **Settings**: `HKEY_CURRENT_USER\Software\DeepSeekDesktop`; WebView2 profile in `%LOCALAPPDATA%\DeepSeekDesktop\WebView2Data`.
- **Single instance**: Mutex `"DeepSeekDesktopSingleInstance"`.
- **WebView2**: loads `https://chat.deepseek.com/`; detects missing runtime and offers official download; injects only cosmetic CSS (scrollbar / selection / focus ring), never modifies site DOM.
- **Shipped assets**: `DeepSeek.ico` (8-frame gradient squircle + white whale), `deepseek-logo.png` (transparent official whale), `runtimes/win-*/native/WebView2Loader.dll` (required at runtime).

### Known Constraints

- Page internals of `chat.deepseek.com` are remote and version-dependent; do not rely on its CSS class names.
- `DwmSetWindowAttribute` rounded corners / dark title bar effects vary by Windows build.
- Closing the chat window hides it (tray); only tray "Exit" or `Ctrl+Q` terminates.
- Avoid C# 8+ syntax; keep compatibility with C# 7.3 / .NET Framework 4.8.

## Release Engineering

- `build.ps1` — non-interactive build + portable zip + `SHA256SUMS.txt` + `release-manifest.json` + `VERSION`.
- `install.ps1` — install / update / uninstall with SHA256 verification, WebView2 bootstrap, shortcuts, `-Silent`, `-ResultJson`.
- `deploy.json` — configured repository (`pengpengchat/DeepSeek-Desktop`) and default install dir.
- `.github/workflows/ci.yml` — PR/push build & checksum verification.
- `.github/workflows/release.yml` — tag `v*` auto-builds and publishes GitHub Release assets.

If you fork this repository, update `pengpengchat/DeepSeek-Desktop` in `deploy.json` and `README.md` to your own repository path.
