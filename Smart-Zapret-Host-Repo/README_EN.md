# Smart-Zapret-Host v2.8.3

**Windows desktop control panel · C# 5 · .NET Framework 4.8 · WPF**

Smart-Zapret-Host is a Windows 10/11 (x64) desktop control panel for managing a local `winws2` DPI-processing runtime, user-selected profiles, adapter DNS settings, a TLS/SNI-validated Windows `hosts` block, service diagnostics, and a local Telegram WebSocket proxy (`127.0.0.1:1080`).

> **Note:** Administrator privileges are required at runtime to load the packet-diversion driver (`WinDivert64.sys`), modify the Windows `hosts` file, and update network adapter DNS settings.

---

## Key Features

- **WPF Dark Desktop Interface:** Single control center with Overview, Zapret & Alts, Smart Hosts, DNS Manager, Telegram Proxy, Diagnostics, Activity Log, Settings, and About tabs, plus a custom dark system tray menu (`DarkTrayRenderer`) and memory compaction when minimized to tray.
- **Process & List Management (`winws2.exe`):** Starts and stops only its own tracked `winws2.exe` instance (by PID and executable path) and automatically generates missing user lists (`list-general-user.txt`, `list-exclude-user.txt`, `ipset-exclude-user.txt`).
- **Smart Hosts with TLS/SNI Validation & IP Hysteresis:** Validates candidate CDN nodes via full **TLS + SNI** handshakes and X.509 certificate verification. Latency hysteresis preserves the current working IP across minor latency fluctuations to avoid unnecessary `hosts` writes and backups. Includes a **5 MB safety guard** (`MaxSafeHostsBytes`) before reading `hosts`.
- **Game & Steam Optimization:**
  - Excludes Steam content delivery and store domains (`steamcontent.com`, `steampowered.com`, `steamstatic.com`, `steamserver.net`) from DPI packet interception for full download speed while keeping `steamcommunity.com` accessible.
  - Excludes Epic Online Services (`epicgames.*`), Easy Anti-Cheat (`easy.ac`, `eac-cdn.com`), and `genoma-evrima.ru` to prevent authentication/anti-cheat conflicts while keeping `findtheisle.com` reachable.
  - Isolated Roblox thumbnail CDN support (`https://rbxcdn.com`) without interfering with Roblox game traffic.
- **Transactional DNS Manager & VPN Protection:** Evaluates DNS resolvers with real UDP queries, stores per-adapter original states (`DHCP` or `Static`), automatically rolls back modified adapters if a multi-adapter update partially fails, and excludes virtual VPN interfaces (`Tunnel`, `TAP`, `Wintun`, `OpenVPN`, `WireGuard`, `Planet`, `Amnezia`, `Outline`, `Hiddify`) in auto-selection mode.
- **Verified Telegram WebSocket Proxy:** Queries the official GitHub Releases API to download `TgWsProxy_windows.exe` with **SHA-256** digest and PE (`MZ`) header verification.
- **Diagnostics & AutoTune:** Runs individual HTTPS probes (YouTube, Discord, Roblox thumbnails CDN, The Isle directory API, Epic Online Services, and Genoma Evrima) with automatic retry on single timeouts, and tunes DNS/Hosts without overriding the user's selected game profile.

---

## Installation & Quick Start

1. Download **`Smart-Zapret-Host-v2.8.3-win64.zip`** from **[Releases](../../releases/latest)**.
2. Extract the archive to a dedicated folder without non-ASCII characters in the path (e.g., `C:\Tools\Smart-Zapret-Host`).
3. Ensure `bin`, `lua`, `lists`, and `profiles` folders are located next to `Smart-Zapret-Host.exe`.
4. Run **`Smart-Zapret-Host.exe`** **as Administrator**.
5. If upgrading from an older version, open **Zapret & Alts**, click **«Обновить списки (Twitch, Steam, AI, GitHub)»**, and start your profile.

---

## Requirements & Building from Source

- **Runtime:** Windows 10/11 x64, .NET Framework 4.8 Runtime, Administrator privileges.
- **Build:** [.NET Framework 4.8 Developer Pack](https://microsoft.com). Place `src/` and `build.bat` next to `bin/`, `lua/`, `lists/`, and `profiles/`, then run `build.bat` (compiles to a temporary executable via `csc.exe /langversion:5` and backs up the previous `.exe`).

See [ARCHITECTURE.md](ARCHITECTURE.md), [BUILD.md](BUILD.md), and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for technical details and third-party licensing notices.
