using System.IO.MemoryMappedFiles;
using System.Text;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.Core.IO;

/// <summary>
/// Provides high-performance file I/O, encoding/EOL detection, and document summary calculation.
/// </summary>
public sealed class FileEngine : IFileEngine
{
    private const long MemoryMapThresholdBytes = 10L * 1024 * 1024;
    private const long LargeFileThresholdBytes = 50L * 1024 * 1024;
    private const long PreviewThresholdBytes = 200L * 1024 * 1024;
    private const int PreviewWindowBytes = 16 * 1024 * 1024;
    private const int SampleSizeBytes = 64 * 1024;
    private const int IoBufferSize = 65536;

    static FileEngine()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <inheritdoc />
    public async Task<DocumentLoadResult> OpenFileAsync(
        string path,
        Encoding? overrideEncoding = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fileInfo = new FileInfo(path);
        if (!fileInfo.Exists)
            throw new FileNotFoundException("Target file was not found.", path);

        long totalBytes = fileInfo.Length;
        bool isReadOnly = fileInfo.IsReadOnly;
        bool isLargeFileMode = totalBytes >= LargeFileThresholdBytes;

        if (totalBytes == 0)
        {
            var emptyEncoding = overrideEncoding ?? new UTF8Encoding(false);
            return new DocumentLoadResult(path, string.Empty, emptyEncoding, EolMode.CRLF, false, 0, 0, isReadOnly);
        }

        int bytesToRead = totalBytes > PreviewThresholdBytes
            ? PreviewWindowBytes
            : (int)totalBytes;

        byte[] buffer = totalBytes >= MemoryMapThresholdBytes
            ? await ReadViaMemoryMappedFileAsync(path, bytesToRead, ct).ConfigureAwait(false)
            : await ReadViaFileStreamAsync(path, bytesToRead, ct).ConfigureAwait(false);

        int sampleLen = Math.Min(buffer.Length, SampleSizeBytes);
        var (detectedEncoding, detectedEol) = DetectEncodingAndEol(buffer.AsSpan(0, sampleLen));
        Encoding effectiveEncoding = overrideEncoding ?? detectedEncoding;

        int bomLength = GetBomLength(buffer, effectiveEncoding);
        string content = effectiveEncoding.GetString(buffer, bomLength, buffer.Length - bomLength);
        long lineCount = CountLines(content);

        return new DocumentLoadResult(
            path,
            content,
            effectiveEncoding,
            detectedEol,
            isLargeFileMode,
            totalBytes,
            lineCount,
            isReadOnly);
    }

    /// <inheritdoc />
    public async Task SaveFileAsync(
        string path,
        string content,
        Encoding encoding,
        EolMode eol,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(encoding);

        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        string normalized = ConvertEol(content, eol);

        await using var fs = new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            IoBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var buffered = new BufferedStream(fs, IoBufferSize);
        await using var writer = new StreamWriter(buffered, encoding, IoBufferSize, leaveOpen: true);

        await writer.WriteAsync(normalized.AsMemory(), ct).ConfigureAwait(false);
        await writer.FlushAsync(ct).ConfigureAwait(false);
        await buffered.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public (Encoding Encoding, EolMode Eol) DetectEncodingAndEol(ReadOnlySpan<byte> sample)
    {
        Encoding encoding = DetectEncoding(sample);
        int bomLength = GetBomLength(sample, encoding);
        EolMode eol = DetectEol(sample[bomLength..], encoding);
        return (encoding, eol);
    }

    /// <inheritdoc />
    public string ConvertEol(string text, EolMode target)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        string targetSeq = target switch
        {
            EolMode.CRLF => "\r\n",
            EolMode.LF => "\n",
            EolMode.CR => "\r",
            _ => "\r\n"
        };

        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                sb.Append(targetSeq);
            }
            else if (c == '\n')
            {
                sb.Append(targetSeq);
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    /// <inheritdoc />
    public DocumentSummary GetSummary(string text, long byteCount)
    {
        if (string.IsNullOrEmpty(text))
            return new DocumentSummary(0, 0, 0, 0, byteCount);

        long lines = 1;
        long words = 0;
        long charsWithoutSpaces = 0;
        bool inWord = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                lines++;
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                inWord = false;
                continue;
            }

            if (c == '\n')
            {
                lines++;
                inWord = false;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                inWord = false;
            }
            else
            {
                charsWithoutSpaces++;
                if (!inWord)
                {
                    words++;
                    inWord = true;
                }
            }
        }

