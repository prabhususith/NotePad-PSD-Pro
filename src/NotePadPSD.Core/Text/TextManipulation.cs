using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace NotePadPSD.Core.Text;

/// <summary>
/// Specifies target casing for <see cref="TextManipulation.ConvertCase"/>.
/// </summary>
public enum TextCase
{
    Upper,
    Lower,
    Title,
    Sentence,
    Invert
}

/// <summary>
/// Specifies hash algorithm for <see cref="TextManipulation.ComputeHash"/>.
/// </summary>
public enum HashType
{
    MD5,
    SHA1,
    SHA256,
    SHA512
}

/// <summary>
/// Provides static text, line, encoding, and hashing transformation helpers.
/// </summary>
public static class TextManipulation
{
    /// <summary>
    /// Sorts lines lexicographically or numerically, ascending or descending, with optional case sensitivity.
    /// </summary>
    public static string SortLines(
        string text,
        bool numeric = false,
        bool ascending = true,
        bool caseSensitive = false)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var (lines, eol) = SplitPreservingEol(text);
        StringComparer comparer = caseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

        Comparison<string> comparison = numeric
            ? (a, b) => CompareNumericLines(a, b, comparer)
            : (a, b) => comparer.Compare(a, b);

        lines.Sort((a, b) => ascending ? comparison(a, b) : comparison(b, a));
        return string.Join(eol, lines);
    }

    /// <summary>
    /// Removes all duplicate lines while preserving first-seen order.
    /// </summary>
    public static string RemoveDuplicateLines(string text, bool caseSensitive = true)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var (lines, eol) = SplitPreservingEol(text);
        var seen = new HashSet<string>(caseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(lines.Count);

        foreach (string line in lines)
        {
            if (seen.Add(line))
                result.Add(line);
        }

        return string.Join(eol, result);
    }

    /// <summary>
    /// Removes consecutive duplicate lines.
    /// </summary>
    public static string RemoveConsecutiveDuplicates(string text, bool caseSensitive = true)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var (lines, eol) = SplitPreservingEol(text);
        var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var result = new List<string>(lines.Count);

        string? previous = null;
        foreach (string line in lines)
        {
            if (previous is null || !string.Equals(line, previous, comparison))
            {
                result.Add(line);
                previous = line;
            }
        }

        return string.Join(eol, result);
    }

    /// <summary>
    /// Removes empty lines (and optionally whitespace-only lines).
    /// </summary>
    public static string RemoveEmptyLines(string text, bool includeWhitespaceOnly = false)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var (lines, eol) = SplitPreservingEol(text);
        IEnumerable<string> filtered = includeWhitespaceOnly
            ? lines.Where(static l => !string.IsNullOrWhiteSpace(l))
            : lines.Where(static l => l.Length > 0);

        return string.Join(eol, filtered);
    }

    /// <summary>
    /// Splits lines that exceed <paramref name="maxLineLength"/> at word boundaries where possible.
    /// </summary>
    public static string SplitLines(string text, int maxLineLength = 80)
    {
        if (string.IsNullOrEmpty(text))
            return text;
        if (maxLineLength < 1)
            throw new ArgumentOutOfRangeException(nameof(maxLineLength));

        var (lines, eol) = SplitPreservingEol(text);
        var result = new List<string>(lines.Count);

        foreach (string line in lines)
        {
            if (line.Length <= maxLineLength)
            {
                result.Add(line);
                continue;
            }

            int pos = 0;
            while (pos < line.Length)
            {
                int remaining = line.Length - pos;
                if (remaining <= maxLineLength)
                {
                    result.Add(line[pos..]);
                    break;
                }

                int breakAt = line.LastIndexOf(' ', pos + maxLineLength, maxLineLength);
                if (breakAt <= pos)
                {
                    result.Add(line.Substring(pos, maxLineLength));
                    pos += maxLineLength;
                }
                else
                {
                    result.Add(line[pos..breakAt]);
                    pos = breakAt + 1;
                }
            }
        }

        return string.Join(eol, result);
    }

    /// <summary>
    /// Splits text into separate lines at occurrences of the specified delimiter.
    /// </summary>
    public static string SplitLines(string text, string delimiter)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(delimiter))
            return text;

        string eol = DetectDominantEol(text);
        return text.Replace(delimiter, eol, StringComparison.Ordinal);
    }

    /// <summary>
    /// Joins all lines in the text using the specified separator.
    /// </summary>
    public static string JoinLines(string text, string separator = " ")
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var (lines, _) = SplitPreservingEol(text);
        return string.Join(separator, lines);
    }

    /// <summary>
    /// Moves the zero-based inclusive line range [<paramref name="startLine"/>, <paramref name="endLine"/>] up by one line.
    /// </summary>
    public static string MoveLinesUp(string text, int startLine, int endLine)
    {
        return MoveLines(text, startLine, endLine, moveUp: true);
    }

    /// <summary>
    /// Moves the zero-based inclusive line range [<paramref name="startLine"/>, <paramref name="endLine"/>] down by one line.
    /// </summary>
    public static string MoveLinesDown(string text, int startLine, int endLine)
    {
        return MoveLines(text, startLine, endLine, moveUp: false);
    }

    /// <summary>
    /// Converts the casing of the provided text according to <paramref name="targetCase"/>.
    /// </summary>
    public static string ConvertCase(string text, TextCase targetCase)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        return targetCase switch
        {
            TextCase.Upper => text.ToUpperInvariant(),
            TextCase.Lower => text.ToLowerInvariant(),
            TextCase.Title => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.ToLowerInvariant()),
            TextCase.Sentence => ToSentenceCase(text),
            TextCase.Invert => InvertCase(text),
            _ => text
        };
    }

    /// <summary>
    /// Trims trailing whitespace from every line.
    /// </summary>
    public static string TrimTrailing(string text) => TransformLines(text, static l => l.TrimEnd());

    /// <summary>
    /// Trims leading whitespace from every line.
    /// </summary>
    public static string TrimLeading(string text) => TransformLines(text, static l => l.TrimStart());

    /// <summary>
    /// Trims leading and trailing whitespace from every line.
    /// </summary>
    public static string TrimBoth(string text) => TransformLines(text, static l => l.Trim());

    /// <summary>
    /// Converts tab characters to spaces using the specified tab width.
    /// </summary>
    public static string TabsToSpaces(string text, int tabSize = 4)
    {
        if (string.IsNullOrEmpty(text))
            return text;
        if (tabSize < 1)
            throw new ArgumentOutOfRangeException(nameof(tabSize));

        return text.Replace("\t", new string(' ', tabSize), StringComparison.Ordinal);
    }

    /// <summary>
    /// Converts runs of spaces of length <paramref name="tabSize"/> into tab characters.
    /// </summary>
    public static string SpacesToTabs(string text, int tabSize = 4)
    {
        if (string.IsNullOrEmpty(text))
            return text;
        if (tabSize < 1)
            throw new ArgumentOutOfRangeException(nameof(tabSize));

        return text.Replace(new string(' ', tabSize), "\t", StringComparison.Ordinal);
    }

    /// <summary>
    /// Encodes UTF-8 text as a Base64 string.
    /// </summary>
    public static string EncodeBase64(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>
    /// Decodes a Base64 string into UTF-8 text.
    /// </summary>
    public static string DecodeBase64(string base64)
    {
        ArgumentNullException.ThrowIfNull(base64);
        byte[] bytes = Convert.FromBase64String(base64.Trim());
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>
    /// URL-encodes the input text.
    /// </summary>
    public static string UrlEncode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Uri.EscapeDataString(text);
    }

    /// <summary>
    /// URL-decodes the input text.
    /// </summary>
    public static string UrlDecode(string encoded)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        return Uri.UnescapeDataString(encoded);
    }

    /// <summary>
    /// HTML-encodes the input text.
    /// </summary>
    public static string HtmlEncode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return WebUtility.HtmlEncode(text);
    }

    /// <summary>
    /// HTML-decodes the input text.
    /// </summary>
    public static string HtmlDecode(string encoded)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        return WebUtility.HtmlDecode(encoded);
    }

    /// <summary>
    /// Computes the lowercase hexadecimal cryptographic hash of the UTF-8 input text.
    /// </summary>
    public static string ComputeHash(string text, HashType hashType)
    {
        ArgumentNullException.ThrowIfNull(text);
        byte[] inputBytes = Encoding.UTF8.GetBytes(text);

        byte[] hashBytes = hashType switch
        {
            HashType.MD5 => MD5.HashData(inputBytes),
            HashType.SHA1 => SHA1.HashData(inputBytes),
            HashType.SHA256 => SHA256.HashData(inputBytes),
            HashType.SHA512 => SHA512.HashData(inputBytes),
            _ => throw new ArgumentOutOfRangeException(nameof(hashType))
        };

        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private static string MoveLines(string text, int startLine, int endLine, bool moveUp)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var (lines, eol) = SplitPreservingEol(text);
        if (startLine < 0 || endLine < startLine || endLine >= lines.Count)
            return text;

        if (moveUp)
        {
            if (startLine == 0)
                return text;
            string above = lines[startLine - 1];
            lines.RemoveAt(startLine - 1);
            lines.Insert(endLine, above);
        }
        else
        {
            if (endLine >= lines.Count - 1)
                return text;
            string below = lines[endLine + 1];
            lines.RemoveAt(endLine + 1);
            lines.Insert(startLine, below);
        }

        return string.Join(eol, lines);
    }

    private static string TransformLines(string text, Func<string, string> transform)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var (lines, eol) = SplitPreservingEol(text);
        for (int i = 0; i < lines.Count; i++)
            lines[i] = transform(lines[i]);

        return string.Join(eol, lines);
    }

    private static (List<string> Lines, string Eol) SplitPreservingEol(string text)
    {
        string eol = DetectDominantEol(text);
        string normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return (normalized.Split('\n').ToList(), eol);
    }

    private static string DetectDominantEol(string text)
    {
        if (text.Contains("\r\n", StringComparison.Ordinal))
            return "\r\n";
        if (text.Contains('\n'))
            return "\n";
        if (text.Contains('\r'))
            return "\r";
        return Environment.NewLine;
    }

    private static int CompareNumericLines(string a, string b, StringComparer fallback)
    {
        bool aParsed = double.TryParse(a.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double numA);
        bool bParsed = double.TryParse(b.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double numB);

        if (aParsed && bParsed)
            return numA.CompareTo(numB);
        if (aParsed != bParsed)
            return aParsed ? -1 : 1;

        return fallback.Compare(a, b);
    }

    private static string ToSentenceCase(string text)
    {
        var sb = new StringBuilder(text.Length);
        bool capitalizeNext = true;

        foreach (char c in text)
        {
            if (capitalizeNext && char.IsLetter(c))
            {
                sb.Append(char.ToUpperInvariant(c));
                capitalizeNext = false;
            }
            else
            {
                sb.Append(char.ToLowerInvariant(c));
                if (c is '.' or '!' or '?' or '\n')
                    capitalizeNext = true;
            }
        }

        return sb.ToString();
    }

    private static string InvertCase(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (char.IsUpper(c))
                sb.Append(char.ToLowerInvariant(c));
            else if (char.IsLower(c))
                sb.Append(char.ToUpperInvariant(c));
            else
                sb.Append(c);
        }
        return sb.ToString();
    }
}
