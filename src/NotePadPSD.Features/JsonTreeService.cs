using System.Text.Json;

namespace NotePadPSD.Features;

/// <summary>
/// Identifies the JSON value kind for a tree node.
/// </summary>
public enum JsonNodeKind
{
    Object,
    Array,
    String,
    Number,
    Boolean,
    Null
}

/// <summary>
/// Represents a single node in a parsed JSON hierarchy.
/// </summary>
public sealed record JsonTreeNode(
    string Key,
    string ValuePreview,
    JsonNodeKind NodeKind,
    IReadOnlyList<JsonTreeNode> Children);

/// <summary>
/// Parses JSON text into a recursive tree structure using System.Text.Json.JsonDocument.
/// </summary>
public sealed class JsonTreeService
{
    private const int MaxStringPreviewLength = 200;

    /// <summary>
    /// Parses a JSON string into a recursive <see cref="JsonTreeNode"/> hierarchy.
    /// </summary>
    public JsonTreeNode Parse(string json, string rootKey = "$")
    {
        ArgumentNullException.ThrowIfNull(json);

        var options = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        using var document = JsonDocument.Parse(json, options);
        return BuildNode(rootKey, document.RootElement);
    }

    /// <summary>
    /// Attempts to parse a JSON string without throwing on syntax errors.
    /// </summary>
    public bool TryParse(
        string? json,
        out JsonTreeNode? root,
        out string? errorMessage,
        string rootKey = "$")
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            root = null;
            errorMessage = "JSON input is empty.";
            return false;
        }

        try
        {
            root = Parse(json, rootKey);
            errorMessage = null;
            return true;
        }
        catch (JsonException ex)
        {
            root = null;
            errorMessage = ex.Message;
            return false;
        }
    }

    private static JsonTreeNode BuildNode(string key, JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Object => BuildObjectNode(key, element),
            JsonValueKind.Array => BuildArrayNode(key, element),
            JsonValueKind.String => new JsonTreeNode(key, FormatStringPreview(element.GetString()), JsonNodeKind.String, Array.Empty<JsonTreeNode>()),
            JsonValueKind.Number => new JsonTreeNode(key, element.GetRawText(), JsonNodeKind.Number, Array.Empty<JsonTreeNode>()),
            JsonValueKind.True => new JsonTreeNode(key, "true", JsonNodeKind.Boolean, Array.Empty<JsonTreeNode>()),
            JsonValueKind.False => new JsonTreeNode(key, "false", JsonNodeKind.Boolean, Array.Empty<JsonTreeNode>()),
            _ => new JsonTreeNode(key, "null", JsonNodeKind.Null, Array.Empty<JsonTreeNode>())
        };
    }

    private static JsonTreeNode BuildObjectNode(string key, JsonElement element)
    {
        var children = new List<JsonTreeNode>();
        foreach (var property in element.EnumerateObject())
        {
            children.Add(BuildNode(property.Name, property.Value));
        }

        var preview = children.Count == 1
            ? "{ 1 property }"
            : $"{{ {children.Count} properties }}";

        return new JsonTreeNode(key, preview, JsonNodeKind.Object, children);
    }

    private static JsonTreeNode BuildArrayNode(string key, JsonElement element)
    {
        var children = new List<JsonTreeNode>();
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            children.Add(BuildNode($"[{index}]", item));
            index++;
        }

        var preview = children.Count == 1
            ? "[ 1 item ]"
            : $"[ {children.Count} items ]";

        return new JsonTreeNode(key, preview, JsonNodeKind.Array, children);
    }

    private static string FormatStringPreview(string? value)
    {
        if (value is null)
        {
            return "null";
        }

        if (value.Length <= MaxStringPreviewLength)
        {
            return $"\"{value}\"";
        }

        return $"\"{value[..MaxStringPreviewLength]}...\"";
    }
}
