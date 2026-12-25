using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AccessiblePlex.Models;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Playback;
using AccessiblePlex.Services.Security;

namespace AccessiblePlex.ViewModels;

public sealed partial class SetupWizardViewModel : ObservableObject
{
    private readonly App _app;
    private CancellationTokenSource? _authCts;

    public event Action? SetupCompleted;

    [ObservableProperty] private int _currentStep = 1;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Welcome to Accessible Plex. Let's sign in and configure your audio in under a minute.";
    [ObservableProperty] private string _pinCode = string.Empty;
    [ObservableProperty] private string _signedInUserText = string.Empty;
    [ObservableProperty] private bool _isSignedIn;
    [ObservableProperty] private string _discoveredSummary = string.Empty;

    [ObservableProperty] private bool _modeLeaveAsIs;
    [ObservableProperty] private bool _modeReleaseOnPause = true;
    [ObservableProperty] private bool _modeSeparateSoundCard;

    [ObservableProperty] private bool _enablePassthrough = true;
    [ObservableProperty] private bool _enableExclusive = true;
    [ObservableProperty] private bool _enableEarcons = true;
    [ObservableProperty] private bool _enableHdr = true;
    [ObservableProperty] private bool _enableDirectSpeech = true;

    [ObservableProperty] private MpvAudioDevice? _selectedMovieDevice;
    [ObservableProperty] private AudioDeviceOption? _selectedSpeechDevice;

    public ObservableCollection<MpvAudioDevice> MovieDevices { get; } = [];
    public ObservableCollection<AudioDeviceOption> SpeechDevices { get; } = [];

    public bool IsStep1 => CurrentStep == 1;
    public bool IsStep2 => CurrentStep == 2;
    public bool IsStep3 => CurrentStep == 3;
    public string StepHeading => CurrentStep switch
    {
        1 => "Step 1 of 3 — Sign In with Plex",
        2 => "Step 2 of 3 — Audio, Dolby Atmos & Screen-Reader Sound",
        3 => "Step 3 of 3 — Discover Your Owned & Invited Servers",
        _ => "Setup"
    };

    public SetupWizardViewModel(App app)
    {
        _app = app;
        var s = _app.SettingsService.Current;
        ModeLeaveAsIs = s.SoundMode == SoundRoutingMode.LeaveAsIs;
        ModeReleaseOnPause = s.SoundMode == SoundRoutingMode.ReleaseOnPause;
        ModeSeparateSoundCard = s.SoundMode == SoundRoutingMode.SeparateSoundCard;
        EnablePassthrough = s.EnableAudioPassthrough;
        EnableExclusive = s.EnableWasapiExclusive;
        EnableEarcons = s.EnableEarcons;
        EnableHdr = s.EnableHdrPassthrough;
        EnableDirectSpeech = s.EnableDirectSpeechOnSoundCard;

        var creds = _app.CredentialStore.Load();
        if (creds is not null && !string.IsNullOrWhiteSpace(creds.AuthToken))
        {
            IsSignedIn = true;
            SignedInUserText = $"Signed in as {creds.Username}";
        }
    }

    partial void OnCurrentStepChanged(int value)
    {
        OnPropertyChanged(nameof(IsStep1));
        OnPropertyChanged(nameof(IsStep2));
        OnPropertyChanged(nameof(IsStep3));
        OnPropertyChanged(nameof(StepHeading));
    }

    partial void OnModeLeaveAsIsChanged(bool value) { if (value) _app.EarconService.Play(EarconCue.OptionChanged); }
    partial void OnModeReleaseOnPauseChanged(bool value) { if (value) _app.EarconService.Play(EarconCue.OptionChanged); }
    partial void OnModeSeparateSoundCardChanged(bool value) { if (value) _app.EarconService.Play(EarconCue.OptionChanged); }
    partial void OnEnablePassthroughChanged(bool value) => _app.EarconService.Play(value ? EarconCue.ToggleOn : EarconCue.ToggleOff);
    partial void OnEnableExclusiveChanged(bool value) => _app.EarconService.Play(value ? EarconCue.ToggleOn : EarconCue.ToggleOff);
    partial void OnEnableEarconsChanged(bool value) => _app.EarconService.Play(value ? EarconCue.ToggleOn : EarconCue.ToggleOff);
    partial void OnEnableHdrChanged(bool value) => _app.EarconService.Play(value ? EarconCue.ToggleOn : EarconCue.ToggleOff);

