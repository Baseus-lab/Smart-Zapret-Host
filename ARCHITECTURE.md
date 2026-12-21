# Architecture

## Overview

Smart-Zapret-Host is a single-process Windows desktop application written in C# 5 for .NET Framework 4.8. Its interface is constructed in code using WPF. It also uses a Windows Forms `NotifyIcon` for the system tray.

The application is a control surface around local runtime components. It is not itself a VPN service and does not create an encrypted tunnel by itself.

## Source modules

### `src/Program.cs`

- Defines the `[STAThread]` entry point.
- Checks whether the current process has administrator privileges and requests elevation when needed.
- Loads persistent settings before choosing the startup profile and adapter.
- Uses a named mutex to limit the application to one instance and a named event to ask the existing instance to show its window.
- Starts the WPF application and passes startup flags to `MainWindow`.

### `src/Models.cs`

- Defines application settings and the settings persistence helper.
- Reads/writes the settings INI file under the application data directory.
- Stores per-adapter DNS restoration state.
- Defines log entries and the in-memory logger/event used by the UI.

### `src/Engine.cs`

This is the main integration layer. The source includes methods for:

- Enumerating eligible network interfaces.
- Reading, writing, and restoring DNS settings.
- Managing the application's owned `winws2.exe` process and profile arguments.
- Reading and writing the managed section of the Windows `hosts` file.
- Checking selected candidate endpoints with TCP/TLS and HTTPS requests.
- Running service diagnostics and the AutoTune workflow.
- Downloading/starting the Telegram proxy component and configuring Windows autostart.

### `src/MainWindow.cs`

- Builds the WPF pages and controls.
- Connects buttons and selection controls to `Engine` methods.
- Displays activity notifications and log messages.
- Manages the system tray icon and the second-instance show event.

### `src/TrayStyle.cs`

Provides the custom renderer for the Windows Forms tray context menu.

## Main data flow

```text
User
  |
  v
MainWindow (WPF)  <---->  NotifyIcon / tray menu
  |
  v
SettingsManager / Logger
  |
  v
Engine
  |---- process lifecycle and profile configuration
  |---- DNS adapter settings
  |---- managed Windows hosts block
  |---- endpoint diagnostics
  |---- Telegram proxy process integration
  |
  v
Windows networking and separately supplied runtime components
```

## Important boundaries

- `winws2.exe` being alive only confirms a local process state. It does not prove end-to-end service access.
- DNS latency is not a measurement of overall download speed or service availability.
- A TCP connection is not a TLS validation.
- A successful TLS handshake for one host name does not prove that the same IP presents a valid certificate for other host names.
- The current Smart Hosts code probes one primary server name per host group. Some output lines then associate that selected IP with multiple names. Those extra names are not individually covered by the probe. This is a known limitation and should be addressed before treating every mapping as verified.
- The Roblox thumbnail check is scoped to `tr.rbxcdn.com`; it is not a general Roblox connectivity test.
- HTTPS checks for The Isle directory services or Epic Online Services do not implement the game's own server handshake.
- `CfWorkerDomain` is stored in the settings model and shown in the UI, but the current `StartTgProxy` implementation does not pass it to the external process.

## Threading notes

The UI uses async event handlers and `Task.Run` for work that may block, such as stopping the local process. UI updates after background work must be marshalled back to the WPF Dispatcher. Review all future changes to avoid touching WPF controls from background threads.

The logger raises an event consumed by the UI. Event subscriptions should be removed when the window is permanently closed if handlers capture the window instance.
