<div align="center">

# 🚀 Antigravity Account Switcher（中文增强版）

**跨平台支持 Windows 10/11 & macOS 的 Google Antigravity 原生系统托盘 / 菜单栏多账号切换与额度监控工具**  
支持 **Gemini / Claude & GPT** 双组 5 小时与周限额实时环形进度展示、每分钟自动刷新、低风险模式与一键极速切号；Windows 版全新升级 **Apple 液态玻璃（Liquid Glass）** 设计语言。

[![Windows](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(Liquid%20Glass%20Tray)-0078D6?logo=windows&style=for-the-badge)](https://github.com/congge114/antigravity-switcher-cn/releases)
[![macOS](https://img.shields.io/badge/Platform-macOS%20(Apple%20Silicon%20%7C%20Intel)-black?logo=apple&style=for-the-badge)](https://apple.com)
[![Linux](https://img.shields.io/badge/Platform-Linux%20(CLI%20%2F%20Desktop)-FCC624?logo=linux&logoColor=black&style=for-the-badge)](#-其他平台linux)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg?style=for-the-badge)](LICENSE)
[![Upstream](https://img.shields.io/badge/Based_on-m4tinbeigi--official-0969da?style=for-the-badge&logo=github)](https://github.com/m4tinbeigi-official/antigravity-account-switcher)

</div>

---

## 🖥️ 平台与分支说明

本项目已完整支持 **Windows 10 / 11** 与 **macOS** 双平台原生客户端（同时保留 Linux 脚本）：

| 平台 | 客户端形态 | 源码分支 / 目录 | 安装方式 |
| --- | --- | --- | --- |
| **Windows 10 / 11** | 零依赖纯 C# 原生系统托盘单文件（`AntigravityTray.exe`，Apple 液态玻璃 UI） | [`windows` 分支](https://github.com/congge114/antigravity-switcher-cn/tree/windows) · `windows-app/` | 直接下载 [Windows Release](https://github.com/congge114/antigravity-switcher-cn/releases) 或运行 `install.bat` |
| **macOS** | 原生 Swift 菜单栏弹窗（`NSPopover` + `WKWebView`）与 `.app` 切换器 | [`master` 分支](https://github.com/congge114/antigravity-switcher-cn/tree/master) · `menubar-app/` | 运行 `./install.sh` 一键编译安装 |
| **Linux** | 终端 CLI 与桌面启动脚本 | `master` 分支 · `switcher_core.py` | 运行 `./install.sh` 或 `AntigravitySwitcher.sh` |

---

## 🙏 鸣谢 / Acknowledgements

本项目基于 **[Matin Beigi / Rick Sanchez (`@m4tinbeigi-official`)](https://github.com/m4tinbeigi-official)** 开源的 **[antigravity-account-switcher](https://github.com/m4tinbeigi-official/antigravity-account-switcher)**（MIT License）进行二次开发与中文增强。

- 衷心感谢原作者提供了扎实的多平台钥匙串读写、桌面切换器与 macOS 菜单栏基础框架！如果这个工具对你有帮助，也欢迎前往 **[原仓库](https://github.com/m4tinbeigi-official/antigravity-account-switcher)** 点一个 ⭐ Star 支持原作者。
- 感谢 **[`aqua5230/usage`](https://github.com/aqua5230/usage)** 提供的开源思路参考（通过官方 `agy -p /usage --output-format json` 获取完整分组与 Gemini 周限额）。

> This repository is an enhanced Chinese fork based on [`m4tinbeigi-official/antigravity-account-switcher`](https://github.com/m4tinbeigi-official/antigravity-account-switcher) by **Matin Beigi / Rick Sanchez (`@m4tinbeigi-official`)**, licensed under the [MIT License](LICENSE). All original copyright notices are preserved in [LICENSE](LICENSE).

---

## ✨ 核心特性（Windows & macOS 通用）

针对 **Windows 10/11 & macOS + Antigravity Desktop 2.x** 深度打磨：

- 🇨🇳 **全中文界面**：系统托盘 / 菜单栏弹窗、内嵌设置、账号保存与添加向导、系统通知与详情页全面汉化。
- 📊 **精准四项额度采集（接入官方 `agy` CLI）**：
  - 当前登录账号优先调用官方 `agy -p /usage --output-format json`（**0 token 消耗、不触发模型调用**），完整读取 **Gemini 5h / Gemini 周 / Claude 5h / Claude 周**，与 Antigravity 官方「使用量」面板一致。
  - HTTP 降级路径接入 `v1internal:retrieveUserQuotaSummary`，修复原版将 Claude 5h 误标为周限额的问题。
  - **每个账号独立卡片展示双组四项额度**：彩色环形进度条 + 剩余百分比 + 实时重置倒计时。
- 🛡️ **低风险模式（默认开启）**：
  - 平时打开面板自动刷新仅查询**当前正在登录的 1 个账号**；其他未登录账号 **0 网络请求**，避免同 IP 下高频多号轮询触发风控。
  - 切号前自动抓拍离开账号的四项额度快照，并根据 `reset_iso` 在本地自动递减倒计时，超过重置时间后自动推算为 `100% 剩余 · 已重置`。
  - 点击右上角 **刷新** 按钮可随时执行一次强制全量实时查询（不改变低风险开关状态）。
- ⏱️ **每分钟自动刷新（默认开启，可自由开关）**：
  - 后台每 60 秒静默刷新一次**当前登录账号**的实时额度，自动更新托盘/菜单栏图标进度环与悬停提示，并在系统休眠时自动暂停、唤醒后恢复。
- ⚡ **兼容 Agy Powertools 与极速切号**：
  - 切号前自动捕获并保留主进程启动参数（如 `--remote-debugging-port=0`、`--proxy-server=...`），采用先彻底退出再写系统凭据并并行预刷新 Token 的流程，避免切号后二次重启或插件掉线。

---

## 🪟 Windows 10 / 11 专属特性（`windows` 分支 · `v1.2.0-windows`）

Windows 版为**零依赖纯 C# 原生系统托盘单文件（`AntigravityTray.exe`，~390KB）**，无需安装 Python、Node.js 或 .NET SDK，无需管理员权限：

- ✨ **Apple 液态玻璃（Liquid Glass）美学重构**：
  - 支持 **液态玻璃**（实时桌面采样 + 边缘曲率折射 + 棱镜 RGB 色散 + 菲涅尔角边高光）、**毛玻璃**、**不透明** 三种背板材质，切换即时生效并持久化保存。
  - 顶栏右上角常驻 **☀/☾ 亮暗双形态**一键切换，同步作用于弹窗、右键菜单、保存对话框与 HTML 详情面板。
  - 按键内置微凸透镜按压反馈、指针跟随光晕、点击水波纹，以及 iOS 26 风格水滴形变拨片开关与弹性分段滑块。
- ⚙️ **清爽主面板 + 内嵌设置页**：
  - 主面板专注展示账号额度与底部胶囊操作栏，点击右上角 `⚙` 齿轮在原弹窗内平滑切入设置页（支持 `< 返回`、`完成` 或 `Esc` 返回）。
  - 设置页集中收纳 **背板材质（液态玻璃 / 毛玻璃 / 不透明）** 与 **基础设置（每分钟自动刷新 / 低风险模式 / 开机自动启动）**，亮暗按钮仍保留在顶栏原位方便随时预览。
- 🎨 **专属液态玻璃应用图标**：内置 `16 / 24 / 32 / 48 / 64 / 128 / 256 px` 多分辨率 `.ico` 图标，桌面快捷方式、任务栏与托盘动态进度环统一视觉风格。
- 🔧 **Windows 凭据与切号深度修复**：
  - 完整兼容 Windows 凭据管理器原生 UTF-8 / UTF-16LE JSON 与 `go-keyring-base64:` 双格式读写，刷新 Token 时保持原格式不破坏，彻底修复「无法确定当前账号邮箱」问题。
  - 切号时使用原生 `CloseMainWindow()` 优雅关闭并等待 `language_server` 与 `lockfile` 完全释放，通过独立 Shell（`UseShellExecute = true`）重新拉起 Antigravity 并自动置顶前台窗口，避免子进程继承句柄或窗口藏在后台/早退。
  - 完整适配高 DPI（100% / 125% / 150% / 200%）缩放与中文路径。

---

## 🍎 macOS 专属特性（`master` 分支）

- 🎨 **原生深色菜单栏弹窗（`NSPopover`）**：先读缓存秒开、点击外部区域或按 `Esc` 自动收起；自定义原生矢量模板图标自动适配浅色/深色菜单栏。
- 🪟 **独立原生 `WKWebView` 详情窗口**：点击「📊 详情」弹出独立深色窗口，内置实时刷新按钮，不占用浏览器标签页。
- 🔧 **macOS 环境稳定性修复**：显式加载 `/etc/ssl/cert.pem` 解决 `SSL: CERTIFICATE_VERIFY_FAILED`，优化代理并发与 TLS 重试，精准匹配 Keychain 续期后的当前账号。

---

## 📦 安装方法

### 🪟 Windows 10 / 11（推荐）

#### 方式一：直接下载预编译单文件（最简单）
前往 **[Releases](https://github.com/congge114/antigravity-switcher-cn/releases)** 页面下载最新的 **`AntigravityTray.exe`**（如 `v1.2.0-windows`），放到任意目录双击即可在任务栏右下角系统托盘运行（也可创建桌面快捷方式或在设置页开启「开机自动启动」）。

#### 方式二：从 `windows` 分支零依赖一键编译安装
```bat
git clone -b windows https://github.com/congge114/antigravity-switcher-cn.git
cd antigravity-switcher-cn
install.bat
```
`install.bat` 会调用 Windows 10/11 系统自带的 `.NET Framework 4.x csc.exe` 编译生成带完整图标的 `AntigravityTray.exe`，安装到 `%LOCALAPPDATA%\AntigravitySwitcherCN\`，自动创建桌面与开始菜单快捷方式并启动托盘应用。

---

### 🍎 macOS

#### 环境要求
- macOS（Apple Silicon `arm64` / Intel `x86_64`）
- Python 3
- Xcode Command Line Tools（提供 `swiftc`，用于编译原生菜单栏应用）
- 已安装 **Google Antigravity**（建议同时安装 `agy` CLI 以获取完整 Gemini 周限额）

#### 一键安装
```bash
git clone https://github.com/congge114/antigravity-switcher-cn.git
cd antigravity-switcher-cn
./install.sh
```
安装脚本会自动完成：
1. 编译并安装 `/Applications/AntigravitySwitcher.app`（及桌面快捷方式 `~/Desktop/AntigravitySwitcher.app`）
2. 编译并启动原生菜单栏应用 `/Applications/AntigravityMenuBar.app`
3. 注册命令行快捷指令 `agy-switch`（位于 `/opt/homebrew/bin`、`/usr/local/bin` 或 `~/.local/bin`）

#### 可选功能 · 自动切号与任务续跑

菜单栏的「自动切号」每分钟检查当前账号。5 小时或周剩余额度任一项达到阈值（默认 5%）时，会实时查询备用账号，包括已开启「低风险」的情况。优先选择两项实时额度都高于阈值的账号。备用账号只返回部分数据时，可结合有明确重置时间的模型池估算值和同账号、同模型组尚未过期的缓存。两项都必须高于阈值，完全离线的账号不参与。切换后会重新核对登录账号和两项实时额度，复核未通过时不会自动提交任务。切号需要重启 Antigravity，可能中断未保存的工作。

「自动续跑」需要 macOS、系统 Python 3.9 或更高版本、支持 [Hooks](https://antigravity.google/docs/hooks/) 的 Antigravity App 和支持流式输入的 [AGY CLI](https://antigravity.google/docs/cli/headless/)。仅在所有已保存账号均属于你且允许共享任务上下文时运行以下命令。

```bash
/usr/bin/python3 setup_resume.py --enable-for-saved-accounts
```

- 脚本开启自动刷新、自动切号与续跑，并在 `~/.gemini/config/hooks.json` 中添加独立配置组。保留仓库路径，移动仓库或改变共享账号范围后需重新运行。重新打开菜单栏弹窗同步设置。
- 检测到单个桌面任务时优先跟随任务模型组。额度不足且有可用账号时，尝试在下一次模型调用前保存进度。用户取消、等待确认、后台任务尚未结束或多个任务并行时不会自动重放。
- 切号后在原工作目录调用 AGY CLI。有匹配的本地 CLI 会话时按 ID 继续，否则用用户要求、可见回复和工具进度建立新会话。结果在菜单栏「续跑结果」中查看。原桌面窗口不会同步显示 CLI 的执行过程。
- 新账号会收到任务上下文。检查点和最近一次结果保存在 `~/.gemini/accounts/task_resume/`。请避免跨账号处理受限内容。长命令无法保证无缝恢复，涉及外部操作时应核对执行结果。
- 可在菜单栏暂停续跑，或运行 `/usr/bin/python3 setup_resume.py --disable` 关闭自动切号和续跑并移除本工具的 Hooks。已提交的任务不会被终止。

#### 查看暂停记录（macOS）

在菜单栏点击「暂停记录」，按停止时间、项目名和对话短 ID 区分任务。桌面任务识别兼容 `transcript.jsonl` 与 `transcript_full.jsonl`。新版只根据实际收到的任务事件建立记录，旧版漏掉的对话不保证能找回。

| 状态 | 处理方式 |
| --- | --- |
| 刚停下 | 因额度耗尽或为切号主动暂停，且 AGY 已确认后台工作全部结束。停止后 10 分钟内可自动续跑，仍需通过账号与额度检查。 |
| 历史 · 待确认 | 满 10 分钟，或另一个会话已开始。没有其他任务时，可选中记录，点击「用当前账号续跑」并确认。 |
| 已有新进展、已取消或已提交 | 不再根据旧进度重复执行。 |

如果显示「后台任务未结束」，切换器会等候 AGY 确认空闲。仅凭对话文件停止写入，无法判断后台命令已经执行完毕。

暂停记录保存在本机，按对话保留最近一次状态，最多 100 条、最长 30 天。可以运行 `agy-switch --resume-history` 查看记录。排查漏切时可查看 `~/.gemini/accounts/auto_decisions.jsonl`，其中包含时间、账号序号、额度和判断结果。分享日志前请检查隐私信息。

离线验证使用临时账号与模拟进程，不执行真实切号。

```bash
/usr/bin/python3 -B tests/test_auto_switch.py
/usr/bin/python3 -B tests/test_task_resume.py
```

### 🐧 其他平台（Linux）
Linux 用户可直接使用 `master` 分支中的 `./install.sh` 与 `AntigravitySwitcher.sh`。

---

## 🎮 使用说明

### 1. Windows 系统托盘 / macOS 顶部菜单栏（推荐）
- **左键点击**任务栏右下角托盘图标（Windows）或顶部菜单栏图标（macOS）：打开多账号额度弹窗。
  - 点击非当前账号卡片即可直接切换账号（Windows 右键卡片还支持直接切换或删除）。
  - **Windows 顶栏按钮**：`⚙` 打开内嵌设置页（切换 `液态玻璃 / 毛玻璃 / 不透明` 背板材质，管理 `每分钟自动刷新 / 低风险模式 / 开机自动启动`）；`☀/☾` 一键切换深色/浅色模式；`↻` 跳过缓存执行一次全量实时刷新。
  - **底部快捷操作**：`+ 添加账号` / `保存当前` / `详情` / `打开` / `退出`。
- **右键点击**托盘/菜单栏图标：打开快捷菜单（Windows 支持直接切换外观材质、亮暗模式、开机自启与退出）。

> **关于非活跃账号的 `Gemini 周限额`**：Google 的直接 HTTP 接口目前仅返回 `Claude/GPT` 的周限额与 `Gemini 5h`，不返回 `Gemini 周限额`。只需切到某个账号登录过一次，工具就会自动通过官方 `agy -p /usage` 记录该号的 `Gemini 周限额` 快照并持续在本地保留与倒计时。

### 2. 命令行模式（CLI）

**Windows（`AntigravityTray.exe`）：**
```powershell
.\AntigravityTray.exe --usage-json                 # 输出多账号额度 JSON（遵守低风险设置）
.\AntigravityTray.exe --usage-json --force --all   # 低风险模式下强制单次全量查询
.\AntigravityTray.exe --list                       # 列出已保存账号
.\AntigravityTray.exe --save                       # 保存当前已登录账号
.\AntigravityTray.exe --switch user@gmail.com      # 切换到指定账号
.\AntigravityTray.exe --self-test                  # 运行内置 9 项安全与凭据自测
```

**macOS（`agy-switch`）：**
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

- 切换器在本机运行。开启任务续跑后，AGY CLI 会将续跑上下文提交给所选模型服务。
- 所有账号凭据、缓存与设置均仅保存在你的本机 `~/.gemini/accounts/` 目录及系统钥匙串 / Windows 凭据管理器中（`.gitignore` 已忽略 `*.token`、`manifest.json`、`usage_cache.json` 等敏感文件，**请勿手动提交个人凭据**）。
- 请求仅发往 Google 官方认证/额度接口或本机 `agy` CLI。

---

## ⚠️ 风险提示（重要）

- 本工具仅供学习交流与个人多账号额度查看使用。
- **频繁在同一设备 / 同一 IP 下轮换多个 Google 账号以规避配额限制，可能违反 Google 服务条款并触发账号风控/禁用**。
- 强烈建议保持开启 **「低风险」** 模式，减少不必要的全量刷新与高频切号，妥善保护主力 Google 账号。

---

## 📄 开源协议 / License

本项目沿用原仓库的 **[MIT License](LICENSE)** 开源协议，保留原作者 **Matin Beigi (`@m4tinbeigi-official`)** 的全部版权声明。
