using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NotePadPSD.Core.Contracts;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI.Dialogs;

public partial class FindReplaceDialog : Window
{
    public event Action<SearchOptions, bool>? FindRequested;
    public event Action<SearchOptions>? FindAllInDocRequested;
    public event Action<SearchOptions, string>? ReplaceOneRequested;
    public event Action<SearchOptions, string>? ReplaceAllRequested;
    public event Action<string, string, SearchOptions>? FindInFilesRequested;
    public event Action<int, string>? MarkTokenRequested;
    public event Action<int>? ClearTokenRequested;
    public event Action? ClearAllTokensRequested;

    public FindReplaceDialog(bool isDark)
    {
        InitializeComponent();
        Win32DarkTitleBar.Apply(this, isDark);
        DirectoryBox.Text = Environment.CurrentDirectory;
    }

    public void SelectTab(int tabIndex, string? initialFindText = null, string? initialDirectory = null)
    {
        ModeTabs.SelectedIndex = Math.Clamp(tabIndex, 0, ModeTabs.Items.Count - 1);
        if (!string.IsNullOrEmpty(initialFindText))
        {
            FindBox.Text = initialFindText;
        }
        if (!string.IsNullOrWhiteSpace(initialDirectory))
        {
            DirectoryBox.Text = initialDirectory;
        }
        FindBox.Focus();
        FindBox.SelectAll();
    }

    public void SetStatus(string message)
    {
        StatusTextBlock.Text = message;
    }

    public SearchOptions BuildOptions()
    {
        var mode = SearchMode.Normal;
        if (ExtendedModeRadio.IsChecked == true) mode = SearchMode.Extended;
        else if (RegexModeRadio.IsChecked == true) mode = SearchMode.Regex;

        return new SearchOptions(
            Pattern: FindBox.Text,
            Mode: mode,
            MatchCase: MatchCaseCheck.IsChecked == true,
            WholeWord: WholeWordCheck.IsChecked == true,
            WrapAround: WrapAroundCheck.IsChecked == true,
            SearchSelectionOnly: InSelectionCheck.IsChecked == true);
    }

    private void FindNext_Click(object sender, RoutedEventArgs e) => FindRequested?.Invoke(BuildOptions(), true);
    private void FindPrev_Click(object sender, RoutedEventArgs e) => FindRequested?.Invoke(BuildOptions(), false);
    private void FindAllInDoc_Click(object sender, RoutedEventArgs e) => FindAllInDocRequested?.Invoke(BuildOptions());
    private void ReplaceOne_Click(object sender, RoutedEventArgs e) => ReplaceOneRequested?.Invoke(BuildOptions(), ReplaceWithBox.Text);
    private void ReplaceAll_Click(object sender, RoutedEventArgs e) => ReplaceAllRequested?.Invoke(BuildOptions(), ReplaceWithBox.Text);

    private void FindInFiles_Click(object sender, RoutedEventArgs e)
    {
        FindInFilesRequested?.Invoke(DirectoryBox.Text, FiltersBox.Text, BuildOptions());
    }

    private void BrowseDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select Search Directory" };
        if (dlg.ShowDialog(this) == true)
        {
            DirectoryBox.Text = dlg.FolderName;
        }
    }

    private void MarkToken_Click(object sender, RoutedEventArgs e)
    {
        int token = int.TryParse((StyleTokenCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out int t) ? t : 1;
        MarkTokenRequested?.Invoke(token, FindBox.Text);
    }

    private void ClearToken_Click(object sender, RoutedEventArgs e)
    {
        int token = int.TryParse((StyleTokenCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out int t) ? t : 1;
        ClearTokenRequested?.Invoke(token);
    }

    private void ClearAllTokens_Click(object sender, RoutedEventArgs e) => ClearAllTokensRequested?.Invoke();

    private void Close_Click(object sender, RoutedEventArgs e) => Hide();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Keep non-modal instance reusable until owner closes.
        if (Owner is not null && Owner.IsLoaded)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }
}
