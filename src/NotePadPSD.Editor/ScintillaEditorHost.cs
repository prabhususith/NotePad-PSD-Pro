using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using WinFormsKeys = System.Windows.Forms.Keys;
using NotePadPSD.Core.Contracts;
using NotePadPSD.Syntax;
using ScintillaNET;
using ScintillaStyle = ScintillaNET.Style;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace NotePadPSD.Editor;

public sealed class ScintillaEditorHost : WpfUserControl, IMacroTarget
{
    private const int LineNumberMarginIndex = 0;
    private const int BookmarkMarginIndex = 1;
    private const int FoldMarginIndex = 2;

    private const int BookmarkMarkerIndex = 1;
    private const uint BookmarkMarkerMask = 1u << BookmarkMarkerIndex;

    private const int SmartHighlightIndicatorIndex = 7;
    private const int StyleTokenIndicatorStart = 8;
    private const int StyleTokenCount = 5;

    private static readonly Color[] StyleTokenColors =
    {
        Color.FromArgb(0, 188, 212),   // Token 1 (Indicator 8): Cyan
        Color.FromArgb(255, 152, 0),   // Token 2 (Indicator 9): Orange
        Color.FromArgb(76, 175, 80),   // Token 3 (Indicator 10): Green
        Color.FromArgb(171, 71, 188),  // Token 4 (Indicator 11): Purple
        Color.FromArgb(255, 235, 59)   // Token 5 (Indicator 12): Yellow
    };

    private static bool TryInterceptKey(WinFormsKeys keyData, Func<Key, ModifierKeys, bool>? interceptor)
    {
        if (interceptor is null)
            return false;

        WinFormsKeys keyCode = keyData & WinFormsKeys.KeyCode;
        if (keyCode == WinFormsKeys.None ||
            keyCode == WinFormsKeys.ControlKey ||
            keyCode == WinFormsKeys.ShiftKey ||
            keyCode == WinFormsKeys.Menu)
        {
            return false;
        }

        ModifierKeys mods = ModifierKeys.None;
        if ((keyData & WinFormsKeys.Control) == WinFormsKeys.Control) mods |= ModifierKeys.Control;
        if ((keyData & WinFormsKeys.Shift) == WinFormsKeys.Shift) mods |= ModifierKeys.Shift;
        if ((keyData & WinFormsKeys.Alt) == WinFormsKeys.Alt) mods |= ModifierKeys.Alt;

        Key wpfKey = KeyInterop.KeyFromVirtualKey((int)keyCode);
        return wpfKey != Key.None && interceptor(wpfKey, mods);
    }

    private sealed class InterceptingScintilla : Scintilla
    {
        public Func<Key, ModifierKeys, bool>? ShortcutInterceptor { get; set; }

