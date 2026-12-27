using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;

namespace NotePadPSD.Features;

public sealed record DocumentAnalyticsResult(
    long Lines,
    long NonEmptyLines,
    long Words,
    long UniqueWords,
    long Characters,
    long Bytes,
    int LongestLineLength,
    double AverageLineLength,
    double ReadingTimeMinutes,
    double ShannonEntropyBits,
    IReadOnlyList<(string Word, int Count)> TopWords);

/// <summary>
/// Provides single-pass document analytics, JSON/XML/YAML conversion, and XPath evaluation.
/// </summary>
public sealed class DataConverterAndAnalyticsService
{
    private const double WordsPerMinute = 200.0;
    private const int MaxTopWords = 10;

    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true
    };

    public DocumentAnalyticsResult AnalyzeDocument(string text)
    {
        text ??= string.Empty;
        if (text.Length == 0)
        {
            return new DocumentAnalyticsResult(
                Lines: 0,
                NonEmptyLines: 0,
                Words: 0,
                UniqueWords: 0,
                Characters: 0,
                Bytes: 0,
                LongestLineLength: 0,
                AverageLineLength: 0.0,
                ReadingTimeMinutes: 0.0,
                ShannonEntropyBits: 0.0,
                TopWords: Array.Empty<(string Word, int Count)>());
        }

        long lines = 0;
        long nonEmptyLines = 0;
        long words = 0;
        long totalLineLength = 0;
        int longestLineLength = 0;

        int currentLineLength = 0;
        bool currentLineHasNonWhitespace = false;
        int wordStart = -1;

        var wordCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var asciiCharCounts = new int[128];
        Dictionary<char, int>? nonAsciiCharCounts = null;

        int len = text.Length;
        for (int i = 0; i < len; i++)
        {
            char c = text[i];

            if (c < 128)
            {
                asciiCharCounts[c]++;
            }
            else
            {
                nonAsciiCharCounts ??= new Dictionary<char, int>();
                nonAsciiCharCounts[c] = nonAsciiCharCounts.GetValueOrDefault(c) + 1;
            }

            if (char.IsLetterOrDigit(c))
            {
                if (wordStart < 0)
                {
                    wordStart = i;
                }
            }
            else if (wordStart >= 0)
            {
                string word = text.Substring(wordStart, i - wordStart);
                words++;
                wordCounts[word] = wordCounts.GetValueOrDefault(word) + 1;
                wordStart = -1;
            }

            if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < len && text[i + 1] == '\n')
                {
                    i++;
                    // Account for the skipped '\n' in character frequency for exact entropy.
                    asciiCharCounts['\n']++;
                }

                lines++;
                if (currentLineHasNonWhitespace)
                {
                    nonEmptyLines++;
                }

                if (currentLineLength > longestLineLength)
                {
                    longestLineLength = currentLineLength;
                }

                totalLineLength += currentLineLength;
                currentLineLength = 0;
                currentLineHasNonWhitespace = false;
            }
            else
            {
                currentLineLength++;
                if (!char.IsWhiteSpace(c))
                {
                    currentLineHasNonWhitespace = true;
                }
            }
        }

        if (wordStart >= 0)
        {
            string word = text.Substring(wordStart, len - wordStart);
            words++;
            wordCounts[word] = wordCounts.GetValueOrDefault(word) + 1;
        }

        lines++;
        if (currentLineHasNonWhitespace)
        {
            nonEmptyLines++;
        }

        if (currentLineLength > longestLineLength)
        {
            longestLineLength = currentLineLength;
        }

        totalLineLength += currentLineLength;

        long bytes = Encoding.UTF8.GetByteCount(text);
        double averageLineLength = lines > 0 ? (double)totalLineLength / lines : 0.0;
        double readingTimeMinutes = words / WordsPerMinute;
        double entropy = ComputeShannonEntropy(len, asciiCharCounts, nonAsciiCharCounts);

        var topWords = wordCounts
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(MaxTopWords)
            .Select(kv => (kv.Key, kv.Value))
            .ToList();

        return new DocumentAnalyticsResult(
            Lines: lines,
            NonEmptyLines: nonEmptyLines,
            Words: words,
            UniqueWords: wordCounts.Count,
            Characters: len,
            Bytes: bytes,
            LongestLineLength: longestLineLength,
            AverageLineLength: averageLineLength,
            ReadingTimeMinutes: readingTimeMinutes,
            ShannonEntropyBits: entropy,
            TopWords: topWords);
    }

    private static double ComputeShannonEntropy(
        int totalChars,
        int[] asciiCounts,
        Dictionary<char, int>? nonAsciiCounts)
    {
        if (totalChars <= 0)
        {
            return 0.0;
        }

        double entropy = 0.0;
        double total = totalChars;

        for (int i = 0; i < asciiCounts.Length; i++)
        {
            int count = asciiCounts[i];
            if (count > 0)
            {
                double p = count / total;
                entropy -= p * Math.Log2(p);
            }
        }

        if (nonAsciiCounts is not null)
        {
            foreach (int count in nonAsciiCounts.Values)
            {
                if (count > 0)
                {
                    double p = count / total;
                    entropy -= p * Math.Log2(p);
                }
            }
        }

        return entropy;
    }

    public string JsonToXml(string json, string rootName = "Root")
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new ArgumentException("JSON input cannot be empty.", nameof(json));
        }

        string safeRootName = SanitizeXmlName(string.IsNullOrWhiteSpace(rootName) ? "Root" : rootName);
        using JsonDocument doc = JsonDocument.Parse(json);
        XElement root = ConvertJsonElementToXElement(doc.RootElement, safeRootName);
        return root.ToString(SaveOptions.None);
    }

    private static XElement ConvertJsonElementToXElement(JsonElement element, string elementName)
    {
        var xElement = new XElement(SanitizeXmlName(elementName));

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty prop in element.EnumerateObject())
                {
                    xElement.Add(ConvertJsonElementToXElement(prop.Value, prop.Name));
                }
                break;

            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                {
                    xElement.Add(ConvertJsonElementToXElement(item, "Item"));
                }
                break;

            case JsonValueKind.String:
                xElement.Value = element.GetString() ?? string.Empty;
                break;

            case JsonValueKind.Number:
                xElement.Value = element.GetRawText();
                break;

            case JsonValueKind.True:
                xElement.Value = "true";
                break;

            case JsonValueKind.False:
                xElement.Value = "false";
                break;

            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                break;
        }

        return xElement;
    }

    private static string SanitizeXmlName(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return "Item";
        }

        return XmlConvert.EncodeLocalName(trimmed);
    }

    public string XmlToJson(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            throw new ArgumentException("XML input cannot be empty.", nameof(xml));
        }

        XDocument doc = XDocument.Parse(xml);
        if (doc.Root is null)
        {
            throw new InvalidOperationException("XML document has no root element.");
        }

        var rootObj = new JsonObject
        {
            [doc.Root.Name.LocalName] = ConvertXElementToJsonNode(doc.Root)
        };

        return rootObj.ToJsonString(PrettyJsonOptions);
    }

    private static JsonNode? ConvertXElementToJsonNode(XElement element)
    {
        bool hasAttributes = element.HasAttributes;
        bool hasChildElements = element.HasElements;

        if (!hasAttributes && !hasChildElements)
        {
            return string.IsNullOrEmpty(element.Value) ? null : JsonValue.Create(element.Value);
        }

        var obj = new JsonObject();

        foreach (XAttribute attr in element.Attributes())
        {
            obj["@" + attr.Name.LocalName] = JsonValue.Create(attr.Value);
        }

        if (hasChildElements)
        {
            foreach (IGrouping<string, XElement> group in element.Elements().GroupBy(e => e.Name.LocalName))
            {
                List<XElement> items = group.ToList();
                if (items.Count == 1)
                {
                    obj[group.Key] = ConvertXElementToJsonNode(items[0]);
                }
                else
                {
                    var array = new JsonArray();
                    foreach (XElement child in items)
                    {
                        array.Add(ConvertXElementToJsonNode(child));
                    }
                    obj[group.Key] = array;
                }
            }
        }
        else if (!string.IsNullOrEmpty(element.Value))
        {
            obj["#text"] = JsonValue.Create(element.Value);
        }

        return obj;
    }

    public string JsonToYaml(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new ArgumentException("JSON input cannot be empty.", nameof(json));
        }

        using JsonDocument doc = JsonDocument.Parse(json);
        var sb = new StringBuilder();
        WriteYamlElement(doc.RootElement, sb, indent: 0, isArrayItem: false);
        return sb.ToString().TrimEnd('\r', '\n');
    }

    private static void WriteYamlElement(JsonElement element, StringBuilder sb, int indent, bool isArrayItem)
    {
        string indentStr = new string(' ', indent * 2);

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
            {
                using JsonElement.ObjectEnumerator enumerator = element.EnumerateObject();
                if (!enumerator.MoveNext())
                {
                    sb.AppendLine(isArrayItem ? "{}" : $"{indentStr}{{}}");
                    return;
                }

                bool first = true;
                foreach (JsonProperty prop in element.EnumerateObject())
                {
                    string prefix = (isArrayItem && first) ? string.Empty : indentStr;
                    first = false;

                    string formattedKey = FormatYamlKey(prop.Name);
                    if (IsComplexYamlValue(prop.Value))
                    {
                        sb.AppendLine($"{prefix}{formattedKey}:");
                        WriteYamlElement(prop.Value, sb, indent + 1, isArrayItem: false);
                    }
                    else
                    {
                        sb.Append($"{prefix}{formattedKey}: ");
                        WriteYamlScalar(prop.Value, sb);
                        sb.AppendLine();
                    }
                }
                break;
            }

            case JsonValueKind.Array:
            {
                using JsonElement.ArrayEnumerator enumerator = element.EnumerateArray();
                if (!enumerator.MoveNext())
                {
                    sb.AppendLine(isArrayItem ? "[]" : $"{indentStr}[]");
                    return;
                }

                bool first = true;
                foreach (JsonElement item in element.EnumerateArray())
                {
                    string prefix = (isArrayItem && first) ? string.Empty : indentStr;
                    first = false;

                    if (item.ValueKind == JsonValueKind.Object)
                    {
                        using var objEnum = item.EnumerateObject();
                        if (!objEnum.MoveNext())
                        {
                            sb.AppendLine($"{prefix}- {{}}");
                        }
                        else
                        {
                            sb.Append($"{prefix}- ");
                            WriteYamlElement(item, sb, indent + 1, isArrayItem: true);
                        }
                    }
                    else if (item.ValueKind == JsonValueKind.Array)
                    {
                        using var arrEnum = item.EnumerateArray();
                        if (!arrEnum.MoveNext())
                        {
                            sb.AppendLine($"{prefix}- []");
                        }
                        else
                        {
                            sb.Append($"{prefix}- ");
                            WriteYamlElement(item, sb, indent + 1, isArrayItem: true);
                        }
                    }
                    else
                    {
                        sb.Append($"{prefix}- ");
                        WriteYamlScalar(item, sb);
                        sb.AppendLine();
                    }
                }
                break;
            }

            default:
                if (!isArrayItem)
                {
                    sb.Append(indentStr);
                }
                WriteYamlScalar(element, sb);
                sb.AppendLine();
                break;
        }
    }

    private static bool IsComplexYamlValue(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            using var e = element.EnumerateObject();
            return e.MoveNext();
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            using var e = element.EnumerateArray();
            return e.MoveNext();
        }

        return false;
    }

    private static void WriteYamlScalar(JsonElement element, StringBuilder sb)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                sb.Append(FormatYamlString(element.GetString() ?? string.Empty));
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
            case JsonValueKind.Undefined:
                sb.Append("null");
                break;
        }
    }

    private static string FormatYamlKey(string key)
    {
        return NeedsYamlQuoting(key, isKey: true) ? QuoteYamlString(key) : key;
    }

    private static string FormatYamlString(string value)
    {
        return NeedsYamlQuoting(value, isKey: false) ? QuoteYamlString(value) : value;
    }

    private static bool NeedsYamlQuoting(string s, bool isKey)
    {
        if (s.Length == 0)
        {
            return true;
        }

        if (char.IsWhiteSpace(s[0]) || char.IsWhiteSpace(s[^1]))
        {
            return true;
        }

        if (!isKey && (s.Equals("null", StringComparison.OrdinalIgnoreCase)
            || s.Equals("~", StringComparison.Ordinal)
            || s.Equals("true", StringComparison.OrdinalIgnoreCase)
            || s.Equals("false", StringComparison.OrdinalIgnoreCase)
            || double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
        {
            return true;
        }

        char first = s[0];
        if (first is '-' or '?' or ':' or '[' or ']' or '{' or '}' or '#' or '&' or '*' or '!' or '|' or '>' or '\'' or '"' or '%' or '@' or '`')
        {
            return true;
        }

        foreach (char c in s)
        {
            if (c is '\n' or '\r' or '\t' or '"' or '\\')
            {
                return true;
            }
        }

        if (s.Contains(": ", StringComparison.Ordinal) || s.Contains(" #", StringComparison.Ordinal))
        {
            return true;
        }

        return false;
    }

    private static string QuoteYamlString(string s)
    {
        var sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(c); break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    public string YamlToJson(string yaml)
    {
        if (string.IsNullOrWhiteSpace(yaml))
        {
            throw new ArgumentException("YAML input cannot be empty.", nameof(yaml));
        }

        List<YamlLine> lines = TokenizeYamlLines(yaml);
        if (lines.Count == 0)
        {
            throw new InvalidOperationException("YAML input contains no data.");
        }

        int index = 0;
        JsonNode? root = ParseYamlNode(lines, ref index, lines[0].Indent);
        return root is null
            ? "null"
            : root.ToJsonString(PrettyJsonOptions);
    }

    private sealed record YamlLine(int Indent, string Content);

    private static List<YamlLine> TokenizeYamlLines(string yaml)
    {
        var result = new List<YamlLine>();
        string[] rawLines = yaml.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        foreach (string raw in rawLines)
        {
            string stripped = StripYamlComment(raw);
            if (string.IsNullOrWhiteSpace(stripped))
            {
                continue;
            }

            string trimmed = stripped.Trim();
            if (trimmed is "---" or "...")
            {
                continue;
            }

            int indent = 0;
            while (indent < stripped.Length && stripped[indent] == ' ')
            {
                indent++;
            }

            result.Add(new YamlLine(indent, stripped.Substring(indent).TrimEnd()));
        }

        return result;
    }

    private static string StripYamlComment(string line)
    {
        bool inSingleQuote = false;
        bool inDoubleQuote = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '\\' && inDoubleQuote)
            {
                i++;
                continue;
            }

            if (c == '\'' && !inDoubleQuote)
            {
                inSingleQuote = !inSingleQuote;
            }
            else if (c == '"' && !inSingleQuote)
            {
                inDoubleQuote = !inDoubleQuote;
            }
            else if (c == '#' && !inSingleQuote && !inDoubleQuote)
            {
                if (i == 0 || char.IsWhiteSpace(line[i - 1]))
                {
                    return line.Substring(0, i);
                }
            }
        }

        return line;
    }

    private static JsonNode? ParseYamlNode(List<YamlLine> lines, ref int index, int expectedIndent)
    {
        if (index >= lines.Count)
        {
            return null;
        }

        YamlLine current = lines[index];
        if (IsSequenceItem(current.Content))
        {
            return ParseYamlSequence(lines, ref index, current.Indent);
        }

        if (TrySplitYamlKeyValue(current.Content, out _, out _))
        {
            return ParseYamlMapping(lines, ref index, current.Indent);
        }

        index++;
        return ParseYamlScalar(current.Content);
    }

    private static JsonArray ParseYamlSequence(List<YamlLine> lines, ref int index, int seqIndent)
    {
        var array = new JsonArray();

        while (index < lines.Count)
        {
            YamlLine line = lines[index];
            if (line.Indent < seqIndent || !IsSequenceItem(line.Content))
            {
                break;
            }

            if (line.Indent > seqIndent)
            {
                break;
            }

            string afterDash = line.Content.Length > 1 ? line.Content.Substring(1).TrimStart() : string.Empty;
            int itemIndent = line.Indent + 2;

            if (afterDash.Length == 0)
            {
                index++;
                if (index < lines.Count && lines[index].Indent > seqIndent)
                {
                    array.Add(ParseYamlNode(lines, ref index, lines[index].Indent));
                }
                else
                {
                    array.Add(null);
                }
            }
            else if (IsSequenceItem(afterDash))
            {
                // Nested sequence starting on the same line: "- - a"
                lines[index] = new YamlLine(itemIndent, afterDash);
                array.Add(ParseYamlSequence(lines, ref index, itemIndent));
            }
            else if (TrySplitYamlKeyValue(afterDash, out _, out _))
            {
                // Inline mapping inside sequence: "- key: val"
                lines[index] = new YamlLine(itemIndent, afterDash);
                array.Add(ParseYamlMapping(lines, ref index, itemIndent));
            }
            else
            {
                index++;
                array.Add(ParseYamlScalar(afterDash));
            }
        }

        return array;
    }

    private static JsonObject ParseYamlMapping(List<YamlLine> lines, ref int index, int mapIndent)
    {
        var obj = new JsonObject();

        while (index < lines.Count)
        {
            YamlLine line = lines[index];
            if (line.Indent < mapIndent || IsSequenceItem(line.Content))
            {
                break;
            }

            if (line.Indent > mapIndent)
            {
                break;
            }

            if (!TrySplitYamlKeyValue(line.Content, out string key, out string rawValue))
            {
                break;
            }

            index++;
            if (rawValue.Length == 0)
            {
                if (index < lines.Count && lines[index].Indent > mapIndent)
                {
                    obj[key] = ParseYamlNode(lines, ref index, lines[index].Indent);
                }
                else if (index < lines.Count && lines[index].Indent == mapIndent && IsSequenceItem(lines[index].Content))
                {
                    obj[key] = ParseYamlSequence(lines, ref index, mapIndent);
                }
                else
                {
                    obj[key] = null;
                }
            }
            else
            {
                obj[key] = ParseYamlScalar(rawValue);
            }
        }

        return obj;
    }

    private static bool IsSequenceItem(string content)
    {
        return content == "-" || content.StartsWith("- ", StringComparison.Ordinal);
    }

    private static bool TrySplitYamlKeyValue(string content, out string key, out string value)
    {
        key = string.Empty;
        value = string.Empty;

        bool inSingleQuote = false;
        bool inDoubleQuote = false;

        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (c == '\\' && inDoubleQuote)
            {
                i++;
                continue;
            }

            if (c == '\'' && !inDoubleQuote)
            {
                inSingleQuote = !inSingleQuote;
            }
            else if (c == '"' && !inSingleQuote)
            {
                inDoubleQuote = !inDoubleQuote;
            }
            else if (c == ':' && !inSingleQuote && !inDoubleQuote)
            {
                if (i == content.Length - 1 || char.IsWhiteSpace(content[i + 1]))
                {
                    key = UnquoteYamlString(content.Substring(0, i).Trim());
                    value = i + 1 < content.Length ? content.Substring(i + 1).Trim() : string.Empty;
                    return true;
                }
            }
        }

        return false;
    }

    private static JsonNode? ParseYamlScalar(string raw)
    {
        if (raw.Length == 0)
        {
            return null;
        }

        if (raw == "[]")
        {
            return new JsonArray();
        }

        if (raw == "{}")
        {
            return new JsonObject();
        }

        if ((raw.StartsWith('[') && raw.EndsWith(']')) || (raw.StartsWith('{') && raw.EndsWith('}')))
        {
            try
            {
                return JsonNode.Parse(raw);
            }
            catch
            {
                // Fall through to scalar parsing if not valid inline JSON.
            }
        }

        if ((raw.StartsWith('"') && raw.EndsWith('"') && raw.Length >= 2)
            || (raw.StartsWith('\'') && raw.EndsWith('\'') && raw.Length >= 2))
        {
            return JsonValue.Create(UnquoteYamlString(raw));
        }

        if (raw.Equals("null", StringComparison.OrdinalIgnoreCase) || raw == "~")
        {
            return null;
        }

        if (raw.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return JsonValue.Create(true);
        }

        if (raw.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return JsonValue.Create(false);
        }

        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long longVal))
        {
            return JsonValue.Create(longVal);
        }

        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleVal))
        {
            return JsonValue.Create(doubleVal);
        }

        return JsonValue.Create(raw);
    }

    private static string UnquoteYamlString(string s)
    {
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"')
        {
            var sb = new StringBuilder(s.Length - 2);
            for (int i = 1; i < s.Length - 1; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length - 1)
                {
                    char next = s[++i];
                    sb.Append(next switch
                    {
                        'n' => '\n',
                        'r' => '\r',
                        't' => '\t',
                        '"' => '"',
                        '\\' => '\\',
                        _ => next
                    });
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        if (s.Length >= 2 && s[0] == '\'' && s[^1] == '\'')
        {
            return s.Substring(1, s.Length - 2).Replace("''", "'", StringComparison.Ordinal);
        }

        return s;
    }

    public (bool Success, string? ErrorMessage, IReadOnlyList<string> Results) EvaluateXPath(string xml, string xpath)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return (false, "XML input cannot be empty.", Array.Empty<string>());
        }

        if (string.IsNullOrWhiteSpace(xpath))
        {
            return (false, "XPath expression cannot be empty.", Array.Empty<string>());
        }

        try
        {
            XDocument doc = XDocument.Parse(xml);
            object? evaluated = doc.XPathEvaluate(xpath);

            var results = new List<string>();
            if (evaluated is IEnumerable<object> sequence)
            {
                foreach (object item in sequence)
                {
                    results.Add(FormatXPathItem(item));
                }
            }
            else if (evaluated is not null)
            {
                results.Add(FormatXPathItem(evaluated));
            }

            return (true, null, results);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, Array.Empty<string>());
        }
    }

    private static string FormatXPathItem(object item)
    {
        return item switch
        {
            XElement el => el.Value,
            XAttribute attr => attr.Value,
            XText text => text.Value,
            XObject xObj => xObj.ToString() ?? string.Empty,
            bool b => b ? "true" : "false",
            double d => d.ToString(CultureInfo.InvariantCulture),
            _ => Convert.ToString(item, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }
}
