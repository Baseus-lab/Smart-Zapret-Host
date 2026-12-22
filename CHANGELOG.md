# Changelog

## 2.8.0

### Changed
- Excluded Steam content delivery and store domains (`steamcontent.com`, `steampowered.com`, `steamstatic.com`, `steamserver.net`) from DPI packet interception in `FixLists()` so game downloads run at full line speed without `winws2` throughput overhead, while keeping `steamcommunity.com` accessible.
- Excluded Epic Online Services (`epicgames.*`), Easy Anti-Cheat (`easy.ac`, `eac-cdn.com`), and `genoma-evrima.ru` from DPI modification to prevent Redpoint EOS `invalid_parameters` errors when joining servers, while keeping `findtheisle.com` available.

## v2.7.9 — Hosts size guard

### Fixed
- Added a 5 MB safety guard (`MaxSafeHostsBytes`) before reading `C:\Windows\System32\drivers\etc\hosts` to prevent `OutOfMemoryException` and multi-gigabyte `StringBuilder` allocations on corrupted `hosts` files.
- Disabled WPF `TextBox` undo history (`IsUndoEnabled = false`, `UndoLimit = 0`) and capped `Activity Log` rendering to the latest 120 entries.
- Added `MinimalWindowAutomationPeer` to prevent external UI Automation hooks from traversing the visual tree and allocating text buffers.
- Added LOH compaction (`GCLargeObjectHeapCompactionMode.CompactOnce`) and log view cleanup when hiding to the system tray.
- Extracted the tray icon directly from the compiled executable resources and synchronized version `v2.7.9` across all modules.

## v2.7.8 — UI responsiveness hotfix
- Moved blocking process and system operations invoked by UI controls to background tasks.
- Moved status polling off the WPF dispatcher.
- Coalesced Activity Log refresh events and refreshes the log only when its tab is visible.
- No DNS, Hosts, SmartHosts, Roblox CDN, Lua, lists, or profile behavior changed.


All notable changes to Smart-Zapret-Host are recorded here.

## [2.7.7] - 2026-12-21

### Changed
- Restored the previously selected network adapter in the Settings UI when it is still available.
- Cleared a stale adapter selection when the saved adapter is no longer present.
- Added a null/empty guard to the profile start button.
- Loaded the tray icon from the executable's embedded icon resource, with a system icon fallback.
- Moved stop operations invoked from the profile page and tray to background tasks to reduce UI blocking.
- Disposed the tray icon and stopped UI timers when the window is permanently closed.
- Unsubscribed from `SystemEvents.SessionEnding` when the window is permanently closed.
- Updated the application version identifier to `v2.7.7`.

### Documentation
- Added Russian and English READMEs, architecture/build notes, runtime dependency notes, and a third-party licensing status file.
- Prepared a source-only GitHub snapshot without bundled third-party runtime artifacts.

### Not changed
- No Zapret profile arguments, Lua scripts, domain lists, Smart Hosts candidate selection, DNS behavior, or AutoTune network behavior were changed in this maintenance snapshot.

### Verification status
- Static source checks and archive-content checks completed in the packaging environment.
- Windows/.NET Framework compilation and runtime UI tests have not been performed for v2.7.7 in this environment.

## [2.7.6]

See the project owner's v2.7.6 source archive and its `README.md` for the previous feature set. That archive is not included in this source-only repository snapshot.