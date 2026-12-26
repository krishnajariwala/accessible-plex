using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AccessiblePlex.ViewModels;

namespace AccessiblePlex.Views;

public partial class SettingsView : UserControl
{
    private SettingsViewModel? _vm;

    public SettingsView()
    {
        InitializeComponent();
    }

    public void Bind(SettingsViewModel viewModel)
    {
        _vm = viewModel;
        DataContext = viewModel;
        GeminiKeyBox.Clear();
        ClaudeKeyBox.Clear();
        OpenAiKeyBox.Clear();
        SettingsTabs.SelectedIndex = 0;
    }

    public void FocusInitialTab()
    {
        if (SettingsTabs.SelectedItem is TabItem ti)
        {
            ti.Focus();
        }
        else
        {
            SettingsTabs.Focus();
        }
    }

    private void OnSettingsTabsPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && Keyboard.FocusedElement is TabItem)
        {
            if (SettingsTabs.Template.FindName("PART_SelectedContentHost", SettingsTabs) is UIElement contentHost)
            {
                if (contentHost.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)))
                {
                    e.Handled = true;
                }
            }
        }
    }

    private void OnGeminiKeyChanged(object sender, RoutedEventArgs e)
    {
        if (_vm is not null && sender is PasswordBox pb) _vm.PendingGeminiKey = pb.Password;
    }

    private void OnClaudeKeyChanged(object sender, RoutedEventArgs e)
    {
        if (_vm is not null && sender is PasswordBox pb) _vm.PendingClaudeKey = pb.Password;
    }

    private void OnOpenAiKeyChanged(object sender, RoutedEventArgs e)
    {
        if (_vm is not null && sender is PasswordBox pb) _vm.PendingOpenAiKey = pb.Password;
    }
}
