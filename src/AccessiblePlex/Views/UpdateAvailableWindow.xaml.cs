using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using AccessiblePlex.Helpers;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Security;
using AccessiblePlex.Services.Updates;

namespace AccessiblePlex.Views;

public partial class UpdateAvailableWindow : Window
{
    private readonly App _app;
    private readonly UpdateInfo _update;
    private CancellationTokenSource? _cts;

    public UpdateAvailableWindow(App app, UpdateInfo update)
    {
        InitializeComponent();
        WindowThemeHelper.EnableDarkTitleBar(this);
        _app = app;
        _update = update;

        var current = AppUpdateService.GetCurrentVersion();
        HeadingText.Text = $"Update Available: v{update.Version}";
        SubHeadingText.Text = update.IsAppOnlyUpdate
            ? $"You have v{current}. This is a fast app-only update — your AI model, Piper neural voice, mpv, and encrypted settings stay intact."
            : $"You have v{current}. This downloads the full installer ({update.AssetFileName}).";

        ReleaseNotesBox.Text = string.IsNullOrWhiteSpace(update.ReleaseNotes)
            ? "No release notes provided."
            : update.ReleaseNotes;
        StatusText.Text = "Updates are verified with SHA-256 before installing.";

        Loaded += (_, _) =>
        {
            _app.EarconService.Play(EarconCue.SkipMarkerAvailable);
            _app.AnnouncementService.Announce($"Accessible Plex version {update.Version} is available. You are on version {current}.");
            InstallBtn.Focus();
        };
        Closed += (_, _) => _cts?.Cancel();
    }

    private async void OnInstallClick(object sender, RoutedEventArgs e)
    {
        InstallBtn.IsEnabled = false;
        DownloadProgressBar.Visibility = Visibility.Visible;
        DownloadProgressBar.Value = 0;
        _cts = new CancellationTokenSource();

        try
        {
            StatusText.Text = $"Downloading {_update.AssetFileName} and verifying SHA-256...";
            _app.AnnouncementService.Announce(StatusText.Text, EarconCue.OptionChanged);

            var progress = new Progress<double>(pct =>
            {
                DownloadProgressBar.Value = pct;
                StatusText.Text = $"Downloading update: {pct:0}%";
            });

            var verifiedPath = await _app.UpdateService.DownloadAndVerifyUpdateAsync(_update, progress, _cts.Token);
            StatusText.Text = "SHA-256 verified! Installing update and restarting...";
            _app.AnnouncementService.Announce(StatusText.Text, EarconCue.SignedIn);
            await Task.Delay(500);
            AppUpdateService.LaunchVerifiedInstallerAndExit(verifiedPath);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Update failed: {SecureCredentialStore.RedactSensitiveText(ex.Message)}";
            _app.AnnouncementService.Announce(StatusText.Text, EarconCue.Error);
            InstallBtn.IsEnabled = true;
        }
    }

    private void OnOpenGitHubClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_update.ReleasePageUrl) &&
            _update.ReleasePageUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo(_update.ReleasePageUrl) { UseShellExecute = true });
        }
    }

    private void OnSkipClick(object sender, RoutedEventArgs e)
    {
        _app.SettingsService.Current.SkippedUpdateVersion = _update.Version.ToString();
        _app.SettingsService.Save();
        _app.AnnouncementService.Announce($"Skipping version {_update.Version}.", EarconCue.ToggleOff);
        Close();
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
