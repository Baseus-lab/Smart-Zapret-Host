@echo off
setlocal EnableExtensions
chcp 65001 >nul
title Build Smart-Zapret-Host v3.1.0

rem Resolve all paths relative to this file.
set "ROOT=%~dp0"
set "REF_DIR="
set "CSC="
set "STAMP="
set "TEMP_OUT=%ROOT%Smart-Zapret-Host.building.exe"
set "FINAL_OUT=%ROOT%Smart-Zapret-Host.exe"

if not exist "%ROOT%src\Program.cs" goto :missing_source
if not exist "%ROOT%src\Models.cs" goto :missing_source
if not exist "%ROOT%src\Engine.cs" goto :missing_source
if not exist "%ROOT%src\AutoTuneContract.cs" goto :missing_source
if not exist "%ROOT%src\DiagnosticProbe.cs" goto :missing_source
if not exist "%ROOT%src\NetworkFingerprint.cs" goto :missing_source
if not exist "%ROOT%src\ProfileCache.cs" goto :missing_source
if not exist "%ROOT%src\Winws2Adapter.cs" goto :missing_source
if not exist "%ROOT%src\RollbackManager.cs" goto :missing_source
if not exist "%ROOT%src\ManagedAutoTuneBackend.cs" goto :missing_source
if not exist "%ROOT%src\AutoTuneCoordinator.cs" goto :missing_source
if not exist "%ROOT%src\MainWindow.AutoTuneV2.cs" goto :missing_source
if not exist "%ROOT%src\Engine.Update.cs" goto :missing_source
if not exist "%ROOT%src\Win11Glass.cs" goto :missing_source
if not exist "%ROOT%src\UiKit.cs" goto :missing_source
if not exist "%ROOT%src\MainWindow.cs" goto :missing_source
if not exist "%ROOT%src\MainWindow.Pages.cs" goto :missing_source
if not exist "%ROOT%src\MainWindow.Network.cs" goto :missing_source
if not exist "%ROOT%src\MainWindow.Tray.cs" goto :missing_source
if not exist "%ROOT%src\TrayStyle.cs" goto :missing_source
if not exist "%ROOT%src\app.manifest" goto :missing_source
if not exist "%ROOT%src\app.ico" goto :missing_source

rem Find the .NET Framework compiler.
if exist "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not defined CSC if exist "%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not defined CSC goto :no_compiler

rem Locate the .NET Framework 4.8 targeting pack.
if exist "%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\PresentationFramework.dll" set "REF_DIR=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if not defined REF_DIR if exist "%ProgramFiles%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\PresentationFramework.dll" set "REF_DIR=%ProgramFiles%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if not defined REF_DIR goto :no_reference_pack

if not exist "%REF_DIR%\mscorlib.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\System.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\System.Core.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\System.Drawing.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\System.Windows.Forms.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\System.Web.Extensions.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\WindowsBase.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\PresentationCore.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\PresentationFramework.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\System.Xaml.dll" goto :incomplete_reference_pack

rem Verify that this is the complete project, not an update-only patch.
if not exist "%ROOT%bin\winws2.exe" goto :missing_runtime
if not exist "%ROOT%bin\WinDivert.dll" goto :missing_runtime
if not exist "%ROOT%lua\blobs.lua" goto :missing_runtime
if not exist "%ROOT%lua\zapret-lib.lua" goto :missing_runtime
if not exist "%ROOT%lua\zapret-antidpi.lua" goto :missing_runtime
if not exist "%ROOT%lists\ipset-exclude.txt" goto :missing_runtime
if not exist "%ROOT%lists\list-exclude.txt" goto :missing_runtime
if not exist "%ROOT%lists\list-general.txt" goto :missing_runtime
if not exist "%ROOT%lists\list-google.txt" goto :missing_runtime
if not exist "%ROOT%profiles\The Isle Evrima (Sferum + MultiSplit).txt" goto :missing_runtime
if not exist "%ROOT%shared\catalog.json" goto :missing_runtime
if not exist "%ROOT%shared\probe-targets.json" goto :missing_runtime

rem User-maintained lists are optional and may start empty.
if not exist "%ROOT%lists\ipset-exclude-user.txt" type nul > "%ROOT%lists\ipset-exclude-user.txt"
if not exist "%ROOT%lists\list-exclude-user.txt" type nul > "%ROOT%lists\list-exclude-user.txt"
if not exist "%ROOT%lists\list-general-user.txt" type nul > "%ROOT%lists\list-general-user.txt"

if exist "%TEMP_OUT%" del /f /q "%TEMP_OUT%" >nul 2>&1

