using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DiffPlex;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;
using Markdig;
using Microsoft.Win32;
using NotePadPSD.Core.Config;
using NotePadPSD.Core.Contracts;
using NotePadPSD.Core.Formatting;
using NotePadPSD.Core.IO;
using NotePadPSD.Core.Macros;
using NotePadPSD.Core.Search;
using NotePadPSD.Core.Text;
using NotePadPSD.Editor;
using NotePadPSD.Features;
using NotePadPSD.Plugins;
using NotePadPSD.Syntax;
using NotePadPSD.UI.Dialogs;
using NotePadPSD.UI.Models;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI;

public sealed record FunctionItem(string Display, int LineNumber);
public sealed record CharItem(string Display, string Value);
public sealed record DiffLineItem(string Display, Brush ColorBrush);

public partial class MainWindow : Window
{
    private readonly string[] _startupArgs;
    private readonly PortableConfigResolver _configResolver;
    private readonly SessionManager _sessionManager;
    private readonly FileEngine _fileEngine = new();
    private readonly SearchEngine _searchEngine = new();
    private readonly FormatterService _formatterService = new();
    private readonly MacroEngine _macroEngine = new();
    private readonly ThemeRegistry _themeRegistry = new();
    private readonly SyntaxRegistry _syntaxRegistry = new();
    private readonly PluginHost _pluginHost = new();
    private readonly ShortcutRegistry _shortcutRegistry = new();
    private readonly FileMonitorService _fileMonitor = new();
    private readonly SingleInstanceRouter _instanceRouter = new();
    private readonly DispatcherTimer _autoSaveTimer = new();
    private readonly DispatcherTimer _langDetectTimer = new();
    private bool _autoDetectLanguageEnabled = true;
    private string? _docTypeOverride;

    private readonly ObservableCollection<TabDocument> _allTabs = new();
    private readonly ObservableCollection<TabDocument> _primaryTabs = new();
    private readonly ObservableCollection<TabDocument> _secondaryTabs = new();
    private readonly ObservableCollection<string> _clipboardHistory = new();
    private readonly List<ThemeIndexEntry> _themeIndex = new();
    private readonly List<string> _terminalHistory = new();
    private int _terminalHistoryIndex = -1;

    private AppSettings _settings = new();
    private ThemeDefinition _activeTheme = new();
    private MacroDefinition? _lastMacro;
    private SearchOptions? _lastSearchOptions;
    private FindReplaceDialog? _findReplaceDialog;
    private TabDocument? _contextTab;

    private int _activeViewIndex;
    private bool _isLoadingTab;
    private bool _isSyncScrolling;
    private bool _isSplitView;
    private bool _isSyncScroll;
    private bool _isFullScreen;
    private bool _isPostItMode;
    private bool _isDistractionFree;
    private WindowState _prevWindowState = WindowState.Normal;
    private WindowStyle _prevWindowStyle = WindowStyle.SingleBorderWindow;

    public MainWindow() : this(Array.Empty<string>())
    {
    }

    public MainWindow(string[] args)
    {
        _startupArgs = args ?? Array.Empty<string>();
        InitializeComponent();

        _configResolver = new PortableConfigResolver(_startupArgs);
        _configResolver.EnsureDirectoriesExist();
        _sessionManager = new SessionManager(_configResolver);

        PrimaryTabStrip.ItemsSource = _primaryTabs;
        SecondaryTabStrip.ItemsSource = _secondaryTabs;
        DocListBox.ItemsSource = _allTabs;
        ClipboardHistoryBox.ItemsSource = _clipboardHistory;

        PopulateCharacterPanel();
        RegisterShortcuts();
        WireEditorEvents();
        SetupAutoSaveTimer();
        StartSingleInstanceListener();

        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        StatusModeBadge.Text = _configResolver.IsPortable ? "PORTABLE" : "INSTALLED";

        // Apply default dark theme immediately for instant first-frame rendering.
        ThemeBrushManager.ApplyToApplication(_activeTheme);
        Win32DarkTitleBar.Apply(this, _activeTheme.IsDark);

        _langDetectTimer.Interval = TimeSpan.FromMilliseconds(600);
        _langDetectTimer.Tick += (_, _) =>
        {
            _langDetectTimer.Stop();
            TryAutoDetectActiveLanguage();
        };

        var fileArgs = _startupArgs
            .Where(a => !a.StartsWith("--", StringComparison.Ordinal) && File.Exists(a))
            .ToList();

        if (fileArgs.Count == 0)
        {
            CreateNewTab(0);
        }

        _settings = await _configResolver.LoadSettingsAsync();
        if (_settings.WindowWidth >= 640 && _settings.WindowHeight >= 400)
        {
            Width = _settings.WindowWidth;
            Height = _settings.WindowHeight;
        }
        if (_settings.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }

        string themesRoot = ResolveSharedPath("themes", _configResolver.ThemesDirectory);
        string languagesRoot = ResolveSharedPath("languages", Path.Combine(AppContext.BaseDirectory, "languages"));
        ExplorerContextMenuItem.IsChecked = ShellIntegrationService.IsContextMenuEnabled();

        var themesTask = Task.Run(() => _themeRegistry.LoadIndexAsync(themesRoot));
        var langsTask = Task.Run(() => _syntaxRegistry.LoadLanguagesAsync(languagesRoot));
        await Task.WhenAll(themesTask, langsTask);

        _themeIndex.Clear();
        _themeIndex.AddRange(await themesTask);

        PopulateLanguageMenu();
        PopulateRecentFilesMenu();
        PopulateBuiltInPluginsMenu();

        if (!string.Equals(_settings.ThemeId, _activeTheme.Id, StringComparison.OrdinalIgnoreCase))
        {
            await ApplyThemeByIdAsync(_settings.ThemeId);
        }

        _ = LoadExternalPluginsAsync();

        if (fileArgs.Count > 0)
        {
            foreach (var file in fileArgs)
            {
                await OpenFilePathAsync(file);
            }
        }
        else if (_settings.RestoreSessionOnStartup)
        {
            await RestoreSessionAsync();
        }

        if (_allTabs.Count == 0)
        {
            CreateNewTab(0);
        }

        RefreshRightPanelsIfVisible();
        UpdateStatusBar();
    }

