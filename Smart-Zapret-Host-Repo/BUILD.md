# Building from source

## Prerequisites

- Windows 10/11.
- .NET Framework 4.8 Developer Pack (targeting/reference assemblies).
- The .NET Framework C# compiler (`csc.exe`) installed with the .NET Framework developer tools / Visual Studio Build Tools.

The .NET Framework runtime alone is not sufficient for compilation because the script references the .NET Framework 4.8 reference assemblies.

## Build with `build.bat`

1. Extract the source archive to a normal local folder, for example `C:\Projects\Smart-Zapret-Host`.
2. Install the .NET Framework 4.8 Developer Pack.
3. Run `build.bat` from the project folder.
4. On success, `Smart-Zapret-Host.exe` is created in the repository root.

Administrator privileges are not required to compile the application.

## Build with Visual Studio / MSBuild

1. Open `Smart-Zapret-Host.csproj`.
2. Select `Release` and `Any CPU`.
3. Build the project.

The project targets .NET Framework 4.8 and C# 5.

## Runtime components are separate

This source-only repository does not contain the runtime payloads. The application will not provide the complete feature set until the required runtime components are supplied in the folders described in [RUNTIME_DEPENDENCIES.md](RUNTIME_DEPENDENCIES.md). Do not copy unknown binaries into a public Release without recording their upstream source, exact version, checksums, and applicable license notices.

## Report a build failure

Include:

- Windows edition and architecture.
- The exact compiler path.
- The full output of `build.bat`.
- Whether the .NET Framework 4.8 Developer Pack is installed.

Do not attach personal settings, logs with private information, or system-specific files unless needed and sanitized.
