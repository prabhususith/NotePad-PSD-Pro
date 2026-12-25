using Microsoft.Win32;

namespace NotePadPSD.UI.Services;

/// <summary>
/// Manages per-user Windows Explorer context menu ("Edit with NotePad PSD Pro") via HKCU
/// without requiring administrator privileges.
/// </summary>
public static class ShellIntegrationService
{
    private const string ShellSubKey = @"Software\Classes\*\shell\NotePadPSDPro";
    private const string CommandSubKey = @"Software\Classes\*\shell\NotePadPSDPro\command";

    public static string BuildLaunchCommand(string exePath) => $"\"{exePath}\" \"%1\"";

    public static bool IsContextMenuEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(CommandSubKey, writable: false);
            return key?.GetValue(null) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static void EnableContextMenu(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        using var shellKey = Registry.CurrentUser.CreateSubKey(ShellSubKey);
        shellKey.SetValue(null, "Edit with NotePad PSD Pro");
        shellKey.SetValue("Icon", exePath);

        using var cmdKey = Registry.CurrentUser.CreateSubKey(CommandSubKey);
        cmdKey.SetValue(null, BuildLaunchCommand(exePath));
    }

    public static void DisableContextMenu()
    {
        Registry.CurrentUser.DeleteSubKeyTree(ShellSubKey, throwOnMissingSubKey: false);
    }
}
