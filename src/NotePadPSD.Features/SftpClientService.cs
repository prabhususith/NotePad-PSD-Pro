using System.Text;
using Renci.SshNet;

namespace NotePadPSD.Features;

public sealed record SftpConnectionInfo(
    string Host,
    int Port,
    string Username,
    string Password,
    string InitialPath = "/");

public sealed record SftpRemoteItem(
    string Name,
    string FullPath,
    bool IsDirectory,
    long SizeBytes);

/// <summary>
/// Built-in SFTP / SSH remote file browser and editor I/O service powered by SSH.NET.
/// </summary>
public sealed class SftpClientService
{
    public Task<IReadOnlyList<SftpRemoteItem>> ListDirectoryAsync(
        SftpConnectionInfo conn,
        string remotePath,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var client = CreateClient(conn);
            client.Connect();
            try
            {
                string path = string.IsNullOrWhiteSpace(remotePath) ? "/" : remotePath;
                var items = client.ListDirectory(path)
                    .Where(f => f.Name is not "." and not "..")
                    .OrderByDescending(f => f.IsDirectory)
                    .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(f => new SftpRemoteItem(f.Name, f.FullName, f.IsDirectory, f.Length))
                    .ToList();
                return (IReadOnlyList<SftpRemoteItem>)items;
            }
            finally
            {
                if (client.IsConnected) client.Disconnect();
            }
        }, ct);
    }

    public Task<string> ReadFileTextAsync(
        SftpConnectionInfo conn,
        string remoteFilePath,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var client = CreateClient(conn);
            client.Connect();
            try
            {
                using var ms = new MemoryStream();
                client.DownloadFile(remoteFilePath, ms);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
            finally
            {
                if (client.IsConnected) client.Disconnect();
            }
        }, ct);
    }

    public Task WriteFileTextAsync(
        SftpConnectionInfo conn,
        string remoteFilePath,
        string content,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var client = CreateClient(conn);
            client.Connect();
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(content ?? string.Empty);
                using var ms = new MemoryStream(bytes);
                client.UploadFile(ms, remoteFilePath, canOverride: true);
            }
            finally
            {
                if (client.IsConnected) client.Disconnect();
            }
        }, ct);
    }

    public static bool ValidateConnectionInfo(SftpConnectionInfo conn, out string? error)
    {
        if (string.IsNullOrWhiteSpace(conn.Host))
        {
            error = "Host is required.";
            return false;
        }
        if (conn.Port is < 1 or > 65535)
        {
            error = "Port must be between 1 and 65535.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(conn.Username))
        {
            error = "Username is required.";
            return false;
        }
        error = null;
        return true;
    }

    private static SftpClient CreateClient(SftpConnectionInfo conn)
    {
        var client = new SftpClient(conn.Host.Trim(), conn.Port, conn.Username.Trim(), conn.Password ?? string.Empty);
        client.ConnectionInfo.Timeout = TimeSpan.FromSeconds(12);
        return client;
    }
}
