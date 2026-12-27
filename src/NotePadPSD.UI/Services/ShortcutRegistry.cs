using System.Windows.Input;

namespace NotePadPSD.UI.Services;

/// <summary>
/// Represents a single keyboard shortcut and command entry in <see cref="ShortcutRegistry"/>.
/// </summary>
public sealed class ShortcutEntry
{
    public string CommandId { get; }
    public string Category { get; }
    public string Title { get; }
    public string Description { get; }
    public Key Key { get; }
    public ModifierKeys Modifiers { get; }
    public string GestureText { get; }

    public ShortcutEntry(
        string commandId,
        string category,
        string title,
        Key key,
        ModifierKeys modifiers = ModifierKeys.None,
        string? description = null)
    {
        CommandId = commandId;
        Category = category;
        Title = title;
        Key = key;
        Modifiers = modifiers;
        Description = description ?? title;
        GestureText = FormatGesture(key, modifiers);
    }

    public static string FormatGesture(Key key, ModifierKeys modifiers)
    {
        if (key == Key.None)
            return string.Empty;

        var parts = new List<string>(4);
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        string keyName = key switch
        {
            Key.OemPlus => "+",
            Key.OemMinus => "-",
            Key.OemQuestion => "/",
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            Key.Add => "Num+",
            Key.Subtract => "Num-",
            Key.D0 => "0",
            Key.D1 => "1",
            Key.D2 => "2",
            Key.D3 => "3",
            Key.D4 => "4",
            Key.D5 => "5",
            Key.D6 => "6",
            Key.D7 => "7",
            Key.D8 => "8",
            Key.D9 => "9",
            _ => key.ToString()
        };

        parts.Add(keyName);
        return string.Join("+", parts);
    }
}

/// <summary>
/// Central registry of all keyboard shortcuts and commands across File, Edit, Search, View, Format, Macro, Run, and Window.
/// </summary>
public sealed class ShortcutRegistry
{
    private readonly List<ShortcutEntry> _entries = new();
    private readonly Dictionary<string, ShortcutEntry> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Action> _handlers = new(StringComparer.OrdinalIgnoreCase);

    public ShortcutRegistry()
    {
        RegisterDefaults();
    }

    public IReadOnlyList<ShortcutEntry> Entries => _entries;

