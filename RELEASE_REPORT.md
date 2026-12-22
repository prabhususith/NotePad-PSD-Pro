# NotePad PSD Pro - Release & Verification Report

Product: NotePad PSD Pro v1.0.0
Author: Prabhu Kannan (PSD Technologies)
Support Email: prabhukannanmail@gmail.com
Date: 2026-12-22

## 1. Test Results

- Windows xUnit Suite (`dotnet test NotePadPSD.sln --no-restore`):
  - Total: 44 | Passed: 44 | Failed: 0 | Skipped: 0
  - Covers core I/O & 105MB large-file stress test, Top 100 plugins, 108 languages & HTML5/CSS3 IntelliSense, Native PDF extraction (`PdfDocumentService`), HTTP/REST Client (`RestClientService`), Fuzzy Workspace Search (`FuzzyWorkspaceSearch`), Regex & JSONPath Lab, CSV/TSV Table Converter, Developer Inspector (JWT/Timestamp/Color/Base-N), Code Snippets Engine, and Indentation Auto-Detection.
- Android JUnit 4 Release Suite (`gradle testReleaseUnitTest --no-daemon`):
  - Result: BUILD SUCCESSFUL (27 actionable tasks executed, 0 errors).
  - Covers `ChunkedFileBuffer`, `EncodingAndEol`, `SearchEngine`, `FormatterEngine`, `PdfInspector` (`FlateDecode` stream extraction), and `SymbolOutlineDialog`.

## 2. Highlights & Enhancements (PC + Android APK)

- **Windows Desktop**:
  - Native `.pdf` text & metadata extraction (`PdfPig 0.1.16`).
  - HTTP / REST Client Playground (`Ctrl+Alt+H`) with `.http` snippet parsing and JSON pretty-printing.
  - Quick Open Workspace File (`Ctrl+P`) & Go to Symbol (`Ctrl+Shift+G`).
  - Multi-Cursor Select Next Occurrence (`Alt+J`) & Select All Occurrences.
- **Android APK (`NotePadPSD-Pro-RedmiNote4.apk`)**:
  - Pure-Kotlin `PdfInspector` with `FlateDecode` decompression (4MB bounded for Redmi Note 4).
  - Material 3 `RestClientSheet` (`GET`/`POST`/`PUT`/`DELETE` + JSON formatting).
  - `SymbolOutlineDialog` for instant function/class/heading navigation.

## 3. Binary & Package Verification

- `dist\NotePadPSD.exe` (Windows x64 single-file self-contained): PE Machine Type `0x8664` (AMD64)
- `dist\NotePadPSD-Pro-Portable-win-x64.zip`: PE Machine Type `0x8664` (AMD64)
- `dist\NotePadPSD-Pro-Portable-win-arm64.zip`: PE Machine Type `0xAA64` (ARM64)
- `dist\apk\NotePadPSD-Pro-RedmiNote4.apk`: `sdkVersion:'23'`, `targetSdkVersion:'34'`, 1,051 theme JSONs, 108 language JSONs
