using System.Text.Json;
using System.Xml.Linq;
using NotePadPSD.Features;
using Xunit;

namespace NotePadPSD.Tests;

public sealed class AnalyticsAndConverterTests
{
    private readonly DataConverterAndAnalyticsService _service = new();

    [Fact]
    public void AnalyzeDocument_EmptyText_ReturnsZeros()
    {
        DocumentAnalyticsResult result = _service.AnalyzeDocument(string.Empty);

        Assert.Equal(0, result.Lines);
        Assert.Equal(0, result.NonEmptyLines);
        Assert.Equal(0, result.Words);
        Assert.Equal(0, result.UniqueWords);
        Assert.Equal(0, result.Characters);
        Assert.Equal(0, result.Bytes);
        Assert.Equal(0, result.LongestLineLength);
        Assert.Equal(0.0, result.AverageLineLength);
        Assert.Equal(0.0, result.ReadingTimeMinutes);
        Assert.Equal(0.0, result.ShannonEntropyBits);
        Assert.Empty(result.TopWords);
    }

    [Fact]
    public void AnalyzeDocument_ComputesAllMetricsInSinglePass()
    {
        const string text = "Hello world hello\r\n   \r\nCode code code test";

        DocumentAnalyticsResult result = _service.AnalyzeDocument(text);

        Assert.Equal(3, result.Lines);
        Assert.Equal(2, result.NonEmptyLines);
        Assert.Equal(7, result.Words);
        Assert.Equal(4, result.UniqueWords);
        Assert.Equal(text.Length, result.Characters);
        Assert.Equal(text.Length, result.Bytes);
        Assert.Equal(19, result.LongestLineLength);
        Assert.Equal((17 + 3 + 19) / 3.0, result.AverageLineLength, precision: 6);
        Assert.Equal(7 / 200.0, result.ReadingTimeMinutes, precision: 6);
        Assert.True(result.ShannonEntropyBits > 0.0);

        Assert.Equal("code", result.TopWords[0].Word, ignoreCase: true);
        Assert.Equal(3, result.TopWords[0].Count);
        Assert.Equal("hello", result.TopWords[1].Word, ignoreCase: true);
        Assert.Equal(2, result.TopWords[1].Count);
    }

    [Fact]
    public void AnalyzeDocument_UniformSingleChar_HasZeroEntropy()
    {
        DocumentAnalyticsResult result = _service.AnalyzeDocument("aaaa");

        Assert.Equal(1, result.Lines);
        Assert.Equal(1, result.NonEmptyLines);
        Assert.Equal(1, result.Words);
        Assert.Equal(1, result.UniqueWords);
        Assert.Equal(0.0, result.ShannonEntropyBits, precision: 8);
    }

    [Fact]
    public void JsonToXml_ConvertsObjectAndArrayPrettyPrinted()
    {
        const string json = """
        {
          "user": {
            "name": "Alice",
            "age": 30,
            "active": true
          },
          "tags": ["dev", "admin"]
        }
        """;

        string xml = _service.JsonToXml(json, "Profile");

        Assert.Contains("\n", xml);
        XDocument doc = XDocument.Parse(xml);
        Assert.Equal("Profile", doc.Root?.Name.LocalName);
        Assert.Equal("Alice", doc.Root?.Element("user")?.Element("name")?.Value);
        Assert.Equal("30", doc.Root?.Element("user")?.Element("age")?.Value);
        Assert.Equal("true", doc.Root?.Element("user")?.Element("active")?.Value);
        List<string> tags = doc.Root!.Element("tags")!.Elements("Item").Select(e => e.Value).ToList();
        Assert.Equal(new[] { "dev", "admin" }, tags);
    }

    [Fact]
    public void XmlToJson_ConvertsElementsAttributesAndArrays()
    {
        const string xml = """
        <Catalog version="1.0">
          <Book id="1">Dune</Book>
          <Book id="2">Foundation</Book>
        </Catalog>
        """;

        string json = _service.XmlToJson(xml);

        Assert.Contains("\n", json);
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement catalog = doc.RootElement.GetProperty("Catalog");
        Assert.Equal("1.0", catalog.GetProperty("@version").GetString());

        JsonElement books = catalog.GetProperty("Book");
        Assert.Equal(JsonValueKind.Array, books.ValueKind);
        Assert.Equal(2, books.GetArrayLength());
        Assert.Equal("Dune", books[0].GetProperty("#text").GetString());
        Assert.Equal("2", books[1].GetProperty("@id").GetString());
    }

