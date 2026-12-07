using System.Windows;
using System.Windows.Media;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.UI.Services;

/// <summary>
/// Applies <see cref="ThemeDefinition"/> UI colors to WPF Application resources and Win32 titlebars.
/// </summary>
public static class ThemeBrushManager
{
    public static void ApplyToApplication(ThemeDefinition theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        if (Application.Current is null)
            return;

        var res = Application.Current.Resources;
        SetBrush(res, "BgWindow", theme.Ui.WindowBackground, "#1E1E1E");
        SetBrush(res, "BgPanel", theme.Ui.PanelBackground, "#252526");
        SetBrush(res, "BgTabActive", theme.Ui.TabActiveBackground, "#1E1E1E");
        SetBrush(res, "BgTabInactive", theme.Ui.TabInactiveBackground, "#2D2D30");
        SetBrush(res, "BgStatusBar", theme.Ui.StatusBarBackground, "#007ACC");
        SetBrush(res, "FgPrimary", theme.Ui.Foreground, "#D4D4D4");
        SetBrush(res, "FgMuted", theme.Ui.MutedForeground, "#858585");
        SetBrush(res, "AccentBrush", theme.Ui.Accent, "#007ACC");
        SetBrush(res, "BorderBrush", theme.Ui.Border, "#3F3F46");
        SetBrush(res, "SelectionBrush", theme.Ui.SelectionBackground, "#264F78");

        foreach (Window win in Application.Current.Windows)
        {
            Win32DarkTitleBar.Apply(win, theme.IsDark);
        }
    }

    public static Color ParseColor(string? hex, string fallbackHex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                var obj = ColorConverter.ConvertFromString(hex);
                if (obj is Color c)
                    return c;
            }
        }
        catch
        {
            // Fall through to fallback.
        }

        return (Color)ColorConverter.ConvertFromString(fallbackHex);
    }

    private static void SetBrush(ResourceDictionary res, string key, string? hex, string fallbackHex)
    {
        var color = ParseColor(hex, fallbackHex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        res[key] = brush;
    }
}
