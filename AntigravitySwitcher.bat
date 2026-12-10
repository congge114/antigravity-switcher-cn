@echo off
chcp 65001 >nul
set "SCRIPT_DIR=%~dp0"
set "INSTALLED_EXE=%LOCALAPPDATA%\AntigravitySwitcherCN\AntigravityTray.exe"
set "LOCAL_EXE=%SCRIPT_DIR%windows-app\AntigravityTray.exe"

if exist "%INSTALLED_EXE%" (
    start "" "%INSTALLED_EXE%" %*
    exit /b 0
)

if exist "%LOCAL_EXE%" (
    start "" "%LOCAL_EXE%" %*
    exit /b 0
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT_DIR%windows-app\build_windows.ps1" -Install
