using System.IO;
using NotePadPSD.Core.Contracts;
using NotePadPSD.Core.Formatting;
using NotePadPSD.Syntax;
using Xunit;

namespace NotePadPSD.Tests;

public sealed class FormatterAndAssetsTests : IDisposable
{
    private readonly string _tempRoot;

    public FormatterAndAssetsTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "NotePadPSD_FormatterAssetsTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    private static string ResolveSharedPath(string subfolder)
    {
        return Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "shared", subfolder));
    }

    [Fact]
    public void JsonBeautifier_Supports2Space4SpaceTabSortKeysJsoncAndMinify()
    {
        var formatter = new FormatterService();
        const string input = "{\"z\":1,\"a\":{\"y\":2,\"x\":3}}";

        FormatResult twoSpace = formatter.BeautifyJson(input, new JsonFormatOptions(IndentSize: 2));
        Assert.True(twoSpace.Success);
        Assert.Contains("\n  \"z\": 1,", twoSpace.FormattedText);

        FormatResult fourSpace = formatter.BeautifyJson(input, new JsonFormatOptions(IndentSize: 4));
        Assert.True(fourSpace.Success);
        Assert.Contains("\n    \"z\": 1,", fourSpace.FormattedText);

        FormatResult tabbed = formatter.BeautifyJson(input, new JsonFormatOptions(UseTabs: true));
        Assert.True(tabbed.Success);
        Assert.Contains("\n\t\"z\": 1,", tabbed.FormattedText);

        FormatResult sorted = formatter.BeautifyJson(input, new JsonFormatOptions(IndentSize: 2, SortKeys: true));
        Assert.True(sorted.Success);
        int aIdx = sorted.FormattedText.IndexOf("\"a\"", StringComparison.Ordinal);
        int zIdx = sorted.FormattedText.IndexOf("\"z\"", StringComparison.Ordinal);
        int xIdx = sorted.FormattedText.IndexOf("\"x\"", StringComparison.Ordinal);
        int yIdx = sorted.FormattedText.IndexOf("\"y\"", StringComparison.Ordinal);
        Assert.True(aIdx < zIdx);
        Assert.True(xIdx < yIdx);

        const string jsonc = "{\n  // line comment\n  \"k\": /* block */ \"v\",\n}";
        FormatResult stripped = formatter.BeautifyJson(jsonc, new JsonFormatOptions(StripComments: true));
        Assert.True(stripped.Success);
        Assert.DoesNotContain("line comment", stripped.FormattedText);
        Assert.DoesNotContain("block", stripped.FormattedText);

        FormatResult minified = formatter.MinifyJson(jsonc, stripComments: true);
        Assert.True(minified.Success);
        Assert.Equal("{\"k\":\"v\"}", minified.FormattedText);
    }

    [Fact]
    public void JsonBeautifier_EscapeUnescapeAndInvalidJsonLineColumnReporting()
    {
        var formatter = new FormatterService();

        const string raw = "Line1\nLine2\t\"Quoted\"\\Slash";
        string escaped = formatter.EscapeJsonString(raw);
        Assert.Equal(@"Line1\nLine2\t\u0022Quoted\u0022\\Slash", escaped);
        Assert.Equal(raw, formatter.UnescapeJsonString(escaped));

        const string invalidJson = "{\n  \"ok\": 1,\n  \"bad\": \n}";
        FormatResult beautifyErr = formatter.BeautifyJson(invalidJson, new JsonFormatOptions());
        Assert.False(beautifyErr.Success);
        Assert.True(beautifyErr.ErrorLine >= 3);
        Assert.True(beautifyErr.ErrorColumn >= 1);
        Assert.False(string.IsNullOrWhiteSpace(beautifyErr.ErrorMessage));

        JsonValidationResult validation = formatter.ValidateJson(invalidJson);
        Assert.False(validation.IsValid);
        Assert.True(validation.ErrorLine >= 3);
        Assert.True(validation.ErrorColumn >= 1);
    }

    [Theory]
    [InlineData("csharp", "public class Foo{public void Bar(){int x=1;}}")]
    [InlineData("javascript", "function greet(name){const msg=\"hi\";return msg+name;}")]
    [InlineData("typescript", "interface User{id:number;}function getId(u:User):number{return u.id;}")]
    [InlineData("xml", "<root><item id=\"1\">value</item></root>")]
    [InlineData("html", "<html><body><div class=\"box\"><p>Hello</p></div></body></html>")]
    [InlineData("css", "body{color:#fff;margin:0;}")]
    [InlineData("sql", "select id, name from users where active = 1 order by name")]
    [InlineData("yaml", "name: app\nitems:\n  - one\n  - two")]
    [InlineData("python", "def greet(name):\n    return f'hello {name}'\n")]
    [InlineData("markdown", "# Title\n\nParagraph   with   text\n")]
    public void CodePrettier_RoundTripsSupportedLanguages(string languageId, string source)
    {
        var formatter = new FormatterService();
        Assert.True(formatter.IsLanguageSupported(languageId));

        var options = new PrettierOptions(IndentSize: 2, UseTabs: false);
        FormatResult first = formatter.PrettifyCode(source, languageId, options);
        Assert.True(first.Success, $"First pass failed for {languageId}: {first.ErrorMessage}");
        Assert.False(string.IsNullOrWhiteSpace(first.FormattedText));

        FormatResult second = formatter.PrettifyCode(first.FormattedText, languageId, options);
        Assert.True(second.Success, $"Second pass failed for {languageId}: {second.ErrorMessage}");
        Assert.Equal(first.FormattedText, second.FormattedText);
    }

    [Fact]
    public async Task ThemeRegistry_LoadsAllSharedThemesAndSupportsSearchCustomAndXmlRoundTrip()
    {
        string themesRoot = ResolveSharedPath("themes");
        var registry = new ThemeRegistry();

        IReadOnlyList<ThemeIndexEntry> index = await registry.LoadIndexAsync(themesRoot);
        Assert.True(index.Count >= 1000, $"Expected 1000+ themes, found {index.Count}.");

        foreach (ThemeIndexEntry entry in index)
        {
            ThemeDefinition? theme = await registry.GetThemeAsync(entry.Id);
            Assert.NotNull(theme);
            Assert.False(string.IsNullOrWhiteSpace(theme!.Id));
            Assert.False(string.IsNullOrWhiteSpace(theme.Name));
            Assert.NotNull(theme.Ui);
            Assert.NotNull(theme.Tokens);
        }

        IReadOnlyList<ThemeIndexEntry> darkResults = registry.SearchThemes(null, "Dark");
        Assert.NotEmpty(darkResults);
        Assert.All(darkResults, t => Assert.Equal("Dark", t.Category, ignoreCase: true));

        IReadOnlyList<ThemeIndexEntry> queryResults = registry.SearchThemes("monokai", "All");
        Assert.NotEmpty(queryResults);

        var customTheme = new ThemeDefinition
        {
            Id = "test-custom-theme",
            Name = "Test Custom Theme",
            Category = "Custom",
            IsDark = true,
            FontFamily = "Cascadia Code",
            FontSize = 13
        };

        string customDir = Path.Combine(_tempRoot, "custom_themes");
        await registry.SaveCustomThemeAsync(customTheme, customDir);
        ThemeDefinition? loadedCustom = await registry.GetThemeAsync("test-custom-theme");
        Assert.NotNull(loadedCustom);
        Assert.Equal("Test Custom Theme", loadedCustom!.Name);

        string exportedXml = registry.ExportToNotepadPlusPlusXml(customTheme);
        Assert.Contains("<NotepadPlus>", exportedXml);
        ThemeDefinition imported = registry.ImportNotepadPlusPlusXml(exportedXml, "Imported Custom");
        Assert.Equal("Imported Custom", imported.Name);
        Assert.Equal(customTheme.Ui.WindowBackground, imported.Ui.WindowBackground);
        Assert.Equal(customTheme.Tokens.Keyword, imported.Tokens.Keyword);
    }

    [Fact]
    public async Task SyntaxRegistry_LoadsAllSharedLanguagesDetectsExtensionsAndExtractsFunctions()
    {
        string languagesRoot = ResolveSharedPath("languages");
        var registry = new SyntaxRegistry();

        IReadOnlyList<LanguageDefinition> languages = await registry.LoadLanguagesAsync(languagesRoot);
        Assert.True(languages.Count >= 80, $"Expected 80+ languages, found {languages.Count}.");

        LanguageDefinition? csharp = registry.DetectByExtension("Program.cs");
        Assert.NotNull(csharp);
        Assert.Equal("csharp", csharp!.Id);

        LanguageDefinition? python = registry.DetectByExtension("script.py");
        Assert.NotNull(python);
        Assert.Equal("python", python!.Id);

        LanguageDefinition? json = registry.DetectByExtension("config.json");
        Assert.NotNull(json);
        Assert.Equal("json", json!.Id);

        const string csCode = """
            namespace Demo;
            public class Calculator
            {
                public int Add(int a, int b) => a + b;
                private static async Task<string> FetchAsync() => "";
            }
            """;

        IReadOnlyList<(string Name, int LineNumber)> csFuncs = registry.ExtractFunctions(csCode, csharp);
        Assert.Equal(2, csFuncs.Count);
        Assert.Equal("Add", csFuncs[0].Name);
        Assert.Equal(4, csFuncs[0].LineNumber);
        Assert.Equal("FetchAsync", csFuncs[1].Name);
        Assert.Equal(5, csFuncs[1].LineNumber);

        const string pyCode = """
            def helper(x):
                return x * 2
            # async helper
            async def fetch_data(url):
                return url
            """;

        IReadOnlyList<(string Name, int LineNumber)> pyFuncs = registry.ExtractFunctions(pyCode, python);
        Assert.Equal(2, pyFuncs.Count);
        Assert.Equal("helper", pyFuncs[0].Name);
        Assert.Equal(1, pyFuncs[0].LineNumber);
        Assert.Equal("fetch_data", pyFuncs[1].Name);
        Assert.Equal(4, pyFuncs[1].LineNumber);
    }
}
