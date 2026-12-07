using System.IO;
using NotePadPSD.Core.Contracts;
using NotePadPSD.Core.Macros;
using NotePadPSD.Core.Search;
using Xunit;

namespace NotePadPSD.Tests;

public sealed class SearchAndMacroTests : IDisposable
{
    private readonly string _tempRoot;

    public SearchAndMacroTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "NotePadPSD_SearchMacroTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Search_NormalMode_FindsAllOccurrencesWithLineAndColumn()
    {
        var engine = new SearchEngine();
        string text = "alpha beta\ngamma alpha\ndelta";

        IReadOnlyList<SearchMatch> matches = engine.Search(text, new SearchOptions("alpha", SearchMode.Normal));

        Assert.Equal(2, matches.Count);
        Assert.Equal(1, matches[0].LineNumber);
        Assert.Equal(1, matches[0].ColumnNumber);
        Assert.Equal("alpha beta", matches[0].LineText);
        Assert.Equal(2, matches[1].LineNumber);
        Assert.Equal(7, matches[1].ColumnNumber);
        Assert.Equal("gamma alpha", matches[1].LineText);
    }

    [Fact]
    public void SearchAndReplace_ExtendedMode_SupportsNewlineTabAndHexEscapes()
    {
        var engine = new SearchEngine();
        string text = "col1\tcol2\nA_end";

        IReadOnlyList<SearchMatch> tabMatches = engine.Search(text, new SearchOptions(@"\t", SearchMode.Extended));
        Assert.Single(tabMatches);
        Assert.Equal("\t", tabMatches[0].MatchedText);

        IReadOnlyList<SearchMatch> hexMatches = engine.Search(text, new SearchOptions(@"\n\x41_", SearchMode.Extended));
        Assert.Single(hexMatches);
        Assert.Equal("\nA_", hexMatches[0].MatchedText);

        ReplaceResult replaced = engine.ReplaceAll(text, new SearchOptions(@"\t", SearchMode.Extended), @"\n");
        Assert.Equal(1, replaced.ReplacementCount);
        Assert.Equal("col1\ncol2\nA_end", replaced.NewText);
    }

    [Fact]
    public void ReplaceAll_RegexMode_SupportsCaptureGroupReplacement()
    {
        var engine = new SearchEngine();
        string text = "user_01: Alice\nuser_02: Bob";

        ReplaceResult result = engine.ReplaceAll(
            text,
            new SearchOptions(@"user_(\d+):\s+(\w+)", SearchMode.Regex),
            "$2 (#$1)");

        Assert.Equal(2, result.ReplacementCount);
        Assert.Equal("Alice (#01)\nBob (#02)", result.NewText);
    }

    [Fact]
    public void Search_MatchCaseAndWholeWord_FilterCorrectly()
    {
        var engine = new SearchEngine();
        string text = "Cat catalog cat caterpillar CAT";

        var caseSensitive = engine.Search(text, new SearchOptions("Cat", SearchMode.Normal, MatchCase: true));
        Assert.Single(caseSensitive);
        Assert.Equal(1, caseSensitive[0].ColumnNumber);

        var wholeWord = engine.Search(text, new SearchOptions("cat", SearchMode.Normal, MatchCase: false, WholeWord: true));
        Assert.Equal(3, wholeWord.Count);
        Assert.Equal(new[] { "Cat", "cat", "CAT" }, wholeWord.Select(m => m.MatchedText).ToArray());

        ReplaceResult wholeWordReplace = engine.ReplaceAll(
            text,
            new SearchOptions("cat", SearchMode.Normal, MatchCase: false, WholeWord: true),
            "dog");
        Assert.Equal(3, wholeWordReplace.ReplacementCount);
        Assert.Equal("dog catalog dog caterpillar dog", wholeWordReplace.NewText);
    }

