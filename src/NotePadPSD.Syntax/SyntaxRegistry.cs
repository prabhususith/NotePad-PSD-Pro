using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.Syntax;

public sealed class SyntaxRegistry : ISyntaxRegistry
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly Dictionary<string, LanguageDefinition> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LanguageDefinition> _byExtension = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LanguageDefinition> _languages = new();
    private readonly object _sync = new();

    public IReadOnlyList<LanguageDefinition> Languages
    {
        get
        {
            lock (_sync)
            {
                return _languages.ToList();
            }
        }
    }

    public async Task<IReadOnlyList<LanguageDefinition>> LoadLanguagesAsync(
        string languagesRoot,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(languagesRoot) || !Directory.Exists(languagesRoot))
        {
            return Array.Empty<LanguageDefinition>();
        }

        var loaded = new List<LanguageDefinition>();
        var files = Directory.EnumerateFiles(languagesRoot, "*.json", SearchOption.AllDirectories);

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                await using var stream = File.OpenRead(file);
                var lang = await JsonSerializer.DeserializeAsync<LanguageDefinition>(stream, JsonOptions, ct)
                    .ConfigureAwait(false);

                if (lang is not null && !string.IsNullOrWhiteSpace(lang.Id))
                {
                    loaded.Add(lang);
                }
            }
            catch (JsonException)
            {
                // Skip malformed language definition files.
            }
        }

        lock (_sync)
        {
            _byId.Clear();
            _byExtension.Clear();
            _languages.Clear();

            foreach (var lang in loaded)
            {
                RegisterInternal(lang);
            }

            return _languages.ToList();
        }
    }

    public LanguageDefinition? GetById(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        lock (_sync)
        {
            return _byId.GetValueOrDefault(id);
        }
    }

    public LanguageDefinition? DetectByExtension(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }

        var ext = Path.GetExtension(filePath);
        lock (_sync)
        {
            if (!string.IsNullOrEmpty(ext) && _byExtension.TryGetValue(ext, out var match))
            {
                return match;
            }

            var fileName = Path.GetFileName(filePath);
            if (!string.IsNullOrEmpty(fileName) && _byExtension.TryGetValue(fileName, out match))
            {
                return match;
            }
        }

        return null;
    }

    public LanguageDefinition ImportUdlXml(string xmlContent)
    {
        if (string.IsNullOrWhiteSpace(xmlContent))
        {
            throw new ArgumentException("UDL XML content cannot be empty.", nameof(xmlContent));
        }

        var doc = XDocument.Parse(xmlContent);
        var userLang = doc.Root?.Name.LocalName.Equals("UserLang", StringComparison.OrdinalIgnoreCase) == true
            ? doc.Root
            : doc.Root?.Element("UserLang")
              ?? doc.Descendants("UserLang").FirstOrDefault()
              ?? throw new InvalidDataException("Missing <UserLang> element in UDL XML.");

        var name = (string?)userLang.Attribute("name") ?? "Custom UDL";
        var id = SanitizeId(name);
        if (string.IsNullOrEmpty(id))
        {
            id = "custom-udl";
        }

        var extRaw = (string?)userLang.Attribute("ext") ?? string.Empty;
        var extensions = extRaw
            .Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(NormalizeExtension)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var keywordLists = userLang.Element("KeywordLists");
        var keywordMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (keywordLists is not null)
        {
            foreach (var kw in keywordLists.Elements("Keywords"))
            {
                var kwName = (string?)kw.Attribute("name");
                if (!string.IsNullOrWhiteSpace(kwName))
                {
                    keywordMap[kwName] = kw.Value ?? string.Empty;
                }
            }
        }

        var (lineComment, blockStart, blockEnd) = ParseUdlComments(
            keywordMap.GetValueOrDefault("Comments"));

        var foldStart = FirstToken(keywordMap.GetValueOrDefault("Folders in code1, open"))
                        ?? FirstToken(keywordMap.GetValueOrDefault("Folders in code2, open"))
                        ?? "{";
        var foldEnd = FirstToken(keywordMap.GetValueOrDefault("Folders in code1, close"))
                      ?? FirstToken(keywordMap.GetValueOrDefault("Folders in code2, close"))
                      ?? "}";

        var keywords = new List<string>();
        foreach (var key in new[] { "Keywords1", "Keywords3", "Keywords4", "Keywords5", "Keywords6", "Keywords7", "Keywords8" })
        {
            if (keywordMap.TryGetValue(key, out var val))
            {
                keywords.AddRange(SplitWords(val));
            }
        }

        var typeKeywords = keywordMap.TryGetValue("Keywords2", out var kw2)
            ? SplitWords(kw2).Distinct(StringComparer.Ordinal).ToList()
            : new List<string>();

        var lang = new LanguageDefinition
        {
            Id = id,
            Name = name,
            ScintillaLexer = "null",
            Extensions = extensions,
            LineComment = lineComment,
            BlockCommentStart = blockStart,
            BlockCommentEnd = blockEnd,
            FoldStart = foldStart,
            FoldEnd = foldEnd,
            Keywords = keywords.Distinct(StringComparer.Ordinal).ToList(),
            TypeKeywords = typeKeywords
        };

        lock (_sync)
        {
            RegisterInternal(lang);
        }

        return lang;
    }

    public IReadOnlyList<(string Name, int LineNumber)> ExtractFunctions(string code, LanguageDefinition lang)
    {
        if (string.IsNullOrEmpty(code) || lang is null || string.IsNullOrWhiteSpace(lang.FunctionRegex))
        {
            return Array.Empty<(string, int)>();
        }

        Regex regex;
        try
        {
            regex = new Regex(
                lang.FunctionRegex,
                RegexOptions.Multiline | RegexOptions.Compiled,
                TimeSpan.FromSeconds(2));
        }
        catch (ArgumentException)
        {
            return Array.Empty<(string, int)>();
        }

        var results = new List<(string Name, int LineNumber)>();
        try
        {
            foreach (Match match in regex.Matches(code))
            {
                if (!match.Success)
                {
                    continue;
                }

                var funcName = ExtractMatchName(match);
                if (string.IsNullOrWhiteSpace(funcName))
                {
                    continue;
                }

                var lineNumber = CountLineNumber(code, match.Index);
                results.Add((funcName, lineNumber));
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // Return whatever was collected before timeout.
        }

        return results;
    }

    private void RegisterInternal(LanguageDefinition lang)
    {
        _byId[lang.Id] = lang;

        var existingIdx = _languages.FindIndex(l => string.Equals(l.Id, lang.Id, StringComparison.OrdinalIgnoreCase));
        if (existingIdx >= 0)
        {
            _languages[existingIdx] = lang;
        }
        else
        {
            _languages.Add(lang);
        }

        foreach (var rawExt in lang.Extensions)
        {
            if (string.IsNullOrWhiteSpace(rawExt))
            {
                continue;
            }

            var normalized = NormalizeExtension(rawExt);
            _byExtension.TryAdd(normalized, lang);
        }
    }

    private static string NormalizeExtension(string ext)
    {
        var trimmed = ext.Trim();
        if (trimmed.StartsWith('.'))
        {
            return trimmed;
        }

        return "." + trimmed;
    }

    private static string SanitizeId(string name)
    {
        var chars = name.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        return Regex.Replace(new string(chars), "-+", "-").Trim('-');
    }

    private static (string LineComment, string BlockStart, string BlockEnd) ParseUdlComments(string? commentsValue)
    {
        if (string.IsNullOrWhiteSpace(commentsValue))
        {
            return (string.Empty, string.Empty, string.Empty);
        }

        var lineComment = string.Empty;
        var blockStart = string.Empty;
        var blockEnd = string.Empty;

        var tokens = commentsValue.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var token in tokens)
        {
            if (token.StartsWith("00", StringComparison.Ordinal) && token.Length > 2 && string.IsNullOrEmpty(lineComment))
            {
                lineComment = token[2..];
            }
            else if (token.StartsWith("03", StringComparison.Ordinal) && token.Length > 2 && string.IsNullOrEmpty(blockStart))
            {
                blockStart = token[2..];
            }
            else if (token.StartsWith("04", StringComparison.Ordinal) && token.Length > 2 && string.IsNullOrEmpty(blockEnd))
            {
                blockEnd = token[2..];
            }
        }

        return (lineComment, blockStart, blockEnd);
    }

    private static string? FirstToken(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    }

    private static IEnumerable<string> SplitWords(string value)
    {
        return value.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
    }

    private static string ExtractMatchName(Match match)
    {
        var namedGroup = match.Groups["name"];
        if (namedGroup.Success && !string.IsNullOrWhiteSpace(namedGroup.Value))
        {
            return namedGroup.Value.Trim();
        }

        for (var i = 1; i < match.Groups.Count; i++)
        {
            if (match.Groups[i].Success && !string.IsNullOrWhiteSpace(match.Groups[i].Value))
            {
                return match.Groups[i].Value.Trim();
            }
        }

        return match.Value.Trim();
    }

    private static int CountLineNumber(string text, int index)
    {
        var line = 1;
        var limit = Math.Min(index, text.Length);
        for (var i = 0; i < limit; i++)
        {
            if (text[i] == '\n')
            {
                line++;
            }
        }

        return line;
    }
}