    public void RegisterHandler(string commandId, Action handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commandId);
        ArgumentNullException.ThrowIfNull(handler);
        _handlers[commandId] = handler;
    }

    public bool TryExecute(string commandId)
    {
        if (_handlers.TryGetValue(commandId, out var action))
        {
            action();
            return true;
        }
        return false;
    }

    public ShortcutEntry? MatchGesture(Key key, ModifierKeys modifiers)
    {
        foreach (var entry in _entries)
        {
            if (entry.Key == key && entry.Modifiers == modifiers)
                return entry;
        }
        return null;
    }

    public string GetGestureText(string commandId)
    {
        return _byId.TryGetValue(commandId, out var entry) ? entry.GestureText : string.Empty;
    }

    public IReadOnlyList<ShortcutEntry> Search(string? query, string? category = null)
    {
        IEnumerable<ShortcutEntry> items = _entries;

        if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category, "All", StringComparison.OrdinalIgnoreCase))
        {
            items = items.Where(e => string.Equals(e.Category, category, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            string q = query.Trim();
            items = items.Where(e =>
                e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.GestureText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.CommandId.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        return items.ToList();
    }

    private void Add(string id, string category, string title, Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        var entry = new ShortcutEntry(id, category, title, key, modifiers);
        _entries.Add(entry);
        _byId[id] = entry;
    }

    private void RegisterDefaults()
    {
        // File
        Add("file.new", "File", "New File", Key.N, ModifierKeys.Control);
        Add("file.open", "File", "Open File", Key.O, ModifierKeys.Control);
        Add("file.openFolder", "File", "Open Folder as Workspace", Key.O, ModifierKeys.Control | ModifierKeys.Shift);
        Add("file.save", "File", "Save", Key.S, ModifierKeys.Control);
        Add("file.saveAs", "File", "Save As", Key.S, ModifierKeys.Control | ModifierKeys.Shift);
        Add("file.saveAll", "File", "Save All", Key.S, ModifierKeys.Control | ModifierKeys.Alt);
        Add("file.close", "File", "Close Tab", Key.W, ModifierKeys.Control);
        Add("file.closeAll", "File", "Close All Tabs", Key.W, ModifierKeys.Control | ModifierKeys.Shift);
        Add("file.reload", "File", "Reload from Disk", Key.R, ModifierKeys.Control | ModifierKeys.Alt);
        Add("file.exit", "File", "Exit", Key.F4, ModifierKeys.Alt);

        // Edit
        Add("edit.undo", "Edit", "Undo", Key.Z, ModifierKeys.Control);
        Add("edit.redo", "Edit", "Redo", Key.Y, ModifierKeys.Control);
        Add("edit.cut", "Edit", "Cut", Key.X, ModifierKeys.Control);
        Add("edit.copy", "Edit", "Copy", Key.C, ModifierKeys.Control);
        Add("edit.paste", "Edit", "Paste", Key.V, ModifierKeys.Control);
        Add("edit.selectAll", "Edit", "Select All", Key.A, ModifierKeys.Control);
        Add("edit.duplicateLine", "Edit", "Duplicate Line", Key.D, ModifierKeys.Control);
        Add("edit.deleteLine", "Edit", "Delete Line", Key.L, ModifierKeys.Control | ModifierKeys.Shift);
        Add("edit.moveLineUp", "Edit", "Move Line Up", Key.Up, ModifierKeys.Alt);
        Add("edit.moveLineDown", "Edit", "Move Line Down", Key.Down, ModifierKeys.Alt);
        Add("edit.toggleComment", "Edit", "Toggle Line Comment", Key.OemQuestion, ModifierKeys.Control);
        Add("edit.columnEditor", "Edit", "Column Editor", Key.C, ModifierKeys.Alt);
        Add("edit.upperCase", "Edit", "Convert to UPPERCASE", Key.U, ModifierKeys.Control | ModifierKeys.Shift);
        Add("edit.lowerCase", "Edit", "Convert to lowercase", Key.U, ModifierKeys.Control);
        Add("edit.autocomplete", "Edit", "Trigger Auto-Complete", Key.Space, ModifierKeys.Control);

        // Search
        Add("search.find", "Search", "Find", Key.F, ModifierKeys.Control);
        Add("search.replace", "Search", "Replace", Key.H, ModifierKeys.Control);
        Add("search.findInFiles", "Search", "Find in Files", Key.F, ModifierKeys.Control | ModifierKeys.Shift);
        Add("search.findNext", "Search", "Find Next", Key.F3, ModifierKeys.None);
        Add("search.findPrev", "Search", "Find Previous", Key.F3, ModifierKeys.Shift);
        Add("search.goToLine", "Search", "Go to Line", Key.G, ModifierKeys.Control);
        Add("search.toggleBookmark", "Search", "Toggle Bookmark", Key.F2, ModifierKeys.Control);
        Add("search.nextBookmark", "Search", "Next Bookmark", Key.F2, ModifierKeys.None);
        Add("search.prevBookmark", "Search", "Previous Bookmark", Key.F2, ModifierKeys.Shift);
        Add("search.commandPalette", "Search", "Command Palette", Key.P, ModifierKeys.Control | ModifierKeys.Shift);

        // View
        Add("view.zoomIn", "View", "Zoom In", Key.OemPlus, ModifierKeys.Control);
        Add("view.zoomOut", "View", "Zoom Out", Key.OemMinus, ModifierKeys.Control);
        Add("view.zoomReset", "View", "Reset Zoom", Key.D0, ModifierKeys.Control);
        Add("view.wordWrap", "View", "Toggle Word Wrap", Key.Z, ModifierKeys.Alt);
        Add("view.splitView", "View", "Toggle Split View", Key.Back, ModifierKeys.Control | ModifierKeys.Alt);
        Add("view.fullScreen", "View", "Toggle Full Screen", Key.F11, ModifierKeys.None);
        Add("view.postIt", "View", "Toggle Post-It Mode", Key.F12, ModifierKeys.None);
        Add("view.distractionFree", "View", "Toggle Distraction-Free Mode", Key.K, ModifierKeys.Control | ModifierKeys.Shift);
        Add("view.foldAll", "View", "Fold All", Key.D0, ModifierKeys.Control | ModifierKeys.Alt);
        Add("view.unfoldAll", "View", "Unfold All", Key.D0, ModifierKeys.Control | ModifierKeys.Shift);
        Add("view.themeBrowser", "View", "Open Theme Browser", Key.T, ModifierKeys.Control | ModifierKeys.Shift);

        // Format
        Add("format.beautifyJson", "Format", "Beautify JSON", Key.J, ModifierKeys.Control | ModifierKeys.Alt);
        Add("format.minifyJson", "Format", "Minify JSON", Key.M, ModifierKeys.Control | ModifierKeys.Alt);
        Add("format.prettifyCode", "Format", "Prettify Code", Key.F, ModifierKeys.Control | ModifierKeys.Alt);

        // Macro
        Add("macro.toggleRecord", "Macro", "Start / Stop Recording Macro", Key.R, ModifierKeys.Control | ModifierKeys.Shift);
        Add("macro.play", "Macro", "Play Recorded Macro", Key.P, ModifierKeys.Control | ModifierKeys.Alt);

        // Run
        Add("run.launcher", "Run", "Run Command Launcher", Key.F5, ModifierKeys.None);

        // Window
        Add("window.nextTab", "Window", "Next Tab", Key.Tab, ModifierKeys.Control);
        Add("window.prevTab", "Window", "Previous Tab", Key.Tab, ModifierKeys.Control | ModifierKeys.Shift);
        Add("window.shortcutMapper", "Window", "Shortcut Mapper", Key.K, ModifierKeys.Control | ModifierKeys.Alt);

        // Pro Tools
        Add("tools.regexLab", "Pro Tools", "Regex & JSONPath Lab", Key.X, ModifierKeys.Control | ModifierKeys.Alt);
        Add("tools.dataConverter", "Pro Tools", "Data Converter, XPath & Document Analytics", Key.D, ModifierKeys.Control | ModifierKeys.Alt);
        Add("tools.devInspector", "Pro Tools", "Developer Inspector (JWT / Time / Color / Base)", Key.None);
        Add("tools.csvViewer", "Pro Tools", "CSV / TSV Table Viewer & Converter", Key.None);
        Add("tools.snippets", "Pro Tools", "Code Snippets Library", Key.Space, ModifierKeys.Control | ModifierKeys.Alt);
        Add("tools.terminal", "Pro Tools", "Integrated Terminal", Key.Oem3, ModifierKeys.Control);
        Add("tools.detectIndent", "Pro Tools", "Auto-Detect Indentation", Key.None);
        Add("tools.restClient", "Pro Tools", "HTTP / REST Client Playground", Key.H, ModifierKeys.Control | ModifierKeys.Alt);
        Add("tools.quickOpen", "Pro Tools", "Quick Open Workspace File", Key.P, ModifierKeys.Control);
        Add("tools.goToSymbol", "Pro Tools", "Go to Symbol in Document", Key.G, ModifierKeys.Control | ModifierKeys.Shift);
        Add("search.incremental", "Search", "Incremental Search Bar", Key.I, ModifierKeys.Control | ModifierKeys.Alt);
        Add("tools.sftp", "Pro Tools", "SFTP Remote Explorer", Key.None);
        Add("file.print", "File", "Print Document", Key.None);
        Add("edit.selectNextOccurrence", "Edit", "Select Next Occurrence (Multi-Cursor)", Key.J, ModifierKeys.Alt);
        Add("edit.selectAllOccurrences", "Edit", "Select All Occurrences", Key.J, ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt);
    }
}
