using System.Windows;
using System.Windows.Input;
using AccessiblePlex.Helpers;
using AccessiblePlex.ViewModels;

namespace AccessiblePlex.Views;

public partial class SetupWizardWindow : Window
{
    private readonly SetupWizardViewModel _vm;

    public SetupWizardWindow(App app)
    {
        InitializeComponent();
        WindowThemeHelper.EnableDarkTitleBar(this);
        _vm = new SetupWizardViewModel(app);
        DataContext = _vm;
        _vm.SetupCompleted += () =>
        {
            DialogResult = true;
            Close();
        };
        Closed += (_, _) => _vm.CancelPending();
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
