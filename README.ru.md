<div align="center">

<img src="docs/logo.png" width="96" alt="Claude IP Guard Logo" />

# Claude IP Guard v1.0.0

**Лёгкий страж выходного IP-адреса и мгновенный Kill-Switch для Claude Desktop на Windows**

Нативный интерфейс на C# / WPF в тёплых тонах и фирменном кораллово-оранжевом цвете **Claude (`#D97757`)**.  
Сочетает **локальный мониторинг прокси/TUN (250 мс) и проверку маршрута `claude.ai`**, защищая ваш аккаунт от блокировок при обрыве прокси или скрытом переключении узлов.

[![Version](https://img.shields.io/badge/Version-1.0.0-D97757)](../../releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0078D4)](../../releases)
[![UI](https://img.shields.io/badge/UI-C%23%20WPF-68217A)](#)
[![License](https://img.shields.io/badge/License-MIT%20Open%20Source-10B981)](LICENSE)

[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | **Русский**

</div>

---

## Скриншот

<div align="center">
  <img src="docs/screenshots/main_guard.png" width="380" alt="Интерфейс Claude IP Guard" />
</div>

---

## Основные возможности

- **Двухуровневая защита в реальном времени**
  - **Локальный контроль (250 мс)**: отслеживает системный прокси Windows, локальные порты (HTTP / SOCKS5) и TUN-адаптеры. При обрыве мгновенно завершает `claude.exe` и дочерние процессы.
  - **Удалённая проверка маршрута (раз в 3 сек)**: обращается напрямую к `https://claude.ai/cdn-cgi/trace` без переиспользования соединений, определяя реальный выходной IP и код страны.
- **Полный контроль над IP**
  - **Автоопределение через локальный прокси** с защитой от небезопасных регионов, либо **ручной ввод целевого IP / подсети / страны**.
  - Три режима строгости: `Точный IP` (по умолчанию), `Подсеть /24`, `Блокировка по стране`.
- **Блокировка повторного запуска и безопасный старт**
  - При срабатывании защиты автоматически блокирует повторный запуск `claude.exe` до восстановления корректного IP.
  - Кнопка **Безопасный запуск Claude** проверяет IP перед открытием клиента (поддерживаются обычный `.exe` и версия из Microsoft Store).
- **Опциональная заставка и тема оформления**
  - В настройках (`⚙`) можно свободно включать или отключать **тему Claude Moe** и **анимацию запуска**.

---

## Скачивание и сборка

Перейдите на страницу [Releases](../../releases):

1. **`ClaudeIPGuard-v1.0.0-Windows-with-Splash.zip`**: полная версия с опциональной анимацией запуска.
2. **`ClaudeIPGuard.exe`**: автономный файл (~840 КБ) без внешних зависимостей.

### Сборка из исходников

Достаточно встроенного в Windows компилятора `.NET Framework 4.x` (`csc.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

---

## Благодарности и лицензия

Проект распространяется под лицензией **MIT**. Использованы идеи и материалы:

- **Движок заставки (`splash/`)**: [Inanis404/claude-desktop-splash](https://github.com/Inanis404/claude-desktop-splash)
- **Фон темы Claude Moe (`src/moe_bg.jpg`)**: [Inanis404/claude-moe-theme](https://github.com/Inanis404/claude-moe-theme)
- **Дизайн иконки чиби-Клаудии**: [kirito1207/claudia-pet](https://github.com/kirito1207/claudia-pet)
- **Метод проверки через Cloudflare Trace**: [jason5ng32/MyIP](https://github.com/jason5ng32/MyIP)
