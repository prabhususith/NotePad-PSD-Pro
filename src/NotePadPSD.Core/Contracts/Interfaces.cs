using System.Text;

namespace NotePadPSD.Core.Contracts;

public interface IFileEngine
{
    Task<DocumentLoadResult> OpenFileAsync(string path, Encoding? overrideEncoding = null, CancellationToken ct = default);
    Task SaveFileAsync(string path, string content, Encoding encoding, EolMode eol, CancellationToken ct = default);
    (Encoding Encoding, EolMode Eol) DetectEncodingAndEol(ReadOnlySpan<byte> sample);
    string ConvertEol(string text, EolMode target);
    DocumentSummary GetSummary(string text, long byteCount);
}

public interface ISearchEngine
{
    IReadOnlyList<SearchMatch> Search(string text, SearchOptions options);
    ReplaceResult ReplaceAll(string text, SearchOptions options, string replacement);
    Task<IReadOnlyList<FileSearchHit>> FindInFilesAsync(
        string rootDir,
        string fileFilter,
        SearchOptions options,
        IProgress<string>? progress = null,
        CancellationToken ct = default);
    string UnescapeExtended(string pattern);
}

public interface IFormatterService
{
    FormatResult BeautifyJson(string json, JsonFormatOptions options);
    FormatResult MinifyJson(string json, bool stripComments = true);
    JsonValidationResult ValidateJson(string json);
    string EscapeJsonString(string input);
    string UnescapeJsonString(string input);
    FormatResult PrettifyCode(string code, string languageId, PrettierOptions options);
    bool IsLanguageSupported(string languageId);
}

public interface IThemeRegistry
{
    Task<IReadOnlyList<ThemeIndexEntry>> LoadIndexAsync(string themesRoot, CancellationToken ct = default);
    Task<ThemeDefinition?> GetThemeAsync(string themeId, CancellationToken ct = default);
    Task SaveCustomThemeAsync(ThemeDefinition theme, string customThemesDir, CancellationToken ct = default);
    ThemeDefinition ImportNotepadPlusPlusXml(string xmlContent, string name);
    string ExportToNotepadPlusPlusXml(ThemeDefinition theme);
    IReadOnlyList<ThemeIndexEntry> SearchThemes(string? query, string? category);
}

public interface ISyntaxRegistry
{
    Task<IReadOnlyList<LanguageDefinition>> LoadLanguagesAsync(string languagesRoot, CancellationToken ct = default);
    LanguageDefinition? GetById(string id);
    LanguageDefinition? DetectByExtension(string filePath);
    LanguageDefinition ImportUdlXml(string xmlContent);
}

public interface IMacroTarget
{
    void InsertText(string text);
    void ExecuteEditorCommand(string commandName, string? argument = null);
    bool MoveToNextLine();
    bool IsAtEndOfFile { get; }
}

public interface IMacroEngine
{
    bool IsRecording { get; }
    void StartRecording();
    MacroDefinition StopRecording(string name = "Recorded Macro");
    void RecordStep(MacroStep step);
    Task PlayAsync(MacroDefinition macro, IMacroTarget target, int repeatCount = 1, bool untilEof = false, CancellationToken ct = default);
    Task SaveMacroAsync(MacroDefinition macro, string path, CancellationToken ct = default);
    Task<MacroDefinition> LoadMacroAsync(string path, CancellationToken ct = default);
}
