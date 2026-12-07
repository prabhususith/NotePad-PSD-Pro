using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI.Dialogs;

public partial class RunLauncherDialog : Window
{
    private readonly string _currentFilePath;

    public RunLauncherDialog(string? currentFilePath, bool isDark)
    {
        InitializeComponent();
        Win32DarkTitleBar.Apply(this, isDark);
        _currentFilePath = currentFilePath ?? string.Empty;
        CommandTextBox.Text = string.IsNullOrWhiteSpace(_currentFilePath)
            ? "cmd.exe /k"
            : "\"$(FULL_CURRENT_PATH)\"";
        UpdatePreview();
        CommandTextBox.Focus();
    }

    private void CommandTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdatePreview();
    }

    private void InsertVar_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Content is string token)
        {
            int caret = CommandTextBox.CaretIndex;
            CommandTextBox.Text = CommandTextBox.Text.Insert(caret, token);
            CommandTextBox.CaretIndex = caret + token.Length;
            CommandTextBox.Focus();
        }
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select Executable or Script",
            Filter = "Executables (*.exe;*.bat;*.cmd;*.ps1)|*.exe;*.bat;*.cmd;*.ps1|All Files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            CommandTextBox.Text = $"\"{dlg.FileName}\" \"$(FULL_CURRENT_PATH)\"";
        }
    }

    private string ExpandVariables(string raw)
    {
        string full = _currentFilePath;
        string dir = string.IsNullOrEmpty(full) ? Environment.CurrentDirectory : Path.GetDirectoryName(full) ?? string.Empty;
        string file = string.IsNullOrEmpty(full) ? string.Empty : Path.GetFileName(full);
        string name = string.IsNullOrEmpty(full) ? string.Empty : Path.GetFileNameWithoutExtension(full);
        string ext = string.IsNullOrEmpty(full) ? string.Empty : Path.GetExtension(full);

        return raw
            .Replace("$(FULL_CURRENT_PATH)", full, StringComparison.OrdinalIgnoreCase)
            .Replace("$(CURRENT_DIRECTORY)", dir, StringComparison.OrdinalIgnoreCase)
            .Replace("$(FILE_NAME)", file, StringComparison.OrdinalIgnoreCase)
            .Replace("$(NAME_PART)", name, StringComparison.OrdinalIgnoreCase)
            .Replace("$(EXT_PART)", ext, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdatePreview()
    {
        if (PreviewTextBlock is not null)
            PreviewTextBlock.Text = ExpandVariables(CommandTextBox.Text);
    }

    private void RunButton_Click(object sender, RoutedEventArgs e)
    {
        string expanded = ExpandVariables(CommandTextBox.Text).Trim();
        if (string.IsNullOrWhiteSpace(expanded))
            return;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c {expanded}",
                UseShellExecute = true,
                WorkingDirectory = string.IsNullOrWhiteSpace(_currentFilePath)
                    ? Environment.CurrentDirectory
                    : Path.GetDirectoryName(_currentFilePath) ?? Environment.CurrentDirectory
            };
            Process.Start(psi);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to launch command:\n{ex.Message}", "Run Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
