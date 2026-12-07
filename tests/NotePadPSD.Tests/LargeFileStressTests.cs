using System.Diagnostics;
using System.IO;
using System.Text;
using NotePadPSD.Core.Contracts;
using NotePadPSD.Core.IO;
using NotePadPSD.Core.Search;
using Xunit;

namespace NotePadPSD.Tests;

public class LargeFileStressTests
{
    [Fact]
    public async Task LargeFile_105MB_OpensStreamsAndSearchesWithoutOom()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"notepadpsd_stress_{Guid.NewGuid():N}.log");
        try
        {
            const string lineTemplate = "2026-12-07T14:55:00Z INFO [Worker-01] Processing synthetic payload item=00001 status=OK\n";
            byte[] lineBytes = Encoding.UTF8.GetBytes(lineTemplate);
            long targetBytes = 105L * 1024 * 1024;
            long written = 0;

            await using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
            {
                byte[] block = new byte[lineBytes.Length * 1000];
                for (int i = 0; i < 1000; i++)
                {
                    Buffer.BlockCopy(lineBytes, 0, block, i * lineBytes.Length, lineBytes.Length);
                }

                while (written < targetBytes)
                {
                    await fs.WriteAsync(block);
                    written += block.Length;
                }
            }

            var sw = Stopwatch.StartNew();
            var engine = new FileEngine();
            DocumentLoadResult loaded = await engine.OpenFileAsync(tempFile);
            Assert.True(loaded.IsLargeFileMode);
            Assert.True(loaded.TotalBytes >= targetBytes);

            using var reader = new LargeFileReader(tempFile, loaded.Encoding);
            await reader.BuildLineIndexAsync();
            Assert.True(reader.TotalLines > 1_000_000);

            IReadOnlyList<string> tailLines = await reader.ReadLinesAsync(reader.TotalLines - 15, 10);
            Assert.Equal(10, tailLines.Count);
            Assert.Contains("status=OK", tailLines[0]);

            var searchEngine = new SearchEngine();
            var hits = searchEngine.Search(loaded.Content, new SearchOptions("status=OK", SearchMode.Normal));
            Assert.True(hits.Count > 1000);
            sw.Stop();
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }
}