    [Fact]
    public void JsonToYaml_And_YamlToJson_RoundTripComplexStructures()
    {
        const string json = """
        {
          "service": "NotePadPSD",
          "version": 2,
          "enabled": true,
          "nothing": null,
          "codeString": "true",
          "nested": {
            "port": 8080,
            "hosts": ["localhost", "127.0.0.1"]
          },
          "items": [
            { "id": 1, "label": "first" },
            { "id": 2, "label": "second: item" }
          ]
        }
        """;

        string yaml = _service.JsonToYaml(json);
        Assert.Contains("service: NotePadPSD", yaml);
        Assert.Contains("enabled: true", yaml);
        Assert.Contains("codeString: \"true\"", yaml);
        Assert.Contains("- localhost", yaml);

        string roundTrippedJson = _service.YamlToJson(yaml);
        using JsonDocument original = JsonDocument.Parse(json);
        using JsonDocument roundTripped = JsonDocument.Parse(roundTrippedJson);

        Assert.Equal("NotePadPSD", roundTripped.RootElement.GetProperty("service").GetString());
        Assert.Equal(2, roundTripped.RootElement.GetProperty("version").GetInt32());
        Assert.True(roundTripped.RootElement.GetProperty("enabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, roundTripped.RootElement.GetProperty("nothing").ValueKind);
        Assert.Equal(JsonValueKind.String, roundTripped.RootElement.GetProperty("codeString").ValueKind);
        Assert.Equal("true", roundTripped.RootElement.GetProperty("codeString").GetString());

        JsonElement hosts = roundTripped.RootElement.GetProperty("nested").GetProperty("hosts");
        Assert.Equal("localhost", hosts[0].GetString());
        Assert.Equal("127.0.0.1", hosts[1].GetString());

        JsonElement items = roundTripped.RootElement.GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal(1, items[0].GetProperty("id").GetInt32());
        Assert.Equal("second: item", items[1].GetProperty("label").GetString());
    }

    [Fact]
    public void YamlToJson_IgnoresCommentsAndHandlesDocumentMarkers()
    {
        const string yaml = """
        ---
        # Top-level comment
        name: app # inline comment
        tags:
          - alpha
          - beta
        ...
        """;

        string json = _service.YamlToJson(yaml);
        using JsonDocument doc = JsonDocument.Parse(json);
        Assert.Equal("app", doc.RootElement.GetProperty("name").GetString());
        Assert.Equal("alpha", doc.RootElement.GetProperty("tags")[0].GetString());
        Assert.Equal("beta", doc.RootElement.GetProperty("tags")[1].GetString());
    }

    [Fact]
    public void EvaluateXPath_EvaluatesNodesAttributesAndScalarFunctions()
    {
        const string xml = """
        <Library>
          <Book category="scifi">Dune</Book>
          <Book category="fantasy">Mistborn</Book>
          <Book category="scifi">Hyperion</Book>
        </Library>
        """;

        var scifiResult = _service.EvaluateXPath(xml, "//Book[@category='scifi']");
        Assert.True(scifiResult.Success);
        Assert.Null(scifiResult.ErrorMessage);
        Assert.Equal(new[] { "Dune", "Hyperion" }, scifiResult.Results);

        var countResult = _service.EvaluateXPath(xml, "count(//Book)");
        Assert.True(countResult.Success);
        Assert.Equal(new[] { "3" }, countResult.Results);

        var attrResult = _service.EvaluateXPath(xml, "//Book[2]/@category");
        Assert.True(attrResult.Success);
        Assert.Equal(new[] { "fantasy" }, attrResult.Results);
    }

    [Fact]
    public void EvaluateXPath_InvalidInputs_ReturnsFailureWithErrorMessage()
    {
        var badXPath = _service.EvaluateXPath("<Root />", "//[invalid");
        Assert.False(badXPath.Success);
        Assert.False(string.IsNullOrWhiteSpace(badXPath.ErrorMessage));
        Assert.Empty(badXPath.Results);

        var badXml = _service.EvaluateXPath("<Root>", "//Root");
        Assert.False(badXml.Success);
        Assert.False(string.IsNullOrWhiteSpace(badXml.ErrorMessage));
        Assert.Empty(badXml.Results);
    }
}
