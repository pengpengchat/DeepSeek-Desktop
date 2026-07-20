# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Build & Run

```bash
# Restore NuGet packages and build Debug
msbuild WindowsFormsApp1.sln -t:Restore -t:Build -p:Configuration=Debug

# Build Release
msbuild WindowsFormsApp1\WindowsFormsApp1.csproj -p:Configuration=Release

# Run the app (after build)
./启动DeepSeek.cmd
# Or directly:
./WindowsFormsApp1/bin/Debug/DeepSeekDesktop.exe
```

**Requirements:** Visual Studio 2022+ with .NET Framework 4.7 SDK, WebView2 Runtime (pre-installed on Windows 11). NuGet auto-restores `Microsoft.Web.WebView2` (v1.0.2739.15).

## Project Architecture

Target: **.NET Framework 4.7, WinForms, AnyCPU** (not .NET Core/.NET 5+).

### Dual-Form Architecture

Two forms run simultaneously — the bubble is the main application form; the chat window is created first but hidden until summoned.

```
Program.Main()
 ├─ new Form1()          — Chat window (created, not shown yet)
 ├─ new TopBarForm(Form1) — Floating bubble (runs as main form via Application.Run)
 └─ Application.Run(TopBarForm)
```

**Key files:**

| File | Role |
|---|---|
| `Program.cs` | Entry point, single-instance Mutex, global exception handlers, Win32 P/Invokes for window activation |
| `Form1.cs` | Main chat window: WebView2 hosting DeepSeek chat, custom title bar (drag, maximize, close), loading indicator, inline keyboard shortcuts, Registry-saved window position, context menu |
| `Form1.Designer.cs` | Auto-generated designer stub (minimal; most UI is built in code inside `Form1.cs`) |
| `TopBarForm.cs` | Floating draggable bubble (52×52 circle) with hover animation, system tray icon, Win32 global hotkey (Alt+Space), bubble position saved to Registry, `ShowMainForm()`/`HideMainForm()` toggling |
| `DeepSeekIcon.cs` | Static icon loader with caching — loads `DeepSeek.ico` from exe directory or falls back to `SystemIcons.Application` |

### Patterns

- **Win32 P/Invoke** used for: global hotkey registration (`RegisterHotKey`/`UnregisterHotKey`), dark title bar + rounded corners (`DwmSetWindowAttribute`), window activation (`ShowWindow`, `SetForegroundWindow`, `FlashWindow`), extended window styles (`SetWindowLong`/`GetWindowLong` for `WS_EX_TOOLWINDOW` / `WS_EX_NOACTIVATE`)
- **GDI+ custom drawing** in `TopBarForm` — `GraphicsPath` for circular region + hover scale animation via `Timer`, gradient shadows, glass-like glow on bubble
- **Settings** persisted in `HKEY_CURRENT_USER\Software\DeepSeekDesktop` — window position/size, maximized state, bubble position
- **Single instance** via `Mutex` named `"DeepSeekDesktopSingleInstance"` — second instance activates the first
- **Global error handling:** `Application.ThreadException` + `AppDomain.CurrentDomain.UnhandledException` both show message boxes
- **WebView2** loads `https://chat.deepseek.com/`, injects desktop-optimization CSS on DOMContentLoaded, custom user data folder under `%LOCALAPPDATA%\DeepSeekDesktop\WebView2Data`
- **Keyboard shortcuts:** `F5`/`Ctrl+R` → refresh, `Ctrl+W` → hide, `Ctrl+Q` → quit, `Ctrl+D` → maximize/restore, `Ctrl+F` → DevTools, `Escape` → cancel loading
- **No async void except event handlers** — `InitializeWebView()` is `async void` called from constructor (WebView2 pattern), all other async returns `Task`

### Known Constraints

- WebView2 runtime must be installed on the target machine
- `DwmSetWindowAttribute` dark title bar / rounded corners only works on Windows 11
- Bubble uses `TransparencyKey = Color.Black` with a circular `Region` for its shape
- The close button on the chat window hides it (`this.Hide()`), not closes — only the tray menu "Exit" or `Ctrl+Q` truly terminates