        return new DocumentSummary(lines, words, text.Length, charsWithoutSpaces, byteCount);
    }

    private static async Task<byte[]> ReadViaFileStreamAsync(string path, int byteCount, CancellationToken ct)
    {
        byte[] buffer = GC.AllocateUninitializedArray<byte>(byteCount);
        await using var fs = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            IoBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        int offset = 0;
        while (offset < byteCount)
        {
            int read = await fs.ReadAsync(buffer.AsMemory(offset, byteCount - offset), ct).ConfigureAwait(false);
            if (read == 0)
                break;
            offset += read;
        }

        return offset == byteCount ? buffer : buffer[..offset];
    }

    private static async Task<byte[]> ReadViaMemoryMappedFileAsync(string path, int byteCount, CancellationToken ct)
    {
        byte[] buffer = GC.AllocateUninitializedArray<byte>(byteCount);
        await using var fs = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            IoBufferSize,
            FileOptions.SequentialScan);

        using var mmf = MemoryMappedFile.CreateFromFile(
            fs,
            null,
            0,
            MemoryMappedFileAccess.Read,
            HandleInheritability.None,
            leaveOpen: true);

        await using var view = mmf.CreateViewStream(0, byteCount, MemoryMappedFileAccess.Read);
        await using var buffered = new BufferedStream(view, IoBufferSize);

        int offset = 0;
        while (offset < byteCount)
        {
            int read = await buffered.ReadAsync(buffer.AsMemory(offset, byteCount - offset), ct).ConfigureAwait(false);
            if (read == 0)
                break;
            offset += read;
        }

        return offset == byteCount ? buffer : buffer[..offset];
    }

    private static Encoding DetectEncoding(ReadOnlySpan<byte> sample)
    {
        if (sample.Length >= 3 && sample[0] == 0xEF && sample[1] == 0xBB && sample[2] == 0xBF)
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

        if (sample.Length >= 2)
        {
            if (sample[0] == 0xFF && sample[1] == 0xFE)
                return Encoding.Unicode;
            if (sample[0] == 0xFE && sample[1] == 0xFF)
                return Encoding.BigEndianUnicode;
        }

        bool hasNonAscii = false;
        bool validUtf8 = true;
        int i = 0;

        while (i < sample.Length)
        {
            byte b = sample[i];
            if (b <= 0x7F)
            {
                i++;
                continue;
            }

            hasNonAscii = true;
            int expectedSeqLen = GetUtf8SequenceLength(b);
            if (expectedSeqLen == 0)
            {
                validUtf8 = false;
                break;
            }

            if (i + expectedSeqLen > sample.Length)
                break;

            if (!IsValidUtf8Sequence(sample.Slice(i, expectedSeqLen)))
            {
                validUtf8 = false;
                break;
            }

            i += expectedSeqLen;
        }

        if (!hasNonAscii)
            return Encoding.ASCII;

        return validUtf8
            ? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            : Encoding.GetEncoding(1252);
    }

    private static int GetUtf8SequenceLength(byte lead)
    {
        if (lead is >= 0xC2 and <= 0xDF) return 2;
        if (lead is >= 0xE0 and <= 0xEF) return 3;
        if (lead is >= 0xF0 and <= 0xF4) return 4;
        return 0;
    }

    private static bool IsValidUtf8Sequence(ReadOnlySpan<byte> seq)
    {
        byte b0 = seq[0];
        byte b1 = seq[1];

        if (seq.Length == 2)
            return b1 is >= 0x80 and <= 0xBF;

        byte b2 = seq[2];
        if (seq.Length == 3)
        {
            bool validSecond = b0 switch
            {
                0xE0 => b1 is >= 0xA0 and <= 0xBF,
                0xED => b1 is >= 0x80 and <= 0x9F,
                _ => b1 is >= 0x80 and <= 0xBF
            };
            return validSecond && b2 is >= 0x80 and <= 0xBF;
        }

        byte b3 = seq[3];
        bool validFourSecond = b0 switch
        {
            0xF0 => b1 is >= 0x90 and <= 0xBF,
            0xF4 => b1 is >= 0x80 and <= 0x8F,
            _ => b1 is >= 0x80 and <= 0xBF
        };
        return validFourSecond && b2 is >= 0x80 and <= 0xBF && b3 is >= 0x80 and <= 0xBF;
    }

    private static EolMode DetectEol(ReadOnlySpan<byte> data, Encoding encoding)
    {
        int crlf = 0;
        int lf = 0;
        int cr = 0;

        if (encoding.CodePage is 1200 or 1201)
        {
            bool bigEndian = encoding.CodePage == 1201;
            for (int i = 0; i + 1 < data.Length; i += 2)
            {
                ushort ch = bigEndian
                    ? (ushort)((data[i] << 8) | data[i + 1])
                    : (ushort)(data[i] | (data[i + 1] << 8));

                if (ch == '\r')
                {
                    if (i + 3 < data.Length)
                    {
                        ushort next = bigEndian
                            ? (ushort)((data[i + 2] << 8) | data[i + 3])
                            : (ushort)(data[i + 2] | (data[i + 3] << 8));
                        if (next == '\n')
                        {
                            crlf++;
                            i += 2;
                            continue;
                        }
                    }
                    cr++;
                }
                else if (ch == '\n')
                {
                    lf++;
                }
            }
        }
        else
        {
            for (int i = 0; i < data.Length; i++)
            {
                if (data[i] == (byte)'\r')
                {
                    if (i + 1 < data.Length && data[i + 1] == (byte)'\n')
                    {
                        crlf++;
                        i++;
                    }
                    else
                    {
                        cr++;
                    }
                }
                else if (data[i] == (byte)'\n')
                {
                    lf++;
                }
            }
        }

        if (crlf == 0 && lf == 0 && cr == 0)
            return EolMode.CRLF;

        if (crlf >= lf && crlf >= cr)
            return EolMode.CRLF;
        return lf >= cr ? EolMode.LF : EolMode.CR;
    }

    private static int GetBomLength(ReadOnlySpan<byte> data, Encoding encoding)
    {
        ReadOnlySpan<byte> preamble = encoding.Preamble;
        if (preamble.Length > 0 && data.Length >= preamble.Length && data[..preamble.Length].SequenceEqual(preamble))
            return preamble.Length;
        return 0;
    }

    private static long CountLines(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        long lines = 1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                lines++;
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
            }
            else if (text[i] == '\n')
            {
                lines++;
            }
        }
        return lines;
    }
}

