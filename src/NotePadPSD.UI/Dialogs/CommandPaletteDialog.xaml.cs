using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI.Dialogs;

public sealed record PaletteCommandItem(string CommandId, string Category, string Title, string GestureText, Action Execute);

public partial class CommandPaletteDialog : Window
{
    private readonly IReadOnlyList<PaletteCommandItem> _allCommands;

    public CommandPaletteDialog(IEnumerable<PaletteCommandItem> commands, bool isDark)
    {
        InitializeComponent();
        Win32DarkTitleBar.Apply(this, isDark);
        _allCommands = commands.ToList();
        RefreshResults(string.Empty);
        QueryBox.Focus();
    }

    private void QueryBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        RefreshResults(QueryBox.Text);
    }

    private void RefreshResults(string query)
    {
        IEnumerable<PaletteCommandItem> filtered = _allCommands;
        if (!string.IsNullOrWhiteSpace(query))
        {
            string q = query.Trim();
            filtered = _allCommands
                .Select(c => (Item: c, Score: FuzzyScore(q, $"{c.Category} {c.Title} {c.CommandId}")))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .Select(x => x.Item);
        }

        var list = filtered.ToList();
        CommandsList.ItemsSource = list;
        if (list.Count > 0)
            CommandsList.SelectedIndex = 0;
    }

    private static int FuzzyScore(string query, string target)
    {
        if (target.Contains(query, StringComparison.OrdinalIgnoreCase))
            return 1000 - target.Length;

        int qi = 0;
        int score = 0;
        for (int ti = 0; ti < target.Length && qi < query.Length; ti++)
        {
            if (char.ToUpperInvariant(target[ti]) == char.ToUpperInvariant(query[qi]))
            {
                score += 10;
                qi++;
            }
        }

        return qi == query.Length ? score : 0;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            ExecuteSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && CommandsList.Items.Count > 0)
        {
            int next = Math.Min(CommandsList.SelectedIndex + 1, CommandsList.Items.Count - 1);
            CommandsList.SelectedIndex = next;
            CommandsList.ScrollIntoView(CommandsList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && CommandsList.Items.Count > 0)
        {
            int prev = Math.Max(CommandsList.SelectedIndex - 1, 0);
            CommandsList.SelectedIndex = prev;
            CommandsList.ScrollIntoView(CommandsList.SelectedItem);
            e.Handled = true;
        }
    }

    private void CommandsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        ExecuteSelected();
    }

    private void ExecuteSelected()
    {
        if (CommandsList.SelectedItem is PaletteCommandItem item)
        {
            Close();
            item.Execute();
        }
    }
}
