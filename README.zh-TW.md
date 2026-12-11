<div align="center">

<img src="docs/logo.png" width="96" alt="Claude IP Guard Logo" />

# Claude IP Guard v1.0.0

**專為 Windows Claude 桌面端打造的輕量級即時出口 IP 防封守護工具**

基於原生 C# / WPF 構建的 Claude 珊瑚橙 (`#D97757`) 暖白懸浮卡片介面  
提供 **本地毫秒級斷流強殺 × `claude.ai` 同分流線路監測**，防止因代理斷線、系統代理關閉或節點暗中切換導致的帳號風控與封號風險。

[![Version](https://img.shields.io/badge/Version-1.0.0-D97757)](../../releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0078D4)](../../releases)
[![UI](https://img.shields.io/badge/UI-C%23%20WPF-68217A)](#)
[![License](https://img.shields.io/badge/License-MIT%20Open%20Source-10B981)](LICENSE)

[简体中文](README.md) | **繁體中文** | [English](README.en.md) | [Русский](README.ru.md)

</div>

---

## 介面預覽

<div align="center">
  <img src="docs/screenshots/main_guard.png" width="380" alt="Claude IP Guard 主介面" />
</div>

---

## 核心特性

- **雙層即時防漏監測**
  - **本地毫秒級巡檢（250ms）**：即時監測 Windows 系統代理開關、本地代理連接埠（支援 HTTP / SOCKS5 混合連接埠）及 TUN 虛擬網卡狀態；一旦代理斷開，**0 延遲強殺 `claude.exe` 及關聯子進程樹**。
  - **遠端分流輪詢（預設 3 秒）**：直接請求 `https://claude.ai/cdn-cgi/trace`（停用連線池複用）探測真實出口 IP 與國家代碼，確保嚴格匹配代理軟體針對 `claude.ai` 的分流規則。
- **完全自主的 IP 控制權**
  - 支援 **根據本機代理自動獲取並鎖定**（內建受限高危地區防呆提醒），亦支援 **手動設定目標 IP / 網段 / 國家**。
  - 提供三檔判定嚴格度：`單 IP 鎖定`（預設）、`同網段 /24`、`鎖定國家`。
- **防誤開持續封鎖 & 安全啟動**
  - 觸發強殺後立即進入持續封鎖狀態，在 IP 恢復合規前自動攔截任何試圖重新啟動的 `claude.exe`；IP 恢復正常後自動解除。
  - 點擊 **「安全啟動 Claude」** 先即時核驗出口 IP 合規再拉起客戶端（自動相容傳統 `.exe` 安裝版與 Microsoft Store 版）。
- **可選開屏動畫 & 娘化主題**
  - 設定頁內建 **「Claude 娘化主題背景」** 與 **「啟動 Claude 播放開屏動畫」** 獨立開關，**可由使用者自由選擇是否開啟**。

---

## 下載與使用

前往 [Releases](../../releases) 頁面按需下載：

1. **`ClaudeIPGuard-v1.0.0-Windows-with-Splash.zip`（完整版 · 含開屏動畫）**：解壓後雙擊 `ClaudeIPGuard.exe` 即可使用（可在 `⚙` 設定中隨時開關開屏動畫）。
2. **`ClaudeIPGuard.exe`（純淨單檔版 · 無開屏動畫）**：約 840 KB 零依賴單檔，專注於即時 IP 防封守護。

### 自行從原始碼編譯

無需安裝 Visual Studio，使用 Windows 內建 .NET Framework 4.x `csc.exe` 即可一鍵編譯：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

---

## 引用與開源致謝

本專案遵循 **MIT** 開源協議，在開發與視覺設計中引用或參考了以下優秀開源專案：

- **開屏動畫引擎（`splash/`）**：引用自 [Inanis404/claude-desktop-splash](https://github.com/Inanis404/claude-desktop-splash)
- **Claude 娘化背景主題（`src/moe_bg.jpg`）**：引用自 [Inanis404/claude-moe-theme](https://github.com/Inanis404/claude-moe-theme)
- **Q 版 Claudia 圖示原型**：參考自 [kirito1207/claudia-pet](https://github.com/kirito1207/claudia-pet)
- **Cloudflare Trace 出口探測方案**：借鏡自 [jason5ng32/MyIP](https://github.com/jason5ng32/MyIP)
