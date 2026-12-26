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

    private void OnInvitesTabsPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && Keyboard.FocusedElement is System.Windows.Controls.TabItem)
        {
            if (InvitesTabs.Template.FindName("PART_SelectedContentHost", InvitesTabs) is UIElement contentHost)
            {
                if (contentHost.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)))
                {
                    e.Handled = true;
                }
            }
        }
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Key == Key.Escape)
        {
            Close();
        }
    }
}
