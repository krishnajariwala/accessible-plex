using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AccessiblePlex.Helpers;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.ViewModels;

namespace AccessiblePlex.Views;

public partial class MainWindow : Window
{
    private readonly App _app;
    private readonly MainViewModel _vm;

    public MainWindow(App app)
    {
        InitializeComponent();
        WindowThemeHelper.EnableDarkTitleBar(this);
        _app = app;
        _vm = new MainViewModel(app);
        DataContext = _vm;

        _app.AnnouncementService.AttachLiveRegion(StatusLiveRegion);

        _vm.FocusContentPaneRequested += FocusActiveContentPane;
        _vm.FocusSearchBoxRequested += () =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
            });
        };
        _vm.FocusDetailPlayRequested += () => Dispatcher.BeginInvoke(() => DetailPlayButton.Focus());
        _vm.FocusNowPlayingPaneRequested += () => Dispatcher.BeginInvoke(() => NowPlayingPauseBtn.Focus());

        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var creds = _app.CredentialStore.Load();
        if (creds is null || string.IsNullOrWhiteSpace(creds.AuthToken) || !_app.SettingsService.Current.HasCompletedSetup)
        {
            OpenSetupWizard();
        }
        else
        {
            await _vm.InitializeAsync();
            NavTree.Focus();
        }

        if (_app.SettingsService.Current.AutoCheckForUpdates)
        {
            _ = CheckForUpdatesInBackgroundAsync();
        }
    }

    private async Task CheckForUpdatesInBackgroundAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(4));
            var update = await _app.UpdateService.CheckForUpdateAsync();
            if (update is null) return;
            if (string.Equals(_app.SettingsService.Current.SkippedUpdateVersion, update.Version.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            await Dispatcher.InvokeAsync(() =>
            {
                if (!IsVisible) return;
                var win = new UpdateAvailableWindow(_app, update) { Owner = this };
                win.ShowDialog();
            });
        }
        catch
        {
            // Silent background check failure.
        }
    }

    private async void OpenSetupWizard()
    {
        var wizard = new SetupWizardWindow(_app) { Owner = this };
        wizard.ShowDialog();
        await _vm.InitializeAsync();
        NavTree.Focus();
    }

    private void FocusActiveContentPane()
    {
        if (_vm.IsShowingSettings)
        {
            InlineSettingsView.FocusInitialTab();
        }
        else if (_vm.IsShowingDetail)
        {
            DetailPlayButton.Focus();
        }
        else
        {
            ContentList.Focus();
        }
    }

    private void OpenInlineSettings()
    {
        if (_vm.IsShowingSettings)
        {
            InlineSettingsView.FocusInitialTab();
            _app.AnnouncementService.Announce("Settings");
            return;
        }

        var settingsVm = new SettingsViewModel(_app);
        settingsVm.CloseRequested += () => _vm.CloseInlineSettings();
        settingsVm.RefreshServersRequested += async () =>
        {
            _vm.CloseInlineSettings(focusContent: false);
            var creds = _app.CredentialStore.Load();
            if (creds is not null && !string.IsNullOrWhiteSpace(creds.AuthToken))
            {
                await _vm.DiscoverServersAndLoadHomeAsync(creds.AuthToken);
            }
        };
        settingsVm.SignOutRequested += () =>
        {
            _vm.CloseInlineSettings(focusContent: false);
            OpenSetupWizard();
        };
        settingsVm.RunSetupWizardRequested += () =>
        {
            _vm.CloseInlineSettings(focusContent: false);
            OpenSetupWizard();
        };
        settingsVm.UpdateFoundRequested += update =>
        {
            var dlg = new UpdateAvailableWindow(_app, update) { Owner = this };
            dlg.ShowDialog();
        };

        InlineSettingsView.Bind(settingsVm);
        _vm.OpenInlineSettings();
        _app.AnnouncementService.Announce("Settings. Audio and Atmos tab selected.", EarconCue.NavigateOpen);
        _ = Dispatcher.BeginInvoke(() => InlineSettingsView.FocusInitialTab());
        _ = settingsVm.LoadMpvDevicesAsync();
    }

    private static bool IsInsideOpenComboBox(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is ComboBox cb && cb.IsDropDownOpen)
            {
                return true;
            }
            if (element is Visual || element is System.Windows.Media.Media3D.Visual3D)
            {
                element = VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element);
            }
            else
            {
                element = LogicalTreeHelper.GetParent(element);
            }
        }
        return false;
    }

    private async void OpenInvitesWindow()
    {
        var win = new InvitesWindow(_app, _vm.ConnectedServers) { Owner = this };
        win.ShowDialog();
        var creds = _app.CredentialStore.Load();
        if (creds is null || string.IsNullOrWhiteSpace(creds.AuthToken)) return;

        if (win.ServersChanged)
        {
            await _vm.DiscoverServersAndLoadHomeAsync(creds.AuthToken);
        }
        else
        {
            await _vm.CheckPendingInvitesAsync(creds.AuthToken);
        }
    }

    private void OnOpenInvitesClick(object sender, RoutedEventArgs e) => OpenInvitesWindow();

    private async void OnLoadExternalAdClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select External Audio Description File",
            Filter = "Audio Description Files (*.mp3;*.m4a;*.wav;*.vtt;*.srt)|*.mp3;*.m4a;*.wav;*.vtt;*.srt|All Files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            await _vm.LoadExternalAdFileAsync(dlg.FileName);
        }
    }

    private async Task SwitchHomeUserAsync()
    {
        var creds = _app.CredentialStore.Load();
        if (creds is null || string.IsNullOrWhiteSpace(creds.AuthToken)) return;

        var users = await _app.AuthService.GetHomeUsersAsync(creds.AuthToken);
        if (users.Count == 0)
        {
            _app.AnnouncementService.Announce("No Plex Home users found on this account.");
            return;
        }

        var dlg = new ListPickerDialog(
            "Switch Plex Home User",
            "Choose a Plex Home profile:",
            users.Select(u => $"{u.DisplayName}{(u.IsProtected ? " (PIN required)" : "")}"),
            showPinBox: users.Any(u => u.IsProtected))
        {
            Owner = this
        };

        if (dlg.ShowDialog() == true && dlg.SelectedIndex >= 0)
        {
            var chosen = users[dlg.SelectedIndex];
            try
            {
                var newToken = await _app.AuthService.SwitchHomeUserAsync(creds.AuthToken, chosen.Uuid, dlg.EnteredPin);
                if (!string.IsNullOrWhiteSpace(newToken))
                {
                    creds.AuthToken = newToken;
                    creds.Username = chosen.DisplayName;
                    creds.HomeUserUuid = chosen.Uuid;
                    _app.CredentialStore.Save(creds);
                    _app.AnnouncementService.Announce($"Switched to {chosen.DisplayName}.", EarconCue.SignedIn);
                    await _vm.DiscoverServersAndLoadHomeAsync(newToken);
                }
            }
            catch
            {
                _app.AnnouncementService.Announce("Could not switch Plex Home user. Check PIN and try again.", EarconCue.Error);
            }
        }
    }

    private async Task ActivateSelectedNavNodeAsync()
    {
        if (NavTree.SelectedItem is not NavNode node) return;
        if (node.Kind == NavNodeKind.Invites)
        {
            OpenInvitesWindow();
            return;
        }
        if (node.Kind == NavNodeKind.Settings)
        {
            OpenInlineSettings();
            return;
        }
        if (node.Kind == NavNodeKind.SwitchUser)
        {
            await SwitchHomeUserAsync();
            return;
        }
        await _vm.ActivateNavNodeAsync(node);
    }

    private async void OnNavTreeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await ActivateSelectedNavNodeAsync();
            e.Handled = true;
        }
    }

    private async void OnNavTreeDoubleClick(object sender, MouseButtonEventArgs e)
        => await ActivateSelectedNavNodeAsync();

    private async void OnContentListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await _vm.OpenSelectedContentItemAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Back)
        {
            _vm.GoBack();
            e.Handled = true;
        }
    }

    private async void OnContentListDoubleClick(object sender, MouseButtonEventArgs e)
        => await _vm.OpenSelectedContentItemAsync();

    private async void OnDetailChildrenKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await _vm.OpenSelectedDetailChildAsync();
            e.Handled = true;
        }
    }

    private async void OnDetailChildrenDoubleClick(object sender, MouseButtonEventArgs e)
        => await _vm.OpenSelectedDetailChildAsync();

    private async void OnDownloadsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await _vm.PlaySelectedDownloadAsync();
            e.Handled = true;
        }
    }

    private async void OnDownloadsDoubleClick(object sender, MouseButtonEventArgs e)
        => await _vm.PlaySelectedDownloadAsync();

    private async void OnSearchBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await _vm.ExecuteSearchAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _vm.IsSearchBarVisible = false;
            ContentList.Focus();
            e.Handled = true;
        }
    }

    private async void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var typingInBox = Keyboard.FocusedElement is System.Windows.Controls.TextBox or System.Windows.Controls.PasswordBox;

        // Global pane shortcuts
        if (mods == ModifierKeys.Alt && key == Key.D1)
        {
            NavTree.Focus();
            _app.EarconService.Play(EarconCue.PaneSwitch);
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Alt && key == Key.D2)
        {
            FocusActiveContentPane();
            _app.EarconService.Play(EarconCue.PaneSwitch);
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Alt && key == Key.D3 && _vm.IsMediaPlaying)
        {
            NowPlayingPauseBtn.Focus();
            _app.EarconService.Play(EarconCue.PaneSwitch);
            e.Handled = true;
            return;
        }
        if (key == Key.F6)
        {
            if (NavTree.IsKeyboardFocusWithin)
            {
                FocusActiveContentPane();
            }
            else if (_vm.IsMediaPlaying && !NowPlayingBar.IsKeyboardFocusWithin && mods == ModifierKeys.None)
            {
                NowPlayingPauseBtn.Focus();
            }
            else
            {
                NavTree.Focus();
            }
            _app.EarconService.Play(EarconCue.PaneSwitch);
            e.Handled = true;
            return;
        }

        // Ctrl shortcuts
        if (mods == ModifierKeys.Control && key == Key.F)
        {
            _vm.IsSearchBarVisible = true;
            _ = Dispatcher.BeginInvoke(() => { SearchBox.Focus(); SearchBox.SelectAll(); });
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Control && key == Key.I)
        {
            OpenInvitesWindow();
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.None && key == Key.F5)
        {
            var creds = _app.CredentialStore.Load();
            if (creds is not null && !string.IsNullOrWhiteSpace(creds.AuthToken))
            {
                await _vm.DiscoverServersAndLoadHomeAsync(creds.AuthToken);
            }
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Control && key == Key.OemComma)
        {
            OpenInlineSettings();
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Control && key == Key.U)
        {
            await SwitchHomeUserAsync();
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Control && key == Key.M)
        {
            await _vm.ToggleWatchedAsync();
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Control && key == Key.D && _vm.IsShowingDetail)
        {
            _ = _vm.DownloadDetailItemAsync();
            e.Handled = true;
            return;
        }

        // Alt shortcuts inside Detail / Browse
        if (mods == ModifierKeys.Alt && key == Key.P && _vm.IsShowingDetail)
        {
            await _vm.PlayDetailItemAsync();
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Alt && key == Key.A && _vm.IsShowingDetail)
        {
            AudioTrackCombo.Focus();
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Alt && key == Key.S && _vm.IsShowingDetail)
        {
            SubtitleTrackCombo.Focus();
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Alt && key == Key.V && !_vm.IsShowingSettings)
        {
            _vm.ToggleViewMode();
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Alt && key == Key.Left)
        {
            _vm.GoBack();
            e.Handled = true;
            return;
        }

        // Escape: close open ComboBox dropdown first, stop playback if inside NowPlayingBar, else go back
        if (key == Key.Escape && !typingInBox)
        {
            if (IsInsideOpenComboBox(Keyboard.FocusedElement as DependencyObject))
            {
                return;
            }
            if (NowPlayingBar.IsKeyboardFocusWithin && _vm.IsMediaPlaying)
            {
                await _vm.StopPlaybackAsync();
                e.Handled = true;
                return;
            }
            if (_vm.HasHistory)
            {
                _vm.GoBack();
                e.Handled = true;
                return;
            }
        }

        // Active Playback Hotkeys (when not typing in search/password box)
        if (_vm.IsMediaPlaying && !typingInBox)
        {
            var allowSingleKeyPlayback = !_vm.IsShowingSettings;
            if (allowSingleKeyPlayback && mods == ModifierKeys.None && key == Key.Space && NowPlayingBar.IsKeyboardFocusWithin)
            {
                await _vm.TogglePauseAsync();
                e.Handled = true;
            }
            else if (allowSingleKeyPlayback && mods == ModifierKeys.None && key == Key.T)
            {
                _vm.AnnouncePlaybackStatus();
                e.Handled = true;
            }
            else if (allowSingleKeyPlayback && mods == ModifierKeys.None && key == Key.E)
            {
                await _vm.ToggleExclusiveAsync();
                e.Handled = true;
            }
            else if (allowSingleKeyPlayback && mods == ModifierKeys.None && key == Key.F)
            {
                await _vm.ToggleFullscreenAsync();
                e.Handled = true;
            }
            else if (allowSingleKeyPlayback && mods == ModifierKeys.None && key == Key.A)
            {
                await _vm.CycleAudioTrackDuringPlaybackAsync();
                e.Handled = true;
            }
            else if (allowSingleKeyPlayback && mods == ModifierKeys.None && key == Key.S)
            {
                await _vm.CycleSubtitleTrackDuringPlaybackAsync();
                e.Handled = true;
            }
            else if (allowSingleKeyPlayback && mods == ModifierKeys.Shift && key == Key.I)
            {
                await _vm.SkipActiveMarkerAsync();
                e.Handled = true;
            }
            else if (mods == ModifierKeys.Control && key == Key.Left)
            {
                await _vm.SeekBackLongAsync();
                e.Handled = true;
            }
            else if (mods == ModifierKeys.Control && key == Key.Right)
            {
                await _vm.SeekForwardLongAsync();
                e.Handled = true;
            }
            else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.D)
            {
                await _vm.DescribeSceneNowAsync();
                e.Handled = true;
            }
            else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.A)
            {
                await _vm.ToggleContinuousAiAdAsync();
                e.Handled = true;
            }
            else if (mods == ModifierKeys.Control && key == Key.Up)
            {
                await _vm.VolumeUpAsync();
                e.Handled = true;
            }
            else if (mods == ModifierKeys.Control && key == Key.Down)
            {
                await _vm.VolumeDownAsync();
                e.Handled = true;
            }
            else if (allowSingleKeyPlayback && mods == ModifierKeys.None && key == Key.M)
            {
                await _vm.ToggleMuteAsync();
                e.Handled = true;
            }
            else if (allowSingleKeyPlayback && mods == ModifierKeys.None && key == Key.N)
            {
                await _vm.PlayNextInQueueAsync();
                e.Handled = true;
            }
        }
    }
}
