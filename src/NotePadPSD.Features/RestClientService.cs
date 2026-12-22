using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace NotePadPSD.Features;

public sealed record RestRequestSpec(
    string Method,
    string Url,
    Dictionary<string, string> Headers,
    string Body);

public sealed record RestResponseResult(
    bool Success,
    int StatusCode,
    string ReasonPhrase,
    long ElapsedMs,
    string HeadersText,
    string BodyText,
    bool IsJson,
    string? ErrorMessage);

/// <summary>
/// Parses .http / .rest request snippets and executes HTTP requests with JSON pretty-printing.
/// </summary>
public sealed class RestClientService
{
    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    private static readonly JsonSerializerOptions IndentedJsonOptions = new()
    {
        WriteIndented = true
    };

    public RestRequestSpec ParseHttpSnippet(string text)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text))
        {
            return new RestRequestSpec("GET", string.Empty, headers, string.Empty);
        }

        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int index = 0;

        string method = "GET";
        string url = string.Empty;

        while (index < lines.Length)
        {
            string line = lines[index].Trim();
            index++;

            if (string.IsNullOrEmpty(line) || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                method = parts[0].ToUpperInvariant();
                url = parts[1];
            }
            else if (parts.Length == 1)
            {
                url = parts[0];
            }

            break;
        }

        while (index < lines.Length)
        {
            string rawLine = lines[index];
            string trimmed = rawLine.Trim();
            index++;

            if (string.IsNullOrEmpty(trimmed))
            {
                break;
            }

            if (trimmed.StartsWith("###", StringComparison.Ordinal))
            {
                return new RestRequestSpec(method, url, headers, string.Empty);
            }

            if (trimmed.StartsWith('#') || trimmed.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            int colonIdx = rawLine.IndexOf(':');
            if (colonIdx > 0)
            {
                string key = rawLine[..colonIdx].Trim();
                string value = rawLine[(colonIdx + 1)..].Trim();
                if (!string.IsNullOrEmpty(key))
                {
                    headers[key] = value;
                }
            }
        }

        var bodyLines = new List<string>();
        while (index < lines.Length)
        {
            string line = lines[index];
            if (line.TrimStart().StartsWith("###", StringComparison.Ordinal))
            {
                break;
            }

            bodyLines.Add(line);
            index++;
        }

        string body = string.Join(Environment.NewLine, bodyLines).TrimEnd();
        return new RestRequestSpec(method, url, headers, body);
    }

    public async Task<RestResponseResult> SendAsync(RestRequestSpec req, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(req);

        if (string.IsNullOrWhiteSpace(req.Url) ||
            !Uri.TryCreate(req.Url.Trim(), UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return new RestResponseResult(
                false,
                0,
                string.Empty,
                0,
                string.Empty,
                string.Empty,
                false,
                "Invalid or missing HTTP/HTTPS request URL.");
        }

        string methodName = string.IsNullOrWhiteSpace(req.Method)
            ? "GET"
            : req.Method.Trim().ToUpperInvariant();

        using var request = new HttpRequestMessage(new HttpMethod(methodName), uri);

        bool hasBody = !string.IsNullOrEmpty(req.Body);
        if (hasBody)
        {
            string mediaType = ResolveMediaType(req.Headers, req.Body);
            request.Content = new StringContent(req.Body, Encoding.UTF8, mediaType);
        }

        if (req.Headers is not null)
        {
            foreach (var kvp in req.Headers)
            {
                if (string.IsNullOrWhiteSpace(kvp.Key))
                {
                    continue;
                }

                if (kvp.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                {
                    if (request.Content is not null && MediaTypeHeaderValue.TryParse(kvp.Value, out var parsedMediaType))
                    {
                        request.Content.Headers.ContentType = parsedMediaType;
                    }

                    continue;
                }

                if (!request.Headers.TryAddWithoutValidation(kvp.Key, kvp.Value) && request.Content is not null)
                {
                    request.Content.Headers.TryAddWithoutValidation(kvp.Key, kvp.Value);
                }
            }
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using HttpResponseMessage response = await SharedHttpClient.SendAsync(request, ct).ConfigureAwait(false);
            string rawBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            sw.Stop();

            string headersText = FormatResponseHeaders(response);
            (string formattedBody, bool isJson) = TryPrettyPrintJson(rawBody);

            return new RestResponseResult(
                true,
                (int)response.StatusCode,
                response.ReasonPhrase ?? string.Empty,
                sw.ElapsedMilliseconds,
                headersText,
                formattedBody,
                isJson,
                null);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new RestResponseResult(
                false,
                0,
                string.Empty,
                sw.ElapsedMilliseconds,
                string.Empty,
                string.Empty,
                false,
                ex.Message);
        }
    }

    private static string ResolveMediaType(Dictionary<string, string>? headers, string body)
    {
        if (headers is not null && headers.TryGetValue("Content-Type", out string? contentType) && !string.IsNullOrWhiteSpace(contentType))
        {
            int semiIdx = contentType.IndexOf(';');
            return (semiIdx >= 0 ? contentType[..semiIdx] : contentType).Trim();
        }

        string trimmed = body.TrimStart();
        return trimmed.StartsWith('{') || trimmed.StartsWith('[')
            ? "application/json"
            : "text/plain";
    }

    private static string FormatResponseHeaders(HttpResponseMessage response)
    {
        var sb = new StringBuilder();
        AppendHeaders(sb, response.Headers);
        AppendHeaders(sb, response.Content.Headers);
        return sb.ToString().TrimEnd();
    }

    private static void AppendHeaders(StringBuilder sb, HttpHeaders headers)
    {
        foreach (var header in headers)
        {
            sb.Append(header.Key)
              .Append(": ")
              .AppendLine(string.Join(", ", header.Value));
        }
    }

    private static (string BodyText, bool IsJson) TryPrettyPrintJson(string rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return (rawBody, false);
        }

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            string pretty = JsonSerializer.Serialize(doc.RootElement, IndentedJsonOptions);
            return (pretty, true);
        }
        catch (JsonException)
        {
            return (rawBody, false);
        }
    }
}
