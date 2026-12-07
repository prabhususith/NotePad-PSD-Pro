using System.Text.Json;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.Core.Macros;

/// <summary>
/// Records, plays back, and persists editor macros.
/// </summary>
public sealed class MacroEngine : IMacroEngine
{
    private const int MaxUntilEofIterations = 1_000_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly List<MacroStep> _recordedSteps = new();

    /// <inheritdoc />
    public bool IsRecording { get; private set; }

    /// <inheritdoc />
    public void StartRecording()
    {
        _recordedSteps.Clear();
        IsRecording = true;
    }

    /// <inheritdoc />
    public MacroDefinition StopRecording(string name = "Recorded Macro")
    {
        IsRecording = false;
        return new MacroDefinition
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Recorded Macro" : name,
            Steps = new List<MacroStep>(_recordedSteps)
        };
    }

    /// <inheritdoc />
    public void RecordStep(MacroStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (!IsRecording)
            return;

        _recordedSteps.Add(step);
    }

    /// <inheritdoc />
    public Task PlayAsync(
        MacroDefinition macro,
        IMacroTarget target,
        int repeatCount = 1,
        bool untilEof = false,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(target);

        if (macro.Steps.Count == 0)
            return Task.CompletedTask;

        if (untilEof)
        {
            int iterations = 0;
            while (!target.IsAtEndOfFile)
            {
                ct.ThrowIfCancellationRequested();
                if (++iterations > MaxUntilEofIterations)
                    throw new InvalidOperationException("Macro playback exceeded maximum iteration safety limit.");

                ExecuteMacroSteps(macro.Steps, target, ct);
            }
        }
        else
        {
            int runs = Math.Max(0, repeatCount);
            for (int i = 0; i < runs; i++)
            {
                ct.ThrowIfCancellationRequested();
                ExecuteMacroSteps(macro.Steps, target, ct);
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task SaveMacroAsync(MacroDefinition macro, string path, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        await using var stream = new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            4096,
            useAsync: true);

        await JsonSerializer.SerializeAsync(stream, macro, JsonOptions, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<MacroDefinition> LoadMacroAsync(string path, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            4096,
            useAsync: true);

        var macro = await JsonSerializer.DeserializeAsync<MacroDefinition>(stream, JsonOptions, ct)
            .ConfigureAwait(false);

        return macro ?? throw new InvalidDataException($"Macro file '{path}' did not contain a valid macro definition.");
    }

    private static void ExecuteMacroSteps(
        IReadOnlyList<MacroStep> steps,
        IMacroTarget target,
        CancellationToken ct)
    {
        foreach (var step in steps)
        {
            int count = Math.Max(1, step.Count);
            for (int i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                ExecuteSingleStep(step, target);
            }
        }
    }

    private static void ExecuteSingleStep(MacroStep step, IMacroTarget target)
    {
        if (string.Equals(step.Action, "InsertText", StringComparison.OrdinalIgnoreCase)
            || string.Equals(step.Action, "Insert", StringComparison.OrdinalIgnoreCase))
        {
            target.InsertText(step.Argument ?? string.Empty);
            return;
        }

        if (string.Equals(step.Action, "MoveToNextLine", StringComparison.OrdinalIgnoreCase)
            || string.Equals(step.Action, "NextLine", StringComparison.OrdinalIgnoreCase))
        {
            target.MoveToNextLine();
            return;
        }

        if (string.Equals(step.Action, "ExecuteEditorCommand", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrEmpty(step.Argument))
                target.ExecuteEditorCommand(step.Argument);
            return;
        }

        target.ExecuteEditorCommand(step.Action, step.Argument);
    }
}
