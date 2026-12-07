using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using NotePadPSD.Core.Contracts;

namespace NotePadPSD.UI.Models;

/// <summary>
/// View-model representing a single open document tab in the editor.
/// </summary>
public sealed class TabDocument : INotifyPropertyChanged
{
    private string? _filePath;
    private string _title = "Untitled";
    private string _content = string.Empty;
    private Encoding _encoding = new UTF8Encoding(false);
    private EolMode _eolMode = EolMode.CRLF;
    private string _languageId = "plaintext";
    private string _languageDisplayName = "Plain Text";
    private bool _isDirty;
    private bool _isReadOnly;
    private bool _isPinned;
    private bool _isMonitoring;
    private bool _isLargeFileMode;
    private int _viewIndex;
    private int _caretPosition;
    private int _scrollLine;
    private string? _tabColorHex;
    private string? _tempBackupPath;

    public string Id { get; } = Guid.NewGuid().ToString("N");

    public string? FilePath
    {
        get => _filePath;
        set
        {
            if (SetField(ref _filePath, value))
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    Title = Path.GetFileName(value);
                }
                OnPropertyChanged(nameof(DisplayTitle));
            }
        }
    }

    public string Title
    {
        get => _title;
        set
        {
            if (SetField(ref _title, value))
            {
                OnPropertyChanged(nameof(DisplayTitle));
            }
        }
    }

    public string Content
    {
        get => _content;
        set => SetField(ref _content, value);
    }

    public Encoding Encoding
    {
        get => _encoding;
        set
        {
            if (SetField(ref _encoding, value))
            {
                OnPropertyChanged(nameof(EncodingDisplayName));
            }
        }
    }

    public string EncodingDisplayName
    {
        get
        {
            if (_encoding is UTF8Encoding utf8)
                return utf8.GetPreamble().Length > 0 ? "UTF-8 BOM" : "UTF-8";
            if (_encoding.CodePage == Encoding.Unicode.CodePage)
                return "UTF-16 LE";
            if (_encoding.CodePage == Encoding.BigEndianUnicode.CodePage)
                return "UTF-16 BE";
            if (_encoding.CodePage == 1252)
                return "ANSI (1252)";
            return _encoding.WebName.ToUpperInvariant();
        }
    }

    public EolMode EolMode
    {
        get => _eolMode;
        set => SetField(ref _eolMode, value);
    }

    public string LanguageId
    {
        get => _languageId;
        set => SetField(ref _languageId, value);
    }

    public string LanguageDisplayName
    {
        get => _languageDisplayName;
        set => SetField(ref _languageDisplayName, value);
    }

    public bool IsDirty
    {
        get => _isDirty;
        set
        {
            if (SetField(ref _isDirty, value))
            {
                OnPropertyChanged(nameof(DisplayTitle));
            }
        }
    }

    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (SetField(ref _isReadOnly, value))
            {
                OnPropertyChanged(nameof(DisplayTitle));
            }
        }
    }

    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (SetField(ref _isPinned, value))
            {
                OnPropertyChanged(nameof(DisplayTitle));
            }
        }
    }

    public bool IsMonitoring
    {
        get => _isMonitoring;
        set
        {
            if (SetField(ref _isMonitoring, value))
            {
                OnPropertyChanged(nameof(DisplayTitle));
            }
        }
    }

    public bool IsLargeFileMode
    {
        get => _isLargeFileMode;
        set => SetField(ref _isLargeFileMode, value);
    }

    public int ViewIndex
    {
        get => _viewIndex;
        set => SetField(ref _viewIndex, value);
    }

    public int CaretPosition
    {
        get => _caretPosition;
        set => SetField(ref _caretPosition, value);
    }

    public int ScrollLine
    {
        get => _scrollLine;
        set => SetField(ref _scrollLine, value);
    }

    public string? TabColorHex
    {
        get => _tabColorHex;
        set => SetField(ref _tabColorHex, value);
    }

    public string? TempBackupPath
    {
        get => _tempBackupPath;
        set => SetField(ref _tempBackupPath, value);
    }

    public string DisplayTitle
    {
        get
        {
            var prefix = IsPinned ? "[PIN] " : string.Empty;
            var dirty = IsDirty ? "*" : string.Empty;
            var ro = IsReadOnly ? " [RO]" : string.Empty;
            var mon = IsMonitoring ? " [TAIL]" : string.Empty;
            return $"{prefix}{dirty}{Title}{ro}{mon}";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