/// <summary>
/// Provides memory-efficient chunked line-offset indexing and streaming for very large files (500MB to 2GB+).
/// </summary>
public sealed class LargeFileReader : IDisposable
{
    private const int DefaultCheckpointStride = 256;
    private const int DefaultChunkBytes = 4 * 1024 * 1024;
    private const int SampleBytes = 64 * 1024;

    private readonly FileStream _stream;
    private readonly MemoryMappedFile? _mmf;
    private readonly List<long> _lineCheckpoints = new();
    private readonly int _checkpointStride;
    private readonly int _chunkSize;
    private bool _disposed;

    /// <summary>
    /// Gets the path of the opened file.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// Gets the total size of the file in bytes.
    /// </summary>
    public long TotalBytes { get; }

    /// <summary>
    /// Gets the detected or specified text encoding.
    /// </summary>
    public Encoding Encoding { get; }

    /// <summary>
    /// Gets the detected end-of-line mode.
    /// </summary>
    public EolMode Eol { get; }

    /// <summary>
    /// Gets the total number of lines discovered after indexing.
    /// </summary>
    public long TotalLines { get; private set; }

    /// <summary>
    /// Gets whether the line index has been built.
    /// </summary>
    public bool IsIndexed { get; private set; }

    /// <summary>
    /// Initializes a new <see cref="LargeFileReader"/> for the specified file.
    /// </summary>
    public LargeFileReader(
        string filePath,
        Encoding? encoding = null,
        int checkpointStride = DefaultCheckpointStride,
        int chunkSize = DefaultChunkBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (checkpointStride < 1)
            throw new ArgumentOutOfRangeException(nameof(checkpointStride));
        if (chunkSize < 4096)
            throw new ArgumentOutOfRangeException(nameof(chunkSize));

        FilePath = filePath;
        _checkpointStride = checkpointStride;
        _chunkSize = chunkSize;

        _stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            65536,
            FileOptions.SequentialScan);
        TotalBytes = _stream.Length;

