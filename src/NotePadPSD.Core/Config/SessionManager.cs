using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.Core.Config;

/// <summary>
/// Represents a single persisted editor tab in a session snapshot.
/// </summary>
public sealed class SessionTabEntry
{
    public string? FilePath { get; set; }
    public string? TempBackupPath { get; set; }
    public string Title { get; set; } = "Untitled";
    public string EncodingName { get; set; } = "utf-8";
    public EolMode EolMode { get; set; } = EolMode.CRLF;
    public int CaretPosition { get; set; }
    public int ScrollLine { get; set; }
    public bool IsDirty { get; set; }
    public bool IsPinned { get; set; }
    public string? TabColorHex { get; set; }
    public int ViewIndex { get; set; }
    public string? LanguageId { get; set; }
}

/// <summary>
/// Represents the persisted workspace session state including open tabs and split view layout.
/// </summary>
public sealed class SessionSnapshot
{
    public int ActiveViewIndex { get; set; }
    public int ActiveTabIndex { get; set; }
    public bool IsSplitView { get; set; }
    public List<SessionTabEntry> Tabs { get; set; } = new();
}

/// <summary>
/// Manages saving and restoring workspace sessions and unsaved tab backups.
/// </summary>
public sealed class SessionManager
{
    private const string DefaultSessionFileName = "session.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _sessionsDirectory;
    private readonly string _backupsDirectory;
    private readonly string _sessionFilePath;

    /// <summary>
    /// Initializes a new <see cref="SessionManager"/> using paths from <see cref="PortableConfigResolver"/>.
    /// </summary>
    public SessionManager(PortableConfigResolver configResolver)
        : this(
            (configResolver ?? throw new ArgumentNullException(nameof(configResolver))).SessionsDirectory,
            configResolver.BackupsDirectory)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="SessionManager"/> with explicit session and backup directories.
    /// </summary>
    public SessionManager(string sessionsDirectory, string backupsDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(backupsDirectory);

        _sessionsDirectory = sessionsDirectory;
        _backupsDirectory = backupsDirectory;
        _sessionFilePath = Path.Combine(_sessionsDirectory, DefaultSessionFileName);
    }

    /// <summary>
    /// Persists the session snapshot to disk.
    /// </summary>
    public async Task SaveSessionAsync(SessionSnapshot snapshot, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        Directory.CreateDirectory(_sessionsDirectory);

        await using var fs = new FileStream(
            _sessionFilePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            4096,
            FileOptions.Asynchronous);

        await JsonSerializer.SerializeAsync(fs, snapshot, JsonOptions, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Loads the persisted session snapshot from disk, or returns an empty snapshot if none exists.
    /// </summary>
    public async Task<SessionSnapshot> LoadSessionAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_sessionFilePath))
            return new SessionSnapshot();

        try
        {
            await using var fs = new FileStream(
                _sessionFilePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                4096,
                FileOptions.Asynchronous);

            var snapshot = await JsonSerializer.DeserializeAsync<SessionSnapshot>(fs, JsonOptions, ct).ConfigureAwait(false);
            return snapshot ?? new SessionSnapshot();
        }
        catch (JsonException)
        {
            return new SessionSnapshot();
        }
    }

    /// <summary>
    /// Writes unsaved tab content to a backup file and returns its path.
    /// </summary>
    public async Task<string> WriteBackupAsync(string tabId, string content, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tabId);
        ArgumentNullException.ThrowIfNull(content);

        Directory.CreateDirectory(_backupsDirectory);

        string safeId = SanitizeFileName(tabId);
        string backupPath = Path.Combine(_backupsDirectory, $"{safeId}.bak");

        await File.WriteAllTextAsync(backupPath, content, new UTF8Encoding(false), ct).ConfigureAwait(false);
        return backupPath;
    }

    /// <summary>
    /// Reads backup content from the specified backup path, or returns null if it does not exist.
    /// </summary>
    public async Task<string?> ReadBackupAsync(string backupPath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath))
            return null;

        return await File.ReadAllTextAsync(backupPath, new UTF8Encoding(false), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes a backup file if it exists.
    /// </summary>
    public void DeleteBackup(string? backupPath)
    {
        if (!string.IsNullOrWhiteSpace(backupPath) && File.Exists(backupPath))
            File.Delete(backupPath);
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char c in name)
            sb.Append(invalid.Contains(c) ? '_' : c);
        return sb.ToString();
    }
}
