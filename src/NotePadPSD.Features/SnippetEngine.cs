using System.Text;

namespace NotePadPSD.Features;

public sealed record SnippetEntry(
    string Id,
    string Trigger,
    string LanguageId,
    string Description,
    string Body);

public sealed record SnippetExpansion(
    string ExpandedText,
    int CaretOffset);

/// <summary>
/// Multi-language live code snippet library with indentation-aware $CURSOR$ expansion.
/// </summary>
public static class SnippetEngine
{
    public static IReadOnlyList<SnippetEntry> BuiltInSnippets { get; } = new SnippetEntry[]
    {
        new("html5", "html5", "html", "HTML5 Boilerplate Document",
            "<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n  <meta charset=\"UTF-8\">\n  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">\n  <title>Document</title>\n</head>\n<body>\n  $CURSOR$\n</body>\n</html>"),
        new("css.flex", "flex", "css", "CSS3 Flexbox Center Container",
            "display: flex;\njustify-content: center;\nalign-items: center;\ngap: 1rem;$CURSOR$"),
        new("css.grid", "grid", "css", "CSS3 Responsive Auto-Fit Grid",
            "display: grid;\ngrid-template-columns: repeat(auto-fit, minmax(240px, 1fr));\ngap: 1rem;$CURSOR$"),
        new("js.fetch", "fetch", "javascript", "Async Fetch JSON Pattern",
            "const res = await fetch(\"$CURSOR$\");\nif (!res.ok) throw new Error(`HTTP ${res.status}`);\nconst data = await res.json();"),
        new("js.try", "trycatch", "javascript", "Try / Catch Block",
            "try {\n  $CURSOR$\n} catch (err) {\n  console.error(err);\n}"),
        new("cs.class", "class", "csharp", "C# Public Sealed Class",
            "public sealed class $CURSOR$\n{\n}"),
        new("cs.prop", "prop", "csharp", "C# Auto Property",
            "public string $CURSOR$ { get; set; } = string.Empty;"),
        new("cs.try", "try", "csharp", "C# Try / Catch Block",
            "try\n{\n    $CURSOR$\n}\ncatch (Exception ex)\n{\n    Console.WriteLine(ex.Message);\n}"),
        new("cs.main", "main", "csharp", "C# Console Program Entry",
            "using System;\n\nConsole.WriteLine(\"$CURSOR$\");"),
        new("py.main", "ifmain", "python", "Python __main__ Guard",
            "def main() -> None:\n    $CURSOR$\n\n\nif __name__ == \"__main__\":\n    main()"),
        new("py.class", "class", "python", "Python Dataclass Template",
            "from dataclasses import dataclass\n\n@dataclass\nclass $CURSOR$:\n    name: str"),
        new("go.func", "gofunc", "go", "Go Function with Error Return",
            "func $CURSOR$() error {\n\treturn nil\n}"),
        new("rust.fn", "fn", "rust", "Rust Function returning Result",
            "fn $CURSOR$() -> Result<(), Box<dyn std::error::Error>> {\n    Ok(())\n}"),
        new("sql.sel", "sel", "sql", "SQL Select with Where and Order",
            "SELECT *\nFROM $CURSOR$\nWHERE 1 = 1\nORDER BY 1 DESC;"),
        new("sql.join", "join", "sql", "SQL Inner Join Query",
            "SELECT a.*, b.*\nFROM $CURSOR$ a\nINNER JOIN other_table b ON a.id = b.id;"),
        new("md.table", "table", "markdown", "Markdown 2-Column Table",
            "| Column 1 | Column 2 |\n| --- | --- |\n| $CURSOR$ | Value |")
    };

    public static IReadOnlyList<SnippetEntry> FindForLanguage(string? languageId, string? query = null)
    {
        IEnumerable<SnippetEntry> items = BuiltInSnippets;
        if (!string.IsNullOrWhiteSpace(languageId) && !string.Equals(languageId, "plaintext", StringComparison.OrdinalIgnoreCase))
        {
            items = items.Where(s => string.Equals(s.LanguageId, languageId, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            string q = query.Trim();
            items = items.Where(s =>
                s.Trigger.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.Description.Contains(q, StringComparison.OrdinalIgnoreCase));
        }
        return items.ToList();
    }

    public static SnippetEntry? MatchTrigger(string? languageId, string trigger)
    {
        if (string.IsNullOrWhiteSpace(trigger))
            return null;

        return BuiltInSnippets.FirstOrDefault(s =>
            string.Equals(s.Trigger, trigger, StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(languageId) || string.Equals(s.LanguageId, languageId, StringComparison.OrdinalIgnoreCase)));
    }

    public static SnippetExpansion Expand(SnippetEntry snippet, string baseIndent = "", string eol = "\r\n")
    {
        string[] lines = snippet.Body.Replace("\r\n", "\n").Split('\n');
        var sb = new StringBuilder();
        int caretOffset = -1;

        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(eol);
                sb.Append(baseIndent);
            }

            string line = lines[i];
            int cursorIdx = line.IndexOf("$CURSOR$", StringComparison.Ordinal);
            if (cursorIdx >= 0)
            {
                sb.Append(line[..cursorIdx]);
                caretOffset = sb.Length;
                sb.Append(line[(cursorIdx + "$CURSOR$".Length)..]);
            }
            else
            {
                sb.Append(line);
            }
        }

        string text = sb.ToString();
        return new SnippetExpansion(text, caretOffset >= 0 ? caretOffset : text.Length);
    }
}
