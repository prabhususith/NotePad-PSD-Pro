using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotePadPSD.Core.Contracts;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI.Dialogs;

public sealed class ThemeListItem
{
    public ThemeIndexEntry Entry { get; }
    public string Id => Entry.Id;
    public string Name => Entry.Name;
    public string Category => Entry.Category;
    public string ModeLabel => Entry.IsDark ? "Dark" : "Light";
    public Brush BackgroundBrush { get; }
    public Brush ForegroundBrush { get; }
    public Brush AccentBrush { get; }

    public ThemeListItem(ThemeIndexEntry entry)
    {
        Entry = entry;
        BackgroundBrush = MakeBrush(entry.BackgroundHex, "#1E1E1E");
        ForegroundBrush = MakeBrush(entry.ForegroundHex, "#D4D4D4");
        AccentBrush = MakeBrush(entry.AccentHex, "#007ACC");
    }

    private static Brush MakeBrush(string hex, string fallback)
    {
        var b = new SolidColorBrush(ThemeBrushManager.ParseColor(hex, fallback));
        b.Freeze();
        return b;
    }
}

public partial class ThemeBrowserDialog : Window
{
    private readonly IThemeRegistry _themeRegistry;
    private readonly Func<string, Task> _applyThemeAsync;
    private readonly Action _openStudioAction;
    private readonly string _originalThemeId;
    private readonly List<ThemeListItem> _allItems;
    private bool _applied;

    public string? SelectedThemeId { get; private set; }

    public ThemeBrowserDialog(
        IThemeRegistry themeRegistry,
        IReadOnlyList<ThemeIndexEntry> entries,
        string currentThemeId,
        Func<string, Task> applyThemeAsync,
        Action openStudioAction,
        bool isDark)
    {
        InitializeComponent();
        Win32DarkTitleBar.Apply(this, isDark);

        _themeRegistry = themeRegistry;
        _applyThemeAsync = applyThemeAsync;
        _openStudioAction = openStudioAction;
        _originalThemeId = currentThemeId;
        _allItems = entries.Select(e => new ThemeListItem(e)).ToList();

        var categories = new List<string> { "All" };
        categories.AddRange(entries.Select(e => e.Category).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c));
        CategoryCombo.ItemsSource = categories;
        CategoryCombo.SelectedIndex = 0;

        RefreshList();
        SearchBox.Focus();
    }

    private void Filter_Changed(object sender, EventArgs e)
    {
        if (!IsLoaded)
            return;
        RefreshList();
    }

    private void RefreshList()
    {
        string? category = CategoryCombo.SelectedItem as string;
        var matches = _themeRegistry.SearchThemes(SearchBox.Text, string.Equals(category, "All", StringComparison.OrdinalIgnoreCase) ? null : category);
        var idSet = new HashSet<string>(matches.Select(m => m.Id), StringComparer.OrdinalIgnoreCase);
        var filtered = _allItems.Where(i => idSet.Contains(i.Id)).ToList();

        ThemesList.ItemsSource = filtered;
        CountTextBlock.Text = $"Showing {filtered.Count} of {_allItems.Count} themes";
    }

    private async void ThemesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemesList.SelectedItem is ThemeListItem item)
        {
            SelectedThemeId = item.Id;
            await _applyThemeAsync(item.Id);
        }
    }

    private void ThemesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ThemesList.SelectedItem is ThemeListItem item)
        {
            SelectedThemeId = item.Id;
            _applied = true;
            DialogResult = true;
            Close();
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        _applied = true;
        DialogResult = true;
        Close();
    }

    private async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (!_applied && !string.IsNullOrWhiteSpace(_originalThemeId))
        {
            await _applyThemeAsync(_originalThemeId);
        }
        DialogResult = false;
        Close();
    }

    private void OpenStudio_Click(object sender, RoutedEventArgs e)
    {
        _applied = true;
        Close();
        _openStudioAction();
    }
}
