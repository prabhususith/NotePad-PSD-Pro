# NotePad PSD Pro - Release, Mobile Parity & Verification Report

Product: NotePad PSD Pro v1.0.0
Author: Prabhu Kannan (PSD Technologies)
Support Email: prabhukannanmail@gmail.com
Date: 2026-12-25

## 1. Test Results

- **Windows xUnit Suite** (`dotnet test NotePadPSD.sln --no-restore`):
  - **Total: 45 | Passed: 45 | Failed: 0 | Skipped: 0**
- **Android JUnit 4 Release Suite** (`gradle testReleaseUnitTest --no-daemon`):
  - **Total: 33 | Passed: 33 | Failed: 0 | Skipped: 0** (`BUILD SUCCESSFUL`)
  - `EncodingAndChunkedBufferTest`: 8 passed
  - `SearchAndFormatterTest`: 12 passed
  - `PdfAndRestTest`: 4 passed
  - `ProToolsParityTest`: 9 passed

## 2. PC vs Android APK Feature Parity & Verification Table

| Feature | Windows PC (`NotePadPSD.exe`) | Android APK (`NotePadPSD-Pro-RedmiNote4.apk`) | Verification |
| --- | --- | --- | --- |
| Multi-Tab Editor & Auto-Backup | Yes (WPF + Scintilla 5) | Yes (`TabManager` + `cacheDir/autosave_tabs`) | Verified |
| Large-File Streaming Engine | Yes (`MemoryMappedFile` + `LargeFileReader`, 105MB stress tested) | Yes (`ChunkedFileBuffer` 64KB pass + 4MB LRU cache, Redmi Note 4) | Verified |
| 108 Languages & Auto-Detect | Yes (`SyntaxRegistry` + `LanguageAutoDetector`) | Yes (`ThemeAndSyntaxRepository` + 108 bundled JSONs) | Verified |
| 1,050+ Themes & Custom Studio | Yes (`ThemeRegistry` + `CustomThemeStudioDialog`) | Yes (`ThemeBrowserSheet` lazy-loaded via `themes.index.json`) | Verified |
| Find & Replace (Normal/Extended/Regex) | Yes (`SearchEngine` + `FindReplaceDialog` + Inline `Ctrl+Alt+I`) | Yes (`SearchEngine` + `FindReplaceSheet`) | Verified |
| HTML5 Auto-Close & Code Snippets | Yes (`IntelliSenseHelper` + `SnippetEngine`) | Yes (`VirtualizedEditorAdapter` + `SnippetLibrary` + `SnippetsDialog`) | Verified |
| JSON Beautifier & Tree Viewer | Yes (`FormatterService` + `JsonTreeService`) | Yes (`FormatterEngine` + `ToolsAndFormatterSheet`) | Verified |
| Code Prettier & Line/Hash Tools | Yes (24+ languages, Sort, Dedup, Case, Base64, URL, MD5/SHA) | Yes (Brace/XML/SQL Prettier, Sort, Dedup, Case, Base64, URL, MD5/SHA-256) | Verified |
| Native PDF Text & Metadata Extraction | Yes (`PdfDocumentService` via `PdfPig 0.1.16`) | Yes (`PdfInspector` with `FlateDecode` bounded 4MB) | Verified |
| HTTP / REST Client Playground | Yes (`RestClientService` + `RestClientDialog`) | Yes (`RestClientSheet` via `HttpURLConnection`) | Verified |
| Go to Symbol Outline | Yes (`QuickOpenDialog` `Ctrl+Shift+G` + `file@symbol:line`) | Yes (`SymbolOutlineDialog`) | Verified |
| Regex & JSONPath Lab | Yes (`RegexAndJsonPathService` + `RegexJsonPathDialog`) | Yes (`RegexAndJsonPath` + `RegexJsonPathSheet`) | Verified |
| Developer Inspector (JWT/Time/Color/Base) | Yes (`DeveloperToolsService` + `DevToolsDialog`) | Yes (`DeveloperTools` + `DevToolsSheet`) | Verified |
| CSV / TSV Table Viewer & Export | Yes (`CsvTableService` + `CsvTableDialog`) | Yes (`CsvTableEngine` + `CsvTableDialog`) | Verified |
| Hex Viewer, Diff Compare, Markdown Preview | Yes (Dockable Pro Panels) | Yes (`HexViewerDialog`, `DiffCompareDialog`, `MarkdownPreviewDialog`) | Verified |
| Encoding & EOL Converter | Yes (UTF-8/BOM/UTF-16/ANSI, CRLF/LF/CR) | Yes (`EncodingAndEol`, SAF support) | Verified |

## 3. Binary & Package Verification

- `dist\NotePadPSD.exe` (`win-x64` ReadyToRun single-file): PE Machine Type `0x8664` (AMD64)
- `dist\NotePadPSD-Pro-Portable-win-x64.zip`: PE Machine Type `0x8664` (AMD64)
- `dist\NotePadPSD-Pro-Portable-win-arm64.zip`: PE Machine Type `0xAA64` (ARM64)
- `dist\apk\NotePadPSD-Pro-RedmiNote4.apk`: `sdkVersion:'23'`, `targetSdkVersion:'34'`, 1,051 theme JSONs, 108 language JSONs
