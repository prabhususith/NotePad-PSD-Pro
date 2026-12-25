using System.IO;
using System.Windows;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var fileArgs = (e.Args ?? Array.Empty<string>())
            .Where(a => !a.StartsWith("--", StringComparison.Ordinal) && File.Exists(a))
            .ToList();

        if (fileArgs.Count > 0 && SingleInstanceRouter.TryForwardToMatchingWindow(fileArgs))
        {
            Shutdown(0);
            return;
        }

        base.OnStartup(e);

        var mainWindow = new MainWindow(e.Args ?? Array.Empty<string>());
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
