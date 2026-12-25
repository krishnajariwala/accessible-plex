using System.Windows;
using System.Windows.Input;
using AccessiblePlex.Helpers;
using AccessiblePlex.ViewModels;

namespace AccessiblePlex.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;

    public bool ShouldRefreshServers { get; private set; }
    public bool ShouldSignOut { get; private set; }
    public bool ShouldRunWizard { get; private set; }

    public SettingsWindow(App app)
    {
        InitializeComponent();
        WindowThemeHelper.EnableDarkTitleBar(this);
        _vm = new SettingsViewModel(app);
        DataContext = _vm;

        _vm.CloseRequested += () => Close();
        _vm.RefreshServersRequested += () => { ShouldRefreshServers = true; Close(); };
        _vm.SignOutRequested += () => { ShouldSignOut = true; Close(); };
        _vm.RunSetupWizardRequested += () => { ShouldRunWizard = true; Close(); };
        _vm.UpdateFoundRequested += update =>
        {
            var dlg = new UpdateAvailableWindow(app, update) { Owner = this };
            dlg.ShowDialog();
        };

        Loaded += async (_, _) => await _vm.LoadMpvDevicesAsync();
    }

    private void OnGeminiKeyChanged(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.PasswordBox pb) _vm.PendingGeminiKey = pb.Password;
    }

    private void OnClaudeKeyChanged(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.PasswordBox pb) _vm.PendingClaudeKey = pb.Password;
    }

    private void OnOpenAiKeyChanged(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.PasswordBox pb) _vm.PendingOpenAiKey = pb.Password;
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
