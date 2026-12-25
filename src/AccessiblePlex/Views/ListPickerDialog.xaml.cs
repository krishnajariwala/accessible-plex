using System.Windows;
using System.Windows.Input;
using AccessiblePlex.Helpers;

namespace AccessiblePlex.Views;

public partial class ListPickerDialog : Window
{
    public int SelectedIndex { get; private set; } = -1;
    public string EnteredPin => PinBox.Password;

    public ListPickerDialog(string title, string prompt, IEnumerable<string> items, bool showPinBox = false)
    {
        InitializeComponent();
        WindowThemeHelper.EnableDarkTitleBar(this);
        Title = title;
        PromptText.Text = prompt;
        foreach (var item in items)
        {
            PickerList.Items.Add(item);
        }
        if (PickerList.Items.Count > 0)
        {
            PickerList.SelectedIndex = 0;
        }
        if (showPinBox)
        {
            PinPanel.Visibility = Visibility.Visible;
        }
        Loaded += (_, _) => PickerList.Focus();
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (PickerList.SelectedIndex >= 0)
        {
            SelectedIndex = PickerList.SelectedIndex;
            DialogResult = true;
            Close();
        }
    }

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e) => OnConfirmClick(sender, e);

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnConfirmClick(sender, e);
            e.Handled = true;
        }
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
    }
}
