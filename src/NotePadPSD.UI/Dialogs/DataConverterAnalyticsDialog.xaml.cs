using System.Globalization;
using System.Windows;
using NotePadPSD.Features;

namespace NotePadPSD.UI.Dialogs;

public partial class DataConverterAnalyticsDialog : Window
{
    private readonly DataConverterAndAnalyticsService _service = new();
    private readonly Func<string> _getActiveText;
    private readonly Action<string, string, string> _openInNewTab;

    private string _outputTitle = "Converted Output.txt";
    private string _outputLanguageId = "plaintext";

    public DataConverterAnalyticsDialog(
        Func<string> getActiveText,
        Action<string, string, string> openInNewTab)
    {
        InitializeComponent();
        _getActiveText = getActiveText ?? throw new ArgumentNullException(nameof(getActiveText));
        _openInNewTab = openInNewTab ?? throw new ArgumentNullException(nameof(openInNewTab));

        RefreshAnalytics();
    }

    private void JsonToXml_Click(object sender, RoutedEventArgs e)
    {
        RunConversion("Converted.xml", "xml", text => _service.JsonToXml(text));
    }

    private void XmlToJson_Click(object sender, RoutedEventArgs e)
    {
        RunConversion("Converted.json", "json", text => _service.XmlToJson(text));
    }

    private void JsonToYaml_Click(object sender, RoutedEventArgs e)
    {
        RunConversion("Converted.yaml", "yaml", text => _service.JsonToYaml(text));
    }

    private void YamlToJson_Click(object sender, RoutedEventArgs e)
    {
        RunConversion("Converted.json", "json", text => _service.YamlToJson(text));
    }

    private void RunConversion(string title, string languageId, Func<string, string> converter)
    {
        try
        {
            string result = converter(_getActiveText());
            OutputBox.Text = result;
            _outputTitle = title;
            _outputLanguageId = languageId;
            ConverterStatusText.Text = $"Converted successfully ({result.Length:N0} chars).";
        }
        catch (Exception ex)
        {
            ConverterStatusText.Text = $"Conversion Error: {ex.Message}";
        }
    }

    private void EvaluateXPath_Click(object sender, RoutedEventArgs e)
    {
        var result = _service.EvaluateXPath(_getActiveText(), XPathBox.Text);
        if (!result.Success)
        {
            ConverterStatusText.Text = $"XPath Error: {result.ErrorMessage}";
            return;
        }

        OutputBox.Text = string.Join(Environment.NewLine, result.Results);
        _outputTitle = "XPath Results.txt";
        _outputLanguageId = "plaintext";
        ConverterStatusText.Text = $"XPath matched {result.Results.Count} result(s).";
    }

    private void OpenOutputInNewTab_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(OutputBox.Text))
        {
            ConverterStatusText.Text = "No output to open in a new tab.";
            return;
        }

        _openInNewTab(_outputTitle, OutputBox.Text, _outputLanguageId);
        ConverterStatusText.Text = $"Opened output in new tab '{_outputTitle}'.";
    }

    private void RefreshAnalytics_Click(object sender, RoutedEventArgs e)
    {
        RefreshAnalytics();
    }

    private void RefreshAnalytics()
    {
        DocumentAnalyticsResult res = _service.AnalyzeDocument(_getActiveText());

        LinesText.Text = res.Lines.ToString("N0", CultureInfo.InvariantCulture);
        NonEmptyLinesText.Text = res.NonEmptyLines.ToString("N0", CultureInfo.InvariantCulture);
        WordsText.Text = res.Words.ToString("N0", CultureInfo.InvariantCulture);
        UniqueWordsText.Text = res.UniqueWords.ToString("N0", CultureInfo.InvariantCulture);
        CharactersText.Text = res.Characters.ToString("N0", CultureInfo.InvariantCulture);
        BytesText.Text = res.Bytes.ToString("N0", CultureInfo.InvariantCulture);
        LongestLineText.Text = $"{res.LongestLineLength.ToString("N0", CultureInfo.InvariantCulture)} chars";
        AvgLineLengthText.Text = $"{res.AverageLineLength.ToString("F2", CultureInfo.InvariantCulture)} chars";
        ReadingTimeText.Text = $"{res.ReadingTimeMinutes.ToString("F2", CultureInfo.InvariantCulture)} min";
        ShannonEntropyText.Text = $"{res.ShannonEntropyBits.ToString("F3", CultureInfo.InvariantCulture)} bits/char";

        TopWordsList.ItemsSource = res.TopWords
            .Select((item, idx) => $"#{idx + 1,2}  {item.Word} ({item.Count.ToString("N0", CultureInfo.InvariantCulture)})")
            .ToList();
    }
}
