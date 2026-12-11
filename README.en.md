<div align="center">

<img src="docs/logo.png" width="96" alt="Claude IP Guard Logo" />

# Claude IP Guard v1.0.0

**A Lightweight Real-Time Exit IP Guardian & Kill-Switch for Claude Desktop on Windows**

Built with native C# / WPF featuring a warm alabaster & **Claude Coral-Orange (`#D97757`)** floating card UI.  
Combines **250ms local proxy/TUN watchdog + `claude.ai` split-tunnel exit IP probing** to prevent accidental account bans caused by proxy drops or silent node switching.

[![Version](https://img.shields.io/badge/Version-1.0.0-D97757)](../../releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0078D4)](../../releases)
[![UI](https://img.shields.io/badge/UI-C%23%20WPF-68217A)](#)
[![License](https://img.shields.io/badge/License-MIT%20Open%20Source-10B981)](LICENSE)

[简体中文](README.md) | [繁體中文](README.zh-TW.md) | **English** | [Русский](README.ru.md)

</div>

---

## Preview

<div align="center">
  <img src="docs/screenshots/main_guard.png" width="380" alt="Claude IP Guard Main UI" />
</div>

---

## Key Features

- **Dual-Layer Real-Time Protection**
  - **Local Watchdog (250ms)**: Monitors Windows system proxy toggles, local proxy ports (HTTP / SOCKS5), and TUN virtual adapters. Terminates `claude.exe` and child processes with **0ms delay** upon disconnect.
  - **Remote Split-Tunnel Probe (3s default)**: Queries `https://claude.ai/cdn-cgi/trace` (with connection pooling disabled) to verify the exact exit IP and country code used by Claude Desktop.
- **Full IP Control**
  - **Auto-Detect & Lock**: Reads your active proxy/TUN exit IP and locks it as the baseline (with high-risk region warnings).
  - **Manual Target**: Manually set a target IP, `/24` subnet, or country code.
  - **Three Strictness Modes**: `Exact IP` (default), `/24 Subnet`, or `Country Lock`.
- **Anti-Respawn Lock & Safe Launch**
  - Automatically blocks any attempt to relaunch `claude.exe` while the exit IP is non-compliant, and auto-unlocks once the IP recovers.
  - **Safe Launch Claude** verifies exit IP compliance before launching Claude Desktop (supports both standalone `.exe` and Microsoft Store builds).
- **Optional Splash Animation & Moe Theme**
  - Independent toggles in Settings (`⚙`) let you freely enable or disable the **Claude Moe Theme** and **Startup Splash Animation**.

---

## Download & Build

Grab a release from [Releases](../../releases):

1. **`ClaudeIPGuard-v1.0.0-Windows-with-Splash.zip`**: Full package with optional startup splash animation.
2. **`ClaudeIPGuard.exe`**: Standalone ~840 KB single-file executable (zero dependencies, pure IP guard).

### Build from Source

Requires only the built-in Windows .NET Framework 4.x `csc.exe` compiler (no Visual Studio needed):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

---

## Credits & License

Licensed under the **MIT License**. Built with inspiration and assets from:

- **Splash Animation Engine (`splash/`)**: [Inanis404/claude-desktop-splash](https://github.com/Inanis404/claude-desktop-splash)
- **Claude Moe Background (`src/moe_bg.jpg`)**: [Inanis404/claude-moe-theme](https://github.com/Inanis404/claude-moe-theme)
- **Chibi Claudia Icon Inspiration**: [kirito1207/claudia-pet](https://github.com/kirito1207/claudia-pet)
- **Cloudflare Trace Probing**: [jason5ng32/MyIP](https://github.com/jason5ng32/MyIP)
