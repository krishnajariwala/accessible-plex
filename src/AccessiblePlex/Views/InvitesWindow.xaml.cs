using System.Windows;
using System.Windows.Input;
using AccessiblePlex.Helpers;
using AccessiblePlex.Models;
using AccessiblePlex.ViewModels;

namespace AccessiblePlex.Views;

public partial class InvitesWindow : Window
{
    private readonly InvitesViewModel _vm;

    public bool ServersChanged => _vm.ServersChanged;

    public InvitesWindow(App app, IReadOnlyList<PlexServer> knownServers)
    {
        InitializeComponent();
        WindowThemeHelper.EnableDarkTitleBar(this);
        _vm = new InvitesViewModel(app, knownServers);
        DataContext = _vm;
        _vm.CloseRequested += () => Close();
        Loaded += async (_, _) =>
        {
            await _vm.RefreshAsync();
            ReceivedInvitesList.Focus();
        };
    }

    private async void OnReceivedListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _vm.HasReceivedInvites)
        {
            await _vm.AcceptSelectedInviteAsync();
            e.Handled = true;
        }
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
