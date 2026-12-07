using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.Syntax;

public sealed class ThemeRegistry : IThemeRegistry
{
    private static readonly JsonSerializerOptions JsonReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions JsonWriteOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly ConcurrentDictionary<string, ThemeDefinition> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ThemeIndexEntry> _index = new();
    private readonly Dictionary<string, ThemeIndexEntry> _indexById = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _indexSync = new();
    private string _themesRoot = string.Empty;

    public async Task<IReadOnlyList<ThemeIndexEntry>> LoadIndexAsync(
        string themesRoot,
        CancellationToken ct = default)
    {
        _themesRoot = themesRoot ?? string.Empty;

        if (string.IsNullOrWhiteSpace(_themesRoot) || !Directory.Exists(_themesRoot))
        {
            lock (_indexSync)
            {
                _index.Clear();
                _indexById.Clear();
                return Array.Empty<ThemeIndexEntry>();
            }
        }

        var indexPath = Path.Combine(_themesRoot, "themes.index.json");
        if (!File.Exists(indexPath))
        {
            lock (_indexSync)
            {
                _index.Clear();
                _indexById.Clear();
                return Array.Empty<ThemeIndexEntry>();
            }
        }

        await using var stream = File.OpenRead(indexPath);
        var entries = await JsonSerializer.DeserializeAsync<List<ThemeIndexEntry>>(stream, JsonReadOptions, ct)
            .ConfigureAwait(false) ?? new List<ThemeIndexEntry>();

        lock (_indexSync)
        {
            _index.Clear();
            _indexById.Clear();

            foreach (var entry in entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Id))
                {
                    continue;
                }

                _index.Add(entry);
                _indexById[entry.Id] = entry;
            }

