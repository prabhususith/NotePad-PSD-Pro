# NotePad PSD Pro

Cross-platform code and text editor suite for Windows Desktop (.NET 8 + WPF + Scintilla 5) and Android (Kotlin + Material 3, tuned for Xiaomi Redmi Note 4 and Android 6.0+ devices).

Author: Prabhu Kannan (PSD Technologies)
Support: prabhukannanmail@gmail.com
License: MIT (see [LICENSE](LICENSE))

## Architecture

- `src/NotePadPSD.Core`: Memory-mapped and chunked large-file I/O (`FileEngine`, `LargeFileReader`), `FileMonitorService` (`tail -f`), `PortableConfigResolver` (`doLocalConf.xml` / `--portable`), `SessionManager`, `SearchEngine` (Normal, Extended, Regex, Find in Files), `MacroEngine`, `FormatterService` (JSON Beautifier + offline Code Prettier), and `TextManipulation`.
- `src/NotePadPSD.Syntax`: `SyntaxRegistry` (87 language definitions + Notepad++ UDL XML importer + Function List regex extraction) and `ThemeRegistry` (1,050+ themes via `themes.index.json` + Notepad++ XML import/export).
- `src/NotePadPSD.Editor`: `ScintillaEditorHost` wrapping `Scintilla5.NET` (multi-cursor, column mode, column editor, code folding levels 1-8, brace matching, bookmarks, 5 style tokens, word wrap, whitespace/EOL, zoom, auto-complete).
- `src/NotePadPSD.Features`: `DiffCompareService` (DiffPlex), `HexEditorService`, `MarkdownPreviewService` (Markdig), `JsonTreeService`, `GitGutterService`, `RunLauncherService`.
- `src/NotePadPSD.Plugins`: `PluginHost` (`AssemblyLoadContext` dynamic plugin loader) and `INotePadPlugin` SDK.
- `src/NotePadPSD.UI`: WPF Desktop shell (`MainWindow`, multi-tab bar, dual split-view, dockable panels, Find/Replace, 1,050+ Theme Browser, Custom Theme Studio, Command Palette, Shortcut Mapper, Column Editor, Run Launcher, About).
- `mobile/NotePadPSD.Android`: Android Material 3 app (`minSdk 23`, `targetSdk 34`, `arm64-v8a` + `armeabi-v7a` ABI filters, `ChunkedFileBuffer` virtualized reader for 100MB+ files on 2GB-4GB RAM devices, Storage Access Framework, JSON Beautifier, Code Prettier, 1,050+ Themes Browser, Hex Viewer, Diff Compare, Markdown Preview).
- `shared/themes/`: 1,050 curated theme JSON files and `themes.index.json`.
- `shared/languages/`: 87 language syntax, folding, and function-parser JSON files.
- `tests/NotePadPSD.Tests/`: xUnit test suite (36 tests including 105MB large-file stress test).

## Building and Testing

```powershell
# Windows .NET 8 build & test
dotnet build NotePadPSD.sln
dotnet test NotePadPSD.sln --no-restore

# Package Windows x64, ARM64, Portable, Installer, and Android Release APK
powershell -ExecutionPolicy Bypass -File scripts\package_all.ps1

# Verify PE headers and APK manifest/assets
python scripts\verify_binaries.py

# Generate Shortcuts & Verification Report PDFs
python scripts\generate_pdfs.py
```
