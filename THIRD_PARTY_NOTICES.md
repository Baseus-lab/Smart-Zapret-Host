# Third-party notices (source snapshot)

This document records upstream projects referenced by or integrated with Smart-Zapret-Host. It is **not** a substitute for the license files and corresponding source required when redistributing third-party binaries.

## What is included here

This v2.7.7 GitHub source snapshot contains the Smart-Zapret-Host C# source files, the application icon, build metadata, and documentation. It does not include `winws2.exe`, WinDivert binaries, Cygwin DLLs, third-party Lua scripts, binary blobs, external lists, profile bundles, or the Telegram proxy executable.

## Upstream projects

### zapret — bol-van

- Upstream: https://github.com/bol-van/zapret
- Upstream license file: https://github.com/bol-van/zapret/blob/master/docs/LICENSE.txt
- The upstream repository's license file identifies the project as MIT-licensed. The exact origin of the `winws2.exe`, Lua scripts, blobs, lists, and profiles in the prior v2.7.6 archive has not been verified file-by-file; they are therefore not redistributed in this source snapshot.

### Flowseal zapret-discord-youtube

- Upstream: https://github.com/Flowseal/zapret-discord-youtube
- Upstream license: https://github.com/Flowseal/zapret-discord-youtube/blob/main/LICENSE.txt
- The upstream license file includes MIT notices for bol-van and Flowseal and separately identifies WinDivert's licensing. This source snapshot does not claim that every runtime file from the prior package came from a particular Flowseal commit.

### WinDivert — basil

- Upstream: https://github.com/basil00/WinDivert
- License: dual-licensed under LGPL v3 or GPL v2, at the recipient's choice, according to the upstream license.
- License file: https://github.com/basil00/WinDivert/blob/master/LICENSE
- No WinDivert binary or driver is included in this source snapshot. Before redistribution, identify the exact binary release and include the matching license and source materials required by the selected license.

### Cygwin

- Project: https://cygwin.com/
- Licensing information: https://cygwin.com/licensing.html
- The Cygwin API library (`cygwin1.dll`) is covered by LGPL v3 or later according to the official Cygwin licensing page. No Cygwin DLL is included here. The exact version from the prior archive has not been established.

### Telegram WebSocket Proxy — Flowseal

- Upstream: https://github.com/Flowseal/tg-ws-proxy
- License file: https://github.com/Flowseal/tg-ws-proxy/blob/main/LICENSE
- The current upstream repository publishes an MIT license. The app downloads a Windows executable at runtime; this repository does not mirror that executable. Verify the license at the exact release/tag before redistributing or mirroring any binary.

## Smart-Zapret-Host source license

No license has been selected for the Smart-Zapret-Host source code yet. Do not add a blanket MIT license for the whole repository until the project owner has chosen a license for their own code and completed the third-party audit (including license files required when redistributing `WinDivert` and `cygwin1.dll` in release archives).
