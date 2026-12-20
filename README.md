# NotePad PSD Pro

A high-performance, cross-platform code and text editor suite for **Windows Desktop** (.NET 8, WPF, Scintilla 5) and **Android** (Kotlin, Material 3, tuned for Xiaomi Redmi Note 4 and Android 6.0+ devices).

- **Author & Organization**: Prabhu Kannan (PSD Technologies)
- **Support**: prabhukannanmail@gmail.com
- **Repository**: https://github.com/prabhususith/NotePad-PSD-Pro
- **License**: MIT ([LICENSE](LICENSE))

---

## Table of Contents

1. [Downloads](#downloads)
2. [Key Capabilities](#key-capabilities)
3. [End-User Installation & Quick Start](#end-user-installation--quick-start)
4. [Pro User Guide](#pro-user-guide)
5. [Essential Keyboard Shortcuts](#essential-keyboard-shortcuts)
6. [Architecture & Repository Layout](#architecture--repository-layout)
7. [Building & Testing From Source](#building--testing-from-source)
8. [C# Plugin SDK](#c-plugin-sdk)
9. [Contributing & Support](#contributing--support)

---

## Downloads

All verified v1.0.0 binaries, portable archives, installer, Android APK, and PDF guides are available from **[GitHub Releases (v1.0.0)](https://github.com/prabhususith/NotePad-PSD-Pro/releases/tag/v1.0.0)** and in the [`releases/`](releases/) directory:

| Platform / Artifact | Direct Release Download | In-Repo Copy | Notes |
| --- | --- | --- | --- |
| Windows x64 Single-File (`NotePadPSD.exe`) | [Download NotePadPSD.exe](https://github.com/prabhususith/NotePad-PSD-Pro/releases/download/v1.0.0/NotePadPSD.exe) | Release Asset | Self-contained `win-x64` (`0x8664`) |
| Windows x64 Portable (`zip`) | [Download Portable x64](https://github.com/prabhususith/NotePad-PSD-Pro/releases/download/v1.0.0/NotePadPSD-Pro-Portable-win-x64.zip) | [releases/NotePadPSD-Pro-Portable-win-x64.zip](releases/NotePadPSD-Pro-Portable-win-x64.zip) | Includes `doLocalConf.xml`, `config/`, `shared/` |
| Windows ARM64 Portable (`zip`) | [Download Portable ARM64](https://github.com/prabhususith/NotePad-PSD-Pro/releases/download/v1.0.0/NotePadPSD-Pro-Portable-win-arm64.zip) | [releases/NotePadPSD-Pro-Portable-win-arm64.zip](releases/NotePadPSD-Pro-Portable-win-arm64.zip) | Separate `win-arm64` (`0xAA64`) build |
| Windows x64 Installer Script | [Download Install-NotePadPSD.ps1](https://github.com/prabhususith/NotePad-PSD-Pro/releases/download/v1.0.0/Install-NotePadPSD.ps1) | [releases/Install-NotePadPSD.ps1](releases/Install-NotePadPSD.ps1) | Installs to `%LOCALAPPDATA%\Programs\NotePadPSDPro` |
| Android APK (Redmi Note 4 / Android 6.0+) | [Download NotePadPSD-Pro-RedmiNote4.apk](https://github.com/prabhususith/NotePad-PSD-Pro/releases/download/v1.0.0/NotePadPSD-Pro-RedmiNote4.apk) | [releases/NotePadPSD-Pro-RedmiNote4.apk](releases/NotePadPSD-Pro-RedmiNote4.apk) | `minSdk 23`, `arm64-v8a` + `armeabi-v7a` |
| Keyboard Shortcuts Guide (`PDF`) | [Download NotePadPSD_Shortcuts.pdf](https://github.com/prabhususith/NotePad-PSD-Pro/releases/download/v1.0.0/NotePadPSD_Shortcuts.pdf) | [releases/NotePadPSD_Shortcuts.pdf](releases/NotePadPSD_Shortcuts.pdf) | Complete Windows & Android shortcut sheet |
| Verification Report (`PDF`) | [Download NotePadPSD_Verification_Report.pdf](https://github.com/prabhususith/NotePad-PSD-Pro/releases/download/v1.0.0/NotePadPSD_Verification_Report.pdf) | [releases/NotePadPSD_Verification_Report.pdf](releases/NotePadPSD_Verification_Report.pdf) | Test results, PE & APK checks |

---

## Key Capabilities

### Windows Desktop Edition
- **Scintilla 5 Editing Core**: DirectWrite rendering, per-monitor DPI awareness, native Win32 dark/light titlebars, code folding (levels 1-8), brace/tag matching, smart word highlighting, and Document Map (minimap).
- **108 Programming Languages & VS Code-Style IntelliSense**: Preselect any of 108 languages from the Status Bar or let NotePad PSD Pro auto-detect the language as you type. Includes automatic completion for predefined standard-library functions, methods, member calls (`Console.`, `document.`, `std::`), HTML5 tags (with automatic `</tag>` closing), and CSS3 properties/functions.
- **Top 100 Built-in Plugins Pack**: Ready-to-use Notepad++-compatible tools covering XML Tools, JSON Viewer, HTML Tidy, SQL Formatter, TextFX, CodeAlignment, BracketsCheck, AnalyzePlugin, MIME Tools, Converters, and NppCrypt, plus a searchable **Plugin Manager** (`Plugins -> Plugin Manager`).
- **Offline Code Prettier & JSON Beautifier**: Format 24+ languages offline; beautify, minify, sort keys recursively, strip JSONC comments, escape/unescape strings, validate with exact line/column error navigation, and inspect documents in the collapsible **JSON Tree Viewer**.
- **1,050+ Curated Themes & Custom Theme Studio**: Instant search and category filtering across 1,050 built-in themes (Dark, Light, OLED Black, High Contrast, Pastel, Retro/Terminal, Monokai, Dracula, Nord, Gruvbox, Catppuccin, Solarized) plus a live **Custom Theme Studio** with `.json` and Notepad++ `.xml` import/export.
- **Multi-Selection & Split View**: `Ctrl+Click` multi-cursor, `Alt+Drag` / `Alt+Shift+Arrows` column mode, Column Editor (`Alt+C`), Dual Split-View with synchronized scrolling, pin tabs, and crash-recovery sessions.
- **Large-File Engine**: Memory-mapped and chunked streaming for 500MB - 2GB+ files without UI freeze, plus live file monitoring (`tail -f`).
- **Pro Tools**: Side-by-side Diff Compare, Built-in Hex Editor, Live Markdown Preview, Folder as Workspace, Function List, Clipboard History, Character Panel, Git Gutter & branch status, Macro VM, Run Launcher (`F5`), Command Palette (`Ctrl+Shift+P`), **Regex & JSONPath Lab** (`Ctrl+Alt+X`), **Developer Inspector** (JWT Decoder, Timestamp, HEX/RGB/HSL Color, Number Base), **CSV/TSV Table Viewer & Converter** (export to JSON, Markdown, SQL `INSERT`), **Code Snippets Library** (`Ctrl+Alt+Space`), **Integrated PowerShell Terminal** (`Ctrl+\``), and **Smart Bracket/Quote Skip-Over + Indentation Auto-Detection**.
- **True Portable Mode**: Place `doLocalConf.xml` beside `NotePadPSD.exe` (or pass `--portable`) to keep all settings, themes, sessions, backups, macros, and plugins in `.\config\`.

### Android Mobile Edition (Xiaomi Redmi Note 4 & Tablets)
- **Low-RAM Virtualized Engine**: Designed for `minSdk 23` (Android 6.0+) and `arm64-v8a` / `armeabi-v7a` devices (such as Xiaomi Redmi Note 4 with 2GB-4GB RAM). Opens 100MB+ files using a 64KB streaming indexer and bounded LRU page cache without `OutOfMemoryError`.
- **Feature Parity**: Multi-tab editor, 108 syntax definitions, 1,050+ themes, Find & Replace (Normal, Extended, Regex), JSON Beautifier & Code Prettier, Line/Hash tools, Hex Viewer, Diff Compare, Markdown Live Preview, Storage Access Framework (SAF), quick-symbol toolbar, and hardware keyboard shortcuts.

---

## End-User Installation & Quick Start

### Option A: Windows x64 Portable (Recommended for USB / Zero-Install)
1. Download `NotePadPSD-Pro-Portable-win-x64.zip` from the release artifacts.
2. Extract the archive to any folder (for example `D:\Tools\NotePadPSDPro\`).
3. Launch `NotePadPSD.exe`. Because `doLocalConf.xml` is included in the folder, all configuration, custom themes, and session backups stay strictly inside `.\config\`.

### Option B: Windows x64 Single-File Executable or Installer
- **Single-File**: Run `NotePadPSD.exe` directly, or launch with `--portable` to store settings beside the executable.
- **Scripted Installer**: Run `Install-NotePadPSD.ps1` in PowerShell to install NotePad PSD Pro into `%LOCALAPPDATA%\Programs\NotePadPSDPro` and register a Start Menu shortcut.
- **Windows ARM64**: Use `NotePadPSD-Pro-Portable-win-arm64.zip` exclusively on ARM64 Windows devices.

### Option C: Android APK (Redmi Note 4 & Android 6.0+)
1. Transfer `NotePadPSD-Pro-RedmiNote4.apk` to your device.
2. Enable **Install from Unknown Sources** if prompted by Android.
3. Open the APK to install **NotePad PSD Pro** and grant Storage Access Framework (SAF) document permissions when opening files from internal storage or SD card.

---

## Pro User Guide

### 1. Status Bar Language Picker, Auto-Detect & IntelliSense
- **Preselect Any of 108 Languages**: Click the **Language** button on the bottom-right Status Bar (or `Language -> Select Programming Language...`) to open the searchable picker. Type `html`, `css`, `py`, `cs`, `sql`, `rust`, etc. and press `Enter`.
- **Auto-Detect While Typing**: Keep `Auto-detect programming language while typing` checked in the picker. As soon as you type recognizable syntax into a new tab, NotePad PSD Pro switches the lexer and syntax highlighting automatically.
- **Document / Text Type**: Click the **Document Type** button in the Status Bar to switch between `Auto-Detect`, `Source Code`, `Configuration / Data`, `Markup / Docs`, `Log / Stream`, `Plain Text`, and `Binary / Hex`.
- **VS Code-Style Auto-Fill**:
  - Type 2+ identifier characters (or 1+ in HTML5/CSS3) to view ranked predefined functions, methods, keywords, and document symbols.
  - Type `.` or `::` (e.g., `Console.`, `document.`, `std::`) to filter member functions.
  - In **HTML5 / XML / JSX / Vue / Svelte**, typing `<` lists tags and typing `>` on an opening tag automatically inserts the matching `</tag>` while keeping your cursor inside.

### 2. Using the Top 100 Built-In Plugins
- Open `Plugins -> Plugin Manager (Top 100 Plugins)...` to search all 100 built-in tools by name, category, or description and double-click to run.
- Or browse them directly by category under the `Plugins` menu (`XML & Markup`, `JSON & Data`, `TextFX & Editing`, `Code & Analysis`, `MIME & Crypto`, `Workspace & DevOps`).

### 3. JSON Beautifier & Offline Code Prettier
- Press `Ctrl+Alt+J` to beautify JSON, `Ctrl+Alt+M` to minify JSON, or `Ctrl+Alt+F` to prettify code in the active language.
- Open the right-hand **Pro Viewers** dock to inspect the live **JSON Tree**, **Markdown Preview**, **Hex** dump, **Doc Map**, or **Diff** comparison.

### 4. Customizing Themes
- Press `Ctrl+Shift+T` to browse and search all **1,050+ themes** with instant live switching.
- Open `Themes -> Custom Theme Studio...` to customize UI chrome, editor colors, syntax tokens, font family/size, and import/export Notepad++ `.xml` or `.json` themes.

---

## Essential Keyboard Shortcuts

For the complete printable reference, open `dist/NotePadPSD_Shortcuts.pdf` or press `Ctrl+Alt+K` inside the app for the **Shortcut Mapper**.

| Category | Shortcut | Action |
| --- | --- | --- |
| File | `Ctrl+N` / `Ctrl+O` / `Ctrl+S` | New / Open / Save |
| File | `Ctrl+Shift+O` | Open Folder as Workspace |
| File | `Ctrl+Alt+S` | Save All |
| Edit | `Ctrl+D` / `Ctrl+Shift+L` | Duplicate Line / Delete Line |
| Edit | `Alt+Up` / `Alt+Down` | Move Line Up / Down |
| Edit | `Ctrl+/` | Toggle Line Comment |
| Edit | `Alt+C` | Column Editor (Text or Sequence) |
| Edit | `Ctrl+Click` / `Alt+Drag` | Multi-Cursor / Column Selection |
| Search | `Ctrl+F` / `Ctrl+H` / `Ctrl+Shift+F` | Find / Replace / Find in Files |
| Search | `Ctrl+G` / `Ctrl+Shift+P` | Go to Line / Command Palette |
| Search | `Ctrl+F2` / `F2` / `Shift+F2` | Toggle / Next / Previous Bookmark |
| Format | `Ctrl+Alt+J` / `Ctrl+Alt+M` | Beautify JSON / Minify JSON |
| Format | `Ctrl+Alt+F` | Prettify Code (Offline Formatter) |
| View | `Ctrl+Shift+T` | Open 1,050+ Theme Browser |
| View | `F11` / `F12` | Full Screen / Post-It Mode |
| Macro & Run | `Ctrl+Shift+R` / `Ctrl+Alt+P` / `F5` | Record Macro / Play Macro / Run Launcher |

---

## Architecture & Repository Layout

```text
NotePadPSD.sln
|-- src/
|   |-- NotePadPSD.Core       # Memory-mapped/chunked file I/O, encoding/EOL, session, portable config, search, macro VM, formatters
|   |-- NotePadPSD.Syntax     # 108 language schemas, 1,050+ theme registry, UDL/XML import-export, language auto-detector
|   |-- NotePadPSD.Editor     # Scintilla 5 WPF host, IntelliSenseHelper, HTML5 auto-close, multi-cursor, bookmarks, folding
|   |-- NotePadPSD.Features   # DiffPlex compare, Hex editor, Markdig Markdown preview, JSON tree, Git gutter, Run launcher
|   |-- NotePadPSD.Plugins    # Dynamic C# Plugin SDK (INotePadPlugin) + BuiltInPluginsPack (Top 100 plugins)
|   |-- NotePadPSD.UI         # WPF shell, MainWindow, dockable panels, ThemeBrushManager, dialogs, PSD Notes icon
|-- mobile/
|   |-- NotePadPSD.Android    # Kotlin Material 3 app (minSdk 23, ChunkedFileBuffer, SAF, 108 languages, 1,050+ themes)
|-- shared/
|   |-- languages/            # 108 language JSON definitions with keywords, types, functions, and snippets
|   |-- themes/               # 1,050 curated theme JSONs + themes.index.json
|   |-- schemas/              # JSON schemas for themes and languages
|-- tests/
|   |-- NotePadPSD.Tests      # xUnit unit & 105MB large-file stress test suite
|-- scripts/                  # Asset generators, icon renderer, Windows/Android packager, PE/APK verifier, PDF generator
```

---

## Building & Testing From Source

### Prerequisites
- .NET 8 SDK (`8.0.x`) on Windows
- JDK 17 + Android SDK (`compileSdk 34`, `build-tools 34.0.0`) for Android builds
- Python 3.10+ (for asset, icon, verification, and PDF scripts)

### Build & Test Commands

```powershell
# Build & run all Windows xUnit tests (includes 105MB large-file stress test)
dotnet build NotePadPSD.sln
dotnet test NotePadPSD.sln --no-restore

# Run Android release unit tests
Push-Location mobile\NotePadPSD.Android
gradle testReleaseUnitTest --no-daemon
Pop-Location

# Package Windows x64, ARM64, Portable ZIPs, Installer, and Android Release APK
powershell -ExecutionPolicy Bypass -File scripts\package_all.ps1

# Verify PE machine types (0x8664 / 0xAA64) and APK manifest/assets
python scripts\verify_binaries.py

# Generate printable Shortcuts & Verification Report PDFs
python scripts\generate_pdfs.py
```

---

## C# Plugin SDK

External `.dll` plugins placed in `.\config\plugins\` (portable) or `%APPDATA%\NotePadPSDPro\plugins\` are loaded dynamically via `AssemblyLoadContext`:

```csharp
using NotePadPSD.Plugins;

public sealed class SamplePlugin : INotePadPlugin
{
    public string Id => "com.example.sample";
    public string Name => "Sample Plugin";
    public string Version => "1.0.0";
    public string Author => "Your Name";

    public void Initialize(IPluginContext context) { }

    public IReadOnlyList<PluginCommand> GetCommands() => new[]
    {
        new PluginCommand("sample.upper", "Uppercase Document", ctx =>
        {
            ctx.SetActiveText(ctx.GetActiveText().ToUpperInvariant());
            ctx.ShowNotification("Converted to uppercase.");
        })
    };
}
```

---

## Contributing & Support

- **Issues & Feature Requests**: Open an issue on https://github.com/prabhususith/NotePad-PSD-Pro
- **Direct Support**: prabhukannanmail@gmail.com
- **License**: Distributed under the MIT License. See [LICENSE](LICENSE) for details.
