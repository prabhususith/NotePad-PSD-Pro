using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI.Dialogs;

public partial class ShortcutMapperDialog : Window
{
    private readonly ShortcutRegistry _registry;

    public ShortcutMapperDialog(ShortcutRegistry registry, bool isDark)
    {
        InitializeComponent();
        Win32DarkTitleBar.Apply(this, isDark);
        _registry = registry;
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
        string? category = (CategoryCombo.SelectedItem as ComboBoxItem)?.Content?.ToString();
        ShortcutsGrid.ItemsSource = _registry.Search(SearchBox.Text, category);
    }

    private void ShortcutsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        ExecuteSelected();
    }

    private void RunSelected_Click(object sender, RoutedEventArgs e)
    {
        ExecuteSelected();
    }

    private void ExecuteSelected()
    {
        if (ShortcutsGrid.SelectedItem is ShortcutEntry entry)
        {
            _registry.TryExecute(entry.CommandId);
            Close();
        }
    }
}
