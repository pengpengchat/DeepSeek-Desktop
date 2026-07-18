# DeepSeek Desktop 🧠

A native Windows desktop client for [chat.deepseek.com](https://chat.deepseek.com), built with .NET Framework 4.7 WinForms and WebView2.

## Features

- 🖥️ **Native desktop experience** — DeepSeek AI chat in a standalone window
- 💨 **Quick access bubble** — Floating draggable bubble stays on top of all windows
- ⌨️ **Global hotkey** — Press `Alt+Space` to summon/hide from anywhere
- 🎯 **System tray** — Minimizes to tray with context menu
- 🌙 **Dark theme** — Custom dark title bar matching DeepSeek's design

## Screenshot

![Screenshot](screenshot.png)

## Requirements

- **Windows 10** or later
- **WebView2 Runtime** — [Download](https://developer.microsoft.com/en-us/microsoft-edge/webview2/) (usually pre-installed on Windows 11 / recent Windows 10)
- **.NET Framework 4.7** — Pre-installed on Windows 10 v1709+

## Usage

1. Launch `DeepSeekDesktop.exe`
2. A small floating bubble appears near the bottom-right of your screen
3. Click the bubble → opens the DeepSeek chat window
4. Press `Alt+Space` from any application → toggle the chat window
5. Right-click the bubble → context menu (Show/Hide, About, Exit)

### Keyboard Shortcuts (in chat window)

| Key | Action |
|-----|--------|
| `Alt+Space` | Show/Hide window (global) |
| `F5` / `Ctrl+R` | Refresh DeepSeek |
| `Ctrl+W` | Hide window |
| `Ctrl+D` | Maximize/Restore |
| `Ctrl+F` | Open DevTools |
| `Ctrl+Q` | Exit application |

## Build from Source

Open `WindowsFormsApp1.sln` in Visual Studio 2022+ and build. Requires:

- Visual Studio 2022 (or Build Tools)
- .NET Framework 4.7 SDK
- NuGet package `Microsoft.Web.WebView2` (auto-restored)

```bash
msbuild WindowsFormsApp1\WindowsFormsApp1.csproj /p:Configuration=Release
```

## Tech Stack

- **.NET Framework 4.7** — WinForms
- **WebView2** — Embedded browser (Microsoft Edge Chromium)
- **Win32 API** — Global hotkeys, dark title bar, window effects
- **GDI+** — Custom drawing (rounded panels, gradients, animations)

## License

MIT