        protected override bool ProcessCmdKey(ref Message msg, WinFormsKeys keyData)
        {
            if (TryInterceptKey(keyData, ShortcutInterceptor))
            {
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    private readonly InterceptingScintilla _scintilla;
    private readonly WindowsFormsHost _host;
    private int _maxLineNumberCharLength;
    private int _lastBracePos = -1;
    private ThemeDefinition _currentTheme = new();
    private LanguageDefinition? _currentLanguage;

    public Func<Key, ModifierKeys, bool>? ShortcutInterceptor
    {
        get => _scintilla.ShortcutInterceptor;
        set => _scintilla.ShortcutInterceptor = value;
    }

    public ScintillaEditorHost()
    {
        _scintilla = new InterceptingScintilla
        {
            Dock = DockStyle.Fill,
            BorderStyle = ScintillaNET.BorderStyle.None
        };

        ConfigureDefaults();
        WireEvents();

        _host = new WindowsFormsHost
        {
            Child = _scintilla
        };

        Content = _host;

        ApplyTheme(_currentTheme);
    }

    public Scintilla Scintilla => _scintilla;

    public string Text
    {
        get => _scintilla.Text;
        set => _scintilla.Text = value ?? string.Empty;
    }

    public string SelectedText => _scintilla.SelectedText;

    public bool UseTabs
    {
        get => _scintilla.UseTabs;
        set => _scintilla.UseTabs = value;
    }

    public int TabWidth
    {
        get => _scintilla.TabWidth;
        set => _scintilla.TabWidth = Math.Clamp(value, 1, 16);
    }

    public void DetectAndApplyIndentation()
    {
        var (useTabs, size) = IntelliSenseHelper.DetectIndentation(_scintilla.Text);
        _scintilla.UseTabs = useTabs;
        _scintilla.TabWidth = size;
    }

    public int CurrentLine => _scintilla.CurrentLine + 1;

    public int CurrentColumn => _scintilla.GetColumn(_scintilla.CurrentPosition) + 1;

    public int CurrentOffset => _scintilla.CurrentPosition;

    public int LineCount => _scintilla.Lines.Count;

    public bool IsAtEndOfFile => _scintilla.CurrentPosition >= _scintilla.TextLength;

    public event EventHandler? TextChanged;

    public event EventHandler<(int Line, int Column, int Offset)>? CursorPositionChanged;

    public void ApplyTheme(ThemeDefinition theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        _currentTheme = theme;

        var bg = ParseColor(theme.Ui.WindowBackground, Color.FromArgb(30, 30, 30));
        var fg = ParseColor(theme.Ui.Foreground, Color.FromArgb(212, 212, 212));
        var gutterBg = ParseColor(theme.Ui.GutterBackground, bg);
        var gutterFg = ParseColor(theme.Ui.GutterForeground, Color.FromArgb(133, 133, 133));
        var activeLineBg = ParseColor(theme.Ui.ActiveLineBackground, Color.FromArgb(40, 40, 40));
        var selectionBg = ParseColor(theme.Ui.SelectionBackground, Color.FromArgb(38, 79, 120));
        var caretColor = ParseColor(theme.Ui.Caret, Color.FromArgb(174, 175, 173));
        var whitespaceColor = ParseColor(theme.Ui.Whitespace, Color.FromArgb(64, 64, 64));
        var braceMatchBg = ParseColor(theme.Ui.BraceMatch, Color.FromArgb(59, 81, 77));
        var accent = ParseColor(theme.Ui.Accent, Color.FromArgb(0, 122, 204));
        var border = ParseColor(theme.Ui.Border, Color.FromArgb(63, 63, 70));

        _scintilla.StyleResetDefault();
        _scintilla.Styles[ScintillaStyle.Default].Font = string.IsNullOrWhiteSpace(theme.FontFamily) ? "Consolas" : theme.FontFamily;
        _scintilla.Styles[ScintillaStyle.Default].Size = theme.FontSize > 0 ? theme.FontSize : 11;
        _scintilla.Styles[ScintillaStyle.Default].BackColor = bg;
        _scintilla.Styles[ScintillaStyle.Default].ForeColor = fg;
        _scintilla.StyleClearAll();

        _scintilla.Styles[ScintillaStyle.LineNumber].BackColor = gutterBg;
        _scintilla.Styles[ScintillaStyle.LineNumber].ForeColor = gutterFg;

        _scintilla.Styles[ScintillaStyle.BraceLight].BackColor = braceMatchBg;
        _scintilla.Styles[ScintillaStyle.BraceLight].ForeColor = accent;
        _scintilla.Styles[ScintillaStyle.BraceLight].Bold = true;
        _scintilla.Styles[ScintillaStyle.BraceBad].ForeColor = ParseColor(theme.Tokens.Error, Color.Red);
        _scintilla.Styles[ScintillaStyle.BraceBad].BackColor = bg;

        _scintilla.CaretForeColor = caretColor;
        _scintilla.AdditionalCaretForeColor = caretColor;
        _scintilla.CaretLineBackColor = Color.FromArgb(255, activeLineBg);
        _scintilla.CaretLineVisibleAlways = true;

        _scintilla.SelectionBackColor = selectionBg;
        _scintilla.WhitespaceTextColor = whitespaceColor;
        _scintilla.EdgeColor = border;

        _scintilla.SetFoldMarginColor(true, gutterBg);
        _scintilla.SetFoldMarginHighlightColor(true, gutterBg);

        for (var i = Marker.FolderEnd; i <= Marker.FolderOpen; i++)
        {
            _scintilla.Markers[i].SetForeColor(gutterBg);
            _scintilla.Markers[i].SetBackColor(gutterFg);
        }

        _scintilla.Markers[BookmarkMarkerIndex].SetForeColor(accent);
        _scintilla.Markers[BookmarkMarkerIndex].SetBackColor(accent);

        _scintilla.Indicators[SmartHighlightIndicatorIndex].ForeColor = accent;

        if (_currentLanguage is not null)
        {
            ApplyLanguage(_currentLanguage);
        }
    }

    public void ApplyLanguage(LanguageDefinition language)
    {
        ArgumentNullException.ThrowIfNull(language);
        _currentLanguage = language;

        var lexerName = MapLexerName(language.ScintillaLexer);
        try
        {
            _scintilla.LexerName = lexerName;
        }
        catch
        {
            _scintilla.LexerName = "null";
            lexerName = "null";
        }

        _scintilla.SetProperty("fold", "1");
        _scintilla.SetProperty("fold.compact", "1");

        var kw0 = language.Keywords.Count > 0 ? string.Join(" ", language.Keywords) : string.Empty;
        var kw1 = language.TypeKeywords.Count > 0 ? string.Join(" ", language.TypeKeywords) : string.Empty;
        _scintilla.SetKeywords(0, kw0);
        _scintilla.SetKeywords(1, kw1);

        ApplyTokenStylesForLexer(lexerName, _currentTheme.Tokens);
    }

    public void FoldLevel(int level)
    {
        if (level < 1 || level > 8)
        {
            return;
        }

        var targetDepth = level - 1;
        foreach (var line in _scintilla.Lines)
        {
            if (!line.FoldLevelFlags.HasFlag(FoldLevelFlags.Header))
            {
                continue;
            }

            var depth = line.FoldLevel - 0x400;
            if (depth == targetDepth)
            {
                line.FoldLine(FoldAction.Contract);
            }
        }
    }

    public void FoldAll() => _scintilla.FoldAll(FoldAction.Contract);

    public void UnfoldAll() => _scintilla.FoldAll(FoldAction.Expand);

    public void InsertColumnText(string text)
    {
        var value = text ?? string.Empty;
        _scintilla.BeginUndoAction();
        try
        {
            if (_scintilla.Selections.Count > 1)
            {
                for (var i = _scintilla.Selections.Count - 1; i >= 0; i--)
                {
                    var sel = _scintilla.Selections[i];
                    _scintilla.SetTargetRange(sel.Start, sel.End);
                    _scintilla.ReplaceTarget(value);
                }
            }
            else
            {
                _scintilla.ReplaceSelection(value);
            }
        }
        finally
        {
            _scintilla.EndUndoAction();
        }
    }

    public void InsertColumnNumbers(int start, int step, int repeat = 1, string format = "D")
    {
        var safeRepeat = Math.Max(1, repeat);
        var safeFormat = string.IsNullOrWhiteSpace(format) ? "D" : format;

        _scintilla.BeginUndoAction();
        try
        {
            if (_scintilla.Selections.Count > 1)
            {
                var ordered = _scintilla.Selections
                    .Select((s, idx) => (Selection: s, Index: idx))
                    .OrderBy(x => x.Selection.Start)
                    .ToList();

                var numbers = new string[ordered.Count];
                for (var i = 0; i < ordered.Count; i++)
                {
                    var num = start + ((i / safeRepeat) * step);
                    numbers[i] = num.ToString(safeFormat);
                }

                for (var i = ordered.Count - 1; i >= 0; i--)
                {
                    var sel = ordered[i].Selection;
                    _scintilla.SetTargetRange(sel.Start, sel.End);
                    _scintilla.ReplaceTarget(numbers[i]);
                }
            }
            else
            {
                var startLine = _scintilla.LineFromPosition(_scintilla.SelectionStart);
                var endLine = _scintilla.LineFromPosition(_scintilla.SelectionEnd);
                var col = _scintilla.GetColumn(_scintilla.SelectionStart);

                for (var lineIdx = endLine; lineIdx >= startLine; lineIdx--)
                {
                    var offsetIdx = lineIdx - startLine;
                    var num = start + ((offsetIdx / safeRepeat) * step);
                    var text = num.ToString(safeFormat);
                    var line = _scintilla.Lines[lineIdx];
                    var insertPos = Math.Min(line.Position + col, line.EndPosition);
                    _scintilla.InsertText(insertPos, text);
                }
            }
        }
        finally
        {
            _scintilla.EndUndoAction();
        }
    }

    public int SelectNextOccurrence()
    {
        if (string.IsNullOrEmpty(_scintilla.SelectedText))
        {
            return TrySelectWordAtCaret() ? 1 : 0;
        }

        var target = _scintilla.SelectedText;
        var lastSelection = _scintilla.Selections[_scintilla.Selections.Count - 1];
        var searchFrom = lastSelection.End;

        _scintilla.SearchFlags = SearchFlags.MatchCase;

        if (TryFindNextUnselected(target, searchFrom, _scintilla.TextLength, out var matchStart, out var matchEnd) ||
            (searchFrom > 0 && TryFindNextUnselected(target, 0, searchFrom, out matchStart, out matchEnd)))
        {
            _scintilla.AddSelection(matchEnd, matchStart);
            _scintilla.ScrollCaret();
        }

        return _scintilla.Selections.Count;
    }

    public int SelectAllOccurrences()
    {
        if (string.IsNullOrEmpty(_scintilla.SelectedText) && !TrySelectWordAtCaret())
        {
            return 0;
        }

        var target = _scintilla.SelectedText;
        if (string.IsNullOrEmpty(target))
        {
            return _scintilla.Selections.Count;
        }

        const int maxSelections = 500;
        _scintilla.SearchFlags = SearchFlags.MatchCase;
        _scintilla.TargetStart = 0;
        _scintilla.TargetEnd = _scintilla.TextLength;

        while (_scintilla.Selections.Count < maxSelections && _scintilla.SearchInTarget(target) != -1)
        {
            var matchStart = _scintilla.TargetStart;
            var matchEnd = _scintilla.TargetEnd;

            if (!IsRangeSelected(matchStart, matchEnd))
            {
                _scintilla.AddSelection(matchEnd, matchStart);
            }

            if (matchEnd <= matchStart)
            {
                break;
            }

            _scintilla.TargetStart = matchEnd;
            _scintilla.TargetEnd = _scintilla.TextLength;
        }

        return _scintilla.Selections.Count;
    }

    private bool TrySelectWordAtCaret()
    {
        var pos = _scintilla.CurrentPosition;
        var wordStart = _scintilla.WordStartPosition(pos, true);
        var wordEnd = _scintilla.WordEndPosition(pos, true);
        if (wordEnd <= wordStart)
        {
            return false;
        }

        _scintilla.SetSelection(wordStart, wordEnd);
        return true;
    }

    private bool TryFindNextUnselected(string target, int rangeStart, int rangeEnd, out int matchStart, out int matchEnd)
    {
        _scintilla.TargetStart = rangeStart;
        _scintilla.TargetEnd = rangeEnd;

        while (_scintilla.SearchInTarget(target) != -1)
        {
            matchStart = _scintilla.TargetStart;
            matchEnd = _scintilla.TargetEnd;

            if (!IsRangeSelected(matchStart, matchEnd))
            {
                return true;
            }

            if (matchEnd <= matchStart)
            {
                break;
            }

            _scintilla.TargetStart = matchEnd;
            _scintilla.TargetEnd = rangeEnd;
        }

        matchStart = -1;
        matchEnd = -1;
        return false;
    }

    private bool IsRangeSelected(int start, int end)
    {
        for (var i = 0; i < _scintilla.Selections.Count; i++)
        {
            var sel = _scintilla.Selections[i];
            if (sel.Start == start && sel.End == end)
            {
                return true;
            }
        }

        return false;
    }

    public void ToggleBookmark(int? lineNumber = null)
    {
        var lineIndex = lineNumber.HasValue
            ? Math.Clamp(lineNumber.Value - 1, 0, Math.Max(0, _scintilla.Lines.Count - 1))
            : _scintilla.CurrentLine;

        var line = _scintilla.Lines[lineIndex];
        if ((line.MarkerGet() & BookmarkMarkerMask) != 0)
        {
            line.MarkerDelete(BookmarkMarkerIndex);
        }
        else
        {
            line.MarkerAdd(BookmarkMarkerIndex);
        }
    }

    public bool NextBookmark()
    {
        var current = _scintilla.CurrentLine;
        var next = _scintilla.Lines[Math.Min(current + 1, _scintilla.Lines.Count - 1)].MarkerNext(BookmarkMarkerMask);
        if (next < 0)
        {
            next = _scintilla.Lines[0].MarkerNext(BookmarkMarkerMask);
        }

        if (next >= 0)
        {
            GoToLine(next + 1);
            return true;
        }

        return false;
    }

    public bool PrevBookmark()
    {
        var current = _scintilla.CurrentLine;
        var prev = current > 0
            ? _scintilla.Lines[current - 1].MarkerPrevious(BookmarkMarkerMask)
            : -1;
        if (prev < 0)
        {
            prev = _scintilla.Lines[_scintilla.Lines.Count - 1].MarkerPrevious(BookmarkMarkerMask);
        }

        if (prev >= 0)
        {
            GoToLine(prev + 1);
            return true;
        }

        return false;
    }

    public IReadOnlyList<int> GetBookmarkedLines()
    {
        var result = new List<int>();
        var lineIndex = _scintilla.Lines[0].MarkerNext(BookmarkMarkerMask);
        while (lineIndex >= 0)
        {
            result.Add(lineIndex + 1);
            if (lineIndex + 1 >= _scintilla.Lines.Count)
            {
                break;
            }

            lineIndex = _scintilla.Lines[lineIndex + 1].MarkerNext(BookmarkMarkerMask);
        }

        return result;
    }

    public void ApplyStyleToken(int tokenIndex, string? text = null)
    {
        if (tokenIndex < 1 || tokenIndex > StyleTokenCount)
        {
            throw new ArgumentOutOfRangeException(nameof(tokenIndex), "Style token index must be between 1 and 5.");
        }

        var target = text;
        if (string.IsNullOrEmpty(target))
        {
            target = !string.IsNullOrEmpty(_scintilla.SelectedText)
                ? _scintilla.SelectedText
                : _scintilla.GetWordFromPosition(_scintilla.CurrentPosition);
        }

        if (string.IsNullOrEmpty(target))
        {
            return;
        }

        var indicatorIndex = StyleTokenIndicatorStart + (tokenIndex - 1);
        _scintilla.IndicatorCurrent = indicatorIndex;
        _scintilla.SearchFlags = SearchFlags.None;
        _scintilla.TargetStart = 0;
        _scintilla.TargetEnd = _scintilla.TextLength;

        while (_scintilla.SearchInTarget(target) != -1)
        {
            _scintilla.IndicatorFillRange(_scintilla.TargetStart, _scintilla.TargetEnd - _scintilla.TargetStart);
            _scintilla.TargetStart = _scintilla.TargetEnd;
            _scintilla.TargetEnd = _scintilla.TextLength;
        }
    }

    public void ClearStyleToken(int tokenIndex)
    {
        if (tokenIndex < 1 || tokenIndex > StyleTokenCount)
        {
            throw new ArgumentOutOfRangeException(nameof(tokenIndex), "Style token index must be between 1 and 5.");
        }

        _scintilla.IndicatorCurrent = StyleTokenIndicatorStart + (tokenIndex - 1);
        _scintilla.IndicatorClearRange(0, _scintilla.TextLength);
    }

    public void ClearAllStyleTokens()
    {
        for (var i = 1; i <= StyleTokenCount; i++)
        {
            ClearStyleToken(i);
        }
    }

    public void SetWordWrap(bool enabled)
    {
        _scintilla.WrapMode = enabled ? WrapMode.Word : WrapMode.None;
    }

    public void SetShowWhitespace(bool enabled)
    {
        _scintilla.ViewWhitespace = enabled ? WhitespaceMode.VisibleAlways : WhitespaceMode.Invisible;
    }

    public void SetShowEol(bool enabled)
    {
        _scintilla.ViewEol = enabled;
    }

    public void SetEdgeGuide(bool enabled, int column = 80)
    {
        _scintilla.EdgeColumn = Math.Max(1, column);
        _scintilla.EdgeMode = enabled ? EdgeMode.Line : EdgeMode.None;
    }

    public void ZoomIn() => _scintilla.ZoomIn();

    public void ZoomOut() => _scintilla.ZoomOut();

    public void ZoomReset() => _scintilla.Zoom = 0;

    public void ToggleCommentLines()
    {
        var prefix = string.IsNullOrWhiteSpace(_currentLanguage?.LineComment)
            ? "//"
            : _currentLanguage.LineComment;

        var startLine = _scintilla.LineFromPosition(_scintilla.SelectionStart);
        var endLine = _scintilla.LineFromPosition(_scintilla.SelectionEnd);
        if (endLine > startLine && _scintilla.SelectionEnd == _scintilla.Lines[endLine].Position)
        {
            endLine--;
        }

        var allCommented = true;
        for (var i = startLine; i <= endLine; i++)
        {
            var trimmed = _scintilla.Lines[i].Text.TrimStart();
            if (trimmed.Length > 0 && !trimmed.StartsWith(prefix, StringComparison.Ordinal))
            {
                allCommented = false;
                break;
            }
        }

        _scintilla.BeginUndoAction();
        try
        {
            for (var i = startLine; i <= endLine; i++)
            {
                var line = _scintilla.Lines[i];
                var text = line.Text;
                var leadingLen = 0;
                while (leadingLen < text.Length && (text[leadingLen] == ' ' || text[leadingLen] == '\t'))
                {
                    leadingLen++;
                }

                if (allCommented)
                {
                    var afterIndent = text.AsSpan(leadingLen);
                    if (afterIndent.StartsWith(prefix.AsSpan(), StringComparison.Ordinal))
                    {
                        var removeLen = prefix.Length;
                        if (afterIndent.Length > prefix.Length && afterIndent[prefix.Length] == ' ')
                        {
                            removeLen++;
                        }

                        _scintilla.DeleteRange(line.Position + leadingLen, removeLen);
                    }
                }
                else if (text.Trim().Length > 0 || startLine == endLine)
                {
                    _scintilla.InsertText(line.Position + leadingLen, prefix + " ");
                }
            }
        }
        finally
        {
            _scintilla.EndUndoAction();
        }
    }

    public void TriggerAutoComplete(IEnumerable<string>? extraWords = null)
    {
        var pos = _scintilla.CurrentPosition;
        var wordStart = _scintilla.WordStartPosition(pos, true);
        var prefix = _scintilla.GetTextRange(wordStart, pos - wordStart);

        // Detect qualifier before '.' or '::' (e.g. "Console." or "document.")
        string? qualifier = null;
        if (wordStart >= 2)
        {
            string beforeWord = _scintilla.GetTextRange(Math.Max(0, wordStart - 40), Math.Min(40, wordStart));
            if (beforeWord.EndsWith(".", StringComparison.Ordinal) || beforeWord.EndsWith("::", StringComparison.Ordinal))
            {
                int sepLen = beforeWord.EndsWith("::", StringComparison.Ordinal) ? 2 : 1;
                string head = beforeWord[..^sepLen];
                var m = Regex.Match(head, @"([A-Za-z_][A-Za-z0-9_]*)$");
                if (m.Success)
                {
                    qualifier = m.Groups[1].Value;
                }
            }
            else if (beforeWord.EndsWith("<", StringComparison.Ordinal))
            {
                prefix = "<" + prefix;
            }
        }

        var items = IntelliSenseHelper.BuildCompletionList(_currentLanguage, _scintilla.Text, prefix, qualifier);
        if (extraWords is not null)
        {
            var merged = extraWords.Where(w => !string.IsNullOrWhiteSpace(w))
                .Concat(items)
                .Distinct(StringComparer.Ordinal)
                .Take(80)
                .ToList();
            items = merged;
        }

        if (items.Count > 0)
        {
            int lenEntered = prefix.StartsWith('<') ? prefix.Length - 1 : prefix.Length;
            _scintilla.AutoCShow(Math.Max(0, lenEntered), string.Join("\n", items));
        }
    }

    public void GoToLine(int lineNumber)
    {
        if (_scintilla.Lines.Count == 0)
        {
            return;
        }

        var index = Math.Clamp(lineNumber - 1, 0, _scintilla.Lines.Count - 1);
        var line = _scintilla.Lines[index];
        line.EnsureVisible();
        _scintilla.GotoPosition(line.Position);
        _scintilla.ScrollCaret();
    }

    public void GoToOffset(int offset)
    {
        var clamped = Math.Clamp(offset, 0, _scintilla.TextLength);
        var lineIndex = _scintilla.LineFromPosition(clamped);
        _scintilla.Lines[lineIndex].EnsureVisible();
        _scintilla.GotoPosition(clamped);
        _scintilla.ScrollCaret();
    }

    public void InsertText(string text)
    {
        _scintilla.ReplaceSelection(text ?? string.Empty);
    }

    public void ExecuteEditorCommand(string commandName, string? argument = null)
    {
        if (string.IsNullOrWhiteSpace(commandName))
        {
            return;
        }

        switch (commandName.Trim().ToUpperInvariant())
        {
            case "INSERTTEXT":
                InsertText(argument ?? string.Empty);
                break;
            case "NEWLINE":
                _scintilla.ExecuteCmd(Command.NewLine);
                break;
            case "TAB":
                _scintilla.ExecuteCmd(Command.Tab);
                break;
            case "BACKTAB":
                _scintilla.ExecuteCmd(Command.BackTab);
                break;
            case "DELETE":
                _scintilla.Clear();
                break;
            case "BACKSPACE":
                _scintilla.ExecuteCmd(Command.DeleteBack);
                break;
            case "SELECTALL":
                _scintilla.SelectAll();
                break;
            case "COPY":
                _scintilla.Copy();
                break;
            case "CUT":
                _scintilla.Cut();
                break;
            case "PASTE":
                _scintilla.Paste();
                break;
            case "UNDO":
                _scintilla.Undo();
                break;
            case "REDO":
                _scintilla.Redo();
                break;
            case "DUPLICATELINE":
                _scintilla.ExecuteCmd(Command.LineDuplicate);
                break;
            case "DELETELINE":
                _scintilla.ExecuteCmd(Command.LineDelete);
                break;
            case "UPPERCASE":
                _scintilla.ExecuteCmd(Command.Uppercase);
                break;
            case "LOWERCASE":
                _scintilla.ExecuteCmd(Command.Lowercase);
                break;
            case "COMMENTTOGGLE":
                ToggleCommentLines();
                break;
            case "TOGGLEBOOKMARK":
                ToggleBookmark();
                break;
            case "NEXTBOOKMARK":
                NextBookmark();
                break;
            case "PREVBOOKMARK":
                PrevBookmark();
                break;
            case "FOLDALL":
                FoldAll();
                break;
            case "UNFOLDALL":
                UnfoldAll();
                break;
            case "ZOOMIN":
                ZoomIn();
                break;
            case "ZOOMOUT":
                ZoomOut();
                break;
            case "ZOOMRESET":
                ZoomReset();
                break;
            case "GOTOLINE":
                if (int.TryParse(argument, out var line))
                {
                    GoToLine(line);
                }
                break;
        }
    }

    public bool MoveToNextLine()
    {
        var current = _scintilla.CurrentLine;
        if (current + 1 >= _scintilla.Lines.Count)
        {
            return false;
        }

        var col = _scintilla.GetColumn(_scintilla.CurrentPosition);
        var nextLine = _scintilla.Lines[current + 1];
        var nextPos = Math.Min(nextLine.Position + col, nextLine.EndPosition);
        _scintilla.GotoPosition(nextPos);
        return true;
    }

    private void ConfigureDefaults()
    {
        _scintilla.TabWidth = 4;
        _scintilla.UseTabs = false;
        _scintilla.IndentationGuides = IndentView.LookBoth;
        _scintilla.AutoCSeparator = '\n';
        _scintilla.AutoCIgnoreCase = true;
        _scintilla.AutoCMaxHeight = 12;
        _scintilla.AutoCMaxWidth = 65;
        _scintilla.AutoCDropRestOfWord = true;

        // Multi-cursor
        _scintilla.MultipleSelection = true;
        _scintilla.AdditionalSelectionTyping = true;
        _scintilla.MouseSelectionRectangularSwitch = true;
        _scintilla.AdditionalCaretsBlink = true;
        _scintilla.AdditionalCaretsVisible = true;

        // Line number margin (0)
        var lineMargin = _scintilla.Margins[LineNumberMarginIndex];
        lineMargin.Type = MarginType.Number;
        lineMargin.Width = 40;

        // Bookmark margin (1)
        var bookmarkMargin = _scintilla.Margins[BookmarkMarginIndex];
        bookmarkMargin.Type = MarginType.Symbol;
        bookmarkMargin.Mask = BookmarkMarkerMask;
        bookmarkMargin.Sensitive = true;
        bookmarkMargin.Width = 16;

        _scintilla.Markers[BookmarkMarkerIndex].Symbol = MarkerSymbol.Bookmark;

        // Code folding margin (2)
        var foldMargin = _scintilla.Margins[FoldMarginIndex];
        foldMargin.Type = MarginType.Symbol;
        foldMargin.Mask = Marker.MaskFolders;
        foldMargin.Sensitive = true;
        foldMargin.Width = 16;

        _scintilla.Markers[Marker.Folder].Symbol = MarkerSymbol.BoxPlus;
        _scintilla.Markers[Marker.FolderOpen].Symbol = MarkerSymbol.BoxMinus;
        _scintilla.Markers[Marker.FolderEnd].Symbol = MarkerSymbol.BoxPlusConnected;
        _scintilla.Markers[Marker.FolderMidTail].Symbol = MarkerSymbol.TCorner;
        _scintilla.Markers[Marker.FolderOpenMid].Symbol = MarkerSymbol.BoxMinusConnected;
        _scintilla.Markers[Marker.FolderSub].Symbol = MarkerSymbol.VLine;
        _scintilla.Markers[Marker.FolderTail].Symbol = MarkerSymbol.LCorner;
        _scintilla.AutomaticFold = AutomaticFold.Show | AutomaticFold.Click | AutomaticFold.Change;

        // Smart word highlight indicator (7)
        var smartInd = _scintilla.Indicators[SmartHighlightIndicatorIndex];
        smartInd.Style = IndicatorStyle.StraightBox;
        smartInd.Under = true;
        smartInd.Alpha = 60;
        smartInd.OutlineAlpha = 120;

        // 5 Style Token indicators (8..12)
        for (var i = 0; i < StyleTokenCount; i++)
        {
            var ind = _scintilla.Indicators[StyleTokenIndicatorStart + i];
            ind.Style = IndicatorStyle.StraightBox;
            ind.Under = true;
            ind.Alpha = 85;
            ind.OutlineAlpha = 150;
            ind.ForeColor = StyleTokenColors[i];
        }

        _scintilla.AutoCIgnoreCase = true;
        _scintilla.AutoCMaxHeight = 10;
    }

    private void WireEvents()
    {
        _scintilla.TextChanged += (_, _) =>
        {
            UpdateLineNumberMarginWidth();
            TextChanged?.Invoke(this, EventArgs.Empty);
        };

        _scintilla.UpdateUI += (_, e) =>
        {
            if ((e.Change & (UpdateChange.Selection | UpdateChange.Content)) != 0)
            {
                UpdateBraceMatching();
                UpdateSmartWordHighlight();
                CursorPositionChanged?.Invoke(this, (CurrentLine, CurrentColumn, CurrentOffset));
            }
        };

        _scintilla.CharAdded += (_, e) =>
        {
            char ch = (char)e.Char;
            int pos = _scintilla.CurrentPosition;

            // HTML5 / XML / JSX / Vue / Svelte / PHP tag auto-close on '>'
            if (ch == '>' && IntelliSenseHelper.IsMarkupLanguage(_currentLanguage?.Id))
            {
                int lookback = Math.Min(256, pos);
                string before = _scintilla.GetTextRange(pos - lookback, lookback);
                string? closeTag = IntelliSenseHelper.TryGetHtmlAutoCloseTag(before);
                if (closeTag is not null)
                {
                    _scintilla.InsertText(pos, closeTag);
                    _scintilla.GotoPosition(pos);
                    return;
                }
            }

            // Smart bracket/quote skip-over: if user types closing char matching next char, consume duplicate
            if (ch is ')' or '}' or ']' or '"' && pos < _scintilla.TextLength && _scintilla.GetCharAt(pos) == ch)
            {
                // Remove the just-typed duplicate and advance past the existing closing char
                _scintilla.DeleteRange(pos - 1, 1);
                _scintilla.GotoPosition(pos);
                return;
            }

            // Auto-pair brackets and double quotes like VS Code
            char? closing = ch switch
            {
                '(' => ')',
                '{' => '}',
                '[' => ']',
                '"' => '"',
                _ => null
            };
            if (closing.HasValue && _currentLanguage is not null && !string.Equals(_currentLanguage.Id, "plaintext", StringComparison.OrdinalIgnoreCase))
            {
                _scintilla.InsertText(pos, closing.Value.ToString());
                _scintilla.GotoPosition(pos);
            }

            // VS Code-style auto-complete trigger
            bool isCssOrHtml = _currentLanguage?.Id is "html" or "css" or "scss" or "less" or "vue" or "svelte";
            if ((char.IsLetterOrDigit(ch) || ch == '_' || ch == '.' || ch == '<' || ch == '-' || ch == ':') && !_scintilla.AutoCActive)
            {
                int wordStart = _scintilla.WordStartPosition(pos, true);
                int typedLen = pos - wordStart;
                if (ch == '.' || ch == '<' || (isCssOrHtml && typedLen >= 1) || typedLen >= 2)
                {
                    TriggerAutoComplete();
                }
            }
        };

        _scintilla.MarginClick += (_, e) =>
        {
            if (e.Margin == BookmarkMarginIndex)
            {
                var line = _scintilla.LineFromPosition(e.Position) + 1;
                ToggleBookmark(line);
            }
        };
    }

    private void UpdateLineNumberMarginWidth()
    {
        var charCount = _scintilla.Lines.Count.ToString().Length;
        if (charCount == _maxLineNumberCharLength)
        {
            return;
        }

        _maxLineNumberCharLength = charCount;
        const int padding = 8;
        _scintilla.Margins[LineNumberMarginIndex].Width =
            _scintilla.TextWidth(ScintillaStyle.LineNumber, new string('9', Math.Max(2, charCount + 1))) + padding;
    }

    private void UpdateBraceMatching()
    {
        var caretPos = _scintilla.CurrentPosition;
        var bracePos = -1;

        if (caretPos > 0 && IsBrace(_scintilla.GetCharAt(caretPos - 1)))
        {
            bracePos = caretPos - 1;
        }
        else if (caretPos < _scintilla.TextLength && IsBrace(_scintilla.GetCharAt(caretPos)))
        {
            bracePos = caretPos;
        }

        if (bracePos == _lastBracePos)
        {
            return;
        }

        _lastBracePos = bracePos;
        if (bracePos >= 0)
        {
            var matchPos = _scintilla.BraceMatch(bracePos);
            if (matchPos >= 0)
            {
                _scintilla.BraceHighlight(bracePos, matchPos);
            }
            else
            {
                _scintilla.BraceBadLight(bracePos);
            }
        }
        else
        {
            _scintilla.BraceHighlight(-1, -1);
        }
    }

    private void UpdateSmartWordHighlight()
    {
        _scintilla.IndicatorCurrent = SmartHighlightIndicatorIndex;
        _scintilla.IndicatorClearRange(0, _scintilla.TextLength);

        var word = !string.IsNullOrEmpty(_scintilla.SelectedText)
            ? _scintilla.SelectedText
            : _scintilla.GetWordFromPosition(_scintilla.CurrentPosition);

        if (string.IsNullOrWhiteSpace(word) || word.Length < 2 || word.Any(char.IsWhiteSpace))
        {
            return;
        }

        _scintilla.SearchFlags = SearchFlags.WholeWord | SearchFlags.MatchCase;
        _scintilla.TargetStart = 0;
        _scintilla.TargetEnd = _scintilla.TextLength;

        while (_scintilla.SearchInTarget(word) != -1)
        {
            _scintilla.IndicatorFillRange(_scintilla.TargetStart, _scintilla.TargetEnd - _scintilla.TargetStart);
            _scintilla.TargetStart = _scintilla.TargetEnd;
            _scintilla.TargetEnd = _scintilla.TextLength;
        }
    }

    private void ApplyTokenStylesForLexer(string lexerName, ThemeTokenColors tokens)
    {
        var keyword = ParseColor(tokens.Keyword, Color.FromArgb(86, 156, 214));
        var control = ParseColor(tokens.ControlKeyword, Color.FromArgb(197, 134, 192));
        var type = ParseColor(tokens.Type, Color.FromArgb(78, 201, 176));
        var str = ParseColor(tokens.String, Color.FromArgb(206, 145, 120));
        var num = ParseColor(tokens.Number, Color.FromArgb(181, 206, 168));
        var comment = ParseColor(tokens.Comment, Color.FromArgb(106, 153, 85));
        var op = ParseColor(tokens.Operator, Color.FromArgb(212, 212, 212));
        var regex = ParseColor(tokens.Regex, Color.FromArgb(209, 105, 105));
        var tag = ParseColor(tokens.Tag, Color.FromArgb(86, 156, 214));
        var attr = ParseColor(tokens.Attribute, Color.FromArgb(156, 220, 254));
        var error = ParseColor(tokens.Error, Color.FromArgb(244, 71, 71));

        switch (lexerName)
        {
            case "cpp":
                _scintilla.Styles[ScintillaStyle.Cpp.Comment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Cpp.CommentLine].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Cpp.CommentDoc].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Cpp.CommentLineDoc].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Cpp.Number].ForeColor = num;
                _scintilla.Styles[ScintillaStyle.Cpp.Word].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Cpp.Word2].ForeColor = type;
                _scintilla.Styles[ScintillaStyle.Cpp.String].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Cpp.Character].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Cpp.Verbatim].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Cpp.Preprocessor].ForeColor = control;
                _scintilla.Styles[ScintillaStyle.Cpp.Operator].ForeColor = op;
                _scintilla.Styles[ScintillaStyle.Cpp.Regex].ForeColor = regex;
                break;
            case "python":
                _scintilla.Styles[ScintillaStyle.Python.CommentLine].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Python.CommentBlock].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Python.Number].ForeColor = num;
                _scintilla.Styles[ScintillaStyle.Python.Word].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Python.Word2].ForeColor = type;
                _scintilla.Styles[ScintillaStyle.Python.String].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Python.Character].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Python.Triple].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Python.TripleDouble].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Python.Operator].ForeColor = op;
                _scintilla.Styles[ScintillaStyle.Python.Decorator].ForeColor = control;
                break;
            case "json":
                _scintilla.Styles[ScintillaStyle.Json.Number].ForeColor = num;
                _scintilla.Styles[ScintillaStyle.Json.String].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Json.PropertyName].ForeColor = attr;
                _scintilla.Styles[ScintillaStyle.Json.Keyword].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Json.LineComment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Json.BlockComment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Json.Operator].ForeColor = op;
                _scintilla.Styles[ScintillaStyle.Json.Error].ForeColor = error;
                break;
            case "xml":
            case "html":
                _scintilla.Styles[ScintillaStyle.Xml.Tag].ForeColor = tag;
                _scintilla.Styles[ScintillaStyle.Xml.TagEnd].ForeColor = tag;
                _scintilla.Styles[ScintillaStyle.Xml.Attribute].ForeColor = attr;
                _scintilla.Styles[ScintillaStyle.Xml.DoubleString].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Xml.SingleString].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Xml.Comment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Xml.Number].ForeColor = num;
                break;
            case "sql":
                _scintilla.Styles[ScintillaStyle.Sql.Comment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Sql.CommentLine].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Sql.Number].ForeColor = num;
                _scintilla.Styles[ScintillaStyle.Sql.Word].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Sql.Word2].ForeColor = type;
                _scintilla.Styles[ScintillaStyle.Sql.String].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Sql.Character].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Sql.Operator].ForeColor = op;
                break;
            case "css":
                _scintilla.Styles[ScintillaStyle.Css.Comment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Css.Tag].ForeColor = tag;
                _scintilla.Styles[ScintillaStyle.Css.Class].ForeColor = type;
                _scintilla.Styles[ScintillaStyle.Css.Id].ForeColor = attr;
                _scintilla.Styles[ScintillaStyle.Css.Attribute].ForeColor = attr;
                _scintilla.Styles[ScintillaStyle.Css.Value].ForeColor = num;
                _scintilla.Styles[ScintillaStyle.Css.DoubleString].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Css.SingleString].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Css.Operator].ForeColor = op;
                break;
            case "markdown":
                _scintilla.Styles[ScintillaStyle.Markdown.Header1].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Markdown.Header2].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Markdown.Header3].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Markdown.Code].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Markdown.Code2].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Markdown.CodeBk].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Markdown.Link].ForeColor = attr;
                _scintilla.Styles[ScintillaStyle.Markdown.BlockQuote].ForeColor = comment;
                break;
            case "powershell":
                _scintilla.Styles[ScintillaStyle.PowerShell.Comment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.PowerShell.Number].ForeColor = num;
                _scintilla.Styles[ScintillaStyle.PowerShell.Keyword].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.PowerShell.String].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.PowerShell.Character].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.PowerShell.Variable].ForeColor = attr;
                _scintilla.Styles[ScintillaStyle.PowerShell.Operator].ForeColor = op;
                break;
            case "lua":
                _scintilla.Styles[ScintillaStyle.Lua.Comment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Lua.CommentLine].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Lua.Number].ForeColor = num;
                _scintilla.Styles[ScintillaStyle.Lua.Word].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Lua.Word2].ForeColor = type;
                _scintilla.Styles[ScintillaStyle.Lua.String].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Lua.Character].ForeColor = str;
                _scintilla.Styles[ScintillaStyle.Lua.Operator].ForeColor = op;
                break;
            case "batch":
                _scintilla.Styles[ScintillaStyle.Batch.Comment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Batch.Word].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Batch.Label].ForeColor = control;
                _scintilla.Styles[ScintillaStyle.Batch.Operator].ForeColor = op;
                break;
            case "props":
                _scintilla.Styles[ScintillaStyle.Properties.Comment].ForeColor = comment;
                _scintilla.Styles[ScintillaStyle.Properties.Section].ForeColor = keyword;
                _scintilla.Styles[ScintillaStyle.Properties.Key].ForeColor = attr;
                _scintilla.Styles[ScintillaStyle.Properties.Assignment].ForeColor = op;
                break;
        }
    }

    private static string MapLexerName(string? rawLexer)
    {
        if (string.IsNullOrWhiteSpace(rawLexer))
        {
            return "null";
        }

        return rawLexer.Trim().ToLowerInvariant() switch
        {
            "csharp" or "c#" or "cs" or "java" or "javascript" or "js" or "typescript" or "ts" or "c" or "c++" => "cpp",
            "py" => "python",
            "ps1" or "pwsh" => "powershell",
            "bat" or "cmd" => "batch",
            "ini" or "properties" => "props",
            "md" => "markdown",
            "htm" => "html",
            var other => other
        };
    }

    private static bool IsBrace(int c) => c is '(' or ')' or '[' or ']' or '{' or '}';

    private static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        try
        {
            return ColorTranslator.FromHtml(hex);
        }
        catch
        {
            return fallback;
        }
    }
}
