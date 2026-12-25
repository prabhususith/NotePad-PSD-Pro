using System.Text;
using System.Windows.Input;
using NotePadPSD.Core.Contracts;
using NotePadPSD.Editor;
using NotePadPSD.Features;
using NotePadPSD.UI.Dialogs;
using NotePadPSD.UI.Services;
using Xunit;

namespace NotePadPSD.Tests;

public class ProFeaturesTests
{
    [Fact]
    public void RegexAndJsonPath_EvaluateMatchesGroupsAndQueries()
    {
        var svc = new RegexAndJsonPathService();

        var rx = svc.EvaluateRegex("user=prabhu, id=42", @"user=(\w+), id=(\d+)", replacement: "$1#$2");
        Assert.True(rx.IsValid);
        Assert.Single(rx.Matches);
        Assert.Equal(2, rx.Matches[0].Groups.Count);
        Assert.Equal("prabhu", rx.Matches[0].Groups[0].Value);
        Assert.Equal("42", rx.Matches[0].Groups[1].Value);
        Assert.Equal("prabhu#42", rx.ReplacedText);

        var badRx = svc.EvaluateRegex("abc", "[unclosed");
        Assert.False(badRx.IsValid);

        const string json = """
        {
          "app": "NotePad PSD Pro",
          "items": [
            { "id": 1, "name": "Core" },
            { "id": 2, "name": "UI" }
          ]
        }
        """;
        var jp1 = svc.QueryJsonPath(json, "$.items[*].name");
        Assert.True(jp1.Success);
        Assert.Equal(2, jp1.Hits.Count);
        Assert.Equal("Core", jp1.Hits[0].ValueText);
        Assert.Equal("UI", jp1.Hits[1].ValueText);

        var jp2 = svc.QueryJsonPath(json, "$..id");
        Assert.True(jp2.Success);
        Assert.Equal(2, jp2.Hits.Count);
    }

    [Fact]
    public void CsvTableService_ParsesQuotedCsvAndExportsFormats()
    {
        var svc = new CsvTableService();
        const string csv = "id,name,note\n1,\"Kannan, Prabhu\",42\n2,Alice,OK\n";

        var table = svc.Parse(csv);
        Assert.Equal(',', table.Delimiter);
        Assert.Equal(3, table.Headers.Count);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("Kannan, Prabhu", table.Rows[0][1]);

        string json = svc.ToJson(table);
        Assert.Contains("\"name\": \"Kannan, Prabhu\"", json);

        string md = svc.ToMarkdownTable(table);
        Assert.Contains("| id | name | note |", md);

        string sql = svc.ToSqlInserts(table, "users");
        Assert.Contains("INSERT INTO [users] ([id], [name], [note]) VALUES (1, 'Kannan, Prabhu', 42);", sql);
    }

    [Fact]
    public void DeveloperToolsService_DecodesJwtAndConvertsTimeColorBase()
    {
        var svc = new DeveloperToolsService();

        static string B64Url(string s) =>
            Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        string token = $"{B64Url("{\"alg\":\"HS256\",\"typ\":\"JWT\"}")}.{B64Url("{\"sub\":\"psd\",\"exp\":4102444800}")}.sig";
        var jwt = svc.DecodeJwt(token);
        Assert.True(jwt.IsValid);
        Assert.Contains("\"sub\": \"psd\"", jwt.PayloadJson);
        Assert.Equal(false, jwt.IsExpired);

        var ts = svc.ConvertTimestamp("1700000000");
        Assert.True(ts.Success);
        Assert.Equal(1700000000L, ts.UnixSeconds);
        Assert.StartsWith("2023-11-14T22:13:20", ts.Iso8601Utc);

        var col = svc.ConvertColor("#007ACC");
        Assert.True(col.Success);
        Assert.Equal("rgb(0, 122, 204)", col.Rgb);
        Assert.StartsWith("hsl(", col.Hsl);