        if (TotalBytes > 0)
        {
            _mmf = MemoryMappedFile.CreateFromFile(
                _stream,
                null,
                0,
                MemoryMappedFileAccess.Read,
                HandleInheritability.None,
                leaveOpen: true);

            int sampleLen = (int)Math.Min(TotalBytes, SampleBytes);
            byte[] sample = new byte[sampleLen];
            _stream.ReadExactly(sample, 0, sampleLen);
            _stream.Position = 0;

            var engine = new FileEngine();
            var (detectedEnc, detectedEol) = engine.DetectEncodingAndEol(sample);
            Encoding = encoding ?? detectedEnc;
            Eol = detectedEol;
        }
        else
        {
            Encoding = encoding ?? new UTF8Encoding(false);
            Eol = EolMode.CRLF;
        }
    }

    /// <summary>
    /// Scans the file in chunks to build a compact checkpointed line-offset index.
    /// </summary>
    public async Task BuildLineIndexAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _lineCheckpoints.Clear();
        TotalLines = 0;

        if (TotalBytes == 0 || _mmf is null)
        {
            IsIndexed = true;
            progress?.Report(1.0);
            return;
        }

        int bomLength = Encoding.Preamble.Length;
        long startOffset = 0;
        if (bomLength > 0 && TotalBytes >= bomLength)
        {
            byte[] head = await ReadChunkBytesAsync(0, bomLength, ct).ConfigureAwait(false);
            if (head.AsSpan().SequenceEqual(Encoding.Preamble))
                startOffset = bomLength;
        }

        _lineCheckpoints.Add(startOffset);
        long lineCount = 1;
        long offset = startOffset;
        byte[] buffer = GC.AllocateUninitializedArray<byte>(_chunkSize);
        bool prevWasCr = false;

        await using var view = _mmf.CreateViewStream(startOffset, TotalBytes - startOffset, MemoryMappedFileAccess.Read);
        await using var buffered = new BufferedStream(view, 65536);

        while (offset < TotalBytes)
        {
            ct.ThrowIfCancellationRequested();
            int read = await buffered.ReadAsync(buffer.AsMemory(0, _chunkSize), ct).ConfigureAwait(false);
            if (read == 0)
                break;

            for (int i = 0; i < read; i++)
            {
                byte b = buffer[i];
                if (prevWasCr)
                {
                    prevWasCr = false;
                    if (b == (byte)'\n')
                    {
                        RecordLineBoundary(offset + i + 1, ref lineCount);
                        continue;
                    }
                    RecordLineBoundary(offset + i, ref lineCount);
                }

                if (b == (byte)'\r')
                {
                    prevWasCr = true;
                }
                else if (b == (byte)'\n')
                {
                    RecordLineBoundary(offset + i + 1, ref lineCount);
                }
            }

            offset += read;
            progress?.Report((double)offset / TotalBytes);
        }

        if (prevWasCr)
            RecordLineBoundary(TotalBytes, ref lineCount);

        TotalLines = lineCount;
        IsIndexed = true;
        progress?.Report(1.0);
    }

    /// <summary>
    /// Reads a range of lines starting at the specified zero-based line index.
    /// </summary>
    public async Task<IReadOnlyList<string>> ReadLinesAsync(
        long startLine,
        int lineCount,
        CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!IsIndexed)
            await BuildLineIndexAsync(null, ct).ConfigureAwait(false);

        if (startLine < 0)
            throw new ArgumentOutOfRangeException(nameof(startLine));
        if (lineCount <= 0 || TotalBytes == 0 || _mmf is null || startLine >= TotalLines)
            return Array.Empty<string>();

        int checkpointIdx = (int)(startLine / _checkpointStride);
        long currentLine = (long)checkpointIdx * _checkpointStride;
        long bytePos = _lineCheckpoints[checkpointIdx];

        long remaining = TotalBytes - bytePos;
        await using var view = _mmf.CreateViewStream(bytePos, remaining, MemoryMappedFileAccess.Read);
        await using var buffered = new BufferedStream(view, 65536);
        using var reader = new StreamReader(buffered, Encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 65536);

        while (currentLine < startLine)
        {
            ct.ThrowIfCancellationRequested();
            if (await reader.ReadLineAsync(ct).ConfigureAwait(false) is null)
                return Array.Empty<string>();
            currentLine++;
        }

        var result = new List<string>(lineCount);
        for (int i = 0; i < lineCount; i++)
        {
            ct.ThrowIfCancellationRequested();
            string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null)
                break;
            result.Add(line);
        }

        return result;
    }

    /// <summary>
    /// Reads and decodes a raw byte window from the specified file offset.
    /// </summary>
    public async Task<string> ReadChunkAsync(long byteOffset, int byteLength, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (byteOffset < 0 || byteOffset > TotalBytes)
            throw new ArgumentOutOfRangeException(nameof(byteOffset));
        if (byteLength <= 0 || _mmf is null || byteOffset == TotalBytes)
            return string.Empty;

        int clampedLength = (int)Math.Min(byteLength, TotalBytes - byteOffset);
        byte[] bytes = await ReadChunkBytesAsync(byteOffset, clampedLength, ct).ConfigureAwait(false);
        return Encoding.GetString(bytes);
    }

    private void RecordLineBoundary(long nextLineByteOffset, ref long lineCount)
    {
        if (lineCount % _checkpointStride == 0)
            _lineCheckpoints.Add(nextLineByteOffset);
        lineCount++;
    }

    private async Task<byte[]> ReadChunkBytesAsync(long offset, int length, CancellationToken ct)
    {
        if (_mmf is null)
            return Array.Empty<byte>();

        byte[] buffer = GC.AllocateUninitializedArray<byte>(length);
        await using var view = _mmf.CreateViewStream(offset, length, MemoryMappedFileAccess.Read);
        int readTotal = 0;
        while (readTotal < length)
        {
            int read = await view.ReadAsync(buffer.AsMemory(readTotal, length - readTotal), ct).ConfigureAwait(false);
            if (read == 0)
                break;
            readTotal += read;
        }
        return readTotal == length ? buffer : buffer[..readTotal];
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _mmf?.Dispose();
        _stream.Dispose();
    }
}

