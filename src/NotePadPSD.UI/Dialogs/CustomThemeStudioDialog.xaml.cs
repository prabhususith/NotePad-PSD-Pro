using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using NotePadPSD.Core.Contracts;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI.Dialogs;

public sealed class ThemeColorRow : INotifyPropertyChanged
{
    private string _hexValue;
    private readonly Action<string> _setter;

    public string Name { get; }

    public string HexValue
    {
        get => _hexValue;
        set
        {
            if (_hexValue != value)
            {
                _hexValue = value;
                _setter(value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(PreviewBrush));
            }
        }
    }

    public Brush PreviewBrush
    {
        get
        {
            var b = new SolidColorBrush(ThemeBrushManager.ParseColor(_hexValue, "#000000"));
            b.Freeze();
            return b;
        }
    }

    public ThemeColorRow(string name, string initialHex, Action<string> setter)
    {
        Name = name;
        _hexValue = initialHex;
        _setter = setter;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? prop = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public partial class CustomThemeStudioDialog : Window
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly IThemeRegistry _themeRegistry;
    private readonly string _customThemesDir;
    private readonly Action<ThemeDefinition> _applyThemeCallback;
    private ThemeDefinition _workingTheme;

    public CustomThemeStudioDialog(
        ThemeDefinition baseTheme,
        IThemeRegistry themeRegistry,
        string customThemesDir,
        Action<ThemeDefinition> applyThemeCallback)
    {
        InitializeComponent();
        Win32DarkTitleBar.Apply(this, baseTheme.IsDark);

        _themeRegistry = themeRegistry;
        _customThemesDir = customThemesDir;
        _applyThemeCallback = applyThemeCallback;
        _workingTheme = CloneTheme(baseTheme);

        LoadThemeIntoUi(_workingTheme);
    }

    private void LoadThemeIntoUi(ThemeDefinition theme)
    {
        _workingTheme = theme;
        NameBox.Text = theme.Name;
        CategoryBox.Text = theme.Category;
        FontFamilyBox.Text = theme.FontFamily;
        FontSizeBox.Text = theme.FontSize.ToString();
        IsDarkCheck.IsChecked = theme.IsDark;

        UiColorsGrid.ItemsSource = new List<ThemeColorRow>
        {
            new("WindowBackground", theme.Ui.WindowBackground, v => theme.Ui.WindowBackground = v),
            new("PanelBackground", theme.Ui.PanelBackground, v => theme.Ui.PanelBackground = v),
            new("TabActiveBackground", theme.Ui.TabActiveBackground, v => theme.Ui.TabActiveBackground = v),
            new("TabInactiveBackground", theme.Ui.TabInactiveBackground, v => theme.Ui.TabInactiveBackground = v),
            new("StatusBarBackground", theme.Ui.StatusBarBackground, v => theme.Ui.StatusBarBackground = v),
            new("Foreground", theme.Ui.Foreground, v => theme.Ui.Foreground = v),
            new("MutedForeground", theme.Ui.MutedForeground, v => theme.Ui.MutedForeground = v),
            new("Accent", theme.Ui.Accent, v => theme.Ui.Accent = v),
            new("Border", theme.Ui.Border, v => theme.Ui.Border = v),
            new("GutterBackground", theme.Ui.GutterBackground, v => theme.Ui.GutterBackground = v),
            new("GutterForeground", theme.Ui.GutterForeground, v => theme.Ui.GutterForeground = v),
            new("ActiveLineBackground", theme.Ui.ActiveLineBackground, v => theme.Ui.ActiveLineBackground = v),
            new("SelectionBackground", theme.Ui.SelectionBackground, v => theme.Ui.SelectionBackground = v),
            new("Caret", theme.Ui.Caret, v => theme.Ui.Caret = v),
            new("Whitespace", theme.Ui.Whitespace, v => theme.Ui.Whitespace = v),
            new("BraceMatch", theme.Ui.BraceMatch, v => theme.Ui.BraceMatch = v),
        };

        TokenColorsGrid.ItemsSource = new List<ThemeColorRow>
        {
            new("Keyword", theme.Tokens.Keyword, v => theme.Tokens.Keyword = v),
            new("ControlKeyword", theme.Tokens.ControlKeyword, v => theme.Tokens.ControlKeyword = v),
            new("Type", theme.Tokens.Type, v => theme.Tokens.Type = v),
            new("String", theme.Tokens.String, v => theme.Tokens.String = v),
            new("Number", theme.Tokens.Number, v => theme.Tokens.Number = v),
            new("Comment", theme.Tokens.Comment, v => theme.Tokens.Comment = v),
            new("Operator", theme.Tokens.Operator, v => theme.Tokens.Operator = v),
            new("Function", theme.Tokens.Function, v => theme.Tokens.Function = v),
            new("Variable", theme.Tokens.Variable, v => theme.Tokens.Variable = v),
            new("Constant", theme.Tokens.Constant, v => theme.Tokens.Constant = v),
            new("Tag", theme.Tokens.Tag, v => theme.Tokens.Tag = v),
            new("Attribute", theme.Tokens.Attribute, v => theme.Tokens.Attribute = v),
            new("Regex", theme.Tokens.Regex, v => theme.Tokens.Regex = v),
            new("Error", theme.Tokens.Error, v => theme.Tokens.Error = v),
        };
    }

    private void SyncHeaderFields()
    {
        _workingTheme.Name = string.IsNullOrWhiteSpace(NameBox.Text) ? "Custom Theme" : NameBox.Text.Trim();
        _workingTheme.Category = string.IsNullOrWhiteSpace(CategoryBox.Text) ? "Custom" : CategoryBox.Text.Trim();
        _workingTheme.FontFamily = string.IsNullOrWhiteSpace(FontFamilyBox.Text) ? "Consolas" : FontFamilyBox.Text.Trim();
        _workingTheme.FontSize = int.TryParse(FontSizeBox.Text, out int sz) && sz > 5 ? sz : 11;
        _workingTheme.IsDark = IsDarkCheck.IsChecked == true;
        if (string.IsNullOrWhiteSpace(_workingTheme.Id))
        {
            _workingTheme.Id = Slugify(_workingTheme.Name);
        }
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        SyncHeaderFields();
        _applyThemeCallback(CloneTheme(_workingTheme));
        Win32DarkTitleBar.Apply(this, _workingTheme.IsDark);
    }

    private async void SaveCustom_Click(object sender, RoutedEventArgs e)
    {
        SyncHeaderFields();
        _workingTheme.Id = Slugify(_workingTheme.Name);
        await _themeRegistry.SaveCustomThemeAsync(_workingTheme, _customThemesDir);
        _applyThemeCallback(CloneTheme(_workingTheme));
        MessageBox.Show(this, $"Saved custom theme '{_workingTheme.Name}' to:\n{_customThemesDir}", "Theme Studio", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void ImportJson_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Theme JSON (*.json)|*.json|All Files (*.*)|*.*" };
        if (dlg.ShowDialog(this) != true)
            return;

        try
        {
            string json = await File.ReadAllTextAsync(dlg.FileName);
            var loaded = JsonSerializer.Deserialize<ThemeDefinition>(json, JsonOptions);
            if (loaded is not null)
                LoadThemeIntoUi(loaded);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to import JSON theme:\n{ex.Message}", "Theme Studio", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ExportJson_Click(object sender, RoutedEventArgs e)
    {
        SyncHeaderFields();
        var dlg = new SaveFileDialog { Filter = "Theme JSON (*.json)|*.json", FileName = $"{Slugify(_workingTheme.Name)}.json" };
        if (dlg.ShowDialog(this) != true)
            return;

        string json = JsonSerializer.Serialize(_workingTheme, JsonOptions);
        await File.WriteAllTextAsync(dlg.FileName, json);
    }

    private async void ImportXml_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Notepad++ Theme XML (*.xml)|*.xml|All Files (*.*)|*.*" };
        if (dlg.ShowDialog(this) != true)
            return;

        try
        {
            string xml = await File.ReadAllTextAsync(dlg.FileName);
            string name = Path.GetFileNameWithoutExtension(dlg.FileName);
            var imported = _themeRegistry.ImportNotepadPlusPlusXml(xml, name);
            LoadThemeIntoUi(imported);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to import Notepad++ XML theme:\n{ex.Message}", "Theme Studio", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ExportXml_Click(object sender, RoutedEventArgs e)
    {
        SyncHeaderFields();
        var dlg = new SaveFileDialog { Filter = "Notepad++ Theme XML (*.xml)|*.xml", FileName = $"{Slugify(_workingTheme.Name)}.xml" };
        if (dlg.ShowDialog(this) != true)
            return;

        string xml = _themeRegistry.ExportToNotepadPlusPlusXml(_workingTheme);
        await File.WriteAllTextAsync(dlg.FileName, xml);
    }

    private static string Slugify(string name)
    {
        var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        return new string(chars).Trim('-');
    }

    private static ThemeDefinition CloneTheme(ThemeDefinition src)
    {
        string json = JsonSerializer.Serialize(src, JsonOptions);
        return JsonSerializer.Deserialize<ThemeDefinition>(json, JsonOptions) ?? new ThemeDefinition();
    }
}
