SMART-ZAPRET-HOST v2.8.2 — SOURCE PATCH

This is a patch kit for the complete project source tree. It is not a standalone EXE and does not contain Zapret runtime binaries, Lua files, profiles, or your data/settings.ini.

Expected layout (place both patch files in the project root):
  build.bat
  src\Program.cs
  src\Models.cs
  src\Engine.cs
  src\MainWindow.cs
  src\TrayStyle.cs
  src\app.ico
  bin\...
  lua\...
  lists\...
  profiles\...

How to apply:
1. Close Smart-Zapret-Host completely, including the tray icon.
2. Copy Apply-Smart-Zapret-Host-v2.8.2.bat and Patch-Smart-Zapret-Host-v2.8.2.ps1 beside the existing build.bat in the complete project root.
3. Run Apply-Smart-Zapret-Host-v2.8.2.bat.
4. The patcher validates the expected v2.8.1 source, backs up Engine.cs, MainWindow.cs and build.bat under backups\, applies the source changes, and runs build.bat.
5. The new build compiles to a temporary EXE, backs up the old EXE, and replaces it only after successful compilation.

Changes:
- Creates only the optional user-maintained list files when absent, including lists\ipset-exclude-user.txt. Existing user lists are never overwritten.
- Adds transactional DNS rollback when applying DNS fails part-way across adapters.
- Adds TLS/SNI hysteresis for Smart Hosts: a previously working address is retained unless a new candidate provides a meaningful latency improvement; this reduces unnecessary hosts changes and backups.
- Retries a failed HTTPS probe once before logging a final timeout.
- Downloads TG WS Proxy only from the official Flowseal v1.12.0 release and validates its exact size, PE/MZ header, and SHA-256 digest published by GitHub Release API. The installed binary is re-verified before launch. If the API does not publish a valid digest, download/start is refused.
- Updates the application version string and build process to v2.8.2.
- Adds System.Web.Extensions reference for the GitHub API JSON parser.
- Builds to Smart-Zapret-Host.building.exe and preserves the current EXE before replacement.

Unchanged:
- Program.cs, Models.cs, TrayStyle.cs
- data\settings.ini and other data files
- existing custom profiles and Zapret runtime folders
- existing non-user lists

Important:
- Requires .NET Framework 4.8 Developer Pack / reference assemblies.
- The patch script is designed for the exact v2.8.1 source pasted in this chat. If its markers do not match, it stops before changing source files.
- This environment cannot execute Windows PowerShell or the .NET Framework compiler, so the final Windows build and runtime behavior must be confirmed on the target PC.
