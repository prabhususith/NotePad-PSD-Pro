using System.Diagnostics;
using System.Globalization;

namespace NotePadPSD.Features;

/// <summary>
/// Editor document context used to expand Run Launcher command macros.
/// </summary>
public sealed record RunContext(
    string? FullCurrentPath,
    int CurrentLine = 1,
    int CurrentColumn = 1);

/// <summary>
/// Result of attempting to expand and launch an external command.
/// </summary>
public sealed record RunLaunchResult(
    bool Started,
    string ExpandedCommand,
    int? ProcessId,
    string? ErrorMessage);

/// <summary>
/// Expands Notepad++-compatible path/cursor macros and launches external processes.
/// </summary>
public sealed class RunLauncherService
{
    /// <summary>
    /// Expands supported macros in <paramref name="template"/> using <paramref name="context"/>.
    /// </summary>
    public string ExpandVariables(string template, RunContext? context)
    {
        ArgumentNullException.ThrowIfNull(template);

        var ctx = context ?? new RunContext(null);
        var fullPath = ctx.FullCurrentPath ?? string.Empty;
        var directory = string.IsNullOrEmpty(fullPath) ? string.Empty : Path.GetDirectoryName(fullPath) ?? string.Empty;
        var fileName = string.IsNullOrEmpty(fullPath) ? string.Empty : Path.GetFileName(fullPath);
        var namePart = string.IsNullOrEmpty(fullPath) ? string.Empty : Path.GetFileNameWithoutExtension(fullPath);
        var extPart = string.IsNullOrEmpty(fullPath) ? string.Empty : Path.GetExtension(fullPath).TrimStart('.');
        var line = Math.Max(1, ctx.CurrentLine).ToString(CultureInfo.InvariantCulture);
        var column = Math.Max(1, ctx.CurrentColumn).ToString(CultureInfo.InvariantCulture);

        return template
            .Replace("$(FULL_CURRENT_PATH)", fullPath, StringComparison.Ordinal)
            .Replace("$(CURRENT_DIRECTORY)", directory, StringComparison.Ordinal)
            .Replace("$(FILE_NAME)", fileName, StringComparison.Ordinal)
            .Replace("$(NAME_PART)", namePart, StringComparison.Ordinal)
            .Replace("$(EXT_PART)", extPart, StringComparison.Ordinal)
            .Replace("$(CURRENT_LINE)", line, StringComparison.Ordinal)
            .Replace("$(CURRENT_COLUMN)", column, StringComparison.Ordinal);
    }

    /// <summary>
    /// Expands macros in <paramref name="commandTemplate"/> and starts the process via <see cref="Process.Start(ProcessStartInfo)"/>.
    /// </summary>
    public RunLaunchResult Launch(
        string commandTemplate,
        RunContext? context = null,
        bool useShellExecute = true,
        string? workingDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(commandTemplate);

        var expanded = ExpandVariables(commandTemplate, context).Trim();
        if (string.IsNullOrWhiteSpace(expanded))
        {
            return new RunLaunchResult(false, expanded, null, "Command is empty after variable expansion.");
        }

        var (fileName, arguments) = SplitCommandLine(expanded);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return new RunLaunchResult(false, expanded, null, "Executable name could not be determined.");
        }

        var resolvedWorkingDir = workingDirectory;
        if (string.IsNullOrWhiteSpace(resolvedWorkingDir) && !string.IsNullOrWhiteSpace(context?.FullCurrentPath))
        {
            resolvedWorkingDir = Path.GetDirectoryName(context.FullCurrentPath);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = useShellExecute
        };

        if (!string.IsNullOrWhiteSpace(resolvedWorkingDir) && Directory.Exists(resolvedWorkingDir))
        {
            startInfo.WorkingDirectory = resolvedWorkingDir;
        }

        try
        {
            var process = Process.Start(startInfo);
            if (process is null)
            {
                return new RunLaunchResult(true, expanded, null, null);
            }

            int? pid = null;
            try
            {
                pid = process.Id;
            }
            catch (InvalidOperationException)
            {
                // Process may have exited immediately or been handed off via shell execute.
            }

            return new RunLaunchResult(true, expanded, pid, null);
        }
        catch (Exception ex)
        {
            return new RunLaunchResult(false, expanded, null, ex.Message);
        }
    }

    internal static (string FileName, string Arguments) SplitCommandLine(string commandLine)
    {
        var trimmed = commandLine.Trim();
        if (trimmed.Length == 0)
        {
            return (string.Empty, string.Empty);
        }

        if (trimmed[0] == '"')
        {
            var closingQuote = trimmed.IndexOf('"', 1);
            if (closingQuote > 1)
            {
                var exe = trimmed[1..closingQuote];
                var args = closingQuote + 1 < trimmed.Length
                    ? trimmed[(closingQuote + 1)..].TrimStart()
                    : string.Empty;
                return (exe, args);
            }
        }

        var firstSpace = trimmed.IndexOf(' ');
        if (firstSpace < 0)
        {
            return (trimmed, string.Empty);
        }

        return (trimmed[..firstSpace], trimmed[(firstSpace + 1)..].TrimStart());
    }
}
