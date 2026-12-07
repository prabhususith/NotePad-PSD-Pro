using System.Windows;
using NotePadPSD.Plugins;

namespace NotePadPSD.UI.Dialogs;

public partial class PluginManagerDialog : Window
{
    private readonly IReadOnlyList<BuiltInPluginEntry> _allPlugins;
    private readonly IPluginContext _context;

    public PluginManagerDialog(IPluginContext context)
    {
        InitializeComponent();
        _context = context;
        _allPlugins = BuiltInPluginsPack.GetAll();

        var cats = new List<string> { "All" };
        cats.AddRange(_allPlugins.Select(p => p.Category).Distinct());
        CategoryBox.ItemsSource = cats;
        CategoryBox.SelectedIndex = 0;

        ApplyFilter();
    }

    private void Filter_Changed(object sender, RoutedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        string q = SearchBox.Text?.Trim() ?? string.Empty;
        string cat = CategoryBox.SelectedItem?.ToString() ?? "All";

        var filtered = _allPlugins.Where(p =>
            (cat == "All" || p.Category == cat) &&
            (string.IsNullOrEmpty(q) ||
             p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
             p.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
             p.Category.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();

        PluginsList.ItemsSource = filtered;
        CountLabel.Text = $"Showing {filtered.Count} of {_allPlugins.Count} built-in plugins";
    }

    private void RunSelected_Click(object sender, RoutedEventArgs e)
    {
        if (PluginsList.SelectedItem is BuiltInPluginEntry entry)
        {
            entry.Execute(_context);
            DialogResult = true;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