    private static string ResolveSharedPath(string folderName, string defaultPath)
    {
        if (Directory.Exists(defaultPath))
            return defaultPath;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "shared", folderName);
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        return defaultPath;
    }

    private void WireEditorEvents()
    {
        PrimaryEditor.ShortcutInterceptor = InterceptEditorShortcut;
        SecondaryEditor.ShortcutInterceptor = InterceptEditorShortcut;

        PrimaryEditor.TextChanged += (_, _) => OnEditorTextChanged(0);
        SecondaryEditor.TextChanged += (_, _) => OnEditorTextChanged(1);

        PrimaryEditor.CursorPositionChanged += (_, pos) => OnEditorCursorChanged(0, pos);
        SecondaryEditor.CursorPositionChanged += (_, pos) => OnEditorCursorChanged(1, pos);

        PrimaryEditor.Scintilla.UpdateUI += (_, _) => SyncVerticalScroll(0);
        SecondaryEditor.Scintilla.UpdateUI += (_, _) => SyncVerticalScroll(1);

        _fileMonitor.ContentAppended += (_, appended) =>
        {
            Dispatcher.Invoke(() =>
            {
                var doc = GetActiveTab();
                if (doc is not null && doc.IsMonitoring)
                {
                    var editor = GetActiveEditor();
                    editor.Scintilla.ReadOnly = false;
                    editor.Scintilla.AppendText(appended);
                    editor.Scintilla.GotoPosition(editor.Scintilla.TextLength);
                    editor.Scintilla.ReadOnly = doc.IsReadOnly;
                    doc.IsDirty = false;
                }
            });
        };
    }

    private void SetupAutoSaveTimer()
    {
        _autoSaveTimer.Interval = TimeSpan.FromSeconds(15);
        _autoSaveTimer.Tick += async (_, _) => await BackupDirtyTabsAsync();
        _autoSaveTimer.Start();
    }

    private void StartSingleInstanceListener()
    {
        _instanceRouter.StartListening(
            candidateFile =>
            {
                return Dispatcher.Invoke(() =>
                {
                    var openPaths = new List<string>();
                    foreach (var tab in _allTabs)
                    {
                        if (!string.IsNullOrWhiteSpace(tab.FilePath))
                            openPaths.Add(tab.FilePath);
                    }
                    if (WorkspaceTree.Items.Count > 0 &&
                        WorkspaceTree.Items[0] is TreeViewItem root &&
                        root.Tag is string wsDir)
                    {
                        openPaths.Add(wsDir);
                    }
                    return SingleInstanceRouter.PathsShareProjectOrFolder(candidateFile, openPaths);
                });
            },
            filePath =>
            {
                Dispatcher.Invoke(async () =>
                {
                    if (WindowState == WindowState.Minimized)
                        WindowState = WindowState.Normal;
                    Activate();
                    Topmost = true;
                    Topmost = AlwaysOnTopMenuItem.IsChecked;
                    await OpenFilePathAsync(filePath);
                });
            });
    }

    private async Task BackupDirtyTabsAsync()
    {
        SyncActiveTabFromEditor();
        foreach (var tab in _allTabs.Where(t => t.IsDirty))
        {
            try
            {
                tab.TempBackupPath = await _sessionManager.WriteBackupAsync(tab.Id, tab.Content);
            }
            catch
            {
                // Ignore transient backup I/O errors.
            }
        }
    }

    private void SyncVerticalScroll(int sourceView)
    {
        if (!_isSplitView || !_isSyncScroll || _isSyncScrolling)
            return;

        _isSyncScrolling = true;
        try
        {
            var src = sourceView == 0 ? PrimaryEditor.Scintilla : SecondaryEditor.Scintilla;
            var dst = sourceView == 0 ? SecondaryEditor.Scintilla : PrimaryEditor.Scintilla;
            if (dst.FirstVisibleLine != src.FirstVisibleLine)
            {
                dst.FirstVisibleLine = src.FirstVisibleLine;
            }
        }
        finally
        {
            _isSyncScrolling = false;
        }
    }

    private ScintillaEditorHost GetEditor(int viewIndex) => viewIndex == 1 ? SecondaryEditor : PrimaryEditor;
    private ScintillaEditorHost GetActiveEditor() => GetEditor(_activeViewIndex);

    private ObservableCollection<TabDocument> GetTabsCollection(int viewIndex) => viewIndex == 1 ? _secondaryTabs : _primaryTabs;
    private ListBox GetTabStrip(int viewIndex) => viewIndex == 1 ? SecondaryTabStrip : PrimaryTabStrip;

    private TabDocument? GetActiveTab(int? viewIndex = null)
    {
        int v = viewIndex ?? _activeViewIndex;
        return GetTabStrip(v).SelectedItem as TabDocument;
    }

    private void OnEditorTextChanged(int viewIndex)
    {
        if (_isLoadingTab)
            return;

        var tab = GetActiveTab(viewIndex);
        var editor = GetEditor(viewIndex);
        if (tab is not null)
        {
            tab.Content = editor.Text;
            tab.IsDirty = true;
        }

        if (viewIndex == _activeViewIndex)
        {
            UpdateStatusBar();
            RefreshRightPanelsIfVisible();
            if (_autoDetectLanguageEnabled && (tab?.LanguageId is null or "plaintext"))
            {
                _langDetectTimer.Stop();
                _langDetectTimer.Start();
            }
        }
    }

    private void TryAutoDetectActiveLanguage()
    {
        var tab = GetActiveTab();
        if (tab is null || !_autoDetectLanguageEnabled)
            return;
        if (!string.IsNullOrEmpty(tab.FilePath) && !string.Equals(tab.LanguageId, "plaintext", StringComparison.OrdinalIgnoreCase))
            return;

        string? detectedId = LanguageAutoDetector.DetectLanguageId(tab.Content);
        if (string.IsNullOrEmpty(detectedId) || string.Equals(detectedId, tab.LanguageId, StringComparison.OrdinalIgnoreCase))
            return;

        var langDef = _syntaxRegistry.GetById(detectedId);
        if (langDef is not null)
        {
            ApplyLanguageToActiveTab(langDef.Id, langDef.Name, langDef);
            StatusMessageText.Text = $"Auto-detected language: {langDef.Name}";
        }
    }

    private void OnEditorCursorChanged(int viewIndex, (int Line, int Column, int Offset) pos)
    {
        var tab = GetActiveTab(viewIndex);
        if (tab is not null)
        {
            tab.CaretPosition = pos.Offset;
            tab.ScrollLine = GetEditor(viewIndex).Scintilla.FirstVisibleLine;
        }

        if (viewIndex == _activeViewIndex)
        {
            UpdateStatusBar();
        }
    }

    private void UpdateStatusBar()
    {
        var editor = GetActiveEditor();
        var tab = GetActiveTab();

        int selLen = editor.SelectedText.Length;
        StatusCursorText.Text = $"Ln {editor.CurrentLine}, Col {editor.CurrentColumn}, Sel {selLen}";
        StatusLengthText.Text = $"Length: {editor.Text.Length}  Lines: {editor.LineCount}";

        if (tab is not null)
        {
            StatusIndentText.Text = $"{(editor.UseTabs ? "Tabs" : "Spaces")}: {editor.TabWidth}";
            StatusEolText.Text = tab.EolMode.ToString();
            StatusEncodingText.Text = tab.EncodingDisplayName;
            StatusDocTypeText.Text = _docTypeOverride ?? LanguageAutoDetector.GetDocumentType(tab.LanguageId, tab.FilePath);
            StatusLanguageText.Text = _autoDetectLanguageEnabled && tab.LanguageId == "plaintext"
                ? $"{tab.LanguageDisplayName} (Auto)"
                : tab.LanguageDisplayName;
            StatusGitBranchText.Text = DetectGitBranch(tab.FilePath);
            ReadOnlyMenuItem.IsChecked = tab.IsReadOnly;
            MonitorFileMenuItem.IsChecked = tab.IsMonitoring;
            Title = $"{tab.DisplayTitle} - NotePad PSD Pro";
        }
        else
        {
            StatusGitBranchText.Text = string.Empty;
            Title = "NotePad PSD Pro";
        }

        StatusThemeText.Text = $"Theme: {_activeTheme.Name}";
    }

    private static string DetectGitBranch(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return string.Empty;

        try
        {
            var dir = Directory.Exists(filePath) ? new DirectoryInfo(filePath) : new FileInfo(filePath).Directory;
            while (dir is not null)
            {
                string headPath = Path.Combine(dir.FullName, ".git", "HEAD");
                if (File.Exists(headPath))
                {
                    string head = File.ReadAllText(headPath).Trim();
                    const string refPrefix = "ref: refs/heads/";
                    if (head.StartsWith(refPrefix, StringComparison.Ordinal))
                        return $"git:{head[refPrefix.Length..]}";
                    return head.Length >= 7 ? $"git:{head[..7]}" : $"git:{head}";
                }
                dir = dir.Parent;
            }
        }
        catch
        {
            // Ignore git probe errors.
        }

        return string.Empty;
    }

    private TabDocument CreateNewTab(int viewIndex = 0, string title = "Untitled")
    {
        var tab = new TabDocument
        {
            Title = title,
            ViewIndex = viewIndex,
            Encoding = new UTF8Encoding(false),
            EolMode = _settings.DefaultEol
        };

        _allTabs.Add(tab);
        GetTabsCollection(viewIndex).Add(tab);
        SelectTab(tab);
        return tab;
    }

    private void SelectTab(TabDocument tab)
    {
        _activeViewIndex = tab.ViewIndex;
        if (tab.ViewIndex == 1 && !_isSplitView)
        {
            SetSplitView(true);
        }

        var strip = GetTabStrip(tab.ViewIndex);
        strip.SelectedItem = tab;
        LoadTabIntoEditor(tab);
    }

    private void LoadTabIntoEditor(TabDocument tab)
    {
        _isLoadingTab = true;
        try
        {
            var editor = GetEditor(tab.ViewIndex);
            editor.Scintilla.ReadOnly = false;
            editor.Text = tab.Content;
            editor.Scintilla.EmptyUndoBuffer();
            editor.GoToOffset(Math.Clamp(tab.CaretPosition, 0, editor.Text.Length));
            editor.Scintilla.FirstVisibleLine = Math.Max(0, tab.ScrollLine);
            editor.Scintilla.ReadOnly = tab.IsReadOnly;

            var lang = _syntaxRegistry.GetById(tab.LanguageId);
            if (lang is not null)
            {
                editor.ApplyLanguage(lang);
            }
        }
        finally
        {
            _isLoadingTab = false;
        }

        UpdateStatusBar();
        RefreshFunctionList();
        RefreshRightPanelsIfVisible();
    }

    private void SyncActiveTabFromEditor()
    {
        var tab = GetActiveTab();
        if (tab is not null)
        {
            var editor = GetActiveEditor();
            tab.Content = editor.Text;
            tab.CaretPosition = editor.CurrentOffset;
            tab.ScrollLine = editor.Scintilla.FirstVisibleLine;
        }
    }

    private void PrimaryTabStrip_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PrimaryTabStrip.SelectedItem is TabDocument tab)
        {
            _activeViewIndex = 0;
            LoadTabIntoEditor(tab);
        }
    }

    private void SecondaryTabStrip_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SecondaryTabStrip.SelectedItem is TabDocument tab)
        {
            _activeViewIndex = 1;
            LoadTabIntoEditor(tab);
        }
    }

    private void PrimaryEditor_GotFocus(object sender, RoutedEventArgs e)
    {
        _activeViewIndex = 0;
        UpdateStatusBar();
    }

    private void SecondaryEditor_GotFocus(object sender, RoutedEventArgs e)
    {
        _activeViewIndex = 1;
        UpdateStatusBar();
    }

    public async Task OpenFilePathAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return;

        string fullPath = Path.GetFullPath(filePath);
        var existing = _allTabs.FirstOrDefault(t => string.Equals(t.FilePath, fullPath, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            SelectTab(existing);
            return;
        }

        try
        {
            if (Path.GetExtension(fullPath).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                var pdfResult = await Task.Run(() => new PdfDocumentService().ExtractFromFile(fullPath));
                var currentPdf = GetActiveTab();
                bool reusePdf = currentPdf is not null && !currentPdf.IsDirty && string.IsNullOrEmpty(currentPdf.FilePath) && string.IsNullOrEmpty(currentPdf.Content);
                var pdfTab = reusePdf ? currentPdf! : CreateNewTab(_activeViewIndex);

                pdfTab.FilePath = fullPath;
                pdfTab.Content = pdfResult.Success
                    ? pdfResult.ExtractedText
                    : $"Failed to extract PDF text: {pdfResult.ErrorMessage}";
                pdfTab.Encoding = new UTF8Encoding(false);
                pdfTab.EolMode = EolMode.LF;
                pdfTab.IsReadOnly = true;
                pdfTab.IsDirty = false;
                pdfTab.LanguageId = "plaintext";
                pdfTab.LanguageDisplayName = "PDF Text";

                AddRecentFile(fullPath);
                SelectTab(pdfTab);
                UpdateStatusBar();
                SetStatus(pdfResult.Success
                    ? $"Extracted PDF ({pdfResult.PageCount} page(s)): {fullPath}"
                    : $"PDF error: {pdfResult.ErrorMessage}");
                return;
            }

            var loaded = await _fileEngine.OpenFileAsync(fullPath);
            var lang = _syntaxRegistry.DetectByExtension(fullPath);

            var current = GetActiveTab();
            bool reuseEmpty = current is not null && !current.IsDirty && string.IsNullOrEmpty(current.FilePath) && string.IsNullOrEmpty(current.Content);
            var tab = reuseEmpty ? current! : CreateNewTab(_activeViewIndex);

            tab.FilePath = loaded.FilePath;
            tab.Content = loaded.Content;
            tab.Encoding = loaded.Encoding;
            tab.EolMode = loaded.Eol;
            tab.IsLargeFileMode = loaded.IsLargeFileMode;
            tab.IsReadOnly = loaded.IsReadOnly;
            tab.IsDirty = false;
            if (lang is not null)
            {
                tab.LanguageId = lang.Id;
                tab.LanguageDisplayName = lang.Name;
            }

            AddRecentFile(fullPath);
            SelectTab(tab);
            GetActiveEditor().DetectAndApplyIndentation();
            UpdateStatusBar();
            SetStatus($"Opened {fullPath}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to open file:\n{ex.Message}", "Open File", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task<bool> SaveTabAsync(TabDocument tab, bool forceSaveAs = false)
    {
        SyncActiveTabFromEditor();

        string? targetPath = tab.FilePath;
        if (forceSaveAs || string.IsNullOrWhiteSpace(targetPath))
        {
            var dlg = new SaveFileDialog
            {
                FileName = tab.Title,
                Filter = "All Files (*.*)|*.*|Text Files (*.txt)|*.txt|C# Files (*.cs)|*.cs|JSON Files (*.json)|*.json|Markdown (*.md)|*.md"
            };
            if (dlg.ShowDialog(this) != true)
                return false;
            targetPath = dlg.FileName;
        }

        try
        {
            await _fileEngine.SaveFileAsync(targetPath, tab.Content, tab.Encoding, tab.EolMode);
            tab.FilePath = targetPath;
            tab.IsDirty = false;
            _sessionManager.DeleteBackup(tab.TempBackupPath);
            tab.TempBackupPath = null;

            var lang = _syntaxRegistry.DetectByExtension(targetPath);
            if (lang is not null)
            {
                tab.LanguageId = lang.Id;
                tab.LanguageDisplayName = lang.Name;
                if (tab == GetActiveTab())
                    GetActiveEditor().ApplyLanguage(lang);
            }

            AddRecentFile(targetPath);
            UpdateStatusBar();
            SetStatus($"Saved {targetPath}");
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to save file:\n{ex.Message}", "Save File", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private async Task<bool> CloseTabAsync(TabDocument tab)
    {
        if (tab.IsPinned)
        {
            SetStatus($"Tab '{tab.Title}' is pinned. Unpin it before closing.");
            return false;
        }

        if (tab.IsDirty)
        {
            var res = MessageBox.Show(this, $"Save changes to '{tab.Title}'?", "Save Changes", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (res == MessageBoxResult.Cancel)
                return false;
            if (res == MessageBoxResult.Yes)
            {
                if (!await SaveTabAsync(tab))
                    return false;
            }
        }

        _sessionManager.DeleteBackup(tab.TempBackupPath);
        var collection = GetTabsCollection(tab.ViewIndex);
        int idx = collection.IndexOf(tab);
        collection.Remove(tab);
        _allTabs.Remove(tab);

        if (collection.Count > 0)
        {
            int nextIdx = Math.Clamp(idx, 0, collection.Count - 1);
            SelectTab(collection[nextIdx]);
        }
        else if (tab.ViewIndex == 1)
        {
            SetSplitView(false);
        }
        else
        {
            CreateNewTab(0);
        }

        return true;
    }

    private void AddRecentFile(string path)
    {
        _settings.RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        _settings.RecentFiles.Insert(0, path);
        if (_settings.RecentFiles.Count > 15)
            _settings.RecentFiles.RemoveRange(15, _settings.RecentFiles.Count - 15);
        PopulateRecentFilesMenu();
    }

    private void PopulateRecentFilesMenu()
    {
        RecentFilesMenu.Items.Clear();
        if (_settings.RecentFiles.Count == 0)
        {
            RecentFilesMenu.Items.Add(new MenuItem { Header = "(Empty)", IsEnabled = false });
            return;
        }

        foreach (string path in _settings.RecentFiles)
        {
            var item = new MenuItem { Header = path, Tag = path };
            item.Click += async (s, _) =>
            {
                if (s is MenuItem mi && mi.Tag is string p)
                    await OpenFilePathAsync(p);
            };
            RecentFilesMenu.Items.Add(item);
        }
    }

    private void PopulateLanguageMenu()
    {
        LanguageMenu.Items.Clear();
        var langs = _syntaxRegistry.Languages.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();

        var pickerItem = new MenuItem { Header = $"_Select Programming Language ({langs.Count + 1} Languages)..." };
        pickerItem.Click += StatusLanguageButton_Click;
        LanguageMenu.Items.Add(pickerItem);

        var plainItem = new MenuItem { Header = "Plain Text", Tag = "plaintext" };
        plainItem.Click += (_, _) => ApplyLanguageToActiveTab("plaintext", "Plain Text", null);
        LanguageMenu.Items.Add(plainItem);
        LanguageMenu.Items.Add(new Separator());

        var groups = langs.GroupBy(l => char.ToUpperInvariant(l.Name.FirstOrDefault('#')))
            .OrderBy(g => g.Key);

        foreach (var grp in groups)
        {
            var groupItem = new MenuItem { Header = grp.Key.ToString() };
            foreach (var lang in grp)
            {
                var li = new MenuItem { Header = lang.Name, Tag = lang };
                li.Click += (_, _) => ApplyLanguageToActiveTab(lang.Id, lang.Name, lang);
                groupItem.Items.Add(li);
            }
            LanguageMenu.Items.Add(groupItem);
        }
    }

    private void ApplyLanguageToActiveTab(string langId, string langName, LanguageDefinition? def)
    {
        var tab = GetActiveTab();
        if (tab is null)
            return;

        tab.LanguageId = langId;
        tab.LanguageDisplayName = langName;
        if (def is not null)
            GetActiveEditor().ApplyLanguage(def);
        UpdateStatusBar();
        RefreshFunctionList();
    }

    private async Task ApplyThemeByIdAsync(string themeId)
    {
        var theme = await _themeRegistry.GetThemeAsync(themeId);
        if (theme is null && _themeIndex.Count > 0)
        {
            theme = await _themeRegistry.GetThemeAsync(_themeIndex[0].Id);
        }
        theme ??= new ThemeDefinition { Id = "default-dark", Name = "Default Dark", IsDark = true };
        ApplyThemeDefinition(theme);
    }

    private void ApplyThemeDefinition(ThemeDefinition theme)
    {
        _activeTheme = theme;
        _settings.ThemeId = theme.Id;

        ThemeBrushManager.ApplyToApplication(theme);
        PrimaryEditor.ApplyTheme(theme);
        SecondaryEditor.ApplyTheme(theme);
        Win32DarkTitleBar.Apply(this, theme.IsDark);

        UpdateStatusBar();
        RefreshMarkdownPreview();
    }

    private void PopulateBuiltInPluginsMenu()
    {
        // Keep the first 5 static items (Plugin Manager, Separator, Reload, Open Folder, Separator)
        while (PluginsMenu.Items.Count > 5)
        {
            PluginsMenu.Items.RemoveAt(5);
        }

        var ctx = new PluginContextAdapter(this);
        foreach (var group in BuiltInPluginsPack.GetAll().GroupBy(p => p.Category))
        {
            var catItem = new MenuItem { Header = $"{group.Key} ({group.Count()})" };
            foreach (var entry in group)
            {
                var item = new MenuItem { Header = $"#{entry.Index:D3} {entry.Name}", ToolTip = entry.Description };
                item.Click += (_, _) => entry.Execute(ctx);
                catItem.Items.Add(item);
            }
            PluginsMenu.Items.Add(catItem);
        }
    }

    private async Task LoadExternalPluginsAsync()
    {
        var ctx = new PluginContextAdapter(this);
        await _pluginHost.LoadPluginsAsync(_configResolver.PluginsDirectory, ctx);

        if (_pluginHost.LoadedPlugins.Count > 0)
        {
            Dispatcher.Invoke(() =>
            {
                PluginsMenu.Items.Add(new Separator());
                foreach (var plugin in _pluginHost.LoadedPlugins)
                {
                    var pluginItem = new MenuItem { Header = $"{plugin.Name} ({plugin.Version})" };
                    foreach (var cmd in plugin.GetCommands())
                    {
                        var cmdItem = new MenuItem { Header = cmd.Title };
                        cmdItem.Click += (_, _) => cmd.Execute(ctx);
                        pluginItem.Items.Add(cmdItem);
                    }
                    PluginsMenu.Items.Add(pluginItem);
                }
            });
        }
    }

    private void Menu_PluginManager_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PluginManagerDialog(new PluginContextAdapter(this)) { Owner = this };
        dlg.ShowDialog();
    }

    private void StatusLanguageButton_Click(object sender, RoutedEventArgs e)
    {
        string currentId = GetActiveTab()?.LanguageId ?? "plaintext";
        var dlg = new LanguagePickerDialog(_syntaxRegistry.Languages, currentId, _autoDetectLanguageEnabled)
        {
            Owner = this
        };
        if (dlg.ShowDialog() == true)
        {
            _autoDetectLanguageEnabled = dlg.AutoDetectEnabled;
            if (dlg.SelectedLanguage is { } picked)
            {
                ApplyLanguageToActiveTab(picked.Id, picked.Name, picked.Definition);
                StatusMessageText.Text = $"Language set to {picked.Name}";
            }
            UpdateStatusBar();
        }
        else
        {
            _autoDetectLanguageEnabled = dlg.AutoDetectEnabled;
            UpdateStatusBar();
        }
    }

    private void StatusDocTypeButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        string[] docTypes = { "Auto-Detect", "Source Code", "Configuration / Data", "Markup / Docs", "Log / Stream", "Plain Text", "Binary / Hex" };
        foreach (var dt in docTypes)
        {
            var item = new MenuItem { Header = dt };
            item.Click += (_, _) =>
            {
                if (dt == "Auto-Detect")
                {
                    _docTypeOverride = null;
                }
                else
                {
                    _docTypeOverride = dt;
                    if (dt == "Plain Text") ApplyLanguageToActiveTab("plaintext", "Plain Text", null);
                    else if (dt == "Binary / Hex") ShowRightPanel(3);
                }
                UpdateStatusBar();
            };
            menu.Items.Add(item);
        }
        menu.PlacementTarget = StatusDocTypeButton;
        menu.IsOpen = true;
    }

    private void StatusEolButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        void AddEol(string label, EolMode mode)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => SetEol(mode);
            menu.Items.Add(item);
        }
        AddEol("CRLF (Windows)", EolMode.CRLF);
        AddEol("LF (Unix / macOS)", EolMode.LF);
        AddEol("CR (Classic Mac)", EolMode.CR);
        menu.PlacementTarget = StatusEolButton;
        menu.IsOpen = true;
    }

    private void StatusEncodingButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        void AddEnc(string label, Encoding enc)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => SetEncoding(enc);
            menu.Items.Add(item);
        }
        AddEnc("UTF-8", new UTF8Encoding(false));
        AddEnc("UTF-8 with BOM", new UTF8Encoding(true));
        AddEnc("UTF-16 LE", Encoding.Unicode);
        AddEnc("UTF-16 BE", Encoding.BigEndianUnicode);
        AddEnc("ANSI (Windows-1252)", Encoding.GetEncoding(1252));
        menu.PlacementTarget = StatusEncodingButton;
        menu.IsOpen = true;
    }

    private void SetSplitView(bool enabled)
    {
        _isSplitView = enabled;
        SplitViewMenuItem.IsChecked = enabled;

        if (enabled)
        {
            SplitViewSplitterCol.Width = new GridLength(4);
            SecondaryViewCol.Width = new GridLength(1, GridUnitType.Star);
            SplitViewSplitter.Visibility = Visibility.Visible;
            SecondaryViewGrid.Visibility = Visibility.Visible;

            if (_secondaryTabs.Count == 0)
            {
                CreateNewTab(1);
            }
        }
        else
        {
            SplitViewSplitterCol.Width = new GridLength(0);
            SecondaryViewCol.Width = new GridLength(0);
            SplitViewSplitter.Visibility = Visibility.Collapsed;
            SecondaryViewGrid.Visibility = Visibility.Collapsed;
            _activeViewIndex = 0;
        }
    }

    private void ShowLeftPanel(int tabIndex)
    {
        LeftPanelCol.Width = new GridLength(270);
        LeftSplitterCol.Width = new GridLength(4);
        LeftPanelBorder.Visibility = Visibility.Visible;
        LeftSplitter.Visibility = Visibility.Visible;
        LeftPanelTabs.SelectedIndex = tabIndex;
    }

    private void ShowRightPanel(int tabIndex)
    {
        RightPanelCol.Width = new GridLength(360);
        RightSplitterCol.Width = new GridLength(4);
        RightPanelBorder.Visibility = Visibility.Visible;
        RightSplitter.Visibility = Visibility.Visible;
        RightPanelTabs.SelectedIndex = tabIndex;
        RefreshRightPanelsIfVisible();
    }

    private void ShowBottomPanel(int tabIndex)
    {
        BottomSplitterRow.Height = new GridLength(4);
        BottomPanelRow.Height = new GridLength(210);
        BottomSplitter.Visibility = Visibility.Visible;
        BottomPanelBorder.Visibility = Visibility.Visible;
        BottomPanelTabs.SelectedIndex = tabIndex;
    }

    private void HideLeftPanel_Click(object sender, RoutedEventArgs e)
    {
        LeftPanelCol.Width = new GridLength(0);
        LeftSplitterCol.Width = new GridLength(0);
        LeftPanelBorder.Visibility = Visibility.Collapsed;
        LeftSplitter.Visibility = Visibility.Collapsed;
    }

    private void HideRightPanel_Click(object sender, RoutedEventArgs e)
    {
        RightPanelCol.Width = new GridLength(0);
        RightSplitterCol.Width = new GridLength(0);
        RightPanelBorder.Visibility = Visibility.Collapsed;
        RightSplitter.Visibility = Visibility.Collapsed;
    }

    private void HideBottomPanel_Click(object sender, RoutedEventArgs e)
    {
        BottomSplitterRow.Height = new GridLength(0);
        BottomPanelRow.Height = new GridLength(0);
        BottomSplitter.Visibility = Visibility.Collapsed;
        BottomPanelBorder.Visibility = Visibility.Collapsed;
    }

    private void RefreshRightPanelsIfVisible()
    {
        if (RightPanelBorder.Visibility != Visibility.Visible)
            return;

        switch (RightPanelTabs.SelectedIndex)
        {
            case 0: RefreshJsonTree(); break;
            case 1: RefreshDocMap(); break;
            case 2: RefreshMarkdownPreview(); break;
            case 3: RefreshHexViewer(); break;
            case 4: RefreshDiff(); break;
        }
    }

    private void RightPanelTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
            RefreshRightPanelsIfVisible();
    }

    private void LeftPanelTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded)
            return;
        if (LeftPanelTabs.SelectedIndex == 2)
            RefreshFunctionList();
    }

    private void RefreshJsonTree()
    {
        JsonTreeView.Items.Clear();
        string text = GetActiveEditor().Text;
        if (string.IsNullOrWhiteSpace(text))
            return;

        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = BuildJsonTreeNode("root", doc.RootElement);
            root.IsExpanded = true;
            JsonTreeView.Items.Add(root);
        }
        catch (JsonException ex)
        {
            JsonTreeView.Items.Add(new TreeViewItem { Header = $"Invalid JSON: {ex.Message}" });
        }
    }

    private static TreeViewItem BuildJsonTreeNode(string name, JsonElement element)
    {
        var item = new TreeViewItem();
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                item.Header = $"{name} {{}}";
                foreach (var prop in element.EnumerateObject())
                    item.Items.Add(BuildJsonTreeNode(prop.Name, prop.Value));
                break;
            case JsonValueKind.Array:
                item.Header = $"{name} [{element.GetArrayLength()}]";
                int i = 0;
                foreach (var child in element.EnumerateArray())
                    item.Items.Add(BuildJsonTreeNode($"[{i++}]", child));
                break;
            default:
                item.Header = $"{name}: {element}";
                break;
        }
        return item;
    }

    private void RefreshDocMap()
    {
        PixelMinimapImage.Source = PixelMinimapRenderer.Render(GetActiveEditor().Text, _activeTheme);
    }

    private void PixelMinimapImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (PixelMinimapImage.ActualHeight <= 0)
            return;
        double ratio = Math.Clamp(e.GetPosition(PixelMinimapImage).Y / PixelMinimapImage.ActualHeight, 0.0, 1.0);
        int targetLine = Math.Max(1, (int)Math.Round(ratio * Math.Max(1, GetActiveEditor().LineCount)));
        GetActiveEditor().GoToLine(targetLine);
        GetActiveEditor().Scintilla.Focus();
    }

    private void RefreshMarkdownPreview()
    {
        if (RightPanelBorder.Visibility != Visibility.Visible || RightPanelTabs.SelectedIndex != 2)
            return;

        string md = GetActiveEditor().Text;
        var pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();
        string body = Markdown.ToHtml(md, pipeline);
        string bg = _activeTheme.Ui.WindowBackground;
        string fg = _activeTheme.Ui.Foreground;
        string accent = _activeTheme.Ui.Accent;

        string html = $"<!DOCTYPE html><html><head><meta charset='utf-8'><style>" +
                      $"body {{ background:{bg}; color:{fg}; font-family:Segoe UI,sans-serif; padding:14px; line-height:1.5; }}" +
                      $"a {{ color:{accent}; }} code,pre {{ background:rgba(128,128,128,0.15); padding:2px 5px; border-radius:3px; }}" +
                      $"</style></head><body>{body}</body></html>";
        MarkdownBrowser.NavigateToString(html);
    }

    private void RefreshHexViewer()
    {
        string text = GetActiveEditor().Text;
        var enc = GetActiveTab()?.Encoding ?? Encoding.UTF8;
        byte[] bytes = enc.GetBytes(text.Length > 16384 ? text[..16384] : text);

        var sb = new StringBuilder();
        for (int offset = 0; offset < bytes.Length; offset += 16)
        {
            sb.Append($"{offset:X8}  ");
            int len = Math.Min(16, bytes.Length - offset);
            for (int i = 0; i < 16; i++)
            {
                sb.Append(i < len ? $"{bytes[offset + i]:X2} " : "   ");
            }
            sb.Append(" |");
            for (int i = 0; i < len; i++)
            {
                byte b = bytes[offset + i];
                sb.Append(b >= 32 && b < 127 ? (char)b : '.');
            }
            sb.AppendLine("|");
        }
        HexViewerBox.Text = sb.ToString();
    }

    private void RefreshDiff()
    {
        string leftText = PrimaryEditor.Text;
        string rightText = _isSplitView ? SecondaryEditor.Text : (_allTabs.Count > 1 ? _allTabs[1].Content : string.Empty);

        var diffBuilder = new InlineDiffBuilder(new Differ());
        var diff = diffBuilder.BuildDiffModel(leftText, rightText);

        var items = new List<DiffLineItem>(diff.Lines.Count);
        foreach (var line in diff.Lines)
        {
            string prefix = line.Type switch
            {
                ChangeType.Inserted => "+ ",
                ChangeType.Deleted => "- ",
                ChangeType.Modified => "~ ",
                _ => "  "
            };
            Brush brush = line.Type switch
            {
                ChangeType.Inserted => Brushes.LightGreen,
                ChangeType.Deleted => Brushes.IndianRed,
                ChangeType.Modified => Brushes.Gold,
                _ => (Brush)FindResource("FgPrimary")
            };
            items.Add(new DiffLineItem($"{prefix}{line.Text}", brush));
        }

        DiffResultsList.ItemsSource = items;
    }

    private void RefreshDiff_Click(object sender, RoutedEventArgs e) => RefreshDiff();

    private void RefreshFunctionList()
    {
        var tab = GetActiveTab();
        var lang = tab is not null ? _syntaxRegistry.GetById(tab.LanguageId) : null;
        string pattern = !string.IsNullOrWhiteSpace(lang?.FunctionRegex)
            ? lang.FunctionRegex
            : @"^\s*(?:public|private|protected|internal|static|async|def|function|fn|func)\s+[\w<>]+\s*\(";

        var results = new List<FunctionItem>();
        try
        {
            var regex = new Regex(pattern, RegexOptions.Compiled);
            var lines = GetActiveEditor().Text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (regex.IsMatch(lines[i]))
                {
                    results.Add(new FunctionItem($"Line {i + 1}: {lines[i].Trim()}", i + 1));
                }
            }
        }
        catch
        {
            // Ignore malformed language function regex.
        }

        FunctionListBox.ItemsSource = results;
    }

    private void FunctionListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FunctionListBox.SelectedItem is FunctionItem item)
            GetActiveEditor().GoToLine(item.LineNumber);
    }

    private void PopulateCharacterPanel()
    {
        var chars = new List<CharItem>();
        for (int i = 32; i <= 126; i++)
        {
            char c = (char)i;
            chars.Add(new CharItem($"0x{i:X2} ({i,3})   '{c}'", c.ToString()));
        }
        CharacterPanelBox.ItemsSource = chars;
    }

    private void CharacterPanelBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (CharacterPanelBox.SelectedItem is CharItem item)
            GetActiveEditor().InsertText(item.Value);
    }

    private void ClipboardHistoryBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ClipboardHistoryBox.SelectedItem is string clip)
            GetActiveEditor().InsertText(clip);
    }

    private void LoadWorkspaceFolder(string folderPath)
    {
        WorkspaceTree.Items.Clear();
        var rootNode = BuildDirectoryNode(new DirectoryInfo(folderPath), depth: 0);
        rootNode.IsExpanded = true;
        WorkspaceTree.Items.Add(rootNode);
        ShowLeftPanel(0);
    }

    private static TreeViewItem BuildDirectoryNode(DirectoryInfo dir, int depth)
    {
        var item = new TreeViewItem { Header = dir.Name, Tag = dir.FullName };
        if (depth >= 3)
            return item;

        try
        {
            foreach (var sub in dir.GetDirectories().Where(d => !d.Name.StartsWith(".", StringComparison.Ordinal) && d.Name is not ("bin" or "obj" or "node_modules")))
            {
                item.Items.Add(BuildDirectoryNode(sub, depth + 1));
            }
            foreach (var file in dir.GetFiles().Take(250))
            {
                item.Items.Add(new TreeViewItem { Header = file.Name, Tag = file.FullName });
            }
        }
        catch
        {
            // Skip inaccessible directories.
        }

        return item;
    }

    private async void WorkspaceTree_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (WorkspaceTree.SelectedItem is TreeViewItem item && item.Tag is string path && File.Exists(path))
        {
            await OpenFilePathAsync(path);
        }
    }

    private void DocListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DocListBox.SelectedItem is TabDocument tab)
        {
            SelectTab(tab);
        }
    }

    private async void SearchResultsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SearchResultsGrid.SelectedItem is FileSearchHit hit)
        {
            if (File.Exists(hit.FilePath))
                await OpenFilePathAsync(hit.FilePath);
            GetActiveEditor().GoToLine(hit.LineNumber);
        }
    }

    private void SetStatus(string message)
    {
        StatusMessageText.Text = message;
    }

    private void LogOutput(string message)
    {
        OutputLogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        OutputLogBox.ScrollToEnd();
    }

    private void RegisterShortcuts()
    {
        _shortcutRegistry.RegisterHandler("file.new", () => CreateNewTab(_activeViewIndex));
        _shortcutRegistry.RegisterHandler("file.open", () => Menu_Open_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("file.openFolder", () => Menu_OpenFolder_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("file.save", () => Menu_Save_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("file.saveAs", () => Menu_SaveAs_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("file.saveAll", () => Menu_SaveAll_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("file.close", () => Menu_CloseTab_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("file.closeAll", () => Menu_CloseAll_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("file.reload", () => Menu_Reload_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("file.exit", Close);

        _shortcutRegistry.RegisterHandler("edit.undo", () => GetActiveEditor().Scintilla.Undo());
        _shortcutRegistry.RegisterHandler("edit.redo", () => GetActiveEditor().Scintilla.Redo());
        _shortcutRegistry.RegisterHandler("edit.cut", () => Menu_Cut_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("edit.copy", () => Menu_Copy_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("edit.paste", () => Menu_Paste_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("edit.selectAll", () => GetActiveEditor().Scintilla.SelectAll());
        _shortcutRegistry.RegisterHandler("edit.duplicateLine", () => GetActiveEditor().ExecuteEditorCommand("duplicateLine"));
        _shortcutRegistry.RegisterHandler("edit.deleteLine", () => GetActiveEditor().ExecuteEditorCommand("deleteLine"));
        _shortcutRegistry.RegisterHandler("edit.moveLineUp", () => Menu_MoveLineUp_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("edit.moveLineDown", () => Menu_MoveLineDown_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("edit.toggleComment", () => GetActiveEditor().ToggleCommentLines());
        _shortcutRegistry.RegisterHandler("edit.columnEditor", () => Menu_ColumnEditor_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("edit.upperCase", () => ApplyTextTransform(t => TextManipulation.ConvertCase(t, TextCase.Upper)));
        _shortcutRegistry.RegisterHandler("edit.lowerCase", () => ApplyTextTransform(t => TextManipulation.ConvertCase(t, TextCase.Lower)));
        _shortcutRegistry.RegisterHandler("edit.autocomplete", () => GetActiveEditor().TriggerAutoComplete());

        _shortcutRegistry.RegisterHandler("search.find", () => OpenFindDialog(0));
        _shortcutRegistry.RegisterHandler("search.replace", () => OpenFindDialog(1));
        _shortcutRegistry.RegisterHandler("search.findInFiles", () => OpenFindDialog(2));
        _shortcutRegistry.RegisterHandler("search.findNext", () => ExecuteFindNext(true));
        _shortcutRegistry.RegisterHandler("search.findPrev", () => ExecuteFindNext(false));
        _shortcutRegistry.RegisterHandler("search.goToLine", () => Menu_GoToLine_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("search.toggleBookmark", () => GetActiveEditor().ToggleBookmark());
        _shortcutRegistry.RegisterHandler("search.nextBookmark", () => GetActiveEditor().NextBookmark());
        _shortcutRegistry.RegisterHandler("search.prevBookmark", () => GetActiveEditor().PrevBookmark());
        _shortcutRegistry.RegisterHandler("search.commandPalette", () => Menu_CommandPalette_Click(this, new RoutedEventArgs()));

        _shortcutRegistry.RegisterHandler("view.zoomIn", () => GetActiveEditor().ZoomIn());
        _shortcutRegistry.RegisterHandler("view.zoomOut", () => GetActiveEditor().ZoomOut());
        _shortcutRegistry.RegisterHandler("view.zoomReset", () => GetActiveEditor().ZoomReset());
        _shortcutRegistry.RegisterHandler("view.wordWrap", () => Menu_WordWrap_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("view.splitView", () => SetSplitView(!_isSplitView));
        _shortcutRegistry.RegisterHandler("view.fullScreen", () => ToggleFullScreen());
        _shortcutRegistry.RegisterHandler("view.postIt", () => TogglePostItMode());
        _shortcutRegistry.RegisterHandler("view.distractionFree", () => ToggleDistractionFreeMode());
        _shortcutRegistry.RegisterHandler("view.foldAll", () => GetActiveEditor().FoldAll());
        _shortcutRegistry.RegisterHandler("view.unfoldAll", () => GetActiveEditor().UnfoldAll());
        _shortcutRegistry.RegisterHandler("view.themeBrowser", () => Menu_ThemeBrowser_Click(this, new RoutedEventArgs()));

        _shortcutRegistry.RegisterHandler("format.beautifyJson", () => Menu_BeautifyJson_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("format.minifyJson", () => Menu_MinifyJson_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("format.prettifyCode", () => Menu_PrettifyCode_Click(this, new RoutedEventArgs()));

        _shortcutRegistry.RegisterHandler("macro.toggleRecord", () => Menu_ToggleMacroRecord_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("macro.play", () => Menu_PlayMacro_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("run.launcher", () => Menu_RunLauncher_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("window.nextTab", () => CycleTab(1));
        _shortcutRegistry.RegisterHandler("window.prevTab", () => CycleTab(-1));
        _shortcutRegistry.RegisterHandler("window.shortcutMapper", () => Menu_ShortcutMapper_Click(this, new RoutedEventArgs()));

        _shortcutRegistry.RegisterHandler("tools.regexLab", () => Menu_RegexLab_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.dataConverter", () => Menu_DataConverter_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.devInspector", () => Menu_DevInspector_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.csvViewer", () => Menu_CsvViewer_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.snippets", () => Menu_Snippets_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.terminal", () => Menu_IntegratedTerminal_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.detectIndent", () => Menu_DetectIndent_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.restClient", () => Menu_RestClient_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.quickOpen", () => Menu_QuickOpen_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.goToSymbol", () => Menu_GoToSymbol_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("search.incremental", () => Menu_IncrementalSearch_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("tools.sftp", () => Menu_SftpExplorer_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("file.print", () => Menu_Print_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("edit.selectNextOccurrence", () => Menu_SelectNextOccurrence_Click(this, new RoutedEventArgs()));
        _shortcutRegistry.RegisterHandler("edit.selectAllOccurrences", () => Menu_SelectAllOccurrences_Click(this, new RoutedEventArgs()));
    }

    private bool InterceptEditorShortcut(Key key, ModifierKeys modifiers)
    {
        var match = _shortcutRegistry.MatchGesture(key, modifiers);
        if (match is null)
            return false;

        return _shortcutRegistry.TryExecute(match.CommandId);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        var match = _shortcutRegistry.MatchGesture(key, Keyboard.Modifiers);
        if (match is not null)
        {
            if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase &&
                match.CommandId is "edit.undo" or "edit.redo" or "edit.cut" or "edit.copy" or "edit.paste" or "edit.selectAll")
            {
                return;
            }

            if (_shortcutRegistry.TryExecute(match.CommandId))
            {
                e.Handled = true;
            }
        }
    }

    private void CycleTab(int delta)
    {
        var strip = GetTabStrip(_activeViewIndex);
        if (strip.Items.Count <= 1)
            return;
        int next = (strip.SelectedIndex + delta + strip.Items.Count) % strip.Items.Count;
        strip.SelectedIndex = next;
    }

    private void OpenFindDialog(int tabIndex)
    {
        if (_findReplaceDialog is null || !_findReplaceDialog.IsLoaded)
        {
            _findReplaceDialog = new FindReplaceDialog(_activeTheme.IsDark) { Owner = this };
            _findReplaceDialog.FindRequested += (opts, fwd) =>
            {
                _lastSearchOptions = opts;
                ExecuteFind(opts, fwd);
            };
            _findReplaceDialog.FindAllInDocRequested += opts =>
            {
                var matches = _searchEngine.Search(GetActiveEditor().Text, opts);
                string file = GetActiveTab()?.FilePath ?? GetActiveTab()?.Title ?? "Untitled";
                SearchResultsGrid.ItemsSource = matches.Select(m => new FileSearchHit(file, m.LineNumber, m.ColumnNumber, m.LineText, m.MatchedText)).ToList();
                ShowBottomPanel(0);
                _findReplaceDialog.SetStatus($"Found {matches.Count} match(es)");
            };
            _findReplaceDialog.ReplaceOneRequested += (opts, rep) => ReplaceOne(opts, rep);
            _findReplaceDialog.ReplaceAllRequested += (opts, rep) =>
            {
                var editor = GetActiveEditor();
                var res = _searchEngine.ReplaceAll(editor.Text, opts, rep);
                editor.Text = res.NewText;
                _findReplaceDialog.SetStatus($"Replaced {res.ReplacementCount} occurrence(s)");
            };
            _findReplaceDialog.FindInFilesRequested += async (dir, filter, opts) =>
            {
                _findReplaceDialog.SetStatus("Searching...");
                var hits = await _searchEngine.FindInFilesAsync(dir, filter, opts);
                SearchResultsGrid.ItemsSource = hits;
                ShowBottomPanel(0);
                _findReplaceDialog.SetStatus($"Found {hits.Count} hit(s) in files");
            };
            _findReplaceDialog.MarkTokenRequested += (token, text) =>
            {
                GetActiveEditor().ApplyStyleToken(token, text);
                _findReplaceDialog.SetStatus($"Applied Token {token}");
            };
            _findReplaceDialog.ClearTokenRequested += token => GetActiveEditor().ClearStyleToken(token);
            _findReplaceDialog.ClearAllTokensRequested += () => GetActiveEditor().ClearAllStyleTokens();
        }

        string sel = GetActiveEditor().SelectedText;
        string? dir = Path.GetDirectoryName(GetActiveTab()?.FilePath);
        _findReplaceDialog.SelectTab(tabIndex, sel, dir);
        _findReplaceDialog.Show();
        _findReplaceDialog.Activate();
    }

    private void ExecuteFindNext(bool forward)
    {
        if (_lastSearchOptions is null)
        {
            OpenFindDialog(0);
            return;
        }
        ExecuteFind(_lastSearchOptions, forward);
    }

    private void ExecuteFind(SearchOptions opts, bool forward)
    {
        var editor = GetActiveEditor();
        var matches = _searchEngine.Search(editor.Text, opts);
        if (matches.Count == 0)
        {
            _findReplaceDialog?.SetStatus("No matches found");
            SetStatus("No matches found");
            return;
        }

        int pos = editor.CurrentOffset;
        SearchMatch? target = forward
            ? matches.FirstOrDefault(m => m.StartIndex >= pos + (editor.SelectedText.Length > 0 ? 1 : 0))
            : matches.LastOrDefault(m => m.StartIndex < pos);

        if (target is null && opts.WrapAround)
            target = forward ? matches[0] : matches[^1];

        if (target is not null)
        {
            editor.Scintilla.SetSelection(target.StartIndex + target.Length, target.StartIndex);
            editor.Scintilla.ScrollCaret();
            _findReplaceDialog?.SetStatus($"Match at Ln {target.LineNumber}, Col {target.ColumnNumber}");
        }
    }

    private void ReplaceOne(SearchOptions opts, string replacement)
    {
        var editor = GetActiveEditor();
        if (!string.IsNullOrEmpty(editor.SelectedText))
        {
            var res = _searchEngine.ReplaceAll(editor.SelectedText, opts, replacement);
            if (res.ReplacementCount > 0)
            {
                editor.Scintilla.ReplaceSelection(res.NewText);
            }
        }
        ExecuteFind(opts, true);
    }

    private void ApplyTextTransform(Func<string, string> transform)
    {
        var editor = GetActiveEditor();
        if (!string.IsNullOrEmpty(editor.SelectedText))
        {
            editor.Scintilla.ReplaceSelection(transform(editor.SelectedText));
        }
        else
        {
            editor.Text = transform(editor.Text);
        }
    }

    private void ToggleFullScreen()
    {
        _isFullScreen = !_isFullScreen;
        FullScreenMenuItem.IsChecked = _isFullScreen;
        if (_isFullScreen)
        {
            _prevWindowState = WindowState;
            _prevWindowStyle = WindowStyle;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = _prevWindowStyle;
            WindowState = _prevWindowState;
        }
    }

    private void TogglePostItMode()
    {
        _isPostItMode = !_isPostItMode;
        PostItMenuItem.IsChecked = _isPostItMode;
        var vis = _isPostItMode ? Visibility.Collapsed : Visibility.Visible;
        MainMenuBar.Visibility = vis;
        QuickToolBar.Visibility = vis;
        MainStatusBar.Visibility = vis;
        if (_isPostItMode)
        {
            HideLeftPanel_Click(this, new RoutedEventArgs());
            HideRightPanel_Click(this, new RoutedEventArgs());
            HideBottomPanel_Click(this, new RoutedEventArgs());
            _prevWindowStyle = WindowStyle;
            WindowStyle = WindowStyle.None;
        }
        else
        {
            WindowStyle = _prevWindowStyle;
        }
    }

    private void ToggleDistractionFreeMode()
    {
        _isDistractionFree = !_isDistractionFree;
        DistractionFreeMenuItem.IsChecked = _isDistractionFree;
        var vis = _isDistractionFree ? Visibility.Collapsed : Visibility.Visible;
        MainMenuBar.Visibility = vis;
        QuickToolBar.Visibility = vis;
        MainStatusBar.Visibility = vis;
        if (_isDistractionFree)
        {
            HideLeftPanel_Click(this, new RoutedEventArgs());
            HideRightPanel_Click(this, new RoutedEventArgs());
            HideBottomPanel_Click(this, new RoutedEventArgs());
        }
    }

    private async Task SaveSessionAsync()
    {
        SyncActiveTabFromEditor();
        var snapshot = new SessionSnapshot
        {
            ActiveViewIndex = _activeViewIndex,
            ActiveTabIndex = PrimaryTabStrip.SelectedIndex,
            IsSplitView = _isSplitView
        };

        foreach (var tab in _allTabs)
        {
            if (tab.IsDirty)
                tab.TempBackupPath = await _sessionManager.WriteBackupAsync(tab.Id, tab.Content);

            snapshot.Tabs.Add(new SessionTabEntry
            {
                FilePath = tab.FilePath,
                TempBackupPath = tab.TempBackupPath,
                Title = tab.Title,
                EncodingName = tab.Encoding.WebName,
                EolMode = tab.EolMode,
                CaretPosition = tab.CaretPosition,
                ScrollLine = tab.ScrollLine,
                IsDirty = tab.IsDirty,
                IsPinned = tab.IsPinned,
                TabColorHex = tab.TabColorHex,
                ViewIndex = tab.ViewIndex,
                LanguageId = tab.LanguageId
            });
        }

        await _sessionManager.SaveSessionAsync(snapshot);
    }

    private async Task<bool> RestoreSessionAsync()
    {
        var snapshot = await _sessionManager.LoadSessionAsync();
        if (snapshot.Tabs.Count == 0)
            return false;

        foreach (var entry in snapshot.Tabs)
        {
            string content = string.Empty;
            if (!string.IsNullOrWhiteSpace(entry.TempBackupPath))
            {
                content = await _sessionManager.ReadBackupAsync(entry.TempBackupPath) ?? string.Empty;
            }
            else if (!string.IsNullOrWhiteSpace(entry.FilePath) && File.Exists(entry.FilePath))
            {
                var loaded = await _fileEngine.OpenFileAsync(entry.FilePath);
                content = loaded.Content;
            }

            var tab = new TabDocument
            {
                FilePath = entry.FilePath,
                TempBackupPath = entry.TempBackupPath,
                Title = entry.Title,
                Content = content,
                EolMode = entry.EolMode,
                CaretPosition = entry.CaretPosition,
                ScrollLine = entry.ScrollLine,
                IsDirty = entry.IsDirty,
                IsPinned = entry.IsPinned,
                TabColorHex = entry.TabColorHex,
                ViewIndex = entry.ViewIndex,
                LanguageId = entry.LanguageId ?? "plaintext"
            };
            var lang = _syntaxRegistry.GetById(tab.LanguageId);
            if (lang is not null)
                tab.LanguageDisplayName = lang.Name;

            _allTabs.Add(tab);
            GetTabsCollection(tab.ViewIndex).Add(tab);
        }

        if (snapshot.IsSplitView)
            SetSplitView(true);

        if (_primaryTabs.Count > 0)
            SelectTab(_primaryTabs[Math.Clamp(snapshot.ActiveTabIndex, 0, _primaryTabs.Count - 1)]);

        return _allTabs.Count > 0;
    }

    private async void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _autoSaveTimer.Stop();
        _fileMonitor.Dispose();
        _settings.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            _settings.WindowWidth = Width;
            _settings.WindowHeight = Height;
        }

        await _configResolver.SaveSettingsAsync(_settings);
        await SaveSessionAsync();
        _pluginHost.Dispose();
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (string file in files)
            {
                if (File.Exists(file))
                    await OpenFilePathAsync(file);
                else if (Directory.Exists(file))
                    LoadWorkspaceFolder(file);
            }
        }
    }

    // --- Menu & Toolbar Handlers ---

    private void Menu_New_Click(object sender, RoutedEventArgs e) => CreateNewTab(_activeViewIndex);

    private async void Menu_Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true, Filter = "All Files (*.*)|*.*" };
        if (dlg.ShowDialog(this) == true)
        {
            foreach (string file in dlg.FileNames)
                await OpenFilePathAsync(file);
        }
    }

    private void Menu_OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Open Folder as Workspace" };
        if (dlg.ShowDialog(this) == true)
            LoadWorkspaceFolder(dlg.FolderName);
    }

    private async void Menu_Save_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetActiveTab();
        if (tab is not null)
            await SaveTabAsync(tab);
    }

    private async void Menu_SaveAs_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetActiveTab();
        if (tab is not null)
            await SaveTabAsync(tab, forceSaveAs: true);
    }

    private async void Menu_SaveAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var tab in _allTabs.Where(t => t.IsDirty).ToList())
            await SaveTabAsync(tab);
    }

    private async void Menu_Reload_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetActiveTab();
        if (tab?.FilePath is not null && File.Exists(tab.FilePath))
        {
            var loaded = await _fileEngine.OpenFileAsync(tab.FilePath);
            tab.Content = loaded.Content;
            tab.IsDirty = false;
            LoadTabIntoEditor(tab);
            SetStatus($"Reloaded {tab.FilePath}");
        }
    }

    private async void Menu_CloseTab_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetActiveTab();
        if (tab is not null)
            await CloseTabAsync(tab);
    }

    private async void Menu_CloseAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var tab in _allTabs.ToList())
        {
            if (!await CloseTabAsync(tab))
                break;
        }
    }

    private void Menu_Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void Menu_Undo_Click(object sender, RoutedEventArgs e) => GetActiveEditor().Scintilla.Undo();
    private void Menu_Redo_Click(object sender, RoutedEventArgs e) => GetActiveEditor().Scintilla.Redo();

    private void Menu_Cut_Click(object sender, RoutedEventArgs e)
    {
        string sel = GetActiveEditor().SelectedText;
        if (!string.IsNullOrEmpty(sel))
            RecordClipboard(sel);
        GetActiveEditor().Scintilla.Cut();
    }

    private void Menu_Copy_Click(object sender, RoutedEventArgs e)
    {
        string sel = GetActiveEditor().SelectedText;
        if (!string.IsNullOrEmpty(sel))
            RecordClipboard(sel);
        GetActiveEditor().Scintilla.Copy();
    }

    private void RecordClipboard(string text)
    {
        _clipboardHistory.Remove(text);
        _clipboardHistory.Insert(0, text);
        while (_clipboardHistory.Count > 30)
            _clipboardHistory.RemoveAt(_clipboardHistory.Count - 1);
    }

    private void Menu_Paste_Click(object sender, RoutedEventArgs e) => GetActiveEditor().Scintilla.Paste();
    private void Menu_SelectAll_Click(object sender, RoutedEventArgs e) => GetActiveEditor().Scintilla.SelectAll();
    private void Menu_DuplicateLine_Click(object sender, RoutedEventArgs e) => GetActiveEditor().ExecuteEditorCommand("duplicateLine");
    private void Menu_DeleteLine_Click(object sender, RoutedEventArgs e) => GetActiveEditor().ExecuteEditorCommand("deleteLine");
    private void Menu_MoveLineUp_Click(object sender, RoutedEventArgs e)
    {
        int line = GetActiveEditor().CurrentLine - 1;
        GetActiveEditor().Text = TextManipulation.MoveLinesUp(GetActiveEditor().Text, line, line);
    }
    private void Menu_MoveLineDown_Click(object sender, RoutedEventArgs e)
    {
        int line = GetActiveEditor().CurrentLine - 1;
        GetActiveEditor().Text = TextManipulation.MoveLinesDown(GetActiveEditor().Text, line, line);
    }
    private void Menu_ToggleComment_Click(object sender, RoutedEventArgs e) => GetActiveEditor().ToggleCommentLines();

    private void Menu_ColumnEditor_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ColumnEditorDialog(_activeTheme.IsDark) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            if (dlg.IsTextMode)
                GetActiveEditor().InsertColumnText(dlg.TextToInsert);
            else
                GetActiveEditor().InsertColumnNumbers(dlg.InitialNumber, dlg.Step, dlg.Repeat, dlg.NumberFormat);
        }
    }

    private void Menu_CaseUpper_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.ConvertCase(t, TextCase.Upper));
    private void Menu_CaseLower_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.ConvertCase(t, TextCase.Lower));
    private void Menu_CaseTitle_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.ConvertCase(t, TextCase.Title));
    private void Menu_CaseSentence_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.ConvertCase(t, TextCase.Sentence));
    private void Menu_CaseInvert_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.ConvertCase(t, TextCase.Invert));

    private void Menu_SortAsc_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.SortLines(t, numeric: false, ascending: true));
    private void Menu_SortDesc_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.SortLines(t, numeric: false, ascending: false));
    private void Menu_SortNumericAsc_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.SortLines(t, numeric: true, ascending: true));
    private void Menu_RemoveDuplicates_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.RemoveDuplicateLines(t));
    private void Menu_RemoveConsecDuplicates_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.RemoveConsecutiveDuplicates(t));
    private void Menu_RemoveEmptyLines_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.RemoveEmptyLines(t));
    private void Menu_SplitLines_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.SplitLines(t, 80));
    private void Menu_JoinLines_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.JoinLines(t));

    private void Menu_TrimTrailing_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(TextManipulation.TrimTrailing);
    private void Menu_TrimLeading_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(TextManipulation.TrimLeading);
    private void Menu_TrimBoth_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(TextManipulation.TrimBoth);
    private void Menu_TabsToSpaces_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.TabsToSpaces(t, _settings.TabSize));
    private void Menu_SpacesToTabs_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.SpacesToTabs(t, _settings.TabSize));

    private void Menu_Base64Encode_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(TextManipulation.EncodeBase64);
    private void Menu_Base64Decode_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => { try { return TextManipulation.DecodeBase64(t); } catch { return t; } });
    private void Menu_UrlEncode_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(TextManipulation.UrlEncode);
    private void Menu_UrlDecode_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(TextManipulation.UrlDecode);
    private void Menu_HtmlEncode_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(TextManipulation.HtmlEncode);
    private void Menu_HtmlDecode_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(TextManipulation.HtmlDecode);
    private void Menu_HashMd5_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.ComputeHash(t, HashType.MD5));
    private void Menu_HashSha1_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.ComputeHash(t, HashType.SHA1));
    private void Menu_HashSha256_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.ComputeHash(t, HashType.SHA256));
    private void Menu_HashSha512_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(t => TextManipulation.ComputeHash(t, HashType.SHA512));

    private void Menu_ToggleReadOnly_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetActiveTab();
        if (tab is null) return;
        tab.IsReadOnly = !tab.IsReadOnly;
        GetActiveEditor().Scintilla.ReadOnly = tab.IsReadOnly;
        UpdateStatusBar();
    }

    private void Menu_Find_Click(object sender, RoutedEventArgs e) => OpenFindDialog(0);
    private void Menu_Replace_Click(object sender, RoutedEventArgs e) => OpenFindDialog(1);
    private void Menu_FindInFiles_Click(object sender, RoutedEventArgs e) => OpenFindDialog(2);
    private void Menu_Mark_Click(object sender, RoutedEventArgs e) => OpenFindDialog(3);
    private void Menu_FindNext_Click(object sender, RoutedEventArgs e) => ExecuteFindNext(true);
    private void Menu_FindPrev_Click(object sender, RoutedEventArgs e) => ExecuteFindNext(false);

    private void Menu_GoToLine_Click(object sender, RoutedEventArgs e)
    {
        var prompt = new Window
        {
            Title = "Go to Line",
            Width = 300,
            Height = 135,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = (Brush)FindResource("BgPanel"),
            Foreground = (Brush)FindResource("FgPrimary")
        };
        Win32DarkTitleBar.Apply(prompt, _activeTheme.IsDark);
        var panel = new StackPanel { Margin = new Thickness(12) };
        var box = new TextBox { Text = GetActiveEditor().CurrentLine.ToString(), Margin = new Thickness(0, 0, 0, 10) };
        var ok = new Button { Content = "Go", Width = 80, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) =>
        {
            if (int.TryParse(box.Text, out int line))
                GetActiveEditor().GoToLine(line);
            prompt.Close();
        };
        panel.Children.Add(new TextBlock { Text = $"Line number (1 - {GetActiveEditor().LineCount}):", Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(box);
        panel.Children.Add(ok);
        prompt.Content = panel;
        box.SelectAll();
        box.Focus();
        prompt.ShowDialog();
    }

    private void Menu_ToggleBookmark_Click(object sender, RoutedEventArgs e) => GetActiveEditor().ToggleBookmark();
    private void Menu_NextBookmark_Click(object sender, RoutedEventArgs e) => GetActiveEditor().NextBookmark();
    private void Menu_PrevBookmark_Click(object sender, RoutedEventArgs e) => GetActiveEditor().PrevBookmark();

    private void Menu_CommandPalette_Click(object sender, RoutedEventArgs e)
    {
        var items = _shortcutRegistry.Entries
            .Select(s => new PaletteCommandItem(s.CommandId, s.Category, s.Title, s.GestureText, () => _shortcutRegistry.TryExecute(s.CommandId)))
            .ToList();

        items.Add(new("panel.workspace", "Panel", "Show Folder as Workspace", "", () => ShowLeftPanel(0)));
        items.Add(new("panel.jsonTree", "Panel", "Show JSON Tree Viewer", "", () => ShowRightPanel(0)));
        items.Add(new("panel.markdown", "Panel", "Show Markdown Live Preview", "", () => ShowRightPanel(2)));
        items.Add(new("panel.hex", "Panel", "Show Hex Editor", "", () => ShowRightPanel(3)));
        items.Add(new("panel.diff", "Panel", "Show Diff Compare", "", () => ShowRightPanel(4)));

        var dlg = new CommandPaletteDialog(items, _activeTheme.IsDark) { Owner = this };
        dlg.ShowDialog();
    }

    private void Menu_AlwaysOnTop_Click(object sender, RoutedEventArgs e)
    {
        Topmost = AlwaysOnTopMenuItem.IsChecked;
    }

    private void Menu_FullScreen_Click(object sender, RoutedEventArgs e) => ToggleFullScreen();
    private void Menu_PostIt_Click(object sender, RoutedEventArgs e) => TogglePostItMode();
    private void Menu_DistractionFree_Click(object sender, RoutedEventArgs e) => ToggleDistractionFreeMode();
    private void Menu_SplitView_Click(object sender, RoutedEventArgs e) => SetSplitView(!_isSplitView);
    private void Menu_SyncScroll_Click(object sender, RoutedEventArgs e)
    {
        _isSyncScroll = !_isSyncScroll;
        SyncScrollMenuItem.IsChecked = _isSyncScroll;
    }

    private void Menu_WordWrap_Click(object sender, RoutedEventArgs e)
    {
        _settings.WordWrap = !_settings.WordWrap;
        WordWrapMenuItem.IsChecked = _settings.WordWrap;
        PrimaryEditor.SetWordWrap(_settings.WordWrap);
        SecondaryEditor.SetWordWrap(_settings.WordWrap);
    }

    private void Menu_ShowWhitespace_Click(object sender, RoutedEventArgs e)
    {
        _settings.ShowWhitespace = !_settings.ShowWhitespace;
        ShowWhitespaceMenuItem.IsChecked = _settings.ShowWhitespace;
        PrimaryEditor.SetShowWhitespace(_settings.ShowWhitespace);
        SecondaryEditor.SetShowWhitespace(_settings.ShowWhitespace);
    }

    private void Menu_ShowEol_Click(object sender, RoutedEventArgs e)
    {
        bool show = ShowEolMenuItem.IsChecked;
        PrimaryEditor.SetShowEol(show);
        SecondaryEditor.SetShowEol(show);
    }

    private void Menu_EdgeGuide_Click(object sender, RoutedEventArgs e)
    {
        bool show = EdgeGuideMenuItem.IsChecked;
        PrimaryEditor.SetEdgeGuide(show, 80);
        SecondaryEditor.SetEdgeGuide(show, 80);
    }

    private void Menu_MonitorFile_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetActiveTab();
        if (tab is null || string.IsNullOrWhiteSpace(tab.FilePath))
        {
            MonitorFileMenuItem.IsChecked = false;
            SetStatus("Save or open a file on disk to monitor it.");
            return;
        }

        tab.IsMonitoring = !tab.IsMonitoring;
        if (tab.IsMonitoring)
            _fileMonitor.Start(tab.FilePath, tab.Encoding, fromEnd: true);
        else
            _fileMonitor.Stop();
        UpdateStatusBar();
    }

    private void Menu_ZoomIn_Click(object sender, RoutedEventArgs e) => GetActiveEditor().ZoomIn();
    private void Menu_ZoomOut_Click(object sender, RoutedEventArgs e) => GetActiveEditor().ZoomOut();
    private void Menu_ZoomReset_Click(object sender, RoutedEventArgs e) => GetActiveEditor().ZoomReset();
    private void Menu_FoldAll_Click(object sender, RoutedEventArgs e) => GetActiveEditor().FoldAll();
    private void Menu_UnfoldAll_Click(object sender, RoutedEventArgs e) => GetActiveEditor().UnfoldAll();

    private void Menu_PanelWorkspace_Click(object sender, RoutedEventArgs e) => ShowLeftPanel(0);
    private void Menu_PanelDocList_Click(object sender, RoutedEventArgs e) => ShowLeftPanel(1);
    private void Menu_PanelFunctionList_Click(object sender, RoutedEventArgs e) => ShowLeftPanel(2);
    private void Menu_PanelClipboard_Click(object sender, RoutedEventArgs e) => ShowLeftPanel(3);
    private void Menu_PanelCharacters_Click(object sender, RoutedEventArgs e) => ShowLeftPanel(4);
    private void Menu_PanelJsonTree_Click(object sender, RoutedEventArgs e) => ShowRightPanel(0);
    private void Menu_PanelDocMap_Click(object sender, RoutedEventArgs e) => ShowRightPanel(1);
    private void Menu_PanelMarkdown_Click(object sender, RoutedEventArgs e) => ShowRightPanel(2);
    private void Menu_PanelHex_Click(object sender, RoutedEventArgs e) => ShowRightPanel(3);
    private void Menu_PanelDiff_Click(object sender, RoutedEventArgs e) => ShowRightPanel(4);
    private void Menu_PanelSearchResults_Click(object sender, RoutedEventArgs e) => ShowBottomPanel(0);
    private void Menu_HideAllPanels_Click(object sender, RoutedEventArgs e)
    {
        HideLeftPanel_Click(sender, e);
        HideRightPanel_Click(sender, e);
        HideBottomPanel_Click(sender, e);
    }

    private void SetEncoding(Encoding encoding)
    {
        var tab = GetActiveTab();
        if (tab is null) return;
        tab.Encoding = encoding;
        tab.IsDirty = true;
        UpdateStatusBar();
    }

    private void SetEol(EolMode eol)
    {
        var tab = GetActiveTab();
        if (tab is null) return;
        tab.EolMode = eol;
        GetActiveEditor().Text = _fileEngine.ConvertEol(GetActiveEditor().Text, eol);
        tab.IsDirty = true;
        UpdateStatusBar();
    }

    private void Menu_EncodingUtf8_Click(object sender, RoutedEventArgs e) => SetEncoding(new UTF8Encoding(false));
    private void Menu_EncodingUtf8Bom_Click(object sender, RoutedEventArgs e) => SetEncoding(new UTF8Encoding(true));
    private void Menu_EncodingUtf16Le_Click(object sender, RoutedEventArgs e) => SetEncoding(Encoding.Unicode);
    private void Menu_EncodingUtf16Be_Click(object sender, RoutedEventArgs e) => SetEncoding(Encoding.BigEndianUnicode);
    private void Menu_EncodingAnsi_Click(object sender, RoutedEventArgs e) => SetEncoding(Encoding.GetEncoding(1252));
    private void Menu_EolCrlf_Click(object sender, RoutedEventArgs e) => SetEol(EolMode.CRLF);
    private void Menu_EolLf_Click(object sender, RoutedEventArgs e) => SetEol(EolMode.LF);
    private void Menu_EolCr_Click(object sender, RoutedEventArgs e) => SetEol(EolMode.CR);

    private void Menu_BeautifyJson_Click(object sender, RoutedEventArgs e)
    {
        var res = _formatterService.BeautifyJson(GetActiveEditor().Text, new JsonFormatOptions(_settings.TabSize, !_settings.InsertSpaces));
        if (res.Success)
            GetActiveEditor().Text = res.FormattedText;
        else
            MessageBox.Show(this, res.ErrorMessage ?? "Invalid JSON", "Beautify JSON", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void Menu_MinifyJson_Click(object sender, RoutedEventArgs e)
    {
        var res = _formatterService.MinifyJson(GetActiveEditor().Text);
        if (res.Success)
            GetActiveEditor().Text = res.FormattedText;
        else
            MessageBox.Show(this, res.ErrorMessage ?? "Invalid JSON", "Minify JSON", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void Menu_ValidateJson_Click(object sender, RoutedEventArgs e)
    {
        var res = _formatterService.ValidateJson(GetActiveEditor().Text);
        string msg = res.IsValid ? "JSON is valid." : $"Invalid JSON at Ln {res.ErrorLine}, Col {res.ErrorColumn}: {res.ErrorMessage}";
        LogOutput(msg);
        SetStatus(msg);
    }

    private void Menu_EscapeJson_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(_formatterService.EscapeJsonString);
    private void Menu_UnescapeJson_Click(object sender, RoutedEventArgs e) => ApplyTextTransform(_formatterService.UnescapeJsonString);

    private void Menu_PrettifyCode_Click(object sender, RoutedEventArgs e)
    {
        string langId = GetActiveTab()?.LanguageId ?? "plaintext";
        var res = _formatterService.PrettifyCode(GetActiveEditor().Text, langId, new PrettierOptions(_settings.TabSize, !_settings.InsertSpaces));
        if (res.Success)
            GetActiveEditor().Text = res.FormattedText;
        else
            SetStatus(res.ErrorMessage ?? "Language not supported for Prettier.");
    }

    private void Menu_ToggleMacroRecord_Click(object sender, RoutedEventArgs e)
    {
        if (!_macroEngine.IsRecording)
        {
            _macroEngine.StartRecording();
            RecordMacroMenuItem.Header = "Stop _Recording";
            MacroRecToolbarBtn.Content = "Stop";
            SetStatus("Macro recording started...");
        }
        else
        {
            _lastMacro = _macroEngine.StopRecording();
            RecordMacroMenuItem.Header = "Start _Recording";
            MacroRecToolbarBtn.Content = "Rec";
            SetStatus($"Macro recorded ({_lastMacro.Steps.Count} step(s)).");
        }
    }

    private async void Menu_PlayMacro_Click(object sender, RoutedEventArgs e)
    {
        if (_lastMacro is null)
        {
            SetStatus("No recorded macro to play.");
            return;
        }
        await _macroEngine.PlayAsync(_lastMacro, GetActiveEditor());
        SetStatus($"Played macro '{_lastMacro.Name}'.");
    }

    private async void Menu_SaveMacro_Click(object sender, RoutedEventArgs e)
    {
        if (_lastMacro is null) return;
        var dlg = new SaveFileDialog { InitialDirectory = _configResolver.MacrosDirectory, Filter = "Macro JSON (*.json)|*.json", FileName = "macro.json" };
        if (dlg.ShowDialog(this) == true)
            await _macroEngine.SaveMacroAsync(_lastMacro, dlg.FileName);
    }

    private async void Menu_LoadMacro_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { InitialDirectory = _configResolver.MacrosDirectory, Filter = "Macro JSON (*.json)|*.json" };
        if (dlg.ShowDialog(this) == true)
        {
            _lastMacro = await _macroEngine.LoadMacroAsync(dlg.FileName);
            await _macroEngine.PlayAsync(_lastMacro, GetActiveEditor());
        }
    }

    private void Menu_RunLauncher_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new RunLauncherDialog(GetActiveTab()?.FilePath, _activeTheme.IsDark) { Owner = this };
        dlg.ShowDialog();
    }

    private void Menu_OpenTerminal_Click(object sender, RoutedEventArgs e)
    {
        string dir = Path.GetDirectoryName(GetActiveTab()?.FilePath) ?? Environment.CurrentDirectory;
        Process.Start(new ProcessStartInfo { FileName = "cmd.exe", WorkingDirectory = dir, UseShellExecute = true });
    }

    private async void Menu_ReloadPlugins_Click(object sender, RoutedEventArgs e)
    {
        PopulateBuiltInPluginsMenu();
        await LoadExternalPluginsAsync();
    }
    private void Menu_OpenPluginsFolder_Click(object sender, RoutedEventArgs e) => Process.Start("explorer.exe", _configResolver.PluginsDirectory);

    private void Menu_ThemeBrowser_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ThemeBrowserDialog(
            _themeRegistry,
            _themeIndex,
            _activeTheme.Id,
            ApplyThemeByIdAsync,
            () => Menu_ThemeStudio_Click(this, new RoutedEventArgs()),
            _activeTheme.IsDark)
        { Owner = this };
        dlg.ShowDialog();
    }

    private void Menu_ThemeStudio_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new CustomThemeStudioDialog(
            _activeTheme,
            _themeRegistry,
            _configResolver.CustomThemesDirectory,
            ApplyThemeDefinition)
        { Owner = this };
        dlg.ShowDialog();
    }

    private async void Menu_QuickDark_Click(object sender, RoutedEventArgs e)
    {
        var dark = _themeIndex.FirstOrDefault(t => t.IsDark);
        if (dark is not null) await ApplyThemeByIdAsync(dark.Id);
    }

    private async void Menu_QuickLight_Click(object sender, RoutedEventArgs e)
    {
        var light = _themeIndex.FirstOrDefault(t => !t.IsDark);
        if (light is not null) await ApplyThemeByIdAsync(light.Id);
    }

    private void Menu_NextTab_Click(object sender, RoutedEventArgs e) => CycleTab(1);
    private void Menu_PrevTab_Click(object sender, RoutedEventArgs e) => CycleTab(-1);
    private void Menu_MoveToOtherView_Click(object sender, RoutedEventArgs e) => MoveTabToOtherView(GetActiveTab());
    private void Menu_CloneToOtherView_Click(object sender, RoutedEventArgs e) => CloneTabToOtherView(GetActiveTab());

    private async void Menu_CloseOtherTabs_Click(object sender, RoutedEventArgs e)
    {
        var active = GetActiveTab();
        if (active is null) return;
        foreach (var tab in GetTabsCollection(active.ViewIndex).Where(t => t != active).ToList())
            await CloseTabAsync(tab);
    }

    private void Menu_ShortcutMapper_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ShortcutMapperDialog(_shortcutRegistry, _activeTheme.IsDark) { Owner = this };
        dlg.ShowDialog();
    }

    private void Menu_About_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AboutDialog(_configResolver.IsPortable, _activeTheme.IsDark) { Owner = this };
        dlg.ShowDialog();
    }

    // --- Pro Tools & Integrated Terminal ---

    private void Menu_RegexLab_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new RegexJsonPathDialog(() => GetActiveEditor().Text) { Owner = this };
        dlg.Show();
    }

    private void Menu_DataConverter_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new DataConverterAnalyticsDialog(
            () => GetActiveEditor().Text,
            (title, content, langId) =>
            {
                var tab = CreateNewTab(_activeViewIndex);
                tab.Title = title;
                tab.Content = content;
                var langDef = _syntaxRegistry.GetById(langId);
                if (langDef is not null)
                {
                    tab.LanguageId = langDef.Id;
                    tab.LanguageDisplayName = langDef.Name;
                }
                SelectTab(tab);
            })
        {
            Owner = this
        };
        dlg.Show();
    }

    private void Menu_DevInspector_Click(object sender, RoutedEventArgs e)
    {
        string seed = GetActiveEditor().SelectedText;
        if (string.IsNullOrWhiteSpace(seed))
            seed = GetActiveEditor().Text.Length <= 2048 ? GetActiveEditor().Text : string.Empty;
        var dlg = new DevToolsDialog(seed) { Owner = this };
        dlg.Show();
    }

    private void Menu_CsvViewer_Click(object sender, RoutedEventArgs e)
    {
        string text = GetActiveEditor().Text;
        var dlg = new CsvTableDialog(text, (title, content, langId) =>
        {
            var tab = CreateNewTab(_activeViewIndex);
            tab.Title = title;
            tab.Content = content;
            var langDef = _syntaxRegistry.GetById(langId);
            if (langDef is not null)
            {
                tab.LanguageId = langDef.Id;
                tab.LanguageDisplayName = langDef.Name;
            }
            SelectTab(tab);
        })
        {
            Owner = this
        };
        dlg.Show();
    }

    private void Menu_Snippets_Click(object sender, RoutedEventArgs e)
    {
        string langId = GetActiveTab()?.LanguageId ?? "plaintext";
        var dlg = new SnippetsDialog(langId) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.SelectedSnippet is { } snippet)
        {
            var editor = GetActiveEditor();
            int pos = editor.CurrentOffset;
            int lineIdx = editor.Scintilla.LineFromPosition(pos);
            string lineText = editor.Scintilla.Lines[lineIdx].Text;
            string indent = new string(lineText.TakeWhile(c => c == ' ' || c == '\t').ToArray());
            string eol = GetActiveTab()?.EolMode == EolMode.LF ? "\n" : "\r\n";

            var expanded = SnippetEngine.Expand(snippet, indent, eol);
            editor.Scintilla.ReplaceSelection(expanded.ExpandedText);
            editor.Scintilla.GotoPosition(pos + expanded.CaretOffset);
            editor.Scintilla.Focus();
        }
    }

    private void Menu_IntegratedTerminal_Click(object sender, RoutedEventArgs e)
    {
        ShowBottomPanel(2);
        TerminalInputBox.Focus();
    }

    private void Menu_DetectIndent_Click(object sender, RoutedEventArgs e)
    {
        var editor = GetActiveEditor();
        editor.DetectAndApplyIndentation();
        UpdateStatusBar();
        SetStatus($"Detected indentation: {(editor.UseTabs ? "Tabs" : "Spaces")} ({editor.TabWidth})");
    }

    private void Menu_SelectNextOccurrence_Click(object sender, RoutedEventArgs e)
    {
        int count = GetActiveEditor().SelectNextOccurrence();
        if (count > 0) SetStatus($"Multi-cursor selections: {count}");
    }

    private void Menu_SelectAllOccurrences_Click(object sender, RoutedEventArgs e)
    {
        int count = GetActiveEditor().SelectAllOccurrences();
        if (count > 0) SetStatus($"Selected all {count} occurrence(s)");
    }

    private void Menu_RestClient_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new RestClientDialog(
            () => GetActiveEditor().Text,
            (title, content, langId) =>
            {
                var tab = CreateNewTab(_activeViewIndex);
                tab.Title = title;
                tab.Content = content;
                var langDef = _syntaxRegistry.GetById(langId);
                if (langDef is not null)
                {
                    tab.LanguageId = langDef.Id;
                    tab.LanguageDisplayName = langDef.Name;
                }
                SelectTab(tab);
            })
        {
            Owner = this
        };
        dlg.Show();
    }

    private async void Menu_QuickOpen_Click(object sender, RoutedEventArgs e)
    {
        var entries = new List<QuickOpenEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var tab in _allTabs.Where(t => !string.IsNullOrWhiteSpace(t.FilePath)))
        {
            if (seen.Add(tab.FilePath!))
                entries.Add(new QuickOpenEntry(Path.GetFileName(tab.FilePath!), tab.FilePath!, tab.FilePath!));
        }

        string? rootDir = null;
        if (WorkspaceTree.Items.Count > 0 && WorkspaceTree.Items[0] is TreeViewItem rootItem && rootItem.Tag is string wsPath && Directory.Exists(wsPath))
        {
            rootDir = wsPath;
        }
        if (string.IsNullOrWhiteSpace(rootDir))
        {
            var activeFile = GetActiveTab()?.FilePath;
            if (!string.IsNullOrWhiteSpace(activeFile))
                rootDir = Path.GetDirectoryName(activeFile);
        }

        if (!string.IsNullOrWhiteSpace(rootDir) && Directory.Exists(rootDir))
        {
            var fuzzy = new FuzzyWorkspaceSearch();
            var files = await Task.Run(() => fuzzy.EnumerateWorkspaceFiles(rootDir, 4000));
            foreach (var f in files)
            {
                if (seen.Add(f))
                {
                    string rel = Path.GetRelativePath(rootDir, f);
                    entries.Add(new QuickOpenEntry(Path.GetFileName(f), rel, f));
                }
            }
        }

        foreach (var recent in _settings.RecentFiles)
        {
            if (File.Exists(recent) && seen.Add(recent))
                entries.Add(new QuickOpenEntry(Path.GetFileName(recent), recent, recent));
        }

        var dlg = new QuickOpenDialog("Quick Open (file@symbol:line)", entries) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            if (dlg.SelectedEntry is { } picked)
            {
                await OpenFilePathAsync(picked.Payload);
            }

            var q = dlg.ParsedQuery;
            if (!string.IsNullOrEmpty(q.SymbolQuery))
            {
                var editor = GetActiveEditor();
                var tab = GetActiveTab();
                var lang = _syntaxRegistry.GetById(tab?.LanguageId ?? "plaintext");
                var symbols = lang is not null && !string.IsNullOrWhiteSpace(lang.FunctionRegex)
                    ? _syntaxRegistry.ExtractFunctions(editor.Text, lang)
                    : ExtractFallbackSymbols(editor.Text);
                var symHit = symbols.FirstOrDefault(s => s.Name.Contains(q.SymbolQuery, StringComparison.OrdinalIgnoreCase));
                if (symHit.LineNumber > 0)
                {
                    editor.GoToLine(symHit.LineNumber);
                    editor.Scintilla.Focus();
                }
            }
            else if (q.LineNumber is > 0)
            {
                GetActiveEditor().GoToLine(q.LineNumber.Value);
                GetActiveEditor().Scintilla.Focus();
            }
        }
    }

    private void Menu_GoToSymbol_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetActiveTab();
        var editor = GetActiveEditor();
        var lang = _syntaxRegistry.GetById(tab?.LanguageId ?? "plaintext");
        var symbols = lang is not null && !string.IsNullOrWhiteSpace(lang.FunctionRegex)
            ? _syntaxRegistry.ExtractFunctions(editor.Text, lang)
            : ExtractFallbackSymbols(editor.Text);

        var entries = symbols
            .Select(s => new QuickOpenEntry(s.Name, $"Line {s.LineNumber}", s.Name, s.LineNumber))
            .ToList();

        var dlg = new QuickOpenDialog("Go to Symbol (Ctrl+Shift+G)", entries) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.SelectedEntry is { LineNumber: > 0 } picked)
        {
            editor.GoToLine(picked.LineNumber);
            editor.Scintilla.Focus();
        }
    }

    private static IReadOnlyList<(string Name, int LineNumber)> ExtractFallbackSymbols(string text)
    {
        var list = new List<(string Name, int LineNumber)>();
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length && list.Count < 1000; i++)
        {
            var m = Regex.Match(lines[i], @"^\s*(?:#{1,6}\s+(.+)|(?:public|private|internal|protected|async|static|\s)*(?:class|interface|record|struct|enum|def|func|fn|function)\s+([A-Za-z_]\w*))");
            if (m.Success)
            {
                string sym = !string.IsNullOrEmpty(m.Groups[1].Value) ? m.Groups[1].Value.Trim() : m.Groups[2].Value;
                list.Add((sym, i + 1));
            }
        }
        return list;
    }

    private void StatusIndentButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        void AddOpt(string label, bool useTabs, int width)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) =>
            {
                var editor = GetActiveEditor();
                editor.UseTabs = useTabs;
                editor.TabWidth = width;
                UpdateStatusBar();
            };
            menu.Items.Add(item);
        }
        AddOpt("Spaces: 2", false, 2);
        AddOpt("Spaces: 4", false, 4);
        AddOpt("Tabs: 4", true, 4);
        menu.Items.Add(new Separator());
        var detectItem = new MenuItem { Header = "Auto-Detect from Document" };
        detectItem.Click += Menu_DetectIndent_Click;
        menu.Items.Add(detectItem);
        menu.PlacementTarget = StatusIndentButton;
        menu.IsOpen = true;
    }

    private void TerminalClear_Click(object sender, RoutedEventArgs e) => TerminalOutputBox.Clear();

    private async void TerminalInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Up && _terminalHistory.Count > 0)
        {
            _terminalHistoryIndex = Math.Max(0, _terminalHistoryIndex - 1);
            TerminalInputBox.Text = _terminalHistory[_terminalHistoryIndex];
            TerminalInputBox.CaretIndex = TerminalInputBox.Text.Length;
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Down && _terminalHistory.Count > 0)
        {
            _terminalHistoryIndex = Math.Min(_terminalHistory.Count, _terminalHistoryIndex + 1);
            TerminalInputBox.Text = _terminalHistoryIndex < _terminalHistory.Count ? _terminalHistory[_terminalHistoryIndex] : string.Empty;
            TerminalInputBox.CaretIndex = TerminalInputBox.Text.Length;
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Enter)
            return;

        string cmd = TerminalInputBox.Text.Trim();
        if (string.IsNullOrEmpty(cmd))
            return;

        _terminalHistory.Add(cmd);
        _terminalHistoryIndex = _terminalHistory.Count;
        TerminalInputBox.Clear();

        string workDir = AppContext.BaseDirectory;
        var activeFile = GetActiveTab()?.FilePath;
        if (!string.IsNullOrWhiteSpace(activeFile))
        {
            workDir = Path.GetDirectoryName(activeFile) ?? workDir;
        }

        TerminalOutputBox.AppendText($"PS {workDir}> {cmd}\n");
        TerminalOutputBox.ScrollToEnd();

        try
        {
            string output = await Task.Run(() =>
            {
                var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"{cmd.Replace("\"", "\\\"")}\"")
                {
                    WorkingDirectory = workDir,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc is null) return "Failed to start PowerShell.";
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit(15000);
                return stdout + (string.IsNullOrEmpty(stderr) ? string.Empty : "\n[STDERR]\n" + stderr);
            });
            TerminalOutputBox.AppendText(output + "\n");
        }
        catch (Exception ex)
        {
            TerminalOutputBox.AppendText($"Error: {ex.Message}\n");
        }
        TerminalOutputBox.ScrollToEnd();
        e.Handled = true;
    }

    // --- Incremental Search, Print, Shell Integration & SFTP ---

    private void Menu_IncrementalSearch_Click(object sender, RoutedEventArgs e)
    {
        IncrementalSearchBorder.Visibility = Visibility.Visible;
        IncrementalSearchBox.Focus();
        IncrementalSearchBox.SelectAll();
    }

    private void IncrementalSearchBox_TextChanged(object sender, TextChangedEventArgs e) => RunIncrementalSearch(forward: true, fromStart: true);

    private void IncrementalSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            bool reverse = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            RunIncrementalSearch(forward: !reverse, fromStart: false);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            IncrementalClose_Click(sender, e);
            e.Handled = true;
        }
    }

    private void IncrementalNext_Click(object sender, RoutedEventArgs e) => RunIncrementalSearch(forward: true, fromStart: false);
    private void IncrementalPrev_Click(object sender, RoutedEventArgs e) => RunIncrementalSearch(forward: false, fromStart: false);

    private void IncrementalClose_Click(object sender, RoutedEventArgs e)
    {
        IncrementalSearchBorder.Visibility = Visibility.Collapsed;
        GetActiveEditor().Scintilla.Focus();
    }

    private void RunIncrementalSearch(bool forward, bool fromStart)
    {
        string term = IncrementalSearchBox.Text;
        var sci = GetActiveEditor().Scintilla;
        if (string.IsNullOrEmpty(term))
        {
            IncrementalStatusText.Text = string.Empty;
            return;
        }

        sci.SearchFlags = ScintillaNET.SearchFlags.None;
        int startPos = fromStart
            ? 0
            : (forward ? Math.Max(sci.CurrentPosition, sci.SelectionEnd) : Math.Max(0, sci.SelectionStart - 1));

        sci.TargetStart = forward ? startPos : startPos;
        sci.TargetEnd = forward ? sci.TextLength : 0;
        int found = sci.SearchInTarget(term);
        if (found < 0)
        {
            sci.TargetStart = forward ? 0 : sci.TextLength;
            sci.TargetEnd = forward ? sci.TextLength : 0;
            found = sci.SearchInTarget(term);
        }

        if (found >= 0)
        {
            sci.SetSelection(sci.TargetEnd, sci.TargetStart);
            sci.ScrollCaret();
            int line = sci.LineFromPosition(found) + 1;
            IncrementalStatusText.Text = $"Line {line}";
        }
        else
        {
            IncrementalStatusText.Text = "No matches";
        }
    }

    private void Menu_Print_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetActiveTab();
        string title = tab?.Title ?? "Untitled";
        new DocumentPrintService().Print(title, GetActiveEditor().Text, _activeTheme.FontFamily, Math.Max(8f, _activeTheme.FontSize));
    }

    private void Menu_PrintPreview_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetActiveTab();
        string title = tab?.Title ?? "Untitled";
        new DocumentPrintService().ShowPrintPreview(title, GetActiveEditor().Text, _activeTheme.FontFamily, Math.Max(8f, _activeTheme.FontSize));
    }

    private void Menu_ToggleExplorerContext_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ExplorerContextMenuItem.IsChecked)
            {
                string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "NotePadPSD.exe");
                ShellIntegrationService.EnableContextMenu(exePath);
                SetStatus("Enabled Windows Explorer 'Edit with NotePad PSD Pro' menu.");
            }
            else
            {
                ShellIntegrationService.DisableContextMenu();
                SetStatus("Disabled Windows Explorer context menu.");
            }
        }
        catch (Exception ex)
        {
            ExplorerContextMenuItem.IsChecked = ShellIntegrationService.IsContextMenuEnabled();
            MessageBox.Show(this, $"Shell integration error:\n{ex.Message}", "Explorer Context Menu", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private readonly SftpClientService _sftpService = new();
    private SftpConnectionInfo? _lastSftpConn;

    private void Menu_SftpExplorer_Click(object sender, RoutedEventArgs e) => ShowLeftPanel(5);

    private async void SftpConnect_Click(object sender, RoutedEventArgs e)
    {
        int port = int.TryParse(SftpPortBox.Text.Trim(), out int p) ? p : 22;
        var conn = new SftpConnectionInfo(SftpHostBox.Text.Trim(), port, SftpUserBox.Text.Trim(), SftpPassBox.Password, SftpPathBox.Text.Trim());
        if (!SftpClientService.ValidateConnectionInfo(conn, out string? err))
        {
            SftpStatusText.Text = err ?? "Invalid settings";
            return;
        }
        _lastSftpConn = conn;
        await LoadSftpDirectoryAsync(conn.InitialPath);
    }

    private async Task LoadSftpDirectoryAsync(string path)
    {
        if (_lastSftpConn is null) return;
        SftpStatusText.Text = $"Loading {path}...";
        try
        {
            var items = await _sftpService.ListDirectoryAsync(_lastSftpConn, path);
            SftpPathBox.Text = path;
            SftpFilesList.ItemsSource = items.Select(i => new SftpListEntry(i.IsDirectory ? $"[DIR] {i.Name}" : i.Name, i)).ToList();
            SftpFilesList.DisplayMemberPath = nameof(SftpListEntry.Display);
            SftpStatusText.Text = $"{items.Count} item(s) in {path}";
        }
        catch (Exception ex)
        {
            SftpStatusText.Text = $"SFTP error: {ex.Message}";
        }
    }

    private async void SftpFilesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_lastSftpConn is null || SftpFilesList.SelectedItem is not SftpListEntry entry)
            return;

        if (entry.Item.IsDirectory)
        {
            await LoadSftpDirectoryAsync(entry.Item.FullPath);
            return;
        }

        SftpStatusText.Text = $"Downloading {entry.Item.Name}...";
        try
        {
            string content = await _sftpService.ReadFileTextAsync(_lastSftpConn, entry.Item.FullPath);
            var tab = CreateNewTab(_activeViewIndex);
            tab.Title = entry.Item.Name;
            tab.Content = content;
            var lang = _syntaxRegistry.DetectByExtension(entry.Item.Name);
            if (lang is not null)
            {
                tab.LanguageId = lang.Id;
                tab.LanguageDisplayName = lang.Name;
            }
            tab.IsDirty = false;
            SelectTab(tab);
            SftpStatusText.Text = $"Opened {entry.Item.FullPath}";
        }
        catch (Exception ex)
        {
            SftpStatusText.Text = $"Download error: {ex.Message}";
        }
    }

    private sealed record SftpListEntry(string Display, SftpRemoteItem Item);

    // --- Tab Strip & Context Menu Handlers ---

    private async void TabCloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is TabDocument tab)
            await CloseTabAsync(tab);
    }

    private void TabContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu cm && cm.PlacementTarget is FrameworkElement fe)
            _contextTab = fe.Tag as TabDocument;
    }

    private async void TabCtx_Close_Click(object sender, RoutedEventArgs e)
    {
        if (_contextTab is not null) await CloseTabAsync(_contextTab);
    }

    private async void TabCtx_CloseOthers_Click(object sender, RoutedEventArgs e)
    {
        if (_contextTab is null) return;
        foreach (var t in GetTabsCollection(_contextTab.ViewIndex).Where(x => x != _contextTab).ToList())
            await CloseTabAsync(t);
    }

    private async void TabCtx_CloseLeft_Click(object sender, RoutedEventArgs e)
    {
        if (_contextTab is null) return;
        var list = GetTabsCollection(_contextTab.ViewIndex);
        int idx = list.IndexOf(_contextTab);
        for (int i = idx - 1; i >= 0; i--)
            await CloseTabAsync(list[i]);
    }

    private async void TabCtx_CloseRight_Click(object sender, RoutedEventArgs e)
    {
        if (_contextTab is null) return;
        var list = GetTabsCollection(_contextTab.ViewIndex);
        int idx = list.IndexOf(_contextTab);
        for (int i = list.Count - 1; i > idx; i--)
            await CloseTabAsync(list[i]);
    }

    private void TabCtx_Pin_Click(object sender, RoutedEventArgs e)
    {
        if (_contextTab is not null) _contextTab.IsPinned = !_contextTab.IsPinned;
    }

    private void TabCtx_ReadOnly_Click(object sender, RoutedEventArgs e)
    {
        if (_contextTab is null) return;
        _contextTab.IsReadOnly = !_contextTab.IsReadOnly;
        if (_contextTab == GetActiveTab())
            GetActiveEditor().Scintilla.ReadOnly = _contextTab.IsReadOnly;
        UpdateStatusBar();
    }

    private void TabCtx_MoveOtherView_Click(object sender, RoutedEventArgs e) => MoveTabToOtherView(_contextTab);
    private void TabCtx_CloneOtherView_Click(object sender, RoutedEventArgs e) => CloneTabToOtherView(_contextTab);

    private void MoveTabToOtherView(TabDocument? tab)
    {
        if (tab is null) return;
        SyncActiveTabFromEditor();
        int targetView = tab.ViewIndex == 0 ? 1 : 0;
        GetTabsCollection(tab.ViewIndex).Remove(tab);
        tab.ViewIndex = targetView;
        GetTabsCollection(targetView).Add(tab);
        SelectTab(tab);
    }

    private void CloneTabToOtherView(TabDocument? tab)
    {
        if (tab is null) return;
        SyncActiveTabFromEditor();
        int targetView = tab.ViewIndex == 0 ? 1 : 0;
        var clone = CreateNewTab(targetView, tab.Title);
        clone.FilePath = tab.FilePath;
        clone.Content = tab.Content;
        clone.Encoding = tab.Encoding;
        clone.EolMode = tab.EolMode;
        clone.LanguageId = tab.LanguageId;
        clone.LanguageDisplayName = tab.LanguageDisplayName;
        SelectTab(clone);
    }

    private void TabCtx_CopyPath_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_contextTab?.FilePath))
            Clipboard.SetText(_contextTab.FilePath);
    }

    private void TabCtx_OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_contextTab?.FilePath) && File.Exists(_contextTab.FilePath))
            Process.Start("explorer.exe", $"/select,\"{_contextTab.FilePath}\"");
    }

    private sealed class PluginContextAdapter : IPluginContext
    {
        private readonly MainWindow _window;
        public PluginContextAdapter(MainWindow window) => _window = window;
        public string ActiveFilePath => _window.GetActiveTab()?.FilePath ?? string.Empty;
        public string GetActiveText() => _window.GetActiveEditor().Text;
        public void SetActiveText(string text) => _window.GetActiveEditor().Text = text;
        public void ShowNotification(string message)
        {
            _window.SetStatus(message);
            _window.LogOutput($"[Plugin] {message}");
        }
    }
}
