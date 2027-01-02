@echo off
setlocal EnableExtensions
chcp 65001 >nul
title Build Smart-Zapret-Host v3.1.0 Installer

set "ROOT=%~dp0"
set "ISCC="
set "VER=3.1.0"

if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not defined ISCC (
    echo [ERROR] Inno Setup 6 ISCC.exe not found.
    echo Download and install Inno Setup 6 from https://jrsoftware.org/isdl.php
    pause
    exit /b 1
)

if not exist "%ROOT%Smart-Zapret-Host.exe" (
    echo [INFO] Smart-Zapret-Host.exe not found, running build.bat first...
    call "%ROOT%build.bat"
    if errorlevel 1 exit /b 1
)

if not exist "%ROOT%dist" mkdir "%ROOT%dist"

echo.
echo Compiling Windows Desktop Installer...
"%ISCC%" /DAppVersion=%VER% /DSourceDir="%ROOT%." /DOutputDir="%ROOT%dist" "%ROOT%installer\Smart-Zapret-Host.iss"
if errorlevel 1 (
    echo [ERROR] Inno Setup compilation failed.
    pause
    exit /b 1
)

echo.
echo Packaging installer into ZIP archive...
powershell.exe -NoProfile -Command "Compress-Archive -Path '%ROOT%dist\Smart-Zapret-Host-v%VER%-Setup.exe' -DestinationPath '%ROOT%dist\Smart-Zapret-Host-v%VER%-Installer-win64.zip' -Force"
if errorlevel 1 (
    echo [ERROR] Failed to create installer ZIP archive.
    pause
    exit /b 1
)

echo.
echo [OK] Installer built successfully:
echo      EXE: %ROOT%dist\Smart-Zapret-Host-v%VER%-Setup.exe
echo      ZIP: %ROOT%dist\Smart-Zapret-Host-v%VER%-Installer-win64.zip
echo.
pause
exit /b 0
