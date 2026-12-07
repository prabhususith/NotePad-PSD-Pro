using System.Windows;
using System.Windows.Input;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.UI.Dialogs;

public sealed record LanguagePickerItem(string Id, string Name, string ExtensionsDisplay, LanguageDefinition? Definition);

public partial class LanguagePickerDialog : Window
{
    private readonly List<LanguagePickerItem> _allItems;

    public LanguagePickerItem? SelectedLanguage { get; private set; }
    public bool AutoDetectEnabled => AutoDetectCheck.IsChecked == true;

    public LanguagePickerDialog(IEnumerable<LanguageDefinition> languages, string currentLanguageId, bool autoDetectEnabled)
    {
        InitializeComponent();
        AutoDetectCheck.IsChecked = autoDetectEnabled;

        _allItems = new List<LanguagePickerItem>
        {
            new("plaintext", "Plain Text", ".txt .log", null)
        };
        foreach (var l in languages.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            string exts = l.Extensions.Count > 0 ? string.Join(" ", l.Extensions.Take(4)) : string.Empty;
            _allItems.Add(new LanguagePickerItem(l.Id, l.Name, exts, l));
        }

        ApplyFilter();
        var current = _allItems.FirstOrDefault(i => string.Equals(i.Id, currentLanguageId, StringComparison.OrdinalIgnoreCase));
        if (current is not null)
        {
            LanguagesList.SelectedItem = current;
            LanguagesList.ScrollIntoView(current);
        }
        Loaded += (_, _) => FilterBox.Focus();
    }

    private void FilterBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        string q = FilterBox.Text?.Trim() ?? string.Empty;
        var filtered = string.IsNullOrEmpty(q)
            ? _allItems
            : _allItems.Where(i =>
                i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Id.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.ExtensionsDisplay.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        LanguagesList.ItemsSource = filtered;
        if (filtered.Count > 0 && LanguagesList.SelectedItem is null)
            LanguagesList.SelectedIndex = 0;

        CountLabel.Text = $"{filtered.Count} of {_allItems.Count} languages";
    }

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        if (LanguagesList.SelectedItem is LanguagePickerItem item)
        {
            SelectedLanguage = item;
            DialogResult = true;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && LanguagesList.SelectedItem is LanguagePickerItem item)
        {
            SelectedLanguage = item;
            DialogResult = true;
            e.Handled = true;
        }
        else if (e.Key == Key.Down && FilterBox.IsFocused && LanguagesList.Items.Count > 0)
        {
            LanguagesList.Focus();
            if (LanguagesList.SelectedIndex < 0) LanguagesList.SelectedIndex = 0;
            e.Handled = true;
        }
    }
}
