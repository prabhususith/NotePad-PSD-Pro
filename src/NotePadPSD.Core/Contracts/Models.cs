using System.Text;

namespace NotePadPSD.Core.Contracts;

public enum EolMode
{
    CRLF,
    LF,
    CR
}

public enum SearchMode
{
    Normal,
    Extended,
    Regex
}

public record DocumentSummary(
    long Lines,
    long Words,
    long Characters,
    long CharactersWithoutSpaces,
    long Bytes);

public record DocumentLoadResult(
    string FilePath,
    string Content,
    Encoding Encoding,
    EolMode Eol,
    bool IsLargeFileMode,
    long TotalBytes,
    long TotalLines,
    bool IsReadOnly);

public record SearchOptions(
    string Pattern,
    SearchMode Mode = SearchMode.Normal,
    bool MatchCase = false,
    bool WholeWord = false,
    bool WrapAround = true,
    bool SearchSelectionOnly = false);

public record SearchMatch(
    int StartIndex,
    int Length,
    int LineNumber,
    int ColumnNumber,
    string LineText,
    string MatchedText);

public record ReplaceResult(
    string NewText,
    int ReplacementCount);

public record FileSearchHit(
    string FilePath,
    int LineNumber,
    int ColumnNumber,
    string LineText,
    string MatchedText);

public record JsonFormatOptions(
    int IndentSize = 2,
    bool UseTabs = false,
    bool SortKeys = false,
    bool StripComments = true);

public record PrettierOptions(
    int IndentSize = 2,
    bool UseTabs = false,
    int MaxLineLength = 100,
    bool SingleQuote = false,
    bool TrailingComma = true,
    bool Semicolons = true);

public record FormatResult(
    bool Success,
    string FormattedText,
    int ErrorLine = 0,
    int ErrorColumn = 0,
    string? ErrorMessage = null);

public record JsonValidationResult(
    bool IsValid,
    int ErrorLine = 0,
    int ErrorColumn = 0,
    string? ErrorMessage = null);

public record ThemeIndexEntry(
    string Id,
    string Name,
    string Category,
    bool IsDark,
    string BackgroundHex,
    string ForegroundHex,
    string AccentHex,
    string FilePath);

public class ThemeTokenColors
{
    public string Keyword { get; set; } = "#569CD6";
    public string ControlKeyword { get; set; } = "#C586C0";
    public string Type { get; set; } = "#4EC9B0";
    public string String { get; set; } = "#CE9178";
    public string Number { get; set; } = "#B5CEA8";
    public string Comment { get; set; } = "#6A9955";
    public string Operator { get; set; } = "#D4D4D4";
    public string Function { get; set; } = "#DCDCAA";
    public string Variable { get; set; } = "#9CDCFE";
    public string Constant { get; set; } = "#4FC1FF";
    public string Tag { get; set; } = "#569CD6";
    public string Attribute { get; set; } = "#9CDCFE";
    public string Regex { get; set; } = "#D16969";
    public string Error { get; set; } = "#F44747";
}

public class ThemeUiColors
{
    public string WindowBackground { get; set; } = "#1E1E1E";
    public string PanelBackground { get; set; } = "#252526";
    public string TabActiveBackground { get; set; } = "#1E1E1E";
    public string TabInactiveBackground { get; set; } = "#2D2D30";
    public string StatusBarBackground { get; set; } = "#007ACC";
    public string Foreground { get; set; } = "#D4D4D4";
    public string MutedForeground { get; set; } = "#858585";
    public string Accent { get; set; } = "#007ACC";
    public string Border { get; set; } = "#3F3F46";
    public string GutterBackground { get; set; } = "#1E1E1E";
    public string GutterForeground { get; set; } = "#858585";
    public string ActiveLineBackground { get; set; } = "#282828";
    public string SelectionBackground { get; set; } = "#264F78";
    public string Caret { get; set; } = "#AEAFAD";
    public string Whitespace { get; set; } = "#404040";
    public string BraceMatch { get; set; } = "#3B514D";
}

public class ThemeDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Dark";
    public bool IsDark { get; set; } = true;
    public string Author { get; set; } = "Prabhu Kannan (PSD Technologies)";
    public string FontFamily { get; set; } = "Consolas";
    public int FontSize { get; set; } = 11;
    public ThemeUiColors Ui { get; set; } = new();
    public ThemeTokenColors Tokens { get; set; } = new();
}

public class LanguageDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ScintillaLexer { get; set; } = "null";
    public List<string> Extensions { get; set; } = new();
    public string LineComment { get; set; } = string.Empty;
    public string BlockCommentStart { get; set; } = string.Empty;
    public string BlockCommentEnd { get; set; } = string.Empty;
    public string FoldStart { get; set; } = "{";
    public string FoldEnd { get; set; } = "}";
    public string FunctionRegex { get; set; } = string.Empty;
    public List<string> Keywords { get; set; } = new();
    public List<string> TypeKeywords { get; set; } = new();
    public List<string> Functions { get; set; } = new();
    public List<string> Snippets { get; set; } = new();
}

public record MacroStep(
    string Action,
    string? Argument = null,
    int Count = 1);

public class MacroDefinition
{
    public string Name { get; set; } = "Untitled Macro";
    public List<MacroStep> Steps { get; set; } = new();
}
