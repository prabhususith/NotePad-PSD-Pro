using System.Text;

namespace NotePadPSD.Features;

/// <summary>
/// Represents a single formatted row in a hexadecimal view.
/// </summary>
public sealed record HexRow(
    long Offset,
    string OffsetHex,
    string BytesHex,
    string AsciiText,
    byte[] RawBytes);

/// <summary>
/// Converts binary buffers and streams into structured hex rows and supports in-place byte patching.
/// </summary>
public sealed class HexEditorService
{
    public const int DefaultBytesPerRow = 16;

    /// <summary>
    /// Formats a byte array into hex rows.
    /// </summary>
    public IReadOnlyList<HexRow> ReadRows(byte[] data, int bytesPerRow = DefaultBytesPerRow, long baseOffset = 0)
    {
        ArgumentNullException.ThrowIfNull(data);
        ValidateBytesPerRow(bytesPerRow);

        if (data.Length == 0)
        {
            return Array.Empty<HexRow>();
        }

        var rowCount = (data.Length + bytesPerRow - 1) / bytesPerRow;
        var rows = new List<HexRow>(rowCount);

        for (var i = 0; i < data.Length; i += bytesPerRow)
        {
            var length = Math.Min(bytesPerRow, data.Length - i);
            var slice = new byte[length];
            Buffer.BlockCopy(data, i, slice, 0, length);
            rows.Add(CreateRow(baseOffset + i, slice));
        }

        return rows;
    }

    /// <summary>
    /// Reads bytes from a stream starting at its current position and formats them into hex rows.
    /// </summary>
    public IReadOnlyList<HexRow> ReadRows(Stream stream, int bytesPerRow = DefaultBytesPerRow, long maxBytes = -1)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ValidateBytesPerRow(bytesPerRow);

        var rows = new List<HexRow>();
        var buffer = new byte[bytesPerRow];
        var currentOffset = stream.CanSeek ? stream.Position : 0L;
        long totalRead = 0;

        while (maxBytes < 0 || totalRead < maxBytes)
        {
            var toRead = bytesPerRow;
            if (maxBytes >= 0)
            {
                var remaining = maxBytes - totalRead;
                if (remaining < toRead)
                {
                    toRead = (int)remaining;
                }
            }

            if (toRead <= 0)
            {
                break;
            }

            var bytesRead = ReadExactOrEof(stream, buffer, toRead);
            if (bytesRead == 0)
            {
                break;
            }

            var rowBytes = new byte[bytesRead];
            Buffer.BlockCopy(buffer, 0, rowBytes, 0, bytesRead);
            rows.Add(CreateRow(currentOffset, rowBytes));

            currentOffset += bytesRead;
            totalRead += bytesRead;
        }

        return rows;
    }

    /// <summary>
    /// Reads a range of bytes from a file on disk into hex rows.
    /// </summary>
    public IReadOnlyList<HexRow> ReadFileRows(
        string filePath,
        int bytesPerRow = DefaultBytesPerRow,
        long offset = 0,
        long maxBytes = -1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), "Offset must be non-negative.");
        }

        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (offset > 0 && stream.CanSeek)
        {
            stream.Seek(offset, SeekOrigin.Begin);
        }

        return ReadRows(stream, bytesPerRow, maxBytes);
    }

    /// <summary>
    /// Patches a single byte in the provided buffer at the specified offset.
    /// </summary>
    public void PatchByte(byte[] buffer, int offset, byte newValue)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if ((uint)offset >= (uint)buffer.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), $"Offset {offset} is outside buffer bounds [0, {buffer.Length}).");
        }

        buffer[offset] = newValue;
    }

    /// <summary>
    /// Attempts to patch a single byte in the provided buffer without throwing on out-of-range offsets.
    /// </summary>
    public bool TryPatchByte(byte[]? buffer, int offset, byte newValue)
    {
        if (buffer is null || (uint)offset >= (uint)buffer.Length)
        {
            return false;
        }

        buffer[offset] = newValue;
        return true;
    }

    private static int ReadExactOrEof(Stream stream, byte[] buffer, int count)
    {
        var total = 0;
        while (total < count)
        {
            var read = stream.Read(buffer, total, count - total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static HexRow CreateRow(long offset, byte[] rawBytes)
    {
        var offsetHex = offset > uint.MaxValue
            ? offset.ToString("X16")
            : offset.ToString("X8");

        var hexBuilder = new StringBuilder(rawBytes.Length * 3);
        var asciiBuilder = new StringBuilder(rawBytes.Length);

        for (var i = 0; i < rawBytes.Length; i++)
        {
            var b = rawBytes[i];
            if (i > 0)
            {
                hexBuilder.Append(' ');
            }

            hexBuilder.Append(b.ToString("X2"));
            asciiBuilder.Append(b is >= 0x20 and <= 0x7E ? (char)b : '.');
        }

        return new HexRow(
            offset,
            offsetHex,
            hexBuilder.ToString(),
            asciiBuilder.ToString(),
            rawBytes);
    }

    private static void ValidateBytesPerRow(int bytesPerRow)
    {
        if (bytesPerRow <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bytesPerRow), "Bytes per row must be greater than zero.");
        }
    }
}
