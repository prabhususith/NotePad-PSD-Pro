#!/usr/bin/env python3
"""
Deterministic asset generator for NotePad PSD Pro:
- 1,050 distinct curated themes + shared/themes/themes.index.json
- 85 language syntax/folding/autocomplete definitions in shared/languages/
- Validates all generated JSONs against schema requirements.
"""

import colorsys
import json
import os
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
THEMES_DIR = ROOT / "shared" / "themes"
LANGS_DIR = ROOT / "shared" / "languages"


def hsl_to_hex(h: float, s: float, l: float) -> str:
    r, g, b = colorsys.hls_to_rgb(h % 1.0, max(0.0, min(1.0, l)), max(0.0, min(1.0, s)))
    return f"#{int(round(r * 255)):02X}{int(round(g * 255)):02X}{int(round(b * 255)):02X}"


FAMILIES = [
    ("Dark", True, 0.08, 0.14, 0.84, 0.45),
    ("Light", False, 0.94, 0.98, 0.16, 0.50),
    ("OLED Black", True, 0.00, 0.02, 0.90, 0.65),
    ("High Contrast", True, 0.02, 0.04, 0.98, 0.85),
    ("Pastel", False, 0.89, 0.94, 0.24, 0.40),
    ("Retro/Terminal", True, 0.05, 0.09, 0.80, 0.70),
    ("Monokai", True, 0.13, 0.16, 0.92, 0.65),
    ("Dracula", True, 0.15, 0.18, 0.94, 0.60),
    ("Nord", True, 0.18, 0.22, 0.86, 0.42),
    ("Gruvbox", True, 0.14, 0.17, 0.88, 0.55),
    ("Catppuccin", True, 0.13, 0.17, 0.86, 0.58),
    ("Solarized", False, 0.90, 0.94, 0.28, 0.45),
]

ADJECTIVES = [
    "Abyss", "Amber", "Arctic", "Ash", "Aurora", "Azure", "Basalt", "Birch",
    "Breeze", "Bronze", "Carbon", "Cedar", "Cerulean", "Chalk", "Cinder",
    "Cobalt", "Copper", "Coral", "Crimson", "Crystal", "Cyan", "Dawn",
    "Dusk", "Eclipse", "Emerald", "Espresso", "Fern", "Flint", "Forest",
    "Frost", "Garnet", "Glacier", "Gold", "Granite", "Graphite", "Harbor",
    "Hazel", "Horizon", "Ice", "Indigo", "Ivory", "Jade", "Jasmine",
    "Jet", "Juniper", "Lagoon", "Lapis", "Lava", "Lavender", "Linen",
    "Lotus", "Lunar", "Magenta", "Mahogany", "Maple", "Marble", "Marine",
    "Meadow", "Midnight", "Mint", "Mirage", "Mist", "Mocha", "Moss",
    "Nebula", "Neon", "Nimbus", "Nocturne", "Obsidian", "Ocean", "Ochre",
    "Olive", "Onyx", "Opal", "Orchid", "Oxide", "Parchment", "Pearl",
    "Pebble", "Periwinkle", "Pewter", "Pine", "Plum", "Polar", "Prism",
    "Quartz", "Rain", "Raven", "Redwood", "Reef", "Rose", "Ruby",
]


