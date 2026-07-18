@echo off
chcp 65001 >nul
title DeepSeek 桌面版

echo ==========================================
echo   正在启动 DeepSeek 桌面版...
echo ==========================================
echo.

cd /d "%~dp0WindowsFormsApp1\bin\Debug"

if not exist "DeepSeekDesktop.exe" (
    echo [错误] 找不到 DeepSeekDesktop.exe
    echo 请先编译项目（在 Visual Studio 中打开解决方案并生成）。
    pause
    exit /b 1
)

start "" "DeepSeekDesktop.exe"
echo ✓ DeepSeek 桌面版已启动！
echo.
echo 提示：
echo   应用会在系统托盘运行，关闭窗口会最小化到托盘
echo   右键托盘图标可选择"退出"
echo.
timeout /t 3 /nobreak >nul
