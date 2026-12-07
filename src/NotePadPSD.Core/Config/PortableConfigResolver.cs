using System.Text.Json;
using System.Text.Json.Serialization;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.Core.Config;

/// <summary>
/// Represents persisted application preferences.
/// </summary>
public sealed class AppSettings
{
    public string ThemeId { get; set; } = "dark-modern";
    public string FontFamily { get; set; } = "Consolas";
    public int FontSize { get; set; } = 12;
    public int TabSize { get; set; } = 4;
    public bool InsertSpaces { get; set; } = true;
    public bool WordWrap { get; set; }
    public bool ShowLineNumbers { get; set; } = true;
    public bool ShowWhitespace { get; set; }
    public bool ShowMinimap { get; set; } = true;
    public bool HighlightCurrentLine { get; set; } = true;
    public bool BracketMatching { get; set; } = true;
    public bool RestoreSessionOnStartup { get; set; } = true;
    public int AutoSaveIntervalSeconds { get; set; } = 10;
    public string DefaultEncoding { get; set; } = "utf-8";
    public EolMode DefaultEol { get; set; } = EolMode.CRLF;
    public List<string> RecentFiles { get; set; } = new();
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 800;
    public bool WindowMaximized { get; set; }
}

/// <summary>
/// Resolves portable or installed configuration directories and handles loading and saving <see cref="AppSettings"/>.
/// </summary>
public sealed class PortableConfigResolver
{
    private const string LocalConfigMarkerFile = "doLocalConf.xml";
    private const string PortableFlag = "--portable";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Gets whether the application is running in portable mode.
    /// </summary>
    public bool IsPortable { get; }

    /// <summary>
    /// Gets the root directory for user configuration files.
    /// </summary>
    public string ConfigDirectory { get; }

    /// <summary>
    /// Gets the built-in themes directory.
    /// </summary>
    public string ThemesDirectory { get; }

    /// <summary>
    /// Gets the user custom themes directory.
    /// </summary>
    public string CustomThemesDirectory { get; }

    /// <summary>
    /// Gets the directory where session snapshots are stored.
    /// </summary>
    public string SessionsDirectory { get; }

    /// <summary>
    /// Gets the directory where unsaved tab backups are stored.
    /// </summary>
    public string BackupsDirectory { get; }

    /// <summary>
    /// Gets the directory where recorded macros are stored.
    /// </summary>
    public string MacrosDirectory { get; }

    /// <summary>
    /// Gets the plugins directory.
    /// </summary>
    public string PluginsDirectory { get; }

    /// <summary>
    /// Gets the full path to the settings JSON file.
    /// </summary>
    public string SettingsFilePath { get; }

    /// <summary>
    /// Initializes a new <see cref="PortableConfigResolver"/> using command-line arguments and the base directory.
    /// </summary>
    public PortableConfigResolver(string[]? commandLineArgs = null, string? baseDirectory = null)
    {
        string baseDir = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory
            : Path.GetFullPath(baseDirectory);

        string[] args = commandLineArgs ?? Environment.GetCommandLineArgs();
        bool hasPortableFlag = args.Any(a => string.Equals(a, PortableFlag, StringComparison.OrdinalIgnoreCase));
        bool hasLocalMarker = File.Exists(Path.Combine(baseDir, LocalConfigMarkerFile));

        IsPortable = hasPortableFlag || hasLocalMarker;

        ConfigDirectory = IsPortable
            ? Path.Combine(baseDir, "config")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotePadPSD");

        ThemesDirectory = Path.Combine(baseDir, "themes");
        CustomThemesDirectory = Path.Combine(ConfigDirectory, "themes");
        SessionsDirectory = Path.Combine(ConfigDirectory, "sessions");
        BackupsDirectory = Path.Combine(ConfigDirectory, "backups");
        MacrosDirectory = Path.Combine(ConfigDirectory, "macros");
        PluginsDirectory = Path.Combine(baseDir, "plugins");
        SettingsFilePath = Path.Combine(ConfigDirectory, "settings.json");
    }

    /// <summary>
    /// Ensures all writable configuration directories exist on disk.
    /// </summary>
    public void EnsureDirectoriesExist()
    {
        Directory.CreateDirectory(ConfigDirectory);
        Directory.CreateDirectory(CustomThemesDirectory);
        Directory.CreateDirectory(SessionsDirectory);
        Directory.CreateDirectory(BackupsDirectory);
        Directory.CreateDirectory(MacrosDirectory);
        Directory.CreateDirectory(PluginsDirectory);
    }

    /// <summary>
    /// Loads application settings from <see cref="SettingsFilePath"/>, returning defaults if missing or invalid.
    /// </summary>
    public async Task<AppSettings> LoadSettingsAsync(CancellationToken ct = default)
    {
        if (!File.Exists(SettingsFilePath))
            return new AppSettings();

        try
        {
            await using var fs = new FileStream(
                SettingsFilePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                4096,
                FileOptions.Asynchronous);

            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(fs, JsonOptions, ct).ConfigureAwait(false);
            return settings ?? new AppSettings();
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    /// <summary>
    /// Saves application settings to <see cref="SettingsFilePath"/>.
    /// </summary>
    public async Task SaveSettingsAsync(AppSettings settings, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        Directory.CreateDirectory(ConfigDirectory);

        await using var fs = new FileStream(
            SettingsFilePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            4096,
            FileOptions.Asynchronous);

        await JsonSerializer.SerializeAsync(fs, settings, JsonOptions, ct).ConfigureAwait(false);
    }
}
