using System.Diagnostics;
using System.IO;
using System.IO.Pipes;

namespace NotePadPSD.UI.Services;

/// <summary>
/// Routes file-open requests from Windows Explorer to an existing NotePad PSD Pro window
/// when the file belongs to the same folder or workspace/project; otherwise opens a new window.
/// </summary>
public sealed class SingleInstanceRouter : IDisposable
{
    private const string PipePrefix = "NotePadPSD_IPC_";
    private readonly CancellationTokenSource _cts = new();
    private Func<string, bool>? _ownsFolderCheck;
    private Action<string>? _openFileCallback;

    public static bool PathsShareProjectOrFolder(string candidateFilePath, IEnumerable<string> openPathsOrRoots)
    {
        string? candidateDir = Path.GetDirectoryName(Path.GetFullPath(candidateFilePath));
        if (string.IsNullOrEmpty(candidateDir))
            return false;

        foreach (string raw in openPathsOrRoots)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            string full = Path.GetFullPath(raw);
            string? dir = Directory.Exists(full) ? full : Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(dir))
                continue;

            if (string.Equals(candidateDir, dir, StringComparison.OrdinalIgnoreCase))
                return true;

            string dirWithSep = dir.EndsWith(Path.DirectorySeparatorChar) ? dir : dir + Path.DirectorySeparatorChar;
            string candWithSep = candidateDir.EndsWith(Path.DirectorySeparatorChar) ? candidateDir : candidateDir + Path.DirectorySeparatorChar;

            // Same project tree if either directory is inside the other (and not just drive root like "C:\")
            if (dir.Length > 3 && candWithSep.StartsWith(dirWithSep, StringComparison.OrdinalIgnoreCase))
                return true;
            if (candidateDir.Length > 3 && dirWithSep.StartsWith(candWithSep, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static bool TryForwardToMatchingWindow(IReadOnlyList<string> fileArgs)
    {
        if (fileArgs.Count == 0)
            return false;

        string targetFile = Path.GetFullPath(fileArgs[0]);
        int currentPid = Environment.ProcessId;
        string procName = Process.GetCurrentProcess().ProcessName;

        foreach (var proc in Process.GetProcessesByName(procName))
        {
            if (proc.Id == currentPid)
                continue;

            try
            {
                using var client = new NamedPipeClientStream(".", $"{PipePrefix}{proc.Id}", PipeDirection.InOut);
                client.Connect(200);
                using var writer = new StreamWriter(client) { AutoFlush = true };
                using var reader = new StreamReader(client);

                writer.WriteLine($"CHECK|{targetFile}");
                string? reply = reader.ReadLine();
                if (string.Equals(reply, "MATCH", StringComparison.Ordinal))
                {
                    foreach (string f in fileArgs)
                    {
                        using var openClient = new NamedPipeClientStream(".", $"{PipePrefix}{proc.Id}", PipeDirection.InOut);
                        openClient.Connect(300);
                        using var ow = new StreamWriter(openClient) { AutoFlush = true };
                        ow.WriteLine($"OPEN|{Path.GetFullPath(f)}");
                    }
                    return true;
                }
            }
            catch
            {
                // Ignore unresponsive or closing instances.
            }
        }
        return false;
    }

    public void StartListening(Func<string, bool> ownsFolderCheck, Action<string> openFileCallback)
    {
        _ownsFolderCheck = ownsFolderCheck;
        _openFileCallback = openFileCallback;
        _ = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        string pipeName = $"{PipePrefix}{Environment.ProcessId}";
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);

                using var reader = new StreamReader(server);
                using var writer = new StreamWriter(server) { AutoFlush = true };

                string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (string.IsNullOrEmpty(line))
                    continue;

                if (line.StartsWith("CHECK|", StringComparison.Ordinal))
                {
                    string path = line["CHECK|".Length..];
                    bool match = _ownsFolderCheck?.Invoke(path) ?? false;
                    await writer.WriteLineAsync(match ? "MATCH" : "NO").ConfigureAwait(false);
                }
                else if (line.StartsWith("OPEN|", StringComparison.Ordinal))
                {
                    string path = line["OPEN|".Length..];
                    _openFileCallback?.Invoke(path);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Continue listening on transient pipe error.
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