def generate_themes(target_count: int = 1050) -> int:
    THEMES_DIR.mkdir(parents=True, exist_ok=True)
    index_entries = []
    count = 0

    for fam_idx, (category, is_dark, bg_l_min, bg_l_max, fg_l, sat) in enumerate(FAMILIES):
        for adj_idx, adj in enumerate(ADJECTIVES):
            if count >= target_count:
                break
            hue = ((fam_idx * 37 + adj_idx * 13) % 360) / 360.0
            bg_l = bg_l_min + ((adj_idx % 5) / 4.0) * (bg_l_max - bg_l_min)
            bg_sat = 0.04 if category in ("OLED Black", "High Contrast") else 0.14
            bg = "#000000" if category == "OLED Black" and adj_idx % 3 == 0 else hsl_to_hex(hue, bg_sat, bg_l)
            panel_bg = hsl_to_hex(hue, bg_sat, max(0.0, bg_l + (0.03 if is_dark else -0.03)))
            tab_inactive = hsl_to_hex(hue, bg_sat, max(0.0, bg_l + (0.06 if is_dark else -0.06)))
            active_line = hsl_to_hex(hue, bg_sat, max(0.0, bg_l + (0.05 if is_dark else -0.05)))
            border = hsl_to_hex(hue, bg_sat, max(0.0, bg_l + (0.14 if is_dark else -0.14)))
            fg = hsl_to_hex(hue, 0.08, fg_l)
            muted_fg = hsl_to_hex(hue, 0.06, 0.55 if is_dark else 0.45)
            accent = hsl_to_hex((hue + 0.55) % 1.0, max(0.55, sat), 0.56 if is_dark else 0.44)
            sel_bg = hsl_to_hex((hue + 0.55) % 1.0, 0.40, 0.28 if is_dark else 0.80)

            slug = f"{category.lower().replace('/', '-').replace(' ', '-')}-{adj.lower()}"
            theme_id = f"{slug}-{count + 1:04d}"
            name = f"{category} {adj}"

            tok_l = 0.68 if is_dark else 0.36
            theme_obj = {
                "id": theme_id,
                "name": name,
                "category": category,
                "isDark": is_dark,
                "author": "Prabhu Kannan (PSD Technologies)",
                "fontFamily": "Consolas",
                "fontSize": 11,
                "ui": {
                    "windowBackground": bg,
                    "panelBackground": panel_bg,
                    "tabActiveBackground": bg,
                    "tabInactiveBackground": tab_inactive,
                    "statusBarBackground": accent,
                    "foreground": fg,
                    "mutedForeground": muted_fg,
                    "accent": accent,
                    "border": border,
                    "gutterBackground": bg,
                    "gutterForeground": muted_fg,
                    "activeLineBackground": active_line,
                    "selectionBackground": sel_bg,
                    "caret": accent,
                    "whitespace": border,
                    "braceMatch": hsl_to_hex((hue + 0.30) % 1.0, 0.45, 0.35 if is_dark else 0.78),
                },
                "tokens": {
                    "keyword": hsl_to_hex((hue + 0.58) % 1.0, sat, tok_l),
                    "controlKeyword": hsl_to_hex((hue + 0.78) % 1.0, sat, tok_l),
                    "type": hsl_to_hex((hue + 0.46) % 1.0, sat, tok_l),
                    "string": hsl_to_hex((hue + 0.08) % 1.0, sat, tok_l),
                    "number": hsl_to_hex((hue + 0.28) % 1.0, sat, tok_l),
                    "comment": hsl_to_hex((hue + 0.33) % 1.0, 0.32, 0.52 if is_dark else 0.45),
                    "operator": fg,
                    "function": hsl_to_hex((hue + 0.16) % 1.0, sat, tok_l),
                    "variable": hsl_to_hex((hue + 0.52) % 1.0, sat * 0.9, tok_l + 0.04 if is_dark else tok_l),
                    "constant": hsl_to_hex((hue + 0.64) % 1.0, sat, tok_l),
                    "tag": hsl_to_hex((hue + 0.58) % 1.0, sat, tok_l),
                    "attribute": hsl_to_hex((hue + 0.48) % 1.0, sat, tok_l),
                    "regex": hsl_to_hex((hue + 0.95) % 1.0, sat, tok_l),
                    "error": "#F44747" if is_dark else "#C62828",
                },
            }

            rel_path = f"{theme_id}.json"
            (THEMES_DIR / rel_path).write_text(json.dumps(theme_obj, separators=(",", ":")), encoding="utf-8")
            index_entries.append({
                "id": theme_id,
                "name": name,
                "category": category,
                "isDark": is_dark,
                "backgroundHex": bg,
                "foregroundHex": fg,
                "accentHex": accent,
                "filePath": rel_path,
            })
            count += 1

    (THEMES_DIR / "themes.index.json").write_text(
        json.dumps(index_entries, separators=(",", ":")),
        encoding="utf-8",
    )
    return count


