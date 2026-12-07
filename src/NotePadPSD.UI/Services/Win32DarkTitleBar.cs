using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace NotePadPSD.UI.Services;

/// <summary>
/// Provides native Win32 Desktop Window Manager (DWM) dark/light titlebar support.
/// </summary>
public static class Win32DarkTitleBar
{
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaUseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attr,
        ref int attrValue,
        int attrSize);

    /// <summary>
    /// Applies dark or light immersive titlebar mode to the given WPF <see cref="Window"/>.
    /// </summary>
    public static void Apply(Window window, bool isDark)
    {
        ArgumentNullException.ThrowIfNull(window);

        var helper = new WindowInteropHelper(window);
        IntPtr hwnd = helper.Handle;
        if (hwnd == IntPtr.Zero)
        {
            window.SourceInitialized += (_, _) => ApplyHandle(new WindowInteropHelper(window).Handle, isDark);
            return;
        }

        ApplyHandle(hwnd, isDark);
    }

    private static void ApplyHandle(IntPtr hwnd, bool isDark)
    {
        if (hwnd == IntPtr.Zero || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            return;

        int useImmersiveDarkMode = isDark ? 1 : 0;
        int hr = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useImmersiveDarkMode, sizeof(int));
        if (hr != 0)
        {
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref useImmersiveDarkMode, sizeof(int));
        }
    }
}
