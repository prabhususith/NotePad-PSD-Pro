using System.Windows;
using NotePadPSD.Features;

namespace NotePadPSD.UI.Dialogs;

public partial class RegexJsonPathDialog : Window
{
    private readonly RegexAndJsonPathService _service = new();
    private readonly Func<string> _getActiveText;
    private string _lastReplaced = string.Empty;

    public RegexJsonPathDialog(Func<string> getActiveText)
    {
        InitializeComponent();
        _getActiveText = getActiveText;

        var presets = new List<string> { "-- Presets --" };
        presets.AddRange(RegexAndJsonPathService.RegexPresets.Keys);
        RegexPresetBox.ItemsSource = presets;
        RegexPresetBox.SelectedIndex = 0;

        string initial = _getActiveText();
        RegexInputBox.Text = initial.Length > 250_000 ? initial[..250_000] : initial;
        EvaluateRegex();
        EvaluateJsonPath();
    }

    private void LoadActiveDoc_Click(object sender, RoutedEventArgs e)
    {
        string text = _getActiveText();
        RegexInputBox.Text = text.Length > 250_000 ? text[..250_000] : text;
    }

    private void RegexPresetBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (RegexPresetBox.SelectedItem is string key && RegexAndJsonPathService.RegexPresets.TryGetValue(key, out string? pattern))
        {
            RegexPatternBox.Text = pattern;
        }
    }

    private void RegexInputs_Changed(object sender, RoutedEventArgs e) => EvaluateRegex();

    private void EvaluateRegex()
    {
        if (RegexInputBox is null || RegexPatternBox is null)
            return;

        var res = _service.EvaluateRegex(
            RegexInputBox.Text,
            RegexPatternBox.Text,
            RegexIgnoreCaseCheck.IsChecked == true,
            RegexMultilineCheck.IsChecked == true,
            RegexReplaceBox.Text);

        _lastReplaced = res.ReplacedText;

        if (!res.IsValid)
        {
            RegexMatchesList.ItemsSource = null;
            RegexStatusText.Text = $"Regex Error: {res.ErrorMessage}";
            return;
        }

        var lines = res.Matches.Take(500).Select((m, idx) =>
        {
            string grpSummary = m.Groups.Count > 0
                ? " | Groups: " + string.Join(", ", m.Groups.Select(g => $"[{g.Name}]={g.Value}"))
                : string.Empty;
            return $"#{idx + 1} @{m.Index} ({m.Length} chars): {m.Value}{grpSummary}";
        }).ToList();

        RegexMatchesList.ItemsSource = lines;
        RegexStatusText.Text = $"Matches: {res.Matches.Count}";
    }

    private void CopyRegexReplaced_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_lastReplaced);
        RegexStatusText.Text = "Replaced output copied to clipboard.";
    }

    private void JsonPathBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => EvaluateJsonPath();

    private void RefreshJsonPath_Click(object sender, RoutedEventArgs e) => EvaluateJsonPath();

    private void EvaluateJsonPath()
    {
        if (JsonPathBox is null || JsonPathResultsList is null)
            return;

        var res = _service.QueryJsonPath(_getActiveText(), JsonPathBox.Text);
        if (!res.Success)
        {
            JsonPathResultsList.ItemsSource = null;
            JsonPathStatusText.Text = $"JSONPath Error: {res.ErrorMessage}";
            return;
        }

        JsonPathResultsList.ItemsSource = res.Hits.Take(500).Select(h => $"{h.Path} [{h.ValueKind}] = {h.ValueText}").ToList();
        JsonPathStatusText.Text = $"Hits: {res.Hits.Count}";
    }
}
