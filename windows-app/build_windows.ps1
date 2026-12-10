<#
.SYNOPSIS
    Zero-dependency build & install script for Antigravity Switcher CN (Windows Tray).
    Uses Windows built-in .NET Framework 4.x csc.exe (no Visual Studio, Python, or Node required).
#>
param(
    [switch]$Install,
    [switch]$RunSelfTest,
    [switch]$EnableStartup,
    [string]$OutputPath = "",
    [string]$Compiler = ""
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoDir = Split-Path -Parent $ScriptDir
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $ScriptDir "AntigravityTray.exe"
}

function Find-CscCompiler([string]$preferred) {
    if (-not [string]::IsNullOrWhiteSpace($preferred)) {
        if (Test-Path $preferred) { return $preferred }
        throw "Specified csc.exe not found: $preferred"
    }
    $winDir = $env:WINDIR
    if ([string]::IsNullOrWhiteSpace($winDir)) { $winDir = "C:\Windows" }
    $candidates = @(
        (Join-Path $winDir "Microsoft.NET\Framework64\v4.0.30319\csc.exe"),
        (Join-Path $winDir "Microsoft.NET\Framework\v4.0.30319\csc.exe")
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    $cmd = Get-Command "csc.exe" -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw "未找到 Windows 系统内置的 .NET Framework 4.x C# 编译器 (csc.exe)。请确认系统为 Windows 10/11。"
}

$csc = Find-CscCompiler $Compiler
Write-Host "🔨 检测到 C# 编译器: $csc" -ForegroundColor Cyan

$sourceFiles = @(
    (Join-Path $ScriptDir "Models.cs"),
    (Join-Path $ScriptDir "WinCredManager.cs"),
    (Join-Path $ScriptDir "QuotaService.cs"),
    (Join-Path $ScriptDir "SwitcherEngine.cs"),
    (Join-Path $ScriptDir "AppleUi.cs"),
    (Join-Path $ScriptDir "TrayApp.cs")
)

foreach ($sf in $sourceFiles) {
    if (-not (Test-Path $sf)) {
        throw "缺少源码文件: $sf"
    }
}

$manifestPath = Join-Path $ScriptDir "app.manifest"
$iconPath = Join-Path $ScriptDir "app.ico"
$outDir = Split-Path -Parent $OutputPath
if (-not [string]::IsNullOrWhiteSpace($outDir) -and -not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

# Stop running AntigravityTray if we are overwriting the target exe
try {
    $targetFull = [System.IO.Path]::GetFullPath($OutputPath)
    Get-Process -Name "AntigravityTray" -ErrorAction SilentlyContinue | ForEach-Object {
        try {
            if ($_.Path -and ([System.IO.Path]::GetFullPath($_.Path) -ieq $targetFull)) {
                $_.Kill()
                $_.WaitForExit(3000) | Out-Null
            }
        } catch {}
    }
} catch {}

$cscArgs = @(
    "/nologo",
    "/utf8output",
    "/optimize+",
    "/target:winexe",
    "/platform:anycpu",
    "/out:$OutputPath",
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Web.Extensions.dll",
    "/reference:System.Management.dll",
    "/reference:System.Net.Http.dll",
    "/reference:Microsoft.VisualBasic.dll"
)
if (Test-Path $manifestPath) {
    $cscArgs += "/win32manifest:$manifestPath"
}
if (Test-Path $iconPath) {
    $cscArgs += "/win32icon:$iconPath"
}
$cscArgs += $sourceFiles

Write-Host "⚙️  正在编译 AntigravityTray.exe..." -ForegroundColor Yellow
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe 编译失败 (退出码: $LASTEXITCODE)"
}
if (-not (Test-Path $OutputPath)) {
    throw "编译完成但未生成目标文件: $OutputPath"
}

$exeInfo = Get-Item $OutputPath
Write-Host ("✅ 编译成功: {0} ({1:N1} KB)" -f $exeInfo.FullName, ($exeInfo.Length / 1KB)) -ForegroundColor Green

if ($RunSelfTest) {
    $reportPath = Join-Path ([System.IO.Path]::GetTempPath()) ("agy_tray_selftest_" + [Guid]::NewGuid().ToString("N") + ".txt")
    Write-Host "🧪 运行内置自测 (--self-test)..." -ForegroundColor Cyan
    $proc = Start-Process -FilePath $OutputPath -ArgumentList @("--self-test", "--self-test-out", $reportPath) -Wait -PassThru -NoNewWindow
    if (Test-Path $reportPath) {
        Get-Content $reportPath -Encoding UTF8 | ForEach-Object { Write-Host $_ }
        Remove-Item $reportPath -Force -ErrorAction SilentlyContinue
    }
    if ($proc.ExitCode -ne 0) {
        throw "自测失败 (退出码: $($proc.ExitCode))"
    }
    Write-Host "✅ 所有 Windows 内置自测通过！" -ForegroundColor Green
}

if ($Install) {
    $installDir = Join-Path $env:LOCALAPPDATA "AntigravitySwitcherCN"
    if (-not (Test-Path $installDir)) {
        New-Item -ItemType Directory -Path $installDir -Force | Out-Null
    }
    $installedExe = Join-Path $installDir "AntigravityTray.exe"

    # Stop any running AntigravityTray before replacing binary
    Get-Process -Name "AntigravityTray" -ErrorAction SilentlyContinue | ForEach-Object {
        try {
            $_.CloseMainWindow() | Out-Null
            if (-not $_.WaitForExit(1500)) {
                $_.Kill()
                $_.WaitForExit(2000) | Out-Null
            }
        } catch {}
    }
    Start-Sleep -Milliseconds 300

    Copy-Item -Path $OutputPath -Destination $installedExe -Force
    Write-Host "📦 已安装到: $installedExe" -ForegroundColor Green

    # Create Desktop & Start Menu shortcuts
    try {
        $shell = New-Object -ComObject WScript.Shell
        $desktopPath = [Environment]::GetFolderPath("Desktop")
        $startMenuPath = Join-Path ([Environment]::GetFolderPath("Programs")) "Antigravity 账号切换器.lnk"
        $shortcuts = @(
            (Join-Path $desktopPath "Antigravity 账号切换器.lnk"),
            $startMenuPath
        )
        foreach ($lnkPath in $shortcuts) {
            try {
                $sc = $shell.CreateShortcut($lnkPath)
                $sc.TargetPath = $installedExe
                $sc.WorkingDirectory = $installDir
                $sc.IconLocation = "$installedExe,0"
                $sc.Description = "Antigravity 多账号切换与额度监控（系统托盘版）"
                $sc.Save()
            } catch {}
        }
        Write-Host "✓ 已在桌面和开始菜单创建快捷方式" -ForegroundColor Green
    } catch {
        Write-Host "⚠️ 创建快捷方式时出错，可直接运行: $installedExe" -ForegroundColor Yellow
    }

    if ($EnableStartup) {
        $runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
        Set-ItemProperty -Path $runKey -Name "AntigravitySwitcherCN" -Value "`"$installedExe`""
        Write-Host "✓ 已启用开机自启" -ForegroundColor Green
    }

    Write-Host "🚀 正在启动系统托盘应用..." -ForegroundColor Cyan
    Start-Process -FilePath $installedExe -WorkingDirectory $installDir
    Write-Host "🎉 安装完成！请在任务栏右下角系统托盘中点击 Antigravity 图标打开面板。" -ForegroundColor Green
}
