using System.IO;
using System.Text;
using NotePadPSD.Core.Config;
using NotePadPSD.Core.Contracts;
using NotePadPSD.Core.IO;
using NotePadPSD.Core.Text;
using Xunit;

namespace NotePadPSD.Tests;

public sealed class FileAndConfigTests : IDisposable
{
    private readonly string _tempRoot;

    public FileAndConfigTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "NotePadPSD_FileConfigTests_" + Guid.NewGuid().ToString("N"));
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
    public void DetectEncodingAndEol_DetectsUtf8BomAndCrlf()
    {
        var engine = new FileEngine();
        byte[] bom = [0xEF, 0xBB, 0xBF];
        byte[] body = Encoding.UTF8.GetBytes("line1\r\nline2\r\n");
        byte[] sample = [.. bom, .. body];

        var (encoding, eol) = engine.DetectEncodingAndEol(sample);

        Assert.Equal(65001, encoding.CodePage);
        Assert.Equal(3, encoding.GetPreamble().Length);
        Assert.Equal(EolMode.CRLF, eol);
    }

    [Fact]
    public void DetectEncodingAndEol_DetectsUtf8WithoutBomAndLf()
    {
        var engine = new FileEngine();
        byte[] sample = Encoding.UTF8.GetBytes("cafe\u00e9\nline2\n");

        var (encoding, eol) = engine.DetectEncodingAndEol(sample);

        Assert.Equal(65001, encoding.CodePage);
        Assert.Empty(encoding.GetPreamble());
        Assert.Equal(EolMode.LF, eol);
    }

    [Fact]
    public void DetectEncodingAndEol_DetectsUtf16LeAndCr()
    {
        var engine = new FileEngine();
        byte[] preamble = Encoding.Unicode.GetPreamble();
        byte[] body = Encoding.Unicode.GetBytes("alpha\rbeta\r");
        byte[] sample = [.. preamble, .. body];

        var (encoding, eol) = engine.DetectEncodingAndEol(sample);

        Assert.Equal(1200, encoding.CodePage);
        Assert.Equal(EolMode.CR, eol);
    }

    [Fact]
    public void DetectEncodingAndEol_DetectsUtf16BeAndLf()
    {
        var engine = new FileEngine();
        byte[] preamble = Encoding.BigEndianUnicode.GetPreamble();
        byte[] body = Encoding.BigEndianUnicode.GetBytes("alpha\nbeta\n");
        byte[] sample = [.. preamble, .. body];

        var (encoding, eol) = engine.DetectEncodingAndEol(sample);

        Assert.Equal(1201, encoding.CodePage);
        Assert.Equal(EolMode.LF, eol);
    }

    [Fact]
    public void DetectEncodingAndEol_DetectsWindows1252()
    {
        var engine = new FileEngine();
        // 0x93 and 0x94 are smart quotes in Windows-1252 and invalid UTF-8 lead bytes.
        byte[] sample = [(byte)'"', 0x93, (byte)'h', (byte)'i', 0x94, (byte)'\r', (byte)'\n'];

        var (encoding, eol) = engine.DetectEncodingAndEol(sample);

        Assert.Equal(1252, encoding.CodePage);
        Assert.Equal(EolMode.CRLF, eol);
    }

    [Theory]
    [InlineData("a\r\nb\nc\rd", EolMode.CRLF, "a\r\nb\r\nc\r\nd")]
    [InlineData("a\r\nb\nc\rd", EolMode.LF, "a\nb\nc\nd")]
    [InlineData("a\r\nb\nc\rd", EolMode.CR, "a\rb\rc\rd")]
    public void ConvertEol_NormalizesAllLineEndings(string input, EolMode target, string expected)
    {
        var engine = new FileEngine();
        string actual = engine.ConvertEol(input, target);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task SaveAndOpenFileAsync_RoundTripsContentEncodingAndEol()
    {
        var engine = new FileEngine();
        string path = Path.Combine(_tempRoot, "roundtrip.txt");
        string content = "hello world\nsecond line";
        var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

        await engine.SaveFileAsync(path, content, utf8Bom, EolMode.LF);
        DocumentLoadResult loaded = await engine.OpenFileAsync(path);

        Assert.Equal("hello world\nsecond line", loaded.Content);
        Assert.Equal(65001, loaded.Encoding.CodePage);
        Assert.Equal(3, loaded.Encoding.GetPreamble().Length);
        Assert.Equal(EolMode.LF, loaded.Eol);
        Assert.False(loaded.IsLargeFileMode);
        Assert.Equal(2, loaded.TotalLines);
    }

    [Fact]
    public void GetSummary_ComputesLineWordCharAndByteCounts()
    {
        var engine = new FileEngine();
        string text = "Hello world\r\nSecond line\nThird";
        long byteCount = Encoding.UTF8.GetByteCount(text);

        DocumentSummary summary = engine.GetSummary(text, byteCount);

        Assert.Equal(3, summary.Lines);
        Assert.Equal(5, summary.Words);
        Assert.Equal(text.Length, summary.Characters);
        Assert.Equal(25, summary.CharactersWithoutSpaces);
        Assert.Equal(byteCount, summary.Bytes);

        DocumentSummary empty = engine.GetSummary(string.Empty, 0);
        Assert.Equal(0, empty.Lines);
        Assert.Equal(0, empty.Words);
        Assert.Equal(0, empty.Characters);
        Assert.Equal(0, empty.CharactersWithoutSpaces);
        Assert.Equal(0, empty.Bytes);
    }

    [Fact]
    public async Task LargeFileReader_IndexesAndReadsMultiMbSyntheticFile()
    {
        string largeFile = Path.Combine(_tempRoot, "synthetic_large.log");
        const int lineCount = 60_000;

        await using (var writer = new StreamWriter(largeFile, false, new UTF8Encoding(false), 65536))
        {
            for (int i = 0; i < lineCount; i++)
            {
                await writer.WriteAsync($"Line_{i:D6}: payload_0123456789_abcdef_0123456789\n");
            }
        }

        long fileSize = new FileInfo(largeFile).Length;
        Assert.True(fileSize > 2 * 1024 * 1024, $"Expected > 2 MB synthetic file, got {fileSize} bytes.");

        double lastProgress = 0;
        var progress = new Progress<double>(p => lastProgress = p);

        using var reader = new LargeFileReader(largeFile, checkpointStride: 256, chunkSize: 65536);
        await reader.BuildLineIndexAsync(progress);

        Assert.True(reader.IsIndexed);
        Assert.Equal(fileSize, reader.TotalBytes);
        // Trailing '\n' creates an empty final line entry after line 59999 -> lineCount + 1 lines
        Assert.Equal(lineCount + 1, reader.TotalLines);
        Assert.Equal(EolMode.LF, reader.Eol);

        IReadOnlyList<string> headLines = await reader.ReadLinesAsync(0, 3);
        Assert.Equal(3, headLines.Count);
        Assert.StartsWith("Line_000000:", headLines[0]);
        Assert.StartsWith("Line_000002:", headLines[2]);

        IReadOnlyList<string> midLines = await reader.ReadLinesAsync(30_000, 5);
        Assert.Equal(5, midLines.Count);
        Assert.StartsWith("Line_030000:", midLines[0]);
        Assert.StartsWith("Line_030004:", midLines[4]);

        IReadOnlyList<string> tailLines = await reader.ReadLinesAsync(lineCount - 2, 2);
        Assert.Equal(2, tailLines.Count);
        Assert.StartsWith($"Line_{lineCount - 2:D6}:", tailLines[0]);
        Assert.StartsWith($"Line_{lineCount - 1:D6}:", tailLines[1]);

        string chunk = await reader.ReadChunkAsync(0, 12);
        Assert.Equal("Line_000000:", chunk);
        Assert.True(lastProgress >= 0.0);
    }

    [Fact]
    public async Task PortableConfigResolver_DetectsDoLocalConfXmlAndPortableFlag()
    {
        string portableByXmlDir = Path.Combine(_tempRoot, "portable_xml");
        Directory.CreateDirectory(portableByXmlDir);
        await File.WriteAllTextAsync(Path.Combine(portableByXmlDir, "doLocalConf.xml"), "<NotepadPlus />");

        var xmlResolver = new PortableConfigResolver(Array.Empty<string>(), portableByXmlDir);
        Assert.True(xmlResolver.IsPortable);
        Assert.Equal(Path.Combine(portableByXmlDir, "config"), xmlResolver.ConfigDirectory);

        string portableByFlagDir = Path.Combine(_tempRoot, "portable_flag");
        Directory.CreateDirectory(portableByFlagDir);

        var flagResolver = new PortableConfigResolver(["--portable"], portableByFlagDir);
        Assert.True(flagResolver.IsPortable);
        Assert.Equal(Path.Combine(portableByFlagDir, "config"), flagResolver.ConfigDirectory);

        flagResolver.EnsureDirectoriesExist();
        Assert.True(Directory.Exists(flagResolver.SessionsDirectory));
        Assert.True(Directory.Exists(flagResolver.BackupsDirectory));

        var settings = new AppSettings
        {
            ThemeId = "monokai",
            FontSize = 14,
            WordWrap = true,
            DefaultEol = EolMode.LF
        };
        await flagResolver.SaveSettingsAsync(settings);
        AppSettings loaded = await flagResolver.LoadSettingsAsync();

        Assert.Equal("monokai", loaded.ThemeId);
        Assert.Equal(14, loaded.FontSize);
        Assert.True(loaded.WordWrap);
        Assert.Equal(EolMode.LF, loaded.DefaultEol);

        string nonPortableDir = Path.Combine(_tempRoot, "installed_mode");
        Directory.CreateDirectory(nonPortableDir);
        var installedResolver = new PortableConfigResolver(Array.Empty<string>(), nonPortableDir);
        Assert.False(installedResolver.IsPortable);
    }

    [Fact]
    public async Task SessionManager_SaveLoadRoundTripAndBackupWriteRead()
    {
        string sessionsDir = Path.Combine(_tempRoot, "sessions");
        string backupsDir = Path.Combine(_tempRoot, "backups");
        var manager = new SessionManager(sessionsDir, backupsDir);

        string backupPath = await manager.WriteBackupAsync("tab-1", "unsaved buffer content");
        Assert.True(File.Exists(backupPath));
        string? readBack = await manager.ReadBackupAsync(backupPath);
        Assert.Equal("unsaved buffer content", readBack);

        var snapshot = new SessionSnapshot
        {
            ActiveViewIndex = 1,
            ActiveTabIndex = 0,
            IsSplitView = true,
            Tabs =
            [
                new SessionTabEntry
                {
                    FilePath = @"C:\code\Program.cs",
                    TempBackupPath = backupPath,
                    Title = "Program.cs",
                    EncodingName = "utf-8",
                    EolMode = EolMode.LF,
                    CaretPosition = 42,
                    ScrollLine = 10,
                    IsDirty = true,
                    IsPinned = true,
                    TabColorHex = "#007ACC",
                    ViewIndex = 1,
                    LanguageId = "csharp"
                }
            ]
        };

        await manager.SaveSessionAsync(snapshot);
        SessionSnapshot restored = await manager.LoadSessionAsync();

        Assert.True(restored.IsSplitView);
        Assert.Equal(1, restored.ActiveViewIndex);
        Assert.Single(restored.Tabs);
        Assert.Equal("Program.cs", restored.Tabs[0].Title);
        Assert.Equal(EolMode.LF, restored.Tabs[0].EolMode);
        Assert.Equal(42, restored.Tabs[0].CaretPosition);
        Assert.True(restored.Tabs[0].IsDirty);
        Assert.True(restored.Tabs[0].IsPinned);
        Assert.Equal("csharp", restored.Tabs[0].LanguageId);

        manager.DeleteBackup(backupPath);
        Assert.False(File.Exists(backupPath));
        Assert.Null(await manager.ReadBackupAsync(backupPath));
    }

    [Fact]
    public void TextManipulation_SortRemoveAndCaseConversions()
    {
        string lexSorted = TextManipulation.SortLines("banana\nApple\ncherry", numeric: false, ascending: true, caseSensitive: false);
        Assert.Equal("Apple\nbanana\ncherry", lexSorted);

        string lexDesc = TextManipulation.SortLines("a\nb\nc", numeric: false, ascending: false);
        Assert.Equal("c\nb\na", lexDesc);

        string numSorted = TextManipulation.SortLines("10\n2\n100\n1", numeric: true, ascending: true);
        Assert.Equal("1\n2\n10\n100", numSorted);

        string deduped = TextManipulation.RemoveDuplicateLines("a\nb\na\nc\nb");
        Assert.Equal("a\nb\nc", deduped);

        string noEmpty = TextManipulation.RemoveEmptyLines("a\n\n  \nb", includeWhitespaceOnly: false);
        Assert.Equal("a\n  \nb", noEmpty);

        string noBlank = TextManipulation.RemoveEmptyLines("a\n\n  \nb", includeWhitespaceOnly: true);
        Assert.Equal("a\nb", noBlank);

        Assert.Equal("HELLO WORLD", TextManipulation.ConvertCase("Hello World", TextCase.Upper));
        Assert.Equal("hello world", TextManipulation.ConvertCase("Hello World", TextCase.Lower));
        Assert.Equal("Hello World", TextManipulation.ConvertCase("hello world", TextCase.Title));
        Assert.Equal("Hello world. Next sentence!", TextManipulation.ConvertCase("hello WORLD. next SENTENCE!", TextCase.Sentence));
        Assert.Equal("hELLO wORLD", TextManipulation.ConvertCase("Hello World", TextCase.Invert));
    }

    [Fact]
    public void TextManipulation_EncodingsAndHashes()
    {
        const string sample = "Hello & <World>?=100%";

        string b64 = TextManipulation.EncodeBase64(sample);
        Assert.Equal(sample, TextManipulation.DecodeBase64(b64));

        string url = TextManipulation.UrlEncode(sample);
        Assert.Equal(sample, TextManipulation.UrlDecode(url));

        string html = TextManipulation.HtmlEncode("<div>a & b</div>");
        Assert.Equal("&lt;div&gt;a &amp; b&lt;/div&gt;", html);
        Assert.Equal("<div>a & b</div>", TextManipulation.HtmlDecode(html));

        Assert.Equal("5d41402abc4b2a76b9719d911017c592", TextManipulation.ComputeHash("hello", HashType.MD5));
        Assert.Equal(
            "2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824",
            TextManipulation.ComputeHash("hello", HashType.SHA256));
    }
}
