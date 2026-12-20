using System.Windows;
using System.Windows.Controls;
using NotePadPSD.Features;

namespace NotePadPSD.UI.Dialogs;

public partial class SnippetsDialog : Window
{
    private readonly string _activeLangId;
    public SnippetEntry? SelectedSnippet { get; private set; }

    public SnippetsDialog(string activeLanguageId)
    {
        InitializeComponent();
        _activeLangId = activeLanguageId;
        ApplyFilter();
    }

    private void Filter_Changed(object sender, RoutedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        if (SnippetsList is null) return;
        string? langFilter = CurrentLangOnlyCheck.IsChecked == true ? _activeLangId : null;
        var items = SnippetEngine.FindForLanguage(langFilter, SearchBox.Text);
        SnippetsList.ItemsSource = items;
        if (items.Count > 0)
            SnippetsList.SelectedIndex = 0;
    }

    private void SnippetsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        PreviewBox.Text = SnippetsList.SelectedItem is SnippetEntry s ? s.Body : string.Empty;
    }

    private void Insert_Click(object sender, RoutedEventArgs e)
    {
        if (SnippetsList.SelectedItem is SnippetEntry s)
        {
            SelectedSnippet = s;
            DialogResult = true;
        }
    }
}
