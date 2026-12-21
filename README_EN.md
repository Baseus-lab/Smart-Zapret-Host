# Smart-Zapret-Host v2.7.7

**Windows desktop control panel · C# 5 · .NET Framework 4.8 · WPF**

Smart-Zapret-Host is a Windows desktop application for managing a local network-tool process, user-selected profiles, DNS adapter settings, a managed Windows `hosts` block, service diagnostics, and a local Telegram WebSocket proxy integration.

> **Source snapshot, not a ready-to-run release.** This repository intentionally excludes third-party runtime binaries, Lua payloads, upstream domain lists, and profile bundles. Read [RUNTIME_DEPENDENCIES.md](RUNTIME_DEPENDENCIES.md) before attempting to run the application. The C# source can be compiled without those runtime files; a complete runtime package requires separately sourced and license-reviewed components.

> **Status:** v2.7.7 is a source/UI maintenance snapshot. The project owner reported that v2.7.6 compiled successfully on Windows. v2.7.7 has not been compiled with Windows .NET Framework tools in this environment and must be built and tested on Windows before being described as a release.

## Features represented in the source

- WPF dark desktop interface with Overview, Zapret, Smart Hosts, DNS Manager, Telegram Proxy, Diagnostics, Activity Log, Settings, and About pages.
- Start/stop management for the configured local `winws2.exe` runtime, with process tracking and executable-path checks in the source.
- Built-in and custom profiles.
- DNS presets and restoration of saved adapter DNS state.
- Managed Windows `hosts` block with backup and rollback logic.
- Candidate TLS/SNI checks for selected host groups.
- Separate Roblox thumbnails CDN check for `tr.rbxcdn.com`. This does **not** guarantee all Roblox domains or every image URL will work.
- HTTPS diagnostics for selected service endpoints.
- Telegram WebSocket Proxy integration using the local address `127.0.0.1:1080` when the runtime component is available.

## v2.7.7 source/UI changes

- Restores the saved network adapter selection in Settings when the adapter is still available.
- Clears a stale saved adapter selection when the adapter is no longer present and logs the change.
- Guards against an empty profile selection before starting a profile.
- Extracts the tray icon from the compiled executable, with a system icon fallback.
- Runs Zapret stop operations from the profile page and tray in background work to avoid blocking the UI.
- Disposes the tray icon and stops UI timers when the window actually closes; unsubscribes from the Windows session-ending event.
- Updates the application version string to `v2.7.7`.

No Zapret profile parameters, packet-processing scripts, domain lists, or Smart Hosts selection behavior were changed in this maintenance snapshot.

## Requirements

- Windows 10/11 x64 for the full runtime configuration represented by the prior package.
- .NET Framework 4.8 runtime.
- .NET Framework 4.8 Developer Pack / targeting assemblies and the .NET Framework C# compiler to build with `build.bat`.
- Administrator privileges at runtime for operations that change adapter DNS, modify the Windows `hosts` file, or load the packet-diversion driver.

## Build

See [BUILD.md](BUILD.md). Run `build.bat` on Windows. It compiles `Smart-Zapret-Host.exe`; it does not package missing runtime dependencies. Administrator rights are not required for compilation, but may be required to run the application.

## Important limitations

- A successful `winws2.exe` process start does not prove that a website or game server is reachable.
- HTTP 404 means an HTTP server replied; it is not equivalent to a network timeout and does not prove that the requested resource exists.
- A TLS/SNI check for one hostname does not validate every other hostname that may later be placed on the same `hosts` line. Review [ARCHITECTURE.md](ARCHITECTURE.md) and the Smart Hosts implementation before relying on multi-host mappings.
- The Roblox image check is scoped to `tr.rbxcdn.com`; it does not verify every Roblox API, authentication endpoint, or gameplay connection.
- The Isle directory/EOS HTTPS probes are not a game-server UDP handshake.
- `CfWorkerDomain` is persisted in settings, but the current source does not pass it to the Telegram proxy process. The UI should not be treated as proof that this value is active.

## Security and licensing

This source snapshot excludes vendor binaries and copied upstream Lua/list/profile payloads. Review [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md), [RUNTIME_DEPENDENCIES.md](RUNTIME_DEPENDENCIES.md), and [LICENSING_STATUS.md](LICENSING_STATUS.md) before creating a distributable runtime Release. No license has been selected for the Smart-Zapret-Host source code itself; see `LICENSING_STATUS.md`.

## Publishing

Start with a private GitHub repository. Review every committed file, scan for credentials and personal data, verify third-party provenance and license obligations, and only then decide whether to make the repository public. Publish runnable ZIP packages under GitHub Releases only after the runtime bundle has been verified and all applicable notices/source obligations are satisfied.
