@echo off
chcp 65001 >nul
title 刷新 Windows 图标缓存

echo 正在重启资源管理器并刷新图标缓存...
echo （已打开的文件夹窗口会关闭，任务栏会短暂消失后恢复）
echo.

taskkill /f /im explorer.exe >nul 2>&1
timeout /t 1 /nobreak >nul
start "" explorer.exe
ie4uinit.exe -show >nul 2>&1

echo ✓ 完成，任务栏与桌面图标已刷新。
timeout /t 2 >nul