            return _index.ToList();
        }
    }

    public async Task<ThemeDefinition?> GetThemeAsync(string themeId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(themeId))
        {
            return null;
        }

        if (_cache.TryGetValue(themeId, out var cached))
        {
            return cached;
        }

        string? resolvedPath = null;
        lock (_indexSync)
        {
            if (_indexById.TryGetValue(themeId, out var entry) && !string.IsNullOrWhiteSpace(entry.FilePath))
            {
                resolvedPath = Path.IsPathRooted(entry.FilePath)
                    ? entry.FilePath
                    : Path.Combine(_themesRoot, entry.FilePath);
            }
        }

        if ((resolvedPath is null || !File.Exists(resolvedPath)) && !string.IsNullOrWhiteSpace(_themesRoot))
        {
            var fallback = Path.Combine(_themesRoot, $"{themeId}.json");
            if (File.Exists(fallback))
            {
                resolvedPath = fallback;
            }
        }

        if (resolvedPath is null || !File.Exists(resolvedPath))
        {
            return null;
        }

        await using var stream = File.OpenRead(resolvedPath);
        var theme = await JsonSerializer.DeserializeAsync<ThemeDefinition>(stream, JsonReadOptions, ct)
            .ConfigureAwait(false);

        if (theme is not null)
        {
            if (string.IsNullOrWhiteSpace(theme.Id))
            {
                theme.Id = themeId;
            }

            _cache[theme.Id] = theme;
        }

        return theme;
    }

    public async Task SaveCustomThemeAsync(
        ThemeDefinition theme,
        string customThemesDir,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(theme);
        if (string.IsNullOrWhiteSpace(customThemesDir))
        {
            throw new ArgumentException("Custom themes directory cannot be empty.", nameof(customThemesDir));
        }

        Directory.CreateDirectory(customThemesDir);

        if (string.IsNullOrWhiteSpace(theme.Id))
        {
            theme.Id = SanitizeId(string.IsNullOrWhiteSpace(theme.Name) ? "custom-theme" : theme.Name);
        }

        var fileName = $"{SanitizeId(theme.Id)}.json";
        var filePath = Path.Combine(customThemesDir, fileName);

        await using (var stream = File.Create(filePath))
        {
            await JsonSerializer.SerializeAsync(stream, theme, JsonWriteOptions, ct).ConfigureAwait(false);
        }

        _cache[theme.Id] = theme;

        var entry = new ThemeIndexEntry(
            Id: theme.Id,
            Name: string.IsNullOrWhiteSpace(theme.Name) ? theme.Id : theme.Name,
            Category: string.IsNullOrWhiteSpace(theme.Category) ? "Custom" : theme.Category,
            IsDark: theme.IsDark,
            BackgroundHex: theme.Ui.WindowBackground,
            ForegroundHex: theme.Ui.Foreground,
            AccentHex: theme.Ui.Accent,
            FilePath: filePath);

        lock (_indexSync)
        {
            var existingIdx = _index.FindIndex(e => string.Equals(e.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
            if (existingIdx >= 0)
            {
                _index[existingIdx] = entry;
            }
            else
            {
                _index.Add(entry);
            }

            _indexById[entry.Id] = entry;
        }
    }

    public ThemeDefinition ImportNotepadPlusPlusXml(string xmlContent, string name)
    {
        if (string.IsNullOrWhiteSpace(xmlContent))
        {
            throw new ArgumentException("Theme XML content cannot be empty.", nameof(xmlContent));
        }

        var doc = XDocument.Parse(xmlContent);
        var root = doc.Root ?? throw new InvalidDataException("Invalid Notepad++ theme XML.");

        var themeName = string.IsNullOrWhiteSpace(name) ? "Imported Theme" : name.Trim();
        var theme = new ThemeDefinition
        {
            Id = SanitizeId(themeName),
            Name = themeName,
            Author = "Imported from Notepad++ XML"
        };

        var globalStyles = root.Element("GlobalStyles");
        if (globalStyles is not null)
        {
            foreach (var widget in globalStyles.Elements("WidgetStyle"))
            {
                var styleName = (string?)widget.Attribute("name") ?? string.Empty;
                var fg = NormalizeHex((string?)widget.Attribute("fgColor"));
                var bg = NormalizeHex((string?)widget.Attribute("bgColor"));
                var fontName = (string?)widget.Attribute("fontName");
                var fontSizeRaw = (string?)widget.Attribute("fontSize");

                if (styleName.Equals("Default Style", StringComparison.OrdinalIgnoreCase) ||
                    styleName.Equals("Global override", StringComparison.OrdinalIgnoreCase))
                {
                    if (bg is not null)
                    {
                        theme.Ui.WindowBackground = bg;
                        theme.Ui.PanelBackground = bg;
                        theme.Ui.TabActiveBackground = bg;
                    }
                    if (fg is not null)
                    {
                        theme.Ui.Foreground = fg;
                    }
                    if (!string.IsNullOrWhiteSpace(fontName))
                    {
                        theme.FontFamily = fontName;
                    }
                    if (int.TryParse(fontSizeRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var size) && size is >= 6 and <= 48)
                    {
                        theme.FontSize = size;
                    }
                }
                else if (styleName.Equals("Line number margin", StringComparison.OrdinalIgnoreCase))
                {
                    if (bg is not null) theme.Ui.GutterBackground = bg;
                    if (fg is not null) theme.Ui.GutterForeground = fg;
                }
                else if (styleName.Equals("Current line background colour", StringComparison.OrdinalIgnoreCase))
                {
                    if (bg is not null) theme.Ui.ActiveLineBackground = bg;
                }
                else if (styleName.Equals("Selected text colour", StringComparison.OrdinalIgnoreCase))
                {
                    if (bg is not null) theme.Ui.SelectionBackground = bg;
                }
                else if (styleName.Equals("Caret colour", StringComparison.OrdinalIgnoreCase))
                {
                    if (fg is not null) theme.Ui.Caret = fg;
                }
                else if (styleName.Equals("White space symbol", StringComparison.OrdinalIgnoreCase))
                {
                    if (fg is not null) theme.Ui.Whitespace = fg;
                }
                else if (styleName.Equals("Brace highlight style", StringComparison.OrdinalIgnoreCase))
                {
                    if (bg is not null) theme.Ui.BraceMatch = bg;
                }
                else if (styleName.Equals("Edge colour", StringComparison.OrdinalIgnoreCase))
                {
                    if (fg is not null) theme.Ui.Border = fg;
                }
            }
        }

        theme.IsDark = IsColorDark(theme.Ui.WindowBackground);
        theme.Category = theme.IsDark ? "Dark" : "Light";

        var lexerStyles = root.Element("LexerStyles");
        if (lexerStyles is not null)
        {
            foreach (var wordsStyle in lexerStyles.Descendants("WordsStyle"))
            {
                var styleName = ((string?)wordsStyle.Attribute("name") ?? string.Empty).Trim();
                var fg = NormalizeHex((string?)wordsStyle.Attribute("fgColor"));
                if (fg is null)
                {
                    continue;
                }

                MapTokenColor(theme.Tokens, styleName, fg);
            }
        }

        return theme;
    }

    public string ExportToNotepadPlusPlusXml(ThemeDefinition theme)
    {
        ArgumentNullException.ThrowIfNull(theme);

        var bg = StripHash(theme.Ui.WindowBackground);
        var fg = StripHash(theme.Ui.Foreground);

        var lexerTypes = new[] { "cpp", "csharp", "python", "javascript", "xml", "json" }
            .Select(lexerName => new XElement("LexerType",
                new XAttribute("name", lexerName),
                new XAttribute("desc", lexerName),
                new XAttribute("ext", string.Empty),
                CreateWordsStyle("DEFAULT", 11, fg, bg),
                CreateWordsStyle("COMMENT", 1, StripHash(theme.Tokens.Comment), bg),
                CreateWordsStyle("COMMENT LINE", 2, StripHash(theme.Tokens.Comment), bg),
                CreateWordsStyle("NUMBER", 4, StripHash(theme.Tokens.Number), bg),
                CreateWordsStyle("INSTRUCTION WORD", 5, StripHash(theme.Tokens.Keyword), bg),
                CreateWordsStyle("STRING", 6, StripHash(theme.Tokens.String), bg),
                CreateWordsStyle("OPERATOR", 10, StripHash(theme.Tokens.Operator), bg),
                CreateWordsStyle("TYPE WORD", 16, StripHash(theme.Tokens.Type), bg),
                CreateWordsStyle("FUNCTION", 19, StripHash(theme.Tokens.Function), bg),
                CreateWordsStyle("REGEX", 14, StripHash(theme.Tokens.Regex), bg)));

        var doc = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("NotepadPlus",
                new XElement("LexerStyles", lexerTypes),
                new XElement("GlobalStyles",
                    CreateWidgetStyle("Global override", 0, fg, bg, theme.FontFamily, theme.FontSize),
                    CreateWidgetStyle("Default Style", 32, fg, bg, theme.FontFamily, theme.FontSize),
                    CreateWidgetStyle("Line number margin", 33, StripHash(theme.Ui.GutterForeground), StripHash(theme.Ui.GutterBackground)),
                    CreateWidgetStyle("Brace highlight style", 34, fg, StripHash(theme.Ui.BraceMatch), fontStyle: 1),
                    CreateWidgetStyle("Current line background colour", 0, fg, StripHash(theme.Ui.ActiveLineBackground)),
                    CreateWidgetStyle("Selected text colour", 0, fg, StripHash(theme.Ui.SelectionBackground)),
                    CreateWidgetStyle("Caret colour", 2069, StripHash(theme.Ui.Caret), bg),
                    CreateWidgetStyle("White space symbol", 0, StripHash(theme.Ui.Whitespace), bg),
                    CreateWidgetStyle("Edge colour", 0, StripHash(theme.Ui.Border), bg))));

        return doc.Declaration + Environment.NewLine + doc;
    }

    public IReadOnlyList<ThemeIndexEntry> SearchThemes(string? query, string? category)
    {
        var hasCategory = !string.IsNullOrWhiteSpace(category) &&
                          !string.Equals(category, "All", StringComparison.OrdinalIgnoreCase);
        var hasQuery = !string.IsNullOrWhiteSpace(query);

        lock (_indexSync)
        {
            var results = new List<ThemeIndexEntry>(_index.Count);
            foreach (var entry in _index)
            {
                if (hasCategory && !string.Equals(entry.Category, category, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (hasQuery &&
                    !entry.Name.Contains(query!, StringComparison.OrdinalIgnoreCase) &&
                    !entry.Id.Contains(query!, StringComparison.OrdinalIgnoreCase) &&
                    !entry.Category.Contains(query!, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                results.Add(entry);
            }

            return results;
        }
    }

    private static void MapTokenColor(ThemeTokenColors tokens, string styleName, string hex)
    {
        if (styleName.Contains("CONTROL", StringComparison.OrdinalIgnoreCase))
        {
            tokens.ControlKeyword = hex;
        }
        else if (styleName.Contains("INSTRUCTION", StringComparison.OrdinalIgnoreCase) ||
                 styleName.Equals("KEYWORD", StringComparison.OrdinalIgnoreCase) ||
                 styleName.Equals("KEYWORDS", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Keyword = hex;
        }
        else if (styleName.Contains("TYPE", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Type = hex;
        }
        else if (styleName.Contains("STRING", StringComparison.OrdinalIgnoreCase) ||
                 styleName.Contains("CHAR", StringComparison.OrdinalIgnoreCase))
        {
            tokens.String = hex;
        }
        else if (styleName.Contains("NUMBER", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Number = hex;
        }
        else if (styleName.Contains("COMMENT", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Comment = hex;
        }
        else if (styleName.Contains("OPERATOR", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Operator = hex;
        }
        else if (styleName.Contains("FUNCTION", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Function = hex;
        }
        else if (styleName.Contains("VARIABLE", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Variable = hex;
        }
        else if (styleName.Contains("CONSTANT", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Constant = hex;
        }
        else if (styleName.Contains("TAG", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Tag = hex;
        }
        else if (styleName.Contains("ATTRIBUTE", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Attribute = hex;
        }
        else if (styleName.Contains("REGEX", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Regex = hex;
        }
        else if (styleName.Contains("ERROR", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Error = hex;
        }
    }

    private static XElement CreateWordsStyle(string name, int styleId, string fgColor, string bgColor)
    {
        return new XElement("WordsStyle",
            new XAttribute("name", name),
            new XAttribute("styleID", styleId),
            new XAttribute("fgColor", fgColor),
            new XAttribute("bgColor", bgColor),
            new XAttribute("fontName", string.Empty),
            new XAttribute("fontStyle", 0),
            new XAttribute("fontSize", string.Empty));
    }

    private static XElement CreateWidgetStyle(
        string name,
        int styleId,
        string fgColor,
        string bgColor,
        string? fontName = null,
        int? fontSize = null,
        int fontStyle = 0)
    {
        return new XElement("WidgetStyle",
            new XAttribute("name", name),
            new XAttribute("styleID", styleId),
            new XAttribute("fgColor", fgColor),
            new XAttribute("bgColor", bgColor),
            new XAttribute("fontName", fontName ?? string.Empty),
            new XAttribute("fontStyle", fontStyle),
            new XAttribute("fontSize", fontSize?.ToString(CultureInfo.InvariantCulture) ?? string.Empty));
    }

    private static string? NormalizeHex(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim().TrimStart('#');
        if (trimmed.Length == 6 && int.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
        {
            return "#" + trimmed.ToUpperInvariant();
        }

        return null;
    }

    private static string StripHash(string hex)
    {
        return string.IsNullOrWhiteSpace(hex) ? "000000" : hex.Trim().TrimStart('#').ToUpperInvariant();
    }

    private static bool IsColorDark(string hex)
    {
        var clean = StripHash(hex);
        if (clean.Length != 6 ||
            !int.TryParse(clean[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) ||
            !int.TryParse(clean[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) ||
            !int.TryParse(clean[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return true;
        }

        var luminance = (0.299 * r) + (0.587 * g) + (0.114 * b);
        return luminance < 128.0;
    }

    private static string SanitizeId(string name)
    {
        var chars = name.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        var cleaned = Regex.Replace(new string(chars), "-+", "-").Trim('-');
        return string.IsNullOrEmpty(cleaned) ? "custom-theme" : cleaned;
    }
}
