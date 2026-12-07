using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.Core.Formatting;

/// <summary>
/// Provides JSON beautification, minification, validation, string escaping, and multi-language code formatting.
/// </summary>
public sealed class FormatterService : IFormatterService
{
    private sealed record BraceLanguageConfig(
        bool SupportsBacktickStrings = false,
        bool SupportsHashComments = false,
        bool SupportsQuoteConversion = false,
        bool PreservePreprocessorLines = false);

    private static readonly Dictionary<string, BraceLanguageConfig> BraceLanguages =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["csharp"] = new(PreservePreprocessorLines: true),
            ["cpp"] = new(PreservePreprocessorLines: true),
            ["c"] = new(PreservePreprocessorLines: true),
            ["java"] = new(),
            ["go"] = new(SupportsBacktickStrings: true),
            ["rust"] = new(),
            ["php"] = new(SupportsHashComments: true),
            ["javascript"] = new(SupportsBacktickStrings: true, SupportsQuoteConversion: true),
            ["typescript"] = new(SupportsBacktickStrings: true, SupportsQuoteConversion: true),
            ["jsx"] = new(SupportsBacktickStrings: true, SupportsQuoteConversion: true),
            ["tsx"] = new(SupportsBacktickStrings: true, SupportsQuoteConversion: true),
            ["css"] = new(),
            ["scss"] = new(),
            ["less"] = new()
        };

    private static readonly HashSet<string> SupportedLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "json", "jsonc",
        "xml", "xaml", "svg", "html",
        "css", "scss", "less",
        "javascript", "typescript", "jsx", "tsx",
        "csharp", "cpp", "c", "java", "php", "go", "rust",
        "sql", "yaml", "markdown", "python"
    };

    private static readonly HashSet<string> HtmlVoidElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input",
        "link", "meta", "param", "source", "track", "wbr"
    };

    private static readonly HashSet<string> HtmlRawElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "pre", "textarea"
    };

    private static readonly HashSet<string> SqlKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "DISTINCT", "FROM", "WHERE", "AND", "OR", "NOT", "IN", "IS", "NULL",
        "AS", "ON", "JOIN", "INNER", "LEFT", "RIGHT", "FULL", "OUTER", "CROSS",
        "GROUP", "BY", "HAVING", "ORDER", "ASC", "DESC", "LIMIT", "OFFSET",
        "UNION", "ALL", "INSERT", "INTO", "VALUES", "UPDATE", "SET", "DELETE",
        "CREATE", "TABLE", "ALTER", "DROP", "INDEX", "VIEW", "CASE", "WHEN",
        "THEN", "ELSE", "END", "EXISTS", "BETWEEN", "LIKE", "COUNT", "SUM",
        "AVG", "MIN", "MAX", "TOP", "WITH"
    };

    private static readonly string[] SqlBreakClauses =
    {
        "UNION ALL", "GROUP BY", "ORDER BY", "INNER JOIN", "LEFT JOIN",
        "RIGHT JOIN", "FULL JOIN", "CROSS JOIN", "INSERT INTO", "DELETE FROM",
        "SELECT", "FROM", "WHERE", "JOIN", "HAVING", "UNION", "VALUES",
        "UPDATE", "SET", "LIMIT", "OFFSET"
    };

    /// <inheritdoc />
    public FormatResult BeautifyJson(string json, JsonFormatOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(json))
            return new FormatResult(false, json ?? string.Empty, 1, 1, "Input JSON is empty.");

        string prepared = options.StripComments ? StripJsonComments(json) : json;

        try
        {
            using var doc = JsonDocument.Parse(prepared, new JsonDocumentOptions
            {
                AllowTrailingCommas = options.StripComments
            });

            string indentUnit = BuildIndentUnit(options.IndentSize, options.UseTabs);
            var sb = new StringBuilder(prepared.Length);
            WriteFormattedJson(doc.RootElement, sb, 0, indentUnit, options.SortKeys);
            return new FormatResult(true, sb.ToString());
        }
        catch (JsonException ex)
        {
            return ToJsonErrorResult(json, ex);
        }
    }

    /// <inheritdoc />
    public FormatResult MinifyJson(string json, bool stripComments = true)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new FormatResult(false, json ?? string.Empty, 1, 1, "Input JSON is empty.");

        string prepared = stripComments ? StripJsonComments(json) : json;

        try
        {
            using var doc = JsonDocument.Parse(prepared, new JsonDocumentOptions
            {
                AllowTrailingCommas = stripComments
            });

            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
            {
                doc.RootElement.WriteTo(writer);
            }

            return new FormatResult(true, Encoding.UTF8.GetString(stream.ToArray()));
        }
        catch (JsonException ex)
        {
            return ToJsonErrorResult(json, ex);
        }
    }

    /// <inheritdoc />
    public JsonValidationResult ValidateJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new JsonValidationResult(false, 1, 1, "Input JSON is empty.");

        try
        {
            using var doc = JsonDocument.Parse(json);
            return new JsonValidationResult(true);
        }
        catch (JsonException ex)
        {
            return new JsonValidationResult(
                false,
                (int)(ex.LineNumber ?? 0) + 1,
                (int)(ex.BytePositionInLine ?? 0) + 1,
                ex.Message);
        }
    }

    /// <inheritdoc />
    public string EscapeJsonString(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        return JsonEncodedText.Encode(input).ToString();
    }

    /// <inheritdoc />
    public string UnescapeJsonString(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var sb = new StringBuilder(input.Length);
        for (int i = 0; i < input.Length; i++)
        {
            if (input[i] != '\\' || i + 1 >= input.Length)
            {
                sb.Append(input[i]);
                continue;
            }

            char next = input[i + 1];
            switch (next)
            {
                case '"':
                    sb.Append('"');
                    i++;
                    break;
                case '\\':
                    sb.Append('\\');
                    i++;
                    break;
                case '/':
                    sb.Append('/');
                    i++;
                    break;
                case 'b':
                    sb.Append('\b');
                    i++;
                    break;
                case 'f':
                    sb.Append('\f');
                    i++;
                    break;
                case 'n':
                    sb.Append('\n');
                    i++;
                    break;
                case 'r':
                    sb.Append('\r');
                    i++;
                    break;
                case 't':
                    sb.Append('\t');
                    i++;
                    break;
                case 'u' when i + 5 < input.Length
                    && ushort.TryParse(input.AsSpan(i + 2, 4), System.Globalization.NumberStyles.HexNumber, null, out ushort codeUnit):
                    sb.Append((char)codeUnit);
                    i += 5;
                    break;
                default:
                    sb.Append('\\').Append(next);
                    i++;
                    break;
            }
        }

        return sb.ToString();
    }

    /// <inheritdoc />
    public bool IsLanguageSupported(string languageId)
    {
        return !string.IsNullOrWhiteSpace(languageId) && SupportedLanguages.Contains(languageId.Trim());
    }

    /// <inheritdoc />
    public FormatResult PrettifyCode(string code, string languageId, PrettierOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (code is null)
            return new FormatResult(false, string.Empty, 1, 1, "Input code is null.");

        if (!IsLanguageSupported(languageId))
            return new FormatResult(false, code, 0, 0, $"Unsupported language '{languageId}'.");

        string lang = languageId.Trim().ToLowerInvariant();
        string indentUnit = BuildIndentUnit(options.IndentSize, options.UseTabs);

        return lang switch
        {
            "json" => BeautifyJson(code, new JsonFormatOptions(options.IndentSize, options.UseTabs, false, false)),
            "jsonc" => BeautifyJson(code, new JsonFormatOptions(options.IndentSize, options.UseTabs, false, true)),
            "xml" or "xaml" or "svg" => FormatXml(code, indentUnit),
            "html" => FormatHtml(code, indentUnit),
            "sql" => new FormatResult(true, FormatSql(code, indentUnit)),
            "yaml" => new FormatResult(true, NormalizeYaml(code, options.IndentSize)),
            "markdown" => new FormatResult(true, NormalizeMarkdown(code)),
            "python" => new FormatResult(true, NormalizePython(code, indentUnit)),
            _ when BraceLanguages.TryGetValue(lang, out var cfg) =>
                new FormatResult(true, FormatBraceLanguage(code, cfg, indentUnit, options.SingleQuote)),
            _ => new FormatResult(false, code, 0, 0, $"Unsupported language '{languageId}'.")
        };
    }

    private static string BuildIndentUnit(int indentSize, bool useTabs)
    {
        return useTabs ? "\t" : new string(' ', Math.Max(1, indentSize));
    }

    private static FormatResult ToJsonErrorResult(string originalJson, JsonException ex)
    {
        return new FormatResult(
            false,
            originalJson,
            (int)(ex.LineNumber ?? 0) + 1,
            (int)(ex.BytePositionInLine ?? 0) + 1,
            ex.Message);
    }

    private static string StripJsonComments(string json)
    {
        var sb = new StringBuilder(json.Length);
        bool inString = false;
        bool inLineComment = false;
        bool inBlockComment = false;

        for (int i = 0; i < json.Length; i++)
        {
            char c = json[i];
            char next = i + 1 < json.Length ? json[i + 1] : '\0';

            if (inLineComment)
            {
                if (c == '\r' || c == '\n')
                {
                    inLineComment = false;
                    sb.Append(c);
                }
                continue;
            }

            if (inBlockComment)
            {
                if (c == '*' && next == '/')
                {
                    inBlockComment = false;
                    i++;
                }
                else if (c == '\r' || c == '\n')
                {
                    sb.Append(c);
                }
                continue;
            }

            if (inString)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < json.Length)
                {
                    sb.Append(json[++i]);
                }
                else if (c == '"')
                {
                    inString = false;
                }
                continue;
            }

            if (c == '"')
            {
                inString = true;
                sb.Append(c);
            }
            else if (c == '/' && next == '/')
            {
                inLineComment = true;
                i++;
            }
            else if (c == '/' && next == '*')
            {
                inBlockComment = true;
                i++;
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    private static void WriteFormattedJson(
        JsonElement element,
        StringBuilder sb,
        int depth,
        string indentUnit,
        bool sortKeys)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var props = element.EnumerateObject().ToList();
                if (props.Count == 0)
                {
                    sb.Append("{}");
                    return;
                }

                if (sortKeys)
                    props.Sort((a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));

                sb.Append("{\n");
                for (int i = 0; i < props.Count; i++)
                {
                    AppendIndent(sb, depth + 1, indentUnit);
                    sb.Append('"').Append(JsonEncodedText.Encode(props[i].Name)).Append("\": ");
                    WriteFormattedJson(props[i].Value, sb, depth + 1, indentUnit, sortKeys);
                    if (i < props.Count - 1)
                        sb.Append(',');
                    sb.Append('\n');
                }
                AppendIndent(sb, depth, indentUnit);
                sb.Append('}');
                break;

            case JsonValueKind.Array:
                var items = element.EnumerateArray().ToList();
                if (items.Count == 0)
                {
                    sb.Append("[]");
                    return;
                }

                sb.Append("[\n");
                for (int i = 0; i < items.Count; i++)
                {
                    AppendIndent(sb, depth + 1, indentUnit);
                    WriteFormattedJson(items[i], sb, depth + 1, indentUnit, sortKeys);
                    if (i < items.Count - 1)
                        sb.Append(',');
                    sb.Append('\n');
                }
                AppendIndent(sb, depth, indentUnit);
                sb.Append(']');
                break;

            case JsonValueKind.String:
                sb.Append('"').Append(JsonEncodedText.Encode(element.GetString() ?? string.Empty)).Append('"');
                break;

            case JsonValueKind.Number:
                sb.Append(element.GetRawText());
                break;

            case JsonValueKind.True:
                sb.Append("true");
                break;

            case JsonValueKind.False:
                sb.Append("false");
                break;

            case JsonValueKind.Null:
                sb.Append("null");
                break;
        }
    }

    private static void AppendIndent(StringBuilder sb, int depth, string indentUnit)
    {
        for (int i = 0; i < depth; i++)
            sb.Append(indentUnit);
    }

    private static FormatResult FormatXml(string code, string indentUnit)
    {
        try
        {
            bool hasDeclaration = code.TrimStart().StartsWith("<?xml", StringComparison.OrdinalIgnoreCase);
            var doc = XDocument.Parse(code, LoadOptions.PreserveWhitespace);

            var settings = new XmlWriterSettings
            {
                Indent = true,
                IndentChars = indentUnit,
                NewLineChars = "\n",
                OmitXmlDeclaration = !hasDeclaration
            };

            var sb = new StringBuilder();
            using (var writer = XmlWriter.Create(sb, settings))
            {
                doc.Save(writer);
            }

            return new FormatResult(true, sb.ToString());
        }
        catch (XmlException ex)
        {
            return new FormatResult(false, code, ex.LineNumber, ex.LinePosition, ex.Message);
        }
    }

    private static FormatResult FormatHtml(string code, string indentUnit)
    {
        var tokens = Regex.Matches(code, @"<!--[\s\S]*?-->|<!DOCTYPE[^>]*>|<[^>]+>|[^<]+", RegexOptions.IgnoreCase);
        var sb = new StringBuilder(code.Length);
        int depth = 0;
        string? rawTag = null;

        foreach (Match token in tokens)
        {
            string value = token.Value;
            if (rawTag is not null)
            {
                if (IsClosingTag(value, rawTag))
                {
                    depth = Math.Max(0, depth - 1);
                    rawTag = null;
                    AppendHtmlLine(sb, depth, indentUnit, value.Trim());
                }
                else
                {
                    sb.Append(value.Replace("\r\n", "\n"));
                }
                continue;
            }

            string trimmed = value.Trim();
            if (trimmed.Length == 0)
                continue;

            if (trimmed.StartsWith("<!--", StringComparison.Ordinal) ||
                trimmed.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase))
            {
                AppendHtmlLine(sb, depth, indentUnit, trimmed);
                continue;
            }

            if (trimmed.StartsWith("</", StringComparison.Ordinal))
            {
                depth = Math.Max(0, depth - 1);
                AppendHtmlLine(sb, depth, indentUnit, trimmed);
                continue;
            }

            if (trimmed.StartsWith('<'))
            {
                string tagName = ExtractTagName(trimmed);
                bool selfClosing = trimmed.EndsWith("/>", StringComparison.Ordinal) || HtmlVoidElements.Contains(tagName);
                AppendHtmlLine(sb, depth, indentUnit, trimmed);

                if (!selfClosing)
                {
                    depth++;
                    if (HtmlRawElements.Contains(tagName))
                        rawTag = tagName;
                }
                continue;
            }

            AppendHtmlLine(sb, depth, indentUnit, trimmed);
        }

        return new FormatResult(true, sb.ToString().TrimEnd('\n'));
    }

    private static void AppendHtmlLine(StringBuilder sb, int depth, string indentUnit, string content)
    {
        if (sb.Length > 0 && sb[^1] != '\n')
            sb.Append('\n');
        AppendIndent(sb, depth, indentUnit);
        sb.Append(content).Append('\n');
    }

    private static string ExtractTagName(string tag)
    {
        int start = tag.StartsWith("</", StringComparison.Ordinal) ? 2 : 1;
        int end = start;
        while (end < tag.Length && !char.IsWhiteSpace(tag[end]) && tag[end] != '>' && tag[end] != '/')
            end++;
        return tag[start..end];
    }

    private static bool IsClosingTag(string token, string tagName)
    {
        string trimmed = token.Trim();
        return trimmed.StartsWith("</", StringComparison.Ordinal) &&
               string.Equals(ExtractTagName(trimmed), tagName, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatBraceLanguage(
        string code,
        BraceLanguageConfig config,
        string indentUnit,
        bool singleQuote)
    {
        string normalized = code.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');
        var output = new List<string>(lines.Length);

        int braceDepth = 0;
        bool inBlockComment = false;
        int consecutiveBlankLines = 0;

        foreach (string rawLine in lines)
        {
            string trimmed = rawLine.Trim();
            if (trimmed.Length == 0)
            {
                if (output.Count > 0 && consecutiveBlankLines < 1)
                {
                    output.Add(string.Empty);
                    consecutiveBlankLines++;
                }
                continue;
            }

            consecutiveBlankLines = 0;

            if (config.PreservePreprocessorLines && !inBlockComment && trimmed.StartsWith('#'))
            {
                output.Add(trimmed);
                continue;
            }

            bool startsWithClosingBrace = !inBlockComment && trimmed.StartsWith('}');
            int lineIndent = startsWithClosingBrace ? Math.Max(0, braceDepth - 1) : braceDepth;

            string processedLine = config.SupportsQuoteConversion && singleQuote && !inBlockComment
                ? ConvertDoubleQuotesToSingle(trimmed)
                : trimmed;

            var lineBuilder = new StringBuilder(lineIndent * indentUnit.Length + processedLine.Length);
            AppendIndent(lineBuilder, lineIndent, indentUnit);
            lineBuilder.Append(processedLine);
            output.Add(lineBuilder.ToString());

            braceDepth = UpdateBraceDepth(trimmed, braceDepth, config, ref inBlockComment);
        }

        while (output.Count > 0 && output[^1].Length == 0)
            output.RemoveAt(output.Count - 1);

        return string.Join('\n', output);
    }

    private static int UpdateBraceDepth(
        string line,
        int braceDepth,
        BraceLanguageConfig config,
        ref bool inBlockComment)
    {
        bool inDoubleQuote = false;
        bool inSingleQuote = false;
        bool inBacktick = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            char next = i + 1 < line.Length ? line[i + 1] : '\0';

            if (inBlockComment)
            {
                if (c == '*' && next == '/')
                {
                    inBlockComment = false;
                    i++;
                }
                continue;
            }

            if (inDoubleQuote)
            {
                if (c == '\\') i++;
                else if (c == '"') inDoubleQuote = false;
                continue;
            }

            if (inSingleQuote)
            {
                if (c == '\\') i++;
                else if (c == '\'') inSingleQuote = false;
                continue;
            }

            if (inBacktick)
            {
                if (c == '\\') i++;
                else if (c == '`') inBacktick = false;
                continue;
            }

            if (c == '/' && next == '/')
                break;

            if (config.SupportsHashComments && c == '#')
                break;

            if (c == '/' && next == '*')
            {
                inBlockComment = true;
                i++;
                continue;
            }

            if (c == '"') inDoubleQuote = true;
            else if (c == '\'') inSingleQuote = true;
            else if (config.SupportsBacktickStrings && c == '`') inBacktick = true;
            else if (c == '{') braceDepth++;
            else if (c == '}') braceDepth = Math.Max(0, braceDepth - 1);
        }

        return braceDepth;
    }

    private static string ConvertDoubleQuotesToSingle(string line)
    {
        var sb = new StringBuilder(line.Length);
        bool inSingle = false;
        bool inBacktick = false;
        bool inLineComment = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            char next = i + 1 < line.Length ? line[i + 1] : '\0';

            if (inLineComment)
            {
                sb.Append(c);
                continue;
            }

            if (inSingle)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < line.Length) sb.Append(line[++i]);
                else if (c == '\'') inSingle = false;
                continue;
            }

            if (inBacktick)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < line.Length) sb.Append(line[++i]);
                else if (c == '`') inBacktick = false;
                continue;
            }

            if (c == '/' && next == '/')
            {
                inLineComment = true;
                sb.Append(c);
                continue;
            }

            if (c == '\'')
            {
                inSingle = true;
                sb.Append(c);
                continue;
            }

            if (c == '`')
            {
                inBacktick = true;
                sb.Append(c);
                continue;
            }

            if (c == '"')
            {
                int closeIndex = FindClosingDoubleQuote(line, i + 1, out bool containsUnescapedSingleQuote);
                if (closeIndex > i && !containsUnescapedSingleQuote)
                {
                    string inner = line[(i + 1)..closeIndex].Replace("\\\"", "\"");
                    sb.Append('\'').Append(inner).Append('\'');
                    i = closeIndex;
                    continue;
                }
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static int FindClosingDoubleQuote(string line, int startIndex, out bool containsSingleQuote)
    {
        containsSingleQuote = false;
        for (int i = startIndex; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '\\')
            {
                i++;
                continue;
            }
            if (c == '\'')
                containsSingleQuote = true;
            if (c == '"')
                return i;
        }
        return -1;
    }

    private static string FormatSql(string code, string indentUnit)
    {
        string upperCased = UppercaseSqlKeywords(code);
        string normalized = Regex.Replace(upperCased.Replace("\r\n", "\n"), @"[ \t]+", " ").Trim();

        foreach (string clause in SqlBreakClauses)
        {
            string pattern = $@"(?<!^)\b{Regex.Escape(clause)}\b";
            normalized = Regex.Replace(normalized, pattern, m => "\n" + m.Value);
        }

        normalized = Regex.Replace(normalized, @"\s*\n\s*", "\n");
        var lines = normalized.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder(normalized.Length);

        foreach (string line in lines)
        {
            string trimmed = line.Trim();
            bool indentSubClause = trimmed.StartsWith("AND ", StringComparison.Ordinal) ||
                                   trimmed.StartsWith("OR ", StringComparison.Ordinal) ||
                                   trimmed.StartsWith("ON ", StringComparison.Ordinal);

            if (indentSubClause)
                sb.Append(indentUnit);

            sb.Append(trimmed).Append('\n');
        }

        return sb.ToString().TrimEnd('\n');
    }

    private static string UppercaseSqlKeywords(string sql)
    {
        var sb = new StringBuilder(sql.Length);
        bool inSingleQuote = false;
        bool inDoubleQuote = false;
        bool inLineComment = false;
        bool inBlockComment = false;

        for (int i = 0; i < sql.Length; i++)
        {
            char c = sql[i];
            char next = i + 1 < sql.Length ? sql[i + 1] : '\0';

            if (inLineComment)
            {
                sb.Append(c);
                if (c == '\n') inLineComment = false;
                continue;
            }

            if (inBlockComment)
            {
                sb.Append(c);
                if (c == '*' && next == '/')
                {
                    sb.Append(sql[++i]);
                    inBlockComment = false;
                }
                continue;
            }

            if (inSingleQuote)
            {
                sb.Append(c);
                if (c == '\'' && next == '\'') sb.Append(sql[++i]);
                else if (c == '\'') inSingleQuote = false;
                continue;
            }

            if (inDoubleQuote)
            {
                sb.Append(c);
                if (c == '"') inDoubleQuote = false;
                continue;
            }

            if (c == '-' && next == '-')
            {
                inLineComment = true;
                sb.Append(c);
                continue;
            }

            if (c == '/' && next == '*')
            {
                inBlockComment = true;
                sb.Append(c);
                continue;
            }

            if (c == '\'')
            {
                inSingleQuote = true;
                sb.Append(c);
                continue;
            }

            if (c == '"')
            {
                inDoubleQuote = true;
                sb.Append(c);
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i + 1 < sql.Length && (char.IsLetterOrDigit(sql[i + 1]) || sql[i + 1] == '_'))
                    i++;

                string word = sql[start..(i + 1)];
                sb.Append(SqlKeywords.Contains(word) ? word.ToUpperInvariant() : word);
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static string NormalizeYaml(string code, int indentSize)
    {
        string spaceIndent = new(' ', Math.Max(1, indentSize));
        return NormalizeLineSequence(code, maxConsecutiveBlankLines: 1, line =>
        {
            string converted = ConvertLeadingTabs(line, spaceIndent);
            return Regex.Replace(converted, @"^(\s*)-(\S)", "$1- $2");
        });
    }

    private static string NormalizeMarkdown(string code)
    {
        bool inFencedBlock = false;
        return NormalizeLineSequence(code, maxConsecutiveBlankLines: 1, line =>
        {
            string trimmedStart = line.TrimStart();
            if (trimmedStart.StartsWith("```", StringComparison.Ordinal))
            {
                inFencedBlock = !inFencedBlock;
                return line;
            }

            if (inFencedBlock)
                return line;

            string updated = Regex.Replace(line, @"^(#{1,6})([^\s#])", "$1 $2");
            updated = Regex.Replace(updated, @"^(\s*[-*+])(\S)", "$1 $2");
            return updated;
        });
    }

    private static string NormalizePython(string code, string indentUnit)
    {
        return NormalizeLineSequence(code, maxConsecutiveBlankLines: 2,
            line => ConvertLeadingTabs(line, indentUnit));
    }

    private static string ConvertLeadingTabs(string line, string indentUnit)
    {
        int leadingTabs = 0;
        while (leadingTabs < line.Length && line[leadingTabs] == '\t')
            leadingTabs++;

        return leadingTabs > 0
            ? string.Concat(Enumerable.Repeat(indentUnit, leadingTabs)) + line[leadingTabs..]
            : line;
    }

    private static string NormalizeLineSequence(
        string code,
        int maxConsecutiveBlankLines,
        Func<string, string> transformLine)
    {
        string normalized = code.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');
        var output = new List<string>(lines.Length);
        int blankCount = 0;

        foreach (string rawLine in lines)
        {
            string trimmedEnd = rawLine.TrimEnd();
            if (trimmedEnd.Length == 0)
            {
                if (output.Count > 0 && blankCount < maxConsecutiveBlankLines)
                {
                    output.Add(string.Empty);
                    blankCount++;
                }
                continue;
            }

            blankCount = 0;
            output.Add(transformLine(trimmedEnd));
        }

        while (output.Count > 0 && output[^1].Length == 0)
            output.RemoveAt(output.Count - 1);

        return string.Join('\n', output);
    }
}
