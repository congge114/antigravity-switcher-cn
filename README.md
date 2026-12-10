<div align="center">

# 🚀 Antigravity Account Switcher（中文增强版）

**专为 macOS / Windows Google Antigravity 打造的原生菜单栏与系统托盘多账号切换 & 额度监控工具**  
支持 **Gemini / Claude & GPT** 双组 5 小时与周限额实时环形进度展示、每分钟自动刷新、低风险模式与一键极速切号。

[![macOS](https://img.shields.io/badge/Platform-macOS%20(Apple%20Silicon%20%7C%20Intel)-black?logo=apple&style=for-the-badge)](https://apple.com)
[![Windows](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(Zero--Dep%20Tray)-0078D6?logo=windows&style=for-the-badge)](https://github.com/congge114/antigravity-switcher-cn/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg?style=for-the-badge)](LICENSE)
[![Upstream](https://img.shields.io/badge/Based_on-m4tinbeigi--official-0969da?style=for-the-badge&logo=github)](https://github.com/m4tinbeigi-official/antigravity-account-switcher)

</div>

---

## 🙏 鸣谢 / Acknowledgements

本项目基于 **[Matin Beigi / Rick Sanchez (`@m4tinbeigi-official`)](https://github.com/m4tinbeigi-official)** 开源的 **[antigravity-account-switcher](https://github.com/m4tinbeigi-official/antigravity-account-switcher)**（MIT License）进行二次开发与中文增强。

- 衷心感谢原作者提供了扎实的多平台钥匙串读写、桌面切换器与 macOS 菜单栏基础框架！如果这个工具对你有帮助，也欢迎前往 **[原仓库](https://github.com/m4tinbeigi-official/antigravity-account-switcher)** 点一个 ⭐ Star 支持原作者。
- 感谢 **[`aqua5230/usage`](https://github.com/aqua5230/usage)** 提供的开源思路参考（通过官方 `agy -p /usage --output-format json` 获取完整分组与 Gemini 周限额）。

> This repository is an enhanced Chinese fork based on [`m4tinbeigi-official/antigravity-account-switcher`](https://github.com/m4tinbeigi-official/antigravity-account-switcher) by **Matin Beigi / Rick Sanchez (`@m4tinbeigi-official`)**, licensed under the [MIT License](LICENSE). All original copyright notices are preserved in [LICENSE](LICENSE).

---

## ✨ 中文增强版新增与优化

在原版功能基础上，针对 **macOS & Windows 10/11 + Antigravity Desktop 2.x** 做了以下重点增强：

- 🇨🇳 **全中文界面**：菜单栏弹窗、桌面切换器、添加账号向导、系统通知与原生详情窗口全面汉化。
- 🎨 **全新原生深色菜单栏弹窗（`NSPopover`）**：
  - 点击顶部菜单栏图标即刻弹出（先读缓存秒开，再按需后台刷新）。
  - **每个账号独立卡片，清晰展示双组四项额度**：
    - `Gemini`：`5h` 剩余百分比 + 圆形进度环 + 重置倒计时 ｜ `周` 剩余百分比 + 圆形进度环 + 重置倒计时
    - `Claude`：`5h` 剩余百分比 + 圆形进度环 + 重置倒计时 ｜ `周` 剩余百分比 + 圆形进度环 + 重置倒计时
  - 支持悬停查看完整邮箱与四项具体重置时间点；**点击弹窗外部任意区域、切换应用或按 `Esc` 自动收起**。
  - **自定义原生矢量菜单栏图标**：Antigravity 弧形「A」标志 + 外圈动态 5 小时剩余额度圆环（`isTemplate` 模板模式，自动适配浅色/深色菜单栏）。
- 📊 **精准四项额度采集（接入官方 `agy` CLI）**：
  - 当前登录账号优先调用官方 `agy -p /usage --output-format json`（**0 token 消耗、不触发模型调用**），完整读取 **Gemini 5h / Gemini 周 / Claude 5h / Claude 周**，与 Antigravity 官方「使用量」面板一致。
  - HTTP 降级路径接入 `v1internal:retrieveUserQuotaSummary`，修复原版将 Claude 5h 误标为周限额的问题。
- 🛡️ **低风险模式（默认开启）**：
  - **平时打开弹窗自动刷新**：仅查询**当前正在登录的 1 个账号**；其他未登录账号 **0 网络请求**，避免同 IP 下频繁多号轮询触发风控。
  - **退出/切号前自动抓拍快照**：保留非活跃账号离开时的四项额度快照，并根据 `reset_iso` 在**本地自动递减倒计时**；超过重置时间点后自动推算为 `100% 剩余 · 已重置`。
  - **手动点「🔄 刷新」**：即使勾选了低风险模式，手动点击刷新按钮仍会执行一次强制全量实时查询（且不改变低风险开关状态）。
- ⏱️ **每分钟自动刷新（默认开启，可一键开关）**：
  - 弹窗顶部提供「自动刷新」勾选框，后台每 60 秒静默刷新一次**当前登录账号**的实时额度（强制 `--active-only`，绝不轮询其他未登录账号），自动更新顶部菜单栏圆环与悬停额度提示。
  - 切号期间自动避让、弹窗展开时原地平滑刷新不闪烁，并在 Mac 休眠时自动暂停、唤醒后恢复刷新。
- 🪟 **独立原生 `WKWebView` 详情窗口**：点击「📊 详情」直接弹出独立深色 macOS 窗口，不再跳转占用 Safari / Chrome 标签页，内置刷新按钮可实时重新拉取。
- 🔧 **稳定性与兼容性修复**：
  - 修复 macOS Python 环境缺少系统根证书导致的 `SSL: CERTIFICATE_VERIFY_FAILED` 问题（显式加载 `/etc/ssl/cert.pem`）。
  - 优化代理环境下的并发度与 TLS 握手自动重试。
  - 修复 Antigravity 自动续期 Keychain `access_token` 后识别出重复「当前账号」的问题（改为结合 `refresh_token` 与 `id_token_email` 精准匹配）。
  - **兼容 Agy Powertools 与 ~2.7s 极速切号**：切号前自动保留主进程启动参数（如 `--remote-debugging-port=0`、`--proxy-server=...`），采用先彻底退出再写钥匙串并并行预刷新 Token 的流程，避免切号后二次重启或插件掉线。

---

## 📦 安装方法（macOS）

### 环境要求
- macOS（Apple Silicon `arm64` / Intel `x86_64`）
- Python 3
- Xcode Command Line Tools（提供 `swiftc`，用于编译原生菜单栏应用）
- 已安装 **Google Antigravity**（建议同时安装 `agy` CLI 以获取完整 Gemini 周限额）

### 一键安装
```bash
git clone https://github.com/congge114/antigravity-switcher-cn.git
cd antigravity-switcher-cn
./install.sh
```

安装脚本会自动完成：
1. 编译并安装 `/Applications/AntigravitySwitcher.app`（及桌面快捷方式 `~/Desktop/AntigravitySwitcher.app`）
2. 编译并启动原生菜单栏应用 `/Applications/AntigravityMenuBar.app`
3. 注册命令行快捷指令 `agy-switch`（位于 `/opt/homebrew/bin`、`/usr/local/bin` 或 `~/.local/bin`）

> 如需查看 Linux 原始脚本用法，可直接使用仓库中的 `install.sh` 与 `AntigravitySwitcher.sh`。

---

## 🪟 安装方法（Windows 10 / 11 原生系统托盘版）

Windows 版采用**零依赖纯 C# 原生托盘单文件（`AntigravityTray.exe`，~200KB）**，与 macOS 菜单栏版功能 1:1 对标：
- 无需安装 Python、Node.js 或 .NET SDK，无需管理员权限。
- 直接通过 Win32 `advapi32.dll` 读写 Windows 凭据管理器（精准适配 `gemini:antigravity` UTF-8 凭据格式，并自动兼容保留 Agy Powertools 的 `--remote-debugging-port=0` 启动参数）。
- 任务栏右下角动态矢量进度环图标（自适应浅色/深色任务栏）+ 暗黑圆角弹出面板 + 四项彩色圆环 + 每分钟自动刷新 + 低风险模式 + 右键一键「开机自启」。

### 方式一：直接下载预编译单文件（最简单）
前往 **[Releases](https://github.com/congge114/antigravity-switcher-cn/releases)** 页面下载最新的 **`AntigravityTray.exe`**，双击即可在任务栏右下角托盘运行。

### 方式二：源码零依赖一键编译安装
```bat
git clone https://github.com/congge114/antigravity-switcher-cn.git
cd antigravity-switcher-cn
install.bat
```
`install.bat` 会自动调用 Windows 10/11 系统自带的 `.NET Framework 4.x csc.exe` 编译生成 `AntigravityTray.exe`，安装到 `%LOCALAPPDATA%\AntigravitySwitcherCN\` 并创建桌面/开始菜单快捷方式，随后直接启动托盘应用。

---

## 🎮 使用说明

### 1. 顶部菜单栏（推荐）
- **左键点击**顶部菜单栏图标：打开多账号额度弹窗。
  - 点击非当前账号卡片即可直接切换账号。
  - 勾选/取消 **「低风险」**：控制平时自动刷新是否仅查当前账号（配置保存于 `~/.gemini/accounts/settings.json`）。
  - 点击 **「🔄 刷新」**：跳过 45 秒缓存，执行一次全量实时刷新。
  - 底部快捷按钮：`➕ 添加账号` / `💾 保存当前` / `📊 详情` / `🚀 打开` / `退出`。
- **右键点击**顶部菜单栏图标：快速退出菜单栏应用。

> **关于非活跃账号的 `Gemini 周限额`**：Google 的直接 HTTP 接口目前仅返回 `Claude/GPT` 的周限额与 `Gemini 5h`，不返回 `Gemini 周限额`。只需切到某个账号登录过一次，工具就会自动通过官方 `agy -p /usage` 记录该号的 `Gemini 周限额` 快照并持续在本地保留与倒计时。

### 2. 命令行模式（CLI）
```bash
agy-switch --usage                 # 终端查看当前账号额度
agy-switch --usage-gui             # 打开原生 WKWebView 详情窗口
agy-switch --usage-json            # 输出多账号额度 JSON（遵守低风险设置）
agy-switch --usage-json --force    # 跳过 45 秒缓存刷新
agy-switch --usage-json --force --all  # 低风险模式下强制单次全量查询
agy-switch --set-low-risk on       # 开启低风险模式（on/off/true/false）
agy-switch --list                  # 列出已保存账号
agy-switch --switch user@gmail.com # 切换到指定账号
agy-switch --save                  # 保存当前已登录账号
agy-switch --wizard                # 运行交互式添加新账号向导
agy-switch --about                 # 查看关于信息与原作者仓库
```

---

## 🔒 隐私与数据安全

- **100% 本地运行，无任何第三方服务器与遥测**。
- 所有账号凭据、缓存与设置均仅保存在你的本机 `~/.gemini/accounts/` 目录及系统钥匙串中（`.gitignore` 已忽略 `*.token`、`manifest.json`、`usage_cache.json` 等敏感文件，**请勿手动提交个人凭据**）。
- 请求仅发往 Google 官方认证/额度接口或本机 `agy` CLI。

---

## ⚠️ 风险提示（重要）

- 本工具仅供学习交流与个人多账号额度查看使用。
- **频繁在同一设备 / 同一 IP 下轮换多个 Google 账号以规避配额限制，可能违反 Google 服务条款并触发账号风控/禁用**。
- 强烈建议保持开启 **「低风险」** 模式，减少不必要的全量刷新与高频切号，妥善保护主力 Google 账号。

---

## 📄 开源协议 / License

本项目沿用原仓库的 **[MIT License](LICENSE)** 开源协议，保留原作者 **Matin Beigi (`@m4tinbeigi-official`)** 的全部版权声明。
