using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NotePadPSD.Features;

namespace NotePadPSD.UI.Dialogs;

public partial class DevToolsDialog : Window
{
    private readonly DeveloperToolsService _service = new();

    public DevToolsDialog(string? initialText = null)
    {
        InitializeComponent();
        if (!string.IsNullOrWhiteSpace(initialText) && initialText.Contains('.'))
        {
            JwtInputBox.Text = initialText.Trim();
        }
        UpdateTimestamp();
        UpdateColor();
        UpdateBase();
    }

    private void JwtInputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var r = _service.DecodeJwt(JwtInputBox.Text);
        if (!r.IsValid)
        {
            JwtHeaderBox.Text = string.Empty;
            JwtPayloadBox.Text = string.Empty;
            JwtStatusText.Text = r.ErrorMessage ?? "Invalid JWT";
            return;
        }
        JwtHeaderBox.Text = r.HeaderJson;
        JwtPayloadBox.Text = r.PayloadJson;
        JwtStatusText.Text = r.ExpiresAtUtc.HasValue
            ? $"Valid JWT | Expires UTC: {r.ExpiresAtUtc:O} | Expired: {r.IsExpired}"
            : "Valid JWT (no exp claim)";
    }

    private void TimestampInputBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateTimestamp();

    private void TimestampNow_Click(object sender, RoutedEventArgs e)
    {
        TimestampInputBox.Text = string.Empty;
        UpdateTimestamp();
    }

    private void UpdateTimestamp()
    {
        if (TimestampResultBox is null) return;
        var r = _service.ConvertTimestamp(TimestampInputBox?.Text ?? string.Empty);
        TimestampResultBox.Text = r.Success
            ? $"Unix Seconds : {r.UnixSeconds}\nUnix Millis  : {r.UnixMilliseconds}\nISO-8601 UTC : {r.Iso8601Utc}\nLocal Time   : {r.LocalDisplay}"
            : r.ErrorMessage ?? "Invalid";
    }

    private void ColorInputBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateColor();

    private void UpdateColor()
    {
        if (ColorResultBox is null || ColorSwatch is null) return;
        var r = _service.ConvertColor(ColorInputBox?.Text ?? "#007ACC");
        if (!r.Success)
        {
            ColorResultBox.Text = r.ErrorMessage ?? "Invalid";
            return;
        }
        ColorSwatch.Background = new SolidColorBrush(Color.FromRgb(r.R, r.G, r.B));
        ColorResultBox.Text = $"HEX : {r.Hex}\nRGB : {r.Rgb}\nHSL : {r.Hsl}";
    }

    private void BaseInput_Changed(object sender, RoutedEventArgs e) => UpdateBase();

    private void UpdateBase()
    {
        if (BaseResultBox is null || BaseFromBox?.SelectedItem is not ComboBoxItem item) return;
        int fromBase = int.Parse(item.Tag?.ToString() ?? "10");
        try
        {
            var (dec, hex, bin, oct) = _service.ConvertNumberBase(BaseInputBox.Text, fromBase);
            BaseResultBox.Text = $"Decimal : {dec}\nHex     : {hex}\nBinary  : {bin}\nOctal   : {oct}";
        }
        catch (Exception ex)
        {
            BaseResultBox.Text = $"Error: {ex.Message}";
        }
    }
}
