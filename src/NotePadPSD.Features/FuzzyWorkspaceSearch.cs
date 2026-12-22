namespace NotePadPSD.Features;

public sealed record FuzzyMatchItem<T>(T Item, int Score);

/// <summary>
/// Fast VS Code-style fuzzy scorer and workspace file enumerator.
/// </summary>
public sealed class FuzzyWorkspaceSearch
{
    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        "bin",
        "obj",
        "node_modules",
        ".gradle",
        "dist"
    };

    public int ScoreFuzzy(string query, string candidate)
    {
        if (string.IsNullOrEmpty(query) || string.IsNullOrEmpty(candidate))
        {
            return 0;
        }

        if (query.Length > candidate.Length)
        {
            return 0;
        }

        int lastSepIndex = Math.Max(candidate.LastIndexOf('/'), candidate.LastIndexOf('\\'));
        int score = 0;

        if (string.Equals(query, candidate, StringComparison.OrdinalIgnoreCase))
        {
            score += 200;
            if (string.Equals(query, candidate, StringComparison.Ordinal))
            {
                score += 25;
            }
        }
        else if (candidate.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            score += 100;
        }

        int qi = 0;
        int prevMatchIndex = -1;

        for (int ci = 0; ci < candidate.Length && qi < query.Length; ci++)
        {
            char qc = query[qi];
            char cc = candidate[ci];

            if (char.ToUpperInvariant(qc) != char.ToUpperInvariant(cc))
            {
                continue;
            }

            score += 10;

            if (qc == cc)
            {
                score += 2;
            }

            if (prevMatchIndex == ci - 1)
            {
                score += 15;
            }
            else if (prevMatchIndex >= 0)
            {
                int gap = ci - prevMatchIndex - 1;
                score -= Math.Min(gap, 10);
            }

            if (IsWordBoundary(candidate, ci))
            {
                score += 20;
            }

            if (ci > lastSepIndex)
            {
                score += 8;
            }

            prevMatchIndex = ci;
            qi++;
        }

        if (qi < query.Length)
        {
            return 0;
        }

        return Math.Max(1, score);
    }

    public IReadOnlyList<FuzzyMatchItem<T>> Search<T>(
        string query,
        IEnumerable<T> items,
        Func<T, string> selector,
        int maxResults = 100)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(selector);

        if (maxResults <= 0)
        {
            return Array.Empty<FuzzyMatchItem<T>>();
        }

        if (string.IsNullOrEmpty(query))
        {
            return items
                .Take(maxResults)
                .Select(item => new FuzzyMatchItem<T>(item, 0))
                .ToList();
        }

        var matches = new List<FuzzyMatchItem<T>>();
        foreach (T item in items)
        {
            string candidate = selector(item);
            int score = ScoreFuzzy(query, candidate);
            if (score > 0)
            {
                matches.Add(new FuzzyMatchItem<T>(item, score));
            }
        }

        matches.Sort((a, b) => b.Score.CompareTo(a.Score));
        if (matches.Count > maxResults)
        {
            matches.RemoveRange(maxResults, matches.Count - maxResults);
        }

        return matches;
    }

    public IReadOnlyList<string> EnumerateWorkspaceFiles(string rootDir, int maxFiles = 5000)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || maxFiles <= 0 || !Directory.Exists(rootDir))
        {
            return Array.Empty<string>();
        }

        var results = new List<string>(Math.Min(maxFiles, 256));
        var pendingDirs = new Stack<string>();
        pendingDirs.Push(rootDir);

        while (pendingDirs.Count > 0 && results.Count < maxFiles)
        {
            string currentDir = pendingDirs.Pop();

            try
            {
                foreach (string file in Directory.EnumerateFiles(currentDir))
                {
                    results.Add(file);
                    if (results.Count >= maxFiles)
                    {
                        return results;
                    }
                }

                foreach (string subDir in Directory.EnumerateDirectories(currentDir))
                {
                    string dirName = Path.GetFileName(subDir);
                    if (!SkippedDirectories.Contains(dirName))
                    {
                        pendingDirs.Push(subDir);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                // Skip inaccessible directories without aborting the workspace scan.
            }
            catch (IOException)
            {
                // Skip transient I/O errors during enumeration.
            }
        }

        return results;
    }

    private static bool IsWordBoundary(string candidate, int index)
    {
        if (index == 0)
        {
            return true;
        }

        char prev = candidate[index - 1];
        char curr = candidate[index];

        if (prev is '/' or '\\' or '.' or '-' or '_' or ' ')
        {
            return true;
        }

        return char.IsLower(prev) && char.IsUpper(curr);
    }
}
