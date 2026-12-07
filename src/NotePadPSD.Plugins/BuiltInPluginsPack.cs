using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NotePadPSD.Core.Contracts;
using NotePadPSD.Core.Formatting;
using NotePadPSD.Core.Text;

namespace NotePadPSD.Plugins;

/// <summary>
/// Metadata and execution handler for a built-in Notepad++-compatible plugin tool.
/// </summary>
public sealed record BuiltInPluginEntry(
    int Index,
    string Id,
    string Name,
    string Category,
    string Description,
    Action<IPluginContext> Execute);

/// <summary>
/// Built-in catalog of the Top 100 Notepad++-style plugins (XML Tools, JSON Viewer, TextFX,
/// MIME Tools, Converter, Compare/Hex/Analysis, NppCrypt, Code Alignment, and Workspace utilities).
/// </summary>
public static class BuiltInPluginsPack
{
    private static readonly FormatterService Formatter = new();

    public static IReadOnlyList<BuiltInPluginEntry> GetAll() => Entries;

    private static readonly IReadOnlyList<BuiltInPluginEntry> Entries = BuildCatalog();

    private static IReadOnlyList<BuiltInPluginEntry> BuildCatalog()
    {
        int idx = 1;
        var list = new List<BuiltInPluginEntry>(100);
        void Add(string id, string name, string cat, string desc, Action<IPluginContext> exec) =>
            list.Add(new BuiltInPluginEntry(idx++, id, name, cat, desc, exec));

        // 1-15: XML, HTML & Markup Tools
        Add("xml.pretty", "XML Tools - Pretty Print", "XML & Markup", "Format XML with indentation", ctx => FormatWith(ctx, "xml"));
        Add("xml.linearize", "XML Tools - Linearize", "XML & Markup", "Collapse XML onto a single line", ctx => Transform(ctx, s => Regex.Replace(s, @">\s+<", "><").Trim()));
        Add("xml.validate", "XML Tools - Validate Syntax", "XML & Markup", "Validate well-formed XML", ctx => ValidateXml(ctx));
        Add("xml.escape", "XML Tools - Escape Entities", "XML & Markup", "Escape < > & \" ' to XML entities", ctx => Transform(ctx, WebUtility.HtmlEncode));
        Add("xml.unescape", "XML Tools - Unescape Entities", "XML & Markup", "Decode XML entities to text", ctx => Transform(ctx, WebUtility.HtmlDecode));
        Add("html.tidy", "HTML Tidy - Pretty Print", "XML & Markup", "Format HTML indentation", ctx => FormatWith(ctx, "html"));
        Add("html.strip", "HTML Strip Tags", "XML & Markup", "Remove all HTML/XML tags", ctx => Transform(ctx, s => Regex.Replace(s, "<[^>]+>", string.Empty)));
        Add("html.br", "HTML Wrap Lines in <p>", "XML & Markup", "Wrap each non-empty line in <p>...</p>", ctx => TransformLines(ctx, l => string.IsNullOrWhiteSpace(l) ? l : $"<p>{l}</p>"));
        Add("svg.format", "SVG Optimizer / Format", "XML & Markup", "Format SVG markup cleanly", ctx => FormatWith(ctx, "svg"));
        Add("xaml.format", "XAML Styler / Format", "XML & Markup", "Format XAML layout markup", ctx => FormatWith(ctx, "xaml"));
        Add("md.format", "Markdown++ Normalize", "XML & Markup", "Normalize Markdown headings and spacing", ctx => FormatWith(ctx, "markdown"));
        Add("md.toc", "Markdown TOC Generator", "XML & Markup", "Generate Table of Contents from # headings", ctx => InsertMarkdownToc(ctx));
        Add("md.table", "CSV to Markdown Table", "XML & Markup", "Convert CSV lines into a Markdown table", ctx => Transform(ctx, CsvToMarkdownTable));
        Add("md.boldLines", "Markdown Bullet List", "XML & Markup", "Prefix selected lines with '- '", ctx => TransformLines(ctx, l => string.IsNullOrWhiteSpace(l) ? l : $"- {l.TrimStart()}"));
        Add("xml.attrSort", "XML Tag Summary", "XML & Markup", "Count unique XML/HTML tags in document", ctx => SummarizePattern(ctx, @"<([A-Za-z_][\w:-]*)", "XML/HTML Tag Counts"));

        // 16-30: JSON, YAML & Data Tools
        Add("json.viewer", "JSON Viewer - Format (2 Spaces)", "JSON & Data", "Pretty-print JSON with 2-space indent", ctx => TransformResult(ctx, Formatter.BeautifyJson(ctx.GetActiveText(), new JsonFormatOptions(2))));
        Add("json.format4", "JSON Viewer - Format (4 Spaces)", "JSON & Data", "Pretty-print JSON with 4-space indent", ctx => TransformResult(ctx, Formatter.BeautifyJson(ctx.GetActiveText(), new JsonFormatOptions(4))));
        Add("json.minify", "JSON Viewer - Compress / Minify", "JSON & Data", "Minify JSON to compact form", ctx => TransformResult(ctx, Formatter.MinifyJson(ctx.GetActiveText())));
        Add("json.sort", "JSON Sort Keys Recursively", "JSON & Data", "Sort all JSON object keys alphabetically", ctx => TransformResult(ctx, Formatter.BeautifyJson(ctx.GetActiveText(), new JsonFormatOptions(2, false, true))));
        Add("json.validate", "JSON Syntax Validator", "JSON & Data", "Validate JSON with line/column diagnostics", ctx => ValidateJson(ctx));
        Add("json.stripJsonc", "JSONC Comment Stripper", "JSON & Data", "Strip // and /* */ comments from JSONC", ctx => TransformResult(ctx, Formatter.BeautifyJson(ctx.GetActiveText(), new JsonFormatOptions(2, false, false, true))));
        Add("json.escape", "JSON String Escape", "JSON & Data", "Escape text for JSON string literal", ctx => Transform(ctx, Formatter.EscapeJsonString));
        Add("json.unescape", "JSON String Unescape", "JSON & Data", "Unescape JSON string literal", ctx => Transform(ctx, Formatter.UnescapeJsonString));
        Add("yaml.format", "YAML Formatter", "JSON & Data", "Normalize YAML indentation and spacing", ctx => FormatWith(ctx, "yaml"));
        Add("csv.toJson", "CSV to JSON Array", "JSON & Data", "Convert headered CSV into JSON array", ctx => Transform(ctx, CsvToJson));
        Add("tsv.toCsv", "TSV to CSV Converter", "JSON & Data", "Convert tab-separated values to CSV", ctx => Transform(ctx, s => s.Replace('\t', ',')));
        Add("csv.toTsv", "CSV to TSV Converter", "JSON & Data", "Convert comma-separated values to TSV", ctx => Transform(ctx, s => s.Replace(',', '\t')));
        Add("ini.sort", "INI / .env Sort Keys", "JSON & Data", "Sort key=value lines alphabetically", ctx => Transform(ctx, s => TextManipulation.SortLines(s, false, false, true)));
        Add("query.toJson", "QueryString to JSON", "JSON & Data", "Parse URL query parameters into JSON", ctx => Transform(ctx, QueryStringToJson));
        Add("sql.format", "Poor Man's T-SQL Formatter", "JSON & Data", "Format SQL clauses and uppercase keywords", ctx => FormatWith(ctx, "sql"));

        // 31-55: TextFX & Editing PowerTools
        Add("textfx.sortAsc", "TextFX Sort Lines Asc", "TextFX & Editing", "Sort lines ascending (case-sensitive)", ctx => Transform(ctx, s => TextManipulation.SortLines(s, false, false, true)));
        Add("textfx.sortDesc", "TextFX Sort Lines Desc", "TextFX & Editing", "Sort lines descending", ctx => Transform(ctx, s => TextManipulation.SortLines(s, true, false, true)));
        Add("textfx.sortUnique", "TextFX Sort Unique Lines", "TextFX & Editing", "Sort lines and remove duplicates", ctx => Transform(ctx, s => TextManipulation.RemoveDuplicateLines(TextManipulation.SortLines(s, false, false, true))));
        Add("textfx.zapGremlins", "TextFX Zap Gremlins", "TextFX & Editing", "Strip non-printable control characters", ctx => Transform(ctx, s => new string(s.Where(c => c == '\r' || c == '\n' || c == '\t' || !char.IsControl(c)).ToArray())));
        Add("textfx.asciiOnly", "TextFX Strip Non-ASCII", "TextFX & Editing", "Remove non-ASCII characters", ctx => Transform(ctx, s => new string(s.Where(c => c <= 127).ToArray())));
        Add("textfx.quoteDouble", "TextFX Quote Lines (\")", "TextFX & Editing", "Wrap each line in double quotes", ctx => TransformLines(ctx, l => $"\"{l}\""));
        Add("textfx.quoteSingle", "TextFX Quote Lines (')", "TextFX & Editing", "Wrap each line in single quotes", ctx => TransformLines(ctx, l => $"'{l}'"));
        Add("textfx.unquote", "TextFX Unquote Lines", "TextFX & Editing", "Remove surrounding quotes on each line", ctx => TransformLines(ctx, l => l.Trim().Trim('"', '\'')));
        Add("textfx.addLineNums", "TextFX Insert Line Numbers", "TextFX & Editing", "Prefix every line with 1-based line number", ctx => AddLineNumbers(ctx));
        Add("textfx.stripLineNums", "TextFX Strip Line Numbers", "TextFX & Editing", "Remove leading numeric prefixes", ctx => TransformLines(ctx, l => Regex.Replace(l, @"^\s*\d+[:.\)\s]+\s*", string.Empty)));
        Add("textfx.reverseLines", "TextFX Reverse Line Order", "TextFX & Editing", "Reverse order of all lines", ctx => Transform(ctx, s => string.Join(Environment.NewLine, SplitLines(s).Reverse())));
        Add("textfx.shuffleLines", "TextFX Shuffle Lines", "TextFX & Editing", "Randomly shuffle lines", ctx => Transform(ctx, s => string.Join(Environment.NewLine, SplitLines(s).OrderBy(_ => Random.Shared.Next()))));
        Add("textfx.dedup", "TextFX Remove Duplicates", "TextFX & Editing", "Remove duplicate lines preserving order", ctx => Transform(ctx, s => TextManipulation.RemoveDuplicateLines(s)));
        Add("textfx.dedupConsec", "TextFX Remove Consec Duplicates", "TextFX & Editing", "Remove consecutive duplicate lines", ctx => Transform(ctx, s => TextManipulation.RemoveConsecutiveDuplicates(s)));
        Add("textfx.removeEmpty", "TextFX Remove Empty Lines", "TextFX & Editing", "Delete blank and whitespace-only lines", ctx => Transform(ctx, s => TextManipulation.RemoveEmptyLines(s, true)));
        Add("textfx.collapseBlank", "TextFX Collapse Blank Lines", "TextFX & Editing", "Collapse multiple blank lines into one", ctx => Transform(ctx, s => Regex.Replace(s, @"(\r?\n){3,}", Environment.NewLine + Environment.NewLine)));
        Add("textfx.wrap80", "TextFX Wrap Lines (80 cols)", "TextFX & Editing", "Hard-wrap lines at 80 characters", ctx => Transform(ctx, s => TextManipulation.SplitLines(s, 80)));
        Add("textfx.unwrap", "TextFX Join / Unwrap Lines", "TextFX & Editing", "Join lines with single spaces", ctx => Transform(ctx, s => TextManipulation.JoinLines(s)));
        Add("textfx.trimBoth", "TextFX Trim All Whitespace", "TextFX & Editing", "Trim leading and trailing spaces per line", ctx => Transform(ctx, s => TextManipulation.TrimBoth(s)));
        Add("textfx.camelCase", "Case Converter - camelCase", "TextFX & Editing", "Convert identifiers to camelCase", ctx => Transform(ctx, ToCamelCase));
        Add("textfx.snakeCase", "Case Converter - snake_case", "TextFX & Editing", "Convert identifiers to snake_case", ctx => Transform(ctx, ToSnakeCase));
        Add("textfx.kebabCase", "Case Converter - kebab-case", "TextFX & Editing", "Convert identifiers to kebab-case", ctx => Transform(ctx, s => ToSnakeCase(s).Replace('_', '-')));
        Add("textfx.titleCase", "Case Converter - Title Case", "TextFX & Editing", "Convert text to Title Case", ctx => Transform(ctx, s => TextManipulation.ConvertCase(s, TextCase.Title)));
        Add("textfx.invertCase", "Case Converter - iNVERT cASE", "TextFX & Editing", "Invert character casing", ctx => Transform(ctx, s => TextManipulation.ConvertCase(s, TextCase.Invert)));
        Add("textfx.smartQuotes", "Smart Quotes to ASCII", "TextFX & Editing", "Replace curly quotes and dashes with ASCII", ctx => Transform(ctx, s => s.Replace('\u201C', '"').Replace('\u201D', '"').Replace('\u2018', '\'').Replace('\u2019', '\'').Replace('\u2014', '-').Replace('\u2013', '-')));

        // 56-75: Code Alignment, Formatting & Analysis
        Add("code.jsFormat", "JSTool / JSMin - Format JS", "Code & Analysis", "Format JavaScript/TypeScript code", ctx => FormatWith(ctx, "javascript"));
        Add("code.jsMinify", "JSMin - Minify JS", "Code & Analysis", "Strip comments and extra whitespace from JS", ctx => Transform(ctx, MinifyBraceCode));
        Add("code.cssFormat", "CSS Pretty Print", "Code & Analysis", "Format CSS/SCSS stylesheets", ctx => FormatWith(ctx, "css"));
        Add("code.cssMinify", "CSS Minifier", "Code & Analysis", "Minify CSS stylesheet", ctx => Transform(ctx, MinifyBraceCode));
        Add("code.csFormat", "C# Code Formatter", "Code & Analysis", "Format C# source code", ctx => FormatWith(ctx, "csharp"));
        Add("code.pyFormat", "Python PEP-8 Indenter", "Code & Analysis", "Normalize Python indentation", ctx => FormatWith(ctx, "python"));
        Add("code.alignEq", "CodeAlignment - Align on '='", "Code & Analysis", "Align assignment operators vertically", ctx => Transform(ctx, s => AlignOnDelimiter(s, "=")));
        Add("code.alignColon", "CodeAlignment - Align on ':'", "Code & Analysis", "Align colons vertically", ctx => Transform(ctx, s => AlignOnDelimiter(s, ":")));
        Add("code.alignComma", "CodeAlignment - Align on ','", "Code & Analysis", "Align CSV/list columns on commas", ctx => Transform(ctx, s => AlignOnDelimiter(s, ",")));
        Add("code.brackets", "BracketsCheck - Balance Audit", "Code & Analysis", "Check (), {}, [] balance in document", ctx => CheckBrackets(ctx));
        Add("code.stripCComments", "Strip C-Style Comments", "Code & Analysis", "Remove // and /* */ comments", ctx => Transform(ctx, s => Regex.Replace(Regex.Replace(s, @"/\*[\s\S]*?\*/", string.Empty), @"//.*", string.Empty)));
        Add("code.stripHashComments", "Strip Hash (#) Comments", "Code & Analysis", "Remove # comments", ctx => TransformLines(ctx, l => Regex.Replace(l, @"#.*$", string.Empty).TrimEnd()));
        Add("analyze.urls", "AnalyzePlugin - Extract URLs", "Code & Analysis", "List all http/https URLs in document", ctx => ExtractMatches(ctx, @"https?://[^\s""'<>]+", "Extracted URLs"));
        Add("analyze.emails", "AnalyzePlugin - Extract Emails", "Code & Analysis", "List all email addresses in document", ctx => ExtractMatches(ctx, @"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", "Extracted Emails"));
        Add("analyze.ips", "AnalyzePlugin - Extract IPv4", "Code & Analysis", "List all IPv4 addresses in document", ctx => ExtractMatches(ctx, @"\b(?:\d{1,3}\.){3}\d{1,3}\b", "Extracted IPv4 Addresses"));
        Add("analyze.numbers", "AnalyzePlugin - Sum All Numbers", "Code & Analysis", "Sum all numeric values in document", ctx => SumNumbers(ctx));
        Add("analyze.wordFreq", "Text Analysis - Word Frequency", "Code & Analysis", "Show Top 20 most frequent words", ctx => SummarizePattern(ctx, @"\b([A-Za-z_][A-Za-z0-9_]{2,})\b", "Top Words"));
        Add("analyze.lineLen", "Text Analysis - Max Line Length", "Code & Analysis", "Report longest line and average length", ctx => ReportLineStats(ctx));
        Add("analyze.trailWs", "Whitespace Audit", "Code & Analysis", "Count lines with trailing spaces or tabs", ctx => ReportTrailingWhitespace(ctx));
        Add("analyze.tabsTo4", "IndentByFold - Tabs to 4 Spaces", "Code & Analysis", "Convert all TAB characters to 4 spaces", ctx => Transform(ctx, s => TextManipulation.TabsToSpaces(s, 4)));

        // 76-92: MIME Tools, Converters & NppCrypt
        Add("mime.b64Enc", "MIME Tools - Base64 Encode", "MIME & Crypto", "Encode text to Base64", ctx => Transform(ctx, TextManipulation.EncodeBase64));
        Add("mime.b64Dec", "MIME Tools - Base64 Decode", "MIME & Crypto", "Decode Base64 to UTF-8 text", ctx => Transform(ctx, TextManipulation.DecodeBase64));
        Add("mime.urlEnc", "MIME Tools - URL Encode", "MIME & Crypto", "Percent-encode URL string", ctx => Transform(ctx, TextManipulation.UrlEncode));
        Add("mime.urlDec", "MIME Tools - URL Decode", "MIME & Crypto", "Decode percent-encoded URL string", ctx => Transform(ctx, TextManipulation.UrlDecode));
        Add("conv.asciiHex", "Converter - ASCII to HEX", "MIME & Crypto", "Convert text bytes to space-separated HEX", ctx => Transform(ctx, s => string.Join(" ", Encoding.UTF8.GetBytes(s).Select(b => b.ToString("X2")))));
        Add("conv.hexAscii", "Converter - HEX to ASCII", "MIME & Crypto", "Convert hex bytes back to UTF-8 text", ctx => Transform(ctx, HexToAscii));
        Add("conv.decHex", "Converter - Decimal to Hex", "MIME & Crypto", "Convert decimal integers per line to 0xHEX", ctx => TransformLines(ctx, l => long.TryParse(l.Trim(), out var v) ? $"0x{v:X}" : l));
        Add("conv.hexDec", "Converter - Hex to Decimal", "MIME & Crypto", "Convert 0xHEX values per line to decimal", ctx => TransformLines(ctx, l => long.TryParse(l.Trim().Replace("0x", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber, null, out var v) ? v.ToString(CultureInfo.InvariantCulture) : l));
        Add("conv.decBin", "Converter - Decimal to Binary", "MIME & Crypto", "Convert decimal integers to binary", ctx => TransformLines(ctx, l => long.TryParse(l.Trim(), out var v) ? Convert.ToString(v, 2) : l));
        Add("conv.unixIso", "Converter - Unix Epoch to ISO8601", "MIME & Crypto", "Convert Unix seconds to UTC ISO8601", ctx => TransformLines(ctx, l => long.TryParse(l.Trim(), out var v) ? DateTimeOffset.FromUnixTimeSeconds(v).UtcDateTime.ToString("O") : l));
        Add("conv.rot13", "NppCrypt - ROT13 Cipher", "MIME & Crypto", "Apply ROT13 substitution cipher", ctx => Transform(ctx, Rot13));
        Add("crypto.guid", "UUID / GUID Generator", "MIME & Crypto", "Append a new lowercase UUID v4", ctx => ctx.SetActiveText(ctx.GetActiveText() + Guid.NewGuid().ToString("D")));
        Add("crypto.md5", "NppCrypt - MD5 Digest", "MIME & Crypto", "Compute MD5 hash of active text", ctx => ctx.ShowNotification($"MD5: {TextManipulation.ComputeHash(ctx.GetActiveText(), HashType.MD5)}"));
        Add("crypto.sha1", "NppCrypt - SHA-1 Digest", "MIME & Crypto", "Compute SHA-1 hash of active text", ctx => ctx.ShowNotification($"SHA-1: {TextManipulation.ComputeHash(ctx.GetActiveText(), HashType.SHA1)}"));
        Add("crypto.sha256", "NppCrypt - SHA-256 Digest", "MIME & Crypto", "Compute SHA-256 hash of active text", ctx => ctx.ShowNotification($"SHA-256: {TextManipulation.ComputeHash(ctx.GetActiveText(), HashType.SHA256)}"));
        Add("crypto.sha512", "NppCrypt - SHA-512 Digest", "MIME & Crypto", "Compute SHA-512 hash of active text", ctx => ctx.ShowNotification($"SHA-512: {TextManipulation.ComputeHash(ctx.GetActiveText(), HashType.SHA512)}"));
        Add("crypto.crc32", "NppCrypt - CRC32 Checksum", "MIME & Crypto", "Compute CRC32 checksum of active text", ctx => ctx.ShowNotification($"CRC32: {ComputeCrc32(Encoding.UTF8.GetBytes(ctx.GetActiveText())):X8}"));

        // 93-100: Navigation, DevOps & Productivity
        Add("util.insertDate", "TakeNotes - Insert ISO Timestamp", "Workspace & DevOps", "Append current UTC ISO8601 timestamp", ctx => ctx.SetActiveText(ctx.GetActiveText() + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")));
        Add("util.header", "File Header Banner Generator", "Workspace & DevOps", "Insert PSD Technologies author header comment", ctx => ctx.SetActiveText($"// NotePad PSD Pro | Author: Prabhu Kannan (PSD Technologies)\n" + ctx.GetActiveText()));
        Add("util.pathForward", "PathSlasher - Backslash to '/'", "Workspace & DevOps", "Convert Windows paths to POSIX slashes", ctx => Transform(ctx, s => s.Replace('\\', '/')));
        Add("util.pathBack", "PathSlasher - Slash to '\\'", "Workspace & DevOps", "Convert POSIX paths to Windows backslashes", ctx => Transform(ctx, s => s.Replace('/', '\\')));
        Add("util.lineCount", "Document Word & Line Stats", "Workspace & DevOps", "Show lines, words, and character counts", ctx => ShowDocStats(ctx));
        Add("util.lorem", "Lorem Ipsum Generator", "Workspace & DevOps", "Append standard Lorem Ipsum paragraph", ctx => ctx.SetActiveText(ctx.GetActiveText() + "\nLorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua.\n"));
        Add("util.spacesTo2", "Indent Converter - 4 to 2 Spaces", "Workspace & DevOps", "Convert 4-space indentation to 2 spaces", ctx => TransformLines(ctx, l => Regex.Replace(l, "^(    )+", m => new string(' ', m.Value.Length / 2))));
        Add("util.spacesTo4", "Indent Converter - 2 to 4 Spaces", "Workspace & DevOps", "Convert 2-space indentation to 4 spaces", ctx => TransformLines(ctx, l => Regex.Replace(l, "^(  )+", m => new string(' ', m.Value.Length * 2))));

        return list;
    }

    private static void Transform(IPluginContext ctx, Func<string, string> fn)
    {
        try
        {
            ctx.SetActiveText(fn(ctx.GetActiveText()));
        }
        catch (Exception ex)
        {
            ctx.ShowNotification($"Plugin error: {ex.Message}");
        }
    }

    private static void TransformResult(IPluginContext ctx, FormatResult res)
    {
        if (res.Success)
        {
            ctx.SetActiveText(res.FormattedText);
            ctx.ShowNotification("Formatted successfully.");
        }
        else
        {
            ctx.ShowNotification($"Format error (Ln {res.ErrorLine}, Col {res.ErrorColumn}): {res.ErrorMessage}");
        }
    }

    private static void FormatWith(IPluginContext ctx, string langId) =>
        TransformResult(ctx, Formatter.PrettifyCode(ctx.GetActiveText(), langId, new PrettierOptions()));

    private static void TransformLines(IPluginContext ctx, Func<string, string> lineFn) =>
        Transform(ctx, s => string.Join(Environment.NewLine, SplitLines(s).Select(lineFn)));

    private static string[] SplitLines(string s) => s.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');

    private static void ValidateXml(IPluginContext ctx)
    {
        try
        {
            XDocument.Parse(ctx.GetActiveText());
            ctx.ShowNotification("XML is well-formed and valid.");
        }
        catch (Exception ex)
        {
            ctx.ShowNotification($"XML validation error: {ex.Message}");
        }
    }

    private static void ValidateJson(IPluginContext ctx)
    {
        var r = Formatter.ValidateJson(ctx.GetActiveText());
        ctx.ShowNotification(r.IsValid ? "JSON is valid." : $"JSON error at Ln {r.ErrorLine}, Col {r.ErrorColumn}: {r.ErrorMessage}");
    }

    private static void InsertMarkdownToc(IPluginContext ctx)
    {
        var toc = new StringBuilder("## Table of Contents\n\n");
        foreach (var line in SplitLines(ctx.GetActiveText()))
        {
            var m = Regex.Match(line, @"^(#{1,6})\s+(.+)$");
            if (m.Success)
            {
                int level = m.Groups[1].Value.Length;
                string title = m.Groups[2].Value.Trim();
                string slug = Regex.Replace(title.ToLowerInvariant(), @"[^a-z0-9\s-]", "").Replace(' ', '-');
                toc.AppendLine($"{new string(' ', (level - 1) * 2)}- [{title}](#{slug})");
            }
        }
        ctx.SetActiveText(toc + "\n" + ctx.GetActiveText());
    }

    private static string CsvToMarkdownTable(string csv)
    {
        var lines = SplitLines(csv).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count == 0) return csv;
        var sb = new StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            var cols = lines[i].Split(',').Select(c => c.Trim()).ToArray();
            sb.AppendLine("| " + string.Join(" | ", cols) + " |");
            if (i == 0)
            {
                sb.AppendLine("| " + string.Join(" | ", cols.Select(_ => "---")) + " |");
            }
        }
        return sb.ToString();
    }

    private static string CsvToJson(string csv)
    {
        var lines = SplitLines(csv).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count < 2) return "[]";
        var headers = lines[0].Split(',').Select(h => h.Trim()).ToArray();
        var rows = new List<Dictionary<string, string>>();
        for (int i = 1; i < lines.Count; i++)
        {
            var vals = lines[i].Split(',');
            var row = new Dictionary<string, string>();
            for (int c = 0; c < headers.Length; c++)
            {
                row[headers[c]] = c < vals.Length ? vals[c].Trim() : string.Empty;
            }
            rows.Add(row);
        }
        return JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string QueryStringToJson(string input)
    {
        string q = input.Trim().TrimStart('?');
        var dict = new Dictionary<string, string>();
        foreach (var pair in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            dict[Uri.UnescapeDataString(kv[0])] = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : string.Empty;
        }
        return JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true });
    }

    private static void AddLineNumbers(IPluginContext ctx)
    {
        var lines = SplitLines(ctx.GetActiveText());
        int width = lines.Length.ToString(CultureInfo.InvariantCulture).Length;
        ctx.SetActiveText(string.Join(Environment.NewLine, lines.Select((l, i) => $"{(i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width)}: {l}")));
    }

    private static string ToCamelCase(string input) =>
        Regex.Replace(input, @"[_-\s]+([a-zA-Z0-9])", m => m.Groups[1].Value.ToUpperInvariant());

    private static string ToSnakeCase(string input) =>
        Regex.Replace(input, @"([a-z0-9])([A-Z])", "$1_$2").Replace(' ', '_').Replace('-', '_').ToLowerInvariant();

    private static string MinifyBraceCode(string code)
    {
        string noComments = Regex.Replace(Regex.Replace(code, @"/\*[\s\S]*?\*/", string.Empty), @"//.*", string.Empty);
        return Regex.Replace(noComments, @"\s+", " ").Trim();
    }

    private static string AlignOnDelimiter(string text, string delim)
    {
        var lines = SplitLines(text);
        int maxCol = lines.Select(l => l.IndexOf(delim, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(-1).Max();
        if (maxCol < 0) return text;
        return string.Join(Environment.NewLine, lines.Select(l =>
        {
            int pos = l.IndexOf(delim, StringComparison.Ordinal);
            if (pos < 0) return l;
            return l[..pos].PadRight(maxCol) + l[pos..];
        }));
    }

    private static void CheckBrackets(IPluginContext ctx)
    {
        string text = ctx.GetActiveText();
        var stack = new Stack<char>();
        foreach (char c in text)
        {
            if (c is '(' or '{' or '[') stack.Push(c);
            else if (c is ')' or '}' or ']')
            {
                if (stack.Count == 0) { ctx.ShowNotification($"Unmatched closing '{c}'."); return; }
                char open = stack.Pop();
                if ((open == '(' && c != ')') || (open == '{' && c != '}') || (open == '[' && c != ']'))
                {
                    ctx.ShowNotification($"Mismatched '{open}' and '{c}'.");
                    return;
                }
            }
        }
        ctx.ShowNotification(stack.Count == 0 ? "All brackets (), {}, [] are balanced." : $"Unclosed '{stack.Peek()}' remaining ({stack.Count} unclosed).");
    }

    private static void ExtractMatches(IPluginContext ctx, string pattern, string title)
    {
        var matches = Regex.Matches(ctx.GetActiveText(), pattern).Select(m => m.Value).Distinct().ToList();
        ctx.ShowNotification($"{title}: {matches.Count} unique items found.");
        if (matches.Count > 0)
        {
            ctx.SetActiveText(string.Join(Environment.NewLine, matches));
        }
    }

    private static void SummarizePattern(IPluginContext ctx, string pattern, string title)
    {
        var top = Regex.Matches(ctx.GetActiveText(), pattern)
            .Select(m => m.Groups[1].Value)
            .GroupBy(w => w, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Take(10)
            .Select(g => $"{g.Key}({g.Count()})");
        ctx.ShowNotification($"{title}: {string.Join(", ", top)}");
    }

    private static void SumNumbers(IPluginContext ctx)
    {
        double sum = 0;
        int count = 0;
        foreach (Match m in Regex.Matches(ctx.GetActiveText(), @"-?\d+(?:\.\d+)?"))
        {
            if (double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            {
                sum += v;
                count++;
            }
        }
        ctx.ShowNotification($"Sum of {count} numbers = {sum.ToString(CultureInfo.InvariantCulture)}");
    }

    private static void ReportLineStats(IPluginContext ctx)
    {
        var lines = SplitLines(ctx.GetActiveText());
        int max = lines.Max(l => l.Length);
        double avg = lines.Average(l => l.Length);
        ctx.ShowNotification($"Lines: {lines.Length} | Max Length: {max} | Avg Length: {avg:F1}");
    }

    private static void ReportTrailingWhitespace(IPluginContext ctx)
    {
        var lines = SplitLines(ctx.GetActiveText());
        int count = lines.Count(l => l.Length > 0 && char.IsWhiteSpace(l[^1]));
        ctx.ShowNotification($"Lines with trailing whitespace: {count} of {lines.Length}");
    }

    private static string HexToAscii(string hex)
    {
        string clean = Regex.Replace(hex, @"\s+", string.Empty);
        byte[] bytes = Convert.FromHexString(clean);
        return Encoding.UTF8.GetString(bytes);
    }

    private static string Rot13(string input) => new(input.Select(c =>
    {
        if (c is >= 'a' and <= 'z') return (char)('a' + (c - 'a' + 13) % 26);
        if (c is >= 'A' and <= 'Z') return (char)('A' + (c - 'A' + 13) % 26);
        return c;
    }).ToArray());

    private static uint ComputeCrc32(byte[] data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    private static void ShowDocStats(IPluginContext ctx)
    {
        string t = ctx.GetActiveText();
        int lines = SplitLines(t).Length;
        int words = Regex.Matches(t, @"\S+").Count;
        ctx.ShowNotification($"Lines: {lines} | Words: {words} | Chars: {t.Length}");
    }
}
