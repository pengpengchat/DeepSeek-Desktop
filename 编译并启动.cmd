@echo off
chcp 65001 >nul
title 编译并启动 DeepSeek 桌面版

set "ROOT=%~dp0"
set "PF86=%ProgramFiles(x86)%"
set "MSBUILD="
set "VSWHERE=%PF86%\Microsoft Visual Studio\Installer\vswhere.exe"

if exist "%VSWHERE%" (
  for /f "usebackq tokens=*" %%I in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do (
    if not defined MSBUILD set "MSBUILD=%%I"
  )
)

if not defined MSBUILD (
  for %%P in (
    "%ProgramFiles%\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
    "%ProgramFiles%\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe"
    "%ProgramFiles%\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe"
    "%PF86%\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
    "%PF86%\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
    "%PF86%\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\amd64\MSBuild.exe"
  ) do (
    if not defined MSBUILD if exist "%%~P" set "MSBUILD=%%~P"
  )
)

if not defined MSBUILD (
  echo [错误] 未找到 MSBuild.exe
  echo 请安装 Visual Studio 2022 或 Build Tools，也可以直接在 Visual Studio 中打开 WindowsFormsApp1.sln 后按 F6 生成。
  pause
  exit /b 1
)

echo ==========================================
echo   正在编译 DeepSeek 桌面版...
echo ==========================================
echo.

"%MSBUILD%" "%ROOT%WindowsFormsApp1\WindowsFormsApp1.csproj" -p:Configuration=Debug -t:Build -v:m -nologo
if errorlevel 1 (
  echo.
  echo [错误] 编译失败，请查看上方错误信息。
  pause
  exit /b 1
)

rem 刷新外壳图标缓存，避免任务栏继续显示旧版图标
ie4uinit.exe -show >nul 2>&1

echo.
echo ✓ 编译成功，正在启动...
echo （若任务栏仍显示旧图标，请运行 刷新图标缓存.cmd 或重启资源管理器）
call "%ROOT%启动DeepSeek.cmd"