    [Fact]
    public async Task FindInFilesAsync_FiltersExtensionsSkipsBinariesAndReportsProgress()
    {
        string subDir = Path.Combine(_tempRoot, "nested");
        Directory.CreateDirectory(subDir);

        string csFile = Path.Combine(_tempRoot, "Sample.cs");
        string txtFile = Path.Combine(subDir, "Notes.txt");
        string mdFile = Path.Combine(subDir, "Ignored.md");
        string binFile = Path.Combine(_tempRoot, "Binary.bin");

        await File.WriteAllTextAsync(csFile, "public class TargetClass { }\n");
        await File.WriteAllTextAsync(txtFile, "line1\nTargetClass reference\n");
        await File.WriteAllTextAsync(mdFile, "TargetClass in markdown\n");
        await File.WriteAllBytesAsync(binFile, [0x00, 0x01, 0x02, (byte)'T', (byte)'a', (byte)'r', (byte)'g', (byte)'e', (byte)'t']);

        var reportedFiles = new List<string>();
        var progress = new SyncProgress<string>(f => reportedFiles.Add(f));
        var engine = new SearchEngine();

        IReadOnlyList<FileSearchHit> hits = await engine.FindInFilesAsync(
            _tempRoot,
            "*.cs;*.txt",
            new SearchOptions("TargetClass", SearchMode.Normal, MatchCase: true),
            progress);

        Assert.Equal(2, hits.Count);
        Assert.Contains(hits, h => h.FilePath == csFile && h.LineNumber == 1);
        Assert.Contains(hits, h => h.FilePath == txtFile && h.LineNumber == 2);
        Assert.DoesNotContain(hits, h => h.FilePath == mdFile);
        Assert.Equal(2, reportedFiles.Count);
    }

    [Fact]
    public async Task MacroEngine_RecordStopPlayNTimesPlayUntilEofAndSaveLoad()
    {
        var macroEngine = new MacroEngine();
        Assert.False(macroEngine.IsRecording);

        macroEngine.StartRecording();
        Assert.True(macroEngine.IsRecording);

        macroEngine.RecordStep(new MacroStep("InsertText", "// "));
        macroEngine.RecordStep(new MacroStep("MoveToNextLine"));
        MacroDefinition macro = macroEngine.StopRecording("CommentLine");

        Assert.False(macroEngine.IsRecording);
        Assert.Equal("CommentLine", macro.Name);
        Assert.Equal(2, macro.Steps.Count);

        // Play N times
        var targetN = new FakeMacroTarget(["line1", "line2", "line3", "line4"]);
        await macroEngine.PlayAsync(macro, targetN, repeatCount: 2);
        Assert.Equal(new[] { "// line1", "// line2", "line3", "line4" }, targetN.Lines);

        // Play until EOF
        var targetEof = new FakeMacroTarget(["a", "b", "c"]);
        await macroEngine.PlayAsync(macro, targetEof, untilEof: true);
        Assert.Equal(new[] { "// a", "// b", "// c" }, targetEof.Lines);
        Assert.True(targetEof.IsAtEndOfFile);

        // Save and load round-trip
        string macroPath = Path.Combine(_tempRoot, "comment_line.macro.json");
        await macroEngine.SaveMacroAsync(macro, macroPath);
        MacroDefinition loaded = await macroEngine.LoadMacroAsync(macroPath);

        Assert.Equal(macro.Name, loaded.Name);
        Assert.Equal(macro.Steps.Count, loaded.Steps.Count);

        var targetLoaded = new FakeMacroTarget(["x", "y"]);
        await macroEngine.PlayAsync(loaded, targetLoaded, untilEof: true);
        Assert.Equal(new[] { "// x", "// y" }, targetLoaded.Lines);
    }

    private sealed class SyncProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }

    private sealed class FakeMacroTarget(string[] initialLines) : IMacroTarget
    {
        private readonly List<string> _lines = [.. initialLines];
        private int _currentLine;

        public IReadOnlyList<string> Lines => _lines;

        public bool IsAtEndOfFile => _currentLine >= _lines.Count;

        public void InsertText(string text)
        {
            if (_currentLine < _lines.Count)
            {
                _lines[_currentLine] = text + _lines[_currentLine];
            }
        }

        public void ExecuteEditorCommand(string commandName, string? argument = null)
        {
            if (string.Equals(commandName, "ToUpper", StringComparison.OrdinalIgnoreCase) && _currentLine < _lines.Count)
            {
                _lines[_currentLine] = _lines[_currentLine].ToUpperInvariant();
            }
        }

        public bool MoveToNextLine()
        {
            if (_currentLine < _lines.Count)
            {
                _currentLine++;
                return _currentLine < _lines.Count;
            }
            return false;
        }
    }
}
