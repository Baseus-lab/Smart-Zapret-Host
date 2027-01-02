# Changelog

All notable changes to Smart-Zapret-Host are recorded here.

## 3.1.0 · Release Candidate

- Windows x64 объединяет AutoTune V2.5 и редактор акцента. Выберите диагностику, тест с возвратом настроек или применение первого подтверждённого улучшения. История, копирование и контрольные точки доступны в окне подбора.
- Android сохраняет Rust, историю HTTPS, сравнение и PSS из A43. Добавлены отмена при смене сети и категории исключений. Тестовый APK с debug-подписью устанавливается отдельно.
- Linux x86-64 объединяет панель r5 и палитру. В AutoTune V2 доступны история, сравнение и шкала передачи. Локальный SOCKS5 работает отдельно от системной службы.
- Три общие темы — «Обсидиан», «Океан» и «Аметист». Настройки движения зависят от платформы.
- Windows: `shared/catalog.json` и `shared/probe-targets.json` встроены в `.exe` и автоматически восстанавливаются при отсутствии (совместимость со старым обновлятором 2.9.7); обновлятор 3.1.0 сохраняет пользовательский `shared/probe-targets.json`, а сборка C# 5 очищена от всех 18 предупреждений компилятора.
- Оценка HTTPS не гарантирует работу голосовых и игровых сессий. Условия перехода в Latest и откат описаны в README.

## 2.9.7

### Windows
- Fixed auto-updater ZIP selection to skip Android, Linux, and source archives.
- Replaced `timeout` with `ping` in the hidden `apply_update.cmd` wait loop to avoid console redirection spin.
- Guarded tray actions (`Start`, `Stop`, `Switch profile`) against concurrent races and stopped `TgWsProxy_windows.exe` on tray exit.
- Observed faulted UDP `ReceiveAsync` tasks on timeout in `PingDnsAsync` and `QueryDnsARecordsAsync`, and guarded `_showEv.WaitOne()` against `ObjectDisposedException` on shutdown.

### Android (`2.9.7-android.1`)
- Added **Diagnostics** tab with parallel 6-service HTTPS checks through local ByeDPI SOCKS5, "What's wrong?" checks, and automated ByeDPI strategy auto-pick.
- Added 7 built-in ByeDPI strategies (`ALT1`–`ALT7`), editable Custom profile, and Host filter lists (`All`, `Whitelist`, `Blacklist`) with user domain editor.

### Linux (`v2.9.7-linux`)
- Added one-shot `install.sh` installer (auto-installs dependencies, enables `NFQWS2_ENABLE=1`, installs desktop entry and scoped polkit rule).
- Added passwordless `zapret2`/`zapret` service control via polkit rule and built-in official `TgWsProxy_linux_amd64` (`v1.12.0`, SHA-256 verified).

## 2.9.6

### Appearance and layout
- Added Graphite, Midnight, Pine and Plum window themes with live previews, eight independent accent colours and automatic saving in `settings.ini`.
- Updated the dashboard with a wider profile picker, a compact power key and a progress indicator during state changes. Long values now wrap in the system panel.
- Matched the tray menu to the selected palette and added keyboard support for switches.
- Added regression checks for all 32 combinations and fallback behaviour for unknown settings.

## 2.9.5

### Changed & Added
- **Monochrome `PowerOrbButton` & White Ripple (`src/UiKit.cs`):** added a circular centerpiece power button (`86 px` core on a `152 × 152` scene) with radial glow, concentric rings, rotating progress arc during transitions, and a 3-ring staggered White Ripple animation, plus reusable `StatusPill`, translucent monochrome borders, opaque DWM border colors (`DwmBorderSubtleColor` / `DwmBorderActiveColor`), `UiFactory.SetButtonLabel()` (preserving button icons), tactile press animations, hover borders, and clickable `Toast` notifications with icons.
- **Unified Zapret state machine (`src/MainWindow.cs`):** centralized `StartZapretFlowCoreAsync()` / `StopZapretFlowCoreAsync()` / `ApplyZapretVisualState()` synced with `Engine.IsZapretRunning()` and `Engine.GetZapretUptime()`, with 1-second live uptime updates, transition guards preventing 3-second polling from overriding active animations, and inline startup error reporting.
- **Full UI/UX polish (`src/MainWindow.Pages.cs`, `src/MainWindow.Network.cs`):** redesigned Overview hero card ("Локальный движок winws2 · не VPN"), added `StatusPill` across Zapret, Smart Hosts, Telegram Proxy, and Diagnostics, active DNS preset highlighting (`АКТИВЕН`), search placeholder and entry counter in Activity Log, refreshed Settings/About layouts, and descriptive tooltips across pages.
- **New monochrome app icon (`src/app.ico`):** replaced the legacy blue `64×64` icon with a crisp OLED monochrome shield-and-bolt icon in 8 resolutions (`16×16` to `256×256`) for the desktop, taskbar, installer, and system tray.

## 2.9.4

