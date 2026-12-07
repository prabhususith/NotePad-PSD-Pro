using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NotePadPSD.Features;

/// <summary>
/// Line-level change state reported in the editor git gutter.
/// </summary>
public enum GitLineChange
{
    Added,
    Modified,
    Deleted
}

/// <summary>
/// Result of querying git branch and line diff status for a file.
/// </summary>
public sealed record GitGutterResult(
    bool IsGitRepository,
    string? GitBranch,
    Dictionary<int, GitLineChange> LineChanges);

/// <summary>
/// Queries git branch and unified diff hunks for a file with safe timeouts and non-repo fallbacks.
/// </summary>
public sealed partial class GitGutterService
{
    public const int DefaultTimeoutMs = 3000;

    [GeneratedRegex(@"^@@ -(?<oldStart>\d+)(?:,(?<oldCount>\d+))? \+(?<newStart>\d+)(?:,(?<newCount>\d+))? @@", RegexOptions.CultureInvariant)]
    private static partial Regex HunkHeaderRegex();

    /// <summary>
    /// Synchronously retrieves the current git branch and line changes for <paramref name="filePath"/>.
    /// </summary>
    public GitGutterResult GetGutterStatus(string? filePath, int timeoutMs = DefaultTimeoutMs)
    {
        return GetGutterStatusAsync(filePath, timeoutMs).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Asynchronously retrieves the current git branch and line changes for <paramref name="filePath"/>.
    /// </summary>
    public async Task<GitGutterResult> GetGutterStatusAsync(
        string? filePath,
        int timeoutMs = DefaultTimeoutMs,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return EmptyFallback();
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(filePath);
        }
        catch (Exception)
        {
            return EmptyFallback();
        }

        var workingDirectory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory))
        {
            return EmptyFallback();
        }

        var branchResult = await RunGitAsync(
            workingDirectory,
            ["rev-parse", "--abbrev-ref", "HEAD"],
            timeoutMs,
            cancellationToken).ConfigureAwait(false);

        if (!branchResult.Success)
        {
            return EmptyFallback();
        }

        var branch = branchResult.StandardOutput.Trim();
        if (string.IsNullOrEmpty(branch))
        {
            branch = null;
        }

        var lineChanges = new Dictionary<int, GitLineChange>();
        if (File.Exists(fullPath))
        {
            var fileName = Path.GetFileName(fullPath);
            var diffResult = await RunGitAsync(
                workingDirectory,
                ["diff", "--unified=0", "--", fileName],
                timeoutMs,
                cancellationToken).ConfigureAwait(false);

            if (diffResult.Success && !string.IsNullOrEmpty(diffResult.StandardOutput))
            {
                ParseUnifiedDiff(diffResult.StandardOutput, lineChanges);
            }
        }

        return new GitGutterResult(true, branch, lineChanges);
    }

    /// <summary>
    /// Parses unified=0 git diff output into 1-based line change entries.
    /// </summary>
    internal static void ParseUnifiedDiff(string diffOutput, Dictionary<int, GitLineChange> lineChanges)
    {
        using var reader = new StringReader(diffOutput);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (!line.StartsWith("@@ ", StringComparison.Ordinal))
            {
                continue;
            }

            var match = HunkHeaderRegex().Match(line);
            if (!match.Success)
            {
                continue;
            }

            var oldCount = match.Groups["oldCount"].Success
                ? int.Parse(match.Groups["oldCount"].Value, CultureInfo.InvariantCulture)
                : 1;
            var newStart = int.Parse(match.Groups["newStart"].Value, CultureInfo.InvariantCulture);
            var newCount = match.Groups["newCount"].Success
                ? int.Parse(match.Groups["newCount"].Value, CultureInfo.InvariantCulture)
                : 1;

            ApplyHunk(oldCount, newStart, newCount, lineChanges);
        }
    }

    private static void ApplyHunk(
        int oldCount,
        int newStart,
        int newCount,
        Dictionary<int, GitLineChange> lineChanges)
    {
        if (oldCount == 0 && newCount > 0)
        {
            for (var i = 0; i < newCount; i++)
            {
                lineChanges[newStart + i] = GitLineChange.Added;
            }

            return;
        }

        if (oldCount > 0 && newCount == 0)
        {
            var anchorLine = Math.Max(1, newStart);
            lineChanges[anchorLine] = GitLineChange.Deleted;
            return;
        }

        if (oldCount > 0 && newCount > 0)
        {
            var modifiedCount = Math.Min(oldCount, newCount);
            for (var i = 0; i < modifiedCount; i++)
            {
                lineChanges[newStart + i] = GitLineChange.Modified;
            }

            for (var i = modifiedCount; i < newCount; i++)
            {
                lineChanges[newStart + i] = GitLineChange.Added;
            }
        }
    }

    private static async Task<(bool Success, string StandardOutput)> RunGitAsync(
        string workingDirectory,
        IReadOnlyList<string> arguments,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        var effectiveTimeout = timeoutMs > 0 ? timeoutMs : DefaultTimeoutMs;

        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        try
        {
            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
            {
                return (false, string.Empty);
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(effectiveTimeout);

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                TryKillProcess(process);
                return (false, string.Empty);
            }

            var stdout = await stdoutTask.ConfigureAwait(false);
            _ = await stderrTask.ConfigureAwait(false);

            return (process.ExitCode == 0, stdout);
        }
        catch (Exception)
        {
            return (false, string.Empty);
        }
    }

    private static void TryKillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception)
        {
            // Ignore cleanup failures for already-exited processes.
        }
    }

    private static GitGutterResult EmptyFallback() =>
        new(false, null, new Dictionary<int, GitLineChange>());
}
