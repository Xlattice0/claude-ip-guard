<div align="center">

<img src="docs/logo.png" width="96" alt="Claude IP Guard Logo" />

# Claude IP Guard v1.0.0

**专为 Windows Claude 桌面端打造的轻量级实时出口 IP 防封守护工具**

基于原生 C# / WPF 构建的 Claude 珊瑚橙 (`#D97757`) 暖白悬浮卡片界面  
提供 **本地 250ms 断流强杀 × `claude.ai` 同分流线路监测**，防止因代理掉线、系统代理关闭或节点暗中切换导致的账号风控与封号风险。

[![Version](https://img.shields.io/badge/Version-1.0.0-D97757)](../../releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0078D4)](../../releases)
[![UI](https://img.shields.io/badge/UI-C%23%20WPF-68217A)](#)
[![License](https://img.shields.io/badge/License-MIT%20Open%20Source-10B981)](LICENSE)

**简体中文** | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [Русский](README.ru.md)

</div>

---

## 界面预览

<div align="center">
  <img src="docs/screenshots/main_guard.png" width="380" alt="Claude IP Guard 主界面" />
</div>

---

## 核心特性

- **双层实时防漏监测**
  - **本地毫秒级巡检（250ms）**：实时监测 Windows 系统代理开关、本地代理端口（支持 HTTP / SOCKS5 混合端口）及 TUN 虚拟网卡状态；一旦代理断开，**0 延迟强杀 `claude.exe` 及关联子进程树**。
  - **远端分流轮询（默认 3 秒）**：直接请求 `https://claude.ai/cdn-cgi/trace`（禁用连接池复用）探测真实出口 IP 与国家代码，确保严格匹配代理软件针对 `claude.ai` 的分流规则。
- **完全自主的 IP 控制权**
  - 支持 **根据本机代理自动获取并锁定**（自带受限高危地区防呆提醒），也支持 **手动设置目标 IP / 网段 / 国家**。
  - 提供三档判定严格度：`单 IP 锁定`（默认）、`同网段 /24`、`锁定国家`。
- **防误开持续封锁 & 安全启动**
  - 触发强杀后立即进入持续封锁状态，在 IP 恢复合规前自动拦截任何试图重新启动的 `claude.exe`；IP 恢复正常后自动解除。
  - 点击 **“安全启动 Claude”** 先实时核验出口 IP 合规再拉起客户端（自动兼容传统 `.exe` 安装版与 Microsoft Store 版）。
- **可选开屏动画 & 娘化主题**
  - 设置页内置 **“Claude 娘化主题背景”** 与 **“启动 Claude 播放开屏动画”** 独立开关，**可由用户自由选择是否开启**。

---

## 下载与使用

前往 [Releases](../../releases) 页面按需下载：

1. **`ClaudeIPGuard-v1.0.0-Windows-with-Splash.zip`（完整版 · 含开屏动画）**：解压后双击 `ClaudeIPGuard.exe` 即可使用（可在 `⚙` 设置中随时开关开屏动画）。
2. **`ClaudeIPGuard.exe`（纯净单文件版 · 无开屏动画）**：约 840 KB 零依赖单文件，专注于实时 IP 防封守护。

### 自行从源码编译

无需安装 Visual Studio，使用 Windows 自带 .NET Framework 4.x `csc.exe` 即可一键编译：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

---

## 引用与开源致谢

本项目遵循 **MIT** 开源协议，在开发与视觉设计中引用或参考了以下优秀开源项目：

- **开屏动画引擎（`splash/`）**：引用自 [Inanis404/claude-desktop-splash](https://github.com/Inanis404/claude-desktop-splash)
- **Claude 娘化背景主题（`src/moe_bg.jpg`）**：引用自 [Inanis404/claude-moe-theme](https://github.com/Inanis404/claude-moe-theme)
- **Q 版 Claudia 图标原型**：参考自 [kirito1207/claudia-pet](https://github.com/kirito1207/claudia-pet)
- **Cloudflare Trace 出口探测方案**：借鉴自 [jason5ng32/MyIP](https://github.com/jason5ng32/MyIP)