### Added & Fixed
- **Diagnostics assistant buttons (`src/MainWindow.Pages.cs`):** added **«Что не так?»** (`ExplainProblemsAsync()`, checking running bypass conflicts with proper `Process.Dispose()`, missing `bin/` files, DNS resolution, and service availability) and **«Подобрать профиль»** (`PickProfileAsync()`, scoring profiles by YouTube/Discord and switching to the best working one).
- **Reliable clipboard copying:** updated `CopyText()` to retry via `System.Windows.Forms.Clipboard.SetDataObject(text, true, 10, 100)`, log the holding process via `GetOpenClipboardWindow` / `GetWindowThreadProcessId`, and fall back to opening the text in Notepad (`SmartZapretHost-copy.txt`) if the clipboard remains locked.
- **Documentation & build fix:** added `GUIDE.md` with quick troubleshooting steps, resolved `CS0104` `Path` ambiguity using `System.IO.Path`, and switched Diagnostics action buttons to a `WrapPanel`.

## 2.9.3

### Fixed
- **Safe clipboard copying:** added `CopyText()` helper in `src/MainWindow.Pages.cs` using `Clipboard.SetDataObject(text, true)` with an empty-string guard and `try/catch`, preventing crashes when another Windows app holds the clipboard while copying diagnostics or logs.
- **Global UI exception handler:** added `DispatcherUnhandledException` handling in `src/Program.cs` to log unhandled UI errors and display a warning dialog instead of silently closing the application.

## 2.9.2

### Fixed & Improved
- **Clearer `winws2.exe` conflict detection:** added `DescribeRunningWinws2()` in `src/Engine.cs`; when `winws2.exe` exits immediately on startup and another `winws2.exe` process is already running, the error now displays its full executable path and PID and instructs the user to close it in Task Manager instead of showing a generic exit code 1 message.
- **Diagnostics helper:** added `diag-winws2.cmd` to the repository root to help inspect raw `winws2.exe` console output.

## 2.9.1

### Changed & Added
- **Codebase modularization:** split `Engine` and `MainWindow` into focused partial classes (`Engine.Update.cs`, `MainWindow.Pages.cs`, `MainWindow.Network.cs`, `MainWindow.Tray.cs`) and updated `Smart-Zapret-Host.csproj`, `build.bat`, and CI accordingly.
- **Built-in profiles:** added 5 profile files under `profiles/` (`ALT17 (BadSeq + Split2).txt`, `ALT18 (Disorder + Fake).txt`, `Flowseal General.txt`, `TURBO (Fast Start).txt`, `Twitch & Media.txt`).
- **Safer updater & rollback:** added `UnloadWinDivertIfOwned()` before replacing binaries and automated updater rollback with `update_error.log` when a file copy fails.
- **Integrity & CI checks:** added `bin.sha256` verification in `release.yml` (filtering out `*Installer*` archives), automated tests in `tests/Run-Tests.ps1`, version consistency check across `Engine.cs`/`build.bat`/`installer/Smart-Zapret-Host.iss`/`README.md`, and profile path expansion tests in `ci.yml`.

## 2.8.4

### Fixed & Improved
- **Repository structure cleanup:** promoted the `v2.8.3` files from the accidentally nested `Smart-Zapret-Host-Repo/` directory to the repository root, removed `lists/ipset-all.txt.backup` and duplicate `profiles/The Isle Evrima.txt`, and added `.gitignore`.
- **Domain list conflict fixes:** removed `steamcommunity.com` from base `lists/list-exclude.txt` (where `--hostlist-exclude` overrode `list-general-user.txt`), removed conflicting `epicgames.*` domains from base `lists/list-general.txt`, synced user lists (`list-general-user.txt` / `list-exclude-user.txt`) with `FixLists()`, and protected `steamcommunity.com` / `findtheisle.com` from remaining in `list-exclude-user.txt`.
- **TG WS Proxy caching & offline launch:** cached the verified `TgWsProxy_windows.exe` release tag, size, and SHA-256 in `settings.ini` so `StartTgProxy()` no longer makes a redundant GitHub API call right after downloading and can launch an already verified binary offline. Unified the Overview and Telegram Proxy launch buttons.
- **Smart Hosts & `hosts` encoding safety:** `ApplySmartHostsAsync()` now reads `hosts` once, detects and preserves original UTF-8/ANSI encoding on writes, and reuses TLS/SNI probe results instead of probing existing `previousIps` twice.
- **Resilient profiles, DNS, and TLS:** replaced fragile `args.Replace(...)` profile generation in `StartZapret()` with explicit `BuildDefaultArguments(..., profile)` parameters; `ResetDnsOnly()` now clears `SavedDnsByAdapter` for switched-to-DHCP adapters; added `EnableModernTls()` to allow TLS 1.3 alongside TLS 1.2 where supported.
- **Single source of truth for version & UI polish:** used `Engine.AppVersion` across sidebar, About page, tray tooltip, and HTTP `User-Agent`; added `MaxWidth`/`TextTrimming`/tooltip to `lblToast`, updated Diagnostics/AutoTune status text to list all 6 checks, added an adapter refresh button in Settings, clarified `CfWorkerDomain` status, and removed dead methods (`PingTcpAsync`, `IsValidWindowsExe`).
- **Build & CI:** added the missing `System.Web.Extensions` reference to `Smart-Zapret-Host.csproj`, updated `build.bat` to `v2.8.4` with a dynamic backup suffix, updated `BUILD.md`/`THIRD_PARTY_NOTICES.md` links, and added GitHub Actions CI (`windows-latest`) validating lists, MSBuild, and C# 5 `csc.exe` builds.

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
