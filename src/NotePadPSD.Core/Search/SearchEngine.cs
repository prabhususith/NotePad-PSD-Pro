using System.IO.Enumeration;
using System.Text;
using System.Text.RegularExpressions;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.Core.Search;

/// <summary>
/// Provides text search, replacement, and recursive file search across Normal, Extended, and Regex modes.
/// </summary>
public sealed class SearchEngine : ISearchEngine
{
    private const int BinaryProbeBytes = 4096;

    /// <inheritdoc />
    public IReadOnlyList<SearchMatch> Search(string text, SearchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(options.Pattern))
            return Array.Empty<SearchMatch>();

        var regex = BuildRegex(options);
        var lineStarts = BuildLineStarts(text);
        var matches = new List<SearchMatch>();

        foreach (Match m in regex.Matches(text))
        {
            if (options.WholeWord && !IsWholeWord(text, m.Index, m.Length))
                continue;

            var (lineNumber, columnNumber, lineText) = GetLinePosition(text, lineStarts, m.Index);
            matches.Add(new SearchMatch(m.Index, m.Length, lineNumber, columnNumber, lineText, m.Value));
        }

        return matches;
    }

    /// <inheritdoc />
    public ReplaceResult ReplaceAll(string text, SearchOptions options, string replacement)
    {
        ArgumentNullException.ThrowIfNull(options);
        replacement ??= string.Empty;

        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(options.Pattern))
            return new ReplaceResult(text ?? string.Empty, 0);

        var regex = BuildRegex(options);
        var effectiveReplacement = options.Mode == SearchMode.Extended
            ? UnescapeExtended(replacement)
            : replacement;

        int count = 0;
        string newText = regex.Replace(text, match =>
        {
            if (options.WholeWord && !IsWholeWord(text, match.Index, match.Length))
                return match.Value;

            count++;
            return options.Mode == SearchMode.Regex
                ? match.Result(effectiveReplacement)
                : effectiveReplacement;
        });

        return new ReplaceResult(newText, count);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FileSearchHit>> FindInFilesAsync(
        string rootDir,
        string fileFilter,
        SearchOptions options,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir) || string.IsNullOrEmpty(options.Pattern))
            return Array.Empty<FileSearchHit>();

        var filters = ParseFilters(fileFilter);
        var hits = new List<FileSearchHit>();

        foreach (var filePath in EnumerateMatchingFiles(rootDir, filters, ct))
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(filePath);

            if (await IsBinaryFileAsync(filePath, ct).ConfigureAwait(false))
                continue;

            string content;
            try
            {
                content = await File.ReadAllTextAsync(filePath, ct).ConfigureAwait(false);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var match in Search(content, options))
            {
                hits.Add(new FileSearchHit(
                    filePath,
                    match.LineNumber,
                    match.ColumnNumber,
                    match.LineText,
                    match.MatchedText));
            }
        }

        return hits;
    }

    /// <inheritdoc />
    public string UnescapeExtended(string pattern)
    {
        if (string.IsNullOrEmpty(pattern))
            return string.Empty;

        var sb = new StringBuilder(pattern.Length);
        for (int i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] != '\\' || i + 1 >= pattern.Length)
            {
                sb.Append(pattern[i]);
                continue;
            }

            char next = pattern[i + 1];
            switch (next)
            {
                case '\\':
                    sb.Append('\\');
                    i++;
                    break;
                case 'n':
                    sb.Append('\n');
                    i++;
                    break;
                case 'r':
                    sb.Append('\r');
                    i++;
                    break;
                case 't':
                    sb.Append('\t');
                    i++;
                    break;
                case '0':
                    sb.Append('\0');
                    i++;
                    break;
                case 'x' when i + 3 < pattern.Length
                    && TryParseHexByte(pattern.AsSpan(i + 2, 2), out byte value):
                    sb.Append((char)value);
                    i += 3;
                    break;
                default:
                    sb.Append('\\').Append(next);
                    i++;
                    break;
            }
        }

        return sb.ToString();
    }

    private Regex BuildRegex(SearchOptions options)
    {
        string pattern = options.Mode switch
        {
            SearchMode.Normal => Regex.Escape(options.Pattern),
            SearchMode.Extended => Regex.Escape(UnescapeExtended(options.Pattern)),
            SearchMode.Regex => options.Pattern,
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.Mode, "Unsupported search mode.")
        };

        var regexOptions = RegexOptions.Multiline;
        if (!options.MatchCase)
            regexOptions |= RegexOptions.IgnoreCase;

        return new Regex(pattern, regexOptions);
    }

    private static bool TryParseHexByte(ReadOnlySpan<char> hex, out byte value)
    {
        return byte.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out value);
    }

    private static bool IsWholeWord(string text, int startIndex, int length)
    {
        bool leftOk = startIndex == 0 || !IsWordChar(text[startIndex - 1]);
        int endIndex = startIndex + length;
        bool rightOk = endIndex >= text.Length || !IsWordChar(text[endIndex]);
        return leftOk && rightOk;
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static List<int> BuildLineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                starts.Add(i + 1);
            }
            else if (text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }
        return starts;
    }

    private static (int LineNumber, int ColumnNumber, string LineText) GetLinePosition(
        string text,
        List<int> lineStarts,
        int index)
    {
        int search = lineStarts.BinarySearch(index);
        int lineIndex = search >= 0 ? search : (~search) - 1;
        int lineStart = lineStarts[lineIndex];
        int lineEnd = lineIndex + 1 < lineStarts.Count ? lineStarts[lineIndex + 1] : text.Length;

        while (lineEnd > lineStart && (text[lineEnd - 1] == '\n' || text[lineEnd - 1] == '\r'))
            lineEnd--;

        return (lineIndex + 1, (index - lineStart) + 1, text[lineStart..lineEnd]);
    }

    private static string[] ParseFilters(string? fileFilter)
    {
        if (string.IsNullOrWhiteSpace(fileFilter))
            return new[] { "*" };

        var parts = fileFilter
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return parts.Length > 0 ? parts : new[] { "*" };
    }

    private static IEnumerable<string> EnumerateMatchingFiles(
        string rootDir,
        string[] filters,
        CancellationToken ct)
    {
        var pendingDirs = new Stack<string>();
        pendingDirs.Push(rootDir);

        while (pendingDirs.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            string currentDir = pendingDirs.Pop();

            IEnumerable<string> subDirs;
            try
            {
                subDirs = Directory.EnumerateDirectories(currentDir);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var subDir in subDirs)
                pendingDirs.Push(subDir);

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(currentDir);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in files)
            {
                string fileName = Path.GetFileName(file);
                if (MatchesAnyFilter(fileName, filters))
                    yield return file;
            }
        }
    }

    private static bool MatchesAnyFilter(string fileName, string[] filters)
    {
        foreach (var filter in filters)
        {
            if (FileSystemName.MatchesSimpleExpression(filter, fileName, ignoreCase: true))
                return true;
        }
        return false;
    }

    private static async Task<bool> IsBinaryFileAsync(string filePath, CancellationToken ct)
    {
        try
        {
            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite,
                BinaryProbeBytes,
                useAsync: true);

            var buffer = new byte[BinaryProbeBytes];
            int bytesRead = await stream.ReadAsync(buffer.AsMemory(0, BinaryProbeBytes), ct).ConfigureAwait(false);
            for (int i = 0; i < bytesRead; i++)
            {
                if (buffer[i] == 0)
                    return true;
            }
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }
}
