using System.Globalization;
using System.Text;
using System.Text.Json;

namespace NotePadPSD.Features;

public sealed record JwtDecodeResult(
    bool IsValid,
    string? ErrorMessage,
    string HeaderJson,
    string PayloadJson,
    string SignatureBase64Url,
    DateTimeOffset? ExpiresAtUtc,
    bool? IsExpired);

public sealed record TimestampConversionResult(
    bool Success,
    string? ErrorMessage,
    long UnixSeconds,
    long UnixMilliseconds,
    string Iso8601Utc,
    string LocalDisplay);

public sealed record ColorConversionResult(
    bool Success,
    string? ErrorMessage,
    string Hex,
    string Rgb,
    string Hsl,
    byte R,
    byte G,
    byte B);

/// <summary>
/// Developer utilities: JWT decoder, Timestamp converter, Color converter, and Number Base converter.
/// </summary>
public sealed class DeveloperToolsService
{
    public JwtDecodeResult DecodeJwt(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return new JwtDecodeResult(false, "JWT token is empty.", string.Empty, string.Empty, string.Empty, null, null);

        string[] parts = token.Trim().Split('.');
        if (parts.Length != 3)
            return new JwtDecodeResult(false, "JWT must have exactly 3 dot-separated segments.", string.Empty, string.Empty, string.Empty, null, null);

        try
        {
            string headerRaw = Encoding.UTF8.GetString(DecodeBase64Url(parts[0]));
            string payloadRaw = Encoding.UTF8.GetString(DecodeBase64Url(parts[1]));

            string headerPretty = PrettyJson(headerRaw);
            string payloadPretty = PrettyJson(payloadRaw);

            DateTimeOffset? expUtc = null;
            bool? isExpired = null;
            using (var doc = JsonDocument.Parse(payloadRaw))
            {
                if (doc.RootElement.TryGetProperty("exp", out var expEl) && expEl.TryGetInt64(out long expSec))
                {
                    expUtc = DateTimeOffset.FromUnixTimeSeconds(expSec);
                    isExpired = expUtc.Value < DateTimeOffset.UtcNow;
                }
            }

            return new JwtDecodeResult(true, null, headerPretty, payloadPretty, parts[2], expUtc, isExpired);
        }
        catch (Exception ex)
        {
            return new JwtDecodeResult(false, ex.Message, string.Empty, string.Empty, string.Empty, null, null);
        }
    }

    public TimestampConversionResult ConvertTimestamp(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            var now = DateTimeOffset.UtcNow;
            return new TimestampConversionResult(true, null, now.ToUnixTimeSeconds(), now.ToUnixTimeMilliseconds(), now.ToString("O"), now.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz"));
        }

        string trimmed = input.Trim();
        if (long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out long num))
        {
            DateTimeOffset dto = Math.Abs(num) > 99_999_999_999L
                ? DateTimeOffset.FromUnixTimeMilliseconds(num)
                : DateTimeOffset.FromUnixTimeSeconds(num);
            return new TimestampConversionResult(true, null, dto.ToUnixTimeSeconds(), dto.ToUnixTimeMilliseconds(), dto.ToString("O"), dto.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz"));
        }

        if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            var utc = parsed.ToUniversalTime();
            return new TimestampConversionResult(true, null, utc.ToUnixTimeSeconds(), utc.ToUnixTimeMilliseconds(), utc.ToString("O"), utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz"));
        }

        return new TimestampConversionResult(false, "Unrecognized timestamp or date format.", 0, 0, string.Empty, string.Empty);
    }

    public ColorConversionResult ConvertColor(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return new ColorConversionResult(false, "Color input is empty.", string.Empty, string.Empty, string.Empty, 0, 0, 0);

        string s = input.Trim();
        byte r, g, b;

        if (s.StartsWith('#'))
        {
            string hex = s[1..];
            if (hex.Length == 3)
            {
                hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);
            }
            if (hex.Length != 6 || !byte.TryParse(hex[..2], NumberStyles.HexNumber, null, out r) ||
                !byte.TryParse(hex[2..4], NumberStyles.HexNumber, null, out g) ||
                !byte.TryParse(hex[4..6], NumberStyles.HexNumber, null, out b))
            {
                return new ColorConversionResult(false, "Invalid hex color.", string.Empty, string.Empty, string.Empty, 0, 0, 0);
            }
        }
        else if (s.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
        {
            int open = s.IndexOf('(');
            int close = s.IndexOf(')');
            if (open < 0 || close <= open)
                return new ColorConversionResult(false, "Invalid rgb() syntax.", string.Empty, string.Empty, string.Empty, 0, 0, 0);
            var parts = s[(open + 1)..close].Split(',');
            if (parts.Length < 3 ||
                !byte.TryParse(parts[0].Trim(), out r) ||
                !byte.TryParse(parts[1].Trim(), out g) ||
                !byte.TryParse(parts[2].Trim(), out b))
            {
                return new ColorConversionResult(false, "Invalid RGB channel values.", string.Empty, string.Empty, string.Empty, 0, 0, 0);
            }
        }
        else
        {
            return new ColorConversionResult(false, "Use #RRGGBB, #RGB, or rgb(r, g, b).", string.Empty, string.Empty, string.Empty, 0, 0, 0);
        }

        string hexOut = $"#{r:X2}{g:X2}{b:X2}";
        string rgbOut = $"rgb({r}, {g}, {b})";
        var (h, sat, l) = RgbToHsl(r, g, b);
        string hslOut = $"hsl({h:F0}, {sat:F0}%, {l:F0}%)";
        return new ColorConversionResult(true, null, hexOut, rgbOut, hslOut, r, g, b);
    }

    public (string Dec, string Hex, string Bin, string Oct) ConvertNumberBase(string input, int fromBase)
    {
        long value = Convert.ToInt64(input.Trim().Replace("0x", "", StringComparison.OrdinalIgnoreCase), fromBase);
        return (
            value.ToString(CultureInfo.InvariantCulture),
            "0x" + Convert.ToString(value, 16).ToUpperInvariant(),
            Convert.ToString(value, 2),
            Convert.ToString(value, 8));
    }

    private static byte[] DecodeBase64Url(string segment)
    {
        string padded = segment.Replace('-', '+').Replace('_', '/');
        int mod = padded.Length % 4;
        if (mod == 2) padded += "==";
        else if (mod == 3) padded += "=";
        return Convert.FromBase64String(padded);
    }

    private static string PrettyJson(string raw)
    {
        using var doc = JsonDocument.Parse(raw);
        return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
    }

    private static (double H, double S, double L) RgbToHsl(byte rByte, byte gByte, byte bByte)
    {
        double r = rByte / 255.0;
        double g = gByte / 255.0;
        double b = bByte / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2.0;
        if (Math.Abs(max - min) < 1e-6)
            return (0, 0, l * 100.0);

        double d = max - min;
        double s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0)
            : max == g ? (b - r) / d + 2
            : (r - g) / d + 4;
        return (h * 60.0, s * 100.0, l * 100.0);
    }
}