    [RelayCommand]
    private async Task SignInWithPlexAsync()
    {
        _authCts?.Cancel();
        _authCts = new CancellationTokenSource();
        var ct = _authCts.Token;

        IsBusy = true;
        try
        {
            StatusText = "Requesting a secure Plex sign-in code...";
            _app.AnnouncementService.Announce(StatusText, EarconCue.OptionChanged);

            var pin = await _app.AuthService.StartPinLoginAsync(ct);
            PinCode = pin.Code;
            try { Clipboard.SetText(pin.Code); } catch { }

            Process.Start(new ProcessStartInfo(pin.AuthUrl) { UseShellExecute = true });
            StatusText = $"Browser opened. Code {pin.Code} copied to clipboard. Waiting for approval...";
            _app.AnnouncementService.Announce($"Opened Plex sign-in in your browser. Your code is {string.Join(" ", pin.Code.ToCharArray())}. Waiting for you to approve.");

            var token = await _app.AuthService.WaitForPinAuthAsync(pin.Id, TimeSpan.FromMinutes(5), ct);
            var user = await _app.AuthService.GetCurrentUserAsync(token, ct);

            _app.CredentialStore.Save(new StoredCredentials
            {
                AuthToken = token,
                Username = string.IsNullOrWhiteSpace(user.Title) ? user.Username : user.Title,
                Email = user.Email,
                UserId = user.Id,
                HomeUserUuid = user.Uuid
            });

            IsSignedIn = true;
            SignedInUserText = $"Signed in as {(string.IsNullOrWhiteSpace(user.Title) ? user.Username : user.Title)}";
            StatusText = $"{SignedInUserText}. Moving to audio setup.";
            _app.AnnouncementService.Announce(StatusText, EarconCue.SignedIn);

            await LoadDevicesAndAdvanceToStep2Async();
        }
        catch (OperationCanceledException)
        {
            StatusText = "Sign-in canceled.";
        }
        catch (Exception ex)
        {
            StatusText = $"Sign-in failed: {SecureCredentialStore.RedactSensitiveText(ex.Message)}";
            _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task GoToStep2Async()
    {
        _app.EarconService.Play(EarconCue.NavigateOpen);
        await LoadDevicesAndAdvanceToStep2Async();
    }

    private async Task LoadDevicesAndAdvanceToStep2Async()
    {
        CurrentStep = 2;
        StatusText = "Detecting your HDMI/Atmos and Windows sound cards...";
        _app.AnnouncementService.Announce(StatusText);

        SpeechDevices.Clear();
        foreach (var d in _app.AudioDeviceService.GetWindowsPlaybackDevices())
        {
            SpeechDevices.Add(d);
        }
        SelectedSpeechDevice = SpeechDevices.FirstOrDefault(d => d.Id == _app.SettingsService.Current.SpeechSoundCardId)
                               ?? SpeechDevices.FirstOrDefault();

        var mpvDevices = await _app.PlayerService.QueryAudioDevicesAsync();
        MovieDevices.Clear();
        foreach (var d in mpvDevices)
        {
            MovieDevices.Add(d);
        }
        SelectedMovieDevice = MovieDevices.FirstOrDefault(d => d.Name == _app.SettingsService.Current.MovieAudioDeviceId)
                              ?? MovieDevices.FirstOrDefault();

        StatusText = $"Found {MovieDevices.Count} movie outputs and {SpeechDevices.Count} sound cards. Choose your sound mode below.";
        _app.AnnouncementService.Announce(StatusText, EarconCue.Connected);
    }

    [RelayCommand]
    private void TestAudioAndSpeech()
    {
        SaveAudioSettings();
        var deviceId = ModeSeparateSoundCard ? SelectedSpeechDevice?.Id : string.Empty;
        _app.EarconService.Play(EarconCue.SignedIn, deviceId, _app.SettingsService.Current.EarconVolume);
        _app.AnnouncementService.Announce(
            "Audio test successful. Earcons and announcements are working on this sound device.",
            forceDirectSpeech: ModeSeparateSoundCard);
    }

    [RelayCommand]
    private async Task GoToStep3AndDiscoverAsync()
    {
        SaveAudioSettings();
        CurrentStep = 3;
        _app.EarconService.Play(EarconCue.NavigateOpen);

        var creds = _app.CredentialStore.Load();
        if (creds is null || string.IsNullOrWhiteSpace(creds.AuthToken))
        {
            DiscoveredSummary = "Not signed in yet. You can still finish and sign in from Settings later.";
            return;
        }

        IsBusy = true;
        try
        {
            StatusText = "Finding all servers you own and have been invited to...";
            _app.AnnouncementService.Announce(StatusText);
            var servers = await _app.ServerService.DiscoverServersAsync(
                creds.AuthToken,
                _app.SettingsService.Current.AllowInsecureLanHttpFallback);

            var reachable = servers.Where(s => s.IsReachable).ToList();
            var totalLibs = 0;
            foreach (var srv in reachable)
            {
                var libs = await _app.LibraryService.GetSectionsAsync(srv);
                totalLibs += libs.Count;
            }

            var pendingInvites = await _app.InviteService.GetReceivedPendingInvitesAsync(creds.AuthToken);
            var lines = new List<string>
            {
                $"Connected to {reachable.Count} of {servers.Count} servers ({totalLibs} libraries found):"
            };
            foreach (var s in servers)
            {
                var ownerInfo = !s.Owned && !string.IsNullOrWhiteSpace(s.SourceTitle) ? $" from {s.SourceTitle}" : string.Empty;
                lines.Add($"• {s.Name}{ownerInfo} ({s.OwnershipLabel}) — {(s.IsReachable ? $"{s.Libraries.Count} libraries" : s.StatusDescription)}");
            }
            if (pendingInvites.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add($"Pending server invites ({pendingInvites.Count}) — press Ctrl+I after finishing to accept:");
                foreach (var inv in pendingInvites)
                {
                    lines.Add($"• {inv.ServerName} from {inv.OwnerName}");
                }
            }

            DiscoveredSummary = string.Join("\n", lines);
            StatusText = pendingInvites.Count > 0
                ? $"Ready! Connected to {reachable.Count} servers. You also have {pendingInvites.Count} pending server invite(s) — press Ctrl+I to accept."
                : $"Ready! Connected to {reachable.Count} servers with {totalLibs} libraries.";
            _app.AnnouncementService.Announce(StatusText,
                pendingInvites.Count > 0 ? EarconCue.SkipMarkerAvailable : EarconCue.Connected);
        }
        catch (Exception ex)
        {
            DiscoveredSummary = $"Could not discover servers: {SecureCredentialStore.RedactSensitiveText(ex.Message)}";
            _app.AnnouncementService.Announce(DiscoveredSummary, EarconCue.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void BackStep()
    {
        if (CurrentStep > 1)
        {
            CurrentStep--;
            _app.EarconService.Play(EarconCue.NavigateBack);
            _app.AnnouncementService.Announce(StepHeading);
        }
    }

    [RelayCommand]
    private void FinishSetup()
    {
        SaveAudioSettings();
        _app.SettingsService.Current.HasCompletedSetup = true;
        _app.SettingsService.Save();
        _app.EarconService.Play(EarconCue.SignedIn);
        SetupCompleted?.Invoke();
    }

    public void CancelPending()
    {
        _authCts?.Cancel();
        _authCts?.Dispose();
        _authCts = null;
    }

    private void SaveAudioSettings()
    {
        var s = _app.SettingsService.Current;
        s.SoundMode = ModeSeparateSoundCard ? SoundRoutingMode.SeparateSoundCard
                    : ModeLeaveAsIs ? SoundRoutingMode.LeaveAsIs
                    : SoundRoutingMode.ReleaseOnPause;
        s.EnableAudioPassthrough = EnablePassthrough;
        s.EnableWasapiExclusive = EnableExclusive;
        s.EnableEarcons = EnableEarcons;
        s.EnableHdrPassthrough = EnableHdr;
        s.EnableDirectSpeechOnSoundCard = EnableDirectSpeech;
        if (SelectedMovieDevice is not null)
        {
            s.MovieAudioDeviceId = SelectedMovieDevice.Name;
            s.MovieAudioDeviceName = SelectedMovieDevice.Description;
        }
        if (SelectedSpeechDevice is not null)
        {
            s.SpeechSoundCardId = SelectedSpeechDevice.Id;
            s.SpeechSoundCardName = SelectedSpeechDevice.Name;
        }
        _app.SettingsService.Save();
    }
}
