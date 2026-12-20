using System.Text.Json;
using System.Text.RegularExpressions;

namespace NotePadPSD.Features;

public sealed record RegexGroupHit(string Name, string Value, int Index, int Length);

public sealed record RegexMatchHit(int Index, int Length, string Value, IReadOnlyList<RegexGroupHit> Groups);

public sealed record RegexEvalResult(
    bool IsValid,
    string? ErrorMessage,
    IReadOnlyList<RegexMatchHit> Matches,
    string ReplacedText);

public sealed record JsonPathHit(string Path, string ValueKind, string ValueText);

public sealed record JsonPathResult(
    bool Success,
    string? ErrorMessage,
    IReadOnlyList<JsonPathHit> Hits);

/// <summary>
/// Live Regex evaluator (with presets and capture groups) and JSONPath query engine.
/// </summary>
public sealed class RegexAndJsonPathService
{
    public static IReadOnlyDictionary<string, string> RegexPresets { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Email"] = @"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}",
        ["URL (HTTP/HTTPS)"] = @"https?://[^\s""'<>]+",
        ["IPv4 Address"] = @"\b(?:(?:25[0-5]|2[0-4]\d|[01]?\d\d?)\.){3}(?:25[0-5]|2[0-4]\d|[01]?\d\d?)\b",
        ["ISO-8601 Date"] = @"\b\d{4}-\d{2}-\d{2}(?:[T ]\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})?)?\b",
        ["UUID v4"] = @"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-4[0-9a-fA-F]{3}-[89abAB][0-9a-fA-F]{3}-[0-9a-fA-F]{12}\b",
        ["SemVer"] = @"\b(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?\b",
        ["Hex Color"] = @"#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})\b",
        ["JWT Token"] = @"\beyJ[A-Za-z0-9_-]+\.eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\b"
    };

    public RegexEvalResult EvaluateRegex(
        string input,
        string pattern,
        bool ignoreCase = false,
        bool multiline = true,
        string? replacement = null)
    {
        input ??= string.Empty;
        if (string.IsNullOrEmpty(pattern))
            return new RegexEvalResult(true, null, Array.Empty<RegexMatchHit>(), input);

        try
        {
            RegexOptions opts = RegexOptions.None;
            if (ignoreCase) opts |= RegexOptions.IgnoreCase;
            if (multiline) opts |= RegexOptions.Multiline;

            var regex = new Regex(pattern, opts, TimeSpan.FromSeconds(2));
            var matches = new List<RegexMatchHit>();
            string[] groupNames = regex.GetGroupNames();

            foreach (Match m in regex.Matches(input))
            {
                var groups = new List<RegexGroupHit>();
                for (int i = 1; i < m.Groups.Count; i++)
                {
                    Group g = m.Groups[i];
                    if (g.Success)
                    {
                        string name = i < groupNames.Length ? groupNames[i] : i.ToString();
                        groups.Add(new RegexGroupHit(name, g.Value, g.Index, g.Length));
                    }
                }
                matches.Add(new RegexMatchHit(m.Index, m.Length, m.Value, groups));
            }

            string replaced = replacement is not null ? regex.Replace(input, replacement) : input;
            return new RegexEvalResult(true, null, matches, replaced);
        }
        catch (Exception ex)
        {
            return new RegexEvalResult(false, ex.Message, Array.Empty<RegexMatchHit>(), input);
        }
    }

    /// <summary>
    /// Evaluates JSONPath expressions supporting root '$', dot properties, array indices '[0]',
    /// array wildcards '[*]', and recursive descent '..prop'.
    /// </summary>
    public JsonPathResult QueryJsonPath(string json, string path)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new JsonPathResult(false, "JSON input is empty.", Array.Empty<JsonPathHit>());

        if (string.IsNullOrWhiteSpace(path))
            path = "$";

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var tokens = TokenizePath(path.Trim());
            var current = new List<(string Path, JsonElement Elem)> { ("$", doc.RootElement) };

            foreach (var token in tokens)
            {
                var next = new List<(string Path, JsonElement Elem)>();
                foreach (var (curPath, elem) in current)
                {
                    ApplyToken(curPath, elem, token, next);
                }
                current = next;
            }

            var hits = current.Select(c => new JsonPathHit(
                c.Path,
                c.Elem.ValueKind.ToString(),
                FormatElement(c.Elem))).ToList();

            return new JsonPathResult(true, null, hits);
        }
        catch (Exception ex)
        {
            return new JsonPathResult(false, ex.Message, Array.Empty<JsonPathHit>());
        }
    }

    private sealed record PathToken(string Kind, string Value);

    private static List<PathToken> TokenizePath(string path)
    {
        var tokens = new List<PathToken>();
        int i = 0;
        if (path.StartsWith('$'))
            i = 1;

        while (i < path.Length)
        {
            if (i + 1 < path.Length && path[i] == '.' && path[i + 1] == '.')
            {
                i += 2;
                string name = ReadIdent(path, ref i);
                if (!string.IsNullOrEmpty(name))
                    tokens.Add(new PathToken("Recursive", name));
            }
            else if (path[i] == '.')
            {
                i++;
                if (i < path.Length && path[i] == '*')
                {
                    i++;
                    tokens.Add(new PathToken("Wildcard", "*"));
                }
                else
                {
                    string name = ReadIdent(path, ref i);
                    if (!string.IsNullOrEmpty(name))
                        tokens.Add(new PathToken("Property", name));
                }
            }
            else if (path[i] == '[')
            {
                int close = path.IndexOf(']', i + 1);
                if (close < 0)
                    break;
                string inner = path[(i + 1)..close].Trim().Trim('\'', '"');
                i = close + 1;
                if (inner == "*")
                    tokens.Add(new PathToken("Wildcard", "*"));
                else if (int.TryParse(inner, out _))
                    tokens.Add(new PathToken("Index", inner));
                else
                    tokens.Add(new PathToken("Property", inner));
            }
            else
            {
                string name = ReadIdent(path, ref i);
                if (!string.IsNullOrEmpty(name))
                    tokens.Add(new PathToken("Property", name));
                else
                    i++;
            }
        }
        return tokens;
    }

    private static string ReadIdent(string s, ref int i)
    {
        int start = i;
        while (i < s.Length && s[i] != '.' && s[i] != '[')
            i++;
        return s[start..i];
    }

    private static void ApplyToken(string curPath, JsonElement elem, PathToken token, List<(string, JsonElement)> output)
    {
        switch (token.Kind)
        {
            case "Property":
                if (elem.ValueKind == JsonValueKind.Object && elem.TryGetProperty(token.Value, out var propVal))
                    output.Add(($"{curPath}.{token.Value}", propVal));
                break;

            case "Index":
                if (elem.ValueKind == JsonValueKind.Array && int.TryParse(token.Value, out int idx) && idx >= 0 && idx < elem.GetArrayLength())
                    output.Add(($"{curPath}[{idx}]", elem[idx]));
                break;

            case "Wildcard":
                if (elem.ValueKind == JsonValueKind.Array)
                {
                    int idxCounter = 0;
                    foreach (var item in elem.EnumerateArray())
                        output.Add(($"{curPath}[{idxCounter++}]", item));
                }
                else if (elem.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in elem.EnumerateObject())
                        output.Add(($"{curPath}.{prop.Name}", prop.Value));
                }
                break;

            case "Recursive":
                CollectRecursive(curPath, elem, token.Value, output);
                break;
        }
    }

    private static void CollectRecursive(string curPath, JsonElement elem, string propName, List<(string, JsonElement)> output)
    {
        if (elem.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in elem.EnumerateObject())
            {
                string childPath = $"{curPath}.{prop.Name}";
                if (string.Equals(prop.Name, propName, StringComparison.Ordinal))
                    output.Add((childPath, prop.Value));
                CollectRecursive(childPath, prop.Value, propName, output);
            }
        }
        else if (elem.ValueKind == JsonValueKind.Array)
        {
            int i = 0;
            foreach (var item in elem.EnumerateArray())
                CollectRecursive($"{curPath}[{i++}]", item, propName, output);
        }
    }

    private static string FormatElement(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString() ?? string.Empty,
        JsonValueKind.Null => "null",
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => el.GetRawText()
    };
}
