# Changelog

All notable changes to Smart-Zapret-Host are recorded here.

## 2.8.3

### Fixed
- Fixed `JavaScriptSerializer` deserialization of GitHub Release `assets` (`System.Collections.IEnumerable` instead of `IEnumerable<object>`) in `GetTgProxyReleaseAsset()` so official `TgWsProxy_windows.exe` download and SHA-256 verification succeed reliably.

## 2.8.2

### Fixed & Improved
- Added automatic creation of missing user domain/IP lists (`ipset-exclude-user.txt`, `list-general-user.txt`, `list-exclude-user.txt`) in `FixLists()` and before starting Zapret.
- Implemented transactional DNS updates in `SetDns()` with automatic rollback of already modified adapters if a subsequent adapter fails.
- Added official SHA-256 verification via GitHub Releases API (with PE `MZ` header check) for `TgWsProxy_windows.exe` before downloading and launching.
- Added TLS latency hysteresis in `ApplySmartHostsAsync()` to preserve existing working nodes during minor latency fluctuations and avoid redundant `hosts` backups.
- Added a retry attempt for single-timeout HTTPS probes in `DiagnoseServicesAsync()`.
- Fixed thread-safety in `MainWindow.QueueRefreshLog()` by moving UI visibility checks inside `Dispatcher.BeginInvoke`.
- Updated `build.bat` to compile to a temporary executable and back up the previous working binary before replacement.

## 2.8.1

### Fixed & Improved
- Restored the official GitHub Releases API endpoint in `CheckUpdateAsync()` and added dynamic parsing from `SettingsManager.Current.RepoUrl`.
- Excluded VPN and virtual tunnel network adapters (`Tunnel`, `TAP`, `Wintun`, `OpenVPN`, `WireGuard`, `Planet`, `Amnezia`, `Outline`, `Hiddify`) in `IsAdapterExcluded()` when auto-selecting adapters.
- Restored full CDN subdomains (`https://ytimg.com`, `https://discordapp.com`, `https://rbxcdn.com`, `https://githubusercontent.com`) in Smart Hosts and Diagnostics, and added a dedicated HTTPS probe for `www.genoma-evrima.ru`.

## v2.8.0 — Steam direct downloads

### Changed
- Excluded Steam content delivery and store domains (`steamcontent.com`, `steampowered.com`, `steamstatic.com`, `steamserver.net`) from DPI packet interception in `FixLists()` so game downloads run at full line speed without `winws2` CPU/throughput overhead, while keeping `steamcommunity.com` accessible.
- `FixLists()` now removes stale Steam entries (including subdomains such as `https://steampowered.com`) from `list-general-user.txt` when the user presses «Обновить списки».
- Added `steamcommunity.com`, `githubassets.com`, `discord.gg`, `discordapp.com`, `discordapp.net`, `7tv.app`, `7tv.io`, `betterttv.net`, `frankerfacez.com` to `list-general-user.txt`, and moved `easy.ac`, `eac-cdn.com`, `epicgames.*`, and `genoma-evrima.ru` to `list-exclude-user.txt`.
- Added `steamcontent.com`, `steampowered.com`, `steamstatic.com`, `steamserver.net` to `list-exclude-user.txt`.
- Bumped version to `v2.8.0` in `Engine.AppVersion`, sidebar, About page, tray tooltip and `build.bat`.

## v2.7.9 — Hosts size guard

### Fixed
- Added a 5 MB safety guard (`MaxSafeHostsBytes`) before reading `C:\Windows\System32\drivers\etc\hosts` to prevent `OutOfMemoryException` and multi-gigabyte `StringBuilder` allocations on corrupted `hosts` files.
- Disabled WPF `TextBox` undo history (`IsUndoEnabled = false`, `UndoLimit = 0`) and capped `Activity Log` rendering to the latest 120 entries.
- Added `MinimalWindowAutomationPeer` to prevent external UI Automation hooks from traversing the visual tree and allocating text buffers.
- Added LOH compaction (`GCLargeObjectHeapCompactionMode.CompactOnce`) and log view cleanup when hiding to the system tray.
