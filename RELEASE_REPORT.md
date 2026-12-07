# NotePad PSD Pro - Release & Verification Report

Product: NotePad PSD Pro v1.0.0
Author: Prabhu Kannan (PSD Technologies)
Support Email: prabhukannanmail@gmail.com
Date: 2026-12-07

## 1. Test Results

- Windows xUnit Suite (`dotnet test NotePadPSD.sln --no-restore`):
  - Total: 38 | Passed: 38 | Failed: 0 | Skipped: 0
  - Includes 105MB synthetic large-file streaming, line-indexing, and search stress test (`LargeFile_105MB_OpensStreamsAndSearchesWithoutOom`), Top 100 built-in plugins verification (`BuiltInPluginsPack_HasTop100Plugins_AndExecutesCleanly`), and language auto-detection + predefined functions verification (`LanguageAutoDetector_DetectsLanguagesAndPredefinedFunctions`).
- Android JUnit 4 Release Suite (`gradle testReleaseUnitTest --no-daemon`):
  - Result: BUILD SUCCESSFUL (27 actionable tasks executed, 0 errors).

## 2. Highlights & Enhancements

- Application Icon: Multi-resolution `notepad_psd.ico` (16x16 to 256x256) and Android `mipmap-*` launcher icons depicting a Notes page with bold `PSD` lettering.
- UI Theme Visualization: Full WPF `ControlTemplate` styling for `Menu`, `MenuItem`, `ContextMenu`, `ComboBox`, `TabControl`, `TabItem`, `ListBox`, `TreeView`, `DataGrid`, `Button`, `TextBox`, and `StatusBar` with luminance-aware status bar and accent contrast.
- Fast Startup: Immediate first-frame Dark+ rendering and initial tab creation, with parallel background loading of 1,050 themes and 87 languages.
- Status Bar & Auto-Detection: Interactive status bar selectors for Programming Language (87+ languages + Auto-Detect While Typing), Document/Text Type, Encoding, and EOL (`CRLF`/`LF`/`CR`), plus automatic Scintilla completion with predefined standard-library functions and methods per language.
- Top 100 Notepad++ Plugins Pack: 100 built-in, categorized plugins accessible via the `Plugins` menu and searchable `Plugin Manager` dialog.

## 3. Binary & Package Verification

- `dist\NotePadPSD.exe` (Windows x64 single-file self-contained, uncompressed for fast launch):
  - PE Machine Type: `0x8664` (AMD64)
- `dist\NotePadPSD-Pro-Portable-win-x64.zip`:
  - PE Machine Type (`dist\portable-x64\NotePadPSD.exe`): `0x8664` (AMD64)
  - Cold Launch Smoke Test (`--portable`): `PortableLaunchMs=4584`, `WindowAlive=True`
- `dist\NotePadPSD-Pro-Portable-win-arm64.zip`:
  - PE Machine Type (`dist\portable-arm64\NotePadPSD.exe`): `0xAA64` (ARM64)
- `dist\installer\Install-NotePadPSD.ps1`:
  - Scripted Windows x64 installer with `NotePadPSD.exe` and `shared/`
- `dist\apk\NotePadPSD-Pro-RedmiNote4.apk`:
  - Package: `com.psdtechnologies.notepadpsd` v1.0.0 (`versionCode='1'`)
  - `sdkVersion:'23'` (Android 6.0+), `targetSdkVersion:'34'`, `compileSdkVersion:'34'`
  - Bundled Assets: 1,051 theme JSONs, 87 language JSONs (`5,803,661` bytes)
  - Target ABIs configured: `arm64-v8a`, `armeabi-v7a`
