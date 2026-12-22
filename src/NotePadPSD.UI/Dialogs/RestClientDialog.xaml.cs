using System.Windows;
using System.Windows.Controls;
using NotePadPSD.Features;

namespace NotePadPSD.UI.Dialogs;

public partial class RestClientDialog : Window
{
    private readonly RestClientService _service = new();
    private readonly Func<string> _getActiveText;
    private readonly Action<string, string, string> _openInNewTab;
    private bool _lastIsJson;

    public RestClientDialog(Func<string> getActiveText, Action<string, string, string> openInNewTab)
    {
        InitializeComponent();
        _getActiveText = getActiveText;
        _openInNewTab = openInNewTab;

        string active = _getActiveText();
        if (active.TrimStart().StartsWith("GET ", StringComparison.OrdinalIgnoreCase) ||
            active.TrimStart().StartsWith("POST ", StringComparison.OrdinalIgnoreCase) ||
            active.TrimStart().StartsWith("PUT ", StringComparison.OrdinalIgnoreCase) ||
            active.TrimStart().StartsWith("DELETE ", StringComparison.OrdinalIgnoreCase))
        {
            LoadFromSnippet(active);
        }
    }

    private void ParseActive_Click(object sender, RoutedEventArgs e) => LoadFromSnippet(_getActiveText());

    private void LoadFromSnippet(string text)
    {
        var spec = _service.ParseHttpSnippet(text);
        if (!string.IsNullOrWhiteSpace(spec.Url))
        {
            UrlBox.Text = spec.Url;
        }
        foreach (ComboBoxItem item in MethodBox.Items)
        {
            if (string.Equals(item.Content?.ToString(), spec.Method, StringComparison.OrdinalIgnoreCase))
            {
                MethodBox.SelectedItem = item;
                break;
            }
        }
        HeadersBox.Text = string.Join(Environment.NewLine, spec.Headers.Select(kv => $"{kv.Key}: {kv.Value}"));
        BodyBox.Text = spec.Body;
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        SendButton.IsEnabled = false;
        StatusText.Text = "Sending request...";
        try
        {
            string method = (MethodBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "GET";
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string rawLine in HeadersBox.Text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = rawLine.IndexOf(':');
                if (colon > 0)
                {
                    headers[rawLine[..colon].Trim()] = rawLine[(colon + 1)..].Trim();
                }
            }

            var req = new RestRequestSpec(method, UrlBox.Text.Trim(), headers, BodyBox.Text);
            var res = await _service.SendAsync(req);
            _lastIsJson = res.IsJson;

            if (res.Success)
            {
                ResponseBodyBox.Text = res.BodyText;
                ResponseHeadersBox.Text = res.HeadersText;
                StatusText.Text = $"HTTP {res.StatusCode} {res.ReasonPhrase} | {res.ElapsedMs} ms | {res.BodyText.Length} chars";
            }
            else
            {
                ResponseBodyBox.Text = res.ErrorMessage ?? "Request failed.";
                ResponseHeadersBox.Text = string.Empty;
                StatusText.Text = $"Error ({res.ElapsedMs} ms): {res.ErrorMessage}";
            }
        }
        finally
        {
            SendButton.IsEnabled = true;
        }
    }

    private void OpenInTab_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(ResponseBodyBox.Text))
        {
            _openInNewTab(
                _lastIsJson ? "response.json" : "response.txt",
                ResponseBodyBox.Text,
                _lastIsJson ? "json" : "plaintext");
        }
    }
}