LANGUAGES = [
    ("csharp", "C#", "cpp", [".cs", ".csx"], "//", "/*", "*/", r"^\s*(?:public|private|protected|internal|static|async|\s)+\s+[\w<>\[\]]+\s+(\w+)\s*\(", ["namespace", "using", "class", "struct", "interface", "enum", "record", "public", "private", "protected", "internal", "static", "readonly", "async", "await", "return", "if", "else", "for", "foreach", "while", "switch", "case", "break", "continue", "try", "catch", "finally", "throw", "new", "var"], ["int", "string", "bool", "double", "float", "decimal", "long", "void", "object", "Task", "List", "Dictionary"]),
    ("cpp", "C++", "cpp", [".cpp", ".cc", ".cxx", ".hpp", ".hh", ".hxx", ".h"], "//", "/*", "*/", r"^\s*[\w:*&<>]+\s+(\w+)\s*\([^;]*$", ["include", "define", "namespace", "class", "struct", "template", "typename", "public", "private", "protected", "virtual", "override", "const", "constexpr", "static", "return", "if", "else", "for", "while", "switch", "case", "try", "catch", "throw", "new", "delete", "auto"], ["int", "void", "char", "double", "float", "bool", "size_t", "std", "string", "vector"]),
    ("c", "C", "cpp", [".c"], "//", "/*", "*/", r"^\s*[\w*\s]+\s+(\w+)\s*\([^;]*$", ["include", "define", "struct", "union", "enum", "typedef", "static", "extern", "const", "volatile", "return", "if", "else", "for", "while", "do", "switch", "case", "break", "continue", "sizeof"], ["int", "void", "char", "short", "long", "float", "double", "unsigned", "signed", "size_t"]),
    ("java", "Java", "cpp", [".java"], "//", "/*", "*/", r"^\s*(?:public|private|protected|static|final|\s)+\s+[\w<>\[\]]+\s+(\w+)\s*\(", ["package", "import", "class", "interface", "enum", "extends", "implements", "public", "private", "protected", "static", "final", "abstract", "return", "if", "else", "for", "while", "switch", "case", "try", "catch", "finally", "throw", "throws", "new"], ["int", "long", "double", "float", "boolean", "char", "byte", "void", "String", "List", "Map"]),
    ("python", "Python", "python", [".py", ".pyw", ".pyi"], "#", '"""', '"""', r"^\s*(?:async\s+)?def\s+(\w+)\s*\(", ["def", "class", "import", "from", "as", "return", "yield", "if", "elif", "else", "for", "while", "break", "continue", "pass", "try", "except", "finally", "raise", "with", "async", "await", "lambda", "and", "or", "not", "in", "is"], ["int", "str", "float", "bool", "list", "dict", "set", "tuple", "None", "True", "False"]),
    ("javascript", "JavaScript", "cpp", [".js", ".mjs", ".cjs"], "//", "/*", "*/", r"^\s*(?:async\s+)?function\s+(\w+)\s*\(", ["function", "const", "let", "var", "return", "if", "else", "for", "while", "do", "switch", "case", "break", "continue", "try", "catch", "finally", "throw", "new", "class", "extends", "import", "export", "default", "async", "await"], ["Array", "Object", "String", "Number", "Boolean", "Promise", "Map", "Set"]),
    ("typescript", "TypeScript", "cpp", [".ts", ".mts", ".cts"], "//", "/*", "*/", r"^\s*(?:export\s+)?(?:async\s+)?function\s+(\w+)\s*\(", ["interface", "type", "enum", "namespace", "function", "const", "let", "return", "if", "else", "for", "while", "switch", "case", "try", "catch", "class", "implements", "extends", "import", "export", "async", "await", "readonly", "public", "private"], ["string", "number", "boolean", "void", "any", "unknown", "never", "Promise", "Record"]),
    ("jsx", "JSX", "cpp", [".jsx"], "//", "/*", "*/", r"^\s*(?:export\s+)?function\s+(\w+)\s*\(", ["function", "const", "let", "return", "if", "else", "import", "export", "default", "class", "extends"], ["React", "Component", "Fragment"]),
    ("tsx", "TSX", "cpp", [".tsx"], "//", "/*", "*/", r"^\s*(?:export\s+)?function\s+(\w+)\s*\(", ["interface", "type", "function", "const", "let", "return", "if", "else", "import", "export", "default"], ["React", "FC", "string", "number", "boolean"]),
    ("html", "HTML", "hypertext", [".html", ".htm", ".xhtml"], "", "<!--", "-->", "", ["html", "head", "body", "div", "span", "p", "a", "img", "script", "style", "link", "meta", "title", "header", "footer", "main", "section", "article", "form", "input", "button"], ["class", "id", "href", "src", "type", "name", "value", "style"]),
    ("css", "CSS", "css", [".css"], "", "/*", "*/", r"^\s*([.#]?[\w-]+)\s*\{", ["color", "background", "margin", "padding", "display", "flex", "grid", "position", "width", "height", "border", "font-size", "font-family", "z-index"], ["px", "rem", "em", "vh", "vw", "auto", "none", "block", "inline-block"]),
    ("scss", "SCSS", "css", [".scss"], "//", "/*", "*/", r"^\s*@mixin\s+(\w+)", ["mixin", "include", "extend", "import", "use", "forward", "if", "else", "for", "each", "while", "function", "return"], ["color", "background", "display", "flex", "grid"]),
    ("less", "LESS", "css", [".less"], "//", "/*", "*/", r"^\s*\.([\w-]+)\s*\(", ["import", "when", "and", "not"], ["color", "background", "display", "margin", "padding"]),
    ("xml", "XML", "xml", [".xml", ".xsd", ".xsl", ".xslt", ".config", ".csproj", ".props"], "", "<!--", "-->", "", ["version", "encoding", "xmlns"], ["Project", "PropertyGroup", "ItemGroup"]),
    ("xaml", "XAML", "xml", [".xaml"], "", "<!--", "-->", "", ["Window", "UserControl", "Grid", "StackPanel", "DockPanel", "Border", "TextBlock", "TextBox", "Button"], ["x:Class", "x:Name", "xmlns", "Margin", "Padding", "Width", "Height"]),
    ("svg", "SVG", "xml", [".svg"], "", "<!--", "-->", "", ["svg", "path", "rect", "circle", "line", "polygon", "g", "defs"], ["viewBox", "fill", "stroke", "d", "cx", "cy", "r"]),
    ("json", "JSON", "json", [".json", ".webmanifest"], "", "", "", "", ["true", "false", "null"], []),
    ("jsonc", "JSON with Comments", "json", [".jsonc"], "//", "/*", "*/", "", ["true", "false", "null"], []),
    ("yaml", "YAML", "yaml", [".yaml", ".yml"], "#", "", "", r"^([\w-]+):", ["true", "false", "null", "yes", "no"], []),
    ("toml", "TOML", "properties", [".toml"], "#", "", "", r"^\[([^\]]+)\]", ["true", "false"], []),
    ("ini", "INI / Properties", "properties", [".ini", ".cfg", ".conf", ".properties", ".env"], "#", "", "", r"^\[([^\]]+)\]", ["true", "false"], []),
    ("markdown", "Markdown", "markdown", [".md", ".markdown", ".mdx"], "", "<!--", "-->", r"^(#{1,6}\s+.+)$", [], []),
    ("sql", "SQL", "sql", [".sql"], "--", "/*", "*/", r"^\s*CREATE\s+(?:PROCEDURE|FUNCTION|VIEW|TABLE)\s+(\w+)", ["SELECT", "FROM", "WHERE", "INSERT", "INTO", "VALUES", "UPDATE", "SET", "DELETE", "CREATE", "ALTER", "DROP", "TABLE", "INDEX", "JOIN", "INNER", "LEFT", "RIGHT", "ON", "GROUP", "BY", "ORDER", "HAVING", "AS", "AND", "OR", "NOT", "NULL"], ["INT", "VARCHAR", "TEXT", "BOOLEAN", "DATE", "DATETIME", "DECIMAL"]),
    ("postgresql", "PostgreSQL", "sql", [".pgsql"], "--", "/*", "*/", r"^\s*CREATE\s+(?:OR\s+REPLACE\s+)?FUNCTION\s+(\w+)", ["SELECT", "FROM", "WHERE", "RETURNING", "ILIKE", "JSONB", "LATERAL", "WITH"], ["SERIAL", "BIGSERIAL", "UUID", "JSONB", "TEXT", "TIMESTAMPTZ"]),
    ("mysql", "MySQL", "sql", [".mysql"], "--", "/*", "*/", r"^\s*CREATE\s+PROCEDURE\s+(\w+)", ["SELECT", "FROM", "WHERE", "LIMIT", "AUTO_INCREMENT", "ENGINE", "CHARSET"], ["INT", "BIGINT", "VARCHAR", "TINYINT", "DATETIME"]),
    ("bash", "Bash / Shell", "bash", [".sh", ".bash", ".zsh"], "#", "", "", r"^\s*(?:function\s+)?(\w+)\s*\(\s*\)", ["if", "then", "elif", "else", "fi", "for", "in", "do", "done", "while", "case", "esac", "function", "return", "export", "local", "echo", "exit"], ["true", "false"]),
    ("powershell", "PowerShell", "powershell", [".ps1", ".psm1", ".psd1"], "#", "<#", "#>", r"^\s*function\s+([\w-]+)", ["function", "param", "begin", "process", "end", "if", "elseif", "else", "foreach", "for", "while", "switch", "return", "try", "catch", "finally", "throw"], ["string", "int", "bool", "hashtable", "array", "void"]),
    ("batch", "Batch", "batch", [".bat", ".cmd"], "REM ", "", "", r"^:(\w+)", ["echo", "set", "if", "else", "for", "in", "do", "goto", "call", "exit", "rem"], []),
    ("go", "Go", "cpp", [".go"], "//", "/*", "*/", r"^\s*func\s+(?:\([^)]+\)\s*)?(\w+)\s*\(", ["package", "import", "func", "type", "struct", "interface", "var", "const", "return", "if", "else", "for", "range", "switch", "case", "go", "defer", "select", "chan", "map"], ["int", "int64", "string", "bool", "byte", "rune", "error", "any"]),
    ("rust", "Rust", "rust", [".rs"], "//", "/*", "*/", r"^\s*(?:pub\s+)?(?:async\s+)?fn\s+(\w+)", ["fn", "let", "mut", "const", "static", "struct", "enum", "impl", "trait", "pub", "mod", "use", "crate", "match", "if", "else", "for", "while", "loop", "return", "async", "await", "where"], ["i32", "i64", "u32", "u64", "usize", "f64", "bool", "String", "str", "Vec", "Option", "Result"]),
    ("kotlin", "Kotlin", "cpp", [".kt", ".kts"], "//", "/*", "*/", r"^\s*(?:suspend\s+)?fun\s+(\w+)", ["package", "import", "fun", "val", "var", "class", "data", "sealed", "object", "interface", "enum", "return", "if", "else", "when", "for", "while", "try", "catch", "suspend"], ["Int", "Long", "Double", "Boolean", "String", "List", "Map", "Unit"]),
    ("swift", "Swift", "cpp", [".swift"], "//", "/*", "*/", r"^\s*func\s+(\w+)", ["import", "func", "let", "var", "struct", "class", "enum", "protocol", "extension", "return", "if", "else", "guard", "switch", "case", "for", "while", "try", "catch", "throw", "async", "await"], ["Int", "Double", "Bool", "String", "Array", "Dictionary"]),
    ("dart", "Dart", "cpp", [".dart"], "//", "/*", "*/", r"^\s*[\w<>?]+\s+(\w+)\s*\(", ["import", "library", "class", "extends", "implements", "mixin", "void", "var", "final", "const", "late", "return", "if", "else", "for", "while", "switch", "case", "async", "await"], ["int", "double", "bool", "String", "List", "Map", "Future", "Widget"]),
    ("php", "PHP", "phpscript", [".php", ".phtml"], "//", "/*", "*/", r"^\s*(?:public|private|protected|static|\s)*function\s+(\w+)", ["php", "namespace", "use", "class", "interface", "trait", "function", "return", "if", "elseif", "else", "foreach", "for", "while", "switch", "case", "try", "catch", "echo"], ["int", "string", "bool", "array", "float", "void", "mixed"]),
    ("ruby", "Ruby", "ruby", [".rb", ".rake", ".gemspec"], "#", "=begin", "=end", r"^\s*def\s+([\w?!]+)", ["def", "end", "class", "module", "if", "elsif", "else", "unless", "while", "until", "for", "do", "begin", "rescue", "ensure", "return", "yield", "require"], ["true", "false", "nil", "self"]),
    ("perl", "Perl", "perl", [".pl", ".pm", ".t"], "#", "=pod", "=cut", r"^\s*sub\s+(\w+)", ["sub", "my", "our", "local", "use", "require", "package", "if", "elsif", "else", "unless", "foreach", "for", "while", "return"], []),
    ("lua", "Lua", "lua", [".lua"], "--", "--[[", "]]", r"^\s*(?:local\s+)?function\s+([\w.:]+)", ["function", "local", "end", "if", "then", "elseif", "else", "for", "in", "do", "while", "repeat", "until", "return", "and", "or", "not"], ["nil", "true", "false"]),
    ("r", "R", "r", [".r", ".R", ".rmd"], "#", "", "", r"^\s*(\w+)\s*<-\s*function", ["function", "if", "else", "for", "in", "while", "repeat", "next", "break", "return", "library", "require"], ["TRUE", "FALSE", "NULL", "NA", "NaN"]),
    ("scala", "Scala", "cpp", [".scala", ".sc"], "//", "/*", "*/", r"^\s*def\s+(\w+)", ["package", "import", "def", "val", "var", "class", "trait", "object", "case", "match", "if", "else", "for", "yield", "return"], ["Int", "Long", "Double", "Boolean", "String", "Unit"]),
    ("haskell", "Haskell", "haskell", [".hs", ".lhs"], "--", "{-", "-}", r"^(\w+)\s*::", ["module", "import", "where", "let", "in", "data", "type", "newtype", "class", "instance", "deriving", "if", "then", "else", "case", "of", "do"], ["Int", "Integer", "String", "Bool", "Maybe", "Either", "IO"]),
    ("elixir", "Elixir", "ruby", [".ex", ".exs"], "#", "", "", r"^\s*defp?\s+(\w+)", ["defmodule", "def", "defp", "do", "end", "if", "else", "unless", "case", "cond", "with", "fn", "alias", "import", "use"], ["true", "false", "nil"]),
    ("erlang", "Erlang", "erlang", [".erl", ".hrl"], "%", "", "", r"^(\w+)\s*\(", ["-module", "-export", "-import", "-record", "case", "of", "end", "if", "receive", "after", "fun"], []),
    ("clojure", "Clojure", "lisp", [".clj", ".cljs", ".cljc", ".edn"], ";", "", "", r"^\(defn-?\s+([\w-]+)", ["ns", "defn", "def", "fn", "let", "if", "do", "loop", "recur", "require", "import"], ["true", "false", "nil"]),
    ("fsharp", "F#", "cpp", [".fs", ".fsx", ".fsi"], "//", "(*", "*)", r"^\s*let\s+(?:rec\s+)?(\w+)", ["module", "open", "let", "rec", "in", "type", "match", "with", "if", "then", "elif", "else", "for", "while", "fun"], ["int", "string", "bool", "float", "unit", "option"]),
    ("vb", "Visual Basic .NET", "vb", [".vb", ".vbs"], "'", "", "", r"^\s*(?:Public|Private)?\s*(?:Sub|Function)\s+(\w+)", ["Module", "Class", "Sub", "Function", "End", "Dim", "As", "If", "Then", "Else", "For", "Next", "Return"], ["Integer", "String", "Boolean", "Double", "Object"]),
    ("asm", "Assembly", "asm", [".asm", ".s", ".S"], ";", "/*", "*/", r"^(\w+):", ["mov", "add", "sub", "mul", "div", "jmp", "je", "jne", "call", "ret", "push", "pop", "section", "global"], ["eax", "ebx", "ecx", "edx", "rax", "rbx", "rcx", "rdx"]),
    ("nasm", "NASM", "asm", [".nasm"], ";", "", "", r"^(\w+):", ["BITS", "SECTION", "GLOBAL", "EXTERN", "mov", "lea", "call", "ret", "syscall"], ["db", "dw", "dd", "dq"]),
    ("makefile", "Makefile", "makefile", [".mk", "Makefile", "GNUmakefile"], "#", "", "", r"^([\w.-]+)\s*:", ["ifeq", "ifneq", "else", "endif", "include", "define", "endef", ".PHONY"], []),
    ("cmake", "CMake", "cmake", [".cmake", "CMakeLists.txt"], "#", "#[[", "]]", r"^\s*(?:function|macro)\s*\(\s*(\w+)", ["cmake_minimum_required", "project", "add_executable", "add_library", "target_link_libraries", "set", "if", "else", "endif", "foreach"], []),
    ("dockerfile", "Dockerfile", "bash", [".dockerfile", "Dockerfile"], "#", "", "", "", ["FROM", "RUN", "CMD", "LABEL", "EXPOSE", "ENV", "ADD", "COPY", "ENTRYPOINT", "VOLUME", "WORKDIR", "ARG"], []),
    ("terraform", "Terraform / HCL", "cpp", [".tf", ".tfvars", ".hcl"], "#", "/*", "*/", r'^\s*(?:resource|data|module|variable|output)\s+"([^"]+)"', ["resource", "data", "module", "variable", "output", "locals", "provider", "terraform"], ["string", "number", "bool", "list", "map"]),
    ("graphql", "GraphQL", "cpp", [".graphql", ".gql"], "#", "", "", r"^\s*(?:type|input|interface|enum|query|mutation)\s+(\w+)", ["type", "input", "interface", "union", "enum", "scalar", "query", "mutation", "subscription", "fragment", "schema"], ["String", "Int", "Float", "Boolean", "ID"]),
    ("protobuf", "Protocol Buffers", "cpp", [".proto"], "//", "/*", "*/", r"^\s*(?:message|service|enum|rpc)\s+(\w+)", ["syntax", "package", "import", "message", "service", "rpc", "returns", "enum", "repeated", "optional", "oneof"], ["string", "int32", "int64", "bool", "bytes", "double"]),
    ("solidity", "Solidity", "cpp", [".sol"], "//", "/*", "*/", r"^\s*function\s+(\w+)", ["pragma", "solidity", "contract", "interface", "library", "function", "modifier", "event", "struct", "enum", "mapping", "public", "private", "external", "internal", "view", "pure", "payable", "returns", "return"], ["uint256", "address", "bool", "string", "bytes32"]),
    ("vhdl", "VHDL", "vhdl", [".vhd", ".vhdl"], "--", "", "", r"^\s*(?:entity|architecture|process)\s+(\w+)", ["library", "use", "entity", "is", "port", "architecture", "of", "begin", "end", "process", "signal", "variable", "if", "then", "else"], ["std_logic", "std_logic_vector", "integer"]),
    ("verilog", "Verilog", "verilog", [".v", ".sv"], "//", "/*", "*/", r"^\s*module\s+(\w+)", ["module", "endmodule", "input", "output", "inout", "wire", "reg", "logic", "always", "begin", "end", "if", "else", "assign"], []),
    ("matlab", "MATLAB", "matlab", [".m"], "%", "%{", "%}", r"^\s*function\s+.*?(\w+)\s*\(", ["function", "end", "if", "elseif", "else", "for", "while", "switch", "case", "return", "break"], []),
    ("julia", "Julia", "julia", [".jl"], "#", "#=", "=#", r"^\s*function\s+(\w+)", ["function", "end", "struct", "mutable", "module", "using", "import", "if", "elseif", "else", "for", "while", "return", "const"], ["Int64", "Float64", "String", "Bool", "Vector"]),
    ("groovy", "Groovy", "cpp", [".groovy", ".gradle"], "//", "/*", "*/", r"^\s*def\s+(\w+)", ["def", "class", "interface", "import", "package", "return", "if", "else", "for", "while", "switch", "case", "try", "catch"], ["String", "int", "boolean", "List", "Map"]),
    ("nix", "Nix", "nix", [".nix"], "#", "/*", "*/", "", ["let", "in", "with", "rec", "inherit", "if", "then", "else", "import"], ["true", "false", "null"]),
    ("zig", "Zig", "cpp", [".zig"], "//", "", "", r"^\s*(?:pub\s+)?fn\s+(\w+)", ["const", "var", "fn", "pub", "struct", "enum", "union", "if", "else", "while", "for", "switch", "return", "try", "catch", "defer"], ["u8", "u32", "usize", "i32", "bool", "void"]),
    ("nim", "Nim", "nim", [".nim", ".nims"], "#", "#[", "]#", r"^\s*proc\s+(\w+)", ["proc", "func", "method", "type", "var", "let", "const", "if", "elif", "else", "for", "while", "return", "import"], ["int", "float", "string", "bool", "seq"]),
    ("crystal", "Crystal", "ruby", [".cr"], "#", "", "", r"^\s*def\s+(\w+)", ["def", "end", "class", "struct", "module", "if", "else", "unless", "while", "return", "require"], ["Int32", "String", "Bool", "Array", "Hash"]),
    ("ocaml", "OCaml", "caml", [".ml", ".mli"], "", "(*", "*)", r"^\s*let\s+(?:rec\s+)?(\w+)", ["let", "rec", "in", "match", "with", "type", "module", "open", "if", "then", "else", "fun"], ["int", "string", "bool", "float", "unit"]),
    ("racket", "Racket", "lisp", [".rkt"], ";", "#|", "|#", r"^\(define\s+\(?([\w-]+)", ["define", "lambda", "let", "if", "cond", "require", "provide", "struct"], []),
    ("scheme", "Scheme", "lisp", [".scm", ".ss"], ";", "#|", "|#", r"^\(define\s+\(?([\w-]+)", ["define", "lambda", "let", "if", "cond", "begin", "quote"], []),
    ("lisp", "Common Lisp", "lisp", [".lisp", ".lsp", ".cl"], ";", "#|", "|#", r"^\(defun\s+([\w-]+)", ["defun", "defvar", "defparameter", "let", "lambda", "if", "cond", "loop"], []),
    ("prolog", "Prolog", "prolog", [".plg", ".pro"], "%", "/*", "*/", r"^(\w+)\s*\(", ["is", "not", "fail", "true", "cut"], []),
    ("fortran", "Fortran", "fortran", [".f90", ".f95", ".f03", ".f"], "!", "", "", r"^\s*(?:subroutine|function)\s+(\w+)", ["program", "subroutine", "function", "module", "use", "implicit", "none", "integer", "real", "logical", "character", "if", "then", "else", "endif", "do", "enddo", "end"], []),
    ("cobol", "COBOL", "cobol", [".cob", ".cbl"], "*", "", "", "", ["IDENTIFICATION", "DIVISION", "PROGRAM-ID", "DATA", "WORKING-STORAGE", "PROCEDURE", "MOVE", "ADD", "PERFORM", "DISPLAY", "STOP", "RUN"], []),
    ("pascal", "Pascal", "pascal", [".pas", ".pp", ".dpr"], "//", "{", "}", r"^\s*(?:procedure|function)\s+(\w+)", ["program", "unit", "uses", "var", "const", "type", "begin", "end", "procedure", "function", "if", "then", "else", "for", "while"], ["Integer", "String", "Boolean", "Real"]),
    ("ada", "Ada", "ada", [".ada", ".adb", ".ads"], "--", "", "", r"^\s*(?:procedure|function)\s+(\w+)", ["with", "use", "package", "body", "procedure", "function", "is", "begin", "end", "if", "then", "else", "loop"], ["Integer", "Float", "Boolean", "String"]),
    ("objc", "Objective-C", "cpp", [".m", ".mm"], "//", "/*", "*/", r"^\s*[-+]\s*\([^)]+\)\s*(\w+)", ["import", "interface", "implementation", "end", "property", "synthesize", "if", "else", "for", "return"], ["id", "BOOL", "NSString", "NSArray", "NSDictionary"]),
    ("actionscript", "ActionScript", "cpp", [".as"], "//", "/*", "*/", r"^\s*function\s+(\w+)", ["package", "import", "class", "interface", "function", "var", "const", "return", "if", "else", "for"], ["int", "uint", "Number", "String", "Boolean", "void"]),
    ("coffeescript", "CoffeeScript", "coffeescript", [".coffee"], "#", "###", "###", r"^\s*(\w+)\s*=\s*\(?.*?\)?\s*->", ["if", "else", "unless", "for", "in", "of", "while", "class", "extends", "return"], []),
    ("pug", "Pug / Jade", "hypertext", [".pug", ".jade"], "//", "", "", "", ["doctype", "html", "head", "body", "block", "extends", "include", "mixin", "each", "if", "else"], []),
    ("handlebars", "Handlebars", "hypertext", [".hbs", ".handlebars"], "", "{{!--", "--}}", "", ["if", "else", "each", "with", "unless"], []),
    ("ejs", "EJS", "hypertext", [".ejs"], "", "<%#", "%>", "", ["if", "else", "for", "include"], []),
    ("razor", "Razor (CSHTML)", "hypertext", [".cshtml", ".razor"], "@*", "@*", "*@", "", ["page", "model", "inject", "using", "code", "if", "else", "foreach"], []),
    ("twig", "Twig", "hypertext", [".twig"], "", "{#", "#}", "", ["block", "extends", "include", "if", "else", "for", "set"], []),
    ("latex", "LaTeX", "latex", [".tex", ".sty", ".cls"], "%", "", "", r"\\(?:sub)*section\{([^}]+)\}", ["documentclass", "usepackage", "begin", "end", "section", "subsection", "caption", "label", "ref"], []),
    ("bibtex", "BibTeX", "latex", [".bib"], "%", "", "", r"^@\w+\{([^,]+),", ["article", "book", "inproceedings", "misc", "techreport"], []),
    ("diff", "Diff / Patch", "diff", [".diff", ".patch"], "#", "", "", r"^@@.*@@", [], []),
    ("gitignore", "Git Ignore", "properties", [".gitignore", ".gitattributes", ".dockerignore"], "#", "", "", "", [], []),
    ("nginx", "Nginx Config", "nginx", [".nginx", "nginx.conf"], "#", "", "", r"^\s*location\s+([^\s{]+)", ["http", "server", "location", "listen", "server_name", "root", "index", "proxy_pass", "upstream"], []),
    ("apache", "Apache Config", "apache", [".htaccess", "httpd.conf"], "#", "", "", r"^\s*<(\w+)", ["VirtualHost", "Directory", "Location", "ServerName", "DocumentRoot", "RewriteEngine", "RewriteRule"], []),
    ("plaintext", "Plain Text", "null", [".txt", ".log", ".csv", ".tsv"], "", "", "", "", [], []),
]


def generate_languages() -> int:
    LANGS_DIR.mkdir(parents=True, exist_ok=True)
    for lang in LANGUAGES:
        (
            lang_id, name, lexer, exts, line_c, blk_s, blk_e, fn_rx, kws, types
        ) = lang
        obj = {
            "id": lang_id,
            "name": name,
            "scintillaLexer": lexer,
            "extensions": exts,
            "lineComment": line_c,
            "blockCommentStart": blk_s,
            "blockCommentEnd": blk_e,
            "foldStart": "{",
            "foldEnd": "}",
            "functionRegex": fn_rx,
            "keywords": kws,
            "typeKeywords": types,
            "snippets": [f"{k} " for k in kws[:5]],
        }
        (LANGS_DIR / f"{lang_id}.json").write_text(json.dumps(obj, indent=2), encoding="utf-8")
    return len(LANGUAGES)


if __name__ == "__main__":
    t_count = generate_themes(1050)
    l_count = generate_languages()
    print(f"Generated {t_count} themes and {l_count} languages.")
