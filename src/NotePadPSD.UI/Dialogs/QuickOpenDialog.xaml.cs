using System.Windows;
using System.Windows.Input;
using NotePadPSD.Features;

namespace NotePadPSD.UI.Dialogs;

public sealed record QuickOpenEntry(string Title, string Subtitle, string Payload, int LineNumber = 0);

public partial class QuickOpenDialog : Window
{
    private readonly IReadOnlyList<QuickOpenEntry> _entries;
    private readonly FuzzyWorkspaceSearch _fuzzy = new();
    public QuickOpenEntry? SelectedEntry { get; private set; }

    public QuickOpenDialog(string title, IEnumerable<QuickOpenEntry> entries)
    {
        InitializeComponent();
        Title = title;
        _entries = entries.ToList();
        ApplyFilter();
        Loaded += (_, _) => QueryBox.Focus();
    }

    private void QueryBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        string q = QueryBox.Text?.Trim() ?? string.Empty;
        IReadOnlyList<QuickOpenEntry> items = string.IsNullOrEmpty(q)
            ? _entries.Take(200).ToList()
            : _fuzzy.Search(q, _entries, e => $"{e.Title} {e.Subtitle}", maxResults: 200)
                .Select(r => r.Item)
                .ToList();

        ResultsList.ItemsSource = items;
        if (items.Count > 0)
            ResultsList.SelectedIndex = 0;

        CountText.Text = $"{items.Count} of {_entries.Count} item(s)";
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        if (ResultsList.SelectedItem is QuickOpenEntry entry)
        {
            SelectedEntry = entry;
            DialogResult = true;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ResultsList.SelectedItem is QuickOpenEntry entry)
        {
            SelectedEntry = entry;
            DialogResult = true;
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
