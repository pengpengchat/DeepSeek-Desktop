# Changelog

All notable changes to this project are documented here. Version numbers follow [SemVer](https://semver.org/).

## [1.1.0] - 2026-12-22

### Added
- GitHub Release engineering: `.github/workflows/release.yml` builds signed-tag releases (`v*`) with portable zip, `SHA256SUMS.txt`, `release-manifest.json`, and `VERSION`.
- Continuous integration: `.github/workflows/ci.yml` validates every PR and push to `main`.
- `build.ps1`: non-interactive Release build, portable packaging, checksum and manifest generation (agent-friendly).
- `install.ps1`: one-command install / update / uninstall with SHA256 verification, WebView2 Runtime detection, Start Menu / Desktop shortcuts, optional startup entry, and `-Silent` mode.
- `AGENTS.md`: machine-oriented handbook for AI coding/deployment agents.
- `AppVersion.cs`: single source of truth for the displayed version, read from assembly metadata.
- Crash logs written to `%LOCALAPPDATA%\DeepSeekDesktop\logs\` with the log path shown in the error dialog.
- `LICENSE` (MIT) with an unofficial-wrapper disclaimer.

### Changed
- Updated assembly metadata (`DeepSeek Desktop`, 1.1.0.0) and aligned README with actual target framework (.NET Framework 4.8).
- Replaced all hardcoded `v1.0` strings across the UI with `AppVersion.Display`.
- New app/tray icon: brand-gradient squircle with the official whale silhouette; layered-window bubble rendering to eliminate hover flicker.
- README now links to real screenshots under `design/` and to GitHub Releases.

## [1.0.0] - 2026-08-11

### Added
- Initial WinForms + WebView2 desktop wrapper for `chat.deepseek.com`.
- Floating bubble, global `Alt+Space` hotkey, system tray, custom title bar, tabs, light/dark theme, keyboard shortcuts.
