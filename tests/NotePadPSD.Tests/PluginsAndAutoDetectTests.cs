using NotePadPSD.Plugins;
using NotePadPSD.Syntax;
using Xunit;

namespace NotePadPSD.Tests;

public class PluginsAndAutoDetectTests
{
    private sealed class FakePluginContext : IPluginContext
    {
        private string _text;
        public string ActiveFilePath => "test.txt";
        public string? LastNotification { get; private set; }

        public FakePluginContext(string initial) => _text = initial;
        public string GetActiveText() => _text;
        public void SetActiveText(string text) => _text = text;
        public void ShowNotification(string message) => LastNotification = message;
    }

    [Fact]
    public void BuiltInPluginsPack_HasTop100Plugins_AndExecutesCleanly()
    {
        var plugins = BuiltInPluginsPack.GetAll();
        Assert.Equal(100, plugins.Count);
        Assert.Equal(100, plugins.Select(p => p.Id).Distinct().Count());

        var ctx = new FakePluginContext("{\"b\":2,\"a\":1}");
        var jsonSort = plugins.First(p => p.Id == "json.sort");
        jsonSort.Execute(ctx);
        Assert.Contains("\"a\": 1", ctx.GetActiveText());

        var md5 = plugins.First(p => p.Id == "crypto.md5");
        md5.Execute(ctx);
        Assert.StartsWith("MD5:", ctx.LastNotification);
    }

    [Fact]
    public void LanguageAutoDetector_DetectsLanguagesAndPredefinedFunctions()
    {
        Assert.Equal("csharp", LanguageAutoDetector.DetectLanguageId("using System;\nnamespace Demo { public class App {} }"));
        Assert.Equal("python", LanguageAutoDetector.DetectLanguageId("def greet(name):\n    print(name)"));
        Assert.Equal("sql", LanguageAutoDetector.DetectLanguageId("SELECT id, name FROM users WHERE active = 1;"));
        Assert.Equal("json", LanguageAutoDetector.DetectLanguageId("{\"name\": \"NotePad PSD Pro\", \"version\": 1}"));

        Assert.Contains("Console.WriteLine", LanguageAutoDetector.GetPredefinedFunctions("csharp"));
        Assert.Contains("print", LanguageAutoDetector.GetPredefinedFunctions("python"));
        Assert.Equal("Source Code", LanguageAutoDetector.GetDocumentType("csharp", "Program.cs"));
        Assert.Equal("Configuration / Data", LanguageAutoDetector.GetDocumentType("json", "config.json"));
    }
}