echo.
echo Building Smart-Zapret-Host v3.1.0...
echo Compiler: "%CSC%"
echo Reference pack: "%REF_DIR%"
echo Output (temporary): "%TEMP_OUT%"
echo.
"%CSC%" /noconfig /nologo /target:winexe /platform:x64 /codepage:65001 /langversion:5 /nostdlib+ /out:"%TEMP_OUT%" /win32icon:"%ROOT%src\app.ico" /win32manifest:"%ROOT%src\app.manifest" /resource:"%ROOT%shared\catalog.json",SmartZapretHost.shared.catalog.json /resource:"%ROOT%shared\probe-targets.json",SmartZapretHost.shared.probe-targets.json /reference:"%REF_DIR%\mscorlib.dll" /reference:"%REF_DIR%\System.dll" /reference:"%REF_DIR%\System.Core.dll" /reference:"%REF_DIR%\System.Drawing.dll" /reference:"%REF_DIR%\System.Windows.Forms.dll" /reference:"%REF_DIR%\System.Web.Extensions.dll" /reference:"%REF_DIR%\WindowsBase.dll" /reference:"%REF_DIR%\PresentationCore.dll" /reference:"%REF_DIR%\PresentationFramework.dll" /reference:"%REF_DIR%\System.Xaml.dll" "%ROOT%src\Program.cs" "%ROOT%src\Models.cs" "%ROOT%src\Engine.cs" "%ROOT%src\AutoTuneContract.cs" "%ROOT%src\DiagnosticProbe.cs" "%ROOT%src\NetworkFingerprint.cs" "%ROOT%src\ProfileCache.cs" "%ROOT%src\Winws2Adapter.cs" "%ROOT%src\RollbackManager.cs" "%ROOT%src\ManagedAutoTuneBackend.cs" "%ROOT%src\AutoTuneCoordinator.cs" "%ROOT%src\MainWindow.AutoTuneV2.cs" "%ROOT%src\Engine.Update.cs" "%ROOT%src\Win11Glass.cs" "%ROOT%src\UiKit.cs" "%ROOT%src\MainWindow.cs" "%ROOT%src\MainWindow.Pages.cs" "%ROOT%src\MainWindow.Network.cs" "%ROOT%src\MainWindow.Tray.cs" "%ROOT%src\TrayStyle.cs"
if errorlevel 1 goto :build_failed
if not exist "%TEMP_OUT%" goto :output_missing

rem Preserve the current executable before replacing it.
if exist "%FINAL_OUT%" (
    for /f %%T in ('powershell.exe -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss"') do set "STAMP=%%T"
    if not defined STAMP set "STAMP=%RANDOM%"
    copy /y "%FINAL_OUT%" "%FINAL_OUT%.backup-prev-%STAMP%" >nul
    if errorlevel 1 goto :backup_failed
    echo Backup: "%FINAL_OUT%.backup-prev-%STAMP%"
)

move /y "%TEMP_OUT%" "%FINAL_OUT%" >nul
if errorlevel 1 goto :replace_failed

echo.
echo [OK] Build completed and executable replaced successfully.
echo Output: "%FINAL_OUT%"
echo Data, profiles, lists, bin and lua folders were not replaced.
echo Run the application as Administrator.
echo.
pause
exit /b 0

:missing_source
echo [ERROR] One or more source files or app.ico are missing.
echo Extract the complete project archive and keep the src folder beside build.bat.
goto :failed

:no_compiler
echo [ERROR] The .NET Framework C# compiler (csc.exe) was not found.
echo Install Visual Studio Build Tools or the .NET Framework 4.8 Developer Pack.
goto :failed

:no_reference_pack
echo [ERROR] The .NET Framework 4.8 reference assemblies were not found.
echo Install the .NET Framework 4.8 Developer Pack.
echo https://dotnet.microsoft.com/download/dotnet-framework/net48
goto :failed

:incomplete_reference_pack
echo [ERROR] The .NET Framework 4.8 reference pack is incomplete.
echo Reference folder: "%REF_DIR%"
goto :failed

:missing_runtime
echo [ERROR] Required runtime files are missing.
echo This complete build archive must contain bin, lua, lists and profiles.
echo Do not run build.bat from an update-only patch folder.
goto :failed

:build_failed
echo.
echo [ERROR] Compilation failed. The existing EXE was not replaced.
if exist "%TEMP_OUT%" del /f /q "%TEMP_OUT%" >nul 2>&1
goto :failed

:output_missing
echo [ERROR] Compiler returned success but temporary EXE was not created.
goto :failed

:backup_failed
echo [ERROR] Could not create a backup. The existing EXE was not replaced.
goto :failed

:replace_failed
echo [ERROR] Could not move the new EXE into place. The old EXE and backup were kept.
goto :failed

:failed
echo.
pause
exit /b 1