/// <summary>
/// Monitors a file for appended content (tail -f) using FileSystemWatcher combined with polling fallback.
/// </summary>
public sealed class FileMonitorService : IDisposable
{
    private readonly object _sync = new();
    private FileSystemWatcher? _watcher;
    private PeriodicTimer? _pollTimer;
    private CancellationTokenSource? _cts;
    private string? _filePath;
    private Encoding _encoding = new UTF8Encoding(false);
    private long _lastOffset;
    private bool _disposed;

    /// <summary>
    /// Raised when new text is appended to the monitored file.
    /// </summary>
    public event EventHandler<string>? ContentAppended;

    /// <summary>
    /// Raised when the monitored file is truncated or recreated.
    /// </summary>
    public event EventHandler? FileReset;

    /// <summary>
    /// Gets whether monitoring is currently active.
    /// </summary>
    public bool IsMonitoring => _cts is { IsCancellationRequested: false };

    /// <summary>
    /// Starts monitoring the specified file for appended content.
    /// </summary>
    public void Start(string filePath, Encoding? encoding = null, bool fromEnd = true, int pollIntervalMs = 500)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        Stop();

        string fullPath = Path.GetFullPath(filePath);
        string? directory = Path.GetDirectoryName(fullPath);
        string fileName = Path.GetFileName(fullPath);
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(fileName))
            throw new ArgumentException("Invalid file path for monitoring.", nameof(filePath));

        _filePath = fullPath;
        _encoding = encoding ?? new UTF8Encoding(false);
        _lastOffset = fromEnd && File.Exists(fullPath) ? new FileInfo(fullPath).Length : 0;

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _watcher = new FileSystemWatcher(directory, fileName)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true
        };
        _watcher.Changed += (_, _) => _ = CheckForUpdatesAsync(ct);
        _watcher.Created += (_, _) => _ = CheckForUpdatesAsync(ct);

        _pollTimer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(100, pollIntervalMs)));
        _ = RunPollLoopAsync(_pollTimer, ct);
    }

    /// <summary>
    /// Stops monitoring the active file.
    /// </summary>
    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;

        _watcher?.Dispose();
        _watcher = null;

        _pollTimer?.Dispose();
        _pollTimer = null;
    }

    private async Task RunPollLoopAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                await CheckForUpdatesAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task CheckForUpdatesAsync(CancellationToken ct)
    {
        string? path = _filePath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return;

        string? appendedText = null;
        bool wasReset = false;

        try
        {
            await using var fs = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                4096,
                FileOptions.Asynchronous);

            long length = fs.Length;
            long readFrom;

            lock (_sync)
            {
                if (length < _lastOffset)
                {
                    _lastOffset = 0;
                    wasReset = true;
                }

                if (length == _lastOffset)
                    return;

                readFrom = _lastOffset;
                _lastOffset = length;
            }

            int toRead = (int)Math.Min(length - readFrom, int.MaxValue);
            byte[] buffer = GC.AllocateUninitializedArray<byte>(toRead);
            fs.Position = readFrom;

            int offset = 0;
            while (offset < toRead)
            {
                int read = await fs.ReadAsync(buffer.AsMemory(offset, toRead - offset), ct).ConfigureAwait(false);
                if (read == 0)
                    break;
                offset += read;
            }

            if (offset > 0)
                appendedText = _encoding.GetString(buffer, 0, offset);
        }
        catch (IOException)
        {
            return;
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (wasReset)
            FileReset?.Invoke(this, EventArgs.Empty);

        if (!string.IsNullOrEmpty(appendedText))
            ContentAppended?.Invoke(this, appendedText);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Stop();
    }
}
