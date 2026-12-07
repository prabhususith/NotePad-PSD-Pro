using DiffPlex;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;

namespace NotePadPSD.Features;

/// <summary>
/// Represents the change classification for a diff line.
/// </summary>
public enum DiffChangeType
{
    Unchanged,
    Inserted,
    Deleted,
    Modified,
    Imaginary
}

/// <summary>
/// Represents a single structured diff line for side-by-side or inline comparison.
/// </summary>
public sealed record DiffLine(
    DiffChangeType ChangeType,
    int? LeftLine,
    int? RightLine,
    string LeftText,
    string RightText);

/// <summary>
/// Represents the complete result of comparing two text buffers.
/// </summary>
public sealed record DiffCompareResult(
    IReadOnlyList<DiffLine> SideBySideLines,
    IReadOnlyList<DiffLine> InlineLines,
    int AddedCount,
    int DeletedCount,
    int ModifiedCount,
    int UnchangedCount);

/// <summary>
/// Compares two text documents using DiffPlex side-by-side and inline diff builders.
/// </summary>
public sealed class DiffCompareService
{
    private readonly IDiffer _differ;

    public DiffCompareService()
        : this(new Differ())
    {
    }

    public DiffCompareService(IDiffer differ)
    {
        _differ = differ ?? throw new ArgumentNullException(nameof(differ));
    }

    /// <summary>
    /// Computes both side-by-side and inline diff views with summary line counts.
    /// </summary>
    public DiffCompareResult Compare(string? leftText, string? rightText, bool ignoreWhitespace = false)
    {
        var left = leftText ?? string.Empty;
        var right = rightText ?? string.Empty;

        var sideBySide = CompareSideBySide(left, right, ignoreWhitespace);
        var inline = CompareInline(left, right, ignoreWhitespace);

        var added = 0;
        var deleted = 0;
        var modified = 0;
        var unchanged = 0;

        foreach (var line in sideBySide)
        {
            switch (line.ChangeType)
            {
                case DiffChangeType.Inserted:
                    added++;
                    break;
                case DiffChangeType.Deleted:
                    deleted++;
                    break;
                case DiffChangeType.Modified:
                    modified++;
                    break;
                case DiffChangeType.Unchanged:
                    unchanged++;
                    break;
            }
        }

        return new DiffCompareResult(sideBySide, inline, added, deleted, modified, unchanged);
    }

    /// <summary>
    /// Computes aligned side-by-side diff lines.
    /// </summary>
    public IReadOnlyList<DiffLine> CompareSideBySide(string? leftText, string? rightText, bool ignoreWhitespace = false)
    {
        var builder = new SideBySideDiffBuilder(_differ);
        var model = builder.BuildDiffModel(leftText ?? string.Empty, rightText ?? string.Empty, ignoreWhitespace);

        var count = Math.Max(model.OldText.Lines.Count, model.NewText.Lines.Count);
        var result = new List<DiffLine>(count);

        for (var i = 0; i < count; i++)
        {
            var leftPiece = i < model.OldText.Lines.Count ? model.OldText.Lines[i] : null;
            var rightPiece = i < model.NewText.Lines.Count ? model.NewText.Lines[i] : null;

            var changeType = ResolveSideBySideChangeType(leftPiece?.Type, rightPiece?.Type);

            result.Add(new DiffLine(
                changeType,
                leftPiece?.Position,
                rightPiece?.Position,
                leftPiece?.Text ?? string.Empty,
                rightPiece?.Text ?? string.Empty));
        }

        return result;
    }

    /// <summary>
    /// Computes unified inline diff lines.
    /// </summary>
    public IReadOnlyList<DiffLine> CompareInline(string? leftText, string? rightText, bool ignoreWhitespace = false)
    {
        var builder = new InlineDiffBuilder(_differ);
        var model = builder.BuildDiffModel(leftText ?? string.Empty, rightText ?? string.Empty, ignoreWhitespace);

        var result = new List<DiffLine>(model.Lines.Count);

        foreach (var piece in model.Lines)
        {
            var mappedType = MapChangeType(piece.Type);
            var text = piece.Text ?? string.Empty;

            var (leftLine, rightLine, leftValue, rightValue) = mappedType switch
            {
                DiffChangeType.Deleted => (piece.Position, (int?)null, text, string.Empty),
                DiffChangeType.Inserted => ((int?)null, piece.Position, string.Empty, text),
                _ => (piece.Position, piece.Position, text, text)
            };

            result.Add(new DiffLine(mappedType, leftLine, rightLine, leftValue, rightValue));
        }

        return result;
    }

    private static DiffChangeType ResolveSideBySideChangeType(ChangeType? leftType, ChangeType? rightType)
    {
        if (leftType == ChangeType.Modified || rightType == ChangeType.Modified)
        {
            return DiffChangeType.Modified;
        }

        if (leftType == ChangeType.Deleted)
        {
            return DiffChangeType.Deleted;
        }

        if (rightType == ChangeType.Inserted)
        {
            return DiffChangeType.Inserted;
        }

        if (leftType == ChangeType.Imaginary || rightType == ChangeType.Imaginary)
        {
            return DiffChangeType.Imaginary;
        }

        return DiffChangeType.Unchanged;
    }

    private static DiffChangeType MapChangeType(ChangeType changeType) => changeType switch
    {
        ChangeType.Inserted => DiffChangeType.Inserted,
        ChangeType.Deleted => DiffChangeType.Deleted,
        ChangeType.Modified => DiffChangeType.Modified,
        ChangeType.Imaginary => DiffChangeType.Imaginary,
        _ => DiffChangeType.Unchanged
    };
}
