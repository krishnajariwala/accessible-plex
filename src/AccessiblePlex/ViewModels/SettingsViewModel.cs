using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AccessiblePlex.Models;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Playback;

namespace AccessiblePlex.ViewModels;

public sealed record UiScaleOption(int Percent, string Label)
{
    public override string ToString() => Label;
}

public sealed record AiProviderOption(AiDescriptionProvider Provider, string Label)
{
    public override string ToString() => Label;
}

public sealed record VoiceEngineOption(AdVoiceEngine Engine, string Label)
{
    public override string ToString() => Label;
}

public sealed record LocalModelOption(string Preset, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly App _app;
    private readonly bool _initializing;

    public event Action? CloseRequested;
    public event Action? SignOutRequested;
    public event Action? RefreshServersRequested;
    public event Action? RunSetupWizardRequested;
    public event Action<Services.Updates.UpdateInfo>? UpdateFoundRequested;

    [ObservableProperty] private string _appVersionText = $"Accessible Plex v{Services.Updates.AppUpdateService.GetCurrentVersion()}";
    [ObservableProperty] private bool _autoCheckForUpdates = true;
    [ObservableProperty] private string _updateRepository = "krishnajariwala/accessible-plex";
    [ObservableProperty] private string _updateCheckStatus = string.Empty;

    [ObservableProperty] private string _accountSummary = "Not signed in";
    [ObservableProperty] private bool _allowInsecureLanHttpFallback;

    [ObservableProperty] private bool _modeLeaveAsIs;
    [ObservableProperty] private bool _modeReleaseOnPause;
    [ObservableProperty] private bool _modeSeparateSoundCard;

    [ObservableProperty] private MpvAudioDevice? _selectedMovieDevice;
    [ObservableProperty] private AudioDeviceOption? _selectedSpeechDevice;
    [ObservableProperty] private bool _enableDirectSpeechOnSoundCard;
    [ObservableProperty] private int _speechRate;
    [ObservableProperty] private int _speechVolume;
    [ObservableProperty] private bool _enableEarcons;
    [ObservableProperty] private double _earconVolume;

    [ObservableProperty] private bool _enableAudioPassthrough;
    [ObservableProperty] private bool _enableWasapiExclusive;
    [ObservableProperty] private bool _enableHdrPassthrough;
    [ObservableProperty] private bool _enableHardwareDecoding;
    [ObservableProperty] private bool _autoSkipIntro;
    [ObservableProperty] private bool _autoPlayNextEpisode;

    [ObservableProperty] private bool _viewPosterGrid;
    [ObservableProperty] private bool _viewCompactList;
    [ObservableProperty] private UiScaleOption? _selectedUiScale;
    [ObservableProperty] private string _downloadsFolder = string.Empty;
    [ObservableProperty] private string _mpvPath = string.Empty;
    [ObservableProperty] private string _mpvDetectedStatus = string.Empty;

    // Audio Description & AI Settings
    [ObservableProperty] private bool _preferAdByDefault;
    [ObservableProperty] private bool _announceAdWhileBrowsing = true;
    [ObservableProperty] private bool _adModePreserveAtmos = true;
    [ObservableProperty] private bool _adModeMixInMovie;
    [ObservableProperty] private VoiceEngineOption? _selectedVoiceEngine;
    [ObservableProperty] private double _adSpeechVolume = 0.95;
    [ObservableProperty] private double _adSpeechSpeed = 1.0;
    [ObservableProperty] private int _duckMovieVolumePercent = 42;
    [ObservableProperty] private bool _enableContinuousAiAd;
    [ObservableProperty] private int _aiAdIntervalSeconds = 7;
    [ObservableProperty] private bool _autoPauseOnDescribeScene;
    [ObservableProperty] private AiProviderOption? _selectedAiProvider;
    [ObservableProperty] private LocalModelOption? _selectedLocalModel;
    [ObservableProperty] private string _localAiStatus = string.Empty;
    [ObservableProperty] private string _piperVoiceStatus = string.Empty;
    [ObservableProperty] private string _externalAdFolder = string.Empty;
    [ObservableProperty] private string _geminiKeyStatus = "Not set";
    [ObservableProperty] private string _claudeKeyStatus = "Not set";
    [ObservableProperty] private string _openAiKeyStatus = "Not set";
    [ObservableProperty] private string _pendingGeminiKey = string.Empty;
    [ObservableProperty] private string _pendingClaudeKey = string.Empty;
    [ObservableProperty] private string _pendingOpenAiKey = string.Empty;
    [ObservableProperty] private bool _isDownloadingQwen;
    [ObservableProperty] private double _qwenDownloadProgress;
    [ObservableProperty] private string _qwenDownloadStatus = string.Empty;

    public IReadOnlyList<VoiceEngineOption> VoiceEngineOptions { get; } =
    [
        new(AdVoiceEngine.PiperNeural, "Piper Neural Offline Voice (Natural — Bundled)"),
        new(AdVoiceEngine.WindowsSapi, "Windows Built-in Speech (SAPI)")
    ];

    public IReadOnlyList<AiProviderOption> AiProviderOptions { get; } =
    [
        new(AiDescriptionProvider.BuiltInLocal, "Built-in Local AI (Offline & Free — Bundled)"),
        new(AiDescriptionProvider.GoogleGemini, "Google Gemini (API Key)"),
        new(AiDescriptionProvider.AnthropicClaude, "Anthropic Claude (API Key)"),
        new(AiDescriptionProvider.OpenAiGpt, "OpenAI GPT (API Key)")
    ];

    public IReadOnlyList<LocalModelOption> LocalModelOptions { get; } =
    [
        new("SmolVLM2-500M", "SmolVLM2-500M Video (Bundled — fast on any PC)"),
        new("Qwen2.5-VL-3B", "Qwen2.5-VL-3B Instruct (Best detail — RTX GPU recommended)")
    ];

    public IReadOnlyList<UiScaleOption> UiScaleOptions { get; } =
    [
        new(100, "100% — Desktop Monitor"),
        new(125, "125% — TV / Couch Viewing"),
        new(150, "150% — Large Print / Far Couch")
    ];

    public ObservableCollection<MpvAudioDevice> MovieDevices { get; } = [];
    public ObservableCollection<AudioDeviceOption> SpeechDevices { get; } = [];

    public SettingsViewModel(App app)
    {
        _app = app;
        _initializing = true;

        var creds = _app.CredentialStore.Load();
        AccountSummary = creds is not null && !string.IsNullOrWhiteSpace(creds.AuthToken)
            ? $"Signed in as {creds.Username} ({creds.Email})"
            : "Not signed in";

        var s = _app.SettingsService.Current;
        AutoCheckForUpdates = s.AutoCheckForUpdates;
        UpdateRepository = s.UpdateRepository;
        AllowInsecureLanHttpFallback = s.AllowInsecureLanHttpFallback;
        ModeLeaveAsIs = s.SoundMode == SoundRoutingMode.LeaveAsIs;
        ModeReleaseOnPause = s.SoundMode == SoundRoutingMode.ReleaseOnPause;
        ModeSeparateSoundCard = s.SoundMode == SoundRoutingMode.SeparateSoundCard;
        EnableDirectSpeechOnSoundCard = s.EnableDirectSpeechOnSoundCard;
        SpeechRate = s.SpeechRate;
        SpeechVolume = s.SpeechVolume;
        EnableEarcons = s.EnableEarcons;
        EarconVolume = s.EarconVolume;
        EnableAudioPassthrough = s.EnableAudioPassthrough;
        EnableWasapiExclusive = s.EnableWasapiExclusive;
        EnableHdrPassthrough = s.EnableHdrPassthrough;
        EnableHardwareDecoding = s.EnableHardwareDecoding;
        AutoSkipIntro = s.AutoSkipIntro;
        AutoPlayNextEpisode = s.AutoPlayNextEpisode;
        ViewPosterGrid = s.ViewMode == LibraryViewMode.PosterGrid;
        ViewCompactList = s.ViewMode == LibraryViewMode.CompactList;
        SelectedUiScale = UiScaleOptions.FirstOrDefault(o => o.Percent == s.UiScalePercent) ?? UiScaleOptions[0];
        DownloadsFolder = s.DownloadsFolder;
        MpvPath = s.MpvPath;

        PreferAdByDefault = s.PreferAudioDescriptionByDefault;
        AnnounceAdWhileBrowsing = s.AnnounceAudioDescriptionWhileBrowsing;
        AdModePreserveAtmos = s.AdOutputMode == AudioDescriptionOutputMode.PreserveAtmosSeparateDevice;
        AdModeMixInMovie = s.AdOutputMode == AudioDescriptionOutputMode.MixIntoMovieAudio;
        SelectedVoiceEngine = VoiceEngineOptions.FirstOrDefault(v => v.Engine == s.AdVoiceEngine) ?? VoiceEngineOptions[0];
        AdSpeechVolume = s.AdSpeechVolume;
        AdSpeechSpeed = s.AdSpeechSpeed;
        DuckMovieVolumePercent = s.DuckMovieVolumePercent;
        EnableContinuousAiAd = s.EnableContinuousAiAd;
        AiAdIntervalSeconds = s.AiAdIntervalSeconds;
        AutoPauseOnDescribeScene = s.AutoPauseOnDescribeScene;
        SelectedAiProvider = AiProviderOptions.FirstOrDefault(p => p.Provider == s.AiProvider) ?? AiProviderOptions[0];
        SelectedLocalModel = LocalModelOptions.FirstOrDefault(m => m.Preset == s.LocalAiModelPreset) ?? LocalModelOptions[0];
        ExternalAdFolder = s.ExternalAdFolder;

        var (piperExe, piperModel) = Services.Audio.PiperTtsService.FindPiperAssets();
        PiperVoiceStatus = piperExe is not null && piperModel is not null
            ? "Bundled neural voice ready (en_US-lessac-medium)"
            : "Piper voice files not found — falls back to Windows SAPI";

        var llamaExe = Services.Ai.LocalAiServerService.FindLlamaServerExe();
        var (mPath, mmPath) = Services.Ai.LocalAiServerService.FindModelFiles(s.LocalAiModelPreset);
        LocalAiStatus = llamaExe is not null && mPath is not null && mmPath is not null
            ? $"Ready: {System.IO.Path.GetFileName(mPath)}"
            : "Local AI files not found in tools\\ai\\";

        GeminiKeyStatus = !string.IsNullOrWhiteSpace(creds?.GeminiApiKey) ? "Saved (DPAPI encrypted)" : "Not set";
        ClaudeKeyStatus = !string.IsNullOrWhiteSpace(creds?.ClaudeApiKey) ? "Saved (DPAPI encrypted)" : "Not set";
        OpenAiKeyStatus = !string.IsNullOrWhiteSpace(creds?.OpenAiApiKey) ? "Saved (DPAPI encrypted)" : "Not set";
        QwenDownloadStatus = _app.LocalAiServerService.IsQwenInstalled ? "Qwen2.5-VL-3B already installed" : "Not downloaded yet (~2.5 GB)";

        var detected = MpvLocator.FindMpvPath(s.MpvPath);
        MpvDetectedStatus = detected is not null ? $"Detected: {detected}" : "Not found — install shinchiro.mpv or specify path";

        foreach (var d in _app.AudioDeviceService.GetWindowsPlaybackDevices())
        {
            SpeechDevices.Add(d);
        }
        SelectedSpeechDevice = SpeechDevices.FirstOrDefault(d => d.Id == s.SpeechSoundCardId) ?? SpeechDevices.FirstOrDefault();

        MovieDevices.Add(new MpvAudioDevice(s.MovieAudioDeviceId, s.MovieAudioDeviceName));
        SelectedMovieDevice = MovieDevices.FirstOrDefault();

        _initializing = false;
    }

    public async Task LoadMpvDevicesAsync()
    {
        var currentId = _app.SettingsService.Current.MovieAudioDeviceId;
        var devices = await _app.PlayerService.QueryAudioDevicesAsync();
        MovieDevices.Clear();
        foreach (var d in devices)
        {
            MovieDevices.Add(d);
        }
        SelectedMovieDevice = MovieDevices.FirstOrDefault(d => d.Name == currentId) ?? MovieDevices.FirstOrDefault();
    }

    private void ToggleCue(bool value) { if (!_initializing) _app.EarconService.Play(value ? EarconCue.ToggleOn : EarconCue.ToggleOff); }
    private void RadioCue(bool value) { if (!_initializing && value) _app.EarconService.Play(EarconCue.OptionChanged); }

    partial void OnAllowInsecureLanHttpFallbackChanged(bool value) => ToggleCue(value);
    partial void OnAutoCheckForUpdatesChanged(bool value) => ToggleCue(value);

    [RelayCommand]
    private async Task CheckForUpdatesNowAsync()
    {
        _app.SettingsService.Current.UpdateRepository = UpdateRepository.Trim();
        _app.SettingsService.Save();
        UpdateCheckStatus = "Checking GitHub Releases for updates...";
        _app.AnnouncementService.Announce(UpdateCheckStatus, EarconCue.OptionChanged);
        try
        {
            var update = await _app.UpdateService.CheckForUpdateAsync();
            if (update is null)
            {
                UpdateCheckStatus = $"You're up to date (v{Services.Updates.AppUpdateService.GetCurrentVersion()}).";
                _app.AnnouncementService.Announce(UpdateCheckStatus, EarconCue.Connected);
            }
            else
            {
                UpdateCheckStatus = $"Update available: v{update.Version}!";
                UpdateFoundRequested?.Invoke(update);
            }
        }
        catch (Exception ex)
        {
            UpdateCheckStatus = $"Update check failed: {Services.Security.SecureCredentialStore.RedactSensitiveText(ex.Message)}";
            _app.AnnouncementService.Announce(UpdateCheckStatus, EarconCue.Error);
        }
    }
    partial void OnModeLeaveAsIsChanged(bool value) => RadioCue(value);
    partial void OnModeReleaseOnPauseChanged(bool value) => RadioCue(value);
    partial void OnModeSeparateSoundCardChanged(bool value) => RadioCue(value);
    partial void OnEnableDirectSpeechOnSoundCardChanged(bool value) => ToggleCue(value);
    partial void OnEnableEarconsChanged(bool value) => ToggleCue(value);
    partial void OnEnableAudioPassthroughChanged(bool value) => ToggleCue(value);
    partial void OnEnableWasapiExclusiveChanged(bool value) => ToggleCue(value);
    partial void OnEnableHdrPassthroughChanged(bool value) => ToggleCue(value);
    partial void OnEnableHardwareDecodingChanged(bool value) => ToggleCue(value);
    partial void OnAutoSkipIntroChanged(bool value) => ToggleCue(value);
    partial void OnAutoPlayNextEpisodeChanged(bool value) => ToggleCue(value);
    partial void OnViewPosterGridChanged(bool value) => RadioCue(value);
    partial void OnViewCompactListChanged(bool value) => RadioCue(value);
    partial void OnSelectedUiScaleChanged(UiScaleOption? value) { if (!_initializing && value is not null) _app.EarconService.Play(EarconCue.OptionChanged); }
    partial void OnPreferAdByDefaultChanged(bool value) => ToggleCue(value);
    partial void OnAnnounceAdWhileBrowsingChanged(bool value) => ToggleCue(value);
    partial void OnAdModePreserveAtmosChanged(bool value) => RadioCue(value);
    partial void OnAdModeMixInMovieChanged(bool value) => RadioCue(value);
    partial void OnEnableContinuousAiAdChanged(bool value) => ToggleCue(value);
    partial void OnAutoPauseOnDescribeSceneChanged(bool value) => ToggleCue(value);

    [RelayCommand]
    private async Task TestNeuralAdVoiceAsync()
    {
        var prevEngine = _app.SettingsService.Current.AdVoiceEngine;
        _app.SettingsService.Current.AdVoiceEngine = SelectedVoiceEngine?.Engine ?? AdVoiceEngine.PiperNeural;
        var dev = AdModePreserveAtmos ? SelectedSpeechDevice?.Id : string.Empty;
        await _app.PiperTtsService.SpeakAsync(
            "A dim hallway opens into a sunlit courtyard. Audio Description voice is ready.",
            dev,
            AdSpeechVolume,
            AdSpeechSpeed);
        _app.SettingsService.Current.AdVoiceEngine = prevEngine;
    }

    [RelayCommand]
    private async Task DownloadQwenModelAsync()
    {
        if (IsDownloadingQwen) return;
        IsDownloadingQwen = true;
        QwenDownloadProgress = 0;
        QwenDownloadStatus = "Downloading Qwen2.5-VL-3B (~2.5 GB)...";
        try
        {
            var progress = new Progress<double>(pct =>
            {
                QwenDownloadProgress = pct;
                QwenDownloadStatus = $"Downloading Qwen2.5-VL-3B: {pct:0}%";
            });
            await _app.LocalAiServerService.DownloadQwenUpgradeAsync(progress);
            QwenDownloadStatus = "Qwen2.5-VL-3B downloaded and ready!";
            SelectedLocalModel = LocalModelOptions.FirstOrDefault(m => m.Preset == "Qwen2.5-VL-3B");
            _app.AnnouncementService.Announce(QwenDownloadStatus, EarconCue.SignedIn);
        }
        catch (Exception ex)
        {
            QwenDownloadStatus = $"Download failed: {Services.Security.SecureCredentialStore.RedactSensitiveText(ex.Message)}";
            _app.AnnouncementService.Announce(QwenDownloadStatus, EarconCue.Error);
        }
        finally
        {
            IsDownloadingQwen = false;
        }
    }

    [RelayCommand]
    private void ClearApiKeys()
    {
        var creds = _app.CredentialStore.Load();
        if (creds is not null)
        {
            creds.GeminiApiKey = string.Empty;
            creds.ClaudeApiKey = string.Empty;
            creds.OpenAiApiKey = string.Empty;
            _app.CredentialStore.Save(creds);
        }
        PendingGeminiKey = string.Empty;
        PendingClaudeKey = string.Empty;
        PendingOpenAiKey = string.Empty;
        GeminiKeyStatus = "Not set";
        ClaudeKeyStatus = "Not set";
        OpenAiKeyStatus = "Not set";
        _app.AnnouncementService.Announce("Cleared saved AI API keys.", EarconCue.ToggleOff);
    }

    [RelayCommand]
    private void TestEarconAndSpeech()
    {
        var deviceId = ModeSeparateSoundCard ? SelectedSpeechDevice?.Id : string.Empty;
        _app.EarconService.Play(EarconCue.SignedIn, deviceId, EarconVolume);
        _app.AnnouncementService.SpeakToSoundCard("Earcon and speech test successful.", deviceId, SpeechRate, SpeechVolume);
    }

    [RelayCommand]
    private void SaveAndClose()
    {
        var s = _app.SettingsService.Current;
        s.AutoCheckForUpdates = AutoCheckForUpdates;
        s.UpdateRepository = UpdateRepository.Trim();
        s.AllowInsecureLanHttpFallback = AllowInsecureLanHttpFallback;
        s.SoundMode = ModeSeparateSoundCard ? SoundRoutingMode.SeparateSoundCard
                    : ModeLeaveAsIs ? SoundRoutingMode.LeaveAsIs
                    : SoundRoutingMode.ReleaseOnPause;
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
        s.EnableDirectSpeechOnSoundCard = EnableDirectSpeechOnSoundCard;
        s.SpeechRate = SpeechRate;
        s.SpeechVolume = SpeechVolume;
        s.EnableEarcons = EnableEarcons;
        s.EarconVolume = EarconVolume;
        s.EnableAudioPassthrough = EnableAudioPassthrough;
        s.EnableWasapiExclusive = EnableWasapiExclusive;
        s.EnableHdrPassthrough = EnableHdrPassthrough;
        s.EnableHardwareDecoding = EnableHardwareDecoding;
        s.AutoSkipIntro = AutoSkipIntro;
        s.AutoPlayNextEpisode = AutoPlayNextEpisode;
        s.ViewMode = ViewCompactList ? LibraryViewMode.CompactList : LibraryViewMode.PosterGrid;
        s.UiScalePercent = SelectedUiScale?.Percent ?? 100;
        s.DownloadsFolder = string.IsNullOrWhiteSpace(DownloadsFolder) ? AppSettings.DefaultDownloadsFolder() : DownloadsFolder;
        s.MpvPath = MpvPath.Trim();

        s.PreferAudioDescriptionByDefault = PreferAdByDefault;
        s.AnnounceAudioDescriptionWhileBrowsing = AnnounceAdWhileBrowsing;
        s.AdOutputMode = AdModeMixInMovie
            ? AudioDescriptionOutputMode.MixIntoMovieAudio
            : AudioDescriptionOutputMode.PreserveAtmosSeparateDevice;
        s.AdVoiceEngine = SelectedVoiceEngine?.Engine ?? AdVoiceEngine.PiperNeural;
        s.AdSpeechVolume = AdSpeechVolume;
        s.AdSpeechSpeed = AdSpeechSpeed;
        s.DuckMovieVolumePercent = DuckMovieVolumePercent;
        s.EnableContinuousAiAd = EnableContinuousAiAd;
        s.AiAdIntervalSeconds = AiAdIntervalSeconds;
        s.AutoPauseOnDescribeScene = AutoPauseOnDescribeScene;
        s.AiProvider = SelectedAiProvider?.Provider ?? AiDescriptionProvider.BuiltInLocal;
        s.LocalAiModelPreset = SelectedLocalModel?.Preset ?? "SmolVLM2-500M";
        s.ExternalAdFolder = ExternalAdFolder.Trim();
        _app.SettingsService.Save();

        // Save any newly entered AI API keys encrypted inside DPAPI credential store (never plaintext settings.json)
        if (!string.IsNullOrWhiteSpace(PendingGeminiKey) ||
            !string.IsNullOrWhiteSpace(PendingClaudeKey) ||
            !string.IsNullOrWhiteSpace(PendingOpenAiKey))
        {
            var creds = _app.CredentialStore.Load() ?? new StoredCredentials();
            if (!string.IsNullOrWhiteSpace(PendingGeminiKey)) creds.GeminiApiKey = PendingGeminiKey.Trim();
            if (!string.IsNullOrWhiteSpace(PendingClaudeKey)) creds.ClaudeApiKey = PendingClaudeKey.Trim();
            if (!string.IsNullOrWhiteSpace(PendingOpenAiKey)) creds.OpenAiApiKey = PendingOpenAiKey.Trim();
            _app.CredentialStore.Save(creds);
        }

        _app.AnnouncementService.Announce("Settings saved", EarconCue.ToggleOn);
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void RefreshServers()
    {
        _app.EarconService.Play(EarconCue.OptionChanged);
        RefreshServersRequested?.Invoke();
    }

    [RelayCommand]
    private void RunSetupWizard()
    {
        _app.EarconService.Play(EarconCue.NavigateOpen);
        RunSetupWizardRequested?.Invoke();
    }

    [RelayCommand]
    private void SignOut()
    {
        _app.CredentialStore.Clear();
        AccountSummary = "Signed out";
        _app.AnnouncementService.Announce("Signed out of Plex and removed encrypted credentials.", EarconCue.ToggleOff);
        SignOutRequested?.Invoke();
    }

    [RelayCommand]
    private void Cancel()
    {
        _app.EarconService.Play(EarconCue.NavigateBack);
        CloseRequested?.Invoke();
    }
}
