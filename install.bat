@echo off
chcp 65001 >nul
title Antigravity 账号切换器 — Windows 一键安装
color 0b

echo ========================================================
echo   Antigravity 账号切换器 (中文增强版) — Windows 安装程序
echo   零依赖原生系统托盘应用（系统内置 .NET 4.x 自动编译）
echo ========================================================
echo.

set "SCRIPT_DIR=%~dp0"
set "BUILD_PS=%SCRIPT_DIR%windows-app\build_windows.ps1"

if not exist "%BUILD_PS%" (
    echo [错误] 未找到编译脚本: %BUILD_PS%
    pause
    exit /b 1
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%BUILD_PS%" -Install
if errorlevel 1 (
    echo.
    echo [失败] 安装未完成，请检查上方错误信息。
    pause
    exit /b 1
)

echo.
echo [提示] 右键点击任务栏右下角托盘图标可随时开启/关闭「开机自启」。
echo.
pause
