using System.Runtime.InteropServices;
using System.Windows;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI.Dialogs;

public partial class AboutDialog : Window
{
    public AboutDialog(bool isPortable, bool isDark)
    {
        InitializeComponent();
        Win32DarkTitleBar.Apply(this, isDark);
        string mode = isPortable ? "Portable Mode" : "Installed Mode";
        RuntimeInfoText.Text = $"{mode} | .NET {Environment.Version} | {RuntimeInformation.OSDescription}";
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
