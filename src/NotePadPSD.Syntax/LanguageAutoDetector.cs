namespace NotePadPSD.Syntax;

/// <summary>
/// Provides fast heuristic programming-language auto-detection while typing,
/// document/text type classification, and predefined standard-library functions/methods per language.
/// </summary>
public static class LanguageAutoDetector
{
    private static readonly Dictionary<string, string[]> StandardFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["csharp"] = new[]
        {
            "Console.WriteLine", "Console.ReadLine", "string.IsNullOrWhiteSpace", "string.IsNullOrEmpty",
            "string.Join", "Task.Run", "Task.WhenAll", "Task.Delay", "File.ReadAllTextAsync",
            "File.WriteAllTextAsync", "Path.Combine", "JsonSerializer.Serialize", "JsonSerializer.Deserialize",
            "StringBuilder", "Dictionary", "List", "Enumerable.Range", "Guid.NewGuid", "DateTime.UtcNow"
        },
        ["python"] = new[]
        {
            "print", "len", "range", "enumerate", "zip", "sorted", "reversed", "isinstance", "type",
            "open", "int", "str", "float", "bool", "list", "dict", "set", "tuple", "any", "all",
            "json.loads", "json.dumps", "os.path.join", "pathlib.Path", "asyncio.run", "re.compile"
        },
        ["javascript"] = new[]
        {
            "console.log", "console.error", "console.warn", "document.querySelector",
            "document.querySelectorAll", "document.getElementById", "addEventListener", "fetch",
            "JSON.parse", "JSON.stringify", "Object.keys", "Object.values", "Object.entries",
            "Array.isArray", "Promise.all", "setTimeout", "setInterval", "Math.max", "Math.min"
        },
        ["typescript"] = new[]
        {
            "console.log", "console.error", "document.querySelector", "fetch", "JSON.parse",
            "JSON.stringify", "Object.keys", "Object.entries", "Promise.all", "Array.from",
            "Partial", "Record", "Readonly", "Pick", "Omit", "ReturnType"
        },
        ["java"] = new[]
        {
            "System.out.println", "System.err.println", "String.format", "String.valueOf",
            "Objects.requireNonNull", "Collections.sort", "Arrays.asList", "List.of", "Map.of",
            "Optional.ofNullable", "Files.readString", "Paths.get", "CompletableFuture.supplyAsync"
        },
        ["cpp"] = new[]
        {
            "std::cout", "std::cerr", "std::cin", "std::endl", "std::string", "std::vector",
            "std::map", "std::unordered_map", "std::unique_ptr", "std::shared_ptr", "std::make_unique",
            "std::make_shared", "std::sort", "std::move", "std::getline", "printf", "sizeof"
        },
        ["c"] = new[]
        {
            "printf", "fprintf", "sprintf", "snprintf", "scanf", "malloc", "calloc", "realloc",
            "free", "memcpy", "memset", "strlen", "strcmp", "strcpy", "strncpy", "fopen", "fclose", "fread", "fwrite"
        },
        ["go"] = new[]
        {
            "fmt.Println", "fmt.Printf", "fmt.Sprintf", "fmt.Errorf", "errors.New", "make", "len",
            "cap", "append", "copy", "close", "panic", "recover", "json.Marshal", "json.Unmarshal",
            "http.ListenAndServe", "context.Background", "sync.WaitGroup"
        },
        ["rust"] = new[]
        {
            "println!", "eprintln!", "format!", "vec!", "panic!", "assert_eq!", "dbg!",
            "String::from", "Vec::new", "HashMap::new", "Option::Some", "Result::Ok", "std::fs::read_to_string"
        },
        ["sql"] = new[]
        {
            "COUNT(*)", "SUM", "AVG", "MIN", "MAX", "COALESCE", "NULLIF", "CAST", "CONVERT",
            "ROW_NUMBER()", "RANK()", "DENSE_RANK()", "LOWER", "UPPER", "TRIM", "SUBSTRING", "CURRENT_TIMESTAMP"
        },
        ["postgresql"] = new[]
        {
            "COUNT(*)", "COALESCE", "NULLIF", "JSONB_BUILD_OBJECT", "ARRAY_AGG", "STRING_AGG",
            "NOW()", "GEN_RANDOM_UUID()", "DATE_TRUNC", "ROW_NUMBER()"
        },
        ["mysql"] = new[]
        {
            "COUNT(*)", "IFNULL", "COALESCE", "CONCAT", "GROUP_CONCAT", "NOW()", "DATE_FORMAT", "JSON_EXTRACT"
        },
        ["php"] = new[]
        {
            "echo", "print_r", "var_dump", "strlen", "str_replace", "explode", "implode",
            "array_map", "array_filter", "array_merge", "json_encode", "json_decode", "isset", "empty", "count"
        },
        ["kotlin"] = new[]
        {
            "println", "print", "listOf", "mutableListOf", "mapOf", "mutableMapOf", "setOf",
            "requireNotNull", "checkNotNull", "let", "apply", "also", "run", "with", "launch", "async"
        },
        ["swift"] = new[]
        {
            "print", "debugPrint", "fatalError", "precondition", "DispatchQueue.main.async",
            "JSONDecoder", "JSONEncoder", "URLSession.shared.dataTask"
        },
        ["powershell"] = new[]
        {
            "Write-Host", "Write-Output", "Write-Error", "Get-Content", "Set-Content", "Get-ChildItem",
            "Select-String", "Where-Object", "ForEach-Object", "Invoke-RestMethod", "ConvertTo-Json", "ConvertFrom-Json"
        },
        ["bash"] = new[]
        {
            "echo", "printf", "read", "grep", "awk", "sed", "find", "xargs", "curl", "jq", "mkdir", "chmod", "export"
        },
        ["html"] = new[]
        {
            "<!DOCTYPE html>", "<div class=\"\">", "<span class=\"\">", "<button type=\"button\">",
            "<script src=\"\"></script>", "<link rel=\"stylesheet\" href=\"\">"
        },
        ["css"] = new[]
        {
            "display: flex;", "display: grid;", "justify-content: center;", "align-items: center;",
            "grid-template-columns:", "border-radius:", "box-shadow:", "transition:", "var(--)"
        },
        ["ruby"] = new[]
        {
            "puts", "print", "p", "gets", "each", "map", "select", "reject", "reduce", "attr_accessor", "require"
        },
        ["dart"] = new[]
        {
            "print", "Future.delayed", "Future.wait", "StreamBuilder", "setState", "Scaffold", "Container", "Text"
        },
        ["json"] = new[] { "true", "false", "null" }
    };

    public static IReadOnlyList<string> GetPredefinedFunctions(string? languageId)
    {
        if (string.IsNullOrWhiteSpace(languageId))
            return Array.Empty<string>();

        return StandardFunctions.TryGetValue(languageId, out var funcs)
            ? funcs
            : Array.Empty<string>();
    }

    public static string GetDocumentType(string? languageId, string? filePath)
    {
        if (!string.IsNullOrWhiteSpace(filePath))
        {
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext is ".log" or ".out") return "Log / Stream";
            if (ext is ".bin" or ".exe" or ".dll" or ".dat") return "Binary / Hex";
        }

        if (string.IsNullOrWhiteSpace(languageId) || languageId.Equals("plaintext", StringComparison.OrdinalIgnoreCase))
            return "Plain Text";

        return languageId.ToLowerInvariant() switch
        {
            "json" or "jsonc" or "yaml" or "toml" or "ini" or "xml" or "gitignore" or "nginx" or "apache" => "Configuration / Data",
            "markdown" or "html" or "latex" or "bibtex" or "svg" or "xaml" or "css" or "scss" or "less" => "Markup / Docs",
            "diff" => "Patch / Diff",
            _ => "Source Code"
        };
    }

    /// <summary>
    /// Heuristically detects a programming language from partial or full document text.
    /// Returns null when the text is too short or ambiguous.
    /// </summary>
    public static string? DetectLanguageId(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length < 10)
            return null;

        string sample = text.Length > 4096 ? text[..4096] : text;
        string trimmed = sample.TrimStart();

        // Shebangs
        if (trimmed.StartsWith("#!", StringComparison.Ordinal))
        {
            int nl = trimmed.IndexOf('\n');
            string firstLine = (nl > 0 ? trimmed[..nl] : trimmed).ToLowerInvariant();
            if (firstLine.Contains("python")) return "python";
            if (firstLine.Contains("bash") || firstLine.Contains("/sh") || firstLine.Contains("zsh")) return "bash";
            if (firstLine.Contains("node")) return "javascript";
            if (firstLine.Contains("pwsh") || firstLine.Contains("powershell")) return "powershell";
            if (firstLine.Contains("ruby")) return "ruby";
            if (firstLine.Contains("perl")) return "perl";
        }

        // JSON
        if ((trimmed.StartsWith("{", StringComparison.Ordinal) || trimmed.StartsWith("[", StringComparison.Ordinal))
            && trimmed.Contains("\":", StringComparison.Ordinal))
        {
            return trimmed.Contains("//", StringComparison.Ordinal) || trimmed.Contains("/*", StringComparison.Ordinal)
                ? "jsonc"
                : "json";
        }

        // HTML / XML / XAML / SVG
        if (trimmed.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
            return "html";
        if (trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
            return "xml";
        if (trimmed.StartsWith("<svg", StringComparison.OrdinalIgnoreCase))
            return "svg";
        if (trimmed.Contains("xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml", StringComparison.OrdinalIgnoreCase))
            return "xaml";

        // PHP
        if (trimmed.StartsWith("<?php", StringComparison.OrdinalIgnoreCase))
            return "php";

        // C#
        if (sample.Contains("using System;", StringComparison.Ordinal) ||
            (sample.Contains("namespace ", StringComparison.Ordinal) &&
             (sample.Contains("public class ", StringComparison.Ordinal) || sample.Contains("public record ", StringComparison.Ordinal))))
            return "csharp";

        // Java
        if (sample.Contains("public static void main(", StringComparison.Ordinal) ||
            sample.Contains("System.out.println(", StringComparison.Ordinal) ||
            (sample.Contains("package ", StringComparison.Ordinal) && sample.Contains("import java.", StringComparison.Ordinal)))
            return "java";

        // Go
        if (sample.Contains("package main", StringComparison.Ordinal) && sample.Contains("func ", StringComparison.Ordinal))
            return "go";

        // Rust
        if (sample.Contains("fn main()", StringComparison.Ordinal) || sample.Contains("println!(", StringComparison.Ordinal) ||
            (sample.Contains("let mut ", StringComparison.Ordinal) && sample.Contains("fn ", StringComparison.Ordinal)))
            return "rust";

        // C / C++
        if (sample.Contains("#include <", StringComparison.Ordinal) || sample.Contains("#include \"", StringComparison.Ordinal))
        {
            return sample.Contains("std::", StringComparison.Ordinal) ||
                   sample.Contains("iostream", StringComparison.Ordinal) ||
                   sample.Contains("namespace ", StringComparison.Ordinal)
                ? "cpp"
                : "c";
        }

        // Python
        if ((sample.Contains("def ", StringComparison.Ordinal) && sample.Contains("):", StringComparison.Ordinal)) ||
            (sample.Contains("import ", StringComparison.Ordinal) && sample.Contains("print(", StringComparison.Ordinal)))
            return "python";

        // TypeScript vs JavaScript
        if ((sample.Contains("interface ", StringComparison.Ordinal) || sample.Contains(": string", StringComparison.Ordinal) || sample.Contains(": number", StringComparison.Ordinal)) &&
            (sample.Contains("function ", StringComparison.Ordinal) || sample.Contains("const ", StringComparison.Ordinal) || sample.Contains("export ", StringComparison.Ordinal)))
            return "typescript";

        if (sample.Contains("console.log(", StringComparison.Ordinal) ||
            sample.Contains("document.querySelector", StringComparison.Ordinal) ||
            (sample.Contains("function ", StringComparison.Ordinal) && sample.Contains("const ", StringComparison.Ordinal)))
            return "javascript";

        // SQL
        string upper = sample.ToUpperInvariant();
        if ((upper.Contains("SELECT ") && upper.Contains(" FROM ")) ||
            upper.Contains("CREATE TABLE ") ||
            upper.Contains("INSERT INTO "))
            return "sql";

        // PowerShell
        if (sample.Contains("Write-Host ", StringComparison.OrdinalIgnoreCase) ||
            sample.Contains("Get-ChildItem", StringComparison.OrdinalIgnoreCase) ||
            sample.Contains("param(", StringComparison.OrdinalIgnoreCase))
            return "powershell";

        // Dockerfile
        if (trimmed.StartsWith("FROM ", StringComparison.Ordinal) && sample.Contains("\nRUN ", StringComparison.Ordinal))
            return "dockerfile";

        // Markdown
        if (trimmed.StartsWith("# ", StringComparison.Ordinal) && (sample.Contains("\n## ", StringComparison.Ordinal) || sample.Contains("```", StringComparison.Ordinal)))
            return "markdown";

        return null;
    }
}