        var (dec, hex, bin, oct) = svc.ConvertNumberBase("255", 10);
        Assert.Equal("255", dec);
        Assert.Equal("0xFF", hex);
        Assert.Equal("11111111", bin);
        Assert.Equal("377", oct);
    }

    [Fact]
    public void SnippetEngineAndIndentationDetector_WorkCleanly()
    {
        var snippet = SnippetEngine.MatchTrigger("csharp", "class");
        Assert.NotNull(snippet);
        var expanded = SnippetEngine.Expand(snippet!, "    ", "\n");
        Assert.Contains("    {", expanded.ExpandedText);
        Assert.True(expanded.CaretOffset > 0);

        Assert.Equal((false, 2), IntelliSenseHelper.DetectIndentation("a:\n  b: 1\n  c: 2\n"));
        Assert.Equal((false, 4), IntelliSenseHelper.DetectIndentation("if (x)\n{\n    y();\n    z();\n}\n"));
        Assert.Equal((true, 4), IntelliSenseHelper.DetectIndentation("func main() {\n\tfmt.Println()\n\treturn\n}\n"));
    }

    [Fact]
    public void RestClientAndFuzzySearch_WorkCleanly()
    {
        var rest = new RestClientService();
        const string httpSnippet = "POST https://api.example.com/v1/items\nAuthorization: Bearer abc\nContent-Type: application/json\n\n{\"name\":\"psd\"}";
        var spec = rest.ParseHttpSnippet(httpSnippet);
        Assert.Equal("POST", spec.Method);
        Assert.Equal("https://api.example.com/v1/items", spec.Url);
        Assert.Equal("Bearer abc", spec.Headers["Authorization"]);
        Assert.Contains("\"name\":\"psd\"", spec.Body);

        var items = new[] { "src/NotePadPSD.UI/MainWindow.xaml.cs", "src/NotePadPSD.Core/IO/FileEngine.cs", "README.md" };
        var fuzzy = new FuzzyWorkspaceSearch();
        var hits = fuzzy.Search("mwcs", items, x => x);
        Assert.NotEmpty(hits);
        Assert.Equal("src/NotePadPSD.UI/MainWindow.xaml.cs", hits[0].Item);

        var pdfSvc = new PdfDocumentService();
        var missingPdf = pdfSvc.ExtractFromFile("nonexistent_file_12345.pdf");
        Assert.False(missingPdf.Success);
    }

    [Fact]
    public void Shortcuts_GotoAnything_Minimap_Print_Sftp_And_Shell_Work()
    {
        var reg = new ShortcutRegistry();
        Assert.Equal("file.save", reg.MatchGesture(Key.S, ModifierKeys.Control)?.CommandId);
        Assert.Equal("file.saveAs", reg.MatchGesture(Key.S, ModifierKeys.Control | ModifierKeys.Shift)?.CommandId);
        Assert.Equal("file.saveAll", reg.MatchGesture(Key.S, ModifierKeys.Control | ModifierKeys.Alt)?.CommandId);
        Assert.Equal("search.incremental", reg.MatchGesture(Key.I, ModifierKeys.Control | ModifierKeys.Alt)?.CommandId);
        Assert.Equal("tools.quickOpen", reg.MatchGesture(Key.P, ModifierKeys.Control)?.CommandId);

        var parsed = QuickOpenDialog.ParseGotoQuery("MainWindow@SaveTab:550");
        Assert.Equal("MainWindow", parsed.FileQuery);
        Assert.Equal("SaveTab", parsed.SymbolQuery);
        Assert.Equal(550, parsed.LineNumber);

        var bmp = PixelMinimapRenderer.Render("using System;\n// comment\npublic class App {}\n", new ThemeDefinition(), 120);
        Assert.Equal(120, bmp.PixelWidth);
        Assert.True(bmp.PixelHeight >= 120);

        var pages = DocumentPrintService.PaginateLines("line1\nline2\nline3\nline4\nline5", 2, true);
        Assert.Equal(3, pages.Count);
        Assert.Contains("1 | line1", pages[0]);

        Assert.False(SftpClientService.ValidateConnectionInfo(new SftpConnectionInfo("", 22, "u", "p"), out _));
        Assert.True(SftpClientService.ValidateConnectionInfo(new SftpConnectionInfo("host", 22, "u", "p"), out _));
        Assert.Contains("\"%1\"", ShellIntegrationService.BuildLaunchCommand(@"C:\Tools\NotePadPSD.exe"));

        Assert.True(SingleInstanceRouter.PathsShareProjectOrFolder(
            @"P:\Projects\App\src\Program.cs",
            new[] { @"P:\Projects\App\README.md" }));
        Assert.False(SingleInstanceRouter.PathsShareProjectOrFolder(
            @"P:\Projects\OtherApp\main.py",
            new[] { @"P:\Projects\App\README.md" }));
    }
}
