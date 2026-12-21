# Smart-Zapret-Host v2.7.7 — Complete Local Build Package

This archive combines the v2.7.7 C# source snapshot with the runtime files carried forward from the user-provided v2.7.6 archive. It is intended for local testing and compilation on Windows.

## Build
1. Extract this complete archive into a new folder.
2. Confirm that `src`, `bin`, `lua`, `lists`, and `profiles` are all present.
3. Run `build.bat` from this folder. Do not run a build script from an update-only patch folder.
4. The script uses the .NET Framework 4.8 reference assemblies and C# 5.

## Important
- `build.bat` is saved as ASCII without a UTF-8 BOM, so `cmd.exe` reads `@echo off` correctly.
- Runtime files were inherited from the supplied v2.7.6 archive; their exact provenance and redistribution rights have not been independently verified. Keep this complete package private until the third-party licensing review is finished.
- v2.7.7 has not been compiled or run in this environment. Build and test it on Windows before treating it as a release.
- Review `LICENSING_STATUS.md`, `RUNTIME_DEPENDENCIES.md`, and `THIRD_PARTY_NOTICES.md` before publishing any runtime binaries.
