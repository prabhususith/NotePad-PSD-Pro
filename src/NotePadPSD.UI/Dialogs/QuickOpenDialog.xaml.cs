using System.Windows;
using System.Windows.Input;
using NotePadPSD.Features;

namespace NotePadPSD.UI.Dialogs;

public sealed record QuickOpenEntry(string Title, string Subtitle, string Payload, int LineNumber = 0);

public sealed record GotoQueryParts(string FileQuery, string? SymbolQuery, int? LineNumber);

public partial class QuickOpenDialog : Window
{
    private readonly IReadOnlyList<QuickOpenEntry> _entries;
    private readonly FuzzyWorkspaceSearch _fuzzy = new();

    public QuickOpenEntry? SelectedEntry { get; private set; }
    public GotoQueryParts ParsedQuery { get; private set; } = new(string.Empty, null, null);

    public QuickOpenDialog(string title, IEnumerable<QuickOpenEntry> entries)
    {
        InitializeComponent();
        Title = title;
        _entries = entries.ToList();
        ApplyFilter();
        Loaded += (_, _) => QueryBox.Focus();
    }

    /// <summary>
    /// Parses Sublime-style Goto Anything syntax: "file@symbol:line" (any part optional).
    /// </summary>
    public static GotoQueryParts ParseGotoQuery(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new GotoQueryParts(string.Empty, null, null);

        string s = raw.Trim();
        int? lineNum = null;
        string? symbol = null;

        int colonIdx = s.LastIndexOf(':');
        if (colonIdx >= 0 && int.TryParse(s[(colonIdx + 1)..].Trim(), out int parsedLine) && parsedLine > 0)
        {
            lineNum = parsedLine;
            s = s[..colonIdx];
        }

        int atIdx = s.IndexOf('@');
        if (atIdx >= 0)
        {
            string symPart = s[(atIdx + 1)..].Trim();
            if (!string.IsNullOrEmpty(symPart))
                symbol = symPart;
            s = s[..atIdx];
        }

        return new GotoQueryParts(s.Trim(), symbol, lineNum);
    }

    private void QueryBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        ParsedQuery = ParseGotoQuery(QueryBox.Text);
        string q = ParsedQuery.FileQuery;
        IReadOnlyList<QuickOpenEntry> items = string.IsNullOrEmpty(q)
            ? _entries.Take(200).ToList()
            : _fuzzy.Search(q, _entries, e => $"{e.Title} {e.Subtitle}", maxResults: 200)
                .Select(r => r.Item)
                .ToList();

        ResultsList.ItemsSource = items;
        if (items.Count > 0)
            ResultsList.SelectedIndex = 0;

        string hint = ParsedQuery.LineNumber.HasValue ? $" | Jump to Line {ParsedQuery.LineNumber}" : string.Empty;
        if (!string.IsNullOrEmpty(ParsedQuery.SymbolQuery))
            hint += $" | Symbol @{ParsedQuery.SymbolQuery}";
        CountText.Text = $"{items.Count} of {_entries.Count} item(s){hint}";
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        if (ResultsList.SelectedItem is QuickOpenEntry entry)
        {
            SelectedEntry = entry;
            DialogResult = true;
        }
        else if (ParsedQuery.LineNumber.HasValue || !string.IsNullOrEmpty(ParsedQuery.SymbolQuery))
        {
            DialogResult = true;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Accept_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Down && QueryBox.IsFocused && ResultsList.Items.Count > 0)
        {
            ResultsList.Focus();
            if (ResultsList.SelectedIndex < 0) ResultsList.SelectedIndex = 0;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
