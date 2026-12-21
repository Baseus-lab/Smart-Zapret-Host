@echo off
setlocal EnableExtensions
title Build Smart-Zapret-Host v2.7.8

rem Resolve all paths relative to this file.
set "ROOT=%~dp0"
set "REF_DIR="
set "CSC="

if not exist "%ROOT%src\Program.cs" goto :missing_source
if not exist "%ROOT%src\Models.cs" goto :missing_source
if not exist "%ROOT%src\Engine.cs" goto :missing_source
if not exist "%ROOT%src\MainWindow.cs" goto :missing_source
if not exist "%ROOT%src\TrayStyle.cs" goto :missing_source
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
if not exist "%REF_DIR%\WindowsBase.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\PresentationCore.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\PresentationFramework.dll" goto :incomplete_reference_pack
if not exist "%REF_DIR%\System.Xaml.dll" goto :incomplete_reference_pack

rem This is a complete local build package, so check runtime folders too.
if not exist "%ROOT%bin\winws2.exe" goto :missing_runtime
if not exist "%ROOT%bin\WinDivert.dll" goto :missing_runtime
if not exist "%ROOT%lua\blobs.lua" goto :missing_runtime
if not exist "%ROOT%lists\list-general.txt" goto :missing_runtime
if not exist "%ROOT%profiles\The Isle Evrima (Sferum + MultiSplit).txt" goto :missing_runtime

echo.
echo Building Smart-Zapret-Host v2.7.8...
echo Compiler: "%CSC%"
echo Reference pack: "%REF_DIR%"
echo.
"%CSC%" /noconfig /nologo /target:winexe /platform:anycpu /langversion:5 /nostdlib+ /out:"%ROOT%Smart-Zapret-Host.exe" /win32icon:"%ROOT%src\app.ico" /reference:"%REF_DIR%\mscorlib.dll" /reference:"%REF_DIR%\System.dll" /reference:"%REF_DIR%\System.Core.dll" /reference:"%REF_DIR%\System.Drawing.dll" /reference:"%REF_DIR%\System.Windows.Forms.dll" /reference:"%REF_DIR%\WindowsBase.dll" /reference:"%REF_DIR%\PresentationCore.dll" /reference:"%REF_DIR%\PresentationFramework.dll" /reference:"%REF_DIR%\System.Xaml.dll" "%ROOT%src\Program.cs" "%ROOT%src\Models.cs" "%ROOT%src\Engine.cs" "%ROOT%src\MainWindow.cs" "%ROOT%src\TrayStyle.cs"
if errorlevel 1 goto :build_failed

echo.
echo [OK] Build completed successfully.
echo Output: "%ROOT%Smart-Zapret-Host.exe"
echo Runtime folders were found beside the executable.
echo Run the application as Administrator.
echo.
pause
exit /b 0

:missing_source
echo [ERROR] One or more source files are missing.
echo Extract the complete project archive, not the update-only patch.
echo Expected source folder: "%ROOT%src"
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
echo Do not run build.bat from inside an update-only patch folder.
goto :failed

:build_failed
echo.
echo [ERROR] Compilation failed. Copy the complete compiler output.
goto :failed

:failed
echo.
pause
exit /b 1
