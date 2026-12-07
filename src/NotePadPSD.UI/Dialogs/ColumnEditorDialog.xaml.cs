using System.Windows;
using System.Windows.Controls;
using NotePadPSD.UI.Services;

namespace NotePadPSD.UI.Dialogs;

public partial class ColumnEditorDialog : Window
{
    public bool IsTextMode => TextModeRadio.IsChecked == true;
    public string TextToInsert => InsertTextBox.Text;
    public int InitialNumber { get; private set; } = 1;
    public int Step { get; private set; } = 1;
    public int Repeat { get; private set; } = 1;
    public string NumberFormat { get; private set; } = "D";

    public ColumnEditorDialog(bool isDark)
    {
        InitializeComponent();
        Win32DarkTitleBar.Apply(this, isDark);
        UpdateEnabledState();
        InsertTextBox.Focus();
    }

    private void ModeRadio_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
            return;
        UpdateEnabledState();
    }

    private void UpdateEnabledState()
    {
        bool textMode = TextModeRadio.IsChecked == true;
        InsertTextBox.IsEnabled = textMode;
        InitialNumberBox.IsEnabled = !textMode;
        StepBox.IsEnabled = !textMode;
        RepeatBox.IsEnabled = !textMode;
        FormatCombo.IsEnabled = !textMode;
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        if (!IsTextMode)
        {
            if (!int.TryParse(InitialNumberBox.Text, out int initial))
            {
                MessageBox.Show(this, "Initial number must be a valid integer.", "Column Editor", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!int.TryParse(StepBox.Text, out int step))
            {
                MessageBox.Show(this, "Increase by must be a valid integer.", "Column Editor", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!int.TryParse(RepeatBox.Text, out int repeat) || repeat < 1)
            {
                MessageBox.Show(this, "Repeat must be a positive integer.", "Column Editor", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            InitialNumber = initial;
            Step = step;
            Repeat = repeat;
            NumberFormat = (FormatCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "D";
        }

        DialogResult = true;
        Close();
    }
}
