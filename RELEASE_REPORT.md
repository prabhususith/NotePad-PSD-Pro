# NotePad PSD Pro - Release & Verification Report

Product: NotePad PSD Pro v1.0.0
Author: Prabhu Kannan (PSD Technologies)
Support Email: prabhukannanmail@gmail.com
Date: 2026-12-07

## 1. Test Results

- Windows xUnit Suite (`dotnet test NotePadPSD.sln --no-restore`):
  - Total: 36 | Passed: 36 | Failed: 0 | Skipped: 0
  - Includes 105MB synthetic large-file streaming, line-indexing, and search stress test (`LargeFile_105MB_OpensStreamsAndSearchesWithoutOom`).
- Android JUnit 4 Release Suite (`gradle testReleaseUnitTest --no-daemon`):
  - Result: BUILD SUCCESSFUL (27 actionable tasks executed, 0 errors).
- Emoji & Style Audit:
  - Repository scan across `.cs`, `.kt`, `.xaml`, `.xml`, `.py`, `.md`: 0 emoji hits.

## 2. Shared Assets Verification

- Themes: 1,050 curated theme JSON files + `themes.index.json` (1,051 JSON files total), all validated via `ThemeRegistry` unit tests.
- Languages: 87 language JSON definitions (`shared/languages/*.json`), all validated via `SyntaxRegistry` unit tests.

## 3. Binary & Package Verification

- `dist\NotePadPSD.exe` (Windows x64 single-file self-contained):
  - PE Machine Type: `0x8664` (AMD64)
  - Launch Smoke Test (`--portable`): Passed (`SmokeTestAlive=True`)
- `dist\NotePadPSD-Pro-Portable-win-x64.zip`:
  - PE Machine Type (`dist\portable-x64\NotePadPSD.exe`): `0x8664` (AMD64)
  - Includes `doLocalConf.xml`, `config/`, and `shared/`
- `dist\NotePadPSD-Pro-Portable-win-arm64.zip`:
  - PE Machine Type (`dist\portable-arm64\NotePadPSD.exe`): `0xAA64` (ARM64)
  - Includes `doLocalConf.xml`, `config/`, and `shared/`
- `dist\installer\Install-NotePadPSD.ps1`:
  - Scripted Windows x64 installer with `NotePadPSD.exe` and `shared/`
- `dist\apk\NotePadPSD-Pro-RedmiNote4.apk`:
  - Package: `com.psdtechnologies.notepadpsd` v1.0.0 (`versionCode='1'`)
  - `sdkVersion:'23'` (Android 6.0+), `targetSdkVersion:'34'`, `compileSdkVersion:'34'`
  - Bundled Assets: 1,051 theme JSONs, 87 language JSONs (`5,797,077` bytes)
  - Target ABIs configured: `arm64-v8a`, `armeabi-v7a`
