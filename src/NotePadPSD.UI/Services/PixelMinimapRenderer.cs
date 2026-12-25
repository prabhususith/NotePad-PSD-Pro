using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.UI.Services;

/// <summary>
/// Renders a crisp Sublime-style graphical pixel minimap of document text into a <see cref="WriteableBitmap"/>.
/// </summary>
public static class PixelMinimapRenderer
{
    public static WriteableBitmap Render(string text, ThemeDefinition theme, int width = 140, int maxLines = 1500)
    {
        width = Math.Clamp(width, 60, 260);
        string[] lines = string.IsNullOrEmpty(text)
            ? new[] { string.Empty }
            : text.Replace("\r\n", "\n").Split('\n');

        int lineCount = Math.Min(lines.Length, maxLines);
        int height = Math.Max(120, lineCount * 2);

        Color bg = ThemeBrushManager.ParseColor(theme.Ui.WindowBackground, "#1E1E1E");
        Color fg = ThemeBrushManager.ParseColor(theme.Ui.Foreground, "#D4D4D4");
        Color comment = ThemeBrushManager.ParseColor(theme.Tokens.Comment, "#6A9955");
        Color accent = ThemeBrushManager.ParseColor(theme.Ui.Accent, "#007ACC");

        var wb = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        int stride = width * 4;
        byte[] pixels = new byte[stride * height];

        // Fill background
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = bg.B;
            pixels[i + 1] = bg.G;
            pixels[i + 2] = bg.R;
            pixels[i + 3] = 255;
        }

        for (int row = 0; row < lineCount; row++)
        {
            string line = lines[row];
            if (string.IsNullOrWhiteSpace(line))
                continue;

            string trimmed = line.TrimStart();
            Color lineColor = trimmed.StartsWith("//", StringComparison.Ordinal) ||
                              trimmed.StartsWith('#') ||
                              trimmed.StartsWith("/*", StringComparison.Ordinal)
                ? comment
                : (trimmed.StartsWith("public ", StringComparison.Ordinal) ||
                   trimmed.StartsWith("class ", StringComparison.Ordinal) ||
                   trimmed.StartsWith("def ", StringComparison.Ordinal) ||
                   trimmed.StartsWith("function ", StringComparison.Ordinal))
                    ? accent
                    : fg;

            int y = row * 2;
            int maxCols = Math.Min(line.Length, width - 4);
            for (int col = 0; col < maxCols; col++)
            {
                char ch = line[col];
                if (ch == ' ' || ch == '\t')
                    continue;

                int x = col + 2;
                int offset = y * stride + x * 4;
                pixels[offset] = lineColor.B;
                pixels[offset + 1] = lineColor.G;
                pixels[offset + 2] = lineColor.R;
                pixels[offset + 3] = 200;
            }
        }

        wb.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
        wb.Freeze();
        return wb;
    }
}
