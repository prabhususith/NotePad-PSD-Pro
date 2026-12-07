using System.Windows;
using System.Windows.Media;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.UI.Services;

/// <summary>
/// Applies <see cref="ThemeDefinition"/> UI colors to WPF Application resources and Win32 titlebars
/// with guaranteed contrast for status bars, menus, popups, and accents.
/// </summary>
public static class ThemeBrushManager
{
    public static void ApplyToApplication(ThemeDefinition theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        if (Application.Current is null)
            return;

        var res = Application.Current.Resources;
        Color winBg = ParseColor(theme.Ui.WindowBackground, "#1E1E1E");
        Color panelBg = ParseColor(theme.Ui.PanelBackground, "#252526");
        Color tabActive = ParseColor(theme.Ui.TabActiveBackground, "#1E1E1E");
        Color tabInactive = ParseColor(theme.Ui.TabInactiveBackground, "#2D2D30");
        Color statusBg = ParseColor(theme.Ui.StatusBarBackground, "#007ACC");
        Color fgPrimary = ParseColor(theme.Ui.Foreground, "#D4D4D4");
        Color fgMuted = ParseColor(theme.Ui.MutedForeground, "#858585");
        Color accent = ParseColor(theme.Ui.Accent, "#007ACC");
        Color border = ParseColor(theme.Ui.Border, "#3F3F46");
        Color selection = ParseColor(theme.Ui.SelectionBackground, "#264F78");

        // Ensure readable primary foreground against window background.
        if (ContrastRatio(winBg, fgPrimary) < 4.5)
        {
            fgPrimary = theme.IsDark ? Color.FromRgb(235, 238, 245) : Color.FromRgb(24, 24, 27);
        }

        Color ctrlBg = ShiftColor(panelBg, theme.IsDark ? 10 : -8);
        Color ctrlHover = ShiftColor(panelBg, theme.IsDark ? 22 : -18);
        Color fgStatus = IsLightColor(statusBg) ? Color.FromRgb(15, 23, 42) : Color.FromRgb(255, 255, 255);
        Color fgOnAccent = IsLightColor(accent) ? Color.FromRgb(15, 23, 42) : Color.FromRgb(255, 255, 255);

        SetBrush(res, "BgWindow", winBg);
        SetBrush(res, "BgPanel", panelBg);
        SetBrush(res, "BgControl", ctrlBg);
        SetBrush(res, "BgControlHover", ctrlHover);
        SetBrush(res, "BgTabActive", tabActive);
        SetBrush(res, "BgTabInactive", tabInactive);
        SetBrush(res, "BgStatusBar", statusBg);
        SetBrush(res, "FgStatusBar", fgStatus);
        SetBrush(res, "FgPrimary", fgPrimary);
        SetBrush(res, "FgMuted", fgMuted);
        SetBrush(res, "FgOnAccent", fgOnAccent);
        SetBrush(res, "AccentBrush", accent);
        SetBrush(res, "BorderBrush", border);
        SetBrush(res, "SelectionBrush", selection);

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

    private static void SetBrush(ResourceDictionary res, string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        res[key] = brush;
    }

    private static Color ShiftColor(Color c, int delta)
    {
        byte Clamp(int v) => (byte)Math.Clamp(v, 0, 255);
        return Color.FromRgb(Clamp(c.R + delta), Clamp(c.G + delta), Clamp(c.B + delta));
    }

    private static bool IsLightColor(Color c)
    {
        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        return luminance > 0.58;
    }

    private static double RelativeLuminance(Color c)
    {
        static double Lin(byte ch)
        {
            double s = ch / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    private static double ContrastRatio(Color a, Color b)
    {
        double l1 = RelativeLuminance(a);
        double l2 = RelativeLuminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }
}
