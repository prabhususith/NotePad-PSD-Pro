using System.Data;
using System.Windows;
using System.Windows.Controls;
using NotePadPSD.Features;

namespace NotePadPSD.UI.Dialogs;

public partial class CsvTableDialog : Window
{
    private readonly CsvTableService _service = new();
    private readonly string _rawText;
    private readonly Action<string, string, string> _openInNewTab;
    private CsvTable _table = new(',', Array.Empty<string>(), Array.Empty<IReadOnlyList<string>>());

    public CsvTableDialog(string rawText, Action<string, string, string> openInNewTab)
    {
        InitializeComponent();
        _rawText = rawText;
        _openInNewTab = openInNewTab;
        ReloadTable();
    }

    private void DelimiterBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => ReloadTable();

    private void ReloadTable()
    {
        if (TableGrid is null || DelimiterBox?.SelectedItem is not ComboBoxItem item)
            return;

        string tag = item.Tag?.ToString() ?? "auto";
        char? delim = tag switch
        {
            "," => ',',
            "tab" => '\t',
            ";" => ';',
            "|" => '|',
            _ => null
        };

        _table = _service.Parse(_rawText, delim);
        var dt = new DataTable();
        for (int c = 0; c < _table.Headers.Count; c++)
        {
            string colName = string.IsNullOrWhiteSpace(_table.Headers[c]) ? $"Col{c + 1}" : _table.Headers[c];
            while (dt.Columns.Contains(colName))
                colName += "_";
            dt.Columns.Add(colName);
        }

        foreach (var row in _table.Rows)
        {
            var dr = dt.NewRow();
            for (int c = 0; c < dt.Columns.Count; c++)
                dr[c] = c < row.Count ? row[c] : string.Empty;
            dt.Rows.Add(dr);
        }

        TableGrid.ItemsSource = dt.DefaultView;
        SummaryText.Text = $"Delimiter: '{(_table.Delimiter == '\t' ? "\\t" : _table.Delimiter)}' | Columns: {_table.Headers.Count} | Rows: {_table.Rows.Count}";
    }

    private void ExportJson_Click(object sender, RoutedEventArgs e) =>
        _openInNewTab("table_export.json", _service.ToJson(_table), "json");

    private void ExportMarkdown_Click(object sender, RoutedEventArgs e) =>
        _openInNewTab("table_export.md", _service.ToMarkdownTable(_table), "markdown");

    private void ExportSql_Click(object sender, RoutedEventArgs e) =>
        _openInNewTab("table_export.sql", _service.ToSqlInserts(_table), "sql");
}
