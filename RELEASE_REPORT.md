# NotePad PSD Pro - Release & Verification Report

Product: NotePad PSD Pro v1.0.0
Author: Prabhu Kannan (PSD Technologies)
Support Email: prabhukannanmail@gmail.com
Date: 2026-12-20

## 1. Test Results

- Windows xUnit Suite (`dotnet test NotePadPSD.sln --no-restore`):
  - Total: 43 | Passed: 43 | Failed: 0 | Skipped: 0
  - Includes 105MB synthetic large-file streaming, line-indexing, and search stress test, Top 100 built-in plugins verification, 108-language + HTML5/CSS3 IntelliSense verification, Regex & JSONPath Lab, CSV/TSV Table Parser & Exporter, Developer Inspector (JWT/Timestamp/Color/Base-N), Code Snippets Engine, and Indentation Auto-Detection.
- Android JUnit 4 Release Suite (`gradle testReleaseUnitTest --no-daemon`):
  - Result: BUILD SUCCESSFUL (27 actionable tasks executed, 0 errors).

## 2. Highlights & Enhancements

- Pro Tools Suite:
  - **Regex & JSONPath Lab** (`Ctrl+Alt+X`): Live regex tester with capture groups, replacement preview, 8 presets, and JSONPath query evaluator (`$..prop`, `[*]`, `[0]`).
  - **Developer Inspector**: JWT header/payload/expiration decoder, Unix/ISO-8601 timestamp converter, HEX/RGB/HSL color converter with live swatch, and Dec/Hex/Bin/Oct base converter.
  - **CSV / TSV Table Viewer & Converter**: Auto-delimiter detection, sortable DataGrid view, and one-click export to JSON, Markdown Table, or SQL `INSERT` statements.
  - **Code Snippets Library** (`Ctrl+Alt+Space`): Multi-language live templates with indentation-preserving `$CURSOR$` placement.
  - **Integrated Terminal** (`Ctrl+\``): PowerShell terminal docked in the bottom panel synced to the active file/workspace directory with Up/Down command history.
  - **Smart Editor Ergonomics**: Smart bracket/quote skip-over and automatic indentation detection (Tabs vs 2/4 Spaces) on file open and via clickable Status Bar selector.

## 3. Binary & Package Verification

- `dist\NotePadPSD.exe` (Windows x64 single-file self-contained): PE Machine Type `0x8664` (AMD64)
- `dist\NotePadPSD-Pro-Portable-win-x64.zip`: PE Machine Type `0x8664` (AMD64)
- `dist\NotePadPSD-Pro-Portable-win-arm64.zip`: PE Machine Type `0xAA64` (ARM64)
- `dist\apk\NotePadPSD-Pro-RedmiNote4.apk`: `sdkVersion:'23'`, `targetSdkVersion:'34'`, 1,051 theme JSONs, 108 language JSONs
