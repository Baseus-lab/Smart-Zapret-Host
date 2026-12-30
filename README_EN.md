# Smart-Zapret-Host v2.9.6

**Windows desktop control panel · C# 5 · .NET Framework 4.8 · WPF**

Smart-Zapret-Host is a Windows 10/11 (x64) desktop control panel for managing a local `winws2` DPI-processing runtime, user-selected profiles, adapter DNS settings, a TLS/SNI-validated Windows `hosts` block, service diagnostics, and a local Telegram WebSocket proxy (`127.0.0.1:1080`).

> **Note:** Administrator privileges are required at runtime to load the packet-diversion driver (`WinDivert64.sys`), modify the Windows `hosts` file, and update network adapter DNS settings.

---

## Key Features

- **Appearance** — Choose Graphite, Midnight, Pine or Plum and one of eight accent colours in Settings → Interface. Window previews follow the selected accent, and changes are saved automatically.
- **WPF Dark Desktop Interface:** Single control center with Overview, Zapret & Alts, Smart Hosts, DNS Manager, Telegram Proxy, Diagnostics, Activity Log, Settings, and About tabs, plus a custom dark system tray menu (`DarkTrayRenderer`), adapter list refresh, and memory compaction when minimized to tray.
- **Process & List Management (`winws2.exe`):** Starts and stops only its own tracked `winws2.exe` instance (by PID and executable path) and automatically generates missing user lists (`list-general-user.txt`, `list-exclude-user.txt`, `ipset-exclude-user.txt`). Built-in profiles are generated explicitly without fragile string replacement.
- **Smart Hosts with TLS/SNI Validation & IP Hysteresis:** Validates candidate CDN nodes via full **TLS + SNI** handshakes, reads `hosts` once while preserving UTF-8/ANSI encoding, caches probes to avoid duplicate handshakes, and retains the current working IP across minor latency fluctuations. Includes a **5 MB safety guard** (`MaxSafeHostsBytes`) before reading `hosts`.
- **Game & Steam Optimization:**
  - Excludes Steam content delivery and store domains (`steamcontent.com`, `steampowered.com`, `steamstatic.com`, `steamserver.net`) from DPI packet interception for full download speed while keeping `steamcommunity.com` unblocked (removed from base `list-exclude.txt`).
  - Excludes Epic Online Services (`epicgames.*`), Easy Anti-Cheat (`easy.ac`, `eac-cdn.com`), and `genoma-evrima.ru` (and removes conflicting `epicgames.*` entries from base `list-general.txt`) while keeping `findtheisle.com` reachable.
  - Isolated Roblox thumbnail CDN support (`tr.rbxcdn.com`) without interfering with Roblox game traffic.
- **Transactional DNS Manager & VPN Protection:** Evaluates DNS resolvers with real UDP queries, stores per-adapter original states (`DHCP` or `Static`), automatically rolls back modified adapters if a multi-adapter update partially fails, clears saved state on explicit DHCP reset, and excludes virtual VPN interfaces (`Tunnel`, `TAP`, `Wintun`, `OpenVPN`, `WireGuard`, `Planet`, `Amnezia`, `Outline`, `Hiddify`) in auto-selection mode.
- **Verified Telegram WebSocket Proxy:** Queries the official GitHub Releases API to download `TgWsProxy_windows.exe` with **SHA-256** digest and PE (`MZ`) header verification, and caches verified metadata in `settings.ini` for fast offline-capable launches.
- **Diagnostics & AutoTune:** Runs individual HTTPS probes (YouTube, Discord, Roblox thumbnails CDN, The Isle directory API, Epic Online Services, and Genoma Evrima) with TLS 1.2/1.3, automatic retry on single timeouts, and tunes DNS/Hosts without overriding the user's selected game profile.

---

## Installation & Quick Start

1. Download the latest release archive from **[Releases](https://github.com/Baseus-lab/Smart-Zapret-Host/releases/latest)** (or build `Smart-Zapret-Host.exe` via `build.bat` / MSBuild).
2. Extract the archive to a dedicated folder without non-ASCII characters in the path (e.g., `C:\Tools\Smart-Zapret-Host`).
3. Ensure `bin`, `lua`, `lists`, and `profiles` folders are located next to `Smart-Zapret-Host.exe`.
4. Run **`Smart-Zapret-Host.exe`** **as Administrator**.
5. If upgrading from an older version, open **Zapret & Alts**, click **«Обновить списки (Twitch, Steam, AI, GitHub)»**, and start your profile.

---

## Requirements & Building from Source

- **Runtime:** Windows 10/11 x64, .NET Framework 4.8 Runtime, Administrator privileges.
- **Build:** [.NET Framework 4.8 Developer Pack](https://dotnet.microsoft.com/download/dotnet-framework/net48). Build using `Smart-Zapret-Host.csproj` (MSBuild / Visual Studio) or run `build.bat` alongside `bin/`, `lua/`, `lists/`, and `profiles/`.

See [ARCHITECTURE.md](ARCHITECTURE.md), [BUILD.md](BUILD.md), and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for technical details and third-party licensing notices.